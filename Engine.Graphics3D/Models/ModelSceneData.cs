namespace Engine.Graphics3D.Models;

public sealed class ModelSceneData
{
    private readonly int[] _rootNodeIndices;

    public string? Name { get; }

    public ReadOnlyMemory<int> RootNodeIndices =>
        _rootNodeIndices;

    public int RootNodeCount =>
        _rootNodeIndices.Length;

    public ModelSceneData(
        string? name = null,
        ReadOnlySpan<int> rootNodeIndices = default)
    {
        var uniqueRoots = new HashSet<int>();

        for (var i = 0; i < rootNodeIndices.Length; i++)
        {
            var nodeIndex = rootNodeIndices[i];

            if (nodeIndex < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(rootNodeIndices),
                    $"Root node index at position {i} cannot be negative.");
            }

            if (!uniqueRoots.Add(nodeIndex))
            {
                throw new ArgumentException(
                    $"Root node index {nodeIndex} is duplicated.",
                    nameof(rootNodeIndices));
            }
        }

        Name = name;
        _rootNodeIndices = rootNodeIndices.ToArray();
    }
}