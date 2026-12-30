namespace Engine.Navigation.Pathfinding;

public sealed class NavigationPath
{
    public NavigationPath(
        IReadOnlyList<NavigationCoordinate> coordinates,
        double totalCost)
    {
        ArgumentNullException.ThrowIfNull(
            coordinates);

        if (coordinates.Count == 0)
        {
            throw new ArgumentException(
                "Navigation path cannot be empty.",
                nameof(coordinates));
        }

        if (double.IsNaN(totalCost) ||
            double.IsInfinity(totalCost) ||
            totalCost < 0.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(totalCost));
        }

        Coordinates =
            Array.AsReadOnly(coordinates.ToArray());

        TotalCost =
            totalCost;
    }

    public IReadOnlyList<NavigationCoordinate> Coordinates { get; }

    /// <summary>Accumulated entry cost expressed as a double; the exact sum may be rounded.</summary>
    public double TotalCost { get; }
}