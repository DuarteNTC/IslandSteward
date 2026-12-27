using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

public sealed partial class Dashboard
{
    private void DrawQuests()
    {
        var cards = Quests.Cards(this.Snapshot);
        var done = cards.Count(c => c.Status == QuestStatus.Done);
        Ui.Title(done == cards.Count ? "You finished every island quest" : $"{done} of {cards.Count} island quests done");
        Ui.Note(cards.FirstOrDefault(c => c.Status != QuestStatus.Done) switch
        {
            null => "There is nothing left to do here.",
            { CanStart: true } open => $"\"{open.Quest.Name}\" is open. The plugin can do it for you.",
            { } next => $"Next: \"{next.Quest.Name}\". Its button appears here once everything it needs is done.",
        });
        foreach (var card in cards)
            this.DrawQuest(card);
    }

    private void DrawQuest(QuestCard card) => Ui.Box("quest" + card.Quest.Id, "quest" + card.Quest.Id, -1, card.Status == QuestStatus.Done ? Ui.DoneCard : Ui.Card, () =>
    {
        var (icon, color, text, textColor) = card.Status switch
        {
            QuestStatus.Done => (FontAwesomeIcon.Check, Ui.Green, "Done", Ui.Good),
            QuestStatus.InJournal => (FontAwesomeIcon.Scroll, Ui.Orange, "In your journal", Ui.Accent),
            QuestStatus.Ready => (FontAwesomeIcon.Exclamation, Ui.Gold, "Ready", Ui.Accent),
            _ => (FontAwesomeIcon.Lock, Ui.Grey, "Not open yet", Ui.Muted),
        };
        var top = ImGui.GetCursorPosY();
        var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        var label = card.Status == QuestStatus.InJournal ? "Continue this quest" : "Do this quest";
        var button = card.CanStart ? new Vector2(Ui.WidthOf(label, true), 40 * Ui.Scale) : Vector2.Zero;
        var below = right - button.X < 330 * Ui.Scale; // too narrow to have the button beside the name
        Ui.Tile(icon, color, 40);
        using (ImRaii.Group())
        using (ImRaii.TextWrapPos(below ? right : right - button.X - (card.CanStart ? 14 * Ui.Scale : 0)))
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 2)))
        {
            using (Ui.HeadingFont())
                ImGui.TextUnformatted(card.Quest.Name);
            using (ImRaii.PushColor(ImGuiCol.Text, textColor))
                ImGui.TextUnformatted(card.Now == null ? text : $"{text}. Now: {card.Now}");
            using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted))
                ImGui.TextUnformatted("Reward: " + card.Quest.Reward);
        }

        var bottom = ImGui.GetCursorPosY();
        if (card.CanStart && !below)
        {
            ImGui.SetCursorPos(new Vector2(right - button.X, top));
            this.JobButton(JobKind.Quest, label, button, true, FontAwesomeIcon.Play);
            ImGui.SetCursorPosY(Math.Max(bottom, ImGui.GetCursorPosY()));
        }

        if (card.Status == QuestStatus.Done)
            return;
        if (card.Status != QuestStatus.InJournal)
        {
            foreach (var need in card.Requirements)
                DrawRequirement(need);
        }

        if (card.CanStart && below)
            this.JobButton(JobKind.Quest, label, new Vector2(ImGui.GetContentRegionAvail().X, button.Y), true, FontAwesomeIcon.Play);
    });

    private static void DrawRequirement(Requirement need)
    {
        var line = ImGui.GetTextLineHeight();
        ImGui.Dummy(new Vector2(40 * Ui.Scale, line));
        var middle = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
        Ui.Icon(need.Met ? FontAwesomeIcon.CheckCircle : FontAwesomeIcon.TimesCircle, middle, need.Met ? Ui.Good : Ui.Warn);
        ImGui.SameLine();
        using (ImRaii.Group())
        using (ImRaii.PushColor(ImGuiCol.Text, need.Met ? Ui.Muted : Ui.Text))
            ImGui.TextWrapped(need.Text);
        if (!need.Met && need.Hint != null)
            Ui.Tooltip(need.Hint);
    }
}
