using System;
using System.Collections.Generic;
using System.Linq;

namespace IslandSteward.Planning;

public static class FeedingRules
{
    /// <summary>Hours of food after a meal.</summary>
    public const int Full = 36;

    /// <summary>
    /// Food drops by one each hour, but the first drop can come minutes after the meal. So only seven drops prove that six full hours
    /// have passed. Before that the game does not even let you select the animal.
    /// </summary>
    private const int CanEat = Full - 7;

    private const int SoonHungry = 12;

    /// <summary>
    /// Food lifts the mood up to a limit, which is Content (2) for Sweetfeed, and an animal eats again six hours after its last meal.
    /// So feed again while the mood can still rise, and otherwise only when it would starve within half a day. Waiting also matters
    /// because food with a lower limit than the mood makes the mood worse.
    /// </summary>
    public static bool ShouldFeed(int food, int mood, bool cared, int bestMood = 2) =>
        !cared && food <= CanEat && (food <= SoonHungry || mood < bestMood);

    /// <summary>In how many hours <see cref="ShouldFeed"/> says yes if nothing else changes. 0 if it does now, null in paid care.</summary>
    public static int? HoursToFeed(int food, int mood, bool cared, int bestMood = 2) =>
        cared ? null : Math.Max(0, food - (mood < bestMood ? CanEat : SoonHungry));

    /// <summary>
    /// Who eats now, and what. Better food that is there goes to the animals in the best mood, because Sweetfeed would lower it.
    /// Everyone else gets Sweetfeed, also if there is none yet, because it can be made from apples.
    /// </summary>
    /// <param name="stock">How many portions there are of an item.</param>
    public static List<(T Animal, PastureRules.Feed Feed)> Meals<T>(IEnumerable<T> animals, Func<T, (int Food, int Mood, bool Cared)> state, Func<uint, int> stock)
    {
        var left = PastureRules.Feeds.ToDictionary(f => f.Id, f => stock(f.Id));
        var result = new List<(T, PastureRules.Feed)>();
        foreach (var animal in animals.OrderByDescending(a => state(a).Mood))
        {
            var (food, mood, cared) = state(animal);
            var feed = PastureRules.BestFor(mood, id => left[id]) ?? PastureRules.Feeds[0];
            if (!ShouldFeed(food, mood, cared, feed.Mood))
                continue;
            left[feed.Id]--;
            result.Add((animal, feed));
        }

        return result;
    }

    /// <summary>At most this many hours until it can eat again, 0 if it can eat now.</summary>
    public static int HoursToNextMeal(int food) => food > CanEat ? food - CanEat : 0;

    /// <summary>True if an animal the game does not let you select may just have eaten. With less food than this something else is wrong.</summary>
    public static bool MayHaveEaten(int food) => food >= CanEat - 1;

    /// <summary>What to tell about animals that ate a short while ago. Null if there are none.</summary>
    public static string? AlreadyFed(IEnumerable<int> foods)
    {
        var hours = foods.Select(HoursToNextMeal).Where(h => h > 0).ToList();
        if (hours.Count == 0)
            return null;
        var wait = hours.Max() == 1 ? "within 1 hour" : $"within {hours.Max()} hours";
        return hours.Count == 1 ? $"1 animal has already eaten. It can eat again {wait}." : $"{hours.Count} animals have already eaten. They can eat again {wait}.";
    }
}
