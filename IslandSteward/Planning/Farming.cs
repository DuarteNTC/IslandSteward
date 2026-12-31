using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <summary>Saved as a number, so new ones go to the end.</summary>
public enum FarmEnd { NextRank, Hour, Stop, Time }

/// <summary>What happens once farming has reached its end. Saved as a number too.</summary>
public enum FarmAfter { Nothing, LogOut, CloseGame, ShutDown }

/// <summary>What the player chose on the farm page. Saved with the settings.</summary>
public sealed class FarmSettings
{
    /// <summary>The route on the mountain top instead of the one on the ground.</summary>
    public bool Air { get; set; }

    /// <summary>Name of another route to farm EXP on, instead of these two.</summary>
    public string? Route { get; set; }

    public FarmEnd End { get; set; }

    /// <summary>How long to farm with FarmEnd.Time.</summary>
    public int Minutes { get; set; } = 120;

    public FarmAfter After { get; set; }

    /// <summary>Export what fills up. Off by default, because it cannot be undone.</summary>
    public bool Sell { get; set; }

    /// <summary>How many of each item stay when selling.</summary>
    public int Keep { get; set; } = 200;

    /// <summary>Items to farm, and the stock to farm them up to.</summary>
    public Dictionary<string, int> Items { get; set; } = [];
}

/// <summary>Rules for farming on the routes in Data.FarmRoute.</summary>
public static class Farming
{
    /// <summary>With fewer spots than this a round does not bring back its first one: that takes ten others.</summary>
    public const int FewestSpots = 11;

    private const float FootSpeed = 6, MountSpeed = 10, FlySpeed = 20, SecondsPerSpot = 4;

    public const int MostMinutes = (24 * 60) - 1;

    /// <summary>How long to farm, or null if something else ends it.</summary>
    public static TimeSpan? Limit(FarmSettings settings) => settings.End switch
    {
        FarmEnd.Hour => TimeSpan.FromHours(1),
        FarmEnd.Time => TimeSpan.FromMinutes(Math.Clamp(settings.Minutes, 1, MostMinutes)),
        _ => null,
    };

    public static string TimeText(int minutes) => FormattableString.Invariant($"{minutes / 60:00}:{minutes % 60:00}");

    /// <summary>Reads hh:mm. Also takes 1:30, 0130 and a bare number of hours. Null if it is no time from 00:01 to 23:59.</summary>
    public static int? ParseTime(string text)
    {
        text = text.Trim();
        var parts = text.Split(':');
        if (parts.Length == 1 && text.Length is 3 or 4)
            parts = [text[..^2], text[^2..]];
        if (parts.Length > 2 || parts.Any(p => p.Length is 0 or > 2 || !p.All(char.IsAsciiDigit)))
            return null;
        var (hours, minutes) = (int.Parse(parts[0]), parts.Length == 2 ? int.Parse(parts[1]) : 0);
        return minutes < 60 && (hours * 60) + minutes is >= 1 and <= MostMinutes and var total ? total : null;
    }

    public static string TimeLeft(TimeSpan left)
    {
        var minutes = Math.Max(0, (int)Math.Ceiling(left.TotalMinutes));
        return minutes >= 60 ? $"{minutes / 60} h {minutes % 60} min left" : $"{minutes} min left";
    }

    public static FarmRoute Chosen(FarmSettings settings) =>
        FarmRoute.All.FirstOrDefault(r => r.Name == settings.Route) ?? FarmRoute.All.First(r => r.Name == (settings.Air ? FarmRoute.Air : FarmRoute.Ground));

    /// <summary>What a stop gives. Empty for a place to pass.</summary>
    public static IEnumerable<ItemInfo> ItemsAt(RouteStop stop, IslandData data) => stop.Node == 0 ? [] : data.Items.Where(i => i.Nodes.Contains(stop.Type));

    /// <summary>The spots where the player has the rank and the tool for something.</summary>
    public static List<RouteStop> Usable(FarmRoute route, IslandSnapshot s, IslandData data)
    {
        var open = route.Stops.Where(r => r.Node != 0).Select(r => r.Type).Distinct()
            .Where(t => Gathering.CanReach(s, t, data) && data.Items.Any(i => i.Nodes.Contains(t) && Gathering.Missing(s, i, data).Count == 0)).ToHashSet();
        return [.. route.Stops.Where(r => open.Contains(r.Type))];
    }

    /// <summary>What the player still needs for a route, or null if it is open.</summary>
    public static string? Lacks(FarmRoute route, IslandSnapshot s, IslandData data)
    {
        if (route.NeedsFlying && !s.CanFly)
            return "Needs flying. " + Flying.Describe(s).Replace("Not yet. ", string.Empty);
        var usable = Usable(route, s, data);
        if (usable.Count >= FewestSpots)
            return null;
        var first = route.Stops.First(r => r.Node != 0 && !usable.Contains(r));
        var needs = ItemsAt(first, data).Select(i => Gathering.Missing(s, i, data)).Where(m => m.Count > 0).MinBy(m => m.Count)![0].Text;
        return "Needs " + (needs.StartsWith("The ") ? "the " + needs[4..] : needs.Replace("Sanctuary rank", "rank"));
    }

    /// <summary>
    /// Fixed ways between the floors of the cave, one up and one down. The map of MappingTheRealm has a gap at that ramp.
    /// </summary>
    public static IEnumerable<RouteStop> Ramps(IslandData data) =>
        FarmRoute.All.Where(r => Kind(r, data) == "in the cave").SelectMany(r => r.Stops).Where(s => !s.Fly && s.Way.Max(p => p.Y) - s.Way.Min(p => p.Y) > 10);

    /// <summary>The open route that comes closest to a place in the cave, and the number of its stop there. Null if none is open.</summary>
    public static (FarmRoute Route, int Stop)? WayIntoCave(Vector3 place, IslandSnapshot s, IslandData data) =>
        FarmRoute.All.Where(r => Kind(r, data) == "in the cave" && Lacks(r, s, data) == null)
            .SelectMany(r => r.Stops.Select((stop, i) => (Route: r, Stop: i, Distance: Vector3.Distance(stop.Way[^1], place))))
            .OrderBy(w => w.Distance).Select(w => ((FarmRoute, int)?)(w.Route, w.Stop)).FirstOrDefault();

    /// <summary>Where a route leads, for the player.</summary>
    public static string Kind(FarmRoute route, IslandData data)
    {
        var items = route.Stops.SelectMany(r => ItemsAt(r, data)).ToList();
        return items.Any(Gathering.OnlyUnderWater) ? "under water" : items.Any(i => i.Cave) ? "in the cave" : route.NeedsFlying ? "flying" : "on the ground";
    }

    /// <summary>
    /// The route that gathers the most wanted items per minute until the first of them is complete, or null if none gives any.
    /// Spots with an item the pouch has no room for do not count.
    /// </summary>
    public static FarmRoute? Best(IReadOnlyDictionary<string, int> lacking, IslandSnapshot s, IslandData data, IEnumerable<FarmRoute> routes)
    {
        FarmRoute? best = null;
        var most = 0f;
        foreach (var route in routes.Where(r => Lacks(r, s, data) == null))
        {
            var spots = Usable(route, s, data).Where(r => ItemsAt(r, data).All(i => s.Stock.GetValueOrDefault(i.Id) < Chores.StackSize)).ToList();
            var hits = spots.SelectMany(r => ItemsAt(r, data)).Where(i => lacking.ContainsKey(i.Name) && Gathering.Missing(s, i, data).Count == 0)
                .GroupBy(i => i.Name).ToDictionary(g => g.Key, g => g.Count());
            if (spots.Count < FewestSpots || hits.Count == 0)
                continue;
            var rounds = hits.Min(h => (float)Math.Max(1, lacking[h.Key]) / h.Value);
            var gain = hits.Sum(h => Math.Min(lacking[h.Key], h.Value * rounds));
            var seconds = Seconds(route.StartWay, route.Ride, route.Fly) + (rounds * (route.Stops.Sum(r => Seconds(r.Way, r.Ride, r.Fly)) + (spots.Count * SecondsPerSpot)));
            if (gain / seconds <= most)
                continue;
            most = gain / seconds;
            best = route;
        }

        return best;
    }

    private static float Seconds(List<Vector3> way, bool ride, bool fly) =>
        way.Zip(way.Skip(1), Vector3.Distance).Sum() / (fly ? FlySpeed : ride ? MountSpeed : FootSpeed);

    /// <summary>EXP since rank 1, so the gain can be measured across a new rank.</summary>
    public static int TotalExp(IslandSnapshot s, IslandData data) => data.RankExp.Take(s.Rank - 1).Sum() + s.Exp;

    /// <summary>How many of an item can go: never below what the player keeps, nor below what the workshops and buildings need.</summary>
    public static int ToSell(int have, int keep, int needed) => have - Math.Max(keep, needed) is > 0 and var spare ? spare : 0;
}
