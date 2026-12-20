using Engine.Core.Math;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Physics.Components;
using Engine.Physics.Shapes;

namespace Engine.Physics.BroadPhase;

public readonly record struct PhysicsColliderProxy(
    EntityId Entity,
    FixedBounds2 Bounds,
    Collider2D Collider)
{
    public Fixed32 WorldSine { get; init; }

    public Fixed32 WorldCosine { get; init; }

    public bool HasCachedRotation { get; init; }

    public FixedVector2 WorldPosition { get; init; }

    public Fixed32 WorldRotation { get; init; }

    internal static bool TryCreate(
        EntityId entity,
        Collider2D collider,
        WorldTransform2D transform,
        out PhysicsColliderProxy proxy)
    {
        proxy = default;

        if (!collider.Enabled)
        {
            return false;
        }

        collider.Validate();

        // The collider is a local copy. Avoid recreating an unchanged polygon.
        if (transform.Scale != FixedVector2.One &&
            !PhysicsColliderScale2D.TryApplyWorldScale(
                ref collider,
                transform.Scale))
        {
            return false;
        }

        var worldPosition =
            collider.GetWorldPosition(
                transform.Position,
                transform.Rotation);

        var bounds =
            collider.GetWorldBounds(
                transform.Position,
                transform.Rotation);

        var hasPolygon =
            collider.Shape.Type == PhysicsShapeType.Polygon;

        proxy = new PhysicsColliderProxy(entity, bounds, collider)
        {
            WorldPosition = worldPosition,
            WorldRotation = transform.Rotation,
            WorldSine = hasPolygon
                ? Fixed32.Sin(transform.Rotation)
                : Fixed32.Zero,
            WorldCosine = hasPolygon
                ? Fixed32.Cos(transform.Rotation)
                : Fixed32.Zero,
            HasCachedRotation = hasPolygon
        };

        return true;
    }

    public FixedVector2 GetWorldPolygonVertex(
        int index)
    {
        var vertex =
            Collider.Shape.Polygon.GetVertex(index);

        if (HasCachedRotation)
        {
            return Rotate(
                vertex,
                WorldSine,
                WorldCosine) +
                WorldPosition;
        }

        return Rotate(
            vertex,
            WorldRotation) +
            WorldPosition;
    }

    private static FixedVector2 Rotate(
        FixedVector2 value,
        Fixed32 angle)
    {
        return Rotate(
            value,
            Fixed32.Sin(angle),
            Fixed32.Cos(angle));
    }

    private static FixedVector2 Rotate(
        FixedVector2 value,
        Fixed32 sine,
        Fixed32 cosine)
    {
        return new FixedVector2(
            value.X * cosine -
            value.Y * sine,

            value.X * sine +
            value.Y * cosine);
    }
}