using Engine.Core.Math;
using Engine.Physics.Queries;

namespace Engine.Physics.Motion;

/// <summary>Why a bounded motion resolution ended.</summary>
public enum PhysicsMotionStopReason2D
{
    Completed,
    Blocked,
    StartedOverlapping,
    NoProgress,
    IterationLimit
}

/// <summary>Resolved world-space position and contacts; does not modify ECS state.</summary>
public readonly record struct PhysicsMotionResult2D(
    FixedVector2 Position,
    FixedVector2 Translation,
    int HitCount,
    PhysicsShapeCastHit2D LastHit,
    PhysicsMotionStopReason2D StopReason);
