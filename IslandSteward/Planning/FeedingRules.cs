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

    private const int SoonHungry = 12, BestMoodFromSweetfeed = 2;

    /// <summary>
    /// Sweetfeed lifts the mood by one, up to Content (2), and an animal eats again six hours after its last meal.
    /// So feed again while the mood can still rise, and otherwise only when it would starve within half a day.
    /// </summary>
    public static bool ShouldFeed(int food, int mood, bool cared) =>
        !cared && food <= CanEat && (food <= SoonHungry || mood < BestMoodFromSweetfeed);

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
