using System;
using System.Collections.Generic;
using System.Linq;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <summary>A growing plant that nothing needs, and what has to grow there instead so that a scheduled craft gets its material.</summary>
/// <param name="Plot">Index of the plot, starting at 0.</param>
/// <param name="SowBy">Sown any later, it would not be ripe in time. In UTC.</param>
public sealed record CropFix(int Plot, CropInfo Old, CropInfo New, DateTime SowBy)
{
    /// <summary>Start of the craft that gets its material this way.</summary>
    public DateTime Saves => this.SowBy.AddHours(CropClock.GrowHours);
}

/// <summary>One crop on the cropland, compared with what the crafts of this week and the next take.</summary>
/// <param name="Free">Stock that is not set aside for a building.</param>
/// <param name="Spare">Plots of it that nothing needs.</param>
/// <param name="Short">Items that will be missing when a craft starts.</param>
public sealed record CropCheck(CropInfo Crop, int Plots, int Free, int Needed, int Spare, int Short);

public sealed partial class AgendaPlanner
{
    private const int HoursToSpare = 1; // to get the seeds and walk there

    private Dictionary<string, List<(DateTime At, string Material, int Count)>> UsesByMaterial(Context c, List<PlannedDay> days) =>
        this.Uses(c, days).GroupBy(u => u.Material).ToDictionary(g => g.Key, g => g.OrderBy(u => u.At).ToList());

    /// <summary>Every crop that grows or is needed.</summary>
    private List<CropCheck> CheckCrops(Context c, List<PlannedDay> days)
    {
        var uses = this.UsesByMaterial(c, days);
        return [.. workshops.Crops.Where(x => this.Growing(c, x.Crop) > 0 || uses.ContainsKey(x.Crop)).Select(x =>
        {
            var plots = this.Growing(c, x.Crop);
            var use = uses.GetValueOrDefault(x.Crop, []);
            var free = c.Free(data, x.Crop);
            var gaps = Follow(use, free, this.Arrivals(c, x.Crop, SourceKind.Crop, GranaryRoute.None)).Gaps;
            var needed = use.Sum(u => u.Count);
            var spare = Math.Clamp((free + (plots * WorkshopSolver.PlotYield) - needed) / WorkshopSolver.PlotYield, 0, plots);
            return new CropCheck(x, plots, free, needed, gaps.Count > 0 ? 0 : spare, gaps.Count > 0 ? gaps.Max(g => g.Count) : 0);
        }).OrderByDescending(x => x.Short).ThenByDescending(x => x.Plots)];
    }

    /// <summary>A plot that has to be sown because a craft would lack a crop.</summary>
    /// <param name="Free">When the plot that is meant for it can be sown.</param>
    private sealed record PlotStep(CropInfo Crop, DateTime SowBy, bool Scheduled, DateTime Free)
    {
        public bool Late => this.Free > this.SowBy;
    }

    /// <summary>
    /// Everything that still has to be sown for both weeks, each with a plot of its own: what is needed first gets the plot that is free first.
    /// A plot can be sown again two days later.
    /// </summary>
    /// <param name="fixes">Plants that will be dug up. These plots, and what is sown there, are left out.</param>
    private List<PlotStep> SharePlots(Context c, List<PlannedDay> days, IReadOnlyList<CropFix> fixes)
    {
        var scheduled = this.Uses(c, days, true).Select(u => (u.At, u.Material)).ToHashSet();
        var wanted = new List<PlotStep>();
        foreach (var (name, use) in this.UsesByMaterial(c, days))
        {
            if (workshops.Crops.FirstOrDefault(x => x.Crop == name) is not { } crop)
                continue;
            var gaps = Follow(use, c.Free(data, name), this.Arrivals(c, name, SourceKind.Crop, GranaryRoute.None)).Gaps;
            for (var n = 1; gaps.Count > 0 && n <= Plots(gaps.Max(g => g.Count)); n++)
            {
                // The first plot has to be sown two days before the first craft that lacks something, the next one before the first craft that lacks more, and so on.
                var at = gaps.First(g => Plots(g.Count) >= n).At;
                wanted.Add(new(crop, at.AddHours(-CropClock.GrowHours), scheduled.Contains((at, name)), DateTime.MaxValue));
            }
        }

        foreach (var fix in fixes)
            wanted.Remove(wanted.First(w => w.Crop == fix.New && w.SowBy == fix.SowBy));

        var result = Share(wanted.OrderBy(w => w.SowBy));

        // What is in the agenda already comes before what is only planned, but only if both do not fit.
        return result.Any(r => r is { Scheduled: true, Late: true }) ? Share(wanted.OrderByDescending(w => w.Scheduled).ThenBy(w => w.SowBy)) : result;

        List<PlotStep> Share(IOrderedEnumerable<PlotStep> steps)
        {
            var free = new PriorityQueue<DateTime, DateTime>(CropClock.FreeAt(c.Snapshot, c.Now)
                .Where((_, plot) => !c.Snapshot.Crops[plot].Cared && fixes.All(f => f.Plot != plot)).Select(at => (at, at)));
            var shared = new List<PlotStep>();
            foreach (var step in steps.ThenBy(w => w.Crop.Row))
            {
                if (!free.TryDequeue(out var at, out _))
                {
                    shared.Add(step);
                    continue;
                }

                shared.Add(step with { Free = at });
                free.Enqueue(at.AddHours(CropClock.GrowHours), at.AddHours(CropClock.GrowHours));
            }

            return shared;
        }
    }

    /// <summary>
    /// What to dig up so that every craft in the agenda gets its crops. Nothing is dug up if an empty plot or the next harvest is early enough,
    /// if a craft needs the old plant, or if the craft is not in the agenda yet: the plan for it could still change.
    /// </summary>
    private List<CropFix> FixCrops(Context c, List<PlannedDay> days)
    {
        var uses = this.UsesByMaterial(c, days);
        var scheduled = this.Uses(c, days, true).Select(u => (u.At, u.Material)).ToHashSet();
        var steps = new List<(CropInfo Crop, DateTime SowBy)>();
        foreach (var crop in workshops.Crops.Where(x => uses.ContainsKey(x.Crop)))
        {
            var gaps = Follow(uses[crop.Crop], c.Free(data, crop.Crop), this.Arrivals(c, crop.Crop, SourceKind.Crop, GranaryRoute.None)).Gaps.Where(g => scheduled.Contains((g.At, crop.Crop))).ToList();
            var plots = gaps.Count == 0 ? 0 : Plots(gaps.Max(g => g.Count));
            steps.AddRange(Enumerable.Range(1, plots).Select(n => (crop, gaps.First(g => Plots(g.Count) >= n).At.AddHours(-CropClock.GrowHours))));
        }

        // The most urgent plants get the plots that are free first. Only what comes too late even then needs another plot.
        var free = CropClock.FreeAt(c.Snapshot, c.Now).Select((at, plot) => (At: at, Plot: plot)).Where(p => !c.Snapshot.Crops[p.Plot].Cared).OrderBy(p => p.At).ToList();
        var dug = new HashSet<int>();
        var fixes = new List<CropFix>();
        foreach (var (crop, sowBy) in steps.OrderBy(s => s.SowBy))
        {
            if (free.Count > 0 && free[0].At <= sowBy)
            {
                free.RemoveAt(0);
                continue;
            }

            // The clock only counts whole hours, so up to one more has passed already.
            if (sowBy <= c.Now.AddHours(HoursToSpare) || this.SeedsFor(c, crop) <= fixes.Count(f => f.New == crop))
                continue;
            var plot = free.Select(p => p.Plot).Where(p => c.Snapshot.Crops[p].Type != crop.Row && NotNeeded(p))
                .OrderByDescending(p => Surplus(Old(p))).ThenByDescending(p => CropClock.RipeAt(c.Snapshot, p, c.Now)).Cast<int?>().FirstOrDefault();
            if (plot is not { } chosen)
                continue;
            dug.Add(chosen);
            free.RemoveAll(p => p.Plot == chosen);
            fixes.Add(new(chosen, Old(chosen), crop, sowBy));
        }

        return fixes;

        CropInfo Old(int plot) => workshops.Crops.First(x => x.Row == c.Snapshot.Crops[plot].Type);

        int Surplus(CropInfo old) => c.Free(data, old.Crop) + ((this.Growing(c, old.Crop) - dug.Count(p => Old(p) == old)) * WorkshopSolver.PlotYield)
            - uses.GetValueOrDefault(old.Crop, []).Sum(u => u.Count);

        // Without this plant, every craft still gets exactly what it gets with it.
        bool NotNeeded(int plot)
        {
            if (c.Snapshot.Crops[plot].Type == 0)
                return false;
            var old = Old(plot);
            var use = uses.GetValueOrDefault(old.Crop, []);
            var without = dug.Append(plot).ToHashSet();
            return Follow(use, c.Free(data, old.Crop), this.Arrivals(c, old.Crop, SourceKind.Crop, GranaryRoute.None)).Gaps
                .SequenceEqual(Follow(use, c.Free(data, old.Crop), this.Arrivals(c, old.Crop, SourceKind.Crop, GranaryRoute.None, without)).Gaps);
        }
    }
}
