using System;
using System.Collections.Generic;
using System.Linq;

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
