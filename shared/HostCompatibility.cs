using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ShareXMic.Deployment;

internal static class HostCompatibility
{
    internal const string RuntimeFile = "ShareX.runtimeconfig.json";
    internal const string HookProperty = "STARTUP_HOOKS";
    private static readonly Lazy<JsonNode> Catalog = new(() => ReadResource("compatibility.json"));

    internal static string Release => Catalog.Value["release"].GetValue<string>();
    internal static string RuntimeVersion => Catalog.Value["runtimeVersion"].GetValue<string>();

    internal static string Check(string directory, bool checkHostFiles)
    {
        var catalog = Catalog.Value;
        if (checkHostFiles)
        {
            foreach (var file in catalog["common"].AsObject())
            {
                if (HashFile(Path.Combine(directory, file.Key)) != file.Value.GetValue<string>())
                    throw new InvalidDataException($"Unsupported {file.Key}. Expected ShareX {Release} x64.");
            }
        }

        string app = HashFile(Path.Combine(directory, "ShareX.dll"));
        string helpers = HashFile(Path.Combine(directory, "ShareX.HelpersLib.dll"));
        foreach (JsonNode layout in catalog["layouts"].AsArray())
        {
            if (app == layout["ShareX.dll"].GetValue<string>() && helpers == layout["ShareX.HelpersLib.dll"].GetValue<string>())
                return layout["name"].GetValue<string>();
        }
        throw new InvalidDataException($"Unsupported ShareX assembly pair. Expected a verified ShareX {Release} x64 layout.");
    }

    internal static void CheckRuntime(JsonObject runtime)
    {
        var baseline = ReadResource("stock-runtimeconfig.json").AsObject();
        var comparable = runtime.DeepClone().AsObject();
        var properties = HookProperties(comparable);
        const string supported = "System.StartupHookProvider.IsSupported";
        if (properties.TryGetPropertyValue(supported, out var enabled) && enabled?.GetValue<bool>() != true)
            throw new InvalidDataException("This ShareX runtime configuration disables startup hooks.");
        // Preserve additional AppContext settings while checking the stock values and host options.
        var stockProperties = HookProperties(baseline);
        var extra = new System.Collections.Generic.List<string>();
        foreach (var property in properties)
            if (!stockProperties.ContainsKey(property.Key)) extra.Add(property.Key);
        foreach (string name in extra) properties.Remove(name);
        if (!JsonNode.DeepEquals(comparable, baseline))
            throw new InvalidDataException($"Unsupported runtime configuration. Expected ShareX {Release} x64.");
    }

    internal static JsonObject ParseRuntime(byte[] bytes)
    {
        ReadOnlySpan<byte> json = bytes;
        if (json.StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) json = json[3..];
        var runtime = JsonNode.Parse(json)?.AsObject() ?? throw new InvalidDataException("The runtime configuration is empty.");
        ValidateObject(runtime);
        return runtime;
    }

    private static void ValidateObject(JsonNode node)
    {
        // Materialization rejects duplicate properties before we edit or reserialize the document.
        if (node is JsonObject obj)
            foreach (var property in obj) ValidateObject(property.Value);
        else if (node is JsonArray array)
            foreach (var item in array) ValidateObject(item);
    }

    internal static JsonObject HookProperties(JsonObject runtime) =>
        runtime["runtimeOptions"]?["configProperties"]?.AsObject() ??
        throw new InvalidDataException("The runtime configuration has no configProperties object.");

    internal static string HookList(JsonObject runtime)
    {
        var properties = HookProperties(runtime);
        if (!properties.TryGetPropertyValue(HookProperty, out var hooks)) return null;
        return hooks?.GetValue<string>() ?? throw new InvalidDataException("STARTUP_HOOKS must be a string.");
    }

    internal static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal static string HashFile(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static JsonNode ReadResource(string name)
    {
        using var stream = typeof(HostCompatibility).Assembly.GetManifestResourceStream(name) ??
            throw new InvalidOperationException($"Missing compatibility resource {name}.");
        return JsonNode.Parse(stream);
    }
}
