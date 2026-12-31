using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game;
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
    /// <summary>The gate of the pasture, given by the user as map coordinates 12.5, 26.8.</summary>
    private static readonly Vector3 PastureGate = new(-272.1f, 55.2f, 129.3f);

    /// <summary>In front of the Creature Comforter, a few steps from the gate.</summary>
    private static readonly Vector3 PastureYard = new(-268.2f, 55.2f, 136.5f);

    /// <summary>From here every animal is close enough to be seen.</summary>
    private static readonly Vector3 PastureMiddle = new(-335, 49.5f, 145);

    private const int SweetfeedRecipe = 61, ApplesPerCraft = 3, SeedPrice = Chores.SeedPrice, FullWater = Chores.FullWater;

    /// <summary>
    /// Everything the plugin can do on the island. It first decides what the workshops will make. The recipes of those crafts then say
    /// what to plant, send for and gather, and at the end the same crafts go into the agenda.
    /// </summary>
    public async Task Everything(CancellationToken token)
    {
        var agendaRead = false;
        try
        {
            await this.RunAll(token,
                ("Choose the crafts", Choose), ("Collect leavings", this.CollectLeavings), ("Feed animals", this.FeedAnimals), ("Tend crops", this.TendCrops),
                ("Send granaries", this.Granaries), ("Gather what is missing", this.GatherMissing), ("Finish and upgrade buildings", this.Build),
                ("Fill the agenda", Fill));
        }
        finally
        {
            this.chosen = null;
        }

        async Task Choose(CancellationToken cancel)
        {
            JobException? problem = null;
            try
            {
                await this.ReadAgenda(cancel);
                agendaRead = true;
            }
            catch (JobException ex) when (ex is not LeftIslandException)
            {
                problem = ex;
            }

            this.chosen = await this.ChooseBest(cancel);
            runner.Say($"Crafts chosen for about {this.chosen.ThisWeek + this.chosen.NextWeek:N0} cowries this week and next.");
            foreach (var line in Chores.ToDo(this.chosen))
                runner.Say(line);
            if (problem != null)
                throw new JobException("The agenda could not be read, so the crafts were chosen without it. " + problem.Message);
        }

        async Task Fill(CancellationToken cancel)
        {
            // Without having read it, crafts could land on days that are already full.
            if (!agendaRead)
                await this.ReadAgenda(cancel);
            else
                await this.OpenAgenda(cancel);
            await this.Schedule(this.chosen ?? await this.ChooseBest(cancel), cancel);
        }
    }

    public Task TendAnimals(CancellationToken token) => this.RunAll(token, ("Collect leavings", this.CollectLeavings), ("Feed animals", this.FeedAnimals));

    /// <summary>A part that fails does not stop the rest.</summary>
    private async Task RunAll(CancellationToken token, params (string Name, Func<CancellationToken, Task> Job)[] jobs)
    {
        var failed = new List<string>();
        runner.PlanSteps(jobs.Select(j => j.Name));
        for (var i = 0; i < jobs.Length; i++)
        {
            var (name, job) = jobs[i];
            try
            {
                runner.BeginStep(i, jobs.Length, name);
                await job(token);
                runner.EndStep();
            }
            catch (JobException ex) when (ex is not LeftIslandException)
            {
                failed.Add($"{name}: {ex.Message}");
                runner.FailStep(name, ex.Message);
                await Runner.Wait(500, token);
            }

            await CloseWindows(token);
            tracker.ReadNow();
        }

        if (failed.Count > 0)
            throw new JobException(string.Join("\n", failed));
    }

    /// <summary>Gathers what the agenda and the next buildings lack.</summary>
    public async Task GatherMissing(CancellationToken token)
    {
        var targets = Chores.MissingToGather(this.CurrentPlan);
        if (targets.Count == 0)
        {
            runner.Nothing("Nothing that can be gathered is missing.");
            return;
        }

        await this.Gather(targets, token);
    }

    /// <summary>Harvests, replaces what the crafts do not need if the player wants that, sows and waters, in that order.</summary>
    public Task TendCrops(CancellationToken token) => this.TendCrops(config.FixCrops, false, token);

    /// <summary>The same, but always replaces what the crafts do not need, and tells if there is nothing to replace.</summary>
    public Task FixCrops(CancellationToken token) => this.TendCrops(true, true, token);

    private async Task TendCrops(bool replace, bool tell, CancellationToken token)
    {
        if (GameActions.Plots().Length == 0)
        {
            await this.GoToNpc(ProduceProducer, token);
            if (!await Runner.Until(() => GameActions.Plots().Length > 0, 5000, token))
                throw new JobException("The game has not loaded the cropland.");
        }

        var before = GameActions.Plots();
        var problem = await this.Harvest(token);

        // The plan was made before the harvest, so ask for one that knows the empty plots.
        tracker.ReadNow();
        if (this.chosen == null && (tell || GameActions.Plots().Any(p => p.Seed == 0) || this.CurrentPlan is null or { Fixes.Count: > 0 }))
        {
            runner.Show("Choosing what to plant");
            await tracker.PlanAgendaNow().WaitAsync(token);
            await Runner.Wait(1, token);
        }

        if (replace)
        {
            problem = Join(problem, await this.ReplacePlants(tell, token));
            tracker.ReadNow();
        }

        if (GameActions.Plots().Any(p => p.Seed == 0))
        {
            problem = Join(problem, await this.Sow(this.CurrentPlan?.Plant ?? [], token));

            // Without new seeds, because of the price or because the shop did not open, the seeds at hand are still better than an empty plot.
            tracker.ReadNow();
            if (GameActions.Plots().Any(p => p.Seed == 0) && this.PlanWithoutBuying?.Plant.Where(p => !p.ForAgenda).ToList() is { Count: > 0 } atHand)
                problem = Join(problem, await this.Sow(atHand, token));
        }

        await this.Water(token);
        if (problem != null)
            throw new JobException(problem);
        tracker.ReadNow();
        if (Chores.CropsWait(tracker.Snapshot!, DateTime.UtcNow) is not { } wait)
            return;
        if (GameActions.Plots().SequenceEqual(before))
            runner.Nothing(wait);
        else
            runner.Say(wait);

        static string? Join(string? a, string? b) => a == null ? b : b == null || a == b ? a : a + "\n" + b;
    }

    /// <summary>
    /// Digs up what the planner says nothing needs, and sows there what a scheduled craft would lack. The seeds are fetched first,
    /// so no plot is emptied for nothing. Returns what went wrong, so that sowing and watering still happen.
    /// </summary>
    private async Task<string?> ReplacePlants(bool tell, CancellationToken token)
    {
        var fixes = this.CurrentPlan?.Fixes ?? [];
        if (fixes.Count == 0)
        {
            if (tell)
                runner.Say("No plant has to be replaced for the crafts in your agenda.");
            return null;
        }

        var lines = fixes.GroupBy(f => (f.Old, f.New)).Select(g => ($"{(g.Count() == 1 ? "1 plot" : $"{g.Count()} plots")} of {Planner.Short(g.Key.Old.Crop)}: {Planner.Short(g.Key.New.Crop)} instead, for the craft of {g.Min(f => f.Saves).ToLocalTime().ToString("ddd d MMM, HH:mm", System.Globalization.CultureInfo.InvariantCulture)}", 0)).ToList();
        if (!await this.MaySpend(new(SpendKind.Plants, "Replace plants?", lines, 0), token))
        {
            runner.Say("You chose to keep the plants.");
            return null;
        }

        var wanted = fixes.GroupBy(f => f.New).Select(g => new PlantChoice(g.Key, g.Count(), true)).ToList();
        var problem = await this.BuyMissingSeeds(wanted, token);
        var toGather = wanted.Where(w => !w.Crop.Bought && GameActions.Count(w.Crop.SeedId) < w.Plots).ToDictionary(w => w.Crop.Seed, w => w.Plots);
        if (toGather.Count > 0)
        {
            runner.Say("Gathering seeds: " + string.Join(", ", toGather.Keys.Select(Planner.Short)));
            await this.Gather(toGather, token);
        }

        var removed = new List<CropFix>();
        await this.SetMode(IslandMode.Cull, token);
        foreach (var fix in fixes)
        {
            if (GameActions.Count(fix.New.SeedId) <= removed.Count(f => f.New == fix.New))
            {
                runner.Say($"Plot {fix.Plot + 1} stays as it is, because there is no seed for {Planner.Short(fix.New.Crop)}.");
                continue;
            }

            // Only if the same plant is still there, and it has not become ripe in the meantime.
            var plot = GameActions.Plots()[fix.Plot];
            if (plot.Seed != fix.Old.Row || plot.Growth >= CropClock.Ripe)
                continue;
            if (!await this.RemovePlant(plot, token))
            {
                problem = $"Could not remove the plant in plot {fix.Plot + 1}.";
                break;
            }

            removed.Add(fix);
            runner.Say($"Removed {Planner.Short(fix.Old.Crop)} from plot {fix.Plot + 1}.");
        }

        return removed.Count == 0 ? problem
            : await this.Sow([.. removed.GroupBy(f => f.New).Select(g => new PlantChoice(g.Key, g.Count(), true))], token) ?? problem;
    }

    private async Task<bool> RemovePlant(GameActions.Plot plot, CancellationToken token)
    {
        if (GameActions.IsWindowReady("SelectYesno"))
            throw new JobException("The game is asking you something. Please answer it first.");
        var answerAt = long.MaxValue;
        return await this.UseOnPlot(
            plot, "Removing the plant",
            () =>
            {
                if (!GameActions.AsksToRemovePlant)
                    answerAt = long.MaxValue;
                else if (answerAt == long.MaxValue)
                    answerAt = Environment.TickCount64 + 300;
                else if (Environment.TickCount64 >= answerAt && GameActions.Callback("SelectYesno", true, 0))
                    answerAt = Environment.TickCount64 + 1500;
                return GameActions.Plots()[plot.Slot].Seed == 0;
            },
            token);
    }

    /// <summary>Feeds every animal that would starve soon or could be in a better mood. Makes Sweetfeed if there is not enough.</summary>
    public async Task FeedAnimals(CancellationToken token)
    {
        var meals = FeedingRules.Meals(GameActions.Animals(), a => (a.Food, a.Mood, a.Cared), GameActions.Count);
        var fedBefore = FeedingRules.AlreadyFed(GameActions.Animals().Where(a => !a.Cared).Select(a => a.Food));
        if (meals.Count == 0)
        {
            runner.Nothing("No animal needs food now." + (fedBefore == null ? string.Empty : " " + fedBefore));
            return;
        }

        if (fedBefore != null)
            runner.Say(fedBefore);

        var sweet = meals.Count(m => m.Feed.Id == Sweetfeed);
        var lacking = sweet - GameActions.Count(Sweetfeed);
        if (lacking > 0)
            await this.CraftSweetfeed((lacking + 2) / 3, token);
        if (sweet == meals.Count && GameActions.Count(Sweetfeed) == 0)
            throw new JobException("There is no Sweetfeed, and no apples to make it. Gather Island Apples first.");

        await this.SetMode(IslandMode.Feed, token);
        var (fed, refused) = (0, 0);
        foreach (var kind in meals.GroupBy(m => m.Feed).Where(k => GameActions.Count(k.Key.Id) > 0))
        {
            await this.PickItem(kind.Key.Id, token);
            var (worked, full) = await this.VisitAnimals(kind.Select(m => m.Animal.Entity), $"Giving {kind.Key.Name} to", id => Food(id) > FeedingRules.Full - 2,
                () => GameActions.Count(kind.Key.Id) > 0, token, id => FeedingRules.MayHaveEaten(Food(id)));
            fed += worked;
            refused += full;
        }

        if (refused > 0)
            runner.Say(refused == 1 ? "1 more had already eaten, so the game did not let it eat again yet." : $"{refused} more had already eaten, so the game did not let them eat again yet.");
        var expected = meals.Count - refused;
        if (expected > 0)
            runner.Say($"Fed {fed} of {expected} hungry animals.");
        if (fed < expected)
            throw new JobException("Some animals are still hungry.");

        static int Food(uint id) => GameActions.Animals().FirstOrDefault(a => a.Entity == id).Food;
    }

    /// <summary>Clicks the sign of everything whose construction is over, then starts every workshop, granary and cabin upgrade whose materials are there.</summary>
    public async Task Build(CancellationToken token)
    {
        tracker.ReadNow();
        var failed = new List<string>();
        var worked = 0;
        if (config.SkipScenes)
            SceneSkipper.Start();
        try
        {
            foreach (var goal in tracker.Plan!.Goals.Where(g => g.Status == GoalStatus.Confirm).ToList())
                await Try(goal, this.Finish);
        }
        finally
        {
            SceneSkipper.Stop();
        }

        // Finishing something can make more upgrades possible.
        tracker.ReadNow();
        foreach (var goal in tracker.Plan!.Goals.Where(g => g.Upgrade != null && g.Status == GoalStatus.Ready).ToList())
            await Try(goal, this.Upgrade);

        if (failed.Count > 0)
            throw new JobException(string.Join("\n", failed));
        if (worked == 0)
            runner.Nothing("No building can be finished or upgraded now.");

        async Task Try(Goal goal, Func<Goal, CancellationToken, Task> step)
        {
            try
            {
                await step(goal, token);
                worked++;
            }
            catch (JobException ex) when (ex is not LeftIslandException)
            {
                failed.Add($"{goal.Name}: {ex.Message}");
                await Runner.Wait(500, token);
                await Runner.Until(() => !GameActions.Busy, 8000, token); // so the next sign can be reached
            }
        }
    }

    /// <summary>Closes the windows the jobs open. The character cannot walk while one of them is open.</summary>
    private static async Task CloseWindows(CancellationToken token)
    {
        var talking = GameActions.Callback("MJICraftSchedule", true, 1) | GameActions.Callback("MJIGatheringHouse", true, -1) | GameActions.Callback(ShopWindow, true, 1);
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

    /// <summary>Harvests every ripe plot and looks again whether one was left. Returns what went wrong, so that sowing and watering still happen.</summary>
    private async Task<string?> Harvest(CancellationToken token)
    {
        tracker.ReadNow();
        var ripe = Ripe();
        if (ripe.Count == 0)
        {
            runner.Say("Nothing is ripe yet.");
            return null;
        }

        await this.SetMode(IslandMode.Gather, token);
        var harvested = 0;
        for (var round = 0; round < 2 && ripe.Count > 0; round++)
        {
            foreach (var plot in ripe)
            {
                if (await this.UseOnPlot(plot, "Harvesting", () => GameActions.Plots()[plot.Slot].Seed == 0, token))
                    harvested++;
                else if (plot.Growth < CropClock.Ripe && harvested == 0)
                    return "The plants should be ripe by now, but the game does not let them be harvested yet. Were they without water for a while?";
            }

            tracker.ReadNow();
            ripe = Ripe();
        }

        if (harvested > 0)
            runner.Say($"Harvested {Plots(harvested)}.");
        return ripe.Count == 0 ? null : "Could not harvest plot " + string.Join(", ", ripe.Select(p => p.Slot + 1)) + ".";

        // The surely ripe ones first.
        List<GameActions.Plot> Ripe() => [.. GameActions.Plots().Where(p => p.Seed != 0 && !p.Cared && p.Slot < tracker.Snapshot!.Crops.Count
            && CropClock.IsRipe(tracker.Snapshot, p.Slot, DateTime.UtcNow)).OrderByDescending(p => p.Growth)];
    }

    /// <summary>Sows what it can. Returns what went wrong with buying seeds, so that watering still happens.</summary>
    private async Task<string?> Sow(IReadOnlyList<PlantChoice> choices, CancellationToken token)
    {
        var sownNow = new Dictionary<int, int>(); // per crop, kept while gathering seeds in between
        var extra = choices.Where(c => !c.ForAgenda).Sum(c => c.Plots);
        if (extra > 0)
            runner.Say($"The crafts of this week and next do not need {Plots(extra)}, so what you will have least of goes there.");
        choices = [.. choices.GroupBy(c => c.Crop.Row).Select(g => g.First() with { Plots = g.Sum(c => c.Plots) })];
        var problem = await this.BuyMissingSeeds(choices, token);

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
                }
            }

            if (round == 1 || toGather.Count == 0)
                break;
            runner.Say("Gathering seeds: " + string.Join(", ", toGather.Keys.Select(Planner.Short)));
            await this.Gather(toGather, token);
        }

        if (sownNow.Count > 0)
            runner.Say($"Sowed {Plots(sownNow.Values.Sum())}: {string.Join(", ", choices.Where(c => sownNow.ContainsKey(c.Crop.Row)).Select(c => $"{sownNow[c.Crop.Row]} {Planner.Short(c.Crop.Crop)}"))}.");
        return problem;
    }

    /// <summary>Returns what went wrong: the seeds that are there can still be sown.</summary>
    private async Task<string?> BuyMissingSeeds(IEnumerable<PlantChoice> choices, CancellationToken token)
    {
        var toBuy = choices.Where(c => c.Crop.Bought).Select(c => (c.Crop, Count: c.Plots - GameActions.Count(c.Crop.SeedId), c.ForAgenda)).Where(c => c.Count > 0).ToList();
        if (toBuy.Count == 0)
            return null;
        try
        {
            await this.BuySeeds(toBuy, token);
            return null;
        }
        catch (JobException ex) when (ex is not LeftIslandException)
        {
            await CloseWindows(token);
            return ex.Message;
        }
    }

    private static string Plots(int count) => count == 1 ? "1 plot" : $"{count} plots";

    private async Task Water(CancellationToken token)
    {
        var dry = GameActions.Plots().Where(p => p.Seed != 0 && !p.Cared && p.Water < FullWater).ToList();
        if (dry.Count == 0)
        {
            runner.Say("No plot needs water now.");
            return;
        }

        await this.SetMode(IslandMode.Water, token);
        var watered = 0;
        foreach (var plot in dry)
        {
            if (await this.UseOnPlot(plot, "Watering", () => GameActions.Plots()[plot.Slot].Water > plot.Water, token))
                watered++;
        }

        runner.Say($"Watered {watered} of {dry.Count} plots.");
        if (watered < dry.Count)
            throw new JobException("Some plots are still dry.");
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
        return await this.Use(() => GameActions.FindNode(plot.LayoutId), done, 2.5f, this.Walk, token) == UseResult.Worked;
    }

    /// <summary>
    /// Uses the current mode on each animal, always the nearest one next. Returns how many worked, and how many the game does not let
    /// you select although nothing is wrong with them, as <paramref name="fine"/> says.
    /// </summary>
    private async Task<(int Worked, int Refused)> VisitAnimals(
        IEnumerable<uint> ids, string what, Func<uint, bool> done, Func<bool> goOn, CancellationToken token, Func<uint, bool>? fine = null)
    {
        var left = ids.ToHashSet();
        var worked = 0;
        var refused = 0;
        var searched = false;
        await this.EnterPasture(token);
        while (left.Count > 0 && goOn())
        {
            // Animals that are far away are not loaded.
            if (Plugin.ObjectTable.Where(o => left.Contains(o.EntityId)).MinBy(o => Vector3.Distance(o.Position, GameActions.Position)) is not { } animal)
            {
                if (searched)
                    break;
                searched = true;
                runner.Show("Looking for your animals");
                await this.GoInPasture(PastureMiddle, 6, token);
                await Runner.Until(() => Plugin.ObjectTable.Any(o => left.Contains(o.EntityId)), 1500, token);
                continue;
            }

            var id = animal.EntityId;
            var name = animal.Name.ToString();
            left.Remove(id);
            runner.Show($"{what} {name}, {left.Count} more after this");
            var result = await this.Use(() => Plugin.ObjectTable.FirstOrDefault(o => o.EntityId == id), () => done(id), 2.5f + animal.HitboxRadius, this.GoInPasture, token);
            if (result == UseResult.Worked)
                worked++;
            else if (result == UseResult.NotSelectable && fine?.Invoke(id) == true)
                refused++;
            else
                runner.Say($"{what} {name} did not work.");
        }

        if (left.Count > 0 && goOn())
            runner.Say($"Could not find {left.Count} of your animals.");
        return (worked, refused);
    }

    private async Task EnterPasture(CancellationToken token)
    {
        if (InPasture(GameActions.Position))
            return;
        runner.Show("Going to the pasture");
        if (!await mover.GoTo(PastureGate, 3, token) && !(await mover.GoTo(PastureYard, 3, token) && await mover.GoStraight(PastureGate, 1.5f, token)))
            throw new JobException("There is no way to the gate of the pasture.");
    }

    /// <summary>Roughly: west of the gate, on the height of the pasture.</summary>
    private static bool InPasture(Vector3 p) => p is { X: > -403 and < -278, Z: > 112 and < 167, Y: > 43 and < 60 };

    private async Task<bool> GoInPasture(Vector3 target, float range, CancellationToken token)
    {
        if (await mover.GoTo(target, range, token, ride: false))
            return true;

        // If the map still shows the pasture as closed: from the gate on it is open ground.
        if (!InPasture(target))
            return false;
        await this.EnterPasture(token);
        await this.GetOffMount(token);
        return await mover.GoStraight(target, range, token);
    }

    private Task<bool> Walk(Vector3 target, float range, CancellationToken token) => mover.GoTo(target, range, token);

    /// <summary>Goes to something, uses the current mode on it, and waits for the effect. Animals walk around, so it looks again each time.</summary>
    private async Task<UseResult> Use(Func<IGameObject?> find, Func<bool> done, float reach, Func<Vector3, float, CancellationToken, Task<bool>> go, CancellationToken token)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (find() is not { } target)
                return done() ? UseResult.Worked : UseResult.Failed;
            await go(target.Position, attempt == 0 ? reach : 1.5f, token);
            await this.GetOffMount(token);
            await StandStill(token);

            // The game can ignore a click, for example just after walking. So click again soon if nothing starts.
            for (var click = 0; click < 3 && !done(); click++)
            {
                await Runner.Until(() => !GameActions.Busy, 5000, token);
                if (find() is not { } now)
                    return done() ? UseResult.Worked : UseResult.Failed;

                // What the current mode cannot be used on cannot be selected either, so more clicks would not help.
                if (!now.IsTargetable)
                {
                    if (!await Runner.Until(() => done() || find() is { IsTargetable: true }, 1000, token))
                        return UseResult.NotSelectable;
                    if (done() || find() is not { } again)
                        break;
                    now = again;
                }

                var before = GameActions.Conditions();
                GameActions.Interact(now);
                if (!await Runner.Until(() => done() || GameActions.Conditions().Except(before).Any(), 900, token))
                    continue;
                if (await Runner.Until(done, 5000, token))
                    break;
            }

            if (!done())
                continue;
            await Runner.Until(() => !GameActions.Busy, 3000, token);
            return UseResult.Worked;
        }

        return UseResult.Failed;
    }

    private enum UseResult { Worked, NotSelectable, Failed }

    private static async Task StandStill(CancellationToken token)
    {
        var last = GameActions.Position;
        await Runner.Until(
            () =>
            {
                var still = Vector3.Distance(last, GameActions.Position) < 0.01f;
                last = GameActions.Position;
                return still;
            },
            600, token);
    }

    private async Task SetMode(IslandMode mode, CancellationToken token)
    {
        var icon = GameActions.IconOf(mode);
        for (var attempt = 0; attempt < 8 && GameActions.Mode != (uint)mode; attempt++)
        {
            await Runner.Until(() => !GameActions.Busy, 5000, token);
            if (attempt == 5)
                await this.GetOffMount(token);
            var index = GameActions.FindInMenu(m => m.Icon == icon);
            if (index is { } line)
                GameActions.Callback("ContextIconMenu", true, 0, line, icon, 0u, null);
            else if (GameActions.IsWindowReady("ContextIconMenu"))
                GameActions.Callback("ContextIconMenu", true, -1);
            else
                GameActions.Callback("MJIHud", true, 11, null);
            await Runner.Until(() => GameActions.Mode == (uint)mode || (index == null && GameActions.FindInMenu(m => m.Icon == icon) != null), 600, token);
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
            var index = GameActions.FindInMenu(m => m.Item == item);
            if (index is { } line)
                GameActions.Callback("ContextIconMenu", true, 0, line, GameActions.Menu()[line].Icon, 0u, null);
            else if (GameActions.IsWindowReady("ContextIconMenu"))
                GameActions.Callback("ContextIconMenu", true, -1);
            else
                GameActions.Callback("MJIHud", true, 12);
            await Runner.Until(() => GameActions.ModeItem == item || (index == null && GameActions.FindInMenu(m => m.Item == item) != null), 600, token);
        }

        if (GameActions.ModeItem != item)
            throw new JobException("Could not choose the item in the island menu.");
    }

    private Task CraftSweetfeed(int crafts, CancellationToken token) =>
        this.CraftInLog("Sweetfeed", Sweetfeed, 1, 0, SweetfeedRecipe, 3, Math.Min(crafts, GameActions.Count(Apple) / ApplesPerCraft), token);

    /// <summary>Makes something in the Sanctuary Crafting Log.</summary>
    /// <param name="tab">1 is feed, 2 is restraints.</param>
    /// <param name="line">Its place in the list of that tab.</param>
    /// <param name="recipe">The number the window shows for it, so nothing else is made by mistake.</param>
    private async Task CraftInLog(string name, uint item, uint tab, uint line, int recipe, int yield, int crafts, CancellationToken token)
    {
        if (crafts <= 0)
            return;

        const string window = "MJIRecipeNoteBook";
        const int shownRecipe = 283;
        runner.Show($"Making {name}");
        await this.GetOffMount(token);
        await Runner.Until(() => !GameActions.Busy, 5000, token);
        if (!GameActions.IsWindowReady(window))
            GameActions.Callback("MJIHud", true, 15);
        if (!await Runner.Until(() => GameActions.IsWindowReady(window), 4000, token))
            throw new JobException("The Sanctuary Crafting Log did not open.");
        await Runner.Wait(400, token);

        // The window remembers the line that was chosen last in each tab.
        GameActions.Callback(window, true, 11, tab);
        if (!await Runner.Until(() => GameActions.WindowNumber(window, shownRecipe) == recipe, 1000, token))
            GameActions.Callback(window, true, 12, line);
        if (!await Runner.Until(() => GameActions.WindowNumber(window, shownRecipe) == recipe, 3000, token))
            throw new JobException($"{name} is not selected in the crafting log, so nothing was made.");

        for (var i = 0; i < crafts; i++)
        {
            var before = GameActions.Count(item);

            // Making it takes about four seconds. The game ignores the button now and then, so it is pressed again.
            var made = false;
            for (var click = 0; click < 3 && !made; click++)
            {
                await Runner.Until(() => !GameActions.Busy, 5000, token);
                if (GameActions.WindowNumber(window, shownRecipe) == recipe)
                    GameActions.Callback(window, true, 14, 1u);
                made = await Runner.Until(() => GameActions.Count(item) > before, 6500, token);
            }

            if (!made)
                throw new JobException($"{name} could not be made.");
            await Runner.Until(() => !GameActions.Busy && GameActions.IsWindowReady(window), 4000, token);
            await Runner.Wait(500, token);
        }

        runner.Say($"Made {crafts * yield} {name}.");
        GameActions.Callback(window, true, 1);
        await Runner.Until(() => !GameActions.IsWindowReady(window), 3000, token);
    }

    private async Task Upgrade(Goal goal, CancellationToken token)
    {
        var (kind, slot, level) = goal.Upgrade!;
        runner.Show(goal.Name);
        await this.OpenMenu(Board(goal), token);

        // With an upgrade the first line is "Renovate facility.", without one it is missing. How many lines follow depends on the level:
        // at level I there is no other appearance to change to yet.
        var lines = GameActions.MenuLines();
        var offered = kind == GoalKind.Cabin || (Plugin.ClientState.ClientLanguage == ClientLanguage.English
            ? lines.Count > 0 && lines[0].Contains("Renovate", StringComparison.OrdinalIgnoreCase) : lines.Count >= (level > 2 ? 4 : 3));
        if (!offered)
        {
            GameActions.Callback("SelectString", true, -1);
            await Runner.Until(() => !GameActions.Busy, 3000, token);
            throw new JobException($"Its sign does not offer an upgrade. It says: {string.Join(" / ", lines)}");
        }

        GameActions.Callback("SelectString", true, 0);
        if (!await Runner.Until(() => GameActions.IsWindowReady("MJIBuilding"), 15000, token))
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
        var started = await Runner.Until(Started, 10000, token);

        // Someone may still be talking, or a scene plays, and the game only shows the new level after that. The scene of the last cabin takes over 40 seconds.
        if (!started && (GameActions.Busy || GameActions.InScene))
            started = await Runner.Until(() => Started() || !(GameActions.Busy || GameActions.InScene), 180000, token) && await Runner.Until(Started, 5000, token);
        if (!started)
            throw new JobException("The game did not start the upgrade.");
        runner.Say($"Started: {goal.Name}.");
        await Runner.Until(() => !GameActions.Busy, 8000, token);

        bool Started()
        {
            tracker.ReadNow();
            return kind == GoalKind.Cabin ? tracker.Snapshot!.Cabin >= level : this.Building(kind, slot).Level >= level;
        }
    }

    private static uint Board(Goal goal) => goal.Logboard ?? throw new JobException("Its logboard is not known.");

    /// <summary>One click on the sign finishes a construction whose time is over.</summary>
    private async Task Finish(Goal goal, CancellationToken token)
    {
        runner.Show($"Finishing {goal.Name}");
        await this.Click(Board(goal), () => GameActions.Busy || Answered(), token);
        var finished = await Runner.Until(Answered, 20000, token);
        if (GameActions.Callback("MJIBuildingProgress", true, 0))
            throw new JobException("The game says it is still being built.");
        if (!finished)
            throw new JobException("Clicking its logboard did not finish it.");
        await Runner.Until(() => !GameActions.Busy && !GameActions.InScene, 30000, token);
        runner.Say($"Finished building: {goal.Name}.");

        bool Answered()
        {
            tracker.ReadNow();
            return tracker.Plan!.Goals.First(g => g.Name == goal.Name).Status == GoalStatus.Done || GameActions.IsWindowReady("MJIBuildingProgress");
        }
    }

    /// <summary>Buys seeds from the Produce Producer. Counts are how many are still lacking.</summary>
    private async Task BuySeeds(List<(CropInfo Crop, int Count, bool ForAgenda)> seeds, CancellationToken token)
    {
        const string window = "ShopExchangeCurrency";
        const int firstName = 90, firstPrice = 334;
        var cost = seeds.Sum(s => s.Count) * SeedPrice;
        if (GameActions.Count(SeafarerCowrie) < cost)
            throw new JobException($"The seeds cost {cost} seafarer's cowries, and you have fewer.");

        if (!await this.MaySpend(new(SpendKind.Seeds, "Buy seeds?", [.. seeds.Select(s => ($"{s.Count} {Planner.Short(s.Crop.Seed)}{(s.ForAgenda ? string.Empty : ", for your stock")}", s.Count * SeedPrice))], GameActions.Count(SeafarerCowrie)), token))
        {
            runner.Say("You chose not to buy seeds.");
            return;
        }

        runner.Show("Buying seeds");
        await this.OpenMenu(ProduceProducer, token);
        GameActions.Callback("SelectString", true, 1); // "Purchase seeds."
        if (!await Runner.Until(() => GameActions.IsWindowReady(window), 15000, token))
            throw new JobException("The seed shop did not open. Please close what is open.");
        await Runner.Wait(500, token);

        try
        {
            foreach (var (crop, count, _) in seeds)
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
                runner.Say($"Bought {count} {Planner.Short(crop.Seed)} for {count * SeedPrice} cowries.");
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
