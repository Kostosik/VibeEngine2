namespace Engine.Graphics3D.Models.Import;

internal sealed class GltfModelSourceData
{
    private readonly byte[] _data;

    public ReadOnlyMemory<byte> Data => _data;

    public GltfModelSourceData(ReadOnlyMemory<byte> data)
    {
        _data = data.ToArray();
    }
}