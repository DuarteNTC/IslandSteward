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

    /// <summary>
    /// The game names growth 1 to 3 Sprout, Seedling and Blossom. A Blossom of 26 hours could not be harvested (2026-12-27), so the ripe one must come after it.
    /// No ripe plant was seen yet, so a Blossom that has had its 48 hours counts too, see <see cref="IsRipe"/>.
    /// </summary>
    public const int Blossom = 3, Ripe = 4;

    public static string Stage(int growth) => growth switch { <= 0 => "Empty", 1 => "Sprout", 2 => "Seedling", Blossom => "Blossom", _ => "Ripe" };

    /// <summary>Whether it can be harvested, as far as the game and the clock tell.</summary>
    public static bool IsRipe(IslandSnapshot s, int plot, DateTime utcNow) =>
        s.Crops[plot].Type != 0 && (s.Crops[plot].Growth >= Ripe || (s.Crops[plot].Growth == Blossom && RipeAt(s, plot, utcNow) <= utcNow));

    /// <summary>What grew since the last look, to learn how long each stage takes.</summary>
    public static IEnumerable<(int Plot, SownPlot Before, int Growth)> Grown(IReadOnlyList<SownPlot> before, IReadOnlyList<CropState> crops) =>
        Enumerable.Range(0, Math.Min(before.Count, crops.Count)).Where(i => crops[i].Type != 0 && before[i].Type == crops[i].Type && crops[i].Growth > before[i].Growth)
            .Select(i => (i, before[i], crops[i].Growth));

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
        if (s.Crops[plot].Growth >= Ripe)
            return utcNow;
        var ripe = (plot < s.Sown.Count && s.Sown[plot].Type == s.Crops[plot].Type ? s.Sown[plot].At : utcNow).AddHours(GrowHours);
        return ripe > utcNow ? ripe : utcNow;
    }
}
