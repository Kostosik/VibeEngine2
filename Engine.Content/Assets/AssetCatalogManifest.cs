using System.Text.Json;
using System.Text.Json.Serialization;
using Engine.Core.Assets;

namespace Engine.Content.Assets;

/// <summary>Index of files in an immutable published asset package.</summary>
public sealed class AssetCatalogManifest
{
    public const int CurrentVersion = 1;
    public const string FileName = "asset-catalog.json";
    public const string AssetsDirectoryName = "Assets";

    [JsonRequired]
    public int Version { get; init; } = CurrentVersion;

    [JsonRequired]
    public AssetCatalogEntry[] Assets { get; init; } = [];

    public static AssetCatalogManifest Deserialize(ReadOnlySpan<byte> data)
    {
        try
        {
            var manifest = JsonSerializer.Deserialize(
                data, AssetCatalogJsonContext.Default.AssetCatalogManifest)
                ?? throw new InvalidDataException("Asset catalog is empty.");

            manifest.Validate();
            return manifest;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Invalid asset catalog JSON.", exception);
        }
    }

    public byte[] Serialize()
    {
        Validate();
        return JsonSerializer.SerializeToUtf8Bytes(
            this, AssetCatalogJsonContext.Default.AssetCatalogManifest);
    }

    internal void Validate()
    {
        if (Version != CurrentVersion)
            throw new InvalidDataException($"Unsupported asset catalog version: {Version}.");

        if (Assets is null)
            throw new InvalidDataException("Asset catalog has no assets array.");

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in Assets)
        {
            if (entry is null)
                throw new InvalidDataException("Asset catalog contains a null entry.");

            var path = ValidatePath(entry.Path);

            if (!paths.Add(path.Value) || directories.ContainsKey(path.Value))
                throw new InvalidDataException($"Conflicting asset path '{path}'.");

            // Case-only differences in directory names would produce a
            // different package layout on case-insensitive filesystems.
            for (var index = path.Value.IndexOf('/'); index >= 0;
                 index = path.Value.IndexOf('/', index + 1))
            {
                var directory = path.Value[..index];
                if (paths.Contains(directory) ||
                    (directories.TryGetValue(directory, out var existing) &&
                     existing != directory))
                {
                    throw new InvalidDataException($"Conflicting asset directory '{directory}'.");
                }

                directories.TryAdd(directory, directory);
            }

            if (entry.SizeBytes < 0 || entry.LastModifiedUtc.Kind != DateTimeKind.Utc)
                throw new InvalidDataException($"Invalid metadata for asset '{path}'.");
        }
    }

    /// <summary>Package paths are canonical, portable relative file paths, not URLs.</summary>
    public static AssetPath ValidatePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidDataException("Asset path is empty.");

        foreach (var segment in path.Split('/'))
        {
            if (string.IsNullOrWhiteSpace(segment) ||
                segment is "." or ".." ||
                segment.EndsWith(' ') ||
                segment.EndsWith('.') ||
                segment.Any(character => char.IsControl(character) ||
                    character is '\\' or ':' or '%' or '?' or '<' or '>' or '"' or '|' or '*'))
            {
                throw new InvalidDataException($"Invalid package asset path '{path}'.");
            }
        }

        return new AssetPath(path);
    }
}

public sealed record AssetCatalogEntry(
    [property: JsonRequired] string Path,
    [property: JsonRequired] long SizeBytes,
    [property: JsonRequired] DateTime LastModifiedUtc);
