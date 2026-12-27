using System;
using System.Collections.Generic;
using System.Linq;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <param name="At">When it was sown, in UTC. For a plot that was sown unseen: when it was first seen, so it is ripe no later than this says.</param>
public sealed record SownPlot(int Type, int Growth, DateTime At);

/// <summary>The game does not tell when a plot was sown, so the plugin remembers it.</summary>
public static class CropClock
{
    public const int GrowHours = 48;

    public static List<SownPlot> Carry(IReadOnlyList<SownPlot> before, IReadOnlyList<CropState> crops, DateTime utcNow)
    {
        if (crops.Count == 0)
            return [.. before]; // The game has not loaded the cropland.
        return [.. crops.Select((crop, i) => i < before.Count && before[i].Type == crop.Type && crop.Growth >= before[i].Growth
            ? before[i] with { Growth = crop.Growth } : new SownPlot(crop.Type, crop.Growth, utcNow))];
    }

    /// <summary>When each plot can be sown again: now if it is empty.</summary>
    public static List<DateTime> FreeAt(IslandSnapshot s, DateTime utcNow) =>
        [.. Enumerable.Range(0, s.Crops.Count).Select(i => s.Crops[i].Type == 0 ? utcNow : RipeAt(s, i, utcNow))];

    public static DateTime RipeAt(IslandSnapshot s, int plot, DateTime utcNow)
    {
        var ripe = (plot < s.Sown.Count && s.Sown[plot].Type == s.Crops[plot].Type ? s.Sown[plot].At : utcNow).AddHours(GrowHours);
        return ripe > utcNow ? ripe : utcNow;
    }
}
