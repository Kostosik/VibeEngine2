using System.Runtime.CompilerServices;

namespace Engine.Navigation.Maps;

/// <summary>Identifies one revision of one map, or an unknown revision.</summary>
public readonly struct NavigationMapRevision : IEquatable<NavigationMapRevision>
{
    private readonly object? _identity;

    public NavigationMapRevision(object identity, ulong version)
    {
        ArgumentNullException.ThrowIfNull(identity);
        _identity = identity;
        Version = version;
    }

    public ulong Version { get; }

    public bool IsKnown => _identity is not null;

    public bool Equals(NavigationMapRevision other) =>
        ReferenceEquals(_identity, other._identity) && Version == other.Version;

    public override bool Equals(object? obj) =>
        obj is NavigationMapRevision other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(_identity is null ? 0 : RuntimeHelpers.GetHashCode(_identity), Version);

    public static bool operator ==(NavigationMapRevision left, NavigationMapRevision right) =>
        left.Equals(right);

    public static bool operator !=(NavigationMapRevision left, NavigationMapRevision right) =>
        !left.Equals(right);
}
