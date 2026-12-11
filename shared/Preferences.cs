using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ShareXMic.Deployment;

internal sealed record ShortcutSettings(int Modifiers, int Key, int Role, bool UseHook, bool Sound, string Feedback, bool StartupNotification = true);

internal sealed record Preferences(string Shortcut = "Win+Alt+K", string Role = "Communications",
    string Route = "Native", bool Sound = false, string Feedback = "Compact", bool StartupNotification = true)
{
    internal static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    internal static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ShareX", "Microphone");

    internal static string DirectoryFor(string shareX) =>
        Path.Combine(Root, HostCompatibility.Hash(Encoding.UTF8.GetBytes(Normalize(shareX).ToUpperInvariant())));

    internal static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    internal static Preferences Read(string path)
    {
        var json = JsonNode.Parse(File.ReadAllText(path))?.AsObject() ?? throw new InvalidDataException("Empty preferences.");
        return new Preferences(
            json["Shortcut"]?.GetValue<string>() ?? "Win+Alt+K",
            json["Role"]?.GetValue<string>() ?? "Communications",
            json["Route"]?.GetValue<string>() ?? "Native",
            json["Sound"]?.GetValue<bool>() ?? false,
            ParseFeedback(json["Feedback"]),
            json["StartupNotification"]?.GetValue<bool>() ?? true);
    }

    private static string ParseFeedback(JsonNode value)
    {
        if (value == null) return "Compact";
        if (value is JsonValue scalar && scalar.TryGetValue<bool>(out bool legacy)) return legacy ? "Compact" : "Off";
        return value.GetValue<string>();
    }

    internal ShortcutSettings Resolve(string savedFeedback = null)
    {
        var parts = Shortcut.Split('+', StringSplitOptions.TrimEntries);
        int modifiers = 0;
        foreach (string part in parts.SkipLast(1))
        {
            int bit = part.ToUpperInvariant() switch
            {
                "ALT" => 1, "CTRL" => 2, "SHIFT" => 4, "WIN" => 8,
                _ => throw new InvalidDataException($"Unknown shortcut modifier {part}.")
            };
            if ((modifiers & bit) != 0) throw new InvalidDataException($"Duplicate shortcut modifier {part}.");
            modifiers |= bit;
        }
        string key = parts[^1].ToUpperInvariant();
        int code;
        if (key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')) code = key[0];
        else if (key.StartsWith('F') && int.TryParse(key[1..], out int f) && f is >= 1 and <= 24 and not 12 &&
            key == $"F{f}") code = 111 + f;
        else throw new InvalidDataException("Choose a letter, number or function key (F12 is reserved).");
        if (modifiers == 0) throw new InvalidDataException("Choose at least one modifier.");

        int role = Role.ToUpperInvariant() switch
        {
            "COMMUNICATIONS" => 2, "MULTIMEDIA" => 1,
            _ => throw new InvalidDataException("Choose Communications or Multimedia.")
        };
        bool useHook = Route.ToUpperInvariant() switch
        {
            "NATIVE" => false, "HOOK" => true,
            _ => throw new InvalidDataException("Choose Native or Hook.")
        };
        return new ShortcutSettings(modifiers, code, role, useHook, Sound, FeedbackName(savedFeedback ?? Feedback), StartupNotification);
    }

    internal static string FeedbackName(string value) => value.Trim().ToUpperInvariant() switch
    {
        "OFF" => "Off", "COMPACT" => "Compact", "DETAILED" => "Detailed",
        _ => throw new InvalidDataException("Choose Compact, Detailed or Off for feedback.")
    };
}
