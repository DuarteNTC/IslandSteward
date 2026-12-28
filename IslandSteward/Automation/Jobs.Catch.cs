using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Objects.Types;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Planning;

namespace IslandSteward.Automation;

/// <summary>Catching animals. The steps come from recordings of the player catching a Coblyn and making restraints (2026-12-27).</summary>
public sealed partial class Jobs
{
    /// <summary>Failures in a row before a Flawless restraint is used, which always catches but costs a lot.</summary>
    private const int FailuresBeforeFlawless = 5;

    private const int PlacesToLook = 5, MostAtOnce = 8, FlawlessRank = 20;
    private const float LookAround = 110, BetweenPlaces = 35;

    /// <summary>Time that must be left before an animal disappears again, to get there and catch it.</summary>
    private static readonly TimeSpan TimeToCatch = TimeSpan.FromMinutes(2);

    /// <param name="Usual">How many one animal usually takes. In the first 32 tries, small ones were caught in 6 of 9 and average-sized ones in 5 of 23.</param>
    private sealed record Restraint(string Name, uint Id, uint Line, int Recipe, int Usual, (string Item, int Count)[] Materials);

    private static readonly Restraint[] Restraints =
    [
        new("Makeshift Net", 37615, 0, 64, 2, [("Island Branch", 1), ("Island Vine", 2)]),
        new("Makeshift Restraint", 37616, 1, 65, 4, [("Island Hemp", 3), ("Island Copper Ore", 1)]),
        new("Makeshift Soporific", 37617, 2, 66, 4, [("Island Laver", 2), ("Island Sap", 1), ("Island Jellyfish", 2)]),
    ];

    /// <summary>
    /// The better ones, by the makeshift one of the same size. The game only accepts a restraint made for the size of the animal,
    /// so a Soporific is no help with a small one. These unlock at rank 20 and always catch.
    /// </summary>
    private static readonly Dictionary<uint, Restraint> Flawless = new()
    {
        [37615] = new("Flawless Net", 41643, 3, 105, 1, [("Island Iron Ore", 25), ("Island Durium Sand", 25), ("Raw Island Garnet", 25), ("Island Spruce Log", 25), ("Island Silver Ore", 25)]),
        [37616] = new("Flawless Restraint", 41644, 4, 106, 1, [("Island Hemp", 25), ("Island Yellow Copper Ore", 25), ("Island Alyssum", 25), ("Island Spruce Log", 25), ("Island Silver Ore", 25)]),
        [37617] = new("Flawless Soporific", 41645, 5, 107, 1, [("Island Jellyfish", 25), ("Island Hawk's Eye Sand", 25), ("Island Alyssum", 25), ("Island Hammerhead", 25), ("Island Cave Shrimp", 25)]),
    };

    /// <summary>Catches the recommended animals that are there now, while there is room. It never releases one.</summary>
    public async Task CatchAnimals(CancellationToken token)
    {
        tracker.ReadNow();
        if (tracker.Pasture is not { } plan)
            throw new JobException("The animals are still being compared. Try again in a few seconds.");

        // The plan can be older than the last catch, so count from what lives in the pasture now.
        var living = tracker.Snapshot!.Animals.GroupBy(a => a.Type).ToDictionary(g => g.Key, g => g.Count());
        var wanted = plan.Animals.Where(a => a.Catch > 0).Select(a => (Choice: a, Left: a.Have + a.Catch - living.GetValueOrDefault(a.Animal.Row)))
            .Where(w => w.Left > 0).ToDictionary(w => w.Choice, w => w.Left);
        if (wanted.Count == 0)
        {
            runner.Say("You have all the recommended animals.");
            return;
        }

        if (Room() <= 0)
        {
            runner.Say("Your pasture is full. The plugin never releases an animal, so decide yourself whether one should go.");
            return;
        }

        var (caught, problems) = (0, new List<string>());
        var skipped = new HashSet<AnimalChoice>();
        try
        {
            while (Room() > 0)
            {
                var here = GameActions.Position;
                if (wanted.Keys.Where(w => wanted[w] > 0 && !skipped.Contains(w) && this.IsThere(w.Animal))
                    .OrderBy(w => w.Urgent > 0 ? 0 : 1).ThenBy(w => w.Animal.Always ? 1 : 0).ThenBy(w => Distance(w.Animal, here)).FirstOrDefault() is not { } next)
                    break;
                var problem = await this.CatchOne(next.Animal, wanted[next], token);
                if (problem == null)
                {
                    wanted[next]--;
                    caught++;
                    runner.Say($"Caught {next.Animal.Name}. {GameActions.Animals().Length} of {plan.Slots} places are in use.");
                    continue;
                }

                skipped.Add(next);
                problems.Add(problem);
                runner.Say(problem);
            }
        }
        finally
        {
            tracker.ReadNow();
            tracker.RequestPlan();
        }

        foreach (var (choice, left) in wanted.Where(w => w.Value > 0 && !skipped.Contains(w.Key)))
        {
            if (Room() <= 0)
                break;
            var chance = tracker.ForecastWorks ? SkyClock.NextChance(choice.Animal, DateTime.UtcNow + TimeToCatch) : null;
            runner.Say($"Still to catch later: {left} {choice.Animal.Name}, " + (chance is { } c
                ? $"there from {c.Start.ToLocalTime().ToString("ddd d MMM, HH:mm", System.Globalization.CultureInfo.InvariantCulture)}." : $"only there at: {choice.Animal.When}."));
        }

        if (caught > 0)
        {
            // They arrive starving, and hungry animals bring nothing extra.
            runner.Say($"Caught {(caught == 1 ? "1 animal" : $"{caught} animals")}. New animals are hungry, so they are fed now.");
            await this.FeedAnimals(token);
        }

        if (problems.Count > 0)
            throw new JobException(string.Join("\n", problems));
        if (caught == 0)
            runner.Say("None of the recommended animals is there right now.");

        int Room() => plan.Slots - GameActions.Animals().Length;
    }

    private static float Distance(WildAnimal animal, Vector3 from) => Vector2.Distance(new(animal.Middle.X, animal.Middle.Z), new(from.X, from.Z));

    private bool IsThere(WildAnimal animal) => animal.Always || (tracker.ForecastWorks && SkyClock.NextChance(animal, DateTime.UtcNow) is { } c
        && c.Start <= DateTime.UtcNow && c.End >= DateTime.UtcNow + TimeToCatch);

    /// <summary>Wild ones only. The animals of the pasture are the same creatures.</summary>
    private static List<IGameObject> Wild(WildAnimal animal, HashSet<uint> ignored)
    {
        var own = GameActions.Animals().Select(a => a.Entity).ToHashSet();
        return [.. Plugin.ObjectTable.Where(o => o.BaseId == animal.Base && !own.Contains(o.EntityId) && !ignored.Contains(o.EntityId) && !InPasture(o.Position))
            .OrderBy(o => Vector3.Distance(o.Position, GameActions.Position))];
    }

    /// <summary>Returns null once one was caught, or why it did not work.</summary>
    private async Task<string?> CatchOne(WildAnimal animal, int count, CancellationToken token)
    {
        var makeshift = Restraints.First(r => r.Name == animal.Restraint);
        var restraint = makeshift;
        var ignored = new HashSet<uint>();
        for (var tries = 0; tries < config.CatchTries;)
        {
            if (tries >= FailuresBeforeFlawless && restraint == makeshift && await this.BetterThan(makeshift, token) is { } better)
            {
                restraint = better;
                runner.Say($"{animal.Name} broke free {tries} times, so a {better.Name} is used now.");
            }

            // Several at once: opening the crafting log for each single one takes longer than making it.
            if (GameActions.Count(restraint.Id) == 0
                && await this.MakeRestraints(restraint, Math.Min(MostAtOnce, Math.Min(count * restraint.Usual, config.CatchTries - tries)), token) is { } lacking)
                return $"{animal.Name}: {lacking}";
            if (await this.FindWild(animal, ignored, token) is not { } wild)
                return ignored.Count > 0 ? $"{animal.Name}: could not get to it." : $"{animal.Name} was not found where it should live.";

            var id = wild.EntityId;
            runner.Show($"Catching {animal.Name}{(tries > 0 ? $", try {tries + 1}" : string.Empty)}");
            if (!await mover.GoTo(wild.Position, 2.5f + wild.HitboxRadius, token, fly: !animal.Cave))
            {
                ignored.Add(id);
                continue;
            }

            await this.GetOffMount(token);
            await this.SetMode(IslandMode.Capture, token);
            await this.PickItem(restraint.Id, token);
            switch (await this.Throw(id, restraint, token))
            {
                case null:
                    ignored.Add(id);
                    break;
                case true:
                    return null;
                default:
                    tries++;
                    runner.Say($"{animal.Name} broke free (try {tries} of {config.CatchTries}).");
                    break;
            }
        }

        return $"{animal.Name} broke free {config.CatchTries} times, so it was left alone. That is bad luck: press Catch again to go on, or allow more tries in Settings.";
    }

    /// <summary>The Flawless restraint for the same size if there is one, or if one may and can be made.</summary>
    private async Task<Restraint?> BetterThan(Restraint makeshift, CancellationToken token)
    {
        var better = Flawless[makeshift.Id];
        if (GameActions.Count(better.Id) > 0)
            return better;
        if (!config.MakeFlawless || tracker.Snapshot!.Rank < FlawlessRank || await this.MakeRestraints(better, 1, token) != null)
            return null;
        return better;
    }

    /// <summary>Uses the restraint on one animal. True if caught, false if it broke free, null if nothing happened at all.</summary>
    private async Task<bool?> Throw(uint id, Restraint restraint, CancellationToken token)
    {
        var (animals, stock) = (GameActions.Animals().Length, GameActions.Count(restraint.Id));
        for (var click = 0; click < 5; click++)
        {
            await Runner.Until(() => !GameActions.Busy, 5000, token);
            if (Used())
                break;
            if (Plugin.ObjectTable.FirstOrDefault(o => o.EntityId == id) is not { } target)
                return null;
            var reach = 2.5f + target.HitboxRadius;

            // It walks around.
            if (Vector3.Distance(target.Position, GameActions.Position) > reach + 1)
                await mover.GoTo(target.Position, reach, token, ride: false);
            await StandStill(token);
            var before = GameActions.Conditions();
            GameActions.Interact(target);
            if (await Runner.Until(() => Used() || GameActions.Conditions().Except(before).Any(), 900, token) && await Runner.Until(Used, 6000, token))
                break;
        }

        if (!Used())
            return null;

        // The restraint is gone about a second before the animal arrives.
        var caught = await Runner.Until(Caught, 4000, token);
        await Runner.Until(() => !GameActions.Busy, 5000, token);
        return caught;

        bool Caught() => GameActions.Animals().Length > animals;

        bool Used() => Caught() || GameActions.Count(restraint.Id) < stock;
    }

    /// <summary>Looks where the animal lives. The known gathering spots around there are places that can be reached.</summary>
    private async Task<IGameObject?> FindWild(WildAnimal animal, HashSet<uint> ignored, CancellationToken token)
    {
        if (Wild(animal, ignored).FirstOrDefault() is { } near)
            return near;

        var stops = this.PlacesAround(animal);

        // The second round is for the ones that come back a while after one was caught.
        for (var round = 0; round < 2; round++)
        {
            foreach (var stop in stops)
            {
                runner.Show($"Looking for {animal.Name}");
                if (!await mover.GoTo(stop, 6, token, fly: !animal.Cave))
                    continue;
                await Runner.Until(() => Wild(animal, ignored).Count > 0, round == 0 ? 2000 : 8000, token);
                if (Wild(animal, ignored).FirstOrDefault() is { } found)
                    return found;
            }
        }

        return null;
    }

    private List<Vector3> PlacesAround(WildAnimal animal)
    {
        var types = places.NodeTypes.Where(t => !t.Dive && t.Cave == animal.Cave && (!t.Fly || this.CanFly)).Select(t => t.Name).ToHashSet();
        var result = new List<Vector3>();
        foreach (var spot in places.Nodes.Where(n => types.Contains(n.Type)).Select(At).OrderBy(p => Distance(animal, p)))
        {
            if (result.Count >= PlacesToLook || (result.Count >= 2 && Distance(animal, spot) > LookAround))
                break;
            if (result.All(r => Vector3.Distance(r, spot) >= BetweenPlaces))
                result.Add(spot);
        }

        return result;
    }

    /// <summary>Makes as many as can be made without touching what crafts and buildings need. Returns what is lacking if not even one can be made.</summary>
    private async Task<string?> MakeRestraints(Restraint restraint, int count, CancellationToken token)
    {
        tracker.ReadNow();
        var free = tracker.AgendaPlanner.FreeMaterials(tracker.Snapshot!, tracker.Plan!, DateTime.UtcNow);
        var possible = restraint.Materials.Min(m => Math.Min(free.GetValueOrDefault(m.Item, int.MaxValue), GameActions.Count(tracker.Data.Item(m.Item).Id)) / m.Count);
        if (possible == 0)
            return $"there is no {restraint.Name}, and not enough to make one ({string.Join(", ", restraint.Materials.Select(m => $"{m.Count} {Planner.Short(m.Item)}"))}) without taking it from your crafts and buildings.";
        await this.CraftInLog(restraint.Name, restraint.Id, 2, restraint.Line, restraint.Recipe, 1, Math.Min(count, possible), token);
        return null;
    }
}
