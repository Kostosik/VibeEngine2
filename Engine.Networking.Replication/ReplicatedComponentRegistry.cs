using Engine.Serialization.Binary;
using System.Buffers;

namespace Engine.Networking.Replication;

public sealed class ReplicatedComponentRegistry
{
    private readonly Dictionary<
        string,
        Entry> _byId = new(StringComparer.Ordinal);

    private readonly Dictionary<Type,Entry> _byType = new();
    private readonly List<Entry> _orderedEntries = new();
    public IReadOnlyCollection<string> Ids => _byId.Keys;
    internal Dictionary<string, Entry>.ValueCollection Entries => _byId.Values;
    internal List<Entry>.Enumerator GetOrderedEnumerator()
    {
        return _orderedEntries.GetEnumerator();
    }
    public void Register<T>(
        string id,
        IBinarySerializer<T> serializer)
        where T : struct
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            id);

        ArgumentNullException.ThrowIfNull(
            serializer);

        if (_byId.ContainsKey(
                id))
        {
            throw new InvalidOperationException(
                $"Replicated component ID '{id}' is already registered.");
        }

        var type =
            typeof(T);

        if (type == typeof(NetworkIdentity))
        {
            throw new InvalidOperationException(
                "NetworkIdentity is managed by the " +
                "replication lifecycle and cannot be " +
                "registered as a replicated component.");
        }

        if (_byType.ContainsKey(
                type))
        {
            throw new InvalidOperationException(
                $"Replicated component type '{type.FullName}' is already registered.");
        }

        var entry =
            new Entry<T>(
                id,
                serializer);

        _byId.Add(
            id,
            entry);

        _byType.Add(
            type,
            entry);

        _orderedEntries.Add(entry);

        _orderedEntries.Sort(
            static (left, right) =>
                string.CompareOrdinal(
                    left.Id,
                    right.Id));
    }

    public Entry GetById(
        string id)
    {
        if (!_byId.TryGetValue(
                id,
                out var entry))
        {
            throw new InvalidDataException(
                $"No replicated component is registered for ID '{id}'.");
        }

        return entry;
    }

    public Entry GetByType(
        Type type)
    {
        if (!_byType.TryGetValue(
                type,
                out var entry))
        {
            throw new InvalidOperationException(
                $"No replicated component is registered for type '{type.FullName}'.");
        }

        return entry;
    }

    internal abstract class PreparedComponent
    {
        public abstract void Apply(
            Engine.ECS.World world,
            Engine.ECS.Entities.EntityId entity);

        public abstract void Clear();
    }

    private sealed class PreparedComponent<T> :
        PreparedComponent
        where T : struct
    {
        private T _value;

        public void SetValue(T value)
        {
            _value = value;
        }

        public override void Apply(
            Engine.ECS.World world,
            Engine.ECS.Entities.EntityId entity)
        {
            if (world.Has<T>(entity))
            {
                world.Get<T>(entity) = _value;
            }
            else
            {
                world.Add(entity, _value);
            }
        }

        public override void Clear()
        {
            _value = default;
        }
    }

    public abstract class Entry
    {
        public abstract string Id { get; }

        public abstract Type ComponentType { get; }

        public abstract bool Has(
    Engine.ECS.World world,
    Engine.ECS.Entities.EntityId entity);

        internal abstract void Prepare(
            ReadOnlySpan<byte> payload,
            SerializationContext context,
            ReplicationApplyWorkspace workspace);

        public abstract byte[] Capture(
            Engine.ECS.World world,
            Engine.ECS.Entities.EntityId entity,
            SerializationContext context);

        internal abstract byte[] Capture(
    Engine.ECS.World world,
    Engine.ECS.Entities.EntityId entity,
    SerializationContext context,
    ArrayBufferWriter<byte>? buffer);

        public abstract void Apply(
            Engine.ECS.World world,
            Engine.ECS.Entities.EntityId entity,
            ReadOnlySpan<byte> payload,
            SerializationContext context);

        public abstract void Remove(
    Engine.ECS.World world,
    Engine.ECS.Entities.EntityId entity);

        public abstract void Validate(
    ReadOnlySpan<byte> payload,
    SerializationContext context);
    }

    public sealed class Entry<T> :
        Entry
        where T : struct
    {
        private readonly IBinarySerializer<T> _serializer;

        public override bool Has(
    Engine.ECS.World world,
    Engine.ECS.Entities.EntityId entity)
        {
            return world.Has<T>(entity);
        }

        internal override void Prepare(
            ReadOnlySpan<byte> payload,
            SerializationContext context,
            ReplicationApplyWorkspace workspace)
        {
            var value = BinarySerializer.Deserialize(
                payload,
                _serializer,
                context);

            if (!workspace.TryGetPrepared(
                    this,
                    out var prepared))
            {
                prepared = new PreparedComponent<T>();

                workspace.RegisterPrepared(
                    this,
                    prepared);
            }

            var typed = (PreparedComponent<T>)prepared;

            workspace.PreparedComponents.Add(typed);

            typed.SetValue(value);
        }

        public Entry(
            string id,
            IBinarySerializer<T> serializer)
        {
            Id =
                id;

            _serializer =
                serializer;
        }



        public override string Id { get; }

        public override Type ComponentType =>
            typeof(T);

        internal IBinarySerializer<T> Serializer =>
            _serializer;

        public override void Validate(
    ReadOnlySpan<byte> payload,
    SerializationContext context)
        {
            BinarySerializer.Deserialize(
                payload,
                _serializer,
                context);
        }

        public override byte[] Capture(
            Engine.ECS.World world,
            Engine.ECS.Entities.EntityId entity,
            SerializationContext context)
        {
            return Capture(
                world,
                entity,
                context,
                buffer: null);
        }

        internal override byte[] Capture(
            Engine.ECS.World world,
            Engine.ECS.Entities.EntityId entity,
            SerializationContext context,
            ArrayBufferWriter<byte>? buffer)
        {
            if (!world.Has<T>(entity))
            {
                throw new InvalidOperationException(
                    $"Entity '{entity}' does not contain " +
                    $"replicated component '{typeof(T).FullName}'.");
            }

            var value = world.GetReadOnly<T>(entity);

            return buffer is null
                ? BinarySerializer.Serialize(
                    value,
                    _serializer,
                    context)
                : BinarySerializer.Serialize(
                    value,
                    _serializer,
                    context,
                    buffer);
        }


        public override void Remove(
    Engine.ECS.World world,
    Engine.ECS.Entities.EntityId entity)
        {
            if (world.Has<T>(entity))
            {
                world.Remove<T>(entity);
            }
        }

        public override void Apply(
            Engine.ECS.World world,
            Engine.ECS.Entities.EntityId entity,
            ReadOnlySpan<byte> payload,
            SerializationContext context)
        {
            var value = BinarySerializer.Deserialize(
                payload,
                _serializer,
                context);

            if (world.Has<T>(entity))
            {
                world.Get<T>(entity) = value;
            }
            else
            {
                world.Add(entity, value);
            }
        }
    }

    internal bool TryGetById(
    string id,
    out Entry entry) =>
    _byId.TryGetValue(id, out entry!);

    internal bool TryGetByType(
        Type componentType,
        out Entry entry) =>
        _byType.TryGetValue(componentType, out entry!);
}