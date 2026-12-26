using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using IslandSteward.Data;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

public sealed partial class Dashboard
{
    private const int MostItems = Chores.StackSize;
    private static readonly (FarmEnd End, string Text)[] FarmEnds = [(FarmEnd.NextRank, "At the next rank"), (FarmEnd.Hour, "After 1 hour"), (FarmEnd.Stop, "When I press Stop")];

    private AgendaPlanner? farmPlanner; // made on first use: the host has no data yet when the window is created
    private string? farmItem;
    private int farmGoal = 100;

    private void DrawFarm()
    {
        Ui.Title("Farm EXP and items");
        this.DrawFarmLoops();
        this.DrawFarmItems();
    }

    private void DrawFarmLoops() => Ui.Panel("loops", () =>
    {
        var farm = host.Farm;
        Ui.Heading("Farm EXP");
        Ui.Note("Pick a loop. Your character goes around it and gathers everything on the way.");

        var gap = ImGui.GetStyle().ItemSpacing.X;
        var width = MathF.Floor((ImGui.GetContentRegionAvail().X - gap) / 2);
        this.LoopCard(Farming.Ground, FontAwesomeIcon.ShoePrints, Ui.Green, width, !farm.Air, () => farm.Air = false);
        ImGui.SameLine();
        this.LoopCard(Farming.Air, FontAwesomeIcon.Feather, Ui.Blue, width, farm.Air, () => farm.Air = true);

        ImGui.AlignTextToFramePadding();
        ImGui.Text("Stop");
        var last = this.Snapshot.Rank >= Planner.MaxRank;
        if (last && farm.End == FarmEnd.NextRank)
            farm.End = FarmEnd.Stop;
        foreach (var (end, text) in FarmEnds.Where(e => !last || e.End != FarmEnd.NextRank))
        {
            ImGui.SameLine(0, 6 * Ui.Scale);
            if (!Choice(text, farm.End == end))
                continue;
            farm.End = end;
            host.SaveFarm();
        }

        var sell = farm.Sell;
        if (ImGui.Checkbox("Sell when an item is full", ref sell))
        {
            farm.Sell = sell;
            host.SaveFarm();
        }

        Ui.Tooltip("When one item reaches 999, it goes to the export shop, sells the extra items of this loop, and comes back. Selling cannot be undone.");
        if (farm.Sell)
        {
            ImGui.SameLine(0, 18 * Ui.Scale);
            ImGui.Text("Keep of each");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(110 * Ui.Scale);
            var keep = farm.Keep;
            if (ImGui.InputInt("##keep", ref keep, 50))
                farm.Keep = Math.Clamp(keep, 0, MostItems);
            if (ImGui.IsItemDeactivatedAfterEdit())
                host.SaveFarm();
            Ui.Tooltip("It never sells what your workshop plan and your next buildings need, even if you keep less here.");
        }

        var lacks = Farming.Lacks(Farming.Chosen(farm), this.Snapshot, host.Data);
        using (ImRaii.Disabled(lacks != null))
            this.JobButton(JobKind.FarmExp, "Start farming EXP", new Vector2(Ui.WidthOf("Start farming EXP", true), 40 * Ui.Scale), lacks == null, FontAwesomeIcon.Play);
    });

    private void LoopCard(FarmLoop loop, FontAwesomeIcon icon, Vector4 color, float width, bool on, Action pick)
    {
        var lacks = Farming.Lacks(loop, this.Snapshot, host.Data);
        Ui.Box("loop" + loop.Name, "loopcards", width, on ? Ui.Raised : Ui.Side, () =>
        {
            Ui.Tile(icon, color, 34);
            using (ImRaii.Group())
            using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 2)))
            {
                Ui.Heading(loop.Name);
                Ui.Note(loop.Description);
                Ui.Note(lacks ?? "Open", lacks == null ? Ui.Good : Ui.Warn);
            }

            var height = 34 * Ui.Scale;
            Ui.ToBottom("loopcards", height);
            if (Ui.Button((on ? "Picked" : "Pick") + "##" + loop.Name, new Vector2(ImGui.GetContentRegionAvail().X, height)) && !on)
            {
                pick();
                host.SaveFarm();
            }
        });
    }

    private void DrawFarmItems() => Ui.Panel("farmitems", () =>
    {
        Ui.Heading("Farm the items you want");
        this.farmPlanner ??= new AgendaPlanner(host.Data, host.Workshops);
        var open = host.Data.Items.Where(i => i.Nodes.Count > 0 && this.farmPlanner.CanGather(this.Snapshot, i)).OrderBy(i => i.Name).ToList();
        var later = host.Data.Items.Count(i => i.Nodes.Count > 0) - open.Count;
        Ui.Note("Add items and how many you want to have." + (later > 0 ? $" {later} more items cannot be farmed yet." : string.Empty));

        var gaps = ImGui.GetStyle().ItemSpacing.X * 3;
        var others = ImGui.CalcTextSize("until I have").X + (110 * Ui.Scale) + ImGui.CalcTextSize("Add").X + (ImGui.GetStyle().FramePadding.X * 2) + gaps;
        ImGui.SetNextItemWidth(Math.Clamp(ImGui.GetContentRegionAvail().X - others, 90 * Ui.Scale, 230 * Ui.Scale));
        using (var list = ImRaii.Combo("##item", this.farmItem == null ? "Choose an item" : Planner.Short(this.farmItem), ImGuiComboFlags.HeightLarge))
        {
            if (list)
            {
                foreach (var item in open)
                    this.FarmOption(item);
            }
        }

        ImGui.SameLine();
        ImGui.Text("until I have");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(110 * Ui.Scale);
        if (ImGui.InputInt("##goal", ref this.farmGoal, 50))
            this.farmGoal = Math.Clamp(this.farmGoal, 1, MostItems);
        ImGui.SameLine();
        using (ImRaii.Disabled(this.farmItem == null))
        {
            if (ImGui.Button("Add"))
            {
                host.Farm.Items[this.farmItem!] = this.farmGoal;
                this.farmItem = null;
                host.SaveFarm();
            }
        }

        if (host.Farm.Items.Count == 0)
            return;
        this.DrawFarmList();
        var todo = host.Farm.Items.Any(t => this.InStock(t.Key) < t.Value && open.Any(i => i.Name == t.Key));
        using (ImRaii.Disabled(!todo))
            this.JobButton(JobKind.FarmItems, todo ? "Start farming items" : "All goals reached", new Vector2(Ui.WidthOf("Start farming items", true), 40 * Ui.Scale), todo, FontAwesomeIcon.Play);
    });

    private void FarmOption(ItemInfo item)
    {
        this.ItemIcon(item.Id);
        if (ImGui.Selectable($"{Planner.Short(item.Name)}  ({this.InStock(item.Name)})##{item.Id}", this.farmItem == item.Name))
        {
            this.farmItem = item.Name;
            this.farmGoal = Math.Min(MostItems, this.InStock(item.Name) + 100);
        }

        Ui.Tooltip("From: " + string.Join(", ", item.Nodes));
    }

    private void DrawFarmList()
    {
        using var table = ImRaii.Table("farmlist", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;
        ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("Have / goal", ImGuiTableColumnFlags.WidthFixed, 92 * Ui.Scale);
        ImGui.TableSetupColumn("Progress", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("##remove", ImGuiTableColumnFlags.WidthFixed, 74 * Ui.Scale);
        ImGui.TableHeadersRow();
        string? remove = null;
        foreach (var (name, goal) in host.Farm.Items)
        {
            var have = this.InStock(name);
            ImGui.TableNextColumn();
            this.ItemIcon(host.Data.Item(name).Id);
            ImGui.TextWrapped(Planner.Short(name));
            ImGui.TableNextColumn();
            ImGui.TextColored(have >= goal ? Ui.Good : Ui.Accent, $"{have} / {goal}");
            ImGui.TableNextColumn();
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (6 * Ui.Scale));
            Ui.Bar((float)have / goal, 8);
            ImGui.TableNextColumn();
            if (ImGui.SmallButton("Remove##" + name))
                remove = name;
        }

        if (remove == null)
            return;
        host.Farm.Items.Remove(remove);
        host.SaveFarm();
    }

    private int InStock(string item) => this.Snapshot.Stock.GetValueOrDefault(host.Data.Item(item).Id);
}
