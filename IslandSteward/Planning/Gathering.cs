using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <summary>What it takes to gather an item, and whether the plugin can do it.</summary>
public static class Gathering
{
    private const int HollowRank = 12, LodeRank = 15, FirstLodeItem = 15;

    /// <summary>
    /// The shortest round from the ramp in the cave past seven Glowing Fungus and back. With the four crystal clusters below that makes eleven spots,
    /// so every one of them is back when its turn comes. Measured with MappingTheRealm: 441 yalms. Straight lines mislead there, because of the floors.
    /// </summary>
    private static readonly uint[] FungusRound = [9929585, 9929587, 9929554, 9928477, 9928478, 9929557, 9929555];

    /// <summary>
    /// The four crystal clusters and seven rocks lie side by side on the lowest floor of the cave. Together they are eleven spots,
    /// so going around there is enough for all of them to come back.
    /// </summary>
    private static readonly string[] LowestFloor = ["Island Crystal Cluster", "Yellowish Rock"];

    /// <summary>
    /// The shortest way around those eleven spots, 175 yalms. No leg is long enough to mount. Always in this order, every spot is back when its turn comes.
    /// Taking the closest crystal first made it 266 yalms, with two rides across the floor.
    /// Someone who just went around in another order keeps that one, because only the spot gathered longest ago is back. Ten spots elsewhere end that.
    /// </summary>
    private static readonly uint[] LowestRound = [10187842, 10187840, 10187843, 10187845, 10187836, 10335303, 10187844, 10187838, 10187841, 10187837, 10187839];

    private static readonly string[] UnderWater = ["Coral Formation", "Large Shell", "Seaweed Tangle"];

    /// <summary>Everything that grows or lies on the island, so not what only animals, crops, granaries or the shop give.</summary>
    public static IEnumerable<ItemInfo> Items(IslandData data) => data.Items.Where(i => i.Nodes.Count > 0);

    /// <summary>Whether an item only comes from the lowest floor of the cave. A short round there is quicker than any farm route.</summary>
    public static bool OnlyOnLowestFloor(ItemInfo item) => item.Nodes.Count > 0 && item.Nodes.All(n => LowestFloor.Contains(n));

    public static bool OnlyUnderWater(ItemInfo item) => item.Nodes.Count > 0 && item.Nodes.All(n => UnderWater.Contains(n));

    /// <summary>Whether a farm route can get it. The routes under water begin in the air.</summary>
    public static bool CanFarm(IslandSnapshot s, ItemInfo item, IslandData data) => item.Nodes.Count > 0 && Missing(s, item, data).Count == 0 && (s.CanFly || !OnlyUnderWater(item));

    /// <summary>Whether the workshop plan may count on it. Leaves out what is under water, because no searched path leads there.</summary>
    public static bool CanGather(IslandSnapshot s, ItemInfo item, IslandData data) => item.Nodes.Count > 0 && !OnlyUnderWater(item) && Missing(s, item, data).Count == 0;

    /// <summary>Whether the player gets to a kind of spot at all. Spots in a cave can also give stone, which needs nothing by itself.</summary>
    public static bool CanReach(IslandSnapshot s, string spot, IslandData data) =>
        data.Items.Where(i => i.Cave && i.Nodes.Contains(spot)).All(i => i.Rank < FirstLodeItem ? HollowOpen(s, data) : LodeOpen(s, data));

    /// <summary>
    /// The next spot of the round on the lowest floor of the cave. Null if the character is not there, if the game would refuse some of the spots, or if none is back.
    /// </summary>
    /// <param name="wait">How many others must be gathered before a spot is back, see <see cref="SpotMemory"/>.</param>
    public static NodeInfo? NextOfLowestRound(PlaceData places, IslandSnapshot s, IslandData data, Vector3 here, Func<uint, int> wait)
    {
        var open = places.NodeTypes.Where(t => LowestFloor.Contains(t.Name)).All(t => CanReach(s, t.Name, data)
            && t.Items.All(i => Missing(s, data.Item(i), data).Count == 0 && s.Stock.GetValueOrDefault(data.Item(i).Id) < Chores.StackSize));
        var round = LowestRound.Select(id => places.Nodes.First(n => n.Id == id)).ToList();
        var closest = round.MinBy(n => Away(n))!;
        if (!open || Away(closest) > 60 || Math.Abs(closest.Y - here.Y) > 5)
            return null;

        // Next to a spot that was just gathered, that one has to wait and the round goes on behind it.
        var start = round.IndexOf(closest);
        return Enumerable.Range(0, round.Count).Select(i => round[(start + i) % round.Count]).FirstOrDefault(n => wait(n.Id) == 0);

        float Away(NodeInfo n) => Vector3.Distance(here, new(n.X, n.Y, n.Z));
    }

    /// <summary>
    /// Spots to gather only so that others come back, in the order to visit them: a short trip from here to the place that is wanted next.
    /// Never one with a full item, because the game refuses those.
    /// </summary>
    /// <param name="goal">The wanted spot that comes back first.</param>
    /// <param name="cave">Whether that one is in the cave. Stays there if possible, because the way in and out is long.</param>
    /// <param name="count">How many are needed until then.</param>
    /// <param name="wait">How many others must be gathered before a spot is back, see <see cref="SpotMemory"/>.</param>
    public static List<NodeInfo> Fillers(PlaceData places, IslandSnapshot s, IslandData data, Vector3 here, Vector3 goal, bool cave, bool fly, int count, Func<uint, int> wait)
    {
        var types = places.NodeTypes.Where(t => !t.Dive && (!t.Fly || fly) && CanReach(s, t.Name, data)
            && t.Items.All(i => Missing(s, data.Item(i), data).Count == 0 && s.Stock.GetValueOrDefault(data.Item(i).Id) < Chores.StackSize)).ToDictionary(t => t.Name);
        var open = places.Nodes.Where(n => types.ContainsKey(n.Type) && wait(n.Id) < count).ToList();
        var left = open.Where(n => types[n.Type].Cave == cave).ToList();
        if (left.Count == 0)
            left = open;

        // Without room for what the rocks give, the known round past the fungus, from the spot after the one where the character stands.
        var round = FungusRound.Select(id => left.FirstOrDefault(n => n.Id == id)).ToList();
        var stands = Array.FindIndex(FungusRound, id => places.Nodes.Any(n => n.Id == id && Vector3.Distance(At(n), here) < 5));
        var trip = new List<NodeInfo>();
        if (cave && !types.ContainsKey(LowestFloor[1]))
        {
            foreach (var spot in round.Skip(stands + 1).OfType<NodeInfo>().Where(n => wait(n.Id) == 0 && trip.Count < count))
                trip.Add(spot);
            if (trip.Count > 0)
                return trip;
        }

        // Otherwise it always adds the spot that makes the trip the least longer, and is back by then.
        while (trip.Count < count)
        {
            var next = left.SelectMany(n => Enumerable.Range(0, trip.Count + 1).Where(i => wait(n.Id) <= i).Select(i => (Spot: n, Place: i, Longer: Longer(n, i)))).OrderBy(x => x.Longer).ToList();
            if (next.Count == 0)
                break;
            var (spot, place, _) = next[0];
            trip.Insert(place, spot);
            left.Remove(spot);
        }

        return trip;

        float Longer(NodeInfo n, int i)
        {
            var before = i == 0 ? here : At(trip[i - 1]);
            var after = i == trip.Count ? goal : At(trip[i]);
            return Vector3.Distance(before, At(n)) + Vector3.Distance(At(n), after) - Vector3.Distance(before, after);
        }

        static Vector3 At(NodeInfo n) => new(n.X, n.Y, n.Z);
    }

    /// <summary>What the player still lacks for an item, the first thing to do first. Empty if they can gather it.</summary>
    public static List<Requirement> Missing(IslandSnapshot s, ItemInfo item, IslandData data)
    {
        var result = new List<Requirement>();
        var tool = data.Tools.FirstOrDefault(t => t.Name == item.Tool);
        var rank = Math.Max(item.Rank, item.Cave ? (item.Rank < FirstLodeItem ? HollowRank : LodeRank) : 0);
        if (s.Rank < rank)
            result.Add(new($"Sanctuary rank {rank}", false, $"You are at rank {s.Rank}"));
        if (tool != null && !s.KeyItems.Contains(tool.Key))
            result.Add(new(tool.Name, false, HowToMake(s, tool, data)));
        if (item.Cave && (item.Rank < FirstLodeItem ? !HollowOpen(s, data) : !LodeOpen(s, data)))
            result.Add(item.Rank < FirstLodeItem ? new("The cave Mountain Hollow", false, HowToOpen(s, data, "Delightful Discovery", "Mammet-sized Spelunking Tools"))
                : new("The cave Mother Lode", false, HowToOpen(s, data, "A Subterranean Investigation", "Splendiferous Mammet-sized Spelunking Tools")));
        if (item.Nodes.All(n => n == "Multicolored Isleblooms") && item.Nodes.Count > 0 && !s.CanFly)
            result.Add(new("Flying on the island", false, Flying.Describe(s).Replace("Not yet. ", string.Empty)));
        return result;
    }

    /// <summary>The Mountain Hollow is open once something that only exists inside has been gathered, or its vision is over.</summary>
    public static bool HollowOpen(IslandSnapshot s, IslandData data) => s.VisionRow > 34 || EverHad(s, data, "Island Coal", "Island Glimshroom", "Island Effervescent Water");

    public static bool LodeOpen(IslandSnapshot s, IslandData data) => s.VisionRow > 41 || EverHad(s, data, "Island Yellow Copper Ore", "Island Hawk's Eye Sand");

    // Granaries never bring an item that was not gathered by hand first, so this really proves access.
    private static bool EverHad(IslandSnapshot s, IslandData data, params string[] names) => names.Any(n => !s.LockedItems.Contains(data.Item(n).Row));

    private static string HowToMake(IslandSnapshot s, ToolInfo tool, IslandData data)
    {
        if (s.Rank < tool.Rank)
            return $"You can make it from rank {tool.Rank}";
        if (Planner.WhyLocked(s, tool) is { } locked)
            return locked;
        var lacking = tool.Materials.Select(m => (m.Key, Count: m.Value - s.Stock.GetValueOrDefault(data.Item(m.Key).Id))).Where(m => m.Count > 0).ToList();
        return lacking.Count == 0 ? "You have the materials. Make it in the Sanctuary Crafting Log"
            : $"To make it you still need {string.Join(", ", lacking.Select(m => $"{m.Count} {Planner.Short(m.Key)}"))}";
    }

    private static string HowToOpen(IslandSnapshot s, IslandData data, string vision, string tools)
    {
        var step = data.VisionSteps.FirstOrDefault(v => v.Row == s.VisionRow);
        var how = $"Take the {tools} to the Determined Digger";
        if (step?.Vision == vision)
            return $"{how}. Your next step: {step.Objective.TrimEnd('.')}";
        return $"{how}. That is part of the vision \"{vision}\"";
    }
}
