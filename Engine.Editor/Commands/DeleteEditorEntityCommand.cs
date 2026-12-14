using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Editor.Documents;
using Engine.Editor.Entities;
using Engine.Editor.Inspection;
using Engine.Worlds.Spatial;

namespace Engine.Editor.Commands;

public sealed class DeleteEditorEntityCommand : IEditorCommand
{
    private readonly EditorDocument _document;
    private readonly EditorEntityReference _reference;
    private List<(EntityId Entity, LocalTransform2D LocalTransform)>? _children;
    private WorldPosition _position;
    private bool _hadSpatialPosition;

    private List<(Type Type, object Value)>? _components;
    private bool _captured;
    private bool _wasSelected;
    public DeleteEditorEntityCommand(
        EditorDocument document,
        EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (!document.World.EcsWorld.Exists(entity))
        {
            throw new InvalidOperationException(
                $"Entity {entity.Index} does not exist.");
        }

        _document = document;

        _reference =
            document.GetEntityReference(entity);
    }

    public EditorEntityReference Reference =>
        _reference;

    public EntityId Entity =>
        _reference.Entity;

    public void Execute()
    {
        if (!_captured)
        {
            Capture();
            _captured = true;
        }

        if (!_reference.IsAlive)
        {
            throw new InvalidOperationException(
                "Editor entity reference is not alive.");
        }

        DetachChildren();

        if (_hadSpatialPosition)
        {
            _document.World.SpatialEntities.DestroyEntity(
                _reference.Entity);
        }
        else
        {
            _document.World.EcsWorld.DestroyEntity(
                _reference.Entity);
        }

        _document.InvalidateEntityReference(_reference);
        _document.RefreshTransforms();
    }

    private void DetachChildren()
    {
        if (_children is null)
        {
            return;
        }

        var ecs = _document.World.EcsWorld;

        // Перед отсоединением получаем актуальные мировые трансформы.
        _document.RefreshTransforms();

        foreach (var childState in _children)
        {
            var child = childState.Entity;

            if (!ecs.Exists(child) ||
                !ecs.Has<TransformParent2D>(child))
            {
                continue;
            }

            if (ecs.Get<TransformParent2D>(child).Parent !=
                _reference.Entity)
            {
                continue;
            }

            var worldTransform =
                ecs.Get<WorldTransform2D>(child);

            var localTransform =
                ecs.Get<LocalTransform2D>(child);

            // После удаления родителя локальный Transform
            // должен соответствовать прежнему мировому.
            localTransform.Position = worldTransform.Position;
            localTransform.Rotation = worldTransform.Rotation;
            localTransform.Scale = worldTransform.Scale;

            ecs.Get<LocalTransform2D>(child) =
                localTransform;

            ecs.Remove<TransformParent2D>(child);
        }
    }

    public void Undo()
    {
        if (!_captured)
        {
            throw new InvalidOperationException(
                "Entity state has not been captured.");
        }

        var entity =
            _hadSpatialPosition
                ? _document.World.SpatialEntities.CreateEntity(
                    _position)
                : _document.World.EcsWorld.CreateEntity();

        _document.RemapEntityReference(
            _reference,
            entity);

        if (_components is null)
        {
            return;
        }

        foreach (var component in _components)
        {
            EcsComponentAccessor.Add(
                _document.World,
                entity,
                component.Type,
                component.Value);
        }

        if (_children is null)
        {
            return;
        }

        foreach (var childState in _children)
        {
            var child = childState.Entity;
            var ecs = _document.World.EcsWorld;

            if (!ecs.Exists(child))
            {
                continue;
            }

            if (ecs.Has<LocalTransform2D>(child))
            {
                ecs.Get<LocalTransform2D>(child) =
                    childState.LocalTransform;
            }
            else
            {
                ecs.Add(
                    child,
                    childState.LocalTransform);
            }

            if (!ecs.Has<TransformParent2D>(child))
            {
                ecs.Add(
                    child,
                    new TransformParent2D(entity));

                continue;
            }

            ref var parent =
                ref ecs.Get<TransformParent2D>(child);

            parent.Parent = entity;
        }
        if (_wasSelected)
        {
            _document.EntitySelection.Set(
                entity);
        }
        _document.RefreshTransforms();
    }

    private void Capture()
    {
        _wasSelected =
    _document.EntitySelection.Contains(
        _reference.Entity);

        _hadSpatialPosition =
            _document.World.SpatialEntities.Contains(
                _reference.Entity);

        if (_hadSpatialPosition)
        {
            _position =
                _document.World.SpatialEntities.GetPosition(
                    _reference.Entity);
        }

        _components =
            _document.World.EcsWorld.Inspector
                .GetComponentTypes(
                    _reference.Entity)
                .Where(
                    static type =>
                        type !=
                        typeof(WorldPositionComponent))
                .Select(
                    type =>
                    {
                        if (!_document.World.EcsWorld.Inspector
                                .TryGetComponent(
                                    _reference.Entity,
                                    type,
                                    out var value) ||
                            value is null)
                        {
                            throw new InvalidOperationException(
                                $"Failed to capture component '{type.Name}'.");
                        }

                        return (type, value);
                    })
                .ToList();

        _children =
            _document.World.EcsWorld.Inspector
                .GetEntities()
                .Where(
                    child =>
                        child != _reference.Entity &&
                        _document.World.EcsWorld.Has<TransformParent2D>(
                            child) &&
                        _document.World.EcsWorld.Get<TransformParent2D>(
                            child).Parent == _reference.Entity)
                .Select(
                    child => (
                        Entity: child,
                        LocalTransform:
                            _document.World.EcsWorld.Get<LocalTransform2D>(
                                child)))
                .ToList();
    }
}