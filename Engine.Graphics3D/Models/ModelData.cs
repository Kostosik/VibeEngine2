namespace Engine.Graphics3D.Models;

public sealed class ModelData
{
    private readonly ModelSceneData[] _scenes;
    private readonly ModelNodeData[] _nodes;
    private readonly ModelMeshData[] _meshes;
    private readonly ModelMaterialData[] _materials;
    private readonly ModelImageData[] _images;
    private readonly ModelSamplerData[] _samplers;
    private readonly ModelTextureData[] _textures;

    public ReadOnlyMemory<ModelImageData> Images => _images;

    public ReadOnlyMemory<ModelSamplerData> Samplers => _samplers;

    public ReadOnlyMemory<ModelTextureData> Textures => _textures;

    public int ImageCount => _images.Length;

    public int SamplerCount => _samplers.Length;

    public int TextureCount => _textures.Length;

    public ReadOnlyMemory<ModelSceneData> Scenes => _scenes;

    public ReadOnlyMemory<ModelNodeData> Nodes => _nodes;

    public ReadOnlyMemory<ModelMeshData> Meshes => _meshes;

    public ReadOnlyMemory<ModelMaterialData> Materials => _materials;

    public int SceneCount => _scenes.Length;

    public int NodeCount => _nodes.Length;

    public int MeshCount => _meshes.Length;

    public int MaterialCount => _materials.Length;

    public int? DefaultSceneIndex { get; }

    public ModelData(
    ReadOnlySpan<ModelSceneData> scenes,
    ReadOnlySpan<ModelNodeData> nodes,
    ReadOnlySpan<ModelMeshData> meshes,
    ReadOnlySpan<ModelMaterialData> materials,
    ReadOnlySpan<ModelImageData> images,
    ReadOnlySpan<ModelSamplerData> samplers,
    ReadOnlySpan<ModelTextureData> textures,
    int? defaultSceneIndex = null)
    {
        _scenes = scenes.ToArray();
        _nodes = nodes.ToArray();
        _meshes = meshes.ToArray();
        _materials = materials.ToArray();
        _images = images.ToArray();
        _samplers = samplers.ToArray();
        _textures = textures.ToArray();

        DefaultSceneIndex = defaultSceneIndex;

        ValidateEntries();
        ValidateDefaultScene();
        ValidateMeshReferences();
        ValidateMaterialReferences();
        ValidateTextureReferences();
        ValidateMaterialTextureReferences();
        ValidateHierarchy();
    }

    public ModelData(
        ReadOnlySpan<ModelSceneData> scenes,
        ReadOnlySpan<ModelNodeData> nodes,
        ReadOnlySpan<ModelMeshData> meshes,
        ReadOnlySpan<ModelMaterialData> materials,
        int? defaultSceneIndex = null)
        : this(
            scenes,
            nodes,
            meshes,
            materials,
            ReadOnlySpan<ModelImageData>.Empty,
            ReadOnlySpan<ModelSamplerData>.Empty,
            ReadOnlySpan<ModelTextureData>.Empty,
            defaultSceneIndex)
    {
    }

    private void ValidateMaterialTextureReferences()
    {
        for (var materialIndex = 0;
             materialIndex < _materials.Length;
             materialIndex++)
        {
            var material = _materials[materialIndex];

            ValidateMaterialTextureReference(
                materialIndex, "base color", material.BaseColorTexture);

            ValidateMaterialTextureReference(
                materialIndex, "metallic roughness", material.MetallicRoughnessTexture);

            ValidateMaterialTextureReference(
                materialIndex, "normal", material.NormalTexture);

            ValidateMaterialTextureReference(
                materialIndex, "occlusion", material.OcclusionTexture);

            ValidateMaterialTextureReference(
                materialIndex, "emissive", material.EmissiveTexture);
        }
    }

    private void ValidateMaterialTextureReference(
        int materialIndex,
        string slotName,
        ModelTextureInfoData? textureInfo)
    {
        if (textureInfo is null)
            return;

        if (textureInfo.TextureIndex >= _textures.Length)
        {
            throw new ArgumentException(
                $"Material {materialIndex}, {slotName} slot " +
                $"references missing texture {textureInfo.TextureIndex}.");
        }
    }

    private void ValidateTextureReferences()
    {
        for (var i = 0; i < _textures.Length; i++)
        {
            var texture = _textures[i];

            if (texture.ImageIndex >= _images.Length)
            {
                throw new ArgumentException(
                    $"Texture {i} references missing image " +
                    $"{texture.ImageIndex}.");
            }

            if (texture.SamplerIndex is int samplerIndex &&
                samplerIndex >= _samplers.Length)
            {
                throw new ArgumentException(
                    $"Texture {i} references missing sampler " +
                    $"{samplerIndex}.");
            }
        }
    }

    private void ValidateEntries()
    {
        for (var i = 0; i < _scenes.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(_scenes[i]);
        }

        for (var i = 0; i < _nodes.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(_nodes[i]);
        }

        for (var i = 0; i < _meshes.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(_meshes[i]);
        }

        for (var i = 0; i < _materials.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(_materials[i]);
        }
    }

    private void ValidateDefaultScene()
    {
        if (DefaultSceneIndex is not int index)
        {
            return;
        }

        if (index < 0 || index >= _scenes.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(DefaultSceneIndex),
                "Default scene index references a missing scene.");
        }
    }

    private void ValidateMeshReferences()
    {
        for (var nodeIndex = 0; nodeIndex < _nodes.Length; nodeIndex++)
        {
            var meshIndex = _nodes[nodeIndex].MeshIndex;

            if (meshIndex is int index &&
                index >= _meshes.Length)
            {
                throw new ArgumentException(
                    $"Node {nodeIndex} references missing mesh {index}.");
            }
        }
    }

    private void ValidateMaterialReferences()
    {
        for (var meshIndex = 0; meshIndex < _meshes.Length; meshIndex++)
        {
            var primitives = _meshes[meshIndex].Primitives.Span;

            for (var primitiveIndex = 0;
                 primitiveIndex < primitives.Length;
                 primitiveIndex++)
            {
                var materialIndex = primitives[primitiveIndex].MaterialIndex;

                if (materialIndex is int index &&
                    index >= _materials.Length)
                {
                    throw new ArgumentException(
                        $"Mesh {meshIndex}, primitive {primitiveIndex} " +
                        $"references missing material {index}.");
                }
            }
        }
    }

    private void ValidateHierarchy()
    {
        var parents = new int[_nodes.Length];

        Array.Fill(parents, -1);

        // Проверяем ссылки и уникальность родителя.
        for (var parentIndex = 0;
             parentIndex < _nodes.Length;
             parentIndex++)
        {
            var children = _nodes[parentIndex].Children.Span;

            for (var i = 0; i < children.Length; i++)
            {
                var childIndex = children[i];

                if (childIndex >= _nodes.Length)
                {
                    throw new ArgumentException(
                        $"Node {parentIndex} references missing child {childIndex}.");
                }

                if (parents[childIndex] != -1)
                {
                    throw new ArgumentException(
                        $"Node {childIndex} has multiple parents.");
                }

                parents[childIndex] = parentIndex;
            }
        }

        // Корневой узел сцены не должен иметь родителя.
        foreach (var scene in _scenes)
        {
            var roots = scene.RootNodeIndices.Span;

            for (var i = 0; i < roots.Length; i++)
            {
                var rootIndex = roots[i];

                if (rootIndex >= _nodes.Length)
                {
                    throw new ArgumentException(
                        $"Scene references missing root node {rootIndex}.");
                }

                if (parents[rootIndex] != -1)
                {
                    throw new ArgumentException(
                        $"Scene root node {rootIndex} already has a parent.");
                }
            }
        }

        ValidateNoCycles();
    }

    private void ValidateNoCycles()
    {
        // 0 — не посещён, 1 — посещается, 2 — завершён.
        var states = new byte[_nodes.Length];

        var stack = new Stack<(int NodeIndex, int NextChildIndex)>();

        for (var startIndex = 0;
             startIndex < _nodes.Length;
             startIndex++)
        {
            if (states[startIndex] != 0)
            {
                continue;
            }

            states[startIndex] = 1;
            stack.Push((startIndex, 0));

            while (stack.Count > 0)
            {
                var frame = stack.Pop();
                var children = _nodes[frame.NodeIndex].Children.Span;

                if (frame.NextChildIndex >= children.Length)
                {
                    states[frame.NodeIndex] = 2;
                    continue;
                }

                var childIndex = children[frame.NextChildIndex];

                stack.Push((
                    frame.NodeIndex,
                    frame.NextChildIndex + 1));

                if (states[childIndex] == 1)
                {
                    throw new ArgumentException(
                        $"Cycle detected in model hierarchy at node {childIndex}.");
                }

                if (states[childIndex] == 0)
                {
                    states[childIndex] = 1;
                    stack.Push((childIndex, 0));
                }
            }
        }
    }
}