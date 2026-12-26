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

/// <summary>Farming for EXP in a closed loop, farming chosen items, and exporting what fills up.</summary>
public sealed partial class Jobs
{
    private const uint Exporter = 1043464;
    private const string ShopWindow = "MJIDisposeShop";

    /// <summary>Gathers the items the player picked until each has reached its goal.</summary>
    public async Task FarmItems(CancellationToken token)
    {
        var targets = config.Farm.Items.Where(t => tracker.AgendaPlanner.CanGather(tracker.Snapshot!, tracker.Data.Item(t.Key)))
            .ToDictionary(t => t.Key, t => Math.Clamp(t.Value, 0, StackSize));
        if (targets.Count == 0)
            throw new JobException("Pick an item to farm first.");
        await this.Gather(targets, token);
        runner.Say("Every item you picked has reached its goal.");
    }

    /// <summary>Goes around the chosen loop until the player's goal is reached.</summary>
    public async Task FarmExp(CancellationToken token)
    {
        var loop = Farming.Chosen(config.Farm);
        var end = config.Farm.End;
        tracker.ReadNow();
        var first = tracker.Snapshot!;
        if (Farming.Lacks(loop, first, tracker.Data) is { } lacks)
            throw new JobException($"This loop is not open yet. {lacks}.");
        if (loop.NeedsFlying && !config.Fly)
            throw new JobException("Flying is turned off in the settings.");

        var types = places.NodeTypes.ToDictionary(t => t.Name);
        var spots = loop.Spots.Select(id => places.Nodes.First(n => n.Id == id)).ToList();
        var here = GameActions.Position;
        var next = Enumerable.Range(0, spots.Count).MinBy(i => Vector3.Distance(here, At(spots[i])));
        var startExp = Farming.TotalExp(first, tracker.Data);
        var start = Environment.TickCount64;
        var gathered = 0;
        var missedInARow = 0;
        await this.SetMode(IslandMode.Gather, token);
        try
        {
            while (true)
            {
                var spot = spots[next];
                var items = types[spot.Type].Items;
                if (items.Any(i => GameActions.Count(tracker.Data.Item(i).Id) >= StackSize))
                {
                    await this.MakeRoom([.. spots.SelectMany(s => types[s.Type].Items).Distinct()], token);
                    await this.SetMode(IslandMode.Gather, token);
                }

                runner.Show(Progress());
                var result = await this.GatherNode(spot, [.. items.Select(i => tracker.Data.Item(i).Id)], types[spot.Type].Cave, token);
                next = (next + 1) % spots.Count;
                if (result == NodeResult.Gathered)
                {
                    gathered++;
                    missedInARow = 0;
                }
                else if (++missedInARow >= spots.Count)
                {
                    throw new JobException("None of the spots of this loop could be gathered.");
                }

                tracker.ReadNow();
                if ((end == FarmEnd.NextRank && tracker.Snapshot!.Rank > first.Rank) || (end == FarmEnd.Hour && Environment.TickCount64 - start >= 3600000))
                    return;
            }
        }
        finally
        {
            // Also said when the player stops it.
            runner.Say("EXP farm: " + Progress());
        }

        string Progress()
        {
            var exp = Farming.TotalExp(tracker.Snapshot!, tracker.Data) - startExp;
            var hours = (Environment.TickCount64 - start) / 3600000.0;
            var text = $"{gathered} spots, {exp:N0} EXP in {hours * 60:0} min";
            return hours > 0.03 ? text + $", about {exp / hours:N0} an hour" : text;
        }
    }

    /// <summary>Exports what the player does not keep, or ends the farm if that is not allowed or not possible.</summary>
    private async Task MakeRoom(List<string> items, CancellationToken token)
    {
        var full = items.Where(i => GameActions.Count(tracker.Data.Item(i).Id) >= StackSize).ToList();
        var names = string.Join(", ", full.Select(Planner.Short));
        if (!config.Farm.Sell)
            throw new JobException($"Your pouch is full of {names}. Sell some, or turn on selling on the farm page.");

        tracker.ReadNow();
        var needed = this.CurrentPlan?.Needs.ToDictionary(n => n.Item, n => n.Need) ?? [];
        var sell = items.Select(i => (tracker.Data.Item(i).Id, Count: Farming.ToSell(GameActions.Count(tracker.Data.Item(i).Id), config.Farm.Keep, needed.GetValueOrDefault(i))))
            .Where(i => i.Count > 0).ToDictionary(i => i.Id, i => i.Count);
        if (full.Any(i => !sell.ContainsKey(tracker.Data.Item(i).Id)))
            throw new JobException($"Your pouch is full of {names}, and you keep all of it.");

        await this.OpenWindow(ShopWindow, Exporter, "the export shop", token);
        if (!await Runner.Until(() => GameActions.ShopReady, 8000, token))
            throw new JobException("The export shop did not load.");
        await Runner.Wait(500, token);
        var before = sell.Keys.ToDictionary(id => id, GameActions.Count);
        if (GameActions.Export(sell) is { } problem)
            throw new JobException(problem);
        if (!await Runner.Until(() => sell.All(s => GameActions.Count(s.Key) <= before[s.Key] - s.Value), 8000, token))
            throw new JobException("The shop did not take the items. Please look at the shop window.");
        runner.Say("Sold " + string.Join(", ", sell.Select(s => $"{s.Value} {Planner.Short(tracker.Data.Items.First(i => i.Id == s.Key).Name)}")) + ".");
        await Runner.Wait(1000, token);
        await CloseWindows(token);
    }
}
