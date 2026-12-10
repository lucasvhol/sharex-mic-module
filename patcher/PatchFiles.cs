using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ShareXMic.Deployment;

namespace ShareXMic.Patcher;

internal sealed class PatchFiles(string directory)
{
    internal const string StateFolder = ".sharex-mic";
    private const string Module = "ShareXMic.dll";
    private const int Schema = 1;

    private string Store => Path.Combine(directory, StateFolder);
    private string Runtime => Path.Combine(directory, HostCompatibility.RuntimeFile);
    private string Manifest => Path.Combine(Store, "manifest.json");
    private string Journal => Path.Combine(Store, "journal.json");
    private string Payload(string hash) => Path.Combine(Store, hash, Module);
    private string Backup(string hash) => Path.Combine(Store, $"runtime-{hash}.original.json");

    private sealed record Ownership(int Schema, string Hook, string PayloadHash, string OriginalHash, string AppliedHash);
    private sealed record Transaction(byte[] Before, byte[] After, byte[] PreviousManifest, byte[] NextManifest);

    internal record Status(string Description, int ExitCode, bool Patched, bool NeedsWrite);

    internal Status Inspect(bool restore = false)
    {
        SafePath(Store);
        if (Exists(Journal)) return new("A patch operation needs recovery. Run Apply Patch or Restore Original.", 2, false, true);

        byte[] current = Read(Runtime);
        var runtime = HostCompatibility.ParseRuntime(current);
        string hooks = HostCompatibility.HookList(runtime);
        var state = ReadState(ReadOptional(Manifest));
        RejectUnownedHooks(hooks, state);
        bool active = state != null && Contains(hooks, state.Hook);

        string layout = "";
        if (!restore)
        {
            layout = $"ShareX {HostCompatibility.Release} {HostCompatibility.Check(directory, true)}.";
            HostCompatibility.CheckRuntime(runtime);
        }

        if (!active)
        {
            string message = state == null ? "Microphone patch is absent." : "ShareX replaced the patched configuration. The old backup is retained.";
            return new($"{message} {layout}".Trim(), 1, false, !restore || state != null);
        }

        if (restore) return new("Microphone hook is registered.", 0, true, true);
        byte[] original = Read(Backup(state.OriginalHash));
        if (HostCompatibility.Hash(original) != state.OriginalHash)
            throw new InvalidDataException("The original runtime configuration backup failed its integrity check.");

        string payload = Payload(state.PayloadHash);
        bool valid = Exists(payload) && HostCompatibility.HashFile(payload) == state.PayloadHash &&
            string.Equals(payload, state.Hook, StringComparison.OrdinalIgnoreCase);
        if (!valid) return new("Microphone hook is registered, but the module is missing, damaged, or was moved.", 2, true, true);

        bool needsWrite = state.PayloadHash != HostCompatibility.Hash(EmbeddedModule.Value) ||
            HookTokens(hooks).Count(hook => Matches(hook, state.Hook)) != 1;
        string drift = HostCompatibility.Hash(current) == state.AppliedHash ? "" : " The startup-hook list was changed externally.";
        return new($"Microphone patch is applied and verified. {layout}{drift}", 0, true, needsWrite);
    }

    internal bool CanWrite()
    {
        string probe = Path.Combine(directory, $".sharex-mic-access-{Guid.NewGuid():N}");
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose)) { }
            // Creating a file is a separate permission from replacing an existing runtime configuration.
            SafePath(Runtime);
            using var original = File.Open(Runtime, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            return true;
        }
        catch (UnauthorizedAccessException) { return false; }
    }

    internal void Change(bool restore)
    {
        SafePath(Store);
        Directory.CreateDirectory(Store);
        string lockFile = Path.Combine(Store, "patch.lock");
        SafePath(lockFile);
        using var handle = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        ShareXInstallation.RequireStopped(directory);
        Recover();

        byte[] before = Read(Runtime);
        byte[] previousManifest = ReadOptional(Manifest);
        var state = ReadState(previousManifest);
        var runtime = HostCompatibility.ParseRuntime(before);
        string hooks = HostCompatibility.HookList(runtime);
        RejectUnownedHooks(hooks, state);
        bool active = state != null && Contains(hooks, state.Hook);

        byte[] after;
        byte[] nextManifest;
        if (restore)
        {
            if (state == null) return;
            after = active ? RestoreRuntime(before, runtime, hooks, state) : before;
            nextManifest = null;
        }
        else
        {
            HostCompatibility.Check(directory, true);
            HostCompatibility.CheckRuntime(runtime);
            string hash = HostCompatibility.Hash(EmbeddedModule.Value);
            string payload = Payload(hash);
            if (payload.Contains(Path.PathSeparator))
                throw new InvalidDataException("The ShareX path contains the startup-hook separator and cannot be patched.");

            string originalHash = active ? state.OriginalHash : HostCompatibility.Hash(before);
            if (active)
            {
                if (HostCompatibility.Hash(Read(Backup(originalHash))) != originalHash)
                    throw new InvalidDataException("The runtime configuration backup failed its integrity check. Restore the hook before reapplying.");
            }
            else VerifyOrWrite(Backup(originalHash), before);

            // The payload is immutable once referenced by runtimeconfig. A new version gets a new path.
            EnsurePayload(payload, hash);
            bool alreadyCurrent = active && Matches(state.Hook, payload) &&
                HookTokens(hooks).Count(hook => Matches(hook, payload)) == 1;
            if (alreadyCurrent) return;
            string remaining = active ? Without(hooks, state.Hook) : hooks;
            SetHooks(runtime, remaining == null ? payload : remaining + Path.PathSeparator + payload);
            after = Serialize(runtime);
            var updated = new Ownership(Schema, payload, hash, originalHash, HostCompatibility.Hash(after));
            nextManifest = Serialize(updated);
        }

        var transaction = new Transaction(before, after, previousManifest, nextManifest);
        AtomicWrite(Journal, Serialize(transaction));
        if (!Equal(Read(Runtime), before))
            throw new IOException("ShareX changed its runtime configuration during the operation. The recovery journal was retained.");
        if (!Equal(before, after)) AtomicWrite(Runtime, after);
        Finish(transaction, after);
    }

    private byte[] RestoreRuntime(byte[] current, JsonObject runtime, string hooks, Ownership state)
    {
        if (HostCompatibility.Hash(current) == state.AppliedHash)
        {
            byte[] original = ReadOptional(Backup(state.OriginalHash));
            if (original != null && HostCompatibility.Hash(original) == state.OriginalHash) return original;
        }

        // After an external edit, or if the backup is damaged, remove only the owned hook.
        SetHooks(runtime, Without(hooks, state.Hook));
        return Serialize(runtime);
    }

    private void Recover()
    {
        byte[] bytes = ReadOptional(Journal);
        if (bytes == null) return;
        var transaction = JsonSerializer.Deserialize<Transaction>(bytes) ??
            throw new InvalidDataException("The patch recovery journal is empty.");
        if (transaction.Before == null || transaction.After == null)
            throw new InvalidDataException("The patch recovery journal is invalid.");
        ReadState(transaction.PreviousManifest);
        ReadState(transaction.NextManifest);
        Finish(transaction, Read(Runtime));
    }

    private void Finish(Transaction transaction, byte[] current)
    {
        bool committed = Equal(current, transaction.After);
        if (!committed && !Equal(current, transaction.Before))
            throw new IOException("The runtime configuration changed externally during a patch operation. Inspect the journal before making further changes.");

        byte[] currentManifest = ReadOptional(Manifest);
        if (!Equal(currentManifest, transaction.PreviousManifest) && !Equal(currentManifest, transaction.NextManifest))
            throw new IOException("The patch ownership manifest changed during recovery.");
        byte[] desired = committed ? transaction.NextManifest : transaction.PreviousManifest;
        if (!Equal(currentManifest, desired))
        {
            if (desired == null) File.Delete(Manifest);
            else AtomicWrite(Manifest, desired);
        }

        if (!Equal(Read(Runtime), current) || !Equal(ReadOptional(Manifest), desired))
            throw new IOException("The patch operation did not pass integrity verification.");
        File.Delete(Journal);

        byte[] discarded = committed ? transaction.PreviousManifest : transaction.NextManifest;
        var oldState = ReadState(discarded);
        if (oldState != null && !Contains(HostCompatibility.HookList(HostCompatibility.ParseRuntime(current)), oldState.Hook))
            RemovePayload(oldState);
    }

    private void RemovePayload(Ownership state)
    {
        string path = Payload(state.PayloadHash);
        try
        {
            if (!Exists(path) || HostCompatibility.HashFile(path) != state.PayloadHash) return;
            File.Delete(path);
            if (!Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(path)).Any())
                Directory.Delete(Path.GetDirectoryName(path));
        }
        catch (IOException) { /* A ShareX process may still have a previous payload mapped. */ }
        catch (UnauthorizedAccessException) { }
    }

    private Ownership ReadState(byte[] bytes)
    {
        if (bytes == null) return null;
        var state = JsonSerializer.Deserialize<Ownership>(bytes);
        if (state?.Schema != Schema || !IsHash(state.PayloadHash) || !IsHash(state.OriginalHash) || !IsHash(state.AppliedHash) ||
            state.Hook == null || !Path.IsPathFullyQualified(state.Hook) ||
            !state.Hook.EndsWith(Path.Combine(StateFolder, state.PayloadHash, Module), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The microphone patch ownership manifest is invalid.");
        return state;
    }

    private void RejectUnownedHooks(string hooks, Ownership state)
    {
        string prefix = Store + Path.DirectorySeparatorChar;
        foreach (string hook in HookTokens(hooks))
        {
            if (!Path.IsPathFullyQualified(hook)) continue;
            if (Path.GetFullPath(hook).StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                (state == null || !Matches(hook, state.Hook)))
                throw new InvalidDataException("A microphone hook exists without a matching ownership manifest.");
        }
    }

    private void EnsurePayload(string path, string hash)
    {
        SafePath(path);
        if (Exists(path) && HostCompatibility.HashFile(path) == hash) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        AtomicWrite(path, EmbeddedModule.Value);
        if (HostCompatibility.HashFile(path) != hash) throw new IOException("The written module failed SHA-256 verification.");
    }

    private static void VerifyOrWrite(string path, byte[] bytes)
    {
        byte[] existing = ReadOptional(path);
        if (existing == null) AtomicWrite(path, bytes);
        if (!Equal(Read(path), bytes)) throw new IOException("The original backup already exists with different contents.");
    }

    private static readonly Lazy<byte[]> EmbeddedModule = new(() =>
    {
        using var stream = typeof(PatchFiles).Assembly.GetManifestResourceStream(Module) ??
            throw new InvalidOperationException("The patcher does not contain its module payload.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    });

    private static bool IsHash(string value) => value is { Length: 64 } && value.All(c => c is >= 'A' and <= 'F' or >= '0' and <= '9');
    private static bool Contains(string list, string path) => HookTokens(list).Any(hook => Matches(hook, path));
    private static bool Matches(string hook, string path) => Path.IsPathFullyQualified(hook) &&
        string.Equals(Path.GetFullPath(hook), path, StringComparison.OrdinalIgnoreCase);
    private static string[] HookTokens(string list) => list?.Split(Path.PathSeparator) ?? [];
    private static string Without(string list, string path)
    {
        string[] kept = HookTokens(list).Where(hook => !Matches(hook, path)).ToArray();
        return kept.Length == 0 ? null : string.Join(Path.PathSeparator, kept);
    }

    private static void SetHooks(JsonObject runtime, string hooks)
    {
        var props = HostCompatibility.HookProperties(runtime);
        if (hooks == null) props.Remove(HostCompatibility.HookProperty);
        else props[HostCompatibility.HookProperty] = hooks;
    }

    private static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Preferences.JsonOptions);
    private static bool Equal(byte[] left, byte[] right) => left == null ? right == null : right != null && left.AsSpan().SequenceEqual(right);

    internal static byte[] Read(string path)
    {
        SafePath(path);
        return File.ReadAllBytes(path);
    }

    internal static byte[] ReadOptional(string path) => Exists(path) ? Read(path) : null;

    private static bool Exists(string path)
    {
        SafePath(path);
        return File.Exists(path);
    }

    private static void SafePath(string path)
    {
        // Refuse redirection when running elevated, including reparse points in missing files' parents.
        for (string candidate = path; candidate != null; candidate = Path.GetDirectoryName(candidate))
        {
            try
            {
                if ((File.GetAttributes(candidate) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"The patcher cannot use a reparse point at {candidate}.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    internal static void AtomicWrite(string path, byte[] bytes)
    {
        SafePath(path);
        string staged = Path.Combine(Path.GetDirectoryName(path), $".sharex-mic-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(staged, path, null);
            else File.Move(staged, path);
        }
        finally { File.Delete(staged); }
    }
}
