using System;
using System.Globalization;
using IslandSteward.Data;

namespace IslandSteward.Planning;

/// <summary>
/// Whether an animal can be caught now, and if not, when it can. The page and the job both ask here, so the button never offers
/// what the job would refuse.
/// </summary>
public static class Catching
{
    /// <summary>Time that must be left before an animal disappears again, to get there and catch it.</summary>
    private static readonly TimeSpan TimeToCatch = TimeSpan.FromMinutes(2);

    /// <summary>When an animal can be caught next, or since when it can be caught now. Null if it is always there, or not within two months.</summary>
    public static (DateTime Start, DateTime End)? NextChance(WildAnimal animal, DateTime utcNow) => animal.Always ? null : SkyClock.NextChance(animal, utcNow + TimeToCatch);

    /// <summary>The chance is not over, and there is still time to use it.</summary>
    public static bool StillFits((DateTime Start, DateTime End) chance, DateTime utcNow) => chance.End > utcNow + TimeToCatch;

    public static bool IsThere(WildAnimal animal, (DateTime Start, DateTime End)? chance, bool forecastWorks, DateTime utcNow) =>
        animal.Always || (forecastWorks && chance is { } c && c.Start <= utcNow && StillFits(c, utcNow));

    /// <summary>When an animal comes that cannot be caught now.</summary>
    public static string Comes(WildAnimal animal, (DateTime Start, DateTime End)? chance, bool forecastWorks, DateTime utcNow)
    {
        if (!forecastWorks || chance is not { } c)
            return $"It is only there at certain times ({animal.When}), and the plugin cannot tell when that is next.";
        var (start, today) = (c.Start.ToLocalTime(), utcNow.ToLocalTime().Date);
        var day = start.Date == today ? "today" : start.Date == today.AddDays(1) ? "tomorrow" : "on " + start.ToString("ddd d MMM", CultureInfo.GetCultureInfo("en-GB"));
        var minutes = Math.Max(1, (int)Math.Ceiling((c.Start - utcNow).TotalMinutes));
        var wait = minutes == 1 ? ", in 1 minute," : minutes < 120 ? $", in {minutes} minutes," : minutes < 24 * 60 ? $", in about {Math.Round(minutes / 60.0)} hours," : string.Empty;
        return $"It comes {day} at {start.ToString("HH:mm", CultureInfo.InvariantCulture)}{wait} and stays until {c.End.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)}.";
    }

    public static string WhyNot(WildAnimal animal, (DateTime Start, DateTime End)? chance, bool forecastWorks, DateTime utcNow) =>
        $"{animal.Name} cannot be caught right now. {Comes(animal, chance, forecastWorks, utcNow)}";
}
