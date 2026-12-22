using Engine.Core.Math;
using Engine.ECS.Entities;

namespace Engine.Physics.Queries;

/// <summary>Result of a translational shape cast against a stationary collider.</summary>
public readonly record struct PhysicsShapeCastHit2D(
    EntityId Entity,
    FixedVector2 Normal,
    Fixed32 Fraction,
    Fixed32 SafeFraction,
    FixedVector2 SafeTranslation,
    bool StartedOverlapping);
