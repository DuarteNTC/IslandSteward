using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <param name="Have">How many of them live in the pasture.</param>
/// <param name="Catch">How many more to catch.</param>
/// <param name="Extra">How many of them would make room for better ones. Only advice: releasing cannot be undone.</param>
/// <param name="Urgent">How many of the ones to catch a planned craft is waiting for.</param>
public sealed record AnimalChoice(WildAnimal Animal, int Have, int Catch, int Extra, int Urgent);

public enum AnimalUse { Needed, Best, Good, Enough, Closed }

/// <summary>How well an animal suits this island, out of all that exist.</summary>
/// <param name="Score">100 is as good as a recommended one.</param>
/// <param name="Instead">The recommended animal it could stand in for.</param>
public sealed record AnimalRating(WildAnimal Animal, int Have, AnimalUse Use, int Score, WildAnimal? Instead);

/// <param name="Now">What the animals bring on an average day.</param>
/// <param name="Then">The same with the recommended animals.</param>
/// <param name="Planned">Used by the crafts of this week and next that have not started.</param>
/// <param name="PerWeek">What the best crafts of an average later week use.</param>
public sealed record LeavingLine(string Item, uint Id, int Stock, double Now, double Then, int Planned, double PerWeek);

/// <param name="PerDay">Leavings a day with the recommended animals.</param>
/// <param name="Produce">Crops a day it takes.</param>
/// <param name="Week">Cowries an average later week earns with it.</param>
public sealed record FeedChoice(PastureRules.Feed Feed, double PerDay, double Produce, int Week);

/// <param name="WeekNow">Cowries an average later week earns with the animals that are there.</param>
/// <param name="WeekThen">The same with the recommended ones.</param>
public sealed record PasturePlan(int Slots, List<AnimalChoice> Animals, List<LeavingLine> Leavings, List<FeedChoice> Feeds, int WeekNow, int WeekThen, List<AnimalRating> Ratings)
{
    public int Used => this.Animals.Sum(a => a.Have);

    public int ToCatch => this.Animals.Sum(a => a.Catch);
}

/// <summary>How far the comparison of the animals is.</summary>
/// <param name="Part">Of planning the crafts and comparing the animals together, from 0 to 1.</param>
public sealed record AnalysisProgress(string Step, float Part);

// Chooses the animals: first what the planned crafts lack, then what earns most in the weeks after them. The workshop prices of
// every week are known in advance, so it plans those weeks with different pastures and compares.
public sealed partial class AgendaPlanner
{
    private const int WeeksToCompare = PastureRules.WeeksAhead;

    /// <summary>The mood that the food the plugin makes itself keeps the animals in.</summary>
    private const int UsualMood = 2;

    // How the animals are rated: up to three times what the best crafts use still counts, but less and less, so the mix stays balanced.
    private const double UseAtLeast = 5, Buffer = 3;

    // In leavings a week: what being there only at some hours, or only in some weather, may cost.
    private const double RareCost = 0.3;

    // A swap has to bring this many useful leavings a week more, and the weeks have to earn this much more, before a full pasture gets advice.
    private const double WorthSwapping = 3, WorthReleasing = 1.02;

    // From this score on an animal is called a good replacement for a recommended one.
    private const int GoodScore = 90;

    private string[]? leavingNames;

    // One of the later weeks, in the units of WorkshopSolver.WorkOf. They are quicker to plan than this week and next: less is scarce.
    private const double LaterWork = 2.5;

    /// <summary>How long <see cref="BuildPasture"/> takes: weeks for three pastures, for two more if it is full, and for each food but the usual.</summary>
    public static double PastureWork(IslandSnapshot s) => LaterWork * WeeksToCompare
        * (3 + (s.Animals.Count >= PastureRules.Slots(s.Pasture.Level) ? 2 : 0) + PastureRules.Feeds.Count(f => f.Mood != UsualMood));

    /// <summary>Works out the pasture for an agenda. Takes a few seconds.</summary>
    public PasturePlan? BuildPasture(IslandSnapshot s, Plan goals, AgendaPlan agenda, DateTime utcNow, CancellationToken cancel = default)
    {
        var slots = Math.Max(PastureRules.Slots(s.Pasture.Level), s.Animals.Count);
        var levels = s.Workshops.Where(w => w.Level > 0).Select(w => w.Level).ToArray();
        if (slots == 0 || levels.Length == 0)
            return null;
        var season = WorkshopData.SeasonNumber(utcNow);
        var hours = (utcNow - WorkshopData.SeasonStart(season)).TotalHours;
        var c = new Context(s, s.Week, season, (int)(hours / 24), (int)(hours % 24), levels, this.Reserved(goals, s));

        var all = WildAnimal.All;
        var have = all.Select(a => s.Animals.Count(x => x.Type == a.Row)).ToArray();
        var open = Enumerable.Range(0, all.Count).Where(i => all[i].Rank <= s.Rank && (!all[i].Cave || s.VisionRow > 34)).ToArray();
        var planned = this.Uses(c, agenda.Days).GroupBy(u => u.Material).ToDictionary(g => g.Key, g => g.Sum(u => u.Count));

        // What is left of the leavings when the planned two weeks are over.
        var now = this.Yield(Pairs(have), a => s.Animals.Where(x => x.Type == a.Row).Select(x => PastureRules.Bonus(x.Mood)).DefaultIfEmpty(0).Average());
        var days = c.DaysUntil(2, 0);
        var start = this.LeavingNames.Select((name, i) => Math.Max(0, c.Free(data, name) + (now[i] * days) - planned.GetValueOrDefault(name))).ToArray();

        (this.workDone, this.workInAll) = (0, PastureWork(s));

        // How much the best crafts would use if there were always enough.
        var use = this.Later(c, 2, start, [.. this.LeavingNames.Select(_ => 1000.0)], 0, cancel).Used;

        // First what planned crafts are waiting for, then the best mix.
        var then = (int[])have.Clone();
        var urgent = new int[all.Count];
        foreach (var line in agenda.Supply.Where(l => l is { Source: SourceKind.Animal, State: SupplyState.DoNow, CatchCount: > 0 }).OrderBy(l => l.Needed))
        {
            for (var n = 0; n < line.CatchCount && then.Sum() < slots && line.Catch.Count > 0; n++)
            {
                var pick = open.Where(i => all[i].Leaving == line.Item && all[i].Always == line.Catch[0].Always).DefaultIfEmpty(line.Catch[0].Row - 1).MaxBy(i => Gain(then, i));
                then[pick]++;
                urgent[pick]++;
            }
        }

        while (then.Sum() < slots && open.Length > 0)
            then[open.MaxBy(i => Gain(then, i))]++;

        var before = this.Later(c, 2, start, now, 0, cancel);
        var after = this.Later(c, 2, start, Usual(then), 0, cancel);

        // A pasture that was full already: would other animals earn clearly more?
        if (have.Sum() == slots)
        {
            var swapped = (int[])have.Clone();
            for (var n = 0; n < slots; n++)
            {
                var best = (Gain: WorthSwapping, From: -1, To: -1);
                foreach (var from in Enumerable.Range(0, all.Count).Where(i => swapped[i] > 0 && have[i] > 0))
                {
                    var without = (int[])swapped.Clone();
                    without[from]--;
                    var to = open.MaxBy(i => Gain(without, i));
                    var gain = Gain(without, to) - Gain(without, from);
                    if (to != from && gain > best.Gain)
                        best = (gain, from, to);
                }

                if (best.From < 0)
                    break;
                swapped[best.From]--;
                swapped[best.To]++;
            }

            var usual = this.Later(c, 2, start, Usual(have), 0, cancel);
            var changed = this.Later(c, 2, start, Usual(swapped), 0, cancel);
            if (changed.Score > usual.Score * WorthReleasing)
                (then, after) = (swapped, changed);
        }

        var perDay = Usual(then);
        var choices = Enumerable.Range(0, all.Count).Where(i => have[i] > 0 || then[i] > 0)
            .Select(i => new AnimalChoice(all[i], have[i], Math.Max(0, then[i] - have[i]), Math.Max(0, have[i] - then[i]), urgent[i])).ToList();
        var lines = this.LeavingNames.Select((name, i) =>
            new LeavingLine(name, data.Item(name).Id, c.Stock(data, name), now[i], perDay[i], planned.GetValueOrDefault(name), use[i])).ToList();
        var feeds = PastureRules.Feeds.Select(f =>
        {
            var brings = this.Yield(Pairs(then), _ => PastureRules.Bonus(f.Mood));
            var produce = PastureRules.ProducePerDay(f, then.Sum());
            return new FeedChoice(f, brings.Sum(), produce, (int)(f.Mood == UsualMood ? after : this.Later(c, 2, start, brings, produce, cancel)).Value);
        }).ToList();
        return new PasturePlan(slots, choices, lines, feeds, (int)before.Value, (int)after.Value, Rate());

        IEnumerable<(WildAnimal, int)> Pairs(int[] counts) => all.Select((a, i) => (a, counts[i]));

        // Every animal is compared with the recommended ones: how much of their use would be left if it took their place?
        List<AnimalRating> Rate()
        {
            var added = Enumerable.Range(0, all.Count).Where(i => then[i] > have[i]).ToList();
            var rivals = added.Count > 0 ? added : [.. Enumerable.Range(0, all.Count).Where(i => then[i] > 0)];
            return [.. Enumerable.Range(0, all.Count).Select(i =>
            {
                if (!open.Contains(i))
                    return new AnimalRating(all[i], have[i], AnimalUse.Closed, 0, null);
                if (then[i] > have[i])
                    return new AnimalRating(all[i], have[i], urgent[i] > 0 ? AnimalUse.Needed : AnimalUse.Best, 100, null);
                var best = rivals.Where(r => r != i).Select(r =>
                {
                    var without = (int[])then.Clone();
                    without[r]--;
                    return (Rival: r, Part: Gain(without, i) / Math.Max(0.01, Gain(without, r)));
                }).DefaultIfEmpty((Rival: i, Part: 0)).MaxBy(x => x.Part);
                var score = (int)Math.Clamp(100 * best.Part, 0, 100);
                return new AnimalRating(all[i], have[i], score >= GoodScore ? AnimalUse.Good : AnimalUse.Enough, score, score >= GoodScore ? all[best.Rival] : null);
            }).OrderBy(r => r.Use).ThenByDescending(r => r.Score).ThenBy(r => r.Animal.Row)];
        }

        double[] Usual(int[] counts) => this.Yield(Pairs(counts), _ => PastureRules.Bonus(UsualMood));

        double Worth(int[] counts) => Usual(counts).Select((rate, i) =>
        {
            var wanted = Math.Max(UseAtLeast, use[i]);
            var part = Math.Min(Buffer, 7 * rate / wanted);
            return wanted * (part - (part * part / (2 * Buffer)));
        }).Sum();

        double Gain(int[] counts, int animal)
        {
            var more = (int[])counts.Clone();
            more[animal]++;
            return Worth(more) - Worth(counts) - (RareCost * ((all[animal].Time != null ? 1 : 0) + (all[animal].Weather != null ? 1 : 0)));
        }
    }

    private string[] LeavingNames => this.leavingNames ??= [.. WildAnimal.All.Select(a => a.Leaving).Distinct().Order()];

    /// <summary>What a pasture brings per day, one number per leaving.</summary>
    private double[] Yield(IEnumerable<(WildAnimal Animal, int Count)> animals, Func<WildAnimal, double> bonus)
    {
        var result = new double[this.LeavingNames.Length];
        foreach (var (animal, count) in animals)
        {
            result[Array.IndexOf(this.LeavingNames, animal.Leaving)] += count;
            result[Array.IndexOf(this.LeavingNames, animal.Bonus)] += count * bonus(animal);
        }

        return result;
    }

    /// <summary>Plans a few weeks one after the other with what the pasture brings, and hands on what is left over.</summary>
    /// <param name="perDay">Leavings a day.</param>
    /// <param name="produce">Crops a day that are eaten.</param>
    private (double Score, double Value, double[] Used) Later(Context c, int firstOffset, double[] start, double[] perDay, double produce, CancellationToken cancel)
    {
        var stock = (double[])start.Clone();
        var used = new double[stock.Length];
        double score = 0, value = 0;
        for (var week = 0; week < WeeksToCompare; week++)
        {
            var solution = this.solver.Solve(this.LaterProblem(c, firstOffset + week, stock, perDay, produce), 0, cancel);
            this.Worked(LaterWork);
            score += solution.Score;
            value += solution.Value;
            var taken = new double[stock.Length];
            foreach (var (material, count) in solution.Days.SelectMany(d => d).SelectMany(w => w).SelectMany(slot => workshops.Crafts[slot.Craft - 1].Materials))
            {
                if (Array.IndexOf(this.LeavingNames, material) is >= 0 and var i)
                    taken[i] += count;
            }

            for (var i = 0; i < stock.Length; i++)
            {
                stock[i] = stock[i] + (7 * perDay[i]) - taken[i];
                used[i] += taken[i] / WeeksToCompare;
            }
        }

        // What is left has a use later, but not a certain one.
        score += stock.Select((s, i) => Math.Max(0, Math.Min(s, 30)) * 0.5 * workshops.Prices.GetValueOrDefault(this.LeavingNames[i])).Sum();
        return (score / WeeksToCompare, value / WeeksToCompare, used);
    }

    /// <summary>A week further ahead, with a full cropland, two rest days and everything that can be gathered.</summary>
    private WeekProblem LaterProblem(Context c, int offset, double[] stock, double[] perDay, double produce)
    {
        var info = workshops.Season(c.Season + offset);
        var names = this.solver.Materials;
        var available = new int[7, names.Count];
        var now = new int[names.Count];
        var cost = new double[names.Count];
        var seeds = new int[names.Count];
        var plotsPerDay = Math.Max(0, (c.Snapshot.Crops.Count / 2.0) - (produce / WorkshopSolver.PlotYield));
        var rare = c.Snapshot.Granaries.Where(g => g.Level > 0).Sum(g => g.Level + 1) / 2.0;
        for (var m = 0; m < names.Count; m++)
        {
            var name = names[m];
            cost[m] = 0.5 * workshops.Prices.GetValueOrDefault(name);
            var leaving = Array.IndexOf(this.LeavingNames, name);
            var crop = workshops.Crops.FirstOrDefault(x => x.Crop == name);
            if (crop != null)
                seeds[m] = this.SeedsFor(c, crop) >= Plenty ? Plenty : 0;
            else if (leaving < 0 && this.CanGather(c.Snapshot, data.Item(name)))
                now[m] = Plenty;
            else if (leaving >= 0)
                now[m] = (int)Math.Max(0, stock[leaving]);
            for (var d = 0; d < 7; d++)
            {
                available[d, m] = now[m] + (leaving >= 0 ? (int)(perDay[leaving] * d)
                    : this.OpenExpeditions(c).Any(e => e.Rare == name) ? (int)(rare * d / 2) + 5 : 0);
            }
        }

        return new WeekProblem
        {
            WorkshopLevels = c.Levels, GrooveCap = GrooveCaps[c.Snapshot.Landmarks.Count(l => l.Id != 0 && !l.Constructing)],
            Open = [false, true, true, true, true, true, false], Supply = WorkshopSolver.SupplyOf(info),
            Popularity = WorkshopSolver.PopularityOf(workshops.PopularityRows[info.Popularity]),
            Allowed = new[] { false }.Concat(workshops.Crafts.Select(x => x.Rank <= c.Snapshot.Rank)).ToArray(),
            Available = available, Stock = now, Cost = cost, SeedPlots = seeds, Plots = [.. Enumerable.Range(0, 7).Select(d => (int)(plotsPerDay * (d + 1)))],
        };
    }
}
