using Engine.Graphics3D;

namespace Engine.Graphics3D.Models;

public sealed class ModelPrimitiveData
{
    public MeshData Geometry { get; }

    public int? MaterialIndex { get; }

    public ModelPrimitiveData(
        MeshData geometry,
        int? materialIndex = null)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        if (materialIndex is < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(materialIndex));
        }

        Geometry = geometry;
        MaterialIndex = materialIndex;
    }
}