using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

/// <summary>Asks before cowries are spent or plants are dug up. Like the dashboard it uses no plugin services, so tools/Preview can draw it.</summary>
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
        var plants = question.Kind == SpendKind.Plants;
        Head(plants ? FontAwesomeIcon.Seedling : FontAwesomeIcon.Coins, plants ? Ui.Green : Ui.Gold, question.Title,
            plants ? "Your crafts need none of the plants that are removed. What was growing there is lost." : $"This costs {question.Total:N0} of your {question.Have:N0} seafarer's cowries.");

        ImGui.Spacing();
        foreach (var (what, cowries) in question.Lines)
        {
            if (plants)
            {
                ImGui.TextUnformatted(what);
                continue;
            }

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
        ImGui.Checkbox(question.Kind switch { SpendKind.Granaries => "Don't ask again for granaries", SpendKind.Seeds => "Don't ask again for seeds", _ => "Don't ask again before replacing plants" }, ref this.never);
        Ui.Tooltip("Only counts if you say yes. You can turn the question back on in the settings.");
        ImGui.Spacing();

        var gap = ImGui.GetStyle().ItemSpacing.X;
        var size = new Vector2(((Width * Ui.Scale) - gap) / 2, 42 * Ui.Scale);
        if (Ui.Button("No, skip this", size))
            answer(false, false);
        ImGui.SameLine();
        if (Ui.Button(plants ? "Yes, replace" : $"Yes, spend {question.Total:N0}", size, true))
            answer(true, this.never);
    }

    private static void Head(FontAwesomeIcon icon, Vector4 color, string title, string text)
    {
        Ui.Tile(icon, color, 40);
        using (ImRaii.Group())
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 2)))
        {
            using (Ui.HeadingFont())
                ImGui.TextUnformatted(title);
            using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted))
                ImGui.TextUnformatted(text);
        }
    }
}
