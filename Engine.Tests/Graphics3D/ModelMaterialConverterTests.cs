using Engine.Core.Math;
using Engine.Graphics.Resources;
using Engine.Graphics3D;
using Engine.Graphics3D.Models;
using Engine.Graphics3D.Resources;

namespace Engine.Tests.Graphics3D;

public sealed class ModelMaterialConverterTests
{
    [Fact]
    public void ConvertAll_MapsPbrFactorsAndTextureBindings()
    {
        var material = new ModelMaterialData(
            name: "TestMaterial",
            baseColorFactor: new Vector4(0.8f, 0.6f, 0.4f, 0.9f),
            metallicFactor: 0.7f,
            roughnessFactor: 0.3f,
            emissiveFactor: new Vector3(0.1f, 0.2f, 0.3f),
            alphaMode: ModelAlphaMode.Mask,
            alphaCutoff: 0.4f,
            doubleSided: true,
            baseColorTexture: new ModelTextureInfoData(0),
            metallicRoughnessTexture: new ModelTextureInfoData(1),
            normalTexture: new ModelNormalTextureInfoData(2, scale: 0.75f),
            occlusionTexture: new ModelOcclusionTextureInfoData(3, strength: 0.6f),
            emissiveTexture: new ModelTextureInfoData(4));

        var model = CreateModel(material, 5);

        var meshes = new FakeMeshManager();
        var textures = new FakeTextureManager();

        using var resource = new ModelResourceUploader()
            .Upload(model, meshes, textures);

        var result = Assert.Single(
            new ModelMaterialConverter().ConvertAll(resource));

        var pbr = result.Pbr;

        Assert.Equal("TestMaterial", pbr.Name);
        Assert.Equal(new MaterialColor(0.8f, 0.6f, 0.4f, 0.9f), pbr.BaseColorFactor);
        Assert.Equal(0.7f, pbr.MetallicFactor);
        Assert.Equal(0.3f, pbr.RoughnessFactor);
        Assert.Equal(new Vector3(0.1f, 0.2f, 0.3f), pbr.EmissiveFactor);

        Assert.Equal(MaterialAlphaMode.Mask, pbr.AlphaMode);
        Assert.Equal(0.4f, pbr.AlphaCutoff);
        Assert.True(pbr.DoubleSided);

        Assert.Equal(0.75f, pbr.NormalScale);
        Assert.Equal(0.6f, pbr.OcclusionStrength);

        Assert.Equal(
            resource.GetTexture(0, TextureColorSpace.Srgb),
            pbr.BaseColorTexture);

        Assert.Equal(
            resource.GetTexture(1, TextureColorSpace.Linear),
            pbr.MetallicRoughnessTexture);

        Assert.Equal(
            resource.GetTexture(2, TextureColorSpace.Linear),
            pbr.NormalTexture);

        Assert.Equal(
            resource.GetTexture(3, TextureColorSpace.Linear),
            pbr.OcclusionTexture);

        Assert.Equal(
            resource.GetTexture(4, TextureColorSpace.Srgb),
            pbr.EmissiveTexture);
    }

    [Fact]
    public void ConvertAll_RejectsUnsupportedTextureCoordinateSet()
    {
        var material = new ModelMaterialData(
            baseColorTexture: new ModelTextureInfoData(
                textureIndex: 0,
                texCoord: 1));

        var model = CreateModel(material, 1);

        var meshes = new FakeMeshManager();
        var textures = new FakeTextureManager();

        using var resource = new ModelResourceUploader()
            .Upload(model, meshes, textures);

        Assert.Throws<NotSupportedException>(
            () => new ModelMaterialConverter().ConvertAll(resource));
    }

    [Fact]
    public void ConvertAll_PreservesMaterialsWithoutTextures()
    {
        var material = new ModelMaterialData(
            name: "Plain",
            metallicFactor: 0.2f,
            roughnessFactor: 0.9f);

        var model = CreateModel(material, 0);

        var meshes = new FakeMeshManager();
        var textures = new FakeTextureManager();

        using var resource = new ModelResourceUploader()
            .Upload(model, meshes, textures);

        var result = Assert.Single(
            new ModelMaterialConverter().ConvertAll(resource));

        Assert.Equal("Plain", result.Pbr.Name);
        Assert.Equal(0.2f, result.Pbr.MetallicFactor);
        Assert.Equal(0.9f, result.Pbr.RoughnessFactor);

        Assert.Null(result.Pbr.BaseColorTexture);
        Assert.Null(result.Pbr.NormalTexture);
    }

    private static ModelData CreateModel(
        ModelMaterialData material,
        int textureCount)
    {
        var images = Enumerable.Range(0, textureCount)
            .Select(_ => new ModelImageData(CreatePng()))
            .ToArray();

        var textures = Enumerable.Range(0, textureCount)
            .Select(i => new ModelTextureData(i))
            .ToArray();

        return new ModelData(
            scenes: Array.Empty<ModelSceneData>(),
            nodes: Array.Empty<ModelNodeData>(),
            meshes: Array.Empty<ModelMeshData>(),
            materials: [material],
            images: images,
            samplers: Array.Empty<ModelSamplerData>(),
            textures: textures);
    }

    private static byte[] CreatePng()
    {
        return
        [
            137, 80, 78, 71, 13, 10, 26, 10,
            0, 0, 0, 13, 73, 72, 68, 82,
            0, 0, 0, 1,
            0, 0, 0, 1,
            8, 6, 0, 0, 0,
            31, 21, 196, 137,
            0, 0, 0, 13,
            73, 68, 65, 84,
            8, 215, 99, 248, 207, 192, 240, 31, 0, 5, 0, 1, 255,
            137, 153, 61, 29,
            0, 0, 0, 0,
            73, 69, 78, 68,
            174, 66, 96, 130
        ];
    }

    private sealed class FakeMeshManager : IMeshManager
    {
        public MeshHandle Create(
            MeshData mesh,
            GraphicsBufferUsage usage = GraphicsBufferUsage.Static)
        {
            throw new NotSupportedException();
        }

        public bool Exists(MeshHandle mesh) => false;

        public MeshDescription GetDescription(MeshHandle mesh) =>
            throw new NotSupportedException();

        public void Destroy(MeshHandle mesh)
        {
        }
    }

    private sealed class FakeTextureManager : ITextureManager
    {
        private readonly Dictionary<TextureHandle, TextureDescription> _textures = new();

        private uint _nextHandle = 1;

        public TextureHandle Create(TextureDescription description) =>
            throw new NotSupportedException();

        public TextureHandle Create(TextureData data)
        {
            var handle = new TextureHandle(_nextHandle++);
            _textures.Add(handle, data.Description);
            return handle;
        }

        public bool Exists(TextureHandle texture) =>
            _textures.ContainsKey(texture);

        public TextureDescription GetDescription(TextureHandle texture) =>
            _textures[texture];

        public void Destroy(TextureHandle texture)
        {
            _textures.Remove(texture);
        }
    }
}