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
    private const int CowriesPerDay = Chores.CowriesPerDay, StackSize = Chores.StackSize, NodesBeforeReturn = 10;

    /// <summary>The crafts "Do everything" decided on at its start. Every later step works for these, so the plan does not change halfway.</summary>
    private AgendaPlan? chosen;

    private AgendaPlan? CurrentPlan => this.chosen is { } plan && tracker is { Snapshot: { } s, Plan: { } goals }
        ? tracker.AgendaPlanner.Update(plan, s, goals, DateTime.UtcNow) : tracker.Agenda;

    /// <summary>Gathers until every item has reached the given stock.</summary>
    public async Task Gather(Dictionary<string, int> targets, CancellationToken token)
    {
        var ids = tracker.Data.Items.ToDictionary(i => i.Name, i => i.Id);
        var types = places.NodeTypes.Where(t => !t.Dive && (!t.Fly || this.CanFly)).ToDictionary(t => t.Name);
        var recent = new Queue<uint>();
        var broken = new HashSet<uint>();
        var failures = 0;
        var empty = 0;
        await this.SetMode(IslandMode.Gather, token);

        while (true)
        {
            var open = targets.Where(t => GameActions.Count(ids[t.Key]) < t.Value).Select(t => t.Key).ToHashSet();
            if (open.Count == 0)
                return;

            var here = GameActions.Position;
            var node = places.Nodes
                .Where(n => types.TryGetValue(n.Type, out var type) && type.Items.Any(open.Contains) && !type.Items.Any(i => GameActions.Count(ids[i]) >= StackSize))
                .Where(n => !recent.Contains(n.Id) && !broken.Contains(n.Id))
                .MinBy(n => (Vector3.Distance(here, At(n)) + 15) / types[n.Type].Items.Count(open.Contains))
                ?? throw new JobException("No reachable place left for: " + string.Join(", ", open) + FullNote(open));

            var left = string.Join(", ", open.Select(i => $"{targets[i] - GameActions.Count(ids[i])} {Planner.Short(i)}"));
            runner.Show($"Going to {node.Type}. Still to gather: {left}");
            var drops = types[node.Type].Items.Select(i => ids[i]).ToArray();
            var result = await this.GatherNode(node, drops, types[node.Type].Cave, token);
            Remember(recent, node.Id);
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
            runner.Say("There is nothing to collect from your animals.");
            return;
        }

        await this.SetMode(IslandMode.Gather, token);
        var collected = await this.VisitAnimals(GameActions.AnimalsWithLeavings(), "Collecting from", id => !GameActions.AnimalsWithLeavings().Contains(id), () => true, token);

        runner.Say($"Collected from {collected} animals.");
        if (GameActions.AnimalsWithLeavings().Length > 0)
            throw new JobException("Some leavings are still there.");
    }

    /// <summary>Collects both granaries and sends them where the plan wants them.</summary>
    public async Task Granaries(CancellationToken token)
    {
        var plan = this.CurrentPlan ?? throw new JobException("The plan is still being calculated. Try again in a few seconds.");
        await this.OpenWindow("MJIGatheringHouse", Explorer, "the granary window", token);
        if (!await Runner.Until(() => GameActions.GranaryLoaded, 8000, token))
            throw new JobException("The granary window did not load.");
        tracker.ReadNow();

        foreach (var choice in plan.Granaries)
        {
            var number = choice.Granary + 1;
            var name = tracker.Data.Expeditions.First(e => e.Id == choice.Expedition).Name;
            if (GameActions.Granary(choice.Granary).Waiting)
            {
                GameActions.CollectGranary(choice.Granary);
                if (!await Runner.Until(() => !GameActions.Granary(choice.Granary).Waiting, 5000, token))
                    throw new JobException($"Granary {number} could not be collected. Is your pouch full?");
                runner.Say($"Collected granary {number}.");
                await Runner.Wait(500, token);
            }

            var (active, left, _) = GameActions.Granary(choice.Granary);
            var days = Math.Min(config.GranaryDays, left + (GameActions.Count(SeafarerCowrie) / CowriesPerDay));
            if (days == 0)
            {
                runner.Say($"Not enough cowries for granary {number}.");
                continue;
            }

            if (left > 0 && active == choice.Expedition && days <= left)
            {
                runner.Say($"Granary {number} is already on its way to {name}.");
                continue;
            }

            if (!GameActions.SendGranary(choice.Granary, choice.Expedition, Math.Max(days, left)))
                throw new JobException($"{name} is not unlocked for the granaries yet.");
            if (!await Runner.Until(() => GameActions.Granary(choice.Granary) is var g && g.Expedition == choice.Expedition && g.Days >= days, 5000, token))
                throw new JobException($"The game did not accept the expedition of granary {number}.");
            runner.Say($"Granary {number}: {name} for {Math.Max(days, left)} days.");
            await Runner.Wait(500, token);
        }
    }

    /// <summary>Reads the whole agenda, plans again, and schedules every empty workshop day whose materials are there.</summary>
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
    }

    /// <summary>Opens the agenda and reads every day, the rest days and the current supply.</summary>
    private async Task ReadAgenda(CancellationToken token)
    {
        await this.OpenAgenda(token);
        GameActions.RequestDemand();
        if (!await Runner.Until(() => GameActions.DemandLoaded, 5000, token))
            runner.Say("The game did not send the current supply, so the known season table is used.");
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
                if (!this.Take(free, slots))
                {
                    waiting.Add($"day {day.Day + 1}{(day.Season > season ? " of next week" : string.Empty)}, workshop {w + 1}");
                    continue;
                }

                expected[w] = slots;
            }

            if (expected.Count == 0)
                continue;
            await this.Show(cycle, token);
            foreach (var (workshop, slots) in expected)
            {
                foreach (var slot in slots)
                {
                    GameActions.Schedule(slot.Craft, slot.Hour, cycle, workshop);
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

        runner.Say($"Agenda: {scheduled} workshop days scheduled.");
        if (waiting.Count > 0)
            runner.Say("Left empty until the materials are there: " + string.Join("; ", waiting) + ".");
        tracker.RequestPlan();
    }

    /// <summary>The agenda window skips rest days, so they can be neither shown nor filled.</summary>
    private static bool Rests(int cycle) => (GameActions.RestMask >> cycle & 1) != 0;

    private static int HourOfDay() => (int)(DateTime.UtcNow - WorkshopData.SeasonStart(1)).TotalHours % 24;

    private static Vector3 At(NodeInfo n) => new(n.X, n.Y, n.Z);

    private static void Remember(Queue<uint> recent, uint id)
    {
        recent.Enqueue(id);
        while (recent.Count > NodesBeforeReturn)
            recent.Dequeue();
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
        GameActions.ShowCycle(cycle);
        await Runner.Wait(250, token);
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
        var agenda = tracker.Snapshot!.Week.Agenda;
        var mask = (GameActions.RestMask & 0x7F) | (uint)plan.NextRestDays.Sum(d => 1 << (d + 7));
        if (mask == GameActions.RestMask || plan.NextRestDays.Count != 2 || agenda.Any(a => a.Season > tracker.Snapshot.Week.Season && a.Workshops.Any(w => w.Count > 0)))
            return;
        GameActions.SetRestDays(mask);
        if (!await Runner.Until(() => GameActions.RestMask == mask, 6000, token))
            throw new JobException("The game did not accept next week's rest days.");
        runner.Say($"Next week's rest days: {string.Join(" and ", plan.NextRestDays.Select(d => d + 1))}.");
        tracker.ReadNow();
    }

    private async Task<NodeResult> GatherNode(NodeInfo node, uint[] drops, bool cave, CancellationToken token)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (!await mover.GoTo(At(node), attempt == 0 ? 2.5f : 1f, token, fly: !cave))
                return NodeResult.Failed;

            var target = GameActions.FindNode(node.Id);
            if (target == null || !target.IsTargetable)
                return NodeResult.Empty;
            if (attempt > 0 || GameActions.Flying)
                await this.GetOffMount(token);

            var before = drops.Sum(GameActions.Count);
            await Runner.Until(() => !GameActions.Busy, 3000, token);
            GameActions.Interact(target);
            if (await Runner.Until(() => drops.Sum(GameActions.Count) > before || GameActions.FindNode(node.Id) is not { IsTargetable: true }, 3500, token))
            {
                await Runner.Until(() => !GameActions.Busy, 3000, token);
                return NodeResult.Gathered;
            }
        }

        return NodeResult.Failed;
    }

    private Task GetOffMount(CancellationToken token) => GameActions.Mounted ? mover.GetOff(token) : Task.CompletedTask;

    private async Task GoToNpc(uint npc, CancellationToken token)
    {
        var here = GameActions.Position;
        var place = places.Npcs.Where(n => n.Id == npc).Select(n => new Vector3(n.X, n.Y, n.Z)).MinBy(p => Vector3.Distance(p, here));
        if (!await mover.GoTo(place, 3.5f, token))
            throw new JobException("Could not walk to " + places.Npcs.First(n => n.Id == npc).Name + ".");
    }

    private async Task OpenWindow(string window, uint npc, string description, CancellationToken token)
    {
        if (GameActions.IsWindowReady(window))
            return;
        runner.Show($"Going to open {description}");
        await this.GoToNpc(npc, token);
        await this.GetOffMount(token);
        await Runner.Until(() => GameActions.FindNpc(npc) != null, 5000, token);
        if (GameActions.FindNpc(npc) is not { } person)
            throw new JobException($"Open {description} by hand and start again.");
        GameActions.Interact(person);

        // The first line opens the window for both mammets.
        if (await Runner.Until(() => GameActions.IsWindowReady("SelectString"), 5000, token))
        {
            await Runner.Wait(300, token);
            GameActions.Callback("SelectString", true, 0);
        }

        runner.Show($"If a menu is still open, choose the line that opens {description}.");
        if (!await Runner.Until(() => GameActions.IsWindowReady(window), 60000, token))
            throw new JobException($"Open {description} by hand and start again.");
        await Runner.Wait(500, token);
    }

    private enum NodeResult { Gathered, Empty, Failed }
}
