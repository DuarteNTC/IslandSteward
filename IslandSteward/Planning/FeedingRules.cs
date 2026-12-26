namespace IslandSteward.Planning;

public static class FeedingRules
{
    /// <summary>Hours of food after a meal.</summary>
    public const int Full = 36;

    private const int HoursBetweenMeals = 6, SoonHungry = 12, BestMoodFromSweetfeed = 2;

    /// <summary>
    /// Sweetfeed lifts the mood by one, up to Content (2), and an animal eats again six hours after its last meal.
    /// So feed again while the mood can still rise, and otherwise only when it would starve within half a day.
    /// </summary>
    public static bool ShouldFeed(int food, int mood, bool cared) =>
        !cared && food <= Full - HoursBetweenMeals && (food <= SoonHungry || mood < BestMoodFromSweetfeed);
}
