using System.Text.Json;
using Engine.Graphics3D.Models.Import;
using SharpGLTF.Schema2;

namespace Engine.Tests.Graphics3D;

public sealed class GltfModelConverterTests
{
    private const string PngDataUri =
        "data:image/png;base64," +
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p6sAAAAASUVORK5CYII=";

    [Fact]
    public void Convert_BuildsCompleteModelData()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString());

        Directory.CreateDirectory(root);

        try
        {
            var source = ModelRoot.Load(
                CreateGltfFile(root));

            var result = GltfModelConverter.Convert(source);

            Assert.Equal(1, result.SceneCount);
            Assert.Equal(1, result.NodeCount);
            Assert.Equal(1, result.MeshCount);
            Assert.Equal(1, result.MaterialCount);
            Assert.Equal(1, result.ImageCount);
            Assert.Equal(1, result.SamplerCount);
            Assert.Equal(1, result.TextureCount);

            Assert.Equal(0, result.DefaultSceneIndex);

            var node = Assert.Single(result.Nodes.ToArray());

            Assert.Equal("Root", node.Name);
            Assert.Equal(0, node.MeshIndex);

            var mesh = Assert.Single(result.Meshes.ToArray());
            var primitive = Assert.Single(
                mesh.Primitives.ToArray());

            Assert.Equal(0, primitive.MaterialIndex);
            Assert.Equal(3, primitive.Geometry.VertexCount);
            Assert.Equal(
                new uint[] { 0, 1, 2 },
                primitive.Geometry.Indices.ToArray());

            var material = Assert.Single(
                result.Materials.ToArray());

            Assert.Equal("Stone", material.Name);
            Assert.Equal(0.8f, material.BaseColorFactor.X);
            Assert.Equal(0, material.BaseColorTexture!.TextureIndex);

            var image = Assert.Single(result.Images.ToArray());

            Assert.Equal("Albedo", image.Name);
            Assert.Equal("image/png", image.MimeType);
            Assert.Equal(
                Convert.FromBase64String(PngDataUri.Split(',')[1]),
                image.EncodedData.ToArray());

            var sampler = Assert.Single(
                result.Samplers.ToArray());

            Assert.Null(sampler.MinificationFilter);
            Assert.Null(sampler.MagnificationFilter);

            var texture = Assert.Single(
                result.Textures.ToArray());

            Assert.Equal("Albedo", texture.Name);
            Assert.Equal(0, texture.ImageIndex);
            Assert.Equal(0, texture.SamplerIndex);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Convert_HandlesEmptyModel()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"{Guid.NewGuid():N}.gltf");

        try
        {
            File.WriteAllText(
                path,
                """
                {
                    "asset": {
                        "version": "2.0"
                    }
                }
                """);

            var source = ModelRoot.Load(path);

            var result = GltfModelConverter.Convert(source);

            Assert.Equal(0, result.SceneCount);
            Assert.Equal(0, result.NodeCount);
            Assert.Equal(0, result.MeshCount);
            Assert.Equal(0, result.MaterialCount);
            Assert.Equal(0, result.ImageCount);
            Assert.Equal(0, result.SamplerCount);
            Assert.Equal(0, result.TextureCount);
            Assert.Null(result.DefaultSceneIndex);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string CreateGltfFile(string root)
    {
        var binaryData = CreateBinaryData();

        var document = new
        {
            asset = new
            {
                version = "2.0"
            },

            scene = 0,

            scenes = new[]
            {
                new
                {
                    name = "Main",
                    nodes = new[] { 0 }
                }
            },

            nodes = new[]
            {
                new
                {
                    name = "Root",
                    mesh = 0
                }
            },

            meshes = new[]
            {
                new
                {
                    name = "Triangle",
                    primitives = new[]
                    {
                        new
                        {
                            attributes = new Dictionary<string, int>
                            {
                                ["POSITION"] = 0,
                                ["NORMAL"] = 1,
                                ["TEXCOORD_0"] = 2
                            },
                            indices = 3,
                            material = 0
                        }
                    }
                }
            },

            materials = new[]
            {
                new
                {
                    name = "Stone",
                    pbrMetallicRoughness = new
                    {
                        baseColorFactor =
                            new[] { 0.8f, 0.6f, 0.4f, 1f },
                        baseColorTexture = new
                        {
                            index = 0
                        }
                    }
                }
            },

            images = new[]
            {
                new
                {
                    name = "Albedo",
                    uri = PngDataUri
                }
            },

            samplers = new[]
            {
                new Dictionary<string, object>()
            },

            textures = new[]
            {
                new
                {
                    name = "Albedo",
                    source = 0,
                    sampler = 0
                }
            },

            buffers = new[]
            {
                new
                {
                    uri =
                        "data:application/octet-stream;base64," +
                        Convert.ToBase64String(binaryData),
                    byteLength = binaryData.Length
                }
            },

            bufferViews = new[]
            {
                new
                {
                    buffer = 0,
                    byteOffset = 0,
                    byteLength = 36
                },
                new
                {
                    buffer = 0,
                    byteOffset = 36,
                    byteLength = 36
                },
                new
                {
                    buffer = 0,
                    byteOffset = 72,
                    byteLength = 24
                },
                new
                {
                    buffer = 0,
                    byteOffset = 96,
                    byteLength = 6
                }
            },

            accessors = new object[]
            {
                new
                {
                    bufferView = 0,
                    componentType = 5126,
                    count = 3,
                    type = "VEC3",
                    min = new[] { 0f, 0f, 0f },
                    max = new[] { 1f, 1f, 0f }
                },
                new
                {
                    bufferView = 1,
                    componentType = 5126,
                    count = 3,
                    type = "VEC3"
                },
                new
                {
                    bufferView = 2,
                    componentType = 5126,
                    count = 3,
                    type = "VEC2"
                },
                new
                {
                    bufferView = 3,
                    componentType = 5123,
                    count = 3,
                    type = "SCALAR"
                }
            }
        };

        var filePath = Path.Combine(root, "model.gltf");

        File.WriteAllText(
            filePath,
            JsonSerializer.Serialize(document));

        return filePath;
    }

    private static byte[] CreateBinaryData()
    {
        using var stream = new MemoryStream();

        using (var writer = new BinaryWriter(
            stream,
            System.Text.Encoding.UTF8,
            leaveOpen: true))
        {
            WriteVector3(writer, 0, 0, 0);
            WriteVector3(writer, 1, 0, 0);
            WriteVector3(writer, 0, 1, 0);

            WriteVector3(writer, 0, 0, 1);
            WriteVector3(writer, 0, 0, 1);
            WriteVector3(writer, 0, 0, 1);

            writer.Write(0f);
            writer.Write(0f);
            writer.Write(1f);
            writer.Write(0f);
            writer.Write(0f);
            writer.Write(1f);

            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)2);
        }

        return stream.ToArray();
    }

    private static void WriteVector3(
        BinaryWriter writer,
        float x,
        float y,
        float z)
    {
        writer.Write(x);
        writer.Write(y);
        writer.Write(z);
    }
}