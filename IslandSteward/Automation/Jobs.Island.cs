using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Objects.Types;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Planning;
using Lumina.Excel.Sheets;

namespace IslandSteward.Automation;

/// <summary>Cropland, animals and buildings. The window values come from a recording of the player doing it by hand (2026-12-26).</summary>
public sealed partial class Jobs
{
    private const uint ProduceProducer = 1043465, Sweetfeed = 37612, Apple = 37552;
    private const int SweetfeedRecipe = 61, ApplesPerCraft = 3, SeedPrice = 2, FullWater = 3, Blossom = 3;

    /// <summary>Everything the plugin can do on the island, one after the other. A part that fails does not stop the rest.</summary>
    public async Task Everything(CancellationToken token)
    {
        var failed = new List<string>();
        foreach (var (name, job) in new (string, Func<CancellationToken, Task>)[]
        {
            ("Collect leavings", this.CollectLeavings), ("Feed animals", this.FeedAnimals), ("Tend crops", this.TendCrops),
            ("Finish and upgrade buildings", this.Build), ("Send granaries", this.Granaries), ("Gather what is missing", this.GatherMissing),
            ("Fill the agenda", this.FillAgenda),
        })
        {
            try
            {
                runner.Say(name);
                await job(token);
            }
            catch (JobException ex)
            {
                failed.Add(name);
                runner.Say($"{name}: {ex.Message}");
                await Runner.Wait(500, token); // Ends the whole job if the player left the island.
            }

            await CloseWindows(token);
            tracker.ReadNow();
        }

        if (failed.Count > 0)
            throw new JobException("Not everything worked: " + string.Join(", ", failed) + ". The reasons are in the log.");
    }

    /// <summary>Gathers what the agenda and the next buildings lack.</summary>
    public async Task GatherMissing(CancellationToken token)
    {
        var targets = MissingToGather(tracker.Agenda);
        if (targets.Count == 0)
        {
            runner.Say("Nothing that can be gathered is missing.");
            return;
        }

        await this.Gather(targets, token);
    }

    public static Dictionary<string, int> MissingToGather(AgendaPlan? plan) =>
        plan?.Needs.Where(n => n is { Source: SourceKind.Gather, Reachable: true, Missing: > 0 }).ToDictionary(n => n.Item, n => Math.Min(n.Need, StackSize)) ?? [];

    /// <summary>Harvests, sows and waters, in that order.</summary>
    public async Task TendCrops(CancellationToken token)
    {
        if (GameActions.Plots().Length == 0)
        {
            await this.GoToNpc(ProduceProducer, token);
            if (!await Runner.Until(() => GameActions.Plots().Length > 0, 5000, token))
                throw new JobException("The game has not loaded the cropland.");
        }

        await this.Harvest(token);

        // The plan was made before the harvest, so ask for one that knows the empty plots.
        tracker.ReadNow();
        if (GameActions.Plots().Any(p => p.Seed == 0))
        {
            runner.Show("Choosing what to plant");
            var plan = await tracker.PlanAgendaNow().WaitAsync(token);
            await Runner.Wait(1, token);
            await this.Sow(plan?.Plant ?? [], token);
        }

        await this.Water(token);
    }

    /// <summary>Feeds every animal that would starve soon or could be in a better mood. Makes Sweetfeed if there is not enough.</summary>
    public async Task FeedAnimals(CancellationToken token)
    {
        var hungry = GameActions.Animals().Where(a => FeedingRules.ShouldFeed(a.Food, a.Mood, a.Cared)).Select(a => a.Entity).ToList();
        if (hungry.Count == 0)
        {
            runner.Say("No animal needs food now.");
            return;
        }

        var lacking = hungry.Count - GameActions.Count(Sweetfeed);
        if (lacking > 0)
            await this.CraftSweetfeed((lacking + 2) / 3, token);
        if (GameActions.Count(Sweetfeed) == 0)
            throw new JobException("There is no Sweetfeed, and no apples to make it. Gather Island Apples first.");

        await this.SetMode(IslandMode.Feed, token);
        await this.PickItem(Sweetfeed, token);
        var fed = 0;
        foreach (var id in hungry)
        {
            if (GameActions.Count(Sweetfeed) == 0)
                break;
            var before = GameActions.Animals().First(a => a.Entity == id).Food;
            if (await this.UseOnAnimal(id, "Feeding", () => GameActions.Animals().Any(a => a.Entity == id && a.Food > before), token))
                fed++;
        }

        runner.Say($"Fed {fed} of {hungry.Count} animals.");
        if (fed < hungry.Count)
            throw new JobException("Some animals are still hungry.");
    }

    /// <summary>Clicks the sign of everything whose construction is over, then starts every workshop, granary and cabin upgrade whose materials are there.</summary>
    public async Task Build(CancellationToken token)
    {
        tracker.ReadNow();
        var failed = false;
        var worked = 0;
        foreach (var goal in tracker.Plan!.Goals.Where(g => g.Status == GoalStatus.Confirm).ToList())
            await Try(goal, this.Finish);

        // Finishing something can make more upgrades possible.
        tracker.ReadNow();
        foreach (var goal in tracker.Plan!.Goals.Where(g => g.Upgrade != null && g.Status == GoalStatus.Ready).ToList())
            await Try(goal, this.Upgrade);

        if (failed)
            throw new JobException("Something could not be finished or upgraded. The reason is in the log.");
        if (worked == 0)
            runner.Say("No building can be finished or upgraded now.");

        async Task Try(Goal goal, Func<Goal, CancellationToken, Task> step)
        {
            try
            {
                await step(goal, token);
                worked++;
            }
            catch (JobException ex)
            {
                failed = true;
                runner.Say($"{goal.Name}: {ex.Message}");
                await Runner.Wait(500, token);
            }
        }
    }

    /// <summary>Closes the windows the jobs open. The character cannot walk while one of them is open.</summary>
    private static async Task CloseWindows(CancellationToken token)
    {
        var talking = GameActions.Callback("MJICraftSchedule", true, 1) | GameActions.Callback("MJIGatheringHouse", true, -1);
        GameActions.Callback("MJIRecipeNoteBook", true, 1);

        // The Taskmaster shows its menu again after the agenda is closed.
        if (talking)
            await Runner.Until(() => GameActions.IsWindowReady("SelectString"), 2500, token);
        if (GameActions.IsWindowReady("SelectString"))
        {
            await Runner.Wait(300, token);
            GameActions.Callback("SelectString", true, -1);
        }

        await Runner.Until(() => !GameActions.Busy, 5000, token);
    }

    private async Task Harvest(CancellationToken token)
    {
        // Growth 1 to 3 are sprout, seedling and blossom. It is not proven yet whether 3 or 4 is the ripe one, so 3 is tried once.
        var ripe = GameActions.Plots().Where(p => p.Seed != 0 && !p.Cared && p.Growth >= Blossom).OrderByDescending(p => p.Growth).ToList();
        if (ripe.Count == 0)
            return;

        await this.SetMode(IslandMode.Gather, token);
        var harvested = 0;
        var blossomIsRipe = true;
        foreach (var plot in ripe)
        {
            if (plot.Growth == Blossom && !blossomIsRipe)
                continue;
            if (await this.UseOnPlot(plot, "Harvesting", () => GameActions.Plots()[plot.Slot].Seed == 0, token))
                harvested++;
            else if (plot.Growth == Blossom)
                blossomIsRipe = false;
            else
                runner.Say($"Could not harvest plot {plot.Slot + 1}.");
        }

        runner.Say(harvested > 0 ? $"Harvested {harvested} plots." : "Nothing was ripe yet.");
    }

    private async Task Sow(IReadOnlyList<PlantChoice> choices, CancellationToken token)
    {
        var sown = 0;
        var sownNow = new Dictionary<int, int>(); // per crop, kept while gathering seeds in between
        choices = [.. choices.GroupBy(c => c.Crop.Row).Select(g => g.First() with { Plots = g.Sum(c => c.Plots) })];
        var toBuy = choices.Where(c => c.Crop.Bought).Select(c => (c.Crop, Count: c.Plots - GameActions.Count(c.Crop.SeedId))).Where(c => c.Count > 0).ToList();
        if (toBuy.Count > 0)
        {
            try
            {
                await this.BuySeeds(toBuy, token);
            }
            catch (JobException ex)
            {
                // The seeds that are there can still be sown.
                runner.Say(ex.Message);
                await CloseWindows(token);
            }
        }

        for (var round = 0; round < 2; round++)
        {
            var toGather = new Dictionary<string, int>();
            foreach (var choice in choices)
            {
                var left = choice.Plots - sownNow.GetValueOrDefault(choice.Crop.Row);
                var seeds = GameActions.Count(choice.Crop.SeedId);
                if (left > seeds && !choice.Crop.Bought)
                    toGather[choice.Crop.Seed] = left - seeds; // what is there is sown first

                var count = Math.Min(left, seeds);
                if (count <= 0)
                    continue;
                await this.SetMode(IslandMode.Sow, token);
                await this.PickItem(choice.Crop.SeedId, token);
                foreach (var plot in GameActions.Plots().Where(p => p.Seed == 0).Take(count))
                {
                    if (!await this.UseOnPlot(plot, "Sowing", () => GameActions.Plots()[plot.Slot].Seed != 0, token))
                        throw new JobException($"Could not sow in plot {plot.Slot + 1}.");
                    sownNow[choice.Crop.Row] = sownNow.GetValueOrDefault(choice.Crop.Row) + 1;
                    sown++;
                }
            }

            if (round == 1 || toGather.Count == 0)
                break;
            runner.Say("Gathering seeds: " + string.Join(", ", toGather.Keys.Select(Planner.Short)));
            await this.Gather(toGather, token);
        }

        runner.Say($"Sowed {sown} plots.");
    }

    private async Task Water(CancellationToken token)
    {
        var dry = GameActions.Plots().Where(p => p.Seed != 0 && !p.Cared && p.Water < FullWater).ToList();
        if (dry.Count == 0)
            return;

        await this.SetMode(IslandMode.Water, token);
        var watered = 0;
        foreach (var plot in dry)
        {
            if (await this.UseOnPlot(plot, "Watering", () => GameActions.Plots()[plot.Slot].Water > plot.Water, token))
                watered++;
        }

        runner.Say($"Watered {watered} of {dry.Count} plots.");
        if (watered == 0)
            throw new JobException("Watering did not work. Please water one plot by hand with Record on.");
    }

    private async Task<bool> UseOnPlot(GameActions.Plot plot, string what, Func<bool> done, CancellationToken token)
    {
        if (GameActions.FindNode(plot.LayoutId) == null)
        {
            await this.GoToNpc(ProduceProducer, token);
            if (!await Runner.Until(() => GameActions.FindNode(plot.LayoutId) != null, 5000, token))
                throw new JobException("Could not find the cropland plots.");
        }

        runner.Show($"{what}, plot {plot.Slot + 1}");
        return await this.Use(() => GameActions.FindNode(plot.LayoutId), done, token);
    }

    private async Task<bool> UseOnAnimal(uint id, string what, Func<bool> done, CancellationToken token)
    {
        IGameObject? Find() => Plugin.ObjectTable.FirstOrDefault(o => o.EntityId == id);
        if (Find() == null)
        {
            await this.GoToNpc(CreatureComforter, token);
            await Runner.Until(() => Find() != null, 5000, token);
        }

        if (Find() is not { } animal)
        {
            runner.Say("Could not find one of your animals.");
            return false;
        }

        var name = animal.Name.ToString();
        runner.Show($"{what} {name}");
        if (await this.Use(Find, done, token))
            return true;
        runner.Say($"{what} {name} did not work.");
        return false;
    }

    /// <summary>Walks to something, uses the current mode on it, and waits for the effect. Animals walk around, so it looks again each time.</summary>
    private async Task<bool> Use(Func<IGameObject?> find, Func<bool> done, CancellationToken token)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (find() is not { } target)
                return false;
            await mover.GoTo(target.Position, attempt == 0 ? 2.5f : 1.5f, false, token);
            await this.GetOffMount(token);
            await Runner.Until(() => !GameActions.Busy, 5000, token);
            if (find() is not { } now)
                return done();
            GameActions.Interact(now);
            if (await Runner.Until(done, 5000, token))
            {
                await Runner.Until(() => !GameActions.Busy, 3000, token);
                return true;
            }
        }

        return false;
    }

    private async Task SetMode(IslandMode mode, CancellationToken token)
    {
        var icon = GameActions.IconOf(mode);
        for (var attempt = 0; attempt < 8 && GameActions.Mode != (uint)mode; attempt++)
        {
            await Runner.Until(() => !GameActions.Busy, 5000, token);
            if (attempt == 5)
                await this.GetOffMount(token);
            if (GameActions.FindInMenu(m => m.Icon == icon) is { } index)
                GameActions.Callback("ContextIconMenu", true, 0, index, icon, 0u, null);
            else if (GameActions.IsWindowReady("ContextIconMenu"))
                GameActions.Callback("ContextIconMenu", true, -1);
            else
                GameActions.Callback("MJIHud", true, 11, null);
            await Runner.Until(() => GameActions.Mode == (uint)mode, 600, token);
        }

        if (GameActions.Mode != (uint)mode)
            throw new JobException($"Could not switch to {mode} mode.");
    }

    /// <summary>Chooses the seed or feed for the current mode.</summary>
    private async Task PickItem(uint item, CancellationToken token)
    {
        for (var attempt = 0; attempt < 8 && GameActions.ModeItem != item; attempt++)
        {
            await Runner.Until(() => !GameActions.Busy, 5000, token);
            if (GameActions.FindInMenu(m => m.Item == item) is { } index)
                GameActions.Callback("ContextIconMenu", true, 0, index, GameActions.Menu()[index].Icon, 0u, null);
            else if (GameActions.IsWindowReady("ContextIconMenu"))
                GameActions.Callback("ContextIconMenu", true, -1);
            else
                GameActions.Callback("MJIHud", true, 12);
            await Runner.Until(() => GameActions.ModeItem == item, 600, token);
        }

        if (GameActions.ModeItem != item)
            throw new JobException("Could not choose the seed or feed in the island menu.");
    }

    private async Task CraftSweetfeed(int crafts, CancellationToken token)
    {
        crafts = Math.Min(crafts, GameActions.Count(Apple) / ApplesPerCraft);
        if (crafts <= 0)
            return;

        const string window = "MJIRecipeNoteBook";
        runner.Show("Making Sweetfeed");
        await this.GetOffMount(token);
        await Runner.Until(() => !GameActions.Busy, 5000, token);
        if (!GameActions.IsWindowReady(window))
            GameActions.Callback("MJIHud", true, 15);
        if (!await Runner.Until(() => GameActions.IsWindowReady(window), 4000, token))
            throw new JobException("The Sanctuary Crafting Log did not open.");
        await Runner.Wait(400, token);

        // Tab 1 is feed. Value 283 is the selected recipe, 284 how many.
        GameActions.Callback(window, true, 11, 1u);
        if (!await Runner.Until(() => GameActions.WindowNumber(window, 283) == SweetfeedRecipe && GameActions.WindowNumber(window, 284) == 1, 3000, token))
            throw new JobException("Sweetfeed is not selected in the crafting log, so nothing was made.");

        for (var i = 0; i < crafts; i++)
        {
            var before = GameActions.Count(Sweetfeed);
            GameActions.Callback(window, true, 14, 1u);
            if (!await Runner.Until(() => GameActions.Count(Sweetfeed) > before, 10000, token))
                throw new JobException("Sweetfeed could not be made.");
            await Runner.Until(() => !GameActions.Busy && GameActions.IsWindowReady(window), 4000, token);
            await Runner.Wait(500, token);
        }

        runner.Say($"Made {crafts * 3} Sweetfeed.");
        GameActions.Callback(window, true, 1);
        await Runner.Until(() => !GameActions.IsWindowReady(window), 3000, token);
    }

    private async Task Upgrade(Goal goal, CancellationToken token)
    {
        var (kind, slot, level) = goal.Upgrade!;
        runner.Show(goal.Name);
        await this.ClickLogboard(goal, token);
        if (!await Runner.Until(() => GameActions.IsWindowReady("SelectString"), 6000, token))
            throw new JobException("Its logboard did not open.");

        // With an upgrade there are four lines, and the first is "Renovate facility." Without one that line is missing.
        await Runner.Wait(300, token);
        if (kind != GoalKind.Cabin && GameActions.MenuLines() < 4)
        {
            GameActions.Callback("SelectString", true, -1);
            throw new JobException("The logboard does not offer an upgrade.");
        }

        GameActions.Callback("SelectString", true, 0);
        if (!await Runner.Until(() => GameActions.IsWindowReady("MJIBuilding"), 6000, token))
            throw new JobException("The construction window did not open. Please close what is open and upgrade it by hand.");
        await Runner.Wait(500, token);

        // The window must ask for exactly the materials of this level, or it is not the right upgrade.
        var materials = goal.Materials.Select(m => (tracker.Data.Item(m.Key).Id, m.Value)).ToList();
        if (materials.Count == 0 || !GameActions.WindowAsksFor("MJIBuilding", materials))
        {
            GameActions.Callback("MJIBuilding", true, -1);
            throw new JobException("The construction window asks for other materials than expected, so nothing was started.");
        }

        GameActions.Callback("MJIBuilding", true, 3, null);
        var started = await Runner.Until(
            () =>
            {
                tracker.ReadNow();
                return kind == GoalKind.Cabin ? tracker.Snapshot!.Cabin >= level : this.Building(kind, slot) is var b && b.Level >= level;
            },
            10000, token);
        if (!started)
            throw new JobException("The game did not start the upgrade.");
        runner.Say($"Started: {goal.Name}.");
        await Runner.Until(() => !GameActions.Busy, 8000, token);
    }

    private async Task ClickLogboard(Goal goal, CancellationToken token)
    {
        if (goal.Logboard is not { } board)
            throw new JobException("Its logboard is not known.");
        await this.GoToNpc(board, token);
        await this.GetOffMount(token);
        if (!await Runner.Until(() => GameActions.FindNpc(board) != null && !GameActions.Busy, 5000, token))
            throw new JobException("Its logboard was not found.");
        GameActions.Interact(GameActions.FindNpc(board)!);
    }

    /// <summary>One click on the sign finishes a construction whose time is over.</summary>
    private async Task Finish(Goal goal, CancellationToken token)
    {
        runner.Show($"Finishing {goal.Name}");
        await this.ClickLogboard(goal, token);
        var finished = await Runner.Until(
            () =>
            {
                tracker.ReadNow();
                return tracker.Plan!.Goals.First(g => g.Name == goal.Name).Status == GoalStatus.Done || GameActions.IsWindowReady("MJIBuildingProgress");
            },
            20000, token);
        if (GameActions.Callback("MJIBuildingProgress", true, 0))
            throw new JobException("The game says it is still being built.");
        if (!finished)
            throw new JobException("Clicking its logboard did not finish it.");
        await Runner.Until(() => !GameActions.Busy, 30000, token);
        runner.Say($"Finished building: {goal.Name}.");
    }

    /// <summary>Buys seeds from the Produce Producer. Counts are how many are still lacking.</summary>
    private async Task BuySeeds(List<(CropInfo Crop, int Count)> seeds, CancellationToken token)
    {
        const string window = "ShopExchangeCurrency";
        const int firstName = 90, firstPrice = 334;
        var cost = seeds.Sum(s => s.Count) * SeedPrice;
        if (GameActions.Count(SeafarerCowrie) < cost)
            throw new JobException($"The seeds cost {cost} seafarer's cowries, and you have fewer.");

        runner.Show("Buying seeds");
        await this.GoToNpc(ProduceProducer, token);
        await this.GetOffMount(token);
        if (!await Runner.Until(() => GameActions.FindNpc(ProduceProducer) != null && !GameActions.Busy, 5000, token))
            throw new JobException("The Produce Producer was not found.");
        GameActions.Interact(GameActions.FindNpc(ProduceProducer)!);
        if (!await Runner.Until(() => GameActions.IsWindowReady("SelectString"), 6000, token))
            throw new JobException("The Produce Producer did not answer.");
        await Runner.Wait(300, token);
        GameActions.Callback("SelectString", true, 1); // "Purchase seeds."
        if (!await Runner.Until(() => GameActions.IsWindowReady(window), 6000, token))
            throw new JobException("The seed shop did not open. Please close what is open.");
        await Runner.Wait(500, token);

        try
        {
            foreach (var (crop, count) in seeds)
            {
                var name = Plugin.DataManager.GetExcelSheet<Item>().GetRow(crop.SeedId).Name.ExtractText();
                var index = Enumerable.Range(0, Math.Max(0, GameActions.WindowNumber(window, 4))).FirstOrDefault(i => GameActions.WindowText(window, firstName + i) == name, -1);
                if (index < 0)
                    throw new JobException($"The shop does not sell {name}.");
                if (GameActions.WindowText(window, firstPrice + index) != SeedPrice.ToString())
                    throw new JobException($"{name} does not cost {SeedPrice} cowries, so nothing was bought.");

                var before = GameActions.Count(crop.SeedId);
                GameActions.Callback(window, true, 0, index, count, null);
                if (!await Runner.Until(() => GameActions.IsWindowReady("SelectYesno"), 4000, token))
                    throw new JobException($"The shop did not ask to confirm {name}.");
                await Runner.Wait(300, token);
                GameActions.Callback("SelectYesno", true, 0);
                if (!await Runner.Until(() => GameActions.Count(crop.SeedId) >= before + count, 6000, token))
                    throw new JobException($"{name} could not be bought.");
                runner.Say($"Bought {count} {Planner.Short(crop.Seed)}.");
                await Runner.Wait(600, token);
            }
        }
        finally
        {
            GameActions.Callback(window, true, -1);
        }

        await Runner.Until(() => !GameActions.Busy, 5000, token);
    }

    private BuildingState Building(GoalKind kind, int slot) => (kind == GoalKind.Workshop ? tracker.Snapshot!.Workshops : tracker.Snapshot!.Granaries)[slot];
}
