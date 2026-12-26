using System.Collections.Generic;

namespace IslandSteward.Planning;

public enum GoalKind { Tool, Expansion, Cabin, Field, Workshop, Granary, Landmark, Cave, Vision, Quest }

public enum GoalStatus
{
    /// <summary>Construction is over and only needs confirming at the logboard.</summary>
    Confirm,
    Ready,
    NeedMaterials,

    /// <summary>The rank is high enough, but another goal has to come first.</summary>
    Blocked,
    InProgress,
    RankTooLow,
    Done,
}

/// <param name="Rank">Sanctuary rank at which it becomes possible.</param>
/// <param name="Exp">Island EXP it gives once.</param>
/// <param name="Hours">Construction time.</param>
/// <param name="Note">What to do, or what is missing.</param>
public sealed record Goal(string Name, GoalKind Kind, int Rank, int Exp, int Cowries, IReadOnlyDictionary<string, int> Materials, int Hours = 0)
{
    public GoalStatus Status { get; set; }
    public string Note { get; set; } = string.Empty;

    /// <summary>Set if this raises a building that already stands. Slot counts from 0.</summary>
    public BuildingUpgrade? Upgrade { get; init; }

    /// <summary>The sign where the building is upgraded, and clicked when construction is over.</summary>
    public uint? Logboard { get; init; }
}

public sealed record BuildingUpgrade(GoalKind Kind, int Slot, int Level);

public sealed record QuestInfo(uint Id, string Name, int Rank, string Reward, string? Vision);

public static class Quests
{
    /// <summary>Main story quest needed for the last island quest.</summary>
    public const uint GrowingLight = 70286;

    // In order. Each one also needs the one before it.
    public static readonly QuestInfo[] All =
    [
        new(70179, "Seeking Sanctuary", 1, "Unlocks the island", null),
        new(70181, "The Land, Wind, and Sea", 9, "Isle Farmhand's set, flying from rank 10", "The Perfect Paradise"),
        new(70265, "A Far Eastern Yarn", 12, "Isle Shepherd's set", null),
        new(70299, "An Ideal Marriage", 15, "Baronial set, Uncharted Course landmark", "The Land of Luxury"),
        new(70329, "The Sweetest Thing", 19, "Recreationisle set, Aetherial Arbor landmark", "An Idyllic Island"),
        new(70330, "Where Worries Melt Away", 19, "Garlean Cheese, end of the story", null),
    ];
}
