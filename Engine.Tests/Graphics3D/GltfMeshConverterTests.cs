using System.Text.Json;
using Engine.Graphics3D.Models.Import;
using SharpGLTF.Schema2;

namespace Engine.Tests.Graphics3D;

public sealed class GltfMeshConverterTests
{
    [Fact]
    public void Convert_MapsMeshPrimitiveToModelMeshData()
    {
        var root = CreateTestDirectory();

        try
        {
            var filePath = CreateGltfFile(
                root,
                includeNormals: true);

            var model = ModelRoot.Load(filePath);
            var sourceMesh = Assert.Single(model.LogicalMeshes);

            var result = GltfMeshConverter.Convert(sourceMesh);

            Assert.Equal("Triangle", result.Name);
            Assert.Equal(1, result.PrimitiveCount);

            var primitive = Assert.Single(
                result.Primitives.ToArray());

            Assert.Equal(0, primitive.MaterialIndex);

            var geometry = primitive.Geometry;

            Assert.Equal(3, geometry.VertexCount);
            Assert.Equal(3, geometry.IndexCount);
            Assert.Equal(1, geometry.TriangleCount);

            Assert.Equal(
                new uint[] { 0, 1, 2 },
                geometry.Indices.ToArray());

            var vertex = geometry.Vertices.Span[0];

            Assert.Equal(1f, vertex.Position.X);
            Assert.Equal(2f, vertex.Position.Y);
            Assert.Equal(3f, vertex.Position.Z);

            Assert.Equal(0f, vertex.Normal.X);
            Assert.Equal(0f, vertex.Normal.Y);
            Assert.Equal(1f, vertex.Normal.Z);

            Assert.Equal(0.25f, vertex.TextureCoordinate.X);
            Assert.Equal(0.5f, vertex.TextureCoordinate.Y);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Convert_RejectsPrimitiveWithoutNormals()
    {
        var root = CreateTestDirectory();

        try
        {
            var filePath = CreateGltfFile(
                root,
                includeNormals: false);

            var model = ModelRoot.Load(filePath);
            var sourceMesh = Assert.Single(model.LogicalMeshes);

            Assert.Throws<NotSupportedException>(
                () => GltfMeshConverter.Convert(sourceMesh));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTestDirectory()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString());

        Directory.CreateDirectory(root);

        return root;
    }

    private static string CreateGltfFile(
        string root,
        bool includeNormals)
    {
        var binaryData = CreateBinaryData();

        var attributes = new Dictionary<string, int>
        {
            ["POSITION"] = 0,
            ["TEXCOORD_0"] = 2
        };

        if (includeNormals)
        {
            attributes["NORMAL"] = 1;
        }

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
                    nodes = new[] { 0 }
                }
            },

            nodes = new[]
            {
                new
                {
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
                            attributes,
                            indices = 3,
                            material = 0
                        }
                    }
                }
            },

            materials = new[]
            {
                new Dictionary<string, object>()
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
                    min = new[] { 1f, 2f, 3f },
                    max = new[] { 7f, 8f, 9f }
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
            // POSITION: 3 * Vector3
            WriteVector3(writer, 1f, 2f, 3f);
            WriteVector3(writer, 4f, 5f, 6f);
            WriteVector3(writer, 7f, 8f, 9f);

            // NORMAL: 3 * Vector3
            WriteVector3(writer, 0f, 0f, 1f);
            WriteVector3(writer, 0f, 0f, 1f);
            WriteVector3(writer, 0f, 0f, 1f);

            // TEXCOORD_0: 3 * Vector2
            writer.Write(0.25f);
            writer.Write(0.5f);

            writer.Write(1f);
            writer.Write(0f);

            writer.Write(0f);
            writer.Write(1f);

            // Indices: 3 * ushort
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