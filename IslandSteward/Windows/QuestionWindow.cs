using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

/// <summary>Shows the question of the running job, also when the dashboard is closed.</summary>
public sealed class QuestionWindow : Window
{
    private readonly Plugin plugin;
    private readonly QuestionBox box = new();

    public QuestionWindow(Plugin plugin)
        : base("Island Steward asks###IslandStewardQuestion",
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings)
    {
        this.plugin = plugin;
        this.IsOpen = true; // DrawConditions decides
        this.ShowCloseButton = false;
        this.RespectCloseHotkey = false;
    }

    public override bool DrawConditions() => this.plugin.Runner.Question != null;

    public override void PreDraw()
    {
        Ui.Scale = ImGuiHelpers.GlobalScale;
        Ui.PushTheme();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Ui.Size(18, 16));
        ImGui.SetNextWindowPos(ImGui.GetMainViewport().GetCenter(), ImGuiCond.Appearing, new Vector2(.5f));
    }

    public override void Draw()
    {
        using var font = Ui.TextFont();
        if (this.plugin.Runner.Question is { } question)
            this.box.Draw(question, (yes, never) => this.Answer(question, yes, never));
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar();
        Ui.PopTheme();
    }

    private void Answer(SpendQuestion question, bool yes, bool never)
    {
        if (yes && never)
        {
            var config = this.plugin.Configuration;
            if (question.Kind == SpendKind.Granaries)
                config.AskBeforeGranaries = false;
            else if (question.Kind == SpendKind.Seeds)
                config.AskBeforeSeeds = false;
            else
                config.AskBeforePlants = false;
            config.Save();
        }

        this.plugin.Runner.Answer(yes);
    }
}
