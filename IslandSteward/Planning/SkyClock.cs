using System;
using IslandSteward.Data;

namespace IslandSteward.Planning;

/// <summary>Time and weather on the island. The game calculates its weather from the clock, so it is known far ahead.</summary>
public static class SkyClock
{
    private const int SecondsPerHour = 175, HoursPerWeather = 8;

    // The island's row in the game's WeatherRate sheet, in its order. The order matters.
    private static readonly (string Name, int Chance)[] Weathers = [("clear skies", 25), ("fair skies", 45), ("clouds", 10), ("rain", 10), ("fog", 5), ("showers", 5)];

    /// <summary>Hours in the game since its clock started.</summary>
    public static long Hour(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeSeconds() / SecondsPerHour;

    public static DateTime Start(long hour) => DateTimeOffset.FromUnixTimeSeconds(hour * SecondsPerHour).UtcDateTime;

    public static string Weather(long hour)
    {
        var roll = Roll(hour);
        foreach (var (name, chance) in Weathers)
        {
            if (roll < chance)
                return name;
            roll -= chance;
        }

        return Weathers[^1].Name;
    }

    /// <summary>The number from 0 to 99 that decides the weather of an hour.</summary>
    public static int Roll(long hour)
    {
        var day = (uint)(hour / 24);
        var part = (uint)(((hour % 24 / HoursPerWeather * HoursPerWeather) + HoursPerWeather) % 24);
        var seed = (day * 100) + part;
        var mixed = (seed << 11) ^ seed;
        return (int)(((mixed >> 8) ^ mixed) % 100);
    }

    /// <summary>When the animal is there next, or since when it is there now. Null if that is not within two months.</summary>
    public static (DateTime Start, DateTime End)? NextChance(WildAnimal animal, DateTime utcNow)
    {
        var from = animal.Time == null ? 0 : FirstHour(animal.Time);
        bool There(long hour) => (animal.Time == null || (hour % 24 >= from && hour % 24 < from + 3)) && (animal.Weather == null || Weather(hour) == animal.Weather);

        var first = Hour(utcNow);
        for (var hour = first; hour < first + (24 * 1240); hour++)
        {
            if (!There(hour))
                continue;
            var begin = hour;
            var end = hour + 1;
            while (hour == first && There(begin - 1) && first - begin < 48)
                begin--;
            while (There(end) && end - hour < 48)
                end++;
            return (Start(begin), Start(end));
        }

        return null;
    }

    /// <summary>"9PM-12AM" is 21.</summary>
    private static int FirstHour(string time)
    {
        var start = time.Split('-')[0];
        return (int.Parse(start[..^2]) % 12) + (start.EndsWith("PM", StringComparison.Ordinal) ? 12 : 0);
    }
}
