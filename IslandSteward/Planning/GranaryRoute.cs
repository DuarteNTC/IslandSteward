using System;
using System.Collections.Generic;
using System.Linq;

namespace IslandSteward.Planning;

/// <summary>Rare material that is not in stock.</summary>
/// <param name="Place">The expedition that brings it.</param>
/// <param name="At">When a craft takes it. MaxValue for a building, which can wait.</param>
public sealed record RareNeed(int Place, DateTime At, int Count);

/// <param name="Rate">Rare materials a day.</param>
/// <param name="Current">Where it is now, or null if it is home or nobody has looked yet.</param>
public sealed record Sender(int Granary, int Rate, int? Current);

/// <summary>
/// Where each granary is at every daily reset of the next two weeks. The place can change after each daily collection, for free,
/// so a granary brings what a craft needs first, and moves on as soon as that is complete.
/// </summary>
public sealed class GranaryRoute
{
    private readonly IReadOnlyList<Sender> senders;
    private readonly IReadOnlyList<DateTime> collected;
    private readonly int?[,] places;

    private GranaryRoute(IReadOnlyList<Sender> senders, IReadOnlyList<DateTime> collected)
    {
        this.senders = senders;
        this.collected = collected;
        this.places = new int?[senders.Count, collected.Count];
    }

    public static GranaryRoute None { get; } = new([], []);

    /// <summary>How many resets it covers.</summary>
    public int Days => this.collected.Count;

    /// <summary>Granaries that nothing in particular is needed from at the next reset.</summary>
    public IEnumerable<int> Idle => this.senders.Where((_, s) => this.places[s, 0] == null).Select(s => s.Granary);

    /// <param name="collected">When what each reset brings can be used.</param>
    public static GranaryRoute Plan(IReadOnlyList<RareNeed> needs, IReadOnlyList<Sender> senders, IReadOnlyList<DateTime> collected)
    {
        // Buildings first, because they bring EXP, as long as no craft lacks more because of it. In a hurry the earliest craft always comes first.
        return new[] { Simulate(needs, senders, collected, true, true), Simulate(needs, senders, collected, true, false), Simulate(needs, senders, collected, false, false) }
            .MinBy(route => route.Missing(needs))!;
    }

    /// <summary>Where a granary is at a reset, 0 being the next one. Null if nothing in particular is needed then.</summary>
    public int? PlaceOf(int granary, int day)
    {
        for (var s = 0; s < this.senders.Count; s++)
        {
            if (this.senders[s].Granary == granary)
                return this.places[s, day];
        }

        return null;
    }

    /// <summary>The same, with a place for the days on which nothing in particular is needed.</summary>
    public GranaryRoute Fill(IReadOnlyDictionary<int, int> spare)
    {
        var result = new GranaryRoute(this.senders, this.collected);
        for (var s = 0; s < this.senders.Count; s++)
        {
            for (var d = 0; d < this.Days; d++)
                result.places[s, d] = this.places[s, d] ?? (spare.TryGetValue(this.senders[s].Granary, out var place) ? place : null);
        }

        return result;
    }

    /// <summary>What comes in from a place, and when it can be used.</summary>
    public List<(DateTime At, int Count)> Arrivals(int place) => [.. Enumerable.Range(0, this.Days).Select(d => (this.collected[d], this.Brings(place, d))).Where(a => a.Item2 > 0)];

    /// <summary>What the first so many resets bring from a place.</summary>
    public int Total(int place, int resets) => Enumerable.Range(0, Math.Clamp(resets, 0, this.Days)).Sum(d => this.Brings(place, d));

    public List<int> SendersTo(int place, int day) => [.. this.senders.Where((_, s) => this.places[s, day] == place).Select(s => s.Granary)];

    public int Brings(int place, int day) => this.senders.Where((_, s) => this.places[s, day] == place).Sum(s => s.Rate);

    /// <summary>What crafts lack, then what buildings still lack at the end. A craft that cannot start takes nothing.</summary>
    public (int Crafts, int Buildings) Missing(IReadOnlyList<RareNeed> needs)
    {
        var (crafts, buildings) = (0, 0);
        foreach (var place in needs.GroupBy(n => n.Place))
        {
            var arrivals = this.Arrivals(place.Key);
            var used = 0;
            foreach (var need in place.OrderBy(n => n.At))
            {
                var have = arrivals.Where(a => a.At <= need.At).Sum(a => a.Count) - used;
                if (have >= need.Count)
                    used += need.Count;
                else if (need.At == DateTime.MaxValue)
                    buildings += need.Count - have;
                else
                    crafts += need.Count - have;
            }
        }

        return (crafts, buildings);
    }

    /// <param name="calm">Stay at a place until nothing is needed from it, and go to different places. Otherwise the earliest craft always comes first.</param>
    /// <param name="buildings">When a granary is free to go anywhere, buildings come before crafts.</param>
    private static GranaryRoute Simulate(IReadOnlyList<RareNeed> needs, IReadOnlyList<Sender> senders, IReadOnlyList<DateTime> collected, bool calm, bool buildings)
    {
        var route = new GranaryRoute(senders, collected);
        var open = needs.GroupBy(n => n.Place).ToDictionary(g => g.Key, g => g.OrderBy(n => n.At).ToList());
        var brought = open.Keys.ToDictionary(p => p, _ => 0);
        var at = senders.Select(s => s.Current).ToArray();
        for (var day = 0; day < collected.Count; day++)
        {
            // A craft that will not get everything in time is lost. What came for it is there for the next one.
            foreach (var (place, list) in open)
            {
                var sum = 0;
                list.RemoveAll(n =>
                {
                    if (sum + n.Count > brought[place] && n.At < collected[day])
                        return true;
                    sum += n.Count;
                    return false;
                });
            }

            var taken = new HashSet<int>();
            var order = Enumerable.Range(0, senders.Count).OrderByDescending(s => calm && at[s] is { } here && Next(here) != null).ThenByDescending(s => senders[s].Rate);
            foreach (var s in order.ToList())
            {
                int? choice = calm && at[s] is { } here && Next(here) != null ? here
                    : open.Keys.Where(p => Next(p) != null).OrderBy(p => calm && taken.Contains(p)).ThenByDescending(p => buildings && Next(p) == DateTime.MaxValue).ThenBy(p => Next(p)).ThenByDescending(p => p == at[s]).ThenBy(p => p).Select(p => (int?)p).FirstOrDefault();
                if (choice is not { } place)
                    continue;
                route.places[s, day] = at[s] = place;
                brought[place] += senders[s].Rate;
                taken.Add(place);
            }
        }

        return route;

        // When the first thing is needed that is neither there nor on its way.
        DateTime? Next(int place)
        {
            if (!open.TryGetValue(place, out var list))
                return null;
            var sum = 0;
            foreach (var need in list)
            {
                sum += need.Count;
                if (sum > brought[place])
                    return need.At;
            }

            return null;
        }
    }
}
