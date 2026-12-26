using System.Collections.Generic;
using System.Linq;
using IslandSteward.Data;
using IslandSteward.Game;

namespace IslandSteward.Planning;

public enum FarmEnd { NextRank, Hour, Stop }

/// <summary>What the player chose on the farm page. Saved with the settings.</summary>
public sealed class FarmSettings
{
    /// <summary>The loop on the mountain top instead of the one on the ground.</summary>
    public bool Air { get; set; }

    public FarmEnd End { get; set; }

    /// <summary>Export what fills up. Off by default, because it cannot be undone.</summary>
    public bool Sell { get; set; }

    /// <summary>How many of each item stay when selling.</summary>
    public int Keep { get; set; } = 200;

    /// <summary>Items to farm, and the stock to farm them up to.</summary>
    public Dictionary<string, int> Items { get; set; } = [];
}

/// <param name="Main">The item the loop is made for. Its rank and tool decide whether the loop is open.</param>
public sealed record FarmLoop(string Name, string Description, string Main, int Rank, bool NeedsFlying, uint[] Spots);

/// <summary>
/// Closed loops of 11 spots. A spot comes back after ten others were gathered, so nobody ever waits.
/// The spots are those of the two EXP routes in Explorer's Icebox. The ways between them are searched fresh each time.
/// </summary>
public static class Farming
{
    public static readonly FarmLoop Ground = new("On the ground", "Clay and sand, east of your base", "Island Clay", 5, false,
        [9443256, 9408596, 9408595, 9444575, 9408597, 9408598, 9444574, 9408594, 9405329, 9406597, 9291403]);

    public static readonly FarmLoop Air = new("By flying", "Quartz, on top of the mountain", "Island Quartz", 10, true,
        [9406625, 9406629, 9406640, 9406626, 9406636, 9406642, 9406639, 9406627, 9406628, 9406641, 9406638]);

    public static FarmLoop Chosen(FarmSettings settings) => settings.Air ? Air : Ground;

    /// <summary>What the player still needs for a loop, or null if it is open.</summary>
    public static string? Lacks(FarmLoop loop, IslandSnapshot s, IslandData data)
    {
        if (s.Rank < loop.Rank)
            return $"Opens at rank {loop.Rank}";
        if (loop.NeedsFlying && !s.CanFly)
            return "Needs flying. " + Flying.Describe(s).Replace("Not yet. ", string.Empty);
        var tool = data.Tools.FirstOrDefault(t => t.Name == data.Item(loop.Main).Tool);
        return tool == null || s.KeyItems.Contains(tool.Key) ? null : $"Needs {tool.Name}";
    }

    /// <summary>EXP since rank 1, so the gain can be measured across a new rank.</summary>
    public static int TotalExp(IslandSnapshot s, IslandData data) => data.RankExp.Take(s.Rank - 1).Sum() + s.Exp;

    /// <summary>How many of an item can go: never below what the player keeps, nor below what the workshops and buildings need.</summary>
    public static int ToSell(int have, int keep, int needed) => have - System.Math.Max(keep, needed) is > 0 and var spare ? spare : 0;
}
