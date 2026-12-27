using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using IslandSteward.Game;
using IslandSteward.Planning;

namespace IslandSteward.Automation;

/// <summary>Does the island quest that is open, step by step. The game's own step number tells whether a step worked.</summary>
public sealed partial class Jobs
{
    private const int QuestRounds = 3, LongestScene = 15 * 60000;

    public async Task DoQuest(CancellationToken token)
    {
        tracker.ReadNow();
        if (Quests.Open(tracker.Snapshot!)?.Quest is not { } quest)
            throw new JobException("No island quest is open right now.");
        Runner.ScenesExpected = true;
        try
        {
            if (!GameActions.HasQuest(quest.Id))
            {
                runner.Show($"Getting \"{quest.Name}\" from the Curious Courier");
                if (!await this.TryTarget(quest.Id, Quests.Courier, false, () => GameActions.HasQuest(quest.Id) || GameActions.IsQuestDone(quest.Id), token))
                    throw new JobException($"The Curious Courier did not offer \"{quest.Name}\".");
                runner.Say($"Accepted \"{quest.Name}\".");
            }

            while (!GameActions.IsQuestDone(quest.Id))
            {
                var number = GameActions.QuestStep(quest.Id);
                if (!GameActions.HasQuest(quest.Id) || quest.Steps.FirstOrDefault(s => s.Sequence == number) is not { } step)
                    throw new JobException($"\"{quest.Name}\" is at a step the plugin does not know ({number}). Please do it yourself, then press the button again.");
                runner.Show(step.Text);
                if (!await this.DoStep(quest, step, token))
                    throw new JobException($"This step did not work: {step.Text}. Please do it yourself, then press the button again.");
                runner.Say(step.Text + ": done.");
            }

            runner.Say($"Finished \"{quest.Name}\". Reward: {quest.Reward}.");
        }
        finally
        {
            Runner.ScenesExpected = false;
        }

        tracker.ReadNow();
    }

    private async Task<bool> DoStep(QuestInfo quest, QuestStep step, CancellationToken token)
    {
        for (var round = 0; round < QuestRounds; round++)
        {
            foreach (var target in step.Targets)
            {
                if (await this.TryTarget(quest.Id, target, step.OnFoot, IsOver, token))
                    return true;
            }
        }

        return false;

        bool IsOver() => GameActions.IsQuestDone(quest.Id) || GameActions.QuestStep(quest.Id) != step.Sequence;
    }

    /// <summary>Goes to a target and deals with it. True once the step is over. False if it is not there or did not help.</summary>
    private async Task<bool> TryTarget(uint quest, QuestTarget target, bool onFoot, Func<bool> isOver, CancellationToken token)
    {
        var range = target.IsThing ? 1.5f : 3;
        await Runner.Until(() => !GameActions.Busy && !GameActions.InScene, 20000, token);
        if (!await mover.GoTo(target.Position, range, token, reach: range, escort: onFoot))
        {
            Plugin.Log.Information("Quest target {Object} cannot be reached from {Position}", target.Object, GameActions.Position);
            return false;
        }

        await this.GetOffMount(token);
        await StandStill(token);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            // Entering the place can be enough, and companions may still be on their way.
            await Runner.Until(() => isOver() || Find() != null, 6000, token);
            if (isOver())
                return true;
            if (Find() is not { } found)
                return false;
            if (Vector3.Distance(found.Position, GameActions.Position) > range + 1)
                await mover.GoTo(found.Position, range, token, reach: range, escort: onFoot);
            await Runner.Until(() => !GameActions.Busy, 5000, token);
            if (Find() is not { } ready)
                return false;
            var accepted = GameActions.Interact(ready);
            var answered = await Runner.Until(() => isOver() || GameActions.Busy || GameActions.InScene, 1500, token);
            Plugin.Log.Information("Quest target {Object} ({Name}): accepted {Accepted}, answered {Answered}", target.Object, ready.Name.TextValue, accepted, answered);
            if (!answered)
                continue; // clicks right after walking are sometimes ignored
            await PlayScene(quest, token);
            if (await Runner.Until(isOver, 1500, token))
                return true;
            if (attempt == 1)
                return false; // it did talk twice, but that is not what the step needs
        }

        return false;

        Dalamud.Game.ClientState.Objects.Types.IGameObject? Find() => GameActions.FindForQuest(target.Object, target.Position, 15);
    }

    /// <summary>Reads on and answers until the conversation or scene is over. Text boxes are clicked away by Runner.Wait.</summary>
    private static async Task PlayScene(uint quest, CancellationToken token)
    {
        var end = Environment.TickCount64 + LongestScene;
        var quietSince = Environment.TickCount64;
        var filled = 0;
        while (Environment.TickCount64 - quietSince < 1200)
        {
            if (Environment.TickCount64 > end)
                throw new JobException("The quest waits for something the plugin does not know. Please go on yourself, then press the button again.");
            if (GameActions.AnswerQuest(quest, ref filled) is { } answer)
            {
                Plugin.Log.Information("Quest: {Answer}", answer);
                quietSince = Environment.TickCount64;
                await Runner.Wait(500, token);
                continue;
            }

            if (GameActions.Busy || GameActions.InScene)
                quietSince = Environment.TickCount64;
            await Runner.Wait(50, token);
        }
    }
}
