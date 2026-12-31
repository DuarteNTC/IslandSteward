using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace IslandSteward.Planning;

/// <summary>Rules about ways over the island.</summary>
public static class WalkMap
{
    /// <summary>
    /// Whether a way that was found leads to its goal. MappingTheRealm gives no points at all if there is no way,
    /// but it can move a goal by some yalms to the nearest place that is free.
    /// </summary>
    public static bool Reaches(IReadOnlyList<Vector3> path, Vector3 goal)
    {
        if (path.Count == 0)
            return false;
        var off = goal - path[^1];
        return new Vector2(off.X, off.Z).Length() < 1 && Math.Abs(off.Y) < 3;
    }

    /// <summary>
    /// Places around someone who cannot be reached, behind a counter for example. The nearest to the character comes first.
    /// </summary>
    public static IEnumerable<Vector3> Around(Vector3 center, float distance, Vector3 from) =>
        Enumerable.Range(0, 8)
            .Select(i => i * MathF.PI / 4)
            .Select(angle => center + new Vector3(MathF.Cos(angle) * distance, 0, MathF.Sin(angle) * distance))
            .OrderBy(p => Vector3.DistanceSquared(p, from));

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

    /// <summary>
    /// The same flight, but up and over whatever stands in its way. MappingTheRealm leaves the buildings of the player out of its map
    /// for flying, so its flights can lead right through them. Null if there is no way over them either.
    /// </summary>
    /// <param name="isFree">Whether nothing is between two points.</param>
    public static List<Vector3>? OverBuildings(Vector3 start, IReadOnlyList<Vector3> path, Func<Vector3, Vector3, bool> isFree)
    {
        var goal = path[^1];
        start += new Vector3(0, 2, 0); // the character has just taken off
        var way = new List<Vector3>();
        var from = start;
        foreach (var to in path)
        {
            if (IsFree(from, to))
                way.Add(to);
            else if (Over(from, to) is { } over)
                way.AddRange(over);
            else
                return Over(start, goal);
            from = to;
        }

        return way;

        // The ground around the goal is no obstacle, so the last yalms before it do not count.
        bool IsFree(Vector3 a, Vector3 b)
        {
            const float landing = 3;
            var length = Vector3.Distance(a, b);
            if (b == goal)
                return length <= landing || isFree(a, Vector3.Lerp(a, b, 1 - (landing / length)));
            return length < 0.1f || isFree(a, b);
        }

        List<Vector3>? Over(Vector3 a, Vector3 b)
        {
            foreach (var height in (float[])[4, 8, 12, 18, 25, 35, 50])
            {
                var top = Math.Max(a.Y, b.Y) + height;
                var up = a with { Y = top };
                if (!IsFree(a, up))
                    return null;

                var above = b with { Y = top };
                if (IsFree(up, above) && IsFree(above, b))
                    return [up, above, b];
                if (b != goal)
                    continue;

                // Under a roof the goal can only be reached from the side: down next to it, then in below the roof.
                foreach (var beside in Around(b + new Vector3(0, 2, 0), 8, a))
                {
                    above = beside with { Y = top };
                    if (IsFree(up, above) && IsFree(above, beside) && IsFree(beside, b))
                        return [up, above, beside, b];
                }
            }

            return null;
        }
    }
}
