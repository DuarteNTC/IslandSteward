using System.Collections.Generic;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <summary>Whether the player can fly on the island, in words.</summary>
public static class Flying
{
    public const uint Quest = 70181; // "The Land, Wind, and Sea"
    private const int Rank = 10;

    /// <summary>The game's flag alone is not enough: on 2026-12-26 it was already set on an island whose quest was not done.</summary>
    public static bool IsOpen(int rank, IReadOnlySet<uint> questsDone, bool gameAllows) => gameAllows && rank >= Rank && questsDone.Contains(Quest);

    public static string Describe(IslandSnapshot s)
    {
        if (s.CanFly)
            return "Unlocked";
        if (!s.QuestsDone.Contains(Quest))
            return "Not yet. Finish the quest \"The Land, Wind, and Sea\"" + (s.Rank < Rank ? $" and reach rank {Rank}" : string.Empty);
        return s.Rank < Rank ? $"Not yet. Reach rank {Rank}" : "Unlocked, but not active yet. Leave the island and come back once";
    }
}
