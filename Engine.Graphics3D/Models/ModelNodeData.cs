using Engine.Transform;

namespace Engine.Graphics3D.Models;

public sealed class ModelNodeData
{
    private readonly int[] _children;

    public string? Name { get; }

    public Transform3D LocalTransform { get; }

    public int? MeshIndex { get; }

    public ReadOnlyMemory<int> Children => _children;

    public int ChildCount => _children.Length;

    public ModelNodeData(
        string? name = null,
        Transform3D? localTransform = null,
        int? meshIndex = null,
        ReadOnlySpan<int> children = default)
    {
        var transform = localTransform ?? Transform3D.Identity;

        if (!transform.IsFinite)
        {
            throw new ArgumentException(
                "Node transform must contain finite values.",
                nameof(localTransform));
        }

        var rotation = transform.Rotation;

        var maxRotationComponent = MathF.Max(
            MathF.Abs(rotation.X),
            MathF.Max(
                MathF.Abs(rotation.Y),
                MathF.Max(
                    MathF.Abs(rotation.Z),
                    MathF.Abs(rotation.W))));

        if (maxRotationComponent <= 1e-6f)
        {
            throw new ArgumentException(
                "Node rotation must be non-zero.",
                nameof(localTransform));
        }

        if (meshIndex is < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(meshIndex));
        }

        var uniqueChildren = new HashSet<int>();

        for (var i = 0; i < children.Length; i++)
        {
            var childIndex = children[i];

            if (childIndex < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(children),
                    $"Child index at position {i} cannot be negative.");
            }

            if (!uniqueChildren.Add(childIndex))
            {
                throw new ArgumentException(
                    $"Child index {childIndex} is duplicated.",
                    nameof(children));
            }
        }

        Name = name;

        LocalTransform = new Transform3D(transform.Position)
        {
            Rotation = rotation.Normalize(),
            Scale = transform.Scale
        };

        MeshIndex = meshIndex;
        _children = children.ToArray();
    }
}