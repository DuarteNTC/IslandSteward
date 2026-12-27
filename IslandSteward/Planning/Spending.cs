using System;
using System.Collections.Generic;
using System.Linq;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <summary>Plants cost no cowries, but what is dug up is lost.</summary>
public enum SpendKind { Granaries, Seeds, Plants }

/// <summary>What the player is asked before seafarer's cowries are spent, or plants are dug up.</summary>
/// <param name="Lines">What is paid for, and its price.</param>
/// <param name="Have">Cowries the player has now.</param>
public sealed record SpendQuestion(SpendKind Kind, string Title, IReadOnlyList<(string What, int Cowries)> Lines, int Have)
{
    public int Total => this.Lines.Sum(l => l.Cowries);
}

/// <param name="Days">Days the expedition has left once it is sent.</param>
public sealed record GranaryTrip(int Granary, int Expedition, int Days, int Cost);

public static class Spending
{
    /// <summary>
    /// The same places, but a granary that is already at one of them stays there. Without this, two granaries could swap places
    /// between two visits. That costs nothing, but it is of no use either.
    /// </summary>
    public static List<GranaryChoice> KeepPlaces(IReadOnlyList<GranaryChoice> wanted, IReadOnlyList<GranaryRun> runs)
    {
        var places = wanted.ToList();
        var result = new Dictionary<int, GranaryChoice>();
        foreach (var granary in wanted.Select(w => w.Granary).Where(g => g < runs.Count && runs[g].DaysLeft > 0))
        {
            if (places.Find(p => p.Expedition == runs[granary].Expedition) is not { } place)
                continue;
            places.Remove(place);
            result[granary] = place with { Granary = granary };
        }

        foreach (var granary in wanted.Select(w => w.Granary).Where(g => !result.ContainsKey(g)).ToList())
        {
            var place = places.Find(p => p.Granary == granary) ?? places[0];
            places.Remove(place);
            result[granary] = place with { Granary = granary };
        }

        return [.. result.Values.OrderBy(r => r.Granary)];
    }

    /// <summary>
    /// The game only tells about the granaries once their window was opened. Until then, what was seen last is counted on:
    /// one day less at each daily reset.
    /// </summary>
    public static List<GranaryRun> Carry(IReadOnlyList<GranaryRun> runs, DateTime seenUtc, DateTime utcNow)
    {
        var start = WorkshopData.SeasonStart(1);
        var resets = Math.Max(0, (int)Math.Floor((utcNow - start).TotalDays) - (int)Math.Floor((seenUtc - start).TotalDays));
        return [.. runs.Select(r => resets == 0 || r.DaysLeft == 0 ? r : r with { DaysLeft = Math.Max(0, r.DaysLeft - resets), RareWaiting = GranaryRun.Unknown })];
    }

    /// <summary>The expeditions to start or extend. Days that are already paid for stay, also when the place changes.</summary>
    /// <param name="wanted">Per granary: where to, where it is now, and the days it has left.</param>
    /// <param name="poor">Granaries that stay home because there are no cowries for even one day.</param>
    public static List<GranaryTrip> Trips(IEnumerable<(int Granary, int Expedition, int Current, int Left)> wanted, int days, int cowries, out List<int> poor)
    {
        var trips = new List<GranaryTrip>();
        poor = [];
        foreach (var (granary, expedition, current, left) in wanted)
        {
            var until = Math.Max(left, Math.Min(days, left + (cowries / Chores.CowriesPerDay)));
            if (until == 0)
            {
                poor.Add(granary);
                continue;
            }

            if (until == left && current == expedition)
                continue;
            var cost = (until - left) * Chores.CowriesPerDay;
            trips.Add(new(granary, expedition, until, cost));
            cowries -= cost;
        }

        return trips;
    }
}
