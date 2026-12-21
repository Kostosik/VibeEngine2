using Engine.ECS.Entities;

namespace Engine.Worlds.Spatial;

public readonly ref struct SpatialReadOnlyQueryItem<T>
    where T : struct
{
    private readonly ref readonly T _component;

    internal SpatialReadOnlyQueryItem(
        EntityId entity,
        ref readonly T component)
    {
        Entity = entity;
        _component = ref component;
    }

    public EntityId Entity { get; }

    public ref readonly T Component =>
        ref _component;
}
