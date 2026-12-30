namespace Engine.Navigation.Maps;

public interface INavigationMap
{
    bool Contains(
        NavigationCoordinate coordinate);

    bool IsTraversable(
        NavigationCoordinate coordinate);

    float GetTraversalCost(
        NavigationCoordinate coordinate);

    /// <summary>Returns the entry cost only for a present, traversable cell.</summary>
    bool TryGetTraversalCost(NavigationCoordinate coordinate, out float cost)
    {
        if (Contains(coordinate) && IsTraversable(coordinate))
        {
            cost = GetTraversalCost(coordinate);
            return true;
        }

        cost = default;
        return false;
    }
}