using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

public enum SourceKind { Gather, Animal, Crop, Granary }

/// <param name="Existing">Already in the game's agenda, so the plugin leaves it alone.</param>
/// <param name="Workshops">One list per built workshop.</param>
public sealed record PlannedDay(int Season, int Day, bool Rest, bool Existing, List<AgendaSlot[]> Workshops, int Value)
{
    public DateTime Start => WorkshopData.SeasonStart(this.Season).AddDays(this.Day);
}

/// <param name="Need">Used by the planned agenda, plus what goals of the current rank need.</param>
/// <param name="By">Start of the first day that lacks it, in UTC. MaxValue if only a building or tool needs it.</param>
/// <param name="Reachable">For gathered items: the automatic gatherer can get it now.</param>
public sealed record AgendaNeed(string Item, uint Id, int Need, int Have, SourceKind Source, DateTime By, bool Reachable)
{
    public int Missing => Math.Max(0, this.Need - this.Have);
}

/// <param name="ForAgenda">False for plots that no craft needs. They are for the stock.</param>
public sealed record PlantChoice(CropInfo Crop, int Plots, bool ForAgenda);

/// <param name="Expedition">Id in IslandData.Expeditions.</param>
public sealed record GranaryChoice(int Granary, int Expedition, string Reason);

public sealed record AgendaPlan(
    List<PlannedDay> Days,
    int ThisWeek,
    int NextWeek,
    List<int> NextRestDays,
    List<AgendaNeed> Needs,
    List<PlantChoice> Plant,
    List<GranaryChoice> Granaries,
    List<string> Notes,
    List<SupplyLine> Supply,
    List<CropCheck> Crops,
    List<CropFix> Fixes)
{
    /// <summary>Where the granaries go on days when nothing in particular is lacking.</summary>
    public List<GranaryChoice> Spare { get; init; } = [];
}

/// <summary>Turns the island's real state into workshop weeks to solve, and the solution into things to do.</summary>
public sealed partial class AgendaPlanner(IslandData data, WorkshopData workshops)
{
    private const int Plenty = 100000;
    private const int KeepCowries = 500; // so that seeds for the stock never take what the granaries need
    private const double WorthMoving = 1.02;
    private static readonly int[] GrooveCaps = [10, 15, 20, 25, 35, 45];

    private readonly WorkshopSolver solver = new(workshops);

    /// <summary>False keeps the rest days that are set in the game.</summary>
    public bool MayChooseRestDays { get; init; } = true;

    /// <summary>Told how much of a long calculation is done, and how much it is in all. Called on the thread that calculates.</summary>
    public Action<double, double>? Progress { get; init; }

    private double workDone, workInAll;

    private void Worked(double work) => this.Progress?.Invoke(Math.Min(this.workDone += work, this.workInAll), this.workInAll);

    public AgendaPlan? Build(IslandSnapshot s, Plan plan, DateTime utcNow, int effort = 30, CancellationToken cancel = default)
    {
        var levels = s.Workshops.Where(w => w.Level > 0).Select(w => w.Level).ToArray();
        if (levels.Length == 0)
            return null;

        var season = WorkshopData.SeasonNumber(utcNow);
        var today = (int)(utcNow - WorkshopData.SeasonStart(season)).TotalDays;
        var hour = (int)(utcNow - WorkshopData.SeasonStart(season).AddDays(today)).TotalHours;
        var week = s.Week.Season == season ? s.Week : new WorkshopWeek();
        var notes = new List<string>();

        var context = new Context(s, week, season, today, hour, levels, this.Reserved(plan, s));
        (this.workDone, this.workInAll) = (0, this.WorkOf(context, effort));
        var spare = this.SparePlaces(context, cancel);
        var scheduled = week.Agenda.Select(a => new PlannedDay(a.Season, a.Day, false, true, [.. a.Workshops.Select(w => w.ToArray())], 0)).ToList();
        var result = this.PlanWeeks(context, this.Route(context, scheduled, spare), effort, cancel);
        var route = this.Route(context, result.Days, spare);

        if (week.RestDays.Count == 0)
            notes.Add("Open the workshop agenda once, so the plugin can see your rest days and what is already scheduled. Until then this is a preview.");
        var expected = workshops.Season(season).Popularity;
        if (week.Popularity != 0 && week.Popularity != expected)
            notes.Add($"The game reports popularity table {week.Popularity}, but {expected} was expected for season {season}. The prices may be wrong.");

        return new AgendaPlan(result.Days, result.This, result.Next, result.NextRest, this.Needs(context, result.Days),
            this.ChoosePlants(context, result.Days), this.ChoicesOf(context, route, result.Days), notes, this.Supply(context, result.Days, route),
            this.CheckCrops(context, result.Days), this.FixCrops(context, result.Days)) { Spare = spare };
    }

    /// <summary>Keeps the crafts of a plan, and works out again what they lack and what to plant for them, from the island as it is now.</summary>
    /// <param name="mayBuy">False leaves out seeds for the stock that would have to be bought first.</param>
    public AgendaPlan Update(AgendaPlan plan, IslandSnapshot s, Plan goals, DateTime utcNow, bool mayBuy = true)
    {
        var season = WorkshopData.SeasonNumber(utcNow);
        var hours = (utcNow - WorkshopData.SeasonStart(season)).TotalHours;
        var c = new Context(s, s.Week, season, (int)(hours / 24), (int)(hours % 24), [], this.Reserved(goals, s));
        var days = plan.Days.Where(d => d.Start.AddDays(1) > utcNow).ToList();
        var route = this.Route(c, days, plan.Spare);
        return plan with
        {
            Granaries = this.ChoicesOf(c, route, days), Needs = this.Needs(c, days), Plant = this.ChoosePlants(c, days, mayBuy), Supply = this.Supply(c, days, route),
            Crops = this.CheckCrops(c, days), Fixes = this.FixCrops(c, days),
        };
    }

    /// <summary>What may be used for new crafts: the stock, minus building goals and crafts that are already scheduled.</summary>
    public Dictionary<string, int> FreeMaterials(IslandSnapshot s, Plan plan, DateTime utcNow)
    {
        var season = WorkshopData.SeasonNumber(utcNow);
        var hours = (utcNow - WorkshopData.SeasonStart(season)).TotalHours;
        var c = new Context(s, s.Week, season, (int)(hours / 24), (int)(hours % 24), [], this.Reserved(plan, s));
        return this.solver.Materials.ToDictionary(m => m, m => Math.Max(0, c.Free(data, m) - c.Committed(workshops, m)));
    }

    /// <summary>What the goals of the current rank still need. The workshops must not eat it.</summary>
    private Dictionary<string, int> Reserved(Plan plan, IslandSnapshot s) => plan.Goals
        .Where(g => g.Rank <= s.Rank && g.Status is GoalStatus.Ready or GoalStatus.NeedMaterials or GoalStatus.Blocked)
        .SelectMany(g => g.Materials).GroupBy(m => m.Key).ToDictionary(g => g.Key, g => g.Sum(m => m.Value));

    private const int ResetsAhead = 14;

    /// <summary>
    /// Plans the granaries for what the given days and the next buildings lack. On days when nothing is lacking they go to the spare places,
    /// or stay where they are.
    /// </summary>
    private GranaryRoute Route(Context c, List<PlannedDay> days, IReadOnlyList<GranaryChoice> spare)
    {
        var senders = this.Senders(c);
        var route = GranaryRoute.Plan(this.RareNeeds(c, days), senders, [.. Enumerable.Range(1, ResetsAhead).Select(r => c.DayStart(r + 1))]);
        var places = Spending.KeepPlaces(spare, c.Snapshot.GranaryRuns).ToDictionary(p => p.Granary, p => p.Expedition);
        foreach (var sender in senders.Where(s => s.Current != null))
            places.TryAdd(sender.Granary, sender.Current!.Value);
        foreach (var sender in senders)
            places.TryAdd(sender.Granary, data.Expeditions[0].Id);
        return route.Fill(places);
    }

    private List<Sender> Senders(Context c) => [.. Enumerable.Range(0, c.Snapshot.Granaries.Count).Where(i => c.Snapshot.Granaries[i].Level > 0)
        .Select(i => new Sender(i, c.Snapshot.Granaries[i].Level + 1, i < c.Snapshot.GranaryRuns.Count && c.Snapshot.GranaryRuns[i] is { DaysLeft: > 0 } run ? run.Expedition : null))];

    private List<ExpeditionInfo> OpenExpeditions(Context c) => [.. data.Expeditions.Where(e => e.Name != "Crumbling Caverns" || c.Snapshot.VisionRow > 34)];

    /// <summary>The rare materials that crafts and buildings lack. The stock goes to the crafts that start first.</summary>
    private List<RareNeed> RareNeeds(Context c, List<PlannedDay> days)
    {
        var result = new List<RareNeed>();
        var uses = this.UsesByMaterial(c, days);
        foreach (var expedition in this.OpenExpeditions(c))
        {
            var free = c.Free(data, expedition.Rare);
            foreach (var (at, _, count) in uses.GetValueOrDefault(expedition.Rare, []))
            {
                var covered = Math.Min(free, count);
                free -= covered;
                if (count > covered)
                    result.Add(new(expedition.Id, at, count - covered));
            }

            var building = c.Reserved.GetValueOrDefault(expedition.Rare) - c.Stock(data, expedition.Rare);
            if (building > 0)
                result.Add(new(expedition.Id, DateTime.MaxValue, building));
        }

        return result;
    }

    /// <summary>
    /// The places that make the agenda worth most for granaries that nothing is needed from now. This takes many trial plans, so it is
    /// not done for spare days further ahead. Those are decided when they come.
    /// </summary>
    private List<GranaryChoice> SparePlaces(Context c, CancellationToken cancel)
    {
        var scheduled = c.Week.Agenda.Select(a => new PlannedDay(a.Season, a.Day, false, true, [.. a.Workshops.Select(w => w.ToArray())], 0)).ToList();
        var result = new List<GranaryChoice>();
        var needed = GranaryRoute.Plan(this.RareNeeds(c, scheduled), this.Senders(c), [.. Enumerable.Range(1, ResetsAhead).Select(r => c.DayStart(r + 1))]);
        var idle = needed.Idle.ToList();
        this.workInAll += idle.Count * this.OpenExpeditions(c).Count * this.WorkOf(c, 0);
        foreach (var granary in idle)
        {
            var current = this.Senders(c).First(s => s.Granary == granary).Current;
            result = this.OpenExpeditions(c).OrderByDescending(e => e.Id == current).Select(e =>
            {
                var trial = result.Append(new GranaryChoice(granary, e.Id, $"{Planner.Short(e.Rare)} for the workshops")).ToList();
                return (Trial: trial, this.PlanWeeks(c, this.Route(c, scheduled, trial), 0, cancel).Score);
            }).MaxBy(t => t.Score).Trial;
        }

        return result;
    }

    /// <summary>Where the granaries belong until the next reset, and why.</summary>
    private List<GranaryChoice> ChoicesOf(Context c, GranaryRoute route, List<PlannedDay> days)
    {
        var needs = this.RareNeeds(c, days);
        var result = new List<GranaryChoice>();
        foreach (var sender in this.Senders(c))
        {
            if (route.PlaceOf(sender.Granary, 0) is not { } place)
                continue;
            var rare = Planner.Short(data.Expeditions.First(e => e.Id == place).Rare);
            result.Add(new(sender.Granary, place, $"{rare} for {(needs.Any(n => n.Place == place && n.At < DateTime.MaxValue) ? "crafts in your agenda" : needs.Any(n => n.Place == place) ? "your next buildings" : "the workshops")}"));
        }

        return result;
    }

    /// <summary>What <see cref="PlanWeeks"/> will take, as far as that is known before.</summary>
    private double WorkOf(Context c, int effort)
    {
        var nothing = new int[this.solver.Materials.Count];
        var (current, isSet, options) = this.NextRest(c);
        var next = options.Append(current).Select(o => this.Problem(c, 1, o, GranaryRoute.None, nothing)).First();
        return WorkshopSolver.WorkOf(this.Problem(c, 0, [.. c.Week.RestDays.Where(d => d < 7)], GranaryRoute.None, nothing), effort)
            + (options.Count > 1 ? options.Count * WorkshopSolver.WorkOf(next, 0) : 0)
            + (Math.Clamp(options.Count, 1, effort > 0 ? 2 : 1) * WorkshopSolver.WorkOf(next, effort))
            + (isSet && options.Count > 1 ? WorkshopSolver.WorkOf(next, effort) : 0); // the days that are set now, if they are not among the best
    }

    /// <summary>The rest days that next week has now, and all that it could have.</summary>
    private (List<int> Current, bool IsSet, List<List<int>> Options) NextRest(Context c)
    {
        var current = c.Week.RestDays.Where(d => d >= 7).Select(d => d - 7).ToList();
        var isSet = current.Count == 2;
        return (current, isSet, isSet && !this.MayChooseRestDays ? [current] : RestOptions(c));
    }

    private (List<PlannedDay> Days, int This, int Next, List<int> NextRest, double Score) PlanWeeks(Context c, GranaryRoute granaries, int effort, CancellationToken cancel)
    {
        var known = this.solver.Materials.ToList();
        var used = new int[known.Count];
        var days = new List<PlannedDay>();

        // This week: rest days are fixed. Without data, assume the usual first day and the best other one is unknown, so rest on none of the rest.
        var rest = c.Week.RestDays.Where(d => d < 7).ToList();
        var now = this.Problem(c, 0, rest, granaries, used);
        var first = this.solver.Solve(now, effort, cancel, this.Worked);
        this.AddDays(days, c, 0, rest, first);
        this.CountMaterials(c, 0, first, used);

        // Next week: rest on the days that cost least, out of those without crafts.
        var (current, isSet, options) = this.NextRest(c);
        var mayAdd = options.Count > 1;
        if (options.Count > 1)
        {
            options = options.OrderByDescending(o => this.solver.Solve(this.Problem(c, 1, o, granaries, used), 0, cancel, this.Worked).Score)
                .Take(effort > 0 ? 2 : 1).ToList();
        }

        if (options.Count == 0 || (isSet && !options.Any(o => o.SequenceEqual(current))))
            options.Add(current);
        else if (isSet && mayAdd)
            this.workInAll -= WorkshopSolver.WorkOf(this.Problem(c, 1, current, granaries, used), effort);
        var solved = options.Select(o => (RestDays: o, Solution: this.solver.Solve(this.Problem(c, 1, o, granaries, used), effort, cancel, this.Worked))).ToList();
        var next = solved.MaxBy(o => o.Solution.Score);

        // The days that are set in the game stay, unless others are clearly better. Otherwise they could move back and forth.
        if (isSet && solved.First(o => o.RestDays.SequenceEqual(current)) is var kept && next.Solution.Value < kept.Solution.Value * WorthMoving)
            next = kept;
        this.AddDays(days, c, 1, next.RestDays, next.Solution);
        return (days, first.Value, next.Solution.Value, next.RestDays, first.Score + next.Solution.Score);
    }

    private static List<List<int>> RestOptions(Context c)
    {
        var free = Enumerable.Range(0, 7).Where(d => !c.Week.Agenda.Any(a => a.Season == c.Season + 1 && a.Day == d && a.Workshops.Any(w => w.Count > 0))).ToList();

        // The first day is always the best one to rest: nothing is scarce yet, and the groove is still low.
        return free.Contains(0) ? free.Skip(1).Select(d => new List<int> { 0, d }).ToList()
            : free.SelectMany(a => free.Where(b => b > a).Select(b => new List<int> { a, b })).ToList();
    }

    private WeekProblem Problem(Context c, int offset, List<int> rest, GranaryRoute granaries, int[] used)
    {
        var season = c.Season + offset;
        var info = workshops.Season(season);
        var supply = WorkshopSolver.SupplyOf(info);
        var agenda = c.Week.Agenda.Where(a => a.Season == season).ToList();
        var fixedDays = new AgendaSlot[]?[7, c.Levels.Length];
        var open = new bool[7];
        var firstHour = new int[7];
        for (var d = 0; d < 7; d++)
        {
            var past = offset == 0 && d < c.Today;
            open[d] = !past && !rest.Contains(d);
            if (offset == 0 && d == c.Today)
                firstHour[d] = Math.Min(24, c.Hour + 1);
            if (past || agenda.FirstOrDefault(a => a.Day == d) is not { } seen)
                continue;
            for (var w = 0; w < c.Levels.Length && w < seen.Workshops.Count; w++)
            {
                if (seen.Workshops[w].Count > 0)
                    fixedDays[d, w] = [.. seen.Workshops[w]];
            }
        }

        if (offset == 0)
            this.CorrectSupply(c, supply, agenda);

        var names = this.solver.Materials;
        var available = new int[7, names.Count];
        var stock = new int[names.Count];
        var seeds = new int[names.Count];
        var cost = new double[names.Count];
        var freeAt = CropClock.FreeAt(c.Snapshot, c.Now).Select(t => (t - c.Now).TotalHours).ToList();
        var plots = Enumerable.Range(0, 7).Select(d => freeAt.Sum(h => Math.Max(0, (int)((c.DaysUntil(offset, d) * 24) - 1 - h) / CropClock.GrowHours))).ToArray();
        for (var m = 0; m < names.Count; m++)
        {
            var name = names[m];
            stock[m] = c.Free(data, name) - c.Committed(workshops, name);
            cost[m] = 0.5 * workshops.Prices.GetValueOrDefault(name);
            var crop = workshops.Crops.FirstOrDefault(x => x.Crop == name);
            var growing = crop == null ? [] : this.Arrivals(c, name, SourceKind.Crop, GranaryRoute.None);
            var plotsUsed = crop == null ? 0 : Plots(Math.Max(0, used[m] - stock[m] - growing.Sum(g => g.Count)));
            for (var d = 0; d < 7; d++)
            {
                available[d, m] = stock[m] + this.Incoming(c, name, offset, d, granaries) - used[m] + growing.Where(g => g.At < c.DayStart((7 * offset) + d - c.Today)).Sum(g => g.Count);
                if (crop != null)
                    available[d, m] = Math.Max(0, available[d, m]);
                plots[d] = Math.Max(0, plots[d] - plotsUsed);
            }

            if (crop != null)
                seeds[m] = Math.Max(0, this.SeedsFor(c, crop) - plotsUsed);
            stock[m] = Math.Max(0, stock[m] - used[m]);
        }

        return new WeekProblem
        {
            WorkshopLevels = c.Levels, GrooveCap = GrooveCaps[c.Snapshot.Landmarks.Count(l => l.Id != 0 && !l.Constructing)],
            GrooveStart = offset == 0 ? c.Week.Groove : 0, Open = open, FirstHour = firstHour, Supply = supply,
            Popularity = WorkshopSolver.PopularityOf(workshops.PopularityRows[info.Popularity]),
            Allowed = new[] { false }.Concat(workshops.Crafts.Select(x => x.Rank <= c.Snapshot.Rank)).ToArray(),
            Available = available, Stock = stock, Cost = cost, SeedPlots = seeds, Plots = plots, Fixed = fixedDays,
        };
    }

    /// <summary>Adds what was already crafted this week, then moves every craft into the supply level the game shows.</summary>
    private void CorrectSupply(Context c, int[,] supply, List<AgendaDay> agenda)
    {
        foreach (var day in agenda.Where(a => a.Day < c.Today))
        {
            foreach (var list in day.Workshops)
            {
                for (var i = 0; i < list.Count; i++)
                {
                    var linked = i > 0 && WorkshopSolver.AreLinked(workshops.Crafts[list[i - 1].Craft - 1], workshops.Crafts[list[i].Craft - 1]);
                    for (var d = day.Day + 1; d < 7; d++)
                        supply[list[i].Craft, d] += linked ? 2 : 1;
                }
            }
        }

        if (c.Week.Supply.Count < 82 || c.Week.SupplyDay != c.Today)
            return;
        for (var craft = 1; craft <= 81; craft++)
        {
            var (low, high) = c.Week.Supply[craft] switch { 0 => (-99, -9), 1 => (-8, -1), 2 => (0, 7), 3 => (8, 15), _ => (16, 99) };
            var shift = Math.Clamp(supply[craft, c.Today], low, high) - supply[craft, c.Today];
            for (var d = c.Today; d < 7; d++)
                supply[craft, d] += shift;
        }
    }

    /// <summary>What can arrive before a day starts, on top of the stock.</summary>
    private int Incoming(Context c, string name, int offset, int day, GranaryRoute granaries)
    {
        var resets = Math.Max(0, (int)Math.Round(c.DaysUntil(offset, day) + (c.Hour / 24.0))); // daily resets from now to then
        var item = data.Item(name);
        var amount = 0;
        if (this.CanGather(c.Snapshot, item))
            return resets == 0 ? 0 : Plenty;

        if (resets == 0)
            return 0;

        // Things that arrive with a reset are collected some time during that day, so they count from the day after.
        foreach (var animal in c.Snapshot.Animals.Where(a => workshops.Leavings.GetValueOrDefault(a.Type) == name))
            amount += resets - 1 + (animal.LeavingsReady ? 1 : 0);
        if (data.Expeditions.FirstOrDefault(e => e.Rare == name) is { } expedition)
            amount += granaries.Total(expedition.Id, resets - 1);

        // Rare materials first go to the buildings that lack them.
        return Math.Max(0, amount - Math.Max(0, c.Reserved.GetValueOrDefault(name) - c.Stock(data, name)));
    }

    /// <summary>True for items the automatic gatherer can reach.</summary>
    public bool CanGather(IslandSnapshot s, ItemInfo item) => Gathering.CanGather(s, item, data);

    private int SeedsFor(Context c, CropInfo crop)
    {
        var obtainable = crop.Rank <= c.Snapshot.Rank && (crop.Bought ? c.Snapshot.Cropland.Level >= 3 : this.CanGather(c.Snapshot, data.Item(crop.Seed)));
        return obtainable ? Plenty : c.Snapshot.Stock.GetValueOrDefault(crop.SeedId);
    }

    private void AddDays(List<PlannedDay> days, Context c, int offset, List<int> rest, WeekSolution solution)
    {
        for (var d = offset == 0 ? c.Today : 0; d < 7; d++)
        {
            var seen = c.Week.Agenda.FirstOrDefault(a => a.Season == c.Season + offset && a.Day == d);
            days.Add(new(c.Season + offset, d, rest.Contains(d), seen?.Workshops.Any(w => w.Count > 0) == true, [.. solution.Days[d]], solution.DayValues[d]));
        }
    }

    private void CountMaterials(Context c, int offset, WeekSolution solution, int[] used)
    {
        var names = this.solver.Materials.ToList();
        for (var d = 0; d < 7; d++)
        {
            for (var w = 0; w < solution.Days[d].Length; w++)
            {
                if (IsFixed(c, offset, d, w))
                    continue;
                foreach (var (material, count) in solution.Days[d][w].SelectMany(slot => workshops.Crafts[slot.Craft - 1].Materials))
                    used[names.IndexOf(material)] += count;
            }
        }
    }

    private static bool IsFixed(Context c, int offset, int day, int workshop) =>
        c.Week.Agenda.FirstOrDefault(a => a.Season == c.Season + offset && a.Day == day) is { } seen
        && workshop < seen.Workshops.Count && seen.Workshops[workshop].Count > 0;

    private List<AgendaNeed> Needs(Context c, List<PlannedDay> days)
    {
        var use = new Dictionary<string, int>();
        var by = new Dictionary<string, DateTime>();
        var all = new Dictionary<string, int>(); // with the crafts that are in the agenda already
        foreach (var day in days)
        {
            for (var w = 0; w < day.Workshops.Count; w++)
            {
                var scheduled = IsFixed(c, day.Season - c.Season, day.Day, w);
                var waiting = day.Workshops[w].Where(slot => !scheduled || day.Season > c.Season || day.Day > c.Today || slot.Hour > c.Hour);
                foreach (var (material, count) in waiting.SelectMany(slot => workshops.Crafts[slot.Craft - 1].Materials))
                {
                    if (!scheduled)
                        use[material] = use.GetValueOrDefault(material) + count;
                    all[material] = all.GetValueOrDefault(material) + count;
                    if (all[material] > c.Free(data, material))
                        by.TryAdd(material, day.Start);
                }
            }
        }

        return c.Reserved.Keys.Union(all.Keys).Select(name =>
        {
            var item = data.Item(name);
            var source = this.SourceOf(item);
            return new AgendaNeed(name, item.Id, use.GetValueOrDefault(name) + c.Reserved.GetValueOrDefault(name) + c.Committed(workshops, name),
                c.Stock(data, name), source, by.GetValueOrDefault(name, DateTime.MaxValue), source != SourceKind.Gather || this.CanGather(c.Snapshot, item));
        }).OrderByDescending(n => n.Missing > 0).ThenBy(n => n.By).ThenBy(n => n.Source).ToList();
    }

    /// <summary>Fills the empty plots: first what the agenda lacks, then any seeds that are there, for the EXP.</summary>
    /// <summary>First what the crafts of both weeks would lack, then something for the stock.</summary>
    private List<PlantChoice> ChoosePlants(Context c, List<PlannedDay> days, bool mayBuy = true)
    {
        var empty = c.Snapshot.Crops.Count(x => x.Type == 0);
        var result = this.SharePlots(c, days, []).Take(empty).GroupBy(x => x.Crop).Select(g => new PlantChoice(g.Key, g.Count(), true)).ToList();
        return [.. result, .. this.ForStock(c, days, result, empty - result.Sum(r => r.Plots), mayBuy)];
    }

    /// <summary>
    /// Plots that no craft needs get what there will be least of after both weeks, so that the next plan has more crafts to choose from.
    /// Always two plots together: a craft takes two of a crop, and one plot gives five.
    /// </summary>
    private List<PlantChoice> ForStock(Context c, List<PlannedDay> days, List<PlantChoice> needed, int empty, bool mayBuy)
    {
        var s = c.Snapshot;
        var uses = this.UsesByMaterial(c, days);
        var worth = workshops.Crops.ToDictionary(x => x, x => workshops.Crafts.Where(k => k.Rank <= s.Rank && k.Materials.ContainsKey(x.Crop)).Select(k => (double)k.Value / k.Hours).DefaultIfEmpty().Max());
        var sown = needed.ToDictionary(n => n.Crop, n => n.Plots);
        var seeds = workshops.Crops.ToDictionary(x => x, x => s.Stock.GetValueOrDefault(x.SeedId) - sown.GetValueOrDefault(x));
        var left = workshops.Crops.Where(x => worth[x] > 0)
            .ToDictionary(x => x, x => c.Stock(data, x.Crop) - c.Reserved.GetValueOrDefault(x.Crop) + ((this.Growing(c, x.Crop) + sown.GetValueOrDefault(x)) * WorkshopSolver.PlotYield) - uses.GetValueOrDefault(x.Crop, []).Sum(u => u.Count));
        var toBuy = !mayBuy || s.Cropland.Level < 3 ? 0
            : Math.Max(0, ((s.SeafarerCowries - KeepCowries) / Chores.SeedPrice) - seeds.Where(x => x.Key.Bought && x.Value < 0).Sum(x => -x.Value));

        var result = new Dictionary<CropInfo, int>();
        while (empty > 0 && left.Keys.Where(x => Available(x) > 0).OrderBy(x => left[x]).ThenByDescending(x => worth[x]).ThenBy(x => x.Row).FirstOrDefault() is { } crop)
        {
            var plots = Math.Min(Math.Min(2, empty), Available(crop));
            toBuy -= Math.Max(0, plots - Math.Max(0, seeds[crop]));
            seeds[crop] -= plots;
            left[crop] += plots * WorkshopSolver.PlotYield;
            result[crop] = result.GetValueOrDefault(crop) + plots;
            empty -= plots;
        }

        return [.. result.Select(r => new PlantChoice(r.Key, r.Value, false))];

        int Available(CropInfo crop) => Math.Max(0, seeds[crop]) + (crop.Bought && crop.Rank <= s.Rank ? toBuy : 0);
    }

    private sealed record Context(IslandSnapshot Snapshot, WorkshopWeek Week, int Season, int Today, int Hour, int[] Levels, Dictionary<string, int> Reserved)
    {
        public DateTime Now => this.DayStart(0).AddHours(this.Hour);

        /// <summary>The daily reset that many days from today's.</summary>
        public DateTime DayStart(int days) => WorkshopData.SeasonStart(this.Season).AddDays(this.Today + days);

        public double DaysUntil(int offset, int day) => (7 * offset) + day - this.Today - (this.Hour / 24.0);

        public int Stock(IslandData data, string name) => this.Snapshot.Stock.GetValueOrDefault(data.Item(name).Id);

        public int Free(IslandData data, string name) => Math.Max(0, this.Stock(data, name) - this.Reserved.GetValueOrDefault(name));

        /// <summary>Materials of scheduled crafts that have not started, so they are still in the stock.</summary>
        public int Committed(WorkshopData workshops, string name) => this.Week.Agenda
            .Where(a => a.Season > this.Season || (a.Season == this.Season && a.Day >= this.Today))
            .SelectMany(a => a.Workshops.SelectMany(w => w).Where(slot => a.Season > this.Season || a.Day > this.Today || slot.Hour > this.Hour))
            .Sum(slot => workshops.Crafts[slot.Craft - 1].Materials.GetValueOrDefault(name));
    }
}
