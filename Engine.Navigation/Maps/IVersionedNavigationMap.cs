namespace Engine.Navigation.Maps;

/// <summary>A map providing consistent, versioned read access.</summary>
public interface IVersionedNavigationMap : INavigationMap
{
    NavigationMapRevision Revision { get; }

    /// <summary>Acquire and release on the same thread. Do not mutate the map
    /// or wait for work that needs its write access while holding the scope.</summary>
    INavigationMapReadScope AcquireRead(CancellationToken cancellationToken = default);
}

public interface INavigationMapReadScope : INavigationMap, IDisposable
{
    NavigationMapRevision Revision { get; }

    /// <summary>True only when every traversal cost in this read scope is exactly 1.</summary>
    bool UsesUnitTraversalCosts => false;
}
