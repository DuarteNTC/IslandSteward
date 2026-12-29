using System;
using System.Collections.Generic;
using System.Linq;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

public enum ChoreKind { Animals, Crops, Buildings, Granaries }

/// <param name="Tasks">How many things need doing. 0 = nothing now.</param>
/// <param name="Action">Text for the button.</param>
public sealed record Chore(ChoreKind Kind, int Tasks, string Headline, string Detail, string Action);

/// <summary>Turns the island's state into the few things worth doing today. Uses the same rules as the jobs, so the cards never promise something a job skips.</summary>
public static class Chores
{
    public const int StackSize = 999, FullWater = 3, CowriesPerDay = 50, SeedPrice = 2;

    /// <summary>Button text of the crops card when plants should be replaced, which is a job of its own.</summary>
    public const string FixCrops = "Fix crops";

    public static List<Chore> Today(IslandSnapshot s, Plan plan, AgendaPlan? agenda, int granaryDays, DateTime utcNow) =>
        [Animals(s), Crops(s, agenda, utcNow), Buildings(s, plan), Granaries(s, granaryDays)];

    /// <summary>Item and the stock to gather it up to.</summary>
    public static Dictionary<string, int> MissingToGather(AgendaPlan? plan) =>
        plan?.Needs.Where(n => n is { Source: SourceKind.Gather, Reachable: true, Missing: > 0 }).ToDictionary(n => n.Item, n => Math.Min(n.Need, StackSize)) ?? [];

    /// <summary>What to do so that every planned craft, and the next buildings, get their materials. Then what is on the way already.</summary>
    public static List<string> ToDo(AgendaPlan plan)
    {
        var lines = plan.Supply.Where(l => l.State is not (SupplyState.OnTheWay or SupplyState.Closed or SupplyState.DoNow) || (l.State == SupplyState.DoNow && l.Source != SourceKind.Gather))
            .Select(l => $"{Verb(l)}: {Amount(l)}. {l.Text}{Who(l)}").ToList();
        AddList("To gather", plan.Supply.Where(l => l is { State: SupplyState.DoNow, Source: SourceKind.Gather }));
        foreach (var (source, title) in new[] { (SourceKind.Crop, "Growing in time"), (SourceKind.Animal, "Your animals bring in time"), (SourceKind.Granary, "Your granaries bring in time") })
            AddList(title, plan.Supply.Where(l => l.State == SupplyState.OnTheWay && l.Source == source));
        AddList("Not reachable yet", plan.Supply.Where(l => l.State == SupplyState.Closed));
        return lines.Count > 0 ? lines : ["Every material is already there."];

        void AddList(string title, IEnumerable<SupplyLine> some)
        {
            var text = string.Join(", ", some.Select(l => $"{l.Lacking} {Planner.Short(l.Item)}"));
            if (text.Length > 0)
                lines.Add($"{title}: {text}");
        }

        static string Amount(SupplyLine l) => $"{(l.Short > 0 ? l.Short : l.Lacking)} {Planner.Short(l.Item)}";

        static string Who(SupplyLine l) => l is { State: SupplyState.DoNow, Catch.Count: > 0 }
            ? $" Easiest: {l.Catch[0].Name}, around {Place(l.Catch[0])} on the map, with a {l.Catch[0].Restraint}." : string.Empty;
    }

    /// <summary>What the cropland waits for, if there is nothing to do on it now. Null if there is, or if there is no cropland.</summary>
    public static string? CropsWait(IslandSnapshot s, DateTime utcNow)
    {
        var mine = Enumerable.Range(0, s.Crops.Count).Where(i => !s.Crops[i].Cared).ToList();
        if (mine.Count == 0 || mine.Any(i => s.Crops[i].Type == 0 || CropClock.IsRipe(s, i, utcNow) || s.Crops[i].Water < FullWater))
            return null;
        var stages = string.Join(", ", mine.GroupBy(i => s.Crops[i].Growth).OrderByDescending(g => g.Key).Select(g => $"{g.Count()} {CropClock.Stage(g.Key)}"));
        return $"Nothing to do on the cropland until the next harvest: {Count(mine.Count, "plot is", "plots are")} growing ({stages}), all watered. The first is ripe by {When(mine.Min(i => CropClock.RipeAt(s, i, utcNow)))}.";
    }

    private static string When(DateTime utc) => utc.ToLocalTime().ToString("ddd d MMM, HH:mm", System.Globalization.CultureInfo.GetCultureInfo("en-GB"));

    /// <summary>The plots with the same plant in the same state, as one line: how far it is, whether it has water, and when it is ripe.</summary>
    public static List<(int Row, int Plots, string State)> Cropland(IslandSnapshot s, DateTime utcNow) =>
        [.. Enumerable.Range(0, s.Crops.Count).Where(i => s.Crops[i].Type != 0).GroupBy(i => (s.Crops[i].Type, State: State(s, i, utcNow))).Select(g => (g.Key.Type, g.Count(), g.Key.State))];

    private static string State(IslandSnapshot s, int plot, DateTime utcNow)
    {
        var c = s.Crops[plot];
        if (c.Cared)
            return CropClock.Stage(c.Growth) + (c.CareHalted ? ", care halted" : ", tended by the gardener") + (c.Yield > 0 ? $", {c.Yield} to collect" : string.Empty);
        if (CropClock.IsRipe(s, plot, utcNow))
            return c.Growth >= CropClock.Ripe ? "Ripe, ready to harvest" : "Blossom, should be ripe now";
        return CropClock.Stage(c.Growth) + (c.Water >= FullWater ? ", watered" : $", needs water ({c.Water} of {FullWater})") + $", ripe by {When(CropClock.RipeAt(s, plot, utcNow))}";
    }

    public static string Place(WildAnimal animal) => FormattableString.Invariant($"{animal.MapX:0.#}, {animal.MapY:0.#}");

    private static string Verb(SupplyLine l) => (l.Source, l.State) switch
    {
        (_, SupplyState.TooLate) => "At risk",
        (_, SupplyState.Replace) => "To replace",
        (SourceKind.Crop, SupplyState.Later) => "To plant later",
        (SourceKind.Granary, SupplyState.Later) => "Granaries later",
        (SourceKind.Crop, _) => "To plant",
        (SourceKind.Animal, _) => "To catch",
        _ => "To send for",
    };

    private static Chore Animals(IslandSnapshot s)
    {
        var hungry = FeedingRules.Meals(s.Animals, a => (a.Food, a.Mood, a.Cared), id => s.Stock.GetValueOrDefault(id)).Count;
        var leavings = s.Animals.Count(a => a.LeavingsReady && !a.Cared);
        var toCollect = leavings == 0 ? "Nothing to collect" : $"{Count(leavings, "leaving", "leavings")} to collect";
        var tasks = (hungry > 0 ? 1 : 0) + (leavings > 0 ? 1 : 0);
        if (s.Animals.Count == 0)
            return new(ChoreKind.Animals, 0, "No animals yet", "Catch some to earn more", "Check on them");
        return hungry > 0 ? new(ChoreKind.Animals, tasks, hungry == 1 ? "1 is hungry" : $"{hungry} are hungry", toCollect, "Take care of them")
            : leavings > 0 ? new(ChoreKind.Animals, tasks, Count(leavings, "leaving", "leavings"), "Everyone has eaten", "Collect")
            : new(ChoreKind.Animals, 0, "All happy", toCollect, "Check on them");
    }

    private static Chore Crops(IslandSnapshot s, AgendaPlan? agenda, DateTime utcNow)
    {
        var mine = s.Crops.Where(c => !c.Cared).ToList();
        var empty = mine.Count(c => c.Type == 0);
        var ready = Enumerable.Range(0, s.Crops.Count).Where(i => !s.Crops[i].Cared && CropClock.IsRipe(s, i, utcNow)).ToList();
        var ripe = ready.Count;
        var sure = ready.All(i => s.Crops[i].Growth >= CropClock.Ripe);
        var dry = mine.Count(c => c.Type != 0 && c.Water < FullWater);
        var fixes = agenda?.Fixes ?? [];
        var tasks = new[] { empty, ripe, dry, fixes.Count }.Count(n => n > 0);
        if (s.Crops.Count == 0)
            return new(ChoreKind.Crops, 0, "No cropland yet", "Build it first", "Check crops");
        if (ripe > 0)
            return new(ChoreKind.Crops, tasks, sure ? $"{ripe} ripe" : $"{ripe} should be ripe", empty > 0 ? $"{Count(empty, "plot", "plots")} empty" : "Then plants again", "Harvest and plant");
        if (empty > 0)
        {
            var seeds = agenda?.Plant.Select(p => Planner.Short(p.Crop.Crop)).Distinct().ToList() ?? [];
            var what = seeds.Count == 0 ? "Choosing the seeds" : string.Join(", ", seeds.Take(2)) + (seeds.Count > 2 ? $" and {seeds.Count - 2} more" : string.Empty);
            return new(ChoreKind.Crops, tasks, $"{Count(empty, "plot", "plots")} empty", what, "Plant");
        }

        if (fixes.Count > 0)
            return new(ChoreKind.Crops, tasks, $"{Count(fixes.Count, "plot", "plots")} to replace", string.Join(", ", fixes.Select(f => $"{Planner.Short(f.New.Crop)} for {Planner.Short(f.Old.Crop)}").Distinct()), FixCrops);
        var first = Enumerable.Range(0, s.Crops.Count).Where(i => !s.Crops[i].Cared).Select(i => CropClock.RipeAt(s, i, utcNow)).DefaultIfEmpty(utcNow).Min();
        return dry > 0 ? new(ChoreKind.Crops, tasks, $"{Count(dry, "needs", "need")} water", "Nothing is ripe yet", "Water")
            : new(ChoreKind.Crops, 0, "All watered", first > utcNow ? $"Ripe by {first.ToLocalTime().ToString("ddd, HH:mm", System.Globalization.CultureInfo.GetCultureInfo("en-GB"))}" : "Nothing to do yet", "Check crops");
    }

    private static Chore Buildings(IslandSnapshot s, Plan plan)
    {
        var finished = plan.Goals.Where(g => g.Status == GoalStatus.Confirm).ToList();
        var ready = plan.Goals.Where(g => g.Upgrade != null && g.Status == GoalStatus.Ready).ToList();
        if (finished.Count > 0)
        {
            return new(ChoreKind.Buildings, finished.Count + ready.Count, $"{finished.Count} finished",
                ready.Count > 0 ? $"And {Count(ready.Count, "upgrade", "upgrades")} to start" : Names(finished), ready.Count > 0 ? "Finish and upgrade" : "Finish");
        }

        if (ready.Count > 0)
            return new(ChoreKind.Buildings, ready.Count, Count(ready.Count, "upgrade", "upgrades"), Names(ready), "Upgrade");

        var hours = s.Workshops.Concat(s.Granaries).Append(s.Cropland).Append(s.Pasture).Where(b => b.Constructing).Select(b => b.HoursLeft)
            .Concat(s.Landmarks.Where(l => l.Constructing).Select(l => l.HoursLeft)).ToList();
        return hours.Count > 0
            ? new(ChoreKind.Buildings, 0, $"{hours.Count} under way", $"Next one in about {Math.Max(1, hours.Min())} h", "Check signs")
            : new(ChoreKind.Buildings, 0, "Nothing to build", "Materials or rank missing", "Check signs");
    }

    private static Chore Granaries(IslandSnapshot s, int days)
    {
        var built = s.Granaries.Count(g => g.Level > 0);
        if (built == 0)
            return new(ChoreKind.Granaries, 0, "No granary yet", "Build one first", "Send");
        if (!s.GranariesKnown)
            return new(ChoreKind.Granaries, 0, "Not checked yet", "Sending also looks at them", "Check and send");

        var runs = s.GranaryRuns.Take(built).ToList();
        var idle = runs.Count(r => r.DaysLeft == 0);
        var cost = Math.Min(runs.Sum(r => Math.Max(0, days - r.DaysLeft)) * CowriesPerDay, s.SeafarerCowries / CowriesPerDay * CowriesPerDay);
        var price = cost > 0 ? $"Sending costs {cost:N0}" : "Paid for the whole time";
        return idle > 0 ? new(ChoreKind.Granaries, idle, $"{idle} waiting", price, "Send")
            : new(ChoreKind.Granaries, 0, $"Out for {Count(runs.Min(r => r.DaysLeft), "day", "days")}", cost > 0 ? $"Extending costs {cost:N0}" : price, "Extend");
    }

    private static string Names(List<Goal> goals) => goals[0].Name.Replace(": ", " to ") + (goals.Count > 1 ? $" and {goals.Count - 1} more" : string.Empty);

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
