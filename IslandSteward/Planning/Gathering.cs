using System;
using System.Collections.Generic;
using System.Linq;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <summary>What it takes to gather an item, and whether the plugin can do it.</summary>
public static class Gathering
{
    private const int HollowRank = 12, LodeRank = 15, FirstLodeItem = 15;

    private static readonly string[] UnderWater = ["Coral Formation", "Large Shell", "Seaweed Tangle"];

    /// <summary>Everything that grows or lies on the island, so not what only animals, crops, granaries or the shop give.</summary>
    public static IEnumerable<ItemInfo> Items(IslandData data) => data.Items.Where(i => i.Nodes.Count > 0);

    public static bool OnlyUnderWater(ItemInfo item) => item.Nodes.Count > 0 && item.Nodes.All(n => UnderWater.Contains(n));

    /// <summary>Whether a farm route can get it. The routes under water begin in the air.</summary>
    public static bool CanFarm(IslandSnapshot s, ItemInfo item, IslandData data) => item.Nodes.Count > 0 && Missing(s, item, data).Count == 0 && (s.CanFly || !OnlyUnderWater(item));

    /// <summary>Whether the workshop plan may count on it. Leaves out what is under water, because no searched path leads there.</summary>
    public static bool CanGather(IslandSnapshot s, ItemInfo item, IslandData data) => item.Nodes.Count > 0 && !OnlyUnderWater(item) && Missing(s, item, data).Count == 0;

    /// <summary>Whether the player gets to a kind of spot at all. Spots in a cave can also give stone, which needs nothing by itself.</summary>
    public static bool CanReach(IslandSnapshot s, string spot, IslandData data) =>
        data.Items.Where(i => i.Cave && i.Nodes.Contains(spot)).All(i => i.Rank < FirstLodeItem ? HollowOpen(s, data) : LodeOpen(s, data));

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
