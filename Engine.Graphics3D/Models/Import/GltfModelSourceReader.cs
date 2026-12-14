using Engine.Content.Loading;
using Engine.Core.Assets;
using SharpGLTF.Schema2;

namespace Engine.Graphics3D.Models.Import;

internal static class GltfModelSourceReader
{
    public static ModelRoot Read(
        AssetPath modelPath,
        IContentLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return Read(
            modelPath,
            context.ReadBytes(modelPath),
            context);
    }

    private static bool IsRootResource(
        AssetPath modelPath,
        string resourceName)
    {
        return string.Equals(
            modelPath.Value,
            resourceName.Replace('\\', '/'),
            StringComparison.Ordinal);
    }

    private static ArraySegment<byte> ToArraySegment(
        ReadOnlyMemory<byte> data)
    {
        return new ArraySegment<byte>(
            data.ToArray());
    }

    private static AssetPath ResolveDependencyPath(
        AssetPath modelPath,
        string resourceName)
    {
        if (string.IsNullOrWhiteSpace(resourceName))
        {
            throw new InvalidDataException(
                "glTF resource URI cannot be empty.");
        }

        var uri = Uri.UnescapeDataString(resourceName)
            .Replace('\\', '/');

        if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "Data URIs must be resolved by the glTF parser.");
        }

        if (uri.StartsWith('/') ||
            Uri.TryCreate(uri, UriKind.Absolute, out _) ||
            uri.Contains('?') ||
            uri.Contains('#'))
        {
            throw new NotSupportedException(
                $"Unsupported glTF resource URI: {resourceName}");
        }

        var segments = new List<string>();

        var modelSegments = modelPath.Value.Split(
            '/',
            StringSplitOptions.RemoveEmptyEntries);

        // Начинаем с каталога основного файла модели.
        for (var i = 0; i < modelSegments.Length - 1; i++)
        {
            if (modelSegments[i] is "." or "..")
            {
                throw new InvalidDataException(
                    "Model path contains an invalid directory segment.");
            }

            segments.Add(modelSegments[i]);
        }

        foreach (var segment in uri.Split('/'))
        {
            switch (segment)
            {
                case "":
                case ".":
                    continue;

                case "..":
                    if (segments.Count == 0)
                    {
                        throw new InvalidDataException(
                            "glTF resource URI escapes the content root.");
                    }

                    segments.RemoveAt(segments.Count - 1);
                    break;

                default:
                    if (segment.Contains(':'))
                    {
                        throw new NotSupportedException(
                            $"Unsupported glTF resource path: {resourceName}");
                    }

                    segments.Add(segment);
                    break;
            }
        }

        if (segments.Count == 0)
        {
            throw new InvalidDataException(
                "Resolved glTF resource path is empty.");
        }

        return new AssetPath(
            string.Join('/', segments));
    }

    public static ModelRoot Read(
    AssetPath modelPath,
    ReadOnlyMemory<byte> modelData,
    IContentLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var readContext = ReadContext.Create(resourceName =>
        {
            if (IsRootResource(modelPath, resourceName))
            {
                return ToArraySegment(modelData);
            }

            var dependencyPath = ResolveDependencyPath(
                modelPath,
                resourceName);

            return ToArraySegment(
                context.ReadDependencyBytes(dependencyPath));
        });

        return ModelRoot.Load(
            modelPath.Value,
            readContext);
    }
}