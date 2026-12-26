using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using IslandSteward.Automation;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

/// <summary>The tabs for the workshop agenda and for the automated jobs.</summary>
public sealed partial class MainWindow
{
    private static readonly string[] ToRecord =
    [
        "Craft a tool, for example the Iron Hatchet, once you can",
        "Give a tool to the mammet who needs it",
        "Catch one animal",
    ];

    private void DrawWorkshops()
    {
        var tracker = this.plugin.Tracker;
        if (tracker.Agenda is not { } plan)
        {
            ImGui.TextWrapped(tracker.Calculating ? "Calculating the best agenda..." : "There is no agenda to show yet.");
            return;
        }

        ImGui.Text($"This week: {plan.ThisWeek:N0} seafarer's cowries still to earn. Next week: {plan.NextWeek:N0}.");
        if (tracker.Calculating)
        {
            ImGui.SameLine();
            ImGui.TextColored(ImGuiColors.DalamudYellow, "Calculating again...");
        }
        else
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Calculate again"))
                tracker.RequestPlan();
        }

        foreach (var note in plan.Notes)
        {
            using var color = ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudYellow);
            ImGui.TextWrapped(note);
        }

        this.DrawJobButton("Fill the agenda", this.plugin.Jobs.FillAgenda,
            "Goes to the Tactful Taskmaster, reads all 14 days, and schedules every empty workshop day whose materials are already in your pouch. Days that already have crafts are left alone.");
        ImGui.Spacing();
        this.DrawAgendaTable(plan);
        ImGui.Spacing();
        this.DrawNeeds(plan);
    }

    private void DrawAgendaTable(AgendaPlan plan)
    {
        var crafts = this.plugin.Tracker.Workshops.Crafts;
        var count = plan.Days.Max(d => d.Workshops.Count);
        using var table = ImRaii.Table("agenda", count + 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders);
        if (!table)
            return;

        ImGui.TableSetupColumn("Day", ImGuiTableColumnFlags.WidthFixed, 95 * ImGuiHelpers.GlobalScale);
        for (var w = 0; w < count; w++)
            ImGui.TableSetupColumn($"Workshop {w + 1}", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Cowries", ImGuiTableColumnFlags.WidthFixed, 60 * ImGuiHelpers.GlobalScale);
        ImGui.TableHeadersRow();
        foreach (var day in plan.Days)
        {
            ImGui.TableNextColumn();
            ImGui.Text($"{day.Start.ToLocalTime():ddd d MMM}\nDay {day.Day + 1}");
            if (day.Existing)
                ImGui.TextColored(ImGuiColors.HealerGreen, "scheduled");
            for (var w = 0; w < count; w++)
            {
                ImGui.TableNextColumn();
                if (day.Rest)
                    ImGui.TextDisabled("rest");
                else
                    ImGui.TextWrapped(string.Join("\n", day.Workshops[w].Select(s => $"{s.Hour + 1:00}  {crafts[s.Craft - 1].Name}")));
            }

            ImGui.TableNextColumn();
            ImGui.Text(day.Rest ? "-" : $"{day.Value:N0}");
        }
    }

    private void DrawNeeds(AgendaPlan plan)
    {
        var missing = plan.Needs.Where(n => n.Missing > 0).ToList();
        ImGui.TextWrapped(missing.Count == 0 ? "All materials for this agenda and your next buildings are there." : "Still missing for this agenda and your next buildings:");
        if (missing.Count == 0)
            return;

        using var table = ImRaii.Table("needs", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;
        ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("Missing", ImGuiTableColumnFlags.WidthFixed, 60 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("From", ImGuiTableColumnFlags.WidthStretch, 1.2f);
        ImGui.TableSetupColumn("Needed", ImGuiTableColumnFlags.WidthFixed, 90 * ImGuiHelpers.GlobalScale);
        ImGui.TableHeadersRow();
        foreach (var need in missing)
        {
            ImGui.TableNextColumn();
            this.DrawIcon(need.Id);
            ImGui.Text(need.Item);
            ImGui.TableNextColumn();
            ImGui.TextColored(ImGuiColors.DalamudOrange, $"{need.Missing}");
            ImGui.TableNextColumn();
            ImGui.TextWrapped(this.Source(need));
            ImGui.TableNextColumn();
            ImGui.Text(need.By == DateTime.MaxValue ? "building" : $"{need.By.ToLocalTime():ddd d MMM}");
        }
    }

    private string Source(AgendaNeed need)
    {
        var data = this.plugin.Tracker.Data;
        return need.Source switch
        {
            SourceKind.Animal => "Your animals",
            SourceKind.Crop => "Cropland",
            SourceKind.Granary => "Granary: " + data.Expeditions.FirstOrDefault(e => e.Rare == need.Item)?.Name,
            _ when !need.Reachable => "Gathering, but not reachable yet",
            _ => "Gathering: " + string.Join(", ", data.Item(need.Item).Nodes),
        };
    }

    private void DrawAutomation()
    {
        var runner = this.plugin.Runner;
        if (runner.Running)
        {
            ImGui.TextColored(ImGuiColors.HealerGreen, runner.Current!);
            ImGui.SameLine();
            using (ImRaii.PushColor(ImGuiCol.Button, ImGuiColors.DalamudRed))
            {
                if (ImGui.Button("Stop"))
                    runner.Stop();
            }

            ImGui.TextWrapped(runner.Status);
        }
        else if (runner.LastError != null)
        {
            using var color = ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudOrange);
            ImGui.TextWrapped(runner.LastError);
        }

        var plan = this.plugin.Tracker.Agenda;
        this.DrawJobButton("Do everything", this.plugin.Jobs.Everything, "Runs all the jobs below, one after the other. If one fails, the next one still runs.");
        ImGui.Separator();
        this.DrawJobButton("Collect leavings", this.plugin.Jobs.CollectLeavings, "Walks to each of your animals and picks up what it dropped.");
        this.DrawJobButton("Feed animals", this.plugin.Jobs.FeedAnimals, "Feeds every animal that is hungry or could be happier. Makes Island Sweetfeed from apples if there is not enough.");
        this.DrawJobButton("Tend crops", this.plugin.Jobs.TendCrops, "Harvests what is ripe, sows the empty plots with what the agenda needs, and waters what is dry. Missing seeds are bought for 2 seafarer's cowries each, or gathered.");
        var upgrades = this.plugin.Tracker.Plan?.Goals.Where(g => g.Upgrade != null && g.Status == GoalStatus.Ready).ToList() ?? [];
        this.DrawJobButton("Finish and upgrade", this.plugin.Jobs.Build,
            "Clicks the sign of every building and landmark whose construction is over, then starts the upgrades you have materials for.\n" + (upgrades.Count == 0 ? "No upgrade is possible now." : "Spends the materials for: " + string.Join(", ", upgrades.Select(g => g.Name))));
        this.DrawJobButton("Send granaries", this.plugin.Jobs.Granaries,
            plan == null ? "Waiting for the plan." : string.Join("\n", plan.Granaries.Select(g => $"Granary {g.Granary + 1}: {this.plugin.Tracker.Data.Expeditions.First(e => e.Id == g.Expedition).Name}, {g.Reason}")));

        var gather = Jobs.MissingToGather(plan);
        this.DrawJobButton("Gather what is missing", this.plugin.Jobs.GatherMissing,
            gather.Count == 0 ? "Nothing that can be gathered is missing." : string.Join("\n", plan!.Needs.Where(n => gather.ContainsKey(n.Item)).Select(n => $"{n.Missing} {n.Item}")));
        this.DrawJobButton("Fill the agenda", this.plugin.Jobs.FillAgenda, "Schedules every empty workshop day whose materials are in your pouch.");

        if (plan is { Plant.Count: > 0 })
        {
            ImGui.Spacing();
            ImGui.TextWrapped("Next crops for the empty plots:");
            foreach (var choice in plan.Plant)
                ImGui.BulletText($"{choice.Plots} x {choice.Crop.Seed}{(choice.ForAgenda ? " (for the agenda)" : " (for EXP)")}");
        }

        ImGui.Separator();
        this.DrawRecorder();
        ImGui.Separator();
        ImGui.Text("Log");
        foreach (var line in runner.Log.AsEnumerable().Reverse())
            ImGui.TextWrapped(line);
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
            ImGui.TextColored(ImGuiColors.HealerGreen, $"Recording, {recorder.Lines:N0} lines");
        }
    }

    private void DrawJobButton(string name, Func<CancellationToken, Task> job, string description)
    {
        var runner = this.plugin.Runner;
        using (ImRaii.Disabled(runner.Running || !this.plugin.Tracker.Live))
        {
            if (ImGui.Button(name, new Vector2(190 * ImGuiHelpers.GlobalScale, 0)))
                runner.Start(name, job);
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            using var tooltip = ImRaii.Tooltip();
            using var wrap = ImRaii.TextWrapPos(350 * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted(this.plugin.Tracker.Live ? description : "Go to your island first.");
        }
    }
}
