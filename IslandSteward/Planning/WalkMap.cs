using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <summary>Rules about vnavmesh's saved map of the island. vnavmesh keeps one map per zone and does not notice new buildings, gates and fences.</summary>
public static class WalkMap
{
    /// <summary>Changes whenever something was built that can open or block a way.</summary>
    public static string KeyOf(IslandSnapshot s, ulong character) => string.Join('|', character.ToString("X"), s.VillageLevel, s.Cabin, s.Cropland.Level, s.Pasture.Level,
        string.Join(',', s.Workshops.Select(w => w.Level)), string.Join(',', s.Granaries.Select(g => g.Level)), string.Join(',', s.Landmarks.Select(l => l.Id)));

    /// <summary>
    /// When there is no way to the goal, vnavmesh returns the way to the nearest place it can reach, with the goal itself added at the end.
    /// Following that leads into fences or down a mountain. A whole path has its last two points in the same place.
    /// </summary>
    public static bool IsWhole(IReadOnlyList<Vector3> path)
    {
        if (path.Count < 2)
            return false;
        var step = path[^1] - path[^2];
        return new Vector2(step.X, step.Z).Length() < 1 && Math.Abs(step.Y) < 3;
    }

    /// <summary>A flight was searched from the ground. Without its first few yalms the character does not go back down after taking off.</summary>
    public static List<Vector3> AfterTakeOff(IReadOnlyList<Vector3> path, Vector3 start) =>
        [.. path.Take(path.Count - 1).SkipWhile(p => Vector3.Distance(p, start) < 5), path[^1]];
}
