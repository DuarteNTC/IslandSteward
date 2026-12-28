using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <summary>Rules about vnavmesh's saved map of the island. vnavmesh keeps one map per zone and does not notice new buildings, gates and fences.</summary>
public static class WalkMap
{
    /// <summary>
    /// Changes whenever something was finished that can open or block a way. The game already gives the new level while
    /// a building is still under construction, so until then the level before counts.
    /// </summary>
    public static string KeyOf(IslandSnapshot s, ulong character) => string.Join('|', character.ToString("X"), s.VillageLevel, s.Cabin, Finished(s.Cropland), Finished(s.Pasture),
        string.Join(',', s.Workshops.Select(Finished)), string.Join(',', s.Granaries.Select(Finished)), string.Join(',', s.Landmarks.Select(l => l.Constructing ? 0 : l.Id)));

    /// <summary>
    /// Whether the map must be made again before the first step: there is none for this character's island yet, or the player asked for a new one.
    /// </summary>
    public static bool IsMissing(string madeFor, string now) => now.Length > 0 && madeFor.Split('|')[0] != now.Split('|')[0];

    /// <summary>
    /// Something was finished since the map was made. Most ways stay the same then, and making the map takes 15 seconds in which the game stutters,
    /// so it is only made again once a way turns out to be closed or the character gets stuck.
    /// </summary>
    public static bool IsOld(string madeFor, string now) => now.Length > 0 && madeFor != now;

    private static int Finished(BuildingState building) => building.Constructing ? building.Level - 1 : building.Level;

    /// <summary>
    /// When there is no way to the goal, vnavmesh returns the way to the nearest place it can reach, with the goal itself added at the end.
    /// Following that leads into fences or down a mountain. A whole path has its last two points in the same place.
    /// </summary>
    /// <param name="reach">How far from the goal is close enough, for someone behind a counter for example.</param>
    public static bool IsWhole(IReadOnlyList<Vector3> path, float reach = 1)
    {
        if (path.Count < 2)
            return false;
        var step = path[^1] - path[^2];
        return new Vector2(step.X, step.Z).Length() < reach && Math.Abs(step.Y) < 3;
    }

    /// <summary>What is left of a fixed way for someone who stands somewhere along it.</summary>
    public static List<Vector3> Rest(IReadOnlyList<Vector3> way, Vector3 here)
    {
        var next = 0;
        var nearest = Vector3.Distance(way[0], here);
        for (var i = 1; i < way.Count; i++)
        {
            var (a, b) = (way[i - 1], way[i]);
            var length = Vector3.DistanceSquared(a, b);
            var along = length == 0 ? 0 : Math.Clamp(Vector3.Dot(here - a, b - a) / length, 0, 1);
            var distance = Vector3.Distance(Vector3.Lerp(a, b, along), here);
            if (distance >= nearest)
                continue;
            nearest = distance;
            next = i;
        }

        return [.. way.Skip(next)];
    }

    /// <summary>A flight was searched from the ground. Without its first few yalms the character does not go back down after taking off.</summary>
    public static List<Vector3> AfterTakeOff(IReadOnlyList<Vector3> path, Vector3 start) =>
        [.. path.Take(path.Count - 1).SkipWhile(p => Vector3.Distance(p, start) < 5), path[^1]];
}
