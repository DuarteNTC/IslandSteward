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
    private const int MostSetbacks = 5;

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

    /// <summary>Goes around the chosen loop. Only ends without an exception when the goal the player set is reached.</summary>
    public async Task FarmExp(CancellationToken token)
    {
        var loop = Farming.Chosen(config.Farm);
        var end = config.Farm.End;
        var limit = Farming.Limit(config.Farm);
        tracker.ReadNow();
        var first = tracker.Snapshot!;
        if (Farming.Lacks(loop, first, tracker.Data) is { } lacks)
            throw new JobException($"This loop is not open yet. {lacks}.");
        if (loop.NeedsFlying && !config.Fly)
            throw new JobException("Flying is turned off in the settings.");

        var types = places.NodeTypes.ToDictionary(t => t.Name);
        var routes = FarmRoute.Load();
        var route = routes.First(r => r.Name == loop.Name);
        var shopWay = routes.First(r => r.Name == FarmRoute.Shop).StartWay;
        var stops = route.Stops.Select(s => (Stop: s, Type: s.Node == 0 ? null : types[places.Nodes.First(n => n.Id == s.Node).Type])).ToList();
        var allItems = stops.Where(s => s.Type != null).SelectMany(s => s.Type!.Items).Distinct().ToList();
        var startExp = Farming.TotalExp(first, tracker.Data);
        var start = Environment.TickCount64;
        var (gathered, missedInARow, setbacks) = (0, 0, 0);

        // Right after stopping a run it can go on from the same stop. From anywhere else the way is only safe from its beginning.
        var next = GameActions.Flying ? -1 : stops.FindIndex(s => s.Stop.Node != 0 && Vector3.Distance(s.Stop.Way[^1], GameActions.Position) < 1);
        await this.SetMode(IslandMode.Gather, token);
        try
        {
            while (!IsOver())
            {
                if (next < 0)
                {
                    runner.Show("Going to the start of the loop");
                    if (!await mover.GoToBase(token))
                    {
                        await this.Setback(++setbacks, "Could not get to your base, where the loop starts", token);
                        continue;
                    }

                    if (!await mover.FollowWay(route.StartWay, true, route.Fly, token))
                    {
                        if (route.Fly && !GameActions.Flying && Vector3.Distance(GameActions.Position, route.StartWay[0]) < 20)
                            await this.Setback(++setbacks, "Your character could not take off. If this happens again, pick a mount that can fly in the settings", token);
                        else
                            await this.Setback(++setbacks, "Got stuck on the way to the loop", token);
                        continue;
                    }

                    await this.GetOffMount(token);
                    await this.SetMode(IslandMode.Gather, token);
                    next = 0;
                }

                var (stop, type) = stops[next];
                if (type != null && type.Items.Any(i => GameActions.Count(tracker.Data.Item(i).Id) >= StackSize))
                {
                    next = -1; // the shop is at the base
                    var sell = this.WhatToSell(allItems);
                    try
                    {
                        await this.Sell(sell, shopWay, token);
                    }
                    catch (Exception ex) when (ex is JobException or TimeoutException)
                    {
                        await this.Setback(++setbacks, $"Could not sell. {ex.Message.TrimEnd('.')}", token);
                    }

                    continue;
                }

                runner.Show(Progress());
                if (!await mover.FollowWay(stop.Way, stop.Ride, false, token))
                {
                    next = -1;
                    await this.Setback(++setbacks, FormattableString.Invariant($"Got stuck at {GameActions.Position.X:0.0}, {GameActions.Position.Y:0.0}, {GameActions.Position.Z:0.0}, on the way to {type?.Name ?? "the next round"}"), token);
                    continue;
                }

                next = (next + 1) % stops.Count;
                if (type != null)
                {
                    var result = await this.GatherHere(stop.Node, [.. type.Items.Select(i => tracker.Data.Item(i).Id)], token);
                    if (result == NodeResult.Gathered)
                    {
                        gathered++;
                        (missedInARow, setbacks) = (0, 0);
                    }
                    else if (++missedInARow >= stops.Count * 2)
                    {
                        // One round without anything is normal after an unfinished one: a spot comes back only after ten others.
                        throw new JobException("Two rounds without anything to gather. The spots come back after you gather ten others somewhere else.");
                    }
                    else if (result == NodeResult.Failed)
                    {
                        runner.Say($"{type.Name} did not react, so it goes on.");
                    }
                }

            }

            await this.GetOffMount(token);
        }
        finally
        {
            // Also said when the player stops it.
            runner.Say("EXP farm: " + Progress());
        }

        // Looked at before every step, also before selling and before starting again, so the farm always ends when it should.
        bool IsOver()
        {
            tracker.ReadNow();
            var rank = tracker.Snapshot?.Rank ?? first.Rank;
            var newRank = end == FarmEnd.NextRank && rank > first.Rank;
            if (!newRank && !(limit is { } time && Passed() >= time))
                return false;
            runner.Say(newRank ? $"You reached rank {rank}." : "The time you set is over.");
            return true;
        }

        string Progress()
        {
            var exp = Farming.TotalExp(tracker.Snapshot!, tracker.Data) - startExp;
            var hours = Passed().TotalHours;
            var text = $"{gathered} spots, {exp:N0} EXP in {hours * 60:0} min";
            if (hours > 0.03)
                text += $", about {exp / hours:N0} an hour";
            return limit is { } time && time > Passed() ? $"{text}. {Farming.TimeLeft(time - Passed())}" : text;
        }

        TimeSpan Passed() => TimeSpan.FromMilliseconds(Environment.TickCount64 - start);
    }

    /// <summary>One problem does not end a long run: it starts again from the base. Only several in a row without gathering anything do.</summary>
    private async Task Setback(int inARow, string problem, CancellationToken token)
    {
        if (inARow >= MostSetbacks)
            throw new JobException($"{problem}. That was the {MostSetbacks}th problem in a row, so the farm ended.");
        runner.Say($"{problem}. Starting the loop again from your base.");
        await CloseWindows(token);
        await Runner.Wait(1000 * inARow, token);
    }

    /// <summary>Gathers from exactly where the character stands.</summary>
    private async Task<NodeResult> GatherHere(uint node, uint[] drops, CancellationToken token)
    {
        // After a flight the place can still be loading.
        await Runner.Until(() => GameActions.FindNode(node) != null, 1000, token);
        for (var click = 0; click < 6; click++)
        {
            await Runner.Until(() => !GameActions.Busy, 5000, token);
            if (GameActions.FindNode(node) is not { IsTargetable: true } target)
                return NodeResult.Empty;
            var stock = drops.Sum(GameActions.Count);
            var before = GameActions.Conditions();
            GameActions.Interact(target);
            if (!await Runner.Until(() => Done() || GameActions.Conditions().Except(before).Any(), 900, token))
            {
                // Usually the click came too early. The mount could be the reason as well.
                await this.GetOffMount(token);
                continue;
            }

            if (!await Runner.Until(Done, 5000, token))
                continue;
            await Runner.Until(() => !GameActions.Busy, 3000, token);
            return NodeResult.Gathered;

            bool Done() => drops.Sum(GameActions.Count) > stock || GameActions.FindNode(node) is not { IsTargetable: true };
        }

        return NodeResult.Failed;
    }

    /// <summary>What can be exported to make room. Ends the farm if the player does not allow that, because trying again would not help.</summary>
    private Dictionary<uint, int> WhatToSell(List<string> items)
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
        return sell;
    }

    /// <summary>Exports items and comes back to the base. Uses a fixed way too, because the exporter stands behind a counter that no searched path leads to.</summary>
    private async Task Sell(Dictionary<uint, int> sell, List<Vector3> shopWay, CancellationToken token)
    {
        runner.Show("Going to the export shop");
        if (!await mover.GoToBase(token) || !await mover.FollowWay(shopWay, false, false, token))
            throw new JobException("The way to the export shop is blocked.");
        await this.OpenWindow(ShopWindow, Exporter, "the export shop", token);
        if (!await Runner.Until(() => GameActions.ShopReady, 8000, token))
            throw new JobException("The export shop did not load.");
        await Runner.Wait(500, token);
        var before = sell.Keys.ToDictionary(id => id, GameActions.Count);
        if (GameActions.Export(sell) is { } problem)
            throw new JobException(problem);
        if (!await Runner.Until(() => sell.All(s => GameActions.Count(s.Key) <= before[s.Key] - s.Value), 8000, token))
            throw new JobException("The shop did not take the items.");
        runner.Say("Sold " + string.Join(", ", sell.Select(s => $"{s.Value} {Planner.Short(tracker.Data.Items.First(i => i.Id == s.Key).Name)}")) + ".");
        await Runner.Wait(1000, token);
        await CloseWindows(token);

        // If this fails, the loop finds its own way to the base.
        await mover.FollowWay([.. Enumerable.Reverse(shopWay)], false, false, token);
    }
}
