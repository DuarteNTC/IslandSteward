using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Planning;

namespace IslandSteward.Automation;

/// <summary>The things the plugin can do for the player. Each one checks its result in the game's own state.</summary>
public sealed partial class Jobs(Runner runner, Mover mover, IslandTracker tracker, PlaceData places, Configuration config)
{
    private const uint Taskmaster = 1043078, Explorer = 1043081;
    private const uint SeafarerCowrie = 37549;
    private const int CowriesPerDay = Chores.CowriesPerDay, StackSize = Chores.StackSize;

    /// <summary>The crafts "Do everything" decided on at its start. Every later step works for these, so the plan does not change halfway.</summary>
    private AgendaPlan? chosen;

    /// <summary>Fixed routes into the cave that did not lead to the place either. For one job.</summary>
    private readonly HashSet<string> uselessWays = [];

    /// <summary>Which spots were used up. Kept from one job to the next, because the game remembers it too.</summary>
    private readonly SpotMemory spots = new();

    /// <summary>Answers for the agenda may still be on their way, so wait for them before showing another day.</summary>
    private bool agendaBusy;

    private AgendaPlan? CurrentPlan => this.PlanNow(true);

    /// <summary>The same plan, but with no seeds for the stock that would have to be bought first.</summary>
    private AgendaPlan? PlanWithoutBuying => this.PlanNow(false);

    private AgendaPlan? PlanNow(bool mayBuy) => (this.chosen ?? tracker.Agenda) is { } plan && tracker is { Snapshot: { } s, Plan: { } goals }
        ? tracker.AgendaPlanner.Update(plan, s, goals, DateTime.UtcNow, mayBuy) : tracker.Agenda;

    /// <summary>Gathers until every item has reached the given stock, and tells what came in.</summary>
    public Task Gather(Dictionary<string, int> targets, CancellationToken token) => this.TellGathered(targets.Keys, async () =>
    {
        // MappingTheRealm can miss the way into the cave, so these come from the fixed routes, which lead there.
        var cave = targets.Where(t => tracker.Data.Item(t.Key).Cave).ToDictionary();
        var outside = targets.Except(cave).ToDictionary();
        JobException? problem = null;
        try
        {
            if (outside.Count > 0)
                await this.GatherAll(outside, token);
        }
        catch (JobException ex) when (ex is not LeftIslandException && cave.Count > 0)
        {
            runner.Say(ex.Message);
            problem = ex;
        }

        if (cave.Count > 0)
            await this.GatherOnRoutes(cave, token);
        if (problem != null)
            throw problem;
    });

    /// <summary>Says at the end how many of these items came in, also after a problem or when the player stops it.</summary>
    private async Task TellGathered(IEnumerable<string> items, Func<Task> work)
    {
        var before = items.ToDictionary(i => i, i => GameActions.Count(tracker.Data.Item(i).Id));
        try
        {
            await work();
        }
        finally
        {
            var gathered = before.Select(b => (b.Key, Count: GameActions.Count(tracker.Data.Item(b.Key).Id) - b.Value)).Where(g => g.Count > 0).ToList();
            if (gathered.Count > 0)
                runner.Say("Gathered " + string.Join(", ", gathered.Select(g => $"{g.Count} {Planner.Short(g.Key)}")) + ".");
        }
    }

    private async Task GatherAll(Dictionary<string, int> targets, CancellationToken token)
    {
        var ids = tracker.Data.Items.ToDictionary(i => i.Name, i => i.Id);
        var types = places.NodeTypes.Where(t => !t.Dive && (!t.Fly || this.CanFly)).ToDictionary(t => t.Name);
        var broken = new HashSet<uint>();
        var failures = 0;
        var empty = 0;
        var toldWaiting = false;
        this.uselessWays.Clear();
        await this.SetMode(IslandMode.Gather, token);

        while (true)
        {
            var open = targets.Where(t => GameActions.Count(ids[t.Key]) < t.Value).Select(t => t.Key).ToHashSet();
            if (open.Count == 0)
                return;

            var here = GameActions.Position;
            var wanted = places.Nodes
                .Where(n => types.TryGetValue(n.Type, out var type) && type.Items.Any(open.Contains) && !type.Items.Any(i => GameActions.Count(ids[i]) >= StackSize))
                .Where(n => !broken.Contains(n.Id)).ToList();
            this.Look();
            NodeInfo? node = null;
            if (wanted.Count > 0 && open.All(i => Gathering.OnlyOnLowestFloor(tracker.Data.Item(i))))
            {
                tracker.ReadNow();
                node = Gathering.NextOfLowestRound(places, tracker.Snapshot!, tracker.Data, here, id => broken.Contains(id) ? int.MaxValue : this.Wait(id));
            }

            node ??= wanted.Where(n => this.Wait(n.Id) == 0).MinBy(n => (Vector3.Distance(here, At(n)) + 15) / types[n.Type].Items.Count(open.Contains));
            if (node == null && wanted.Count > 0)
            {
                // All of them are used up, and each comes back after ten others.
                tracker.ReadNow();
                var next = wanted.OrderBy(n => this.Wait(n.Id)).ThenBy(n => Vector3.Distance(here, At(n))).First();
                node = Gathering.Fillers(places, tracker.Snapshot!, tracker.Data, here, At(next), types[next.Type].Cave, this.CanFly, this.Wait(next.Id), id => broken.Contains(id) ? int.MaxValue : this.Wait(id)).FirstOrDefault();
                if (node != null && !toldWaiting)
                    runner.Say($"The spots for {string.Join(", ", open.Select(Planner.Short))} come back after ten others, so it gathers other things in between.{FullStone()}");
                toldWaiting = true;
            }

            node = node ?? throw new JobException("No reachable place left for: " + string.Join(", ", open) + FullNote(open));

            var left = string.Join(", ", open.Select(i => $"{targets[i] - GameActions.Count(ids[i])} {Planner.Short(i)}"));
            runner.Show($"Going to {node.Type}. Still to gather: {left}");
            var drops = types[node.Type].Items.Select(i => ids[i]).ToArray();
            var result = await this.GatherNode(node, drops, types[node.Type].Cave, token);
            this.Note(node.Id, result);
            if (result == NodeResult.Gathered)
            {
                failures = 0;
                empty = 0;
                continue;
            }

            if (result == NodeResult.Empty)
            {
                if (++empty >= 12)
                    throw new JobException($"Twelve places in a row were empty, the last one {node.Type} at {node.X:0}, {node.Z:0}. That should not happen, so gathering stopped.");
                continue;
            }

            broken.Add(node.Id);
            runner.Say($"Could not gather {node.Type} at {node.X:0}, {node.Y:0}, {node.Z:0}. Skipping it.");
            if (++failures >= 4)
                throw new JobException("Four places in a row did not work. Check the last lines of the log.");
        }
    }

    /// <summary>Rocks lie right next to the crystals, but not for someone whose pouch is full of stone.</summary>
    private string FullStone() => GameActions.Count(tracker.Data.Item("Island Stone").Id) >= StackSize ? " Your pouch is full of Stone. Export some, and it can use the rocks next to them, which is much quicker." : string.Empty;

    /// <summary>A spot whose other item is full is left alone, so that item can block the wanted one.</summary>
    private string FullNote(HashSet<string> open)
    {
        var full = places.NodeTypes.Where(t => t.Items.Any(open.Contains)).SelectMany(t => t.Items).Distinct()
            .Where(i => GameActions.Count(tracker.Data.Item(i).Id) >= StackSize).Select(Planner.Short).ToList();
        return full.Count == 0 ? string.Empty : $". Your pouch is full of {string.Join(", ", full)}, which comes from the same places.";
    }

    /// <summary>Collects what the player's own animals dropped.</summary>
    public async Task CollectLeavings(CancellationToken token)
    {
        if (GameActions.AnimalsWithLeavings().Length == 0)
        {
            runner.Nothing("There is nothing to collect from your animals.");
            return;
        }

        await this.SetMode(IslandMode.Gather, token);
        var (collected, _) = await this.VisitAnimals(GameActions.AnimalsWithLeavings(), "Collecting from", id => !GameActions.AnimalsWithLeavings().Contains(id), () => true, token);

        runner.Say($"Collected from {collected} animals.");
        if (GameActions.AnimalsWithLeavings().Length > 0)
            throw new JobException("Some leavings are still there.");
    }

    /// <summary>Collects both granaries and sends them where the plan wants them.</summary>
    public async Task Granaries(CancellationToken token)
    {
        if (this.CurrentPlan == null)
            throw new JobException("The plan is still being calculated. Try again in a few seconds.");
        await this.OpenWindow("MJIGatheringHouse", Explorer, "the granary window", token);
        if (!await Runner.Until(() => GameActions.GranaryLoaded, 8000, token))
            throw new JobException("The granary window did not load.");

        var collected = false;
        var built = Enumerable.Range(0, tracker.Snapshot!.Granaries.Count).Where(g => tracker.Snapshot.Granaries[g].Level > 0).ToList();

        foreach (var granary in built)
        {
            var number = granary + 1;
            if (GameActions.Granary(granary).Waiting)
            {
                GameActions.CollectGranary(granary);
                if (!await Runner.Until(() => !GameActions.Granary(granary).Waiting, 5000, token))
                    throw new JobException($"Granary {number} could not be collected. Is your pouch full?");
                runner.Say($"Collected granary {number}.");
                collected = true;
                await Runner.Wait(500, token);
            }
        }

        // Only now it is certain where the granaries are and what they brought, so this is the moment to choose the next places.
        tracker.ReadNow();
        var plan = this.CurrentPlan!;
        var wanted = plan.Granaries.Select(c => (c.Granary, c.Expedition, Now: GameActions.Granary(c.Granary))).Select(c => (c.Granary, c.Expedition, c.Now.Expedition, c.Now.Days)).ToList();
        var trips = Spending.Trips(wanted, config.GranaryDays, GameActions.Count(SeafarerCowrie), out var poor);
        foreach (var granary in poor)
            runner.Say($"Not enough cowries for granary {granary + 1}.");
        if (trips.Count == 0)
        {
            const string OnTheWay = "The granaries are already on their way, and paid for.";
            if (poor.Count == 0 && collected)
                runner.Say(OnTheWay);
            else if (poor.Count == 0)
                runner.Nothing(OnTheWay);
            return;
        }

        var paid = trips.Where(t => t.Cost > 0).ToList();
        if (paid.Count > 0 && !await this.MaySpend(
            new(SpendKind.Granaries, "Send the granaries?", [.. paid.Select(t => ($"Granary {t.Granary + 1} to {Name(t)}, {t.Cost / CowriesPerDay} more {(t.Cost == CowriesPerDay ? "day" : "days")}", t.Cost))], GameActions.Count(SeafarerCowrie)), token))
        {
            runner.Say("You chose not to send the granaries.");
            return;
        }

        if (!GameActions.IsWindowReady("MJIGatheringHouse"))
            throw new JobException("The granary window was closed.");
        foreach (var trip in trips)
        {
            if (!GameActions.SendGranary(trip.Granary, trip.Expedition, trip.Days))
                throw new JobException($"{Name(trip)} is not unlocked for the granaries yet.");
            if (!await Runner.Until(() => GameActions.Granary(trip.Granary) is var g && g.Expedition == trip.Expedition && g.Days >= trip.Days, 5000, token))
                throw new JobException($"The game did not accept the expedition of granary {trip.Granary + 1}.");
            var was = wanted.First(w => w.Granary == trip.Granary);
            if (was.Item4 > 0 && was.Item3 != trip.Expedition)
                runner.Say($"Granary {trip.Granary + 1} moves on, to bring {plan.Granaries.First(g => g.Granary == trip.Granary).Reason}. Changing the place is free.");
            runner.Say($"Granary {trip.Granary + 1}: {Name(trip)} for {trip.Days} days, {(trip.Cost > 0 ? $"{trip.Cost:N0} cowries" : "already paid")}.");
            await Runner.Wait(500, token);
        }

        string Name(GranaryTrip trip) => tracker.Data.Expeditions.First(e => e.Id == trip.Expedition).Name;
    }

    /// <summary>Asks the player, unless they chose not to be asked for this any more.</summary>
    private async Task<bool> MaySpend(SpendQuestion question, CancellationToken token) =>
        !(question.Kind switch { SpendKind.Granaries => config.AskBeforeGranaries, SpendKind.Seeds => config.AskBeforeSeeds, _ => config.AskBeforePlants }) || await runner.Ask(question, token);

    /// <summary>Reads the whole agenda, plans again, and fills every empty workshop day.</summary>
    public async Task FillAgenda(CancellationToken token)
    {
        await this.ReadAgenda(token);
        await this.Schedule(await this.ChooseBest(token), token);
    }

    private async Task<AgendaPlan> ChooseBest(CancellationToken token)
    {
        runner.Show("Choosing the best crafts");
        var plan = await tracker.PlanAgendaNow().WaitAsync(token);
        await Runner.Wait(1, token);
        return plan ?? throw new JobException("There is no workshop to plan.");
    }

    private async Task OpenAgenda(CancellationToken token)
    {
        await this.OpenWindow("MJICraftSchedule", Taskmaster, "the workshop agenda", token);
        if (!await Runner.Until(() => GameActions.AgendaCycle >= 0, 8000, token))
            throw new JobException("The workshop agenda did not load.");
        this.agendaBusy = true; // the game asks for one or two days itself
    }

    /// <summary>Opens the agenda and reads every day, the rest days and the current supply.</summary>
    private async Task ReadAgenda(CancellationToken token)
    {
        await this.OpenAgenda(token);
        GameActions.RequestDemand();
        if (!await Runner.Until(() => GameActions.DemandLoaded, 5000, token))
            runner.Say("The game did not send the current supply, so the known season table is used.");
        this.agendaBusy = true;
        for (var cycle = 0; cycle < 14; cycle++)
        {
            if (Rests(cycle))
                continue;
            runner.Show($"Reading day {cycle + 1} of 14");
            await this.Show(cycle, token);
        }
    }

    /// <summary>Puts the crafts of a plan into the open agenda. Only days that were read before are touched, and only empty ones.</summary>
    private async Task Schedule(AgendaPlan plan, CancellationToken token)
    {
        var season = WorkshopData.SeasonNumber(DateTime.UtcNow);
        var today = (int)(DateTime.UtcNow - WorkshopData.SeasonStart(season)).TotalDays;
        var restDays = GameActions.RestMask;
        if (config.ChooseRestDays)
            await this.SetNextRestDays(plan, token);

        var free = tracker.AgendaPlanner.FreeMaterials(tracker.Snapshot!, tracker.Plan!, DateTime.UtcNow);
        var scheduled = 0;
        var tested = false;
        var waiting = new List<string>();
        foreach (var day in plan.Days.Where(d => !d.Rest))
        {
            var cycle = ((day.Season - season) * 7) + day.Day;
            if (cycle < today || Rests(cycle))
                continue;
            var existing = tracker.Snapshot!.Week.Agenda.FirstOrDefault(a => a.Season == day.Season && a.Day == day.Day);
            var expected = new Dictionary<int, AgendaSlot[]>();
            for (var w = 0; w < day.Workshops.Count; w++)
            {
                var slots = day.Workshops[w];
                if (slots.Length == 0 || existing?.Workshops[w].Count > 0 || (cycle == today && slots[0].Hour <= HourOfDay()))
                    continue;
                if (!this.Take(free, slots) && !config.ScheduleAhead)
                {
                    waiting.Add($"day {day.Day + 1}{(day.Season > season ? " of next week" : string.Empty)}, workshop {w + 1}");
                    continue;
                }

                expected[w] = slots;
            }

            if (expected.Count == 0)
                continue;
            await this.Show(cycle, token);

            // The day may have changed since it was read.
            var now = tracker.Snapshot!.Week.Agenda.FirstOrDefault(a => a.Season == day.Season && a.Day == day.Day);
            foreach (var full in expected.Keys.Where(w => now?.Workshops[w].Count > 0).ToList())
                expected.Remove(full);
            if (expected.Count == 0)
                continue;
            foreach (var (workshop, slots) in expected)
            {
                foreach (var slot in slots)
                {
                    GameActions.Schedule(slot.Craft, slot.Hour, cycle, workshop);
                    this.agendaBusy = true;
                    await Runner.Wait(150, token);
                    if (tested)
                        continue;

                    // The first craft proves that hour and workshop are understood correctly, before anything else is scheduled.
                    await this.Show(cycle, token);
                    if (!await this.AgendaHas(day, workshop, [slot], token))
                        throw new JobException($"The first craft did not land where it should (day {day.Day + 1}, workshop {workshop + 1}). Please look at the agenda.");
                    tested = true;
                }
            }

            await this.Show(cycle, token);
            foreach (var (workshop, slots) in expected)
            {
                if (!await this.AgendaHas(day, workshop, slots, token))
                    throw new JobException($"Day {day.Day + 1}, workshop {workshop + 1} does not look as planned. Nothing more was scheduled, please look at the agenda.");
            }

            scheduled += expected.Count;
            runner.Say($"Scheduled day {day.Day + 1}{(day.Season > season ? " of next week" : string.Empty)} for {expected.Count} workshops.");
        }

        if (scheduled > 0)
            runner.Say($"Agenda: {scheduled} workshop days scheduled. Everything that was already in it stays.");
        else if (waiting.Count > 0 || GameActions.RestMask != restDays)
            runner.Say("Agenda: no new crafts. Everything that was already in it stays.");
        else
            runner.Nothing("Agenda: nothing was changed. Every workshop day that can still be filled has its crafts already.");
        if (waiting.Count > 0)
            runner.Say("Left empty until the materials are there: " + string.Join("; ", waiting) + ".");
        tracker.ReadNow();
        var supply = tracker.AgendaPlanner.Update(plan, tracker.Snapshot!, tracker.Plan!, DateTime.UtcNow).Supply.Where(l => l.Needed != DateTime.MaxValue).ToList();
        if (supply.Count > 0)
        {
            var open = supply.Where(l => l.State != SupplyState.OnTheWay).Select(l => Planner.Short(l.Item)).ToList();
            runner.Say(open.Count == 0 ? "Everything the crafts still lack is on its way in time." : $"Still to do for these crafts: {string.Join(", ", open)}. The Shopping list page says how.");
        }

        tracker.RequestPlan();
    }

    /// <summary>The agenda window skips rest days, so they can be neither shown nor filled.</summary>
    private static bool Rests(int cycle) => (GameActions.RestMask >> cycle & 1) != 0;

    private static int HourOfDay() => (int)(DateTime.UtcNow - WorkshopData.SeasonStart(1)).TotalHours % 24;

    private static Vector3 At(NodeInfo n) => new(n.X, n.Y, n.Z);

    private int Wait(uint spot) => this.spots.Wait(spot, Environment.TickCount64);

    private void Note(uint spot, NodeResult result)
    {
        if (result == NodeResult.Gathered)
            this.spots.Gathered(spot, Environment.TickCount64);
        else if (result == NodeResult.Empty)
            this.spots.Empty(spot, Environment.TickCount64);
    }

    /// <summary>Spots close by can be seen, so nobody has to go there to find out that they are empty.</summary>
    private void Look()
    {
        foreach (var (id, there) in GameActions.SpotsInSight([.. places.Nodes.Select(n => n.Id)]))
        {
            if (there)
                this.spots.Back(id);
            else
                this.spots.Empty(id, Environment.TickCount64);
        }
    }

    private bool CanFly => config.Fly && tracker.Snapshot is { CanFly: true };

    private bool Take(Dictionary<string, int> free, AgendaSlot[] slots)
    {
        var need = slots.SelectMany(s => tracker.Workshops.Crafts[s.Craft - 1].Materials).GroupBy(m => m.Key).ToDictionary(g => g.Key, g => g.Sum(m => m.Value));
        if (need.Any(n => free.GetValueOrDefault(n.Key) < n.Value))
            return false;
        foreach (var (item, count) in need)
            free[item] -= count;
        return true;
    }

    private async Task Show(int cycle, CancellationToken token)
    {
        if (this.agendaBusy)
        {
            await Runner.Until(() => WorkshopReader.Watch.IsQuiet(Environment.TickCount64), 6000, token);
            this.agendaBusy = false;
        }

        GameActions.ShowCycle(cycle);
        await Runner.Wait(100, token);
        if (!await Runner.Until(() => GameActions.AgendaShows(cycle), 6000, token))
            throw new JobException("The agenda window was closed or did not load.");
        tracker.ReadNow();
    }

    private Task<bool> AgendaHas(PlannedDay day, int workshop, AgendaSlot[] slots, CancellationToken token) => Runner.Until(
        () =>
        {
            tracker.ReadNow();
            return tracker.Snapshot!.Week.Agenda.FirstOrDefault(a => a.Season == day.Season && a.Day == day.Day)?.Workshops[workshop].SequenceEqual(slots) == true;
        },
        6000, token);

    private async Task SetNextRestDays(AgendaPlan plan, CancellationToken token)
    {
        var week = tracker.Snapshot!.Week;
        var mask = (GameActions.RestMask & 0x7F) | (uint)plan.NextRestDays.Sum(d => 1 << (d + 7));
        if (mask == GameActions.RestMask || plan.NextRestDays.Count != 2)
            return;

        // A day that has crafts must not become a rest day.
        if (week.Agenda.Any(a => a.Season > week.Season && plan.NextRestDays.Contains(a.Day) && a.Workshops.Any(w => w.Count > 0)))
            return;
        var before = week.RestDays.Where(d => d >= 7).Select(d => d - 6).ToList();
        GameActions.SetRestDays(mask);
        this.agendaBusy = true;
        if (!await Runner.Until(() => GameActions.RestMask == mask, 6000, token))
            throw new JobException("The game did not accept next week's rest days.");
        runner.Say($"Next week's rest days are now {string.Join(" and ", plan.NextRestDays.Select(d => d + 1))}{(before.Count == 2 ? $" instead of {string.Join(" and ", before)}" : string.Empty)}, because that earns more.");
        tracker.ReadNow();
    }

    private async Task<NodeResult> GatherNode(NodeInfo node, uint[] drops, bool cave, CancellationToken token)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (!await this.GoToSpot(At(node), attempt == 0 ? 2.5f : 1f, cave, token))
                return NodeResult.Failed;
            if (GameActions.FindNode(node.Id) is not { IsTargetable: true })
                return NodeResult.Empty;

            // Nothing can be gathered from a mount. The first click after getting off is often ignored, so it clicks again soon.
            await this.GetOffMount(token);
            var result = await this.GatherHere(node.Id, drops, attempt == 0 ? 3 : 6, token);
            if (result != NodeResult.Failed)
                return result;
        }

        return NodeResult.Failed;
    }

    /// <summary>
    /// Goes to a place on the island. The map of MappingTheRealm can miss the way into the cave. Then the fixed route that comes closest leads there.
    /// </summary>
    private async Task<bool> GoToSpot(Vector3 place, float range, bool cave, CancellationToken token)
    {
        if (cave)
            await this.ChangeFloor(place, token);
        if (await mover.GoTo(place, range, token, fly: !cave))
            return true;
        tracker.ReadNow();
        if (!cave || !this.CanFly || tracker.Snapshot is not { } s || Farming.WayIntoCave(place, s, tracker.Data) is not var (route, stop) || this.uselessWays.Contains(route.Name))
            return false;

        runner.Show("Going into the cave");
        if (await mover.GoToBase(token) && await mover.FollowWay(route.StartWay, route.Ride, route.Fly, token))
        {
            await this.GetOffMount(token);
            if (await mover.GoTo(place, range, token, fly: false))
                return true;

            // Not even from inside. The route itself passes close by.
            var follows = true;
            for (var i = 0; i <= stop && follows; i++)
                follows = await mover.FollowWay(route.Stops[i].Way, route.Stops[i].Ride, route.Stops[i].Fly, token);
            if (follows && await mover.GoTo(place, range, token, fly: false))
                return true;
        }

        // The trip is long, so the same one is not tried again for the next place.
        this.uselessWays.Add(route.Name);
        return false;
    }

    /// <summary>Takes the ramp inside the cave when the place is on another floor. Without this it would go out with Isle Return and all the way in again.</summary>
    private async Task ChangeFloor(Vector3 place, CancellationToken token)
    {
        const float inside = 300;
        var here = GameActions.Position;
        foreach (var ramp in Farming.Ramps(tracker.Data).Where(r => Vector3.Distance(r.Way[0], here) < inside).OrderBy(r => Vector3.Distance(r.Way[0], here) + Vector3.Distance(r.Way[^1], place)))
        {
            if (await mover.CanWalk(here, place, token))
                return;
            if (!await mover.CanWalk(here, ramp.Way[0], token) || !await mover.CanWalk(ramp.Way[^1], place, token))
                continue;
            if (await mover.GoTo(ramp.Way[0], 1.5f, token, fly: false))
                await mover.FollowWay(ramp.Way, ramp.Ride, false, token);
            return;
        }
    }

    private Task GetOffMount(CancellationToken token) => GameActions.Mounted ? mover.GetOff(token) : Task.CompletedTask;

    private async Task GoToNpc(uint npc, CancellationToken token, float range = 3.5f)
    {
        var here = GameActions.Position;
        var place = places.Npcs.Where(n => n.Id == npc).Select(n => new Vector3(n.X, n.Y, n.Z)).MinBy(p => Vector3.Distance(p, here));
        if (!await mover.GoTo(place, range, token, reach: range))
            throw new JobException("Could not walk to " + places.Npcs.First(n => n.Id == npc).Name + ".");
    }

    /// <summary>Goes to a mammet or sign and clicks it until its choice window is open.</summary>
    private async Task OpenMenu(uint npc, CancellationToken token)
    {
        await this.Click(npc, () => GameActions.IsWindowReady("SelectString"), token);
        await Runner.Wait(300, token);
    }

    /// <summary>
    /// Goes to a mammet or sign and clicks it until something happens. The game ignores a click now and then,
    /// for example right after getting off a mount, so it clicks again, from closer by.
    /// </summary>
    private async Task Click(uint npc, Func<bool> answered, CancellationToken token)
    {
        const int attempts = 3, clicks = 3;
        var name = places.Npcs.First(n => n.Id == npc).Name;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                await this.GoToNpc(npc, token, attempt == 0 ? 3.5f : 2);
            }
            catch (JobException ex) when (attempt > 0 && ex is not LeftIslandException)
            {
                // Something is in the way, such as a counter. Then it clicks from here.
            }

            await this.GetOffMount(token);
            await StandStill(token);

            // Not busy first: getting off the mount must not look like an answer. After an earlier click it can be a late one.
            var free = await Runner.Until(() => GameActions.FindNpc(npc) != null && !GameActions.Busy, 5000, token);
            if (attempt > 0 && answered())
                return;
            if (!free)
                throw new JobException(GameActions.FindNpc(npc) == null ? $"{name} was not found." : "Your character is busy. Please close what is open.");

            // An answer starts within a quarter of a second. Without one, click again from here before walking anywhere:
            // the ignored clicks are the ones right after walking.
            for (var click = 0; click < clicks && GameActions.FindNpc(npc) is { } target; click++)
            {
                if (click > 0 && answered())
                    return;
                var accepted = GameActions.Interact(target);
                if (await Runner.Until(() => answered() || GameActions.Busy, click < clicks - 1 ? 900 : 2000, token) && await Runner.Until(answered, 15000, token))
                    return;
                Plugin.Log.Information("{Name} did not react to click {Click} of try {Attempt}: accepted {Accepted}, distance {Distance:0.0}, conditions {Conditions}",
                    name, click + 1, attempt + 1, accepted, Vector3.Distance(target.Position, GameActions.Position), string.Join(", ", GameActions.Conditions()));
                await Runner.Until(() => !GameActions.Busy, 3000, token);
            }
        }

        throw new JobException($"{name} did not answer.");
    }

    private async Task OpenWindow(string window, uint npc, string description, CancellationToken token)
    {
        if (GameActions.IsWindowReady(window))
            return;
        runner.Show($"Going to open {description}");

        // The first line opens the window for all of these mammets.
        await this.OpenMenu(npc, token);
        GameActions.Callback("SelectString", true, 0);
        if (!await Runner.Until(() => GameActions.IsWindowReady(window), 20000, token))
            throw new JobException($"Could not open {description}.");
        await Runner.Wait(500, token);
    }

    private enum NodeResult { Gathered, Empty, Failed }
}
