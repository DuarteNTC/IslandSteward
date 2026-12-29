using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using IslandSteward.Data;

namespace IslandSteward.Planning;

/// <param name="Craft">Row in MJICraftworksObject.</param>
/// <param name="Hour">0 to 23, counted from the daily reset.</param>
public readonly record struct AgendaSlot(int Craft, int Hour);

/// <summary>One workshop week to plan. Days are 0 to 6, day 0 is Tuesday.</summary>
public sealed class WeekProblem
{
    /// <summary>Level of each built workshop, 1 to 5.</summary>
    public required int[] WorkshopLevels { get; init; }
    public required int GrooveCap { get; init; }
    public int GrooveStart { get; init; }

    /// <summary>Days that may be planned. Rest days and past days are false.</summary>
    public required bool[] Open { get; init; }

    /// <summary>First hour that may be used, per day.</summary>
    public int[] FirstHour { get; init; } = new int[7];

    /// <summary>[craft row, day] supply points at the start of the day, without what this week's plan makes.</summary>
    public required int[,] Supply { get; init; }

    /// <summary>[craft row] in percent.</summary>
    public required int[] Popularity { get; init; }

    /// <summary>[craft row]</summary>
    public required bool[] Allowed { get; init; }

    /// <summary>[day, material] how much can be there when the day starts, counted from the beginning of the plan.</summary>
    public required int[,] Available { get; init; }

    /// <summary>[material] what is there now. Using more than that means gathering.</summary>
    public required int[] Stock { get; init; }

    /// <summary>[material] cowries lost by using one instead of selling it.</summary>
    public required double[] Cost { get; init; }

    /// <summary>[material] how many plots can be sown with it. 0 for everything that is not a crop.</summary>
    public required int[] SeedPlots { get; init; }

    /// <summary>[day] plots that can be harvested before the day starts.</summary>
    public int[] Plots { get; init; } = new int[7];

    /// <summary>[day, workshop] agenda that already exists and is left alone.</summary>
    public AgendaSlot[]?[,]? Fixed { get; init; }
}

public sealed record WeekSolution(AgendaSlot[][][] Days, int Value, int[] DayValues, double Score);

/// <summary>
/// Finds an agenda with a high cowrie value: it lists the best chains of linked crafts for every day, then improves the whole week
/// one workshop at a time, always pricing the full week with groove, supply and materials.
/// </summary>
public sealed class WorkshopSolver
{
    public const int PlotYield = 5;

    // Points a craft's supply moves by at the start of each day, by peak. Negative is scarce, so expensive.
    private static readonly Dictionary<string, int[]> SupplyPaths = new()
    {
        ["2W"] = [-4, -4, 10, 0, 0, 0, 0], ["2S"] = [-8, -7, 15, 0, 0, 0, 0],
        ["3W"] = [0, -4, -4, 10, 0, 0, 0], ["3S"] = [0, -8, -7, 15, 0, 0, 0],
        ["4W"] = [0, 0, -4, -4, 10, 0, 0], ["4S"] = [0, 0, -8, -7, 15, 0, 0],
        ["5W"] = [0, 0, 0, -4, -4, 10, 0], ["5S"] = [0, 0, 0, -8, -7, 15, 0],
        ["6W"] = [0, -1, 5, -4, -4, -4, 10], ["6S"] = [0, -1, 8, -7, -8, -7, 15],
        ["7W"] = [0, -1, 8, -3, -4, -4, -4], ["7S"] = [0, -1, 8, 0, -7, -8, -7],
    };

    private static readonly int[] PopularityPercent = [0, 140, 120, 100, 80];

    private readonly WorkshopData data;
    private readonly string[] materials;
    private readonly int[] hours;
    private readonly int[] values;
    private readonly int[][] links;
    private readonly (int Material, int Count)[][] recipes;

    // Scratch space of the week evaluation. One solver must not be used by two threads at once.
    private readonly int[] made = new int[82];
    private readonly int[] used;
    private readonly int[] next = new int[4];
    private readonly int[] finishedNow = new int[4];

    public WorkshopSolver(WorkshopData data)
    {
        this.data = data;
        this.materials = data.Crafts.SelectMany(c => c.Materials.Keys).Distinct().Order().ToArray();
        this.used = new int[this.materials.Length];
        this.hours = new int[82];
        this.values = new int[82];
        this.links = new int[82][];
        this.recipes = new (int, int)[82][];
        this.links[0] = [];
        this.recipes[0] = [];
        foreach (var craft in data.Crafts)
        {
            this.hours[craft.Row] = craft.Hours;
            this.values[craft.Row] = craft.Value;
            this.links[craft.Row] = data.Crafts.Where(o => AreLinked(craft, o)).Select(o => o.Row).ToArray();
            this.recipes[craft.Row] = craft.Materials.Select(m => (Array.IndexOf(this.materials, m.Key), m.Value)).ToArray();
        }
    }

    public IReadOnlyList<string> Materials => this.materials;

    public static bool AreLinked(CraftInfo a, CraftInfo b) => a.Row != b.Row && a.Themes.Intersect(b.Themes).Any();

    /// <summary>Supply points of every craft at the start of every day, if nothing is crafted.</summary>
    public static int[,] SupplyOf(SeasonInfo season)
    {
        var result = new int[82, 7];
        for (var row = 1; row <= 81; row++)
        {
            var path = SupplyPaths[season.Peaks.Substring((row - 1) * 2, 2)];
            var points = 0;
            for (var day = 0; day < 7; day++)
                result[row, day] = points += path[day];
        }

        return result;
    }

    public static int[] PopularityOf(string row) => new[] { 0 }.Concat(row.Select(c => PopularityPercent[c - '0'])).ToArray();

    /// <summary>0 nonexistent, 1 insufficient, 2 sufficient, 3 surplus, 4 overflowing.</summary>
    public static int SupplyLevel(int points) => points < -8 ? 0 : points < 0 ? 1 : points < 8 ? 2 : points < 16 ? 3 : 4;

    private static int SupplyPercent(int points) => points < -8 ? 160 : points < 0 ? 130 : points < 8 ? 100 : points < 16 ? 80 : 60;

    /// <summary>Price of one finished item.</summary>
    public static int Price(int value, int level, int groove, int supply, int popularity) =>
        value * (9 + level) * (100 + groove) / 1000 * (SupplyPercent(supply) * popularity) / 10000;

    /// <summary>About how long a week takes to plan: 1 for each day with something to fill, and a quarter of that for each improvement round.</summary>
    public static double WorkOf(WeekProblem p, int effort) =>
        Enumerable.Range(0, 7).Count(d => p.Open[d] && Enumerable.Range(0, p.WorkshopLevels.Length).Any(w => p.Fixed?[d, w] == null)) * (1 + (effort * RoundWork));

    private const double RoundWork = 0.25;

    /// <summary>Plans the week. <paramref name="effort"/> is the number of improvement rounds after the first good agenda.</summary>
    /// <param name="worked">Told after every part how much of <see cref="WorkOf"/> it was.</param>
    public WeekSolution Solve(WeekProblem p, int effort = 60, CancellationToken cancel = default, Action<double>? worked = null)
    {
        var workshops = p.WorkshopLevels.Length;
        var plan = new Chain[7, workshops];
        for (var d = 0; d < 7; d++)
        {
            for (var w = 0; w < workshops; w++)
                plan[d, w] = p.Fixed?[d, w] is { } slots ? this.MakeChain(slots) : Chain.Empty;
        }

        var cells = new List<(int Day, int Workshop)>();
        var candidates = new Chain[7][];
        for (var d = 0; d < 7; d++)
        {
            candidates[d] = [];
            var free = Enumerable.Range(0, workshops).Where(w => p.Open[d] && p.Fixed?[d, w] == null).ToList();
            if (free.Count == 0)
                continue;
            candidates[d] = this.ListChains(p, d, free.Count, this.LimitsFor(p, plan, d), 250, cancel);
            cells.AddRange(free.Select(w => (d, w)));
            worked?.Invoke(1);
        }

        var score = this.Evaluate(p, plan, null);
        this.Improve(p, plan, cells, candidates, ref score, cancel);

        // Empty one or two days and fill them again. This gets out of agendas that no single change can improve.
        // With scarce materials, every second time the chains are listed anew from what the other days leave over.
        var scarce = Enumerable.Range(0, 7).Any(d => p.Open[d] && Enumerable.Range(0, this.materials.Length).Any(m => p.Available[d, m] < 300));
        var random = new Random(1);
        var openDays = cells.Select(c => c.Day).Distinct().ToList();
        for (var round = 0; round < effort && openDays.Count > 0; round++)
        {
            cancel.ThrowIfCancellationRequested();
            var trial = (Chain[,])plan.Clone();
            var days = openDays.OrderBy(_ => random.Next()).Take(1 + (round % 2)).ToHashSet();
            var part = cells.Where(c => days.Contains(c.Day)).OrderBy(_ => random.Next()).ToList();
            foreach (var (d, w) in part)
                trial[d, w] = Chain.Empty;
            var trialScore = this.Evaluate(p, trial, null);
            if (scarce && round % 4 < 2)
            {
                foreach (var (d, w) in part)
                {
                    var fresh = new Chain[7][];
                    fresh[d] = this.ListChains(p, d, 1, this.LimitsFor(p, trial, d), 40, cancel);
                    this.Improve(p, trial, [(d, w)], fresh, ref trialScore, cancel);
                }
            }

            this.Improve(p, trial, part, candidates, ref trialScore, cancel);
            if (trialScore > score + 0.001)
            {
                plan = trial;
                score = trialScore;
            }

            worked?.Invoke(openDays.Count * RoundWork);
        }

        this.Improve(p, plan, cells, candidates, ref score, cancel);
        var dayValues = new int[7];
        this.Evaluate(p, plan, dayValues);
        var result = new AgendaSlot[7][][];
        for (var d = 0; d < 7; d++)
            result[d] = Enumerable.Range(0, workshops).Select(w => plan[d, w].ToSlots(this.hours)).ToArray();
        return new WeekSolution(result, dayValues.Sum(), dayValues, score);
    }

    /// <summary>Value of a given agenda, for tests and for what is already scheduled.</summary>
    public (int Value, double Score) Rate(WeekProblem p, AgendaSlot[][][] days)
    {
        var plan = new Chain[7, p.WorkshopLevels.Length];
        for (var d = 0; d < 7; d++)
        {
            for (var w = 0; w < p.WorkshopLevels.Length; w++)
                plan[d, w] = this.MakeChain(days[d][w]);
        }

        var values = new int[7];
        var score = this.Evaluate(p, plan, values);
        return (values.Sum(), score);
    }

    private void Improve(WeekProblem p, Chain[,] plan, List<(int Day, int Workshop)> cells, Chain[][] candidates, ref double score, CancellationToken cancel)
    {
        var workshops = p.WorkshopLevels.Length;
        for (var pass = 0; pass < 10; pass++)
        {
            var before = score;

            // The same chain in every free workshop: more groove, and often the only way to use a strong peak fully.
            foreach (var day in cells.Select(c => c.Day).Distinct())
            {
                cancel.ThrowIfCancellationRequested();
                var own = cells.Where(c => c.Day == day).Select(c => c.Workshop).ToArray();
                if (own.Length < 2)
                    continue;
                var old = Enumerable.Range(0, workshops).Select(w => plan[day, w]).ToArray();
                Chain? best = null;
                foreach (var chain in candidates[day])
                {
                    foreach (var w in own)
                        plan[day, w] = chain;
                    var value = this.Evaluate(p, plan, null);
                    if (value > score + 0.001)
                    {
                        score = value;
                        best = chain;
                    }
                }

                foreach (var w in own)
                    plan[day, w] = best ?? old[w];
            }

            foreach (var (day, workshop) in cells)
            {
                cancel.ThrowIfCancellationRequested();
                var best = plan[day, workshop];
                foreach (var chain in candidates[day])
                {
                    plan[day, workshop] = chain;
                    var value = this.Evaluate(p, plan, null);
                    if (value > score + 0.001)
                    {
                        score = value;
                        best = chain;
                    }
                }

                plan[day, workshop] = best;
            }

            if (score < before + 0.001)
                return;
        }
    }

    /// <summary>Prices the whole week. Minus infinity if the materials do not allow it.</summary>
    private double Evaluate(WeekProblem p, Chain[,] plan, int[]? dayValues)
    {
        Array.Clear(this.made);
        Array.Clear(this.used);
        var workshops = p.WorkshopLevels.Length;
        var groove = p.GrooveStart;
        long total = 0;
        for (var day = 0; day < 7; day++)
        {
            var any = false;
            for (var w = 0; w < workshops; w++)
            {
                var chain = plan[day, w];
                this.next[w] = 0;
                if (chain.Crafts.Length == 0)
                    continue;
                any = true;
                if (p.Fixed?[day, w] != null)
                    continue; // Its materials are already taken out of the stock.
                foreach (var (material, count) in chain.Materials)
                    this.used[material] += count;
            }

            if (!any)
                continue;
            if (!this.HasMaterials(p, day))
                return double.NegativeInfinity;

            long value = 0;
            for (var hour = 4; hour <= 24; hour++)
            {
                var gained = 0;
                var finished = 0;
                for (var w = 0; w < workshops; w++)
                {
                    var chain = plan[day, w];
                    var i = this.next[w];
                    if (i >= chain.Crafts.Length || chain.Ends[i] != hour)
                        continue;
                    var craft = chain.Crafts[i];
                    var price = Price(this.values[craft], p.WorkshopLevels[w], groove, p.Supply[craft, day] + this.made[craft], p.Popularity[craft]);
                    value += chain.Efficient[i] ? 2 * price : price;
                    gained += chain.Efficient[i] ? 1 : 0;
                    this.next[w]++;
                    this.finishedNow[finished++] = chain.Efficient[i] ? -craft : craft;
                }

                // Crafts that finish in the same hour do not lower each other's price.
                for (var i = 0; i < finished; i++)
                    this.made[Math.Abs(this.finishedNow[i])] += this.finishedNow[i] < 0 ? 2 : 1;
                groove = Math.Min(p.GrooveCap, groove + gained);
            }

            total += value;
            if (dayValues != null)
                dayValues[day] = (int)value;
        }

        double score = total;
        for (var m = 0; m < this.used.Length; m++)
        {
            if (this.used[m] == 0)
                continue;
            score -= this.used[m] * p.Cost[m];
            if (this.used[m] > p.Stock[m])
                score -= 0.5 * (this.used[m] - p.Stock[m]); // Prefers what is in stock when the difference is small.
        }

        return score;
    }

    private bool HasMaterials(WeekProblem p, int day)
    {
        var plots = 0;
        for (var m = 0; m < this.used.Length; m++)
        {
            var missing = this.used[m] - p.Available[day, m];
            if (missing <= 0 || this.used[m] == 0)
                continue;
            var needed = (missing + PlotYield - 1) / PlotYield;
            plots += needed;
            if (needed > p.SeedPlots[m])
                return false;
        }

        return plots <= p.Plots[day];
    }

    /// <summary>How much of each material a new chain on this day may use, after everything else in the plan.</summary>
    private int[] LimitsFor(WeekProblem p, Chain[,] plan, int day)
    {
        var use = new int[this.materials.Length];
        var limit = new int[this.materials.Length];
        Array.Fill(limit, int.MaxValue);
        for (var d = 0; d < 7; d++)
        {
            for (var w = 0; w < p.WorkshopLevels.Length; w++)
            {
                if (p.Fixed?[d, w] != null)
                    continue;
                foreach (var (material, count) in plan[d, w].Materials)
                    use[material] += count;
            }

            // Using something today also takes it away from every later day of the plan.
            for (var m = 0; d >= day && m < use.Length; m++)
                limit[m] = Math.Min(limit[m], p.Available[d, m] + (PlotYield * Math.Min(p.Plots[d], p.SeedPlots[m])) - use[m]);
        }

        return limit;
    }

    /// <summary>All chains of linked crafts that fill the day, cut down to the ones worth trying.</summary>
    private Chain[] ListChains(WeekProblem p, int day, int workshops, int[] limit, int keepBest, CancellationToken cancel)
    {
        const int KeepPerCraft = 5;
        var crafts = new int[6];
        var room = 24 - p.FirstHour[day];
        var alone = new TopList(keepBest);
        var together = new TopList(keepBest);
        var perCraft = Enumerable.Range(0, 82).Select(_ => new TopList(KeepPerCraft)).ToArray();
        var allowed = new bool[82];
        for (var row = 1; row <= 81; row++)
        {
            allowed[row] = p.Allowed[row] && this.recipes[row].All(r => r.Count <= limit[r.Material]);
        }

        var level = p.WorkshopLevels.Max();
        var groove = Math.Min(p.GrooveCap, p.GrooveStart + (day * 2 * workshops));
        // What the chain being built already uses.
        var inUse = new int[this.materials.Length];
        for (var first = 1; first <= 81; first++)
        {
            cancel.ThrowIfCancellationRequested();
            if (Fits(first, room))
                Extend(0, first, room, 0, 0, true);
        }

        var result = new Dictionary<string, Chain> { [string.Empty] = Chain.Empty };
        foreach (var list in perCraft.Append(alone).Append(together))
        {
            foreach (var chain in list.Items)
                result.TryAdd(string.Join(',', chain), this.MakeChain(chain, p.FirstHour[day]));
        }

        return [.. result.Values];

        bool Fits(int craft, int left) =>
            allowed[craft] && this.hours[craft] <= left && Array.TrueForAll(this.recipes[craft], r => inUse[r.Material] + r.Count <= limit[r.Material]);

        void Extend(int count, int craft, int left, double soloScore, double sharedScore, bool linked)
        {
            var before = 0;
            for (var i = 0; i < count; i++)
                before += crafts[i] == craft ? (i == 0 ? 1 : 2) : 0;
            crafts[count] = craft;
            var cost = 0.0;
            foreach (var (material, amount) in this.recipes[craft])
            {
                cost += amount * p.Cost[material];
                inUse[material] += amount;
            }

            var times = count == 0 || !linked ? 1 : 2;
            var grooveNow = Math.Min(p.GrooveCap, groove + count);
            soloScore += (times * Price(this.values[craft], level, grooveNow, p.Supply[craft, day] + before, p.Popularity[craft])) - cost;
            sharedScore += (times * Price(this.values[craft], level, grooveNow, p.Supply[craft, day] + (before * workshops), p.Popularity[craft])) - cost;
            left -= this.hours[craft];
            count++;

            var chain = crafts.AsSpan(0, count);
            alone.Add(soloScore, chain);
            if (workshops > 1 && this.FitsTimes(workshops, inUse, limit))
                together.Add(sharedScore, chain);
            foreach (var c in chain)
                perCraft[c].Add(soloScore, chain);

            var extended = false;
            foreach (var other in this.links[craft])
            {
                if (!Fits(other, left))
                    continue;
                extended = true;
                Extend(count, other, left, soloScore, sharedScore, true);
            }

            // Nothing linked is possible: an ordinary craft is still better than an idle workshop.
            for (var other = 1; !extended && left >= 4 && other <= 81; other++)
            {
                if (Fits(other, left))
                    Extend(count, other, left, soloScore, sharedScore, false);
            }

            foreach (var (material, amount) in this.recipes[craft])
                inUse[material] -= amount;
        }
    }

    private bool FitsTimes(int times, int[] use, int[] limit)
    {
        for (var m = 0; m < use.Length; m++)
        {
            if (use[m] > 0 && use[m] * times > limit[m])
                return false;
        }

        return true;
    }

    private Chain MakeChain(int[] crafts, int start)
    {
        var slots = new AgendaSlot[crafts.Length];
        for (var i = 0; i < crafts.Length; i++)
        {
            slots[i] = new(crafts[i], start);
            start += this.hours[crafts[i]];
        }

        return this.MakeChain(slots);
    }

    private Chain MakeChain(AgendaSlot[] slots)
    {
        slots = [.. slots.OrderBy(s => s.Hour)];
        var use = new Dictionary<int, int>();
        foreach (var slot in slots)
        {
            foreach (var (material, count) in this.recipes[slot.Craft])
                use[material] = use.GetValueOrDefault(material) + count;
        }

        var efficient = new bool[slots.Length];
        for (var i = 1; i < slots.Length; i++)
        {
            efficient[i] = slots[i - 1].Hour + this.hours[slots[i - 1].Craft] == slots[i].Hour
                && AreLinked(this.data.Crafts[slots[i - 1].Craft - 1], this.data.Crafts[slots[i].Craft - 1]);
        }

        return new Chain(slots.Select(s => s.Craft).ToArray(), slots.Select(s => s.Hour + this.hours[s.Craft]).ToArray(), efficient,
            use.Select(u => (u.Key, u.Value)).ToArray());
    }

    private sealed record Chain(int[] Crafts, int[] Ends, bool[] Efficient, (int Material, int Count)[] Materials)
    {
        public static readonly Chain Empty = new([], [], [], []);

        public AgendaSlot[] ToSlots(int[] hours) => this.Crafts.Select((c, i) => new AgendaSlot(c, this.Ends[i] - hours[c])).ToArray();
    }

    /// <summary>Keeps the best few chains without sorting all of them.</summary>
    private sealed class TopList(int size)
    {
        private readonly PriorityQueue<int[], double> queue = new();

        public IEnumerable<int[]> Items => this.queue.UnorderedItems.Select(i => i.Element);

        public void Add(double score, ReadOnlySpan<int> chain)
        {
            if (this.queue.Count == size)
            {
                if (this.queue.TryPeek(out _, out var worst) && score <= worst)
                    return;
                this.queue.Dequeue();
            }

            this.queue.Enqueue(chain.ToArray(), score);
        }
    }
}
