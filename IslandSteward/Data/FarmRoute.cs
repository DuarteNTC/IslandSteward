using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace IslandSteward.Data;

public sealed record RoutePoint(float X, float Y, float Z)
{
    public Vector3 Position => new(this.X, this.Y, this.Z);
}

/// <param name="Node">Layout id of what is gathered at the last point. 0 for a place to pass on the way.</param>
/// <param name="Type">Name of the kind of spot, as in PlaceData. Empty for a place to pass.</param>
/// <param name="Ride">On the mount, because the way there is long.</param>
/// <param name="Fly">Through the air. Not set under water, where every way is followed in all directions anyway.</param>
public sealed record RouteStop(uint Node, string Type, bool Ride, bool Fly, List<RoutePoint> Points)
{
    public List<Vector3> Way { get; } = [.. Points.Select(p => p.Position)];
}

/// <summary>
/// A route of Explorer's Icebox, point by point, made by tools/make_farm_routes.py. Its author walked it by hand,
/// so it leads around the rocks that a path straight to the next spot gets stuck on. Every route has at least 11 spots:
/// one comes back after ten others were gathered, so nobody ever waits.
/// </summary>
/// <param name="Name">What it gives, or <see cref="Ground"/>, <see cref="Air"/> or <see cref="Shop"/>. The last one has no stops.</param>
/// <param name="Ride">The way from the base to the first stop is ridden.</param>
/// <param name="Fly">That way is flown. The routes under water also begin like this: the mount flies right into the water.</param>
/// <param name="Start">The way from the arrival point of Isle Return to the first stop.</param>
public sealed record FarmRoute(string Name, bool Ride, bool Fly, List<RoutePoint> Start, List<RouteStop> Stops)
{
    public const string Ground = "On the ground", Air = "By flying", Shop = "Export shop";

    private static List<FarmRoute>? everything;

    /// <summary>The routes to farm on.</summary>
    public static IEnumerable<FarmRoute> All => Everything.Where(r => r.Stops.Count > 0);

    public static List<Vector3> ShopWay => Everything.First(r => r.Name == Shop).StartWay;

    public List<Vector3> StartWay { get; } = [.. Start.Select(p => p.Position)];

    public bool NeedsFlying => this.Fly || this.Stops.Any(s => s.Fly);

    private static List<FarmRoute> Everything => everything ??= Resources.Read<List<FarmRoute>>("farm-routes.json");
}
