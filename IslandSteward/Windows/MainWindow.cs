using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using IslandSteward.Game;
using IslandSteward.Planning;
using Item = Lumina.Excel.Sheets.Item;

namespace IslandSteward.Windows;

public sealed partial class MainWindow : Window
{
    private static readonly string[] Roman = ["-", "I", "II", "III", "IV", "V"];
    private static readonly string[] Moods = ["Hostile", "Unhappy", "Content", "Chipper", "Gleeful"];

    private readonly Plugin plugin;
    private readonly Dictionary<uint, uint> icons = [];

    // Text after ### is the stable window ID, so the visible title can change freely.
    public MainWindow(Plugin plugin)
        : base("Island Steward###IslandStewardMain")
    {
        this.plugin = plugin;
        this.Size = new Vector2(720, 560);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(480, 300),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void Draw()
    {
        var tracker = this.plugin.Tracker;
        if (tracker.Snapshot is not { } s || tracker.Plan is not { } plan)
        {
            ImGui.TextWrapped("Travel to your own Island Sanctuary once, so the plugin can read it.");
            return;
        }

        if (!tracker.Live)
            ImGui.TextColored(ImGuiColors.DalamudYellow, $"Away from the island. Showing the state from {s.TakenAt:g}.");
        this.DrawHeader(s, plan);

        using var tabs = ImRaii.TabBar("tabs");
        if (!tabs)
            return;

        DrawTab("Next", () => this.DrawNext(plan, s));
        DrawTab("Workshops", this.DrawWorkshops);
        DrawTab("Automation", this.DrawAutomation);
        DrawTab("Goals to rank 20", () => this.DrawGoals(plan, s));
        DrawTab("Materials", () => this.DrawMaterials(plan));
        DrawTab("Island", () => this.DrawIsland(s));
        DrawTab("EXP", () => DrawExp(plan));
    }

    private static void DrawTab(string name, Action draw)
    {
        using var tab = ImRaii.TabItem(name);
        if (!tab)
            return;
        using var child = ImRaii.Child(name);
        if (child)
            draw();
    }

    private static (string Text, Vector4 Color) Describe(GoalStatus status) => status switch
    {
        GoalStatus.Confirm => ("Confirm it", ImGuiColors.HealerGreen),
        GoalStatus.Ready => ("Ready", ImGuiColors.HealerGreen),
        GoalStatus.NeedMaterials => ("Missing items", ImGuiColors.DalamudOrange),
        GoalStatus.Blocked => ("Waiting", ImGuiColors.DalamudYellow),
        GoalStatus.InProgress => ("Building", ImGuiColors.TankBlue),
        GoalStatus.Done => ("Done", ImGuiColors.DalamudGrey),
        _ => ("Rank too low", ImGuiColors.DalamudGrey),
    };

    private void DrawHeader(IslandSnapshot s, Plan plan)
    {
        ImGui.Text($"Sanctuary rank {s.Rank}");
        if (s.Rank < Planner.MaxRank)
        {
            var needed = this.plugin.Tracker.Data.RankExp[s.Rank - 1];
            ImGui.SameLine();
            ImGui.ProgressBar((float)s.Exp / needed, new Vector2(-1, 0), $"{s.Exp:N0} / {needed:N0}");
        }

        ImGui.TextWrapped($"Vision: {plan.Vision}. {plan.Objective}");
        ImGui.Text($"Seafarer's cowries: {s.SeafarerCowries:N0}");
        ImGui.Separator();
    }

    private void DrawNext(Plan plan, IslandSnapshot s)
    {
        foreach (var line in plan.Advice)
        {
            ImGui.Bullet();
            ImGui.SameLine();
            ImGui.TextWrapped(line);
        }

        ImGui.Spacing();
        var next = plan.Goals.Where(g => g.Status is not (GoalStatus.Done or GoalStatus.RankTooLow)).OrderBy(g => g.Status).ToList();
        if (next.Count == 0)
            ImGui.TextWrapped(s.Rank < Planner.MaxRank ? "Nothing to build at this rank. Keep the workshops running to level up." : "Everything is done.");
        else
            this.DrawGoalTable("next", next);
    }

    private void DrawGoals(Plan plan, IslandSnapshot s)
    {
        var showDone = this.plugin.Configuration.ShowDoneGoals;
        if (ImGui.Checkbox("Show finished goals", ref showDone))
        {
            this.plugin.Configuration.ShowDoneGoals = showDone;
            this.plugin.Configuration.Save();
        }

        foreach (var rank in plan.Goals.GroupBy(g => g.Rank))
        {
            var open = rank.Count(g => g.Status != GoalStatus.Done);
            if (open == 0 && !showDone)
                continue;
            var exp = rank.Where(g => g.Status != GoalStatus.Done).Sum(g => g.Exp);
            if (ImGui.CollapsingHeader($"Rank {rank.Key}: {open} left, {exp:N0} EXP###rank{rank.Key}", rank.Key <= s.Rank ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None))
                this.DrawGoalTable($"goals{rank.Key}", rank.Where(g => showDone || g.Status != GoalStatus.Done));
        }
    }

    private void DrawGoalTable(string id, IEnumerable<Goal> goals)
    {
        using var table = ImRaii.Table(id, 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;

        ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthFixed, 95 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Goal", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("EXP", ImGuiTableColumnFlags.WidthFixed, 55 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("What to do", ImGuiTableColumnFlags.WidthStretch, 1.3f);
        ImGui.TableHeadersRow();
        foreach (var goal in goals)
        {
            var (text, color) = Describe(goal.Status);
            ImGui.TableNextColumn();
            ImGui.TextColored(color, text);
            ImGui.TableNextColumn();
            ImGui.TextWrapped(goal.Name);
            if (goal.Materials.Count > 0 && ImGui.IsItemHovered())
                this.DrawMaterialTooltip(goal);
            ImGui.TableNextColumn();
            ImGui.Text(goal.Exp > 0 ? $"{goal.Exp:N0}" : "-");
            ImGui.TableNextColumn();
            ImGui.TextWrapped(goal.Note);
        }
    }

    private void DrawMaterialTooltip(Goal goal)
    {
        using var tooltip = ImRaii.Tooltip();
        foreach (var (name, count) in goal.Materials)
        {
            var item = this.plugin.Tracker.Data.Item(name);
            this.DrawIcon(item.Id);
            ImGui.Text($"{this.plugin.Tracker.Snapshot!.Stock.GetValueOrDefault(item.Id)} / {count} {name}");
        }

        if (goal.Hours > 0)
            ImGui.Text($"Takes about {goal.Hours} h to build");
    }

    private void DrawMaterials(Plan plan)
    {
        ImGui.TextWrapped("Everything needed for the goals that are left. Items already promised to your workshops are not subtracted.");
        using var table = ImRaii.Table("materials", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.ScrollY);
        if (!table)
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Material", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("Have / need", ImGuiTableColumnFlags.WidthFixed, 85 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Missing", ImGuiTableColumnFlags.WidthFixed, 55 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("From rank", ImGuiTableColumnFlags.WidthFixed, 70 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthStretch, 1.4f);
        ImGui.TableHeadersRow();
        foreach (var m in plan.Materials)
        {
            ImGui.TableNextColumn();
            this.DrawIcon(m.Item.Id);
            ImGui.Text(m.Item.Name);
            ImGui.TableNextColumn();
            ImGui.Text($"{m.Have} / {m.Need}");
            ImGui.TableNextColumn();
            ImGui.TextColored(m.Missing > 0 ? ImGuiColors.DalamudOrange : ImGuiColors.HealerGreen, $"{m.Missing}");
            ImGui.TableNextColumn();
            ImGui.Text($"{m.FirstRank}");
            ImGui.TableNextColumn();
            ImGui.TextWrapped(m.Source);
        }
    }

    private void DrawIsland(IslandSnapshot s)
    {
        var data = this.plugin.Tracker.Data;
        ImGui.Text($"Cozy cabin: level {Roman[Math.Clamp(s.Cabin, 0, 5)]}");
        for (var i = 0; i < s.Workshops.Count; i++)
            DrawBuilding($"Workshop {i + 1}", s.Workshops[i]);
        for (var i = 0; i < s.Granaries.Count; i++)
        {
            DrawBuilding($"Granary {i + 1}", s.Granaries[i]);
            if (s.Granaries[i].Level == 0 || i >= s.GranaryRuns.Count)
                continue;
            var run = s.GranaryRuns[i];
            var place = !s.GranariesKnown ? "open the granary window once to see it" : run.DaysLeft > 0 ? data.Expeditions.FirstOrDefault(e => e.Id == run.Expedition)?.Name ?? "?" : "no expedition";
            ImGui.SameLine();
            ImGui.Text($"- {place}, {run.DaysLeft} days left, {run.RareWaiting} rare items to collect");
        }

        for (var i = 0; i < s.Landmarks.Count; i++)
        {
            var l = s.Landmarks[i];
            var name = l.Id == 0 ? "empty" : data.Landmarks.FirstOrDefault(x => x.Id == l.Id)?.Name ?? "?";
            ImGui.Text($"Landmark {i + 1}: {name}{Construction(l.HoursLeft, l.Constructing)}");
        }

        DrawBuilding("Cropland", s.Cropland);
        DrawBuilding("Pasture", s.Pasture);

        if (ImGui.CollapsingHeader($"Crops ({s.Crops.Count(c => c.Type != 0)} of {s.Crops.Count})###crops"))
        {
            for (var i = 0; i < s.Crops.Count; i++)
            {
                var c = s.Crops[i];
                ImGui.Text(c.Type == 0
                    ? $"{i + 1}. Empty"
                    : $"{i + 1}. {data.Crops.GetValueOrDefault(c.Type, "?")}: growth {c.Growth}, water {c.Water}{Care(c.Cared, c.CareHalted, c.Yield)}");
            }
        }

        if (ImGui.CollapsingHeader($"Animals ({s.Animals.Count})###animals"))
        {
            foreach (var a in s.Animals)
            {
                var mood = a.Mood < Moods.Length ? Moods[a.Mood] : "?";
                var ready = a.LeavingsReady ? ", leavings ready" : string.Empty;
                ImGui.Text($"{data.Animals.GetValueOrDefault(a.Type, "?")}: {mood}, starves in {a.Food} h{ready}{Care(a.Cared, a.CareHalted, 0)}");
            }
        }
    }

    private static string Construction(int hours, bool constructing) =>
        !constructing ? string.Empty : hours == 0 ? " (finished, confirm it)" : $" (building, {hours} h left)";

    private static string Care(bool cared, bool halted, int stored) =>
        !cared ? string.Empty : (halted ? ", paid care stopped" : ", paid care") + (stored > 0 ? $", {stored} stored" : string.Empty);

    private static void DrawBuilding(string name, BuildingState b) =>
        ImGui.Text(b.Level == 0 ? $"{name}: not built" : $"{name}: level {Roman[Math.Clamp(b.Level, 0, 5)]}{Construction(b.HoursLeft, b.Constructing)}");

    private static void DrawExp(Plan plan)
    {
        ImGui.TextWrapped($"Workshops running all day, 5 days a week: about {plan.DailyWorkshopExp:N0} EXP a day. " +
            $"Crops and animals tended by hand: up to {plan.DailyCareExp:N0} more. The estimate assumes both, and that every goal is done.");
        using var table = ImRaii.Table("exp", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;

        ImGui.TableSetupColumn("Rank");
        ImGui.TableSetupColumn("EXP left");
        ImGui.TableSetupColumn("From goals");
        ImGui.TableSetupColumn("Days");
        ImGui.TableHeadersRow();
        foreach (var f in plan.Forecast)
        {
            ImGui.TableNextColumn();
            ImGui.Text($"{f.Rank} to {f.Rank + 1}");
            ImGui.TableNextColumn();
            ImGui.Text($"{f.ExpLeft:N0}");
            ImGui.TableNextColumn();
            ImGui.Text($"{f.GoalExp:N0}");
            ImGui.TableNextColumn();
            ImGui.Text($"{f.Days:0.#}");
        }

        ImGui.TableNextColumn();
        ImGui.Text("Total");
        ImGui.TableNextColumn();
        ImGui.Text($"{plan.Forecast.Sum(f => f.ExpLeft):N0}");
        ImGui.TableNextColumn();
        ImGui.Text($"{plan.Forecast.Sum(f => f.GoalExp):N0}");
        ImGui.TableNextColumn();
        ImGui.Text($"{plan.Forecast.Sum(f => f.Days):0}");
    }

    private void DrawIcon(uint itemId)
    {
        if (!this.icons.TryGetValue(itemId, out var icon))
            this.icons[itemId] = icon = Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(itemId)?.Icon ?? 0;
        var texture = Plugin.TextureProvider.GetFromGameIcon(icon).GetWrapOrEmpty();
        ImGui.Image(texture.Handle, new Vector2(ImGui.GetTextLineHeight()));
        ImGui.SameLine();
    }
}
