using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using IslandSteward.Game;

namespace IslandSteward.Planning;

/// <param name="Object">Base id of the person or thing to interact with.</param>
public sealed record QuestTarget(uint Object, float X, float Y, float Z)
{
    public Vector3 Position => new(this.X, this.Y, this.Z);

    /// <summary>Things need a closer distance than people.</summary>
    public bool IsThing => this.Object is >= 2000000 and < 3000000;
}

/// <param name="Sequence">The game's number for the step. The last step of every quest is 255.</param>
/// <param name="Targets">Tried one after the other until the step is over. After the main one come those that repair it, such as companions left behind.</param>
/// <param name="OnFoot">Someone follows the character, or it carries something, so no mount and no Isle Return.</param>
public sealed record QuestStep(int Sequence, string Text, QuestTarget[] Targets, bool OnFoot = false);

/// <param name="Vision">The vision of the Felicitous Furball that has to be finished first.</param>
/// <param name="Steps">Empty if the plugin cannot do it, because it does not happen on the island.</param>
public sealed record QuestInfo(uint Id, string Name, int Rank, string Reward, string? Vision, QuestStep[] Steps);

public enum QuestStatus { Done, InJournal, Ready, Waiting }

/// <param name="Hint">What to do about it while it is not met.</param>
public sealed record Requirement(string Text, bool Met, string? Hint = null);

/// <summary>A quest with everything the quest page shows about it.</summary>
/// <param name="Now">The step the player is at, if the quest is in the journal.</param>
public sealed record QuestCard(QuestInfo Quest, QuestStatus Status, List<Requirement> Requirements, string? Now)
{
    public bool CanStart => this.Status is QuestStatus.Ready or QuestStatus.InJournal && this.Quest.Steps.Length > 0;
}

/// <summary>The six quests of the island. Steps, people and places come from the game's own files (sheet Quest, planevent.lgb).</summary>
public static class Quests
{
    /// <summary>Main story quest needed for the last island quest.</summary>
    public const uint GrowingLight = 70286;

    /// <summary>Gives every quest but the first one.</summary>
    public static readonly QuestTarget Courier = new(1044156, -276.4f, 40, 224.3f);

    private const string Await = "Wait for Tataru at the inlet in the west";

    private static readonly QuestTarget Emmanellain = new(1045629, -409.4f, 0.8f, 235.6f), SoldierTataru = new(1046221, -303.1f, 40, 244.8f),
        FirstCrate = new(2013542, -247, 55.5f, 157.3f), SecondCrate = new(2013546, -244.2f, 55.3f, 155.7f);

    // In order. Each one also needs the one before it.
    public static readonly QuestInfo[] All =
    [
        new(70179, "Seeking Sanctuary", 1, "Unlocks the island", null, []),
        new(70181, "The Land, Wind, and Sea", 9, "Isle Farmhand's set, flying from rank 10", "The Perfect Paradise",
            [new(255, Await, [new(2013035, -389.9f, 3.3f, 238.4f)])]),
        new(70265, "A Far Eastern Yarn", 12, "Isle Shepherd's set", null,
            [new(255, Await, [new(2013296, -389.9f, 3.3f, 238.4f)])]),
        new(70299, "An Ideal Marriage", 15, "Baronial set, Uncharted Course landmark", "The Land of Luxury",
        [
            new(1, Await, [new(2013322, -390, 3.3f, 238)]),
            new(2, "Ask Emmanellain to come along", [Emmanellain]),
            new(3, "Show the cozy cabin to Emmanellain and Sicard", [new(1045630, -297.71f, 40.24f, 220.82f), Emmanellain], true),
            new(4, "Show the view from the cliffs to Emmanellain and Sicard", [new(1045630, -316.51f, 107, 359.13f), Emmanellain], true),
            new(255, "Speak with Tataru at the beach", [new(1045729, -414.5f, 0.1f, 237.9f)]),
        ]),
        new(70329, "The Sweetest Thing", 19, "Recreationisle set, Aetherial Arbor landmark", "An Idyllic Island",
        [
            new(1, Await, [new(2013540, -389.9f, 3.3f, 238.2f)]),
            new(2, "Speak with Wilfsunn", [new(1046218, -301.9f, 40, 245)]),
            new(3, "Speak with Bloewyda", [new(1046219, -303.8f, 40, 244.5f)]),
            new(4, "Speak with the tidy tinkerer", [new(1046222, -246.1f, 55.1f, 156)]),
            new(5, "Pick up the first crate", [FirstCrate]),
            new(6, "Carry the first crate to the inlet", [new(2013544, -387, 4.2f, 258), FirstCrate], true),
            new(7, "Speak with the tidy tinkerer again", [new(1046240, -244.8f, 55.1f, 157.1f)]),
            new(8, "Pick up the second crate", [SecondCrate]),
            new(9, "Carry the second crate to the inlet", [new(2013547, -386.8f, 4.1f, 257.4f), SecondCrate], true),
            new(10, "Take a rest at the beach", [new(2013549, -410.8f, 0.6f, 236.1f)]),
            new(255, "Speak with Bloewyda", [new(1046223, -394.1f, 2.7f, 236.3f)]),
        ]),
        new(70330, "Where Worries Melt Away", 19, "Garlean Cheese, end of the story", null,
        [
            new(1, Await, [new(2013553, -389.8f, 3.3f, 238)]),
            new(2, "Speak with Tataru", [SoldierTataru]),
            new(3, "Bring the clothes to the enthusiastic soldier and to Jullus", [new(1046279, -147.1f, 48.3f, 164.4f), new(1046281, -118.2f, 91.6f, 398.8f)]),
            new(4, "Speak with Tataru again", [SoldierTataru]),
            new(255, "Speak with Jullus", [new(1046284, -402.2f, 1.7f, 226.5f)]),
        ]),
    ];

    public static List<QuestCard> Cards(IslandSnapshot s)
    {
        var cards = new List<QuestCard>();
        for (var i = 0; i < All.Length; i++)
        {
            var quest = All[i];
            var needs = new List<Requirement>();
            if (i == 0)
                needs.Add(new("Main story quest \"Endwalker\"", true));
            else
                needs.Add(new($"Quest \"{All[i - 1].Name}\"", s.QuestsDone.Contains(All[i - 1].Id)));
            if (quest.Rank > 1)
                needs.Add(new(s.Rank < quest.Rank ? $"Island rank {quest.Rank}, you are at {s.Rank}" : $"Island rank {quest.Rank}", s.Rank >= quest.Rank));
            if (quest.Vision is { } vision)
            {
                var done = Planner.IsVisionDone(s, vision);
                if (!done)
                    needs.AddRange(Planner.VisionNeeds(s, vision));
                needs.Add(new($"Vision \"{vision}\"", done, "Talk to the Felicitous Furball once everything above is done. Visions come one after the other."));
            }

            if (quest.Id == 70330)
                needs.Add(new("Main story quest \"Growing Light\"", s.QuestsDone.Contains(GrowingLight)));

            var status = s.QuestsDone.Contains(quest.Id) ? QuestStatus.Done
                : s.QuestsAccepted.Contains(quest.Id) ? QuestStatus.InJournal
                : needs.All(n => n.Met) ? QuestStatus.Ready : QuestStatus.Waiting;
            var now = status == QuestStatus.InJournal ? quest.Steps.FirstOrDefault(q => q.Sequence == s.QuestSteps.GetValueOrDefault(quest.Id))?.Text : null;
            cards.Add(new(quest, status, needs, now));
        }

        return cards;
    }

    /// <summary>The quest that can be done now. There is never more than one, because each needs the one before it.</summary>
    public static QuestCard? Open(IslandSnapshot s) => Cards(s).FirstOrDefault(c => c.CanStart);
}
