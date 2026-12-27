using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace IslandSteward.Data;

public sealed record RoutePoint(float X, float Y, float Z)
{
    public Vector3 Position => new(this.X, this.Y, this.Z);
}

/// <param name="Node">Layout id of what is gathered at the last point. 0 for a place to pass on the way.</param>
/// <param name="Ride">On the mount, because the way there is long.</param>
public sealed record RouteStop(uint Node, bool Ride, List<RoutePoint> Points)
{
    public List<Vector3> Way { get; } = [.. Points.Select(p => p.Position)];
}

/// <summary>
/// An EXP route of Explorer's Icebox, point by point, made by tools/make_farm_routes.py. Its author walked it by hand,
/// so it leads around the rocks that a path straight to the next spot gets stuck on.
/// </summary>
/// <param name="Name">Name of the FarmLoop, or <see cref="Shop"/> for the way to the export shop, which has no stops.</param>
/// <param name="Fly">The way from the base to the first stop is flown.</param>
/// <param name="Start">The way from the arrival point of Isle Return to the first stop.</param>
public sealed record FarmRoute(string Name, bool Fly, List<RoutePoint> Start, List<RouteStop> Stops)
{
    public const string Shop = "Export shop";

    public List<Vector3> StartWay { get; } = [.. Start.Select(p => p.Position)];

    public static List<FarmRoute> Load() => Resources.Read<List<FarmRoute>>("farm-routes.json");
}
