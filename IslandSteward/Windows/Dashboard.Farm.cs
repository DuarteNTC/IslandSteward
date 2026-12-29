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
    private static readonly (FarmEnd End, string Text)[] FarmEnds =
        [(FarmEnd.NextRank, "At the next rank"), (FarmEnd.Hour, "After 1 hour"), (FarmEnd.Time, "After a time I set"), (FarmEnd.Stop, "When I press Stop")];

    private static readonly (FarmAfter After, string Text)[] FarmAfters =
        [(FarmAfter.Nothing, "Do nothing"), (FarmAfter.LogOut, "Log out"), (FarmAfter.CloseGame, "Close the game"), (FarmAfter.ShutDown, "Shut down the PC")];

    private int farmGoal = 500; // for the whole list at once
    private string? farmTime; // while it is being typed

    private void DrawFarm()
    {
        Header(Pic.Farm, "Farm EXP and items", "Your character walks a route and gathers everything on the way.");
        this.DrawFarmLoops();
        this.DrawFarmItems();
    }

    private void DrawFarmLoops() => Ui.Panel("loops", () =>
    {
        var farm = host.Farm;
        Ui.Heading("Farm EXP");
        Ui.Note("Pick a route. Your character goes around it and gathers everything on the way. All routes are from Explorer's Icebox, by Ice.");

        var gap = ImGui.GetStyle().ItemSpacing.X;
        var width = MathF.Floor((ImGui.GetContentRegionAvail().X - gap) / 2);
        var chosen = Farming.Chosen(farm);
        this.RouteCard(FarmRoute.Ground, "Clay and sand, east of your base", FontAwesomeIcon.ShoePrints, Ui.Green, width, chosen);
        ImGui.SameLine();
        this.RouteCard(FarmRoute.Air, "Quartz, on top of the mountain", FontAwesomeIcon.Feather, Ui.Blue, width, chosen);
        this.DrawOtherRoutes(chosen);

        this.DrawFarmEnd(farm);

        var sell = farm.Sell;
        if (ImGui.Checkbox("Sell when an item is full", ref sell))
        {
            farm.Sell = sell;
            host.SaveFarm();
        }

        Ui.Tooltip("When one item reaches 999, it goes to the export shop, sells the extra items of this route, and comes back. Selling cannot be undone.");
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

    /// <summary>When farming ends, and what happens then.</summary>
    private void DrawFarmEnd(FarmSettings farm)
    {
        var last = this.Snapshot.Rank >= Planner.MaxRank;
        if (last && farm.End == FarmEnd.NextRank)
            farm.End = FarmEnd.Stop;
        var labels = new[] { "Stop farming", "And then" };
        var column = ImGui.GetCursorPosX() + labels.Max(l => ImGui.CalcTextSize(l).X) + (14 * Ui.Scale);
        var width = 190 * Ui.Scale;

        Label(labels[0]);
        if (Pick("##end", width, [.. FarmEnds.Where(e => !last || e.End != FarmEnd.NextRank)], farm.End) is { } end)
        {
            farm.End = end;
            host.SaveFarm();
        }

        if (farm.End == FarmEnd.Time)
        {
            var field = 64 * Ui.Scale;
            ImGui.SameLine();
            if (ImGui.GetContentRegionAvail().X < field + ImGui.CalcTextSize(" hh:mm").X + ImGui.GetStyle().ItemSpacing.X)
            {
                ImGui.NewLine();
                ImGui.SetCursorPosX(column);
            }

            var text = this.farmTime ?? Farming.TimeText(farm.Minutes);
            ImGui.SetNextItemWidth(field);
            if (ImGui.InputText("##time", ref text, 5))
                this.farmTime = text;
            if (ImGui.IsItemDeactivated())
            {
                // What is no time is thrown away, and the old one is shown again.
                if (this.farmTime != null && Farming.ParseTime(this.farmTime) is { } minutes)
                {
                    farm.Minutes = minutes;
                    host.SaveFarm();
                }

                this.farmTime = null;
            }

            Ui.Tooltip("How long to farm, in hours and minutes. For example 01:30 for one and a half hours. The longest is 23:59.");
            ImGui.SameLine();
            ImGui.TextDisabled("hh:mm");
        }

        Label(labels[1]);
        using (ImRaii.Disabled(farm.End == FarmEnd.Stop))
        {
            if (Pick("##after", width, FarmAfters, farm.End == FarmEnd.Stop ? FarmAfter.Nothing : farm.After) is { } after)
            {
                farm.After = after;
                host.SaveFarm();
            }
        }

        if (farm.End == FarmEnd.Stop)
            Ui.Note("Pick another end above if something should happen afterwards.");
        else if (farm.After != FarmAfter.Nothing)
            Ui.Note("This happens at once, without asking again. It does not happen if you press Stop or if farming fails." + (farm.After == FarmAfter.ShutDown ? " Save your work in other programs first: one with unsaved work can keep the PC on." : string.Empty));

        void Label(string text)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.Text(text);
            ImGui.SameLine();
            ImGui.SetCursorPosX(column);
        }
    }

    /// <summary>A drop-down list. Returns the new choice, or null if it stays.</summary>
    private static T? Pick<T>(string id, float width, (T Value, string Text)[] options, T current)
        where T : struct
    {
        T? result = null;
        ImGui.SetNextItemWidth(width);
        using var list = ImRaii.Combo(id, options.FirstOrDefault(o => o.Value.Equals(current)).Text ?? string.Empty);
        if (!list)
            return result;
        foreach (var (value, text) in options)
        {
            if (ImGui.Selectable(text, value.Equals(current)))
                result = value;
        }

        return result;
    }

    private void RouteCard(string name, string description, FontAwesomeIcon icon, Vector4 color, float width, FarmRoute chosen)
    {
        var on = chosen.Name == name;
        var lacks = Farming.Lacks(FarmRoute.All.First(r => r.Name == name), this.Snapshot, host.Data);
        Ui.Box("loop" + name, "loopcards", width, on ? Ui.Picked : Ui.Unpicked, () =>
        {
            Ui.Tile(icon, color, 34);
            using (ImRaii.Group())
            using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 2)))
            {
                Ui.Heading(name);
                Ui.Note(description);
                Ui.Note(lacks ?? "Open", lacks == null ? Ui.Good : Ui.Warn);
            }

            var height = 34 * Ui.Scale;
            Ui.ToBottom("loopcards", height);
            if (Ui.Button((on ? "Picked" : "Pick") + "##" + name, new Vector2(ImGui.GetContentRegionAvail().X, height)) && !on)
            {
                host.Farm.Air = name == FarmRoute.Air;
                host.Farm.Route = null;
                host.SaveFarm();
            }
        });
    }

    /// <summary>The routes that were not made for EXP. Every spot gives EXP, so they work as well.</summary>
    private void DrawOtherRoutes(FarmRoute chosen)
    {
        var others = FarmRoute.All.Where(r => r.Name is not (FarmRoute.Ground or FarmRoute.Air)).ToList();
        var picked = others.Contains(chosen);
        ImGui.SetNextItemWidth(Math.Min(ImGui.GetContentRegionAvail().X, 420 * Ui.Scale));
        using (var list = ImRaii.Combo("##route", picked ? this.RouteText(chosen) : $"Or one of {others.Count} other routes", ImGuiComboFlags.HeightLarge))
        {
            if (list)
            {
                foreach (var route in others)
                {
                    var lacks = Farming.Lacks(route, this.Snapshot, host.Data);
                    using (ImRaii.Disabled(lacks != null))
                    {
                        if (ImGui.Selectable(this.RouteText(route), route == chosen))
                        {
                            host.Farm.Route = route.Name;
                            host.SaveFarm();
                        }
                    }

                    if (lacks != null)
                        Ui.Tooltip(lacks + ".");
                }
            }
        }

        if (picked && Farming.Lacks(chosen, this.Snapshot, host.Data) is { } missing)
            Ui.Note(missing, Ui.Warn);
    }

    private string RouteText(FarmRoute route) => $"{route.Name} ({Farming.Kind(route, host.Data)})";

    private void DrawFarmItems() => Ui.Panel("farmitems", () =>
    {
        Ui.Heading("Farm the items you want");
        var all = Gathering.Items(host.Data).Select(i => (Item: i, Missing: Gathering.Missing(this.Snapshot, i, host.Data))).OrderBy(x => Planner.Short(x.Item.Name)).ToList();
        var open = all.Where(x => Gathering.CanFarm(this.Snapshot, x.Item, host.Data)).ToList();
        Ui.Note("Click every item you want. Click it again to take it off your list. The number behind each item is what you have now.");

        // The list is below the items, so they stay where they are while you click one after the other.
        this.FarmGrid($"Ready to farm ({open.Count})", open);
        if (host.Farm.Items.Count > 0)
        {
            ImGui.Spacing();
            ImGui.TextUnformatted($"Your list ({host.Farm.Items.Count})");
            this.DrawFarmList();
            var todo = host.Farm.Items.Count(t => this.InStock(t.Key) < t.Value && open.Any(x => x.Item.Name == t.Key));
            var text = todo switch { 0 => "All goals reached", 1 => "Start farming 1 item", _ => $"Start farming {todo} items" };
            using (ImRaii.Disabled(todo == 0))
                this.JobButton(JobKind.FarmItems, text, new Vector2(Ui.WidthOf("Start farming 48 items", true), 40 * Ui.Scale), todo > 0, FontAwesomeIcon.Play);
        }

        this.FarmGrid("Under water. The routes there need flying", [.. all.Where(x => x.Missing.Count == 0 && !open.Contains(x))]);
        this.FarmGrid("Not yet. Hover over an item to see what you need", [.. all.Where(x => x.Missing.Count > 0)]);
    });

    /// <summary>Items side by side, as many columns as fit. Items that cannot be farmed are grey, and say why when the mouse is over them.</summary>
    private void FarmGrid(string title, List<(ItemInfo Item, List<Requirement> Missing)> items)
    {
        if (items.Count == 0)
            return;
        ImGui.Spacing();
        ImGui.TextUnformatted(title);
        var columns = Math.Clamp((int)(ImGui.GetContentRegionAvail().X / (185 * Ui.Scale)), 1, 6);
        using var table = ImRaii.Table(title, columns, ImGuiTableFlags.SizingStretchSame);
        if (!table)
            return;
        foreach (var (item, missing) in items)
        {
            var open = Gathering.CanFarm(this.Snapshot, item, host.Data);
            var listed = host.Farm.Items.ContainsKey(item.Name);
            ImGui.TableNextColumn();
            using var id = ImRaii.PushId((int)item.Id);
            var start = ImGui.GetCursorPos();
            using (ImRaii.Disabled(!open))
            {
                if (ImGui.Selectable("##pick", listed, ImGuiSelectableFlags.None, new Vector2(0, ImGui.GetTextLineHeight() * 1.2f)))
                {
                    if (!host.Farm.Items.Remove(item.Name))
                        host.Farm.Items[item.Name] = Math.Min(MostItems, this.InStock(item.Name) + 100);
                    host.SaveFarm();
                }
            }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                Ui.Tooltip(this.FarmHelp(item, missing));
            ImGui.SetCursorPos(start);
            this.ItemIcon(item.Id);
            var stock = $"  {this.InStock(item.Name)}";
            using (ImRaii.PushColor(ImGuiCol.Text, listed ? Ui.Accent : open ? Ui.Text : Ui.Muted))
                ImGui.TextUnformatted(Ui.Fit(Planner.Short(item.Name), ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(stock).X));
            ImGui.SameLine(0, 0);
            ImGui.TextDisabled(stock);
        }
    }

    private string FarmHelp(ItemInfo item, List<Requirement> missing)
    {
        var text = $"{item.Name}\nFrom: {string.Join(", ", item.Nodes)}";
        if (missing.Count > 0)
            return $"{text}\n\nWhat you still need:\n" + string.Join("\n", missing.Select(m => $"- {m.Text}. {m.Hint}."));
        if (!Gathering.CanFarm(this.Snapshot, item, host.Data))
            return text + "\n\nYou can dive and gather it yourself. The route there begins in the air, so it needs flying first.";
        var route = Farming.Best(new Dictionary<string, int> { [item.Name] = 100 }, this.Snapshot, host.Data, FarmRoute.All);
        return route == null ? text : $"{text}\nRoute: {this.RouteText(route)}";
    }

    /// <summary>The picked items with a goal for each, and one goal for all of them.</summary>
    private void DrawFarmList()
    {
        var goalWidth = 110 * Ui.Scale;
        string? remove = null;
        (string Name, int Goal)? change = null;
        using (var table = ImRaii.Table("farmlist", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
        {
            if (!table)
                return;
            ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableSetupColumn("Have", ImGuiTableColumnFlags.WidthFixed, 44 * Ui.Scale);
            ImGui.TableSetupColumn("Until I have", ImGuiTableColumnFlags.WidthFixed, goalWidth);
            ImGui.TableSetupColumn("Progress", ImGuiTableColumnFlags.WidthStretch, 0.8f);
            ImGui.TableSetupColumn("##remove", ImGuiTableColumnFlags.WidthFixed, 74 * Ui.Scale);
            ImGui.TableHeadersRow();
            foreach (var (name, goal) in host.Farm.Items)
            {
                using var id = ImRaii.PushId(name);
                var have = this.InStock(name);
                ImGui.TableNextColumn();
                this.ItemIcon(host.Data.Item(name).Id);
                ImGui.AlignTextToFramePadding();
                ImGui.TextWrapped(Planner.Short(name));
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(have >= goal ? Ui.Good : Ui.Accent, have.ToString());
                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(goalWidth);
                var wanted = goal;
                if (ImGui.InputInt("##goal", ref wanted, 50))
                    change = (name, Math.Clamp(wanted, 1, MostItems));
                if (ImGui.IsItemDeactivatedAfterEdit())
                    host.SaveFarm();
                ImGui.TableNextColumn();
                ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (9 * Ui.Scale));
                Ui.Bar((float)have / goal, 11);
                ImGui.TableNextColumn();
                if (ImGui.Button("Remove"))
                    remove = name;
            }
        }

        if (change is { } c)
            host.Farm.Items[c.Name] = c.Goal;
        if (remove != null)
        {
            host.Farm.Items.Remove(remove);
            host.SaveFarm();
        }

        if (host.Farm.Items.Count < 2)
            return;
        ImGui.AlignTextToFramePadding();
        ImGui.Text("Same for all");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(goalWidth);
        if (ImGui.InputInt("##all", ref this.farmGoal, 50))
            this.farmGoal = Math.Clamp(this.farmGoal, 1, MostItems);
        ImGui.SameLine();
        if (ImGui.Button("Set"))
        {
            foreach (var name in host.Farm.Items.Keys.ToList())
                host.Farm.Items[name] = this.farmGoal;
            host.SaveFarm();
        }

        Ui.Tooltip("Gives every item in your list this goal.");
        ImGui.SameLine();
        if (ImGui.Button("Clear list"))
        {
            host.Farm.Items.Clear();
            host.SaveFarm();
        }
    }

    private int InStock(string item) => this.Snapshot.Stock.GetValueOrDefault(host.Data.Item(item).Id);
}
