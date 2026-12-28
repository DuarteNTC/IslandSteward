using System;
using System.Linq;

namespace IslandSteward.Planning;

/// <summary>What animals bring, and what their food changes. Every animal always drops its common leaving, and sometimes a second one.</summary>
public static class PastureRules
{
    public const int SlotsAtMost = 20, ExpPerAnimal = 50, WeeksAhead = 6;

    private static readonly double[] BonusChance = [0, 0.15, 0.25, 0.5, 0.8];

    /// <param name="Mood">The best mood it can bring: 2 Content, 3 Chipper, 4 Gleeful. It lowers a better one to this.</param>
    /// <param name="ProducePerThree">Crops that go into three portions.</param>
    public sealed record Feed(string Name, uint Id, int Mood, int ProducePerThree);

    public static readonly Feed[] Feeds =
    [
        new("Sweetfeed", 37612, 2, 0),
        new("Greenfeed", 37613, 3, 2),
        new("Premium Greenfeed", 37614, 4, 4),
    ];

    /// <summary>How often an animal in this mood drops its second leaving as well.</summary>
    public static double Bonus(int mood) => BonusChance[Math.Clamp(mood, 0, 4)];

    public static int Slots(int pastureLevel) => pastureLevel switch { <= 0 => 0, 1 => 5, 2 => 10, _ => SlotsAtMost };

    /// <summary>Crops that one meal a day for so many animals takes.</summary>
    public static double ProducePerDay(Feed feed, int animals) => animals * feed.ProducePerThree / 3.0;

    /// <summary>
    /// The food for an animal in this mood, out of what is there: the one that lifts it most, and never one that would lower it.
    /// Null if only worse food is there.
    /// </summary>
    public static Feed? BestFor(int mood, Func<uint, int> stock) => Feeds.Reverse().FirstOrDefault(f => f.Mood >= mood && stock(f.Id) > 0);
}
