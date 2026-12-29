using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace IslandSteward.Windows;

public sealed class ConfigWindow : Window
{
    private static readonly string[] ToRecord =
    [
        "Craft a tool, for example the Iron Hatchet, once you can",
        "Give a tool to the mammet who needs it",
        "Catch one animal",
    ];

    private readonly Plugin plugin;
    private readonly Configuration configuration;

    public ConfigWindow(Plugin plugin)
        : base("Island Steward settings###IslandStewardConfig", ImGuiWindowFlags.AlwaysAutoResize)
    {
        this.plugin = plugin;
        this.configuration = plugin.Configuration;
    }

    public override void PreDraw()
    {
        Ui.Scale = ImGuiHelpers.GlobalScale;
        Ui.PushTheme();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Ui.Size(18, 16));
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar();
        Ui.PopTheme();
    }

    public override void Draw()
    {
        using var font = Ui.TextFont();
        using var wrap = ImRaii.TextWrapPos(ImGui.GetCursorPosX() + (560 * Ui.Scale)); // the window is as wide as its content
        var open = this.configuration.OpenOnArrival;
        if (ImGui.Checkbox("Open the window when I arrive at my island", ref open))
        {
            this.configuration.OpenOnArrival = open;
            this.configuration.Save();
        }

        ImGui.Separator();
        Ui.Heading("Automation");
        var chocobo = this.configuration.Mount != 0;
        if (ImGui.Checkbox("Ride the company chocobo (small, gets stuck less). Off: mount roulette", ref chocobo))
        {
            this.configuration.Mount = chocobo ? 1u : 0u;
            this.configuration.Save();
        }

        var fly = this.configuration.Fly;
        if (ImGui.Checkbox("Fly when the island allows it", ref fly))
        {
            this.configuration.Fly = fly;
            this.configuration.Save();
        }

        var skip = this.configuration.SkipScenes;
        if (ImGui.Checkbox("Skip the scene when a building or landmark is finished", ref skip))
        {
            this.configuration.SkipScenes = skip;
            this.configuration.Save();
        }

        var rest = this.configuration.ChooseRestDays;
        if (ImGui.Checkbox("Choose next week's rest days when filling the agenda", ref rest))
        {
            this.configuration.ChooseRestDays = rest;
            this.configuration.Save();
        }

        var ahead = this.configuration.ScheduleAhead;
        if (ImGui.Checkbox("Fill the agenda before all materials are there", ref ahead))
        {
            this.configuration.ScheduleAhead = ahead;
            this.configuration.Save();
        }

        var days = this.configuration.GranaryDays;
        ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderInt("Days to send the granaries for (50 cowries a day each)", ref days, 1, 7))
            this.configuration.GranaryDays = days;
        if (ImGui.IsItemDeactivatedAfterEdit())
            this.configuration.Save();

        var askGranaries = this.configuration.AskBeforeGranaries;
        if (ImGui.Checkbox("Ask before spending cowries on granaries", ref askGranaries))
        {
            this.configuration.AskBeforeGranaries = askGranaries;
            this.configuration.Save();
        }

        var askSeeds = this.configuration.AskBeforeSeeds;
        if (ImGui.Checkbox("Ask before spending cowries on seeds", ref askSeeds))
        {
            this.configuration.AskBeforeSeeds = askSeeds;
            this.configuration.Save();
        }

        var fix = this.configuration.FixCrops;
        if (ImGui.Checkbox("Replace plants the crafts do not need when tending crops", ref fix))
        {
            this.configuration.FixCrops = fix;
            this.configuration.Save();
        }

        Ui.Tooltip("Only when a craft in your agenda would lack its crops otherwise. The Fix crops button works either way.");
        var askPlants = this.configuration.AskBeforePlants;
        if (ImGui.Checkbox("Ask before replacing plants", ref askPlants))
        {
            this.configuration.AskBeforePlants = askPlants;
            this.configuration.Save();
        }

        var tries = this.configuration.CatchTries;
        ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderInt("Tries for each animal to catch", ref tries, 5, 30))
            this.configuration.CatchTries = Math.Clamp(tries, 5, 30);
        if (ImGui.IsItemDeactivatedAfterEdit())
            this.configuration.Save();
        Ui.Tooltip("Each try uses up one restraint. Average-sized animals break free about four times out of five.");
        var flawless = this.configuration.MakeFlawless;
        if (ImGui.Checkbox("Make a Flawless restraint when an animal keeps breaking free (rank 20)", ref flawless))
        {
            this.configuration.MakeFlawless = flawless;
            this.configuration.Save();
        }

        Ui.Tooltip("After 5 failures. It always catches, but costs 25 each of five materials, some of them rare.\nOne you already have is used either way.");

        if (ImGui.Button("Make the walk map again"))
        {
            this.configuration.MapMadeFor = string.Empty;
            this.configuration.Save();
        }

        Ui.Tooltip("Use this if your character runs into something that was built. The next job then has vnavmesh make its map of the island again.");
        if (this.configuration.MapMadeFor.Length == 0)
        {
            ImGui.SameLine();
            ImGui.Text("The next job does it.");
        }

        ImGui.Separator();
        this.DrawRecorder();
        ImGui.Separator();
        ImGui.TextWrapped("Farm routes: Explorer's Icebox, by Ice. Workshop supply data: Overseas Casuals. Island facts: the FFXIV wiki. Thank you!");
        if (ImGui.Button("Everyone who helped"))
            Dalamud.Utility.Util.OpenLink("https://github.com/DuarteNTC/IslandSteward#credits");
        Ui.Tooltip("Opens the credits on GitHub in your browser.");
    }

    private void DrawRecorder()
    {
        var recorder = this.plugin.Recorder;
        ImGui.TextWrapped("Teach the plugin: press Record, do each of these once by hand, then press Stop. The recording stays on this PC.");
        foreach (var step in ToRecord)
            ImGui.BulletText(step);
        if (!recorder.Active)
        {
            using (ImRaii.Disabled(!this.plugin.Tracker.Live))
            {
                if (ImGui.Button("Record"))
                    recorder.Start();
            }

            if (recorder.File != null)
            {
                ImGui.SameLine();
                ImGui.Text($"Saved {recorder.Lines:N0} lines.");
            }
        }
        else
        {
            if (ImGui.Button("Stop recording"))
                recorder.Stop();
            ImGui.SameLine();
            ImGui.TextColored(Ui.Good, $"Recording, {recorder.Lines:N0} lines");
        }
    }
}
