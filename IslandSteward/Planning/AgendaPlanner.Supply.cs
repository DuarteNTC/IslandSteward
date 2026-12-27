using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

public enum SupplyState
{
    /// <summary>It does not come in time by itself, and nothing the plugin does can change that.</summary>
    TooLate,

    /// <summary>Something has to be done for it now.</summary>
    DoNow,

    /// <summary>Only in time if a plant that nothing needs is replaced.</summary>
    Replace,

    /// <summary>It is done as soon as that is possible, such as after the next harvest.</summary>
    Later,

    /// <summary>Growing, or brought by animals or a granary, in time.</summary>
    OnTheWay,

    /// <summary>Cannot be gathered yet.</summary>
    Closed,
}

/// <summary>Where one missing item of the plan comes from.</summary>
/// <param name="Lacking">What the stock does not cover.</param>
/// <param name="Short">The part of it that is not on the way in time.</param>
/// <param name="Needed">When the first craft lacks it, in UTC. MaxValue if only a building needs it.</param>
/// <param name="Plots">For crops: how many plots to sow.</param>
/// <param name="Catch">For animals: who drops it, the easiest first.</param>
/// <param name="CatchCount">How many more of them it takes to be in time.</param>
public sealed record SupplyLine(string Item, uint Id, SourceKind Source, int Lacking, int Short, DateTime Needed, SupplyState State, string Text, int Plots, List<WildAnimal> Catch, int CatchCount);

public sealed partial class AgendaPlanner
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");

    /// <summary>Follows every material of the planned crafts to where it comes from, up to the hour in which a craft takes it.</summary>
    private List<SupplyLine> Supply(Context c, List<PlannedDay> days, GranaryRoute granaries)
    {
        var uses = this.UsesByMaterial(c, days);
        var fixes = this.FixCrops(c, days);
        var lines = new List<SupplyLine>();
        foreach (var name in uses.Keys.Union(c.Reserved.Keys))
        {
            var item = data.Item(name);
            var source = this.SourceOf(item);
            var use = uses.GetValueOrDefault(name, []);
            var lacking = Math.Max(0, use.Sum(u => u.Count) + c.Reserved.GetValueOrDefault(name) - c.Stock(data, name));
            if (lacking == 0)
                continue;

            var free = c.Free(data, name);
            var arrivals = this.Arrivals(c, name, source, granaries);
            var (needed, gaps) = Follow(use, free, arrivals);
            var shortAt = gaps.Count > 0 ? gaps[0].At : DateTime.MaxValue;
            var missing = gaps.Count > 0 ? gaps.Max(g => g.Count) : 0;
            lines.Add(source switch
            {
                SourceKind.Gather => this.GatherLine(c, item, lacking, needed),
                SourceKind.Crop => this.CropLine(c, item, lacking, needed, gaps, missing, [.. fixes.Where(f => f.New.Crop == name)]),
                SourceKind.Animal => AnimalLine(c, item, lacking, needed, shortAt, missing),
                _ => this.GranaryLine(c, item, lacking, needed, shortAt, missing, granaries),
            });
        }

        return [.. lines.OrderBy(l => l.State).ThenBy(l => l.Needed)];
    }

    /// <summary>Every craft of the plan that has not started yet, with what it takes.</summary>
    /// <param name="scheduledOnly">Leave out what is not in the game's agenda yet.</param>
    private IEnumerable<(DateTime At, string Material, int Count)> Uses(Context c, List<PlannedDay> days, bool scheduledOnly = false) =>
        from day in days
        from w in Enumerable.Range(0, day.Workshops.Count)
        from slot in day.Workshops[w]
        where day.Season > c.Season || day.Day > c.Today || (day.Day == c.Today && slot.Hour > c.Hour)
        where !scheduledOnly || IsFixed(c, day.Season - c.Season, day.Day, w)
        from material in workshops.Crafts[slot.Craft - 1].Materials
        select (day.Start.AddHours(slot.Hour), material.Key, material.Value);

    /// <summary>What comes in by itself, and when. Daily things count from a day after the reset, because someone has to collect them.</summary>
    private List<(DateTime At, int Count)> Arrivals(Context c, string name, SourceKind source, GranaryRoute granaries, IReadOnlySet<int>? withoutPlots = null)
    {
        var result = new List<(DateTime At, int Count)>();
        var collected = Enumerable.Range(1, 14).Select(r => c.DayStart(r + 1)).ToList();
        switch (source)
        {
            case SourceKind.Crop:
                var row = workshops.Crops.First(x => x.Crop == name).Row;
                for (var i = 0; i < c.Snapshot.Crops.Count; i++)
                {
                    if (c.Snapshot.Crops[i].Type == row && !c.Snapshot.Crops[i].Cared && withoutPlots?.Contains(i) != true)
                        result.Add((CropClock.RipeAt(c.Snapshot, i, c.Now), WorkshopSolver.PlotYield));
                }

                break;
            case SourceKind.Animal:
                foreach (var animal in c.Snapshot.Animals.Where(a => workshops.Leavings.GetValueOrDefault(a.Type) == name))
                {
                    if (animal.LeavingsReady)
                        result.Add((c.Now, 1));
                    result.AddRange(collected.Select(at => (at, 1)));
                }

                break;
            case SourceKind.Granary:
                if (data.Expeditions.FirstOrDefault(e => e.Rare == name) is { } expedition)
                    result.AddRange(granaries.Arrivals(expedition.Id));
                break;
        }

        return result;
    }

    /// <summary>When the stock runs out, and for every craft that even all that comes in does not cover: how much is lacking by then.</summary>
    private static (DateTime Needed, List<(DateTime At, int Count)> Gaps) Follow(List<(DateTime At, string Material, int Count)> use, int free, List<(DateTime At, int Count)> arrivals)
    {
        var needed = DateTime.MaxValue;
        var gaps = new List<(DateTime At, int Count)>();
        var used = 0;
        foreach (var (at, _, count) in use)
        {
            used += count;
            if (used > free && needed == DateTime.MaxValue)
                needed = at;
            var gap = used - free - arrivals.Where(a => a.At <= at).Sum(a => a.Count);
            if (gap > 0)
                gaps.Add((at, gap));
        }

        return (needed, gaps);
    }

    private SupplyLine GatherLine(Context c, ItemInfo item, int lacking, DateTime needed)
    {
        var open = this.CanGather(c.Snapshot, item);
        var text = open ? $"Gather it from {string.Join(" or ", item.Nodes)}."
            : Gathering.Missing(c.Snapshot, item, data) is [var first, ..] ? $"Needs this first: {first.Text}. {first.Hint}." : Gathering.CanFarm(c.Snapshot, item, data) ? "It is under water. Pick it under Farm the items you want." : "It is under water. Get it yourself, or unlock flying first.";
        return new(item.Name, item.Id, SourceKind.Gather, lacking, lacking, needed, open ? SupplyState.DoNow : SupplyState.Closed, text, 0, [], 0);
    }

    private SupplyLine CropLine(Context c, ItemInfo item, int lacking, DateTime needed, List<(DateTime At, int Count)> gaps, int missing, List<CropFix> fixes)
    {
        var growing = this.Growing(c, item.Name);
        SupplyLine Line(SupplyState state, string text, int plots) => new(item.Name, item.Id, SourceKind.Crop, lacking, missing, needed, state, text, plots, [], 0);
        var ripe = this.Arrivals(c, item.Name, SourceKind.Crop, GranaryRoute.None).Select(a => a.At).DefaultIfEmpty().Max();
        if (missing <= 0)
            return Line(SupplyState.OnTheWay, $"{Count(growing, "plot")} growing, {growing * WorkshopSolver.PlotYield} in total. Ripe by {When(ripe)}.", 0);

        if (fixes.Count > 0)
        {
            var old = string.Join(" and ", fixes.GroupBy(f => f.Old).Select(g => $"{Count(g.Count(), "plot")} of {Planner.Short(g.Key.Crop)}"));
            return Line(SupplyState.Replace, $"The craft of {When(fixes[0].Saves)} would lack it. \"Fix crops\" removes {old}, which you have too much of, and sows {Planner.Short(item.Name)} there. That works until {When(fixes[0].SowBy)}.", Plots(missing));
        }

        // The first plot has to be sown two days before the first craft that lacks something, the next one before the first craft that lacks more, and so on.
        var plots = Plots(missing);
        var free = CropClock.FreeAt(c.Snapshot, c.Now).Order().ToList();
        if (free.Count < plots)
            return Line(SupplyState.TooLate, "Your cropland is too small for it.", plots);
        var steps = Enumerable.Range(1, plots).Select(n => (Free: free[n - 1], SowBy: gaps.First(g => Plots(g.Count) >= n).At.AddHours(-CropClock.GrowHours))).ToList();
        var late = steps.Where(x => x.Free > x.SowBy).ToList();
        var empty = Math.Min(plots, free.Count(t => t <= c.Now));
        if (late.Count == 0)
        {
            return empty > 0 ? Line(SupplyState.DoNow, $"Sow {Count(empty, "plot")} now, by {When(steps[0].SowBy)} at the latest{(empty < plots ? $", and {plots - empty} more after the next harvest" : string.Empty)}.", plots)
                : Line(SupplyState.Later, $"Nothing to do yet, every plot is in use. The next one is ripe by {When(free[0])}. Then sow {Count(plots, "plot")}, by {When(steps[0].SowBy)} at the latest.", plots);
        }

        var first = late[0];
        var text = $"The craft of {When(first.SowBy.AddHours(CropClock.GrowHours))} would lack it: it takes two days to grow, and no plot is free before {When(first.Free)}.";
        return Line(SupplyState.TooLate, $"{text} Crafts after that still get it. You can swap that one in the agenda.", plots);
    }

    private static SupplyLine AnimalLine(Context c, ItemInfo item, int lacking, DateTime needed, DateTime shortAt, int missing)
    {
        var name = Planner.Short(item.Name);
        var catchable = WildAnimal.Dropping(item.Name, c.Snapshot.Rank, c.Snapshot.VisionRow > 34).Take(2).ToList();
        SupplyLine Line(SupplyState state, string text, int count) => new(item.Name, item.Id, SourceKind.Animal, lacking, Math.Max(0, missing), needed, state, text, 0, catchable, count);
        if (missing <= 0)
            return Line(SupplyState.OnTheWay, "Your animals bring enough in time, if you collect every day.", 0);

        // An animal caught today drops something at every reset from now on.
        var resets = Enumerable.Range(1, 14).Count(r => c.DayStart(r) < shortAt);
        if (resets == 0 || catchable.Count == 0)
            return Line(SupplyState.TooLate, $"The craft of {When(shortAt)} lacks {missing}, and no new animal can bring them in time. You can swap that craft in the agenda.", 0);
        var count = (missing + resets - 1) / resets;
        var room = PastureRules.Slots(c.Snapshot.Pasture.Level) - c.Snapshot.Animals.Count;
        if (room < count)
            return Line(SupplyState.TooLate, $"Your animals bring {missing} {name} too few by {When(shortAt)}, and the pasture has {(room <= 0 ? "no room" : $"room for only {room}")} for {Count(count, "more animal")}. You can swap that craft in the agenda.", 0);
        return Line(SupplyState.DoNow, $"Your animals bring {missing} {name} too few by {When(shortAt)}. Catch {(count == 1 ? "1 animal" : $"{count} animals")} that {(count == 1 ? "drops" : "drop")} it, today if you can.", count);
    }

    private SupplyLine GranaryLine(Context c, ItemInfo item, int lacking, DateTime needed, DateTime shortAt, int missing, GranaryRoute granaries)
    {
        var trip = data.Expeditions.FirstOrDefault(e => e.Rare == item.Name);
        SupplyLine Line(SupplyState state, string text) => new(item.Name, item.Id, SourceKind.Granary, lacking, Math.Max(0, missing), needed, state, text, 0, [], 0);
        if (trip == null || granaries.Days == 0)
            return Line(SupplyState.Closed, "Not reachable yet.");
        var first = Enumerable.Range(0, granaries.Days).FirstOrDefault(d => granaries.SendersTo(trip.Id, d).Count > 0, -1);
        if (first < 0)
            return Line(needed == DateTime.MaxValue ? SupplyState.Later : SupplyState.TooLate, $"Comes from {trip.Name}, but the granaries are needed for something more urgent.");

        // Only what the last visit saw. Before the granary window was opened, nothing is known.
        var senders = granaries.SendersTo(trip.Id, first);
        var who = $"{(senders.Count == 1 ? "Granary" : "Granaries")} {string.Join(" and ", senders.Select(g => g + 1))}";
        var rate = granaries.Brings(trip.Id, first);
        var still = missing <= 0 ? string.Empty : $" The craft of {When(shortAt)} still lacks {missing}. You can swap it in the agenda.";
        if (first > 0)
        {
            // The place is changed after the collection before that reset, so on the day before it.
            var day = c.DayStart(first).ToLocalTime().ToString("ddd d MMM", English);
            return Line(missing <= 0 ? SupplyState.Later : SupplyState.TooLate, $"{who} {(senders.Count == 1 ? "goes" : "go")} to {trip.Name} with the collection of {day}, after bringing what is needed first.{(missing <= 0 ? " That is in time." : still)}");
        }

        var gone = senders.All(g => g < c.Snapshot.GranaryRuns.Count && c.Snapshot.GranaryRuns[g] is { DaysLeft: > 0 } run && run.Expedition == trip.Id);
        var bring = senders.Count == 1 ? "brings" : "bring";
        if (!gone)
            return Line(SupplyState.DoNow, $"Send {who.ToLowerInvariant()} to {trip.Name}. {(senders.Count == 1 ? "It brings" : "They bring")} {rate} a day.{still}");
        return Line(missing <= 0 ? SupplyState.OnTheWay : SupplyState.TooLate, $"{who} {bring} {rate} a day from {trip.Name}.{still}");
    }

    private SourceKind SourceOf(ItemInfo item) => workshops.Crops.Any(x => x.Crop == item.Name) ? SourceKind.Crop
        : workshops.Leavings.ContainsValue(item.Name) ? SourceKind.Animal
        : item.Nodes.Count > 0 ? SourceKind.Gather : SourceKind.Granary;

    private int Growing(Context c, string crop) =>
        workshops.Crops.First(x => x.Crop == crop).Row is var row ? c.Snapshot.Crops.Count(x => x.Type == row && !x.Cared) : 0;

    private static int Plots(int items) => (items + WorkshopSolver.PlotYield - 1) / WorkshopSolver.PlotYield;

    private static string Count(int count, string what) => $"{count} {what}{(count == 1 ? string.Empty : "s")}";

    private static string When(DateTime utc) => utc.ToLocalTime().ToString("ddd d MMM, HH:mm", English);
}
