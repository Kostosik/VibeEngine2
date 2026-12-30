namespace Engine.Navigation.Pathfinding;

public readonly record struct NavigationQueryStatistics(
    int Work,
    int ExpandedNodes,
    int PeakFrontier);
