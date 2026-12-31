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

/// <summary>Farming for EXP on closed routes, farming chosen items, and exporting what fills up.</summary>
public sealed partial class Jobs
{
    private const uint Exporter = 1043464;
    private const string ShopWindow = "MJIDisposeShop";
    private const int MostSetbacks = 5;

    /// <summary>
    /// Gathers the items the player picked until each has reached its goal. Always takes the route that gives most of what is left.
    /// Never sells: that is only for the EXP farm, where the player turned it on.
    /// </summary>
    public async Task FarmItems(CancellationToken token)
    {
        tracker.ReadNow();
        var first = tracker.Snapshot!;
        var goals = config.Farm.Items.Where(t => Gathering.CanFarm(first, tracker.Data.Item(t.Key), tracker.Data)).ToDictionary(t => t.Key, t => Math.Clamp(t.Value, 0, StackSize));
        if (goals.Count == 0)
            throw new JobException("Pick an item to farm first.");

        const string Reached = "Every item you picked has reached its goal.";
        if (this.StillLeft(goals).Count == 0)
        {
            runner.Nothing(Reached);
            return;
        }

        await this.TellGathered(goals.Keys, () => this.GatherOnRoutes(goals, token));
        runner.Say(Reached);
    }

    private Dictionary<string, int> StillLeft(Dictionary<string, int> goals) =>
        goals.Select(g => (g.Key, Count: g.Value - GameActions.Count(tracker.Data.Item(g.Key).Id))).Where(g => g.Count > 0).ToDictionary(g => g.Key, g => g.Count);

    /// <summary>Gathers along the fixed routes until every item has reached the given stock. What no route gives is gathered spot by spot.</summary>
    private async Task GatherOnRoutes(Dictionary<string, int> goals, CancellationToken token)
    {
        var closed = new HashSet<string>();
        var lowest = goals.Where(g => this.CanFly && Gathering.OnlyOnLowestFloor(tracker.Data.Item(g.Key))).ToDictionary();
        if (this.StillLeft(lowest).Count > 0)
        {
            try
            {
                runner.Say($"Short round in the cave for {string.Join(", ", this.StillLeft(lowest).Keys.Select(Planner.Short))}.");
                await this.GatherAll(lowest, token);
            }
            catch (Exception ex) when (ex is (JobException or TimeoutException) and not LeftIslandException)
            {
                runner.Say($"{ex.Message} Looking for another way to get the rest.");
            }
        }

        while (true)
        {
            tracker.ReadNow();
            var left = Left();
            if (left.Count == 0)
                return;
            var route = Farming.Best(left, tracker.Snapshot!, tracker.Data, FarmRoute.All.Where(r => !closed.Contains(r.Name) && (this.CanFly || !r.NeedsFlying)));
            if (route == null)
                break;
            var gives = Farming.Usable(route, tracker.Snapshot!, tracker.Data).SelectMany(s => Farming.ItemsAt(s, tracker.Data)).Select(i => i.Name).ToHashSet();
            runner.Say($"Route for {string.Join(", ", left.Keys.Where(gives.Contains).Select(Planner.Short))}: {route.Name}, {Farming.Kind(route, tracker.Data)}.");
            try
            {
                await this.GoAround(route, false, () => !Left().Keys.Any(gives.Contains),
                    () => "Still to gather: " + string.Join(", ", Left().Select(l => $"{l.Value} {Planner.Short(l.Key)}")), () => { }, token);
            }
            catch (Exception ex) when (ex is (JobException or TimeoutException) and not LeftIslandException)
            {
                closed.Add(route.Name);
                runner.Say($"{ex.Message} Looking for another way to get the rest.");
            }
        }

        // No route gives the rest, so it searches a way to each spot.
        var rest = Left();
        var onLand = goals.Where(g => rest.ContainsKey(g.Key) && !Gathering.OnlyUnderWater(tracker.Data.Item(g.Key))).ToDictionary();
        if (onLand.Count > 0)
            await this.GatherAll(onLand, token);
        if (onLand.Count < rest.Count)
            throw new JobException("No open route is left for " + string.Join(", ", rest.Keys.Except(onLand.Keys).Select(Planner.Short)) + (config.Fly ? "." : ". Flying is turned off in the settings, and the routes under water need it."));

        Dictionary<string, int> Left() => this.StillLeft(goals);
    }

    /// <summary>Goes around the chosen route. Only ends without an exception when the goal the player set is reached.</summary>
    public async Task FarmExp(CancellationToken token)
    {
        var route = Farming.Chosen(config.Farm);
        var end = config.Farm.End;
        var limit = Farming.Limit(config.Farm);
        tracker.ReadNow();
        var first = tracker.Snapshot!;
        if (Farming.Lacks(route, first, tracker.Data) is { } lacks)
            throw new JobException($"This route is not open yet. {lacks}.");
        if (route.NeedsFlying && !config.Fly)
            throw new JobException("Flying is turned off in the settings.");

        var startExp = Farming.TotalExp(first, tracker.Data);
        var start = Environment.TickCount64;
        var gathered = 0;
        var exp = 0;
        try
        {
            await this.GoAround(route, true, IsOver, Progress, () => gathered++, token);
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
            // Nothing is known any more once the character has logged out. Then what was seen last is told.
            if (tracker.Snapshot is { } now)
                exp = Farming.TotalExp(now, tracker.Data) - startExp;
            var hours = Passed().TotalHours;
            var text = $"{gathered} spots, {exp:N0} EXP in {hours * 60:0} min";
            if (hours > 0.03)
                text += $", about {exp / hours:N0} an hour";
            return limit is { } time && time > Passed() ? $"{text}. {Farming.TimeLeft(time - Passed())}" : text;
        }

        TimeSpan Passed() => TimeSpan.FromMilliseconds(Environment.TickCount64 - start);
    }

    /// <summary>Goes around a route until it is over. Every other end is an exception.</summary>
    /// <param name="sell">Goes to the export shop when an item is full. Otherwise it leaves out the spots that give this item.</param>
    /// <param name="isOver">Asked before every step.</param>
    private async Task GoAround(FarmRoute route, bool sell, Func<bool> isOver, Func<string> progress, Action gathered, CancellationToken token)
    {
        var usable = Farming.Usable(route, tracker.Snapshot!, tracker.Data);
        var stops = route.Stops.Select(s => (Stop: s, Items: usable.Contains(s) ? Farming.ItemsAt(s, tracker.Data).ToList() : [])).ToList();
        var (missedInARow, setbacks) = (0, 0);

        // Right after stopping a run it can go on from the same stop. From anywhere else the way is only safe from its beginning.
        var next = GameActions.Flying ? -1 : stops.FindIndex(s => s.Stop.Node != 0 && Vector3.Distance(s.Stop.Way[^1], GameActions.Position) < 1);
        await this.SetMode(IslandMode.Gather, token);
        while (!isOver())
        {
            if (next < 0)
            {
                runner.Show("Going to the start of the route");
                if (!await mover.GoToBase(token))
                {
                    await this.Setback(++setbacks, "Could not get to your base, where the route starts", token);
                    continue;
                }

                // A way that was made on foot can be too narrow for a mount.
                if (route is { Ride: false, Fly: false })
                    await this.GetOffMount(token);
                if (!await mover.FollowWay(route.StartWay, route.Ride, route.Fly, token))
                {
                    if (route.Fly && !GameActions.Flying && Vector3.Distance(GameActions.Position, route.StartWay[0]) < 20)
                        await this.Setback(++setbacks, "Your character could not take off. If this happens again, pick a mount that can fly in the settings", token);
                    else
                        await this.Setback(++setbacks, $"Got stuck at {Here()}, on the way to the route", token);
                    continue;
                }

                await this.GetOffMount(token);
                await this.SetMode(IslandMode.Gather, token);
                next = 0;
            }

            var (stop, items) = stops[next];
            if (items.Any(IsFull))
            {
                if (sell)
                {
                    next = -1; // the shop is at the base
                    var goods = this.WhatToSell([.. stops.SelectMany(s => s.Items).Select(i => i.Name).Distinct()]);
                    try
                    {
                        await this.Sell(goods, FarmRoute.ShopWay, token);
                    }
                    catch (Exception ex) when (ex is (JobException or TimeoutException) and not LeftIslandException)
                    {
                        await this.Setback(++setbacks, $"Could not sell. {ex.Message.TrimEnd('.')}", token);
                    }

                    continue;
                }

                if (stops.Count(s => s.Items.Count > 0 && !s.Items.Any(IsFull)) < Farming.FewestSpots)
                    throw new JobException($"Your pouch is full of {string.Join(", ", stops.SelectMany(s => s.Items).Where(IsFull).Select(i => Planner.Short(i.Name)).Distinct())}, so this route has too few spots left.");
                items = [];
            }

            runner.Show(progress());
            if (!await mover.FollowWay(stop.Way, stop.Ride, stop.Fly, token))
            {
                next = -1;
                await this.Setback(++setbacks, $"Got stuck at {Here()}, on the way to {(stop.Node == 0 ? "the next round" : stop.Type)}", token);
                continue;
            }

            // The next stop is on the ground again.
            if (stop.Fly)
                await this.GetOffMount(token);
            next = (next + 1) % stops.Count;
            if (items.Count == 0)
                continue;

            var result = await this.GatherHere(stop.Node, [.. items.Select(i => i.Id)], 6, token);
            this.Note(stop.Node, result);
            if (result == NodeResult.Gathered)
            {
                gathered();
                (missedInARow, setbacks) = (0, 0);
            }
            else if (++missedInARow >= usable.Count * 2)
            {
                // One round without anything is normal after an unfinished one: a spot comes back only after ten others.
                throw new JobException("Two rounds without anything to gather. The spots come back after you gather ten others somewhere else.");
            }
            else if (result == NodeResult.Failed)
            {
                runner.Say($"{stop.Type} did not react, so it goes on.");
            }
        }

        await this.GetOffMount(token);

        static bool IsFull(ItemInfo item) => GameActions.Count(item.Id) >= StackSize;

        static string Here() => FormattableString.Invariant($"{GameActions.Position.X:0.0}, {GameActions.Position.Y:0.0}, {GameActions.Position.Z:0.0}");
    }

    /// <summary>One problem does not end a long run: it starts again from the base. Only several in a row without gathering anything do.</summary>
    private async Task Setback(int inARow, string problem, CancellationToken token)
    {
        if (inARow >= MostSetbacks)
            throw new JobException($"{problem}. That was the {MostSetbacks}th problem in a row, so this route ended.");
        runner.Say($"{problem}. Starting the route again from your base.");
        await CloseWindows(token);
        await Runner.Wait(1000 * inARow, token);
    }

    /// <summary>Gathers from exactly where the character stands.</summary>
    private async Task<NodeResult> GatherHere(uint node, uint[] drops, int clicks, CancellationToken token)
    {
        // After a flight the place can still be loading.
        await Runner.Until(() => GameActions.FindNode(node) != null, 1000, token);
        for (var click = 0; click < clicks; click++)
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

        // If this fails, the route finds its own way to the base.
        await mover.FollowWay([.. Enumerable.Reverse(shopWay)], false, false, token);
    }
}
