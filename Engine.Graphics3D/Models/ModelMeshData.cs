namespace Engine.Graphics3D.Models;

public sealed class ModelMeshData
{
    private readonly ModelPrimitiveData[] _primitives;

    public string? Name { get; }

    public ReadOnlyMemory<ModelPrimitiveData> Primitives =>
        _primitives;

    public int PrimitiveCount =>
        _primitives.Length;

    public ModelMeshData(
        ReadOnlySpan<ModelPrimitiveData> primitives,
        string? name = null)
    {
        if (primitives.IsEmpty)
        {
            throw new ArgumentException(
                "A model mesh must contain at least one primitive.",
                nameof(primitives));
        }

        for (var i = 0; i < primitives.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(
                primitives[i]);
        }

        Name = name;
        _primitives = primitives.ToArray();
    }
}