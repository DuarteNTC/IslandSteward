using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

public enum NextKind { Now, Workshop, Crops, Animals, Building, Granary }

/// <summary>One stop on the way through the next days.</summary>
/// <param name="At">In UTC.</param>
/// <param name="Exact">False if the game only tells full hours.</param>
/// <param name="ByPlayer">Something has to be done then. False if it happens by itself.</param>
/// <param name="Then">The end of the sentence "Nothing to do until ... Then ...".</param>
public sealed record NextStep(NextKind Kind, DateTime At, bool Exact, string Title, string Detail, bool ByPlayer, string Then);

/// <summary>What one part of "Do everything" would do now.</summary>
/// <param name="Does">False if there is nothing to do for it.</param>
public sealed record DryStep(string Name, string Text, bool Does);

/// <summary>Looks ahead: what happens on the island next, and what "Do everything" would do. It only reads, and uses the same rules as the jobs.</summary>
public static class NextSteps
{
    private const int FewNames = 3;
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");

    /// <summary>First what is to be done now, then what comes, the earliest first.</summary>
    /// <param name="open">The things that need doing now, in one or two words each.</param>
    public static List<NextStep> Coming(IslandSnapshot s, IReadOnlyList<string> open, AgendaPlan? agenda, IslandData data, WorkshopData workshops, DateTime utcNow)
    {
        var now = open.Count > 0 ? new NextStep(NextKind.Now, utcNow, true, open.Count == 1 ? "1 thing to do" : $"{open.Count} things to do", Sentence(List(open)) + ".", true, string.Empty)
            : new NextStep(NextKind.Now, utcNow, true, s.Animals.Count > 0 && s.Crops.Count > 0 ? "All fed, all watered" : "All done for now", "You can log off.", false, string.Empty);
        return [now, .. Later().OrderBy(x => x.At).ThenBy(x => x.Kind)];

        IEnumerable<NextStep> Later()
        {
            if (Shift(agenda, workshops, utcNow) is { } shift)
                yield return shift;
            foreach (var harvest in Harvests(s, data, utcNow))
                yield return harvest;
            if (Meal(s, utcNow) is { } meal)
                yield return meal;
            if (Construction(s, data, utcNow) is { } building)
                yield return building;
            if (Return(s, data, utcNow) is { } granaries)
                yield return granaries;
        }
    }

    /// <summary>Such as "Wed 19:15", or "Today, about 19:00" if only the hour is known.</summary>
    public static string When(NextStep step, DateTime utcNow)
    {
        if (step.Kind == NextKind.Now)
            return "Now";
        var (at, now) = (Local(step), utcNow.ToLocalTime());
        if (at.Date == now.Date)
            return step.Exact ? $"Today {Clock(at)}" : $"Today, about {Clock(at)}";
        var day = at.Date > now.Date.AddDays(6) ? at.ToString("d MMM", English) : at.ToString("ddd", English);
        return step.Exact ? $"{day} {Clock(at)}" : $"{day}, about {Clock(at)}";
    }

    /// <summary>The same for the middle of a sentence, such as "Wednesday, 19:15" or "about 18:00 today".</summary>
    public static string WhenLong(NextStep step, DateTime utcNow)
    {
        var (at, now) = (Local(step), utcNow.ToLocalTime());
        var time = step.Exact ? Clock(at) : "about " + Clock(at);
        return at.Date == now.Date ? $"{time} today" : at.Date == now.Date.AddDays(1) ? $"{time} tomorrow" : $"{at.ToString(at.Date > now.Date.AddDays(6) ? "d MMMM" : "dddd", English)}, {time}";
    }

    /// <summary>What "Do everything" would do if it started now, step by step and in its order.</summary>
    /// <param name="replaces">The setting to dig up plants that no craft needs.</param>
    /// <param name="asks">Whether the plugin asks before it spends cowries on this, or digs plants up.</param>
    public static List<DryStep> Everything(IslandSnapshot s, Plan plan, AgendaPlan? agenda, IslandData data, int granaryDays, bool replaces, Func<SpendKind, bool> asks, DateTime utcNow)
    {
        var leavings = s.Animals.Count(a => a.LeavingsReady && !a.Cared);
        var meals = FeedingRules.Meals(s.Animals, a => (a.Food, a.Mood, a.Cared), id => s.Stock.GetValueOrDefault(id));
        var gather = Chores.MissingToGather(agenda);
        var open = agenda?.Days.Count(d => d is { Rest: false, Existing: false, Value: > 0 }) ?? 0;
        return
        [
            new("Choose the crafts", "Reads your agenda and works out the best crafts for this week and the next.", true),
            leavings > 0 ? new("Collect leavings", $"From {Count(leavings, "animal", "animals")}.", true) : new("Collect leavings", "Nothing to collect.", false),
            meals.Count > 0 ? new("Feed animals", $"{Count(meals.Count, "animal", "animals")}: {List([.. meals.GroupBy(m => m.Feed).Select(g => $"{g.Count()} x {g.Key.Name}")])}.", true)
                : new("Feed animals", "No animal wants food yet.", false),
            Crops(s, agenda, replaces, asks, utcNow),
            Granaries(s, agenda, data, granaryDays, asks),
            gather.Count > 0 ? new("Gather what is missing", $"{Few([.. gather.Select(g => $"{g.Value - s.Stock.GetValueOrDefault(data.Item(g.Key).Id)} {Planner.Short(g.Key)}")])}.", true)
                : new("Gather what is missing", "Nothing that can be gathered is missing.", false),
            Buildings(plan),
            open > 0 ? new("Fill the agenda", $"Puts crafts into {Count(open, "empty workshop day", "empty workshop days")}, if the agenda still has room.", true)
                : new("Fill the agenda", "Every workshop day has its crafts already.", false),
        ];
    }

    private static DryStep Crops(IslandSnapshot s, AgendaPlan? agenda, bool replaces, Func<SpendKind, bool> asks, DateTime utcNow)
    {
        var mine = Enumerable.Range(0, s.Crops.Count).Where(i => !s.Crops[i].Cared).ToList();
        var ripe = mine.Count(i => CropClock.IsRipe(s, i, utcNow));
        var empty = mine.Count(i => s.Crops[i].Type == 0);
        var dry = mine.Count(i => s.Crops[i].Type != 0 && !CropClock.IsRipe(s, i, utcNow) && s.Crops[i].Water < Chores.FullWater);
        var fixes = replaces ? agenda?.Fixes.Count ?? 0 : 0;
        var parts = new List<string>();
        if (ripe > 0)
            parts.Add($"harvest {Count(ripe, "plot", "plots")}");
        if (fixes > 0)
            parts.Add($"replace {Count(fixes, "plant", "plants")} that no craft needs{(asks(SpendKind.Plants) ? ", after asking you" : string.Empty)}");
        if (empty + ripe > 0)
        {
            var seeds = agenda?.Plant.Select(p => Planner.Short(p.Crop.Crop)).Distinct().ToList() ?? [];
            parts.Add($"sow {Count(empty + ripe, "plot", "plots")}{(empty > 0 && seeds.Count > 0 ? $" ({Few(seeds)})" : string.Empty)}");
        }

        if (dry > 0)
            parts.Add($"water {Count(dry, "plot", "plots")}");
        return parts.Count > 0 ? new("Tend crops", Sentence(List(parts)) + ".", true)
            : new("Tend crops", mine.Count == 0 ? "There is no cropland to tend." : "Every plant is growing and has water.", false);
    }

    private static DryStep Granaries(IslandSnapshot s, AgendaPlan? agenda, IslandData data, int days, Func<SpendKind, bool> asks)
    {
        const string Name = "Send granaries";
        if (!s.Granaries.Any(g => g.Level > 0))
            return new(Name, "There is no granary yet.", false);
        if (agenda == null || !s.GranariesKnown)
            return new(Name, "Goes there and looks what they brought. Then it sends them out again.", true);
        var trips = Spending.Trips(agenda.Granaries.Where(g => g.Granary < s.GranaryRuns.Count).Select(g => (g.Granary, g.Expedition, s.GranaryRuns[g.Granary].Expedition, s.GranaryRuns[g.Granary].DaysLeft)),
            days, s.SeafarerCowries, out _);
        if (trips.Count == 0)
            return new(Name, "They are already on their way, and paid for.", false);
        var cost = trips.Sum(t => t.Cost);
        var where = trips.Select(t => $"granary {t.Granary + 1} to {data.Expeditions.First(e => e.Id == t.Expedition).Name} for {Count(t.Days, "day", "days")}").ToList();
        return new(Name, $"{Sentence(List(where))}.{(cost > 0 ? $" That costs {cost:N0} cowries{(asks(SpendKind.Granaries) ? ", and it asks you first" : string.Empty)}." : string.Empty)}", true);
    }

    private static DryStep Buildings(Plan plan)
    {
        const string Name = "Finish and upgrade buildings";
        var finished = plan.Goals.Where(g => g.Status == GoalStatus.Confirm).ToList();
        var ready = plan.Goals.Where(g => g.Upgrade != null && g.Status == GoalStatus.Ready).ToList();
        var parts = new List<string>();
        if (finished.Count > 0)
            parts.Add($"finish {List([.. finished.Select(Title)])}");
        if (ready.Count > 0)
            parts.Add($"start {List([.. ready.Select(Title)])}, which takes {List([.. ready.SelectMany(g => g.Materials).GroupBy(m => m.Key).Select(g => $"{g.Sum(m => m.Value)} {Planner.Short(g.Key)}")])}");
        return parts.Count > 0 ? new(Name, Sentence(string.Join(". Then ", parts)) + ".", true) : new(Name, "Nothing can be finished or upgraded now.", false);

        static string Title(Goal g) => g.Name.Replace(": ", " to ");
    }

    /// <summary>The next day on which the workshops make something.</summary>
    private static NextStep? Shift(AgendaPlan? agenda, WorkshopData workshops, DateTime utcNow)
    {
        if (agenda?.Days.Where(d => !d.Rest && d.Start > utcNow && (d.Existing || d.Value > 0)).MinBy(d => d.Start) is not { } day)
            return null;
        if (!day.Existing)
            return new(NextKind.Workshop, day.Start, true, "Workshops need crafts", "That day is still empty in the agenda.", true, "the workshops need crafts.");
        var names = day.Workshops.SelectMany(w => w).GroupBy(x => x.Craft).OrderByDescending(g => g.Count() * workshops.Crafts[g.Key - 1].Value).Select(g => workshops.Crafts[g.Key - 1].Name).Take(2).ToList();
        var running = agenda.Days.Any(d => !d.Rest && d.Existing && d.Start <= utcNow);
        return new(NextKind.Workshop, day.Start, true, running ? "Next crafts start" : "Workshops start", List(names), false, "the workshops start.");
    }

    /// <summary>The next two harvests. Plots that are ripe within an hour of each other are one.</summary>
    private static IEnumerable<NextStep> Harvests(IslandSnapshot s, IslandData data, DateTime utcNow)
    {
        var growing = Enumerable.Range(0, s.Crops.Count).Where(i => s.Crops[i] is { Type: not 0, Cared: false } && !CropClock.IsRipe(s, i, utcNow))
            .Select(i => (s.Crops[i].Type, At: CropClock.RipeAt(s, i, utcNow))).OrderBy(p => p.At).ToList();
        for (var n = 0; n < 2 && growing.Count > 0; n++)
        {
            var harvest = growing.TakeWhile(p => p.At - growing[0].At < TimeSpan.FromHours(1)).ToList();
            growing.RemoveRange(0, harvest.Count);
            var names = harvest.GroupBy(p => p.Type).OrderByDescending(g => g.Count()).Select(g => Planner.Short(data.Crops.GetValueOrDefault(g.Key, "Unknown"))).ToList();

            // The time of the last one, so that one visit is enough for all of them.
            yield return new(NextKind.Crops, harvest[^1].At, true, n > 0 ? "More crops ripe" : growing.Count > 0 ? "First crops ripe" : "Crops ripe",
                $"{Count(harvest.Count, "plot", "plots")}: {Few(names)}", true, growing.Count > 0 ? "the first crops are ripe." : "the crops are ripe.");
        }
    }

    private static NextStep? Meal(IslandSnapshot s, DateTime utcNow)
    {
        // Who can eat now is part of what to do now.
        var waiting = s.Animals.Select(a => FeedingRules.HoursToFeed(a.Food, a.Mood, a.Cared, (PastureRules.BestFor(a.Mood, id => s.Stock.GetValueOrDefault(id)) ?? PastureRules.Feeds[0]).Mood)).OfType<int>().Where(h => h > 0).ToList();
        if (waiting.Count == 0)
            return null;
        var next = waiting.Min();
        return new(NextKind.Animals, utcNow.AddHours(next), false, "Animals want food", $"{waiting.Count(h => h == next)} of {Count(s.Animals.Count, "animal", "animals")}", true, "the animals want food.");
    }

    private static NextStep? Construction(IslandSnapshot s, IslandData data, DateTime utcNow)
    {
        var sites = s.Workshops.Select((b, i) => (Name: $"Workshop {i + 1}", b.HoursLeft, b.Constructing)).Concat(s.Granaries.Select((b, i) => (Name: $"Granary {i + 1}", b.HoursLeft, b.Constructing)))
            .Append((Name: "Cropland", s.Cropland.HoursLeft, s.Cropland.Constructing)).Append((Name: "Pasture", s.Pasture.HoursLeft, s.Pasture.Constructing))
            .Concat(s.Landmarks.Select(l => (Name: data.Landmarks.FirstOrDefault(x => x.Id == l.Id)?.Name ?? "Landmark", l.HoursLeft, l.Constructing)))
            .Where(b => b is { Constructing: true, HoursLeft: > 0 }).OrderBy(b => b.HoursLeft).ToList();
        return sites.Count == 0 ? null : new(NextKind.Building, utcNow.AddHours(sites[0].HoursLeft), false, "Building finished", sites[0].Name, true, "a building is finished.");
    }

    /// <summary>A granary has one day less after each daily reset.</summary>
    private static NextStep? Return(IslandSnapshot s, IslandData data, DateTime utcNow)
    {
        var runs = s.GranariesKnown ? s.GranaryRuns.Where((r, i) => i < s.Granaries.Count && s.Granaries[i].Level > 0 && r.DaysLeft > 0).ToList() : [];
        if (runs.Count == 0)
            return null;
        var first = runs.Min(r => r.DaysLeft);
        var start = WorkshopData.SeasonStart(1);
        var home = runs.Where(r => r.DaysLeft == first).ToList();
        return new(NextKind.Granary, start.AddDays(Math.Floor((utcNow - start).TotalDays) + first), true, home.Count == 1 ? "A granary is back" : "Granaries are back",
            "From " + List([.. home.Select(r => data.Expeditions.FirstOrDefault(e => e.Id == r.Expedition)?.Name ?? "their trip").Distinct()]), true, home.Count == 1 ? "a granary is back." : "the granaries are back.");
    }

    private static DateTime Local(NextStep step)
    {
        var at = step.At.ToLocalTime();
        return step.Exact ? at : at.Date.AddHours(Math.Round(at.TimeOfDay.TotalHours));
    }

    private static string Clock(DateTime local) => local.ToString("HH:mm", English);

    private static string Sentence(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static string List(IReadOnlyList<string> names) => names.Count < 2 ? string.Concat(names) : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

    private static string Few(IReadOnlyList<string> names) => names.Count <= FewNames ? List(names) : $"{string.Join(", ", names.Take(FewNames))} and {names.Count - FewNames} more";

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
