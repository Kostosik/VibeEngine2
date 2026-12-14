using CoreVector2 = Engine.Core.Math.Vector2;
using CoreVector3 = Engine.Core.Math.Vector3;
using SharpGLTF.Schema2;

namespace Engine.Graphics3D.Models.Import;

internal static class GltfMeshConverter
{
    public static ModelMeshData Convert(Mesh source)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (source.Primitives.Count == 0)
        {
            throw new InvalidDataException(
                "glTF mesh contains no primitives.");
        }

        var primitives = new ModelPrimitiveData[
            source.Primitives.Count];

        for (var i = 0; i < source.Primitives.Count; i++)
        {
            primitives[i] = ConvertPrimitive(
                source.Primitives[i]);
        }

        return new ModelMeshData(
            primitives,
            source.Name);
    }

    private static ModelPrimitiveData ConvertPrimitive(
        MeshPrimitive source)
    {
        var positionAccessor =
            source.GetVertexAccessor("POSITION")
            ?? throw new InvalidDataException(
                "Mesh primitive has no POSITION attribute.");

        var normalAccessor =
            source.GetVertexAccessor("NORMAL");

        if (normalAccessor is null)
        {
            throw new NotSupportedException(
                "Mesh primitive without NORMAL attribute " +
                "is not supported yet.");
        }

        var positions = positionAccessor.AsVector3Array();
        var normals = normalAccessor.AsVector3Array();

        var uvAccessor =
            source.GetVertexAccessor("TEXCOORD_0");

        var textureCoordinates =
            uvAccessor?.AsVector2Array();

        if (positions.Count < 3)
        {
            throw new InvalidDataException(
                "Mesh primitive contains fewer than three vertices.");
        }

        if (normals.Count != positions.Count)
        {
            throw new InvalidDataException(
                "POSITION and NORMAL vertex counts do not match.");
        }

        if (textureCoordinates is not null &&
            textureCoordinates.Count != positions.Count)
        {
            throw new InvalidDataException(
                "POSITION and TEXCOORD_0 vertex counts do not match.");
        }

        // SharpGLTF возвращает треугольники независимо
        // от того, использовался TRIANGLES, STRIP или FAN.
        var triangles = source.GetTriangleIndices().ToArray();

        if (triangles.Length == 0)
        {
            throw new NotSupportedException(
                $"Primitive type {source.DrawPrimitiveType} " +
                "does not contain supported triangles.");
        }

        var vertices = new Vertex3D[positions.Count];

        for (var i = 0; i < vertices.Length; i++)
        {
            var position = positions[i];
            var normal = normals[i];

            var uv = textureCoordinates is null
                ? default
                : textureCoordinates[i];

            vertices[i] = new Vertex3D(
                new CoreVector3(
                    position.X,
                    position.Y,
                    position.Z),
                new CoreVector3(
                    normal.X,
                    normal.Y,
                    normal.Z),
                new CoreVector2(
                    uv.X,
                    uv.Y));
        }

        var indices = new uint[
            checked(triangles.Length * 3)];

        for (var i = 0; i < triangles.Length; i++)
        {
            var triangle = triangles[i];

            ValidateIndex(triangle.A, positions.Count);
            ValidateIndex(triangle.B, positions.Count);
            ValidateIndex(triangle.C, positions.Count);

            indices[i * 3] = (uint)triangle.A;
            indices[i * 3 + 1] = (uint)triangle.B;
            indices[i * 3 + 2] = (uint)triangle.C;
        }

        var geometry = new MeshData(vertices, indices);

        return new ModelPrimitiveData(
            geometry,
            source.Material?.LogicalIndex);
    }

    private static void ValidateIndex(
        int index,
        int vertexCount)
    {
        if (index < 0 || index >= vertexCount)
        {
            throw new InvalidDataException(
                $"Triangle references invalid vertex index {index}.");
        }
    }
}