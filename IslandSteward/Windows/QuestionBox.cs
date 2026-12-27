using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

/// <summary>Asks before cowries are spent. Like the dashboard it uses no plugin services, so tools/Preview can draw it.</summary>
public sealed class QuestionBox
{
    private const float Width = 380;
    private SpendQuestion? shown;
    private bool never;

    /// <param name="answer">Yes or no, and whether to stop asking this.</param>
    public void Draw(SpendQuestion question, Action<bool, bool> answer)
    {
        if (this.shown != question)
        {
            this.shown = question;
            this.never = false;
        }

        ImGui.Dummy(new Vector2(Width * Ui.Scale, 0)); // the window is as wide as its content
        var right = ImGui.GetCursorPosX() + (Width * Ui.Scale);
        using var wrap = ImRaii.TextWrapPos(right);
        Ui.Tile(FontAwesomeIcon.Coins, Ui.Gold, 40);
        using (ImRaii.Group())
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 2)))
        {
            using (Ui.HeadingFont())
                ImGui.Text(question.Title);
            using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted))
                ImGui.TextUnformatted($"This costs {question.Total:N0} of your {question.Have:N0} seafarer's cowries.");
        }

        ImGui.Spacing();
        foreach (var (what, cowries) in question.Lines)
        {
            var price = $"{cowries:N0}";
            var top = ImGui.GetCursorPosY();
            using (ImRaii.TextWrapPos(right - (60 * Ui.Scale)))
                ImGui.TextUnformatted(what);
            var bottom = ImGui.GetCursorPosY();
            ImGui.SetCursorPos(new Vector2(right - ImGui.CalcTextSize(price).X, top));
            ImGui.Text(price);
            ImGui.SetCursorPosY(bottom);
        }

        ImGui.Spacing();
        ImGui.Checkbox(question.Kind == SpendKind.Granaries ? "Don't ask again for granaries" : "Don't ask again for seeds", ref this.never);
        Ui.Tooltip("Only counts if you say yes. You can turn the question back on in the settings.");
        ImGui.Spacing();

        var gap = ImGui.GetStyle().ItemSpacing.X;
        var size = new Vector2(((Width * Ui.Scale) - gap) / 2, 42 * Ui.Scale);
        if (Ui.Button("No, skip this", size))
            answer(false, false);
        ImGui.SameLine();
        if (Ui.Button($"Yes, spend {question.Total:N0}", size, true))
            answer(true, this.never);
    }
}
