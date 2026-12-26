using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace IslandSteward.Windows;

public sealed class ConfigWindow : Window
{
    private readonly Configuration configuration;

    public ConfigWindow(Plugin plugin)
        : base("Island Steward settings###IslandStewardConfig", ImGuiWindowFlags.AlwaysAutoResize)
    {
        this.configuration = plugin.Configuration;
    }

    public override void Draw()
    {
        var open = this.configuration.OpenOnArrival;
        if (ImGui.Checkbox("Open the window when I arrive at my island", ref open))
        {
            this.configuration.OpenOnArrival = open;
            this.configuration.Save();
        }

        ImGui.Separator();
        ImGui.Text("Automation");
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

        var rest = this.configuration.ChooseRestDays;
        if (ImGui.Checkbox("Choose next week's rest days when filling the agenda", ref rest))
        {
            this.configuration.ChooseRestDays = rest;
            this.configuration.Save();
        }

        var days = this.configuration.GranaryDays;
        ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderInt("Days to send the granaries for (50 cowries a day each)", ref days, 1, 7))
            this.configuration.GranaryDays = days;
        if (ImGui.IsItemDeactivatedAfterEdit())
            this.configuration.Save();
    }
}
