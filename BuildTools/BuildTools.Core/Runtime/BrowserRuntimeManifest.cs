using System.Reflection;
using System.Text.Json;

namespace BuildTools.Core.Runtime;

public sealed class BrowserRuntimeManifest
{
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    public string TargetFramework { get; init; } = "net8.0";

    public string RuntimeIdentifier { get; init; } = "browser-wasm";

    public IReadOnlyList<BrowserRuntimeAssembly> CompileReferences
    { get; init; } = Array.Empty<BrowserRuntimeAssembly>();

    public IReadOnlyList<BrowserRuntimeAssembly> RuntimeAssemblies
    { get; init; } = Array.Empty<BrowserRuntimeAssembly>();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public void Save(string directory)
    {
        var path = Path.Combine(
            directory,
            "BrowserRuntimeManifest.json");

        var json = JsonSerializer.Serialize(this, JsonOptions);

        File.WriteAllText(path, json);
    }

    public static BrowserRuntimeManifest Load(string directory)
    {
        var path = Path.Combine(
            directory,
            "BrowserRuntimeManifest.json");

        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                "Browser runtime manifest was not found.",
                path);
        }

        var manifest = JsonSerializer.Deserialize<BrowserRuntimeManifest>(
            File.ReadAllText(path),
            JsonOptions)
            ?? throw new InvalidDataException(
                "Browser runtime manifest is empty.");

        if (manifest.FormatVersion != CurrentFormatVersion)
        {
            throw new InvalidDataException(
                $"Unsupported browser runtime manifest version: " +
                $"{manifest.FormatVersion}.");
        }

        ValidateEntries(directory, manifest.CompileReferences);
        ValidateEntries(directory, manifest.RuntimeAssemblies);

        if (manifest.CompileReferences.Count == 0 ||
            manifest.RuntimeAssemblies.Count == 0)
        {
            throw new InvalidDataException(
                "Browser runtime manifest has an empty assembly set.");
        }

        return manifest;
    }

    private static void ValidateEntries(
        string root,
        IReadOnlyList<BrowserRuntimeAssembly> entries)
    {
        var fullRoot = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(root));

        var rootPrefix = fullRoot + Path.DirectorySeparatorChar;

        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        foreach (var entry in entries)
        {
            var relative = entry.RelativePath.Replace(
                '/',
                Path.DirectorySeparatorChar);

            var fullPath = Path.GetFullPath(
                Path.Combine(fullRoot, relative));

            if (!fullPath.StartsWith(rootPrefix, comparison))
            {
                throw new InvalidDataException(
                    $"Invalid runtime assembly path: {entry.RelativePath}");
            }

            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException(
                    $"Runtime assembly is missing: {entry.RelativePath}",
                    fullPath);
            }

            var identity = AssemblyName.GetAssemblyName(fullPath);

            if (!string.Equals(
                    identity.Name,
                    entry.AssemblyName,
                    StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(
                    identity.FullName,
                    entry.AssemblyIdentity,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"Assembly identity mismatch: {entry.RelativePath}");
            }
        }
    }
}

public sealed record BrowserRuntimeAssembly(
    string AssemblyName,
    string AssemblyIdentity,
    string RelativePath);