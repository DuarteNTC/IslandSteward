using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using IslandSteward.Data;
using IslandSteward.Planning;

/// <summary>Tests the workshop solver against brute force and against agendas published by the community.</summary>
internal static class WorkshopChecks
{
    public static WeekProblem Problem(WorkshopData data, WorkshopSolver solver, int season, int[] levels, int grooveCap, int maxRank, params int[] rest)
    {
        var info = data.Season(season);
        var available = new int[7, solver.Materials.Count];
        for (var d = 0; d < 7; d++)
        {
            for (var m = 0; m < solver.Materials.Count; m++)
                available[d, m] = 100000;
        }

        return new WeekProblem
        {
            WorkshopLevels = levels, GrooveCap = grooveCap, Open = Enumerable.Range(0, 7).Select(d => !rest.Contains(d)).ToArray(),
            Supply = WorkshopSolver.SupplyOf(info), Popularity = WorkshopSolver.PopularityOf(data.PopularityRows[info.Popularity]),
            Allowed = new[] { false }.Concat(data.Crafts.Select(c => c.Rank <= maxRank)).ToArray(), Available = available,
            Stock = Enumerable.Repeat(100000, solver.Materials.Count).ToArray(),
            Cost = solver.Materials.Select(m => 0.5 * data.Prices.GetValueOrDefault(m)).ToArray(), SeedPlots = new int[solver.Materials.Count],
        };
    }

    public static void Run(Action<string, object?, object?> check, WorkshopData data)
    {
        check("price: Potion, workshop I, no groove, average", WorkshopSolver.Price(28, 1, 0, 0, 100), 28);
        check("price: Crook, workshop V, groove 45, strong peak, very high", WorkshopSolver.Price(120, 5, 45, -15, 140), 544); // floor(243.6)=243 * 2.24
        check("season on 2026-12-26", WorkshopData.SeasonNumber(new DateTime(2026, 12, 26, 21, 0, 0, DateTimeKind.Utc)), 227);
        check("season starts on its Tuesday", WorkshopData.SeasonStart(227), new DateTime(2026, 12, 22, 8, 0, 0, DateTimeKind.Utc));
        check("seasons repeat after 100", data.Season(227) == data.Season(127), true);

        // Brute force: two days, one or two workshops, few crafts, tight materials.
        var ratios = new double[24];
        Parallel.For(0, ratios.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, t =>
        {
            var random = new Random(t);
            var solver = new WorkshopSolver(data);
            var p = Problem(data, solver, 100 + t, t % 2 == 0 ? [3] : [2, 1], 20, 20, 0, 1, 4, 5, 6);
            var chosen = data.Crafts.OrderBy(_ => random.Next()).Take(t % 2 == 0 ? 12 : 8).Select(c => c.Row).ToHashSet();
            for (var row = 1; row <= 81; row++)
                p.Allowed[row] = chosen.Contains(row);
            for (var m = 0; m < solver.Materials.Count; m++)
            {
                p.Available[2, m] = random.Next(2, 14);
                p.Available[3, m] = p.Available[2, m] + random.Next(0, 8);
            }

            var best = BruteForce(data, solver, p);
            ratios[t] = best <= 0 ? 1 : solver.Solve(p).Score / best;
        });
        check("solver reaches at least 95% of the brute-force best in 24 small problems", ratios.Min() >= 0.95, true);
        Console.WriteLine($"     worst case {ratios.Min():P1}, equal or better in {ratios.Count(r => r > 0.9999)} of {ratios.Length}");
    }

    private static double BruteForce(WorkshopData data, WorkshopSolver solver, WeekProblem p)
    {
        var chains = new List<AgendaSlot[]> { Array.Empty<AgendaSlot>() };
        void Grow(List<AgendaSlot> chain, int hour)
        {
            var extended = false;
            foreach (var c in data.Crafts.Where(c => p.Allowed[c.Row] && hour + c.Hours <= 24 && (chain.Count == 0 || WorkshopSolver.AreLinked(data.Crafts[chain[^1].Craft - 1], c))))
            {
                extended = true;
                chain.Add(new(c.Row, hour));
                Grow(chain, hour + c.Hours);
                chain.RemoveAt(chain.Count - 1);
            }

            if (!extended && chain.Count > 0)
                chains.Add([.. chain]);
        }

        Grow([], 0);
        var w = p.WorkshopLevels.Length;
        AgendaSlot[][] none = Enumerable.Repeat(Array.Empty<AgendaSlot>(), w).ToArray();
        // Combinations of one day first, then pairs of days. Only the best 250 per day are paired.
        List<AgendaSlot[][]> Day(int d)
        {
            var combos = w == 1 ? chains.Select(c => new[] { c }) : chains.SelectMany(a => chains.Select(b => new[] { a, b }));
            return combos.Select(c => (c, s: Score(d, c))).Where(x => !double.IsInfinity(x.s)).OrderByDescending(x => x.s).Take(250).Select(x => x.c).ToList();
        }

        double Score(int d, AgendaSlot[][] c)
        {
            var days = Enumerable.Repeat(none, 7).ToArray();
            days[d] = c;
            return solver.Rate(p, days).Score;
        }

        var best = 0.0;
        var second = Day(3);
        foreach (var a in Day(2))
        {
            foreach (var b in second)
            {
                var days = Enumerable.Repeat(none, 7).ToArray();
                days[2] = a;
                days[3] = b;
                best = Math.Max(best, solver.Rate(p, days).Score);
            }
        }

        return best;
    }

    /// <summary>Compares with the community's archived agendas: rank 20, four workshops V, all materials.</summary>
    public static void Compare(WorkshopData data, string archive, int count)
    {
        var seasons = JsonDocument.Parse(File.ReadAllText(archive)).RootElement.GetProperty("seasons").EnumerateObject().Take(count).ToList();
        var results = new (string Season, int Theirs, int Ours, double Seconds)[seasons.Count];
        Parallel.For(0, seasons.Count, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            var solver = new WorkshopSolver(data);
            var days = Enumerable.Range(0, 7).Select(_ => Enumerable.Repeat(Array.Empty<AgendaSlot>(), 4).ToArray()).ToArray();
            var rest = new List<int> { 0 };
            foreach (var cycle in seasons[i].Value.GetProperty("cycles").EnumerateObject())
            {
                var day = int.Parse(cycle.Name) - 1;
                if (!cycle.Value.TryGetProperty("main", out var main))
                {
                    rest.Add(day);
                    continue;
                }

                var other = cycle.Value.TryGetProperty("ws4", out var four) ? four : main;
                days[day] = [Slots(main), Slots(main), Slots(main), Slots(other)];
            }

            AgendaSlot[] Slots(JsonElement list)
            {
                var hour = 0;
                return list.EnumerateArray().Select(e =>
                {
                    var slot = new AgendaSlot(e.GetInt32(), hour);
                    hour += data.Crafts[slot.Craft - 1].Hours;
                    return slot;
                }).ToArray();
            }

            var p = Problem(data, solver, int.Parse(seasons[i].Name), [5, 5, 5, 5], 45, 20, [.. rest]);
            var clock = Stopwatch.StartNew();
            var ours = solver.Solve(p, 20);
            results[i] = (seasons[i].Name, solver.Rate(p, days).Value, ours.Value, clock.Elapsed.TotalSeconds);
        });
        foreach (var r in results.Take(12))
            Console.WriteLine($"season {r.Season}: community {r.Theirs:N0}, solver {r.Ours:N0} ({(double)r.Ours / r.Theirs:P1}), {r.Seconds:0.0} s");
        Console.WriteLine($"{results.Length} seasons: average {results.Average(r => (double)r.Ours / r.Theirs):P1}, lowest {results.Min(r => (double)r.Ours / r.Theirs):P1}, {results.Average(r => r.Seconds):0.0} s each");
    }
}
