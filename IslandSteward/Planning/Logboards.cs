namespace IslandSteward.Planning;

/// <summary>Object ids of the signs where buildings are upgraded and finished.</summary>
public static class Logboards
{
    public const uint Cabin = 2013004;

    /// <param name="place">Row in MJIBuildingPlace.</param>
    public static uint? OfBuilding(int place) => place switch { >= 1 and <= 5 => 2013004u + (uint)place, 6 => Cabin, 7 => 2013437u, _ => null };

    /// <param name="plot">Landmark plot, from 0.</param>
    public static uint? OfLandmark(int plot) => plot switch { >= 0 and <= 3 => 2013010u + (uint)plot, 4 => 2013438u, _ => null };
}
