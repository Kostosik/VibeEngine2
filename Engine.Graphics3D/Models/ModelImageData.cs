namespace Engine.Graphics3D.Models;

public sealed class ModelImageData
{
    private readonly byte[] _encodedData;

    public string? Name { get; }

    public string? MimeType { get; }

    public ReadOnlyMemory<byte> EncodedData => _encodedData;

    public int SizeBytes => _encodedData.Length;

    public ModelImageData(
        ReadOnlySpan<byte> encodedData,
        string? name = null,
        string? mimeType = null)
    {
        if (encodedData.IsEmpty)
        {
            throw new ArgumentException(
                "Image data cannot be empty.",
                nameof(encodedData));
        }

        if (mimeType is not null &&
            string.IsNullOrWhiteSpace(mimeType))
        {
            throw new ArgumentException(
                "MIME type cannot be empty.",
                nameof(mimeType));
        }

        Name = name;
        MimeType = mimeType;
        _encodedData = encodedData.ToArray();
    }
}