namespace Engine.Navigation.Maps;

/// <summary>A map providing consistent, versioned read access.</summary>
public interface IVersionedNavigationMap : INavigationMap
{
    NavigationMapRevision Revision { get; }

    /// <summary>Acquire and release on the same thread. Use the existing scope for
    /// nested searches; acquiring a second scope or mutating the map while holding
    /// it is not supported. Do not wait for work that needs its write access.
    /// Registered chunk grids use their owning map scope, not a standalone scope.</summary>
    INavigationMapReadScope AcquireRead(CancellationToken cancellationToken = default);
}

public interface INavigationMapReadScope : INavigationMap, IDisposable
{
    NavigationMapRevision Revision { get; }

    /// <summary>True only when every traversal cost in this read scope is exactly 1.</summary>
    bool UsesUnitTraversalCosts => false;
}
