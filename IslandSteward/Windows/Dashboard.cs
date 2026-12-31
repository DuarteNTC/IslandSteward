using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using IslandSteward.Game;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

/// <summary>The content of the main window: a menu on the left and one page on the right.</summary>
public sealed partial class Dashboard(IDashboardHost host)
{
    public enum Page { Today, Workshops, Shopping, Farm, Pasture, Goals, Quests, Island, History }

    private const float MenuWidth = 208, NarrowMenu = 56, NarrowWindow = 760, HeaderSky = 150;

    // The pages in the order of the menu.
    private static readonly (string Group, (Page Page, Pic Pic, string Text)[] Pages)[] Menu =
    [
        ("Every day", [(Page.Today, Pic.Today, "Today"), (Page.Workshops, Pic.Workshop, "Workshops"), (Page.Shopping, Pic.List, "Shopping list")]),
        ("On the island", [(Page.Island, Pic.Island, "My island"), (Page.Pasture, Pic.Pasture, "Pasture"), (Page.Farm, Pic.Farm, "Farm EXP")]),
        ("The way to rank 20", [(Page.Goals, Pic.Goals, "Goals"), (Page.Quests, Pic.Quests, "Quests"), (Page.History, Pic.History, "History")]),
    ];

    private List<Chore> chores = [];

    public Page Current { get; set; } = Page.Today;

    private IslandSnapshot Snapshot => host.Snapshot!;

    private Plan Plan => host.Plan!;

    private bool Busy => host.RunningJob != null;

    public void Draw()
    {
        if (host.Snapshot == null || host.Plan == null)
        {
            this.DrawWelcome();
            Ui.EndFrame();
            return;
        }

        this.chores = Chores.Today(this.Snapshot, this.Plan, host.Agenda, host.GranaryDays, host.UtcNow);
        var narrow = ImGui.GetContentRegionAvail().X < NarrowWindow * Ui.Scale;
        using (ImRaii.PushColor(ImGuiCol.ChildBg, Ui.Side))
        using (ImRaii.PushStyle(ImGuiStyleVar.ChildRounding, 0))
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, narrow ? Ui.Size(6, 10) : Ui.Size(10, 10)))
        // No scrollbar, because it would make the menu narrower. In a very low window the mouse wheel still scrolls.
        using (var menu = ImRaii.Child("menu", new Vector2((narrow ? NarrowMenu : MenuWidth) * Ui.Scale, 0), false, ImGuiWindowFlags.AlwaysUseWindowPadding | ImGuiWindowFlags.NoScrollbar))
        {
            if (menu)
                this.DrawMenu(narrow);
        }

        ImGui.SameLine(0, 0);
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Ui.Size(16, 15)))
            Ui.ScrollPage("page" + this.Current, this.DrawPage);

        Ui.EndFrame();
    }

    /// <summary>Before the plugin has seen the island.</summary>
    private void DrawWelcome()
    {
        var (min, size) = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
        var list = ImGui.GetWindowDrawList();
        Art.DrawSky(list, min, min + size);
        ImGui.SetCursorPos(Ui.Size(24, 48));
        Ui.Box("welcome", "welcome", Math.Min(ImGui.GetContentRegionAvail().X - (24 * Ui.Scale), 440 * Ui.Scale), Ui.Bubble, () =>
        {
            using var color = ImRaii.PushColor(ImGuiCol.Text, Ui.PaperText);
            Ui.Title("Welcome to Island Steward");
            Ui.Note("Travel to your own Island Sanctuary once, so the plugin can read it.", Ui.PaperMuted);
        });
        var width = 327 * Ui.Scale;
        if (ImGui.GetCursorScreenPos().Y < min.Y + size.Y - (width * Art.PanelTop))
        {
            var at = new Vector2(min.X + (70 * Ui.Scale), min.Y + size.Y - (width * Art.PanelTop));
            Art.Draw(list, Pic.Raccoon, at, width);
        }
    }

    private void DrawLogo(bool narrow)
    {
        var size = (narrow ? 40 : 76) * Ui.Scale;
        var top = ImGui.GetCursorPosY();
        var at = ImGui.GetCursorScreenPos();
        Art.Draw(ImGui.GetWindowDrawList(), Pic.Logo, narrow ? at + new Vector2((ImGui.GetContentRegionAvail().X - size) / 2, 0) : at - Ui.Size(3, 5), size);
        if (!narrow)
        {
            using var font = Ui.SectionFont();
            var line = ImGui.GetTextLineHeight() * .92f;
            var text = at + new Vector2(size + (4 * Ui.Scale), (size / 2) - line - (4 * Ui.Scale));
            ImGui.GetWindowDrawList().AddText(text, ImGui.GetColorU32(Ui.Text), "Island");
            ImGui.GetWindowDrawList().AddText(text + new Vector2(0, line), ImGui.GetColorU32(Ui.Text), "Steward");
        }

        ImGui.SetCursorPosY(top + size - (narrow ? -6 : 3) * Ui.Scale);
    }

    private void DrawMenu(bool narrow)
    {
        this.DrawLogo(narrow);
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(8, 2)))
        {
            foreach (var (group, pages) in Menu)
            {
                ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (6 * Ui.Scale));
                if (!narrow)
                {
                    using var color = ImRaii.PushColor(ImGuiCol.Text, Ui.Group);
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (8 * Ui.Scale));
                    Ui.Strong(group);
                }

                foreach (var (page, pic, text) in pages)
                {
                    var badge = page switch
                    {
                        Page.Today => this.OpenThings().Count,
                        Page.Pasture => host.Pasture?.Animals.Sum(a => a.Urgent) ?? 0,
                        Page.Quests => Quests.Open(this.Snapshot) != null ? 1 : 0,
                        _ => 0,
                    };
                    if (MenuButton(pic, text, narrow, this.Current == page, badge))
                        this.Current = page;
                }
            }

            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (6 * Ui.Scale));
            var bottom = ImGui.GetWindowHeight() - (narrow ? 0 : Ui.PanelHeight("rank")) - ((MenuItem + 16) * Ui.Scale);
            ImGui.SetCursorPosY(Math.Max(ImGui.GetCursorPosY(), bottom)); // at the bottom, unless the window is too low for that
            if (MenuButton(Pic.Settings, "Settings", narrow, false, 0))
                host.OpenSettings();
        }

        if (narrow)
            return;

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (4 * Ui.Scale));
        Ui.Panel("rank", () =>
        {
            using var tight = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(7, 5));
            var s = this.Snapshot;
            var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            Ui.Heading($"Rank {s.Rank}");
            if (s.Rank < Planner.MaxRank)
            {
                var needed = host.Data.RankExp[s.Rank - 1];
                var part = $"{100 * s.Exp / needed}%";
                ImGui.SameLine();
                ImGui.SetCursorPosX(right - ImGui.CalcTextSize(part).X);
                ImGui.TextDisabled(part);
                Ui.Bar((float)s.Exp / needed, 11);
                Ui.Tooltip($"{s.Exp:N0} of {needed:N0} EXP");
            }

            var line = 26 * Ui.Scale;
            Art.Item(Pic.Cowries, line);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ((line - ImGui.GetTextLineHeight()) / 2));
            Ui.Strong($"{s.SeafarerCowries:N0} cowries");
        });
    }

    private const float MenuItem = 38;

    private static bool MenuButton(Pic pic, string text, bool narrow, bool on, int badge)
    {
        var clicked = ImGui.InvisibleButton("##" + text, new Vector2(ImGui.GetContentRegionAvail().X, MenuItem * Ui.Scale));
        var hovered = ImGui.IsItemHovered();
        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var middle = (min.Y + max.Y) / 2;
        var list = ImGui.GetWindowDrawList();
        if (on)
            Ui.Plate(list, min, max, Ui.Picked);
        else if (hovered)
            list.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(1, 1, 1, .08f)), 9 * Ui.Scale);
        Art.DrawCentered(list, pic, new Vector2(narrow ? (min.X + max.X) / 2 : min.X + (24 * Ui.Scale), middle), 32 * Ui.Scale);
        if (!narrow)
        {
            using var font = on ? Ui.StrongFont() : null;
            list.AddText(new Vector2(min.X + (51 * Ui.Scale), MathF.Round(middle - (ImGui.GetTextLineHeight() / 2))), ImGui.GetColorU32(on ? Ui.White : Ui.MenuText), text);
        }
        else
            Ui.Tooltip(text);
        if (badge > 0)
        {
            using var font = Ui.StrongFont();
            var number = $"{badge}";
            var radius = (narrow ? 8 : 10) * Ui.Scale;
            var center = narrow ? new Vector2(max.X - radius, min.Y + radius) : new Vector2(max.X - radius - (8 * Ui.Scale), middle);
            list.AddCircleFilled(center, radius + Ui.Pixels(1.5f), ImGui.GetColorU32(Ui.Ink));
            Ui.FillCircle(list, center, radius, Ui.Primary.Top, Ui.Primary.Bottom);
            list.AddText(center - (ImGui.CalcTextSize(number) / 2), ImGui.GetColorU32(Ui.White), number);
        }

        return clicked;
    }

    /// <summary>The sky at the top of a page. It ends in the colour of the window.</summary>
    /// <param name="dim">How much darker it is, for text on it.</param>
    private static void DrawSky(float height, float dim = 0)
    {
        // Up to the edges, although the content of a page does not go that far.
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var list = ImGui.GetWindowDrawList();
        var top = min.Y - ImGui.GetScrollY();
        var bottom = top + (height * Ui.Scale);
        list.PushClipRect(min, max, false);
        Art.DrawSky(list, new Vector2(min.X, top), new Vector2(max.X, bottom));
        if (dim > 0)
            list.AddRectFilled(new Vector2(min.X, top), new Vector2(max.X, bottom), ImGui.GetColorU32(Ui.Back with { W = dim }));
        var (clear, solid) = (ImGui.GetColorU32(Ui.Back with { W = 0 }), ImGui.GetColorU32(Ui.Back));
        list.AddRectFilledMultiColor(new Vector2(min.X, bottom - (height * .55f * Ui.Scale)), new Vector2(max.X, bottom + 1), clear, clear, solid, solid);
        list.PopClipRect();
    }

    private static void Header(Pic pic, string title, string note)
    {
        var top = ImGui.GetCursorPosY();
        var size = 58 * Ui.Scale;
        Art.Item(pic, size);
        ImGui.SetCursorPosY(top);
        using (ImRaii.TextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - (54 * Ui.Scale))) // not over the star
        using (ImRaii.Group())
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 3)))
        {
            using (Ui.TitleFont())
                ImGui.TextUnformatted(title);
            using (ImRaii.PushColor(ImGuiCol.Text, Ui.Text)) // light enough for the clouds behind it
                ImGui.TextUnformatted(note);
        }

        ImGui.SetCursorPosY(Math.Max(ImGui.GetCursorPosY(), top + size) + (6 * Ui.Scale));
    }

    private void DrawPage()
    {
        if (this.Current != Page.Today)
        {
            DrawSky(HeaderSky, .4f);
            this.DrawBanners(); // on the Today page the raccoon tells this
        }

        switch (this.Current)
        {
            case Page.Today:
                this.DrawToday();
                break;
            case Page.Workshops:
                this.DrawWorkshops();
                break;
            case Page.Shopping:
                this.DrawShopping();
                break;
            case Page.Farm:
                this.DrawFarm();
                break;
            case Page.Pasture:
                this.DrawPasture();
                break;
            case Page.Goals:
                this.DrawGoals();
                break;
            case Page.Quests:
                this.DrawQuests();
                break;
            case Page.Island:
                this.DrawIsland();
                break;
            case Page.History:
                this.DrawHistory();
                break;
        }
    }

    /// <summary>What the player must know on every page: a job is running, something went wrong, or nothing can run.</summary>
    private void DrawBanners()
    {
        if (host.RunningJob is { } job)
        {
            Banner("running", FontAwesomeIcon.Running, Ui.Green, job, host.Status, "Stop", true, host.Stop);
        }
        else if (this.Current != Page.History && host is { NewReport: true, Reports: [var report, ..] })
        {
            // The end of a job, until the player clicks it away or opens its report.
            var (icon, color) = report.Problems > 0 ? (FontAwesomeIcon.ExclamationTriangle, Ui.Orange) : report.Stopped ? (FontAwesomeIcon.Stop, Ui.Grey)
                : report.Idle != null ? (FontAwesomeIcon.InfoCircle, Ui.Blue) : (FontAwesomeIcon.Check, Ui.Green);
            var (title, text) = this.Tell(report);
            Banner("report", icon, color, title, text, "See log", false, () => this.Current = Page.History, host.Dismiss);
        }

        if (!host.Live)
            Banner("away", FontAwesomeIcon.Umbrella, Ui.Blue, AwayTitle, this.Away, null, false, null);
        else if (!host.CanWalk)
            Banner("walk", FontAwesomeIcon.ShoePrints, Ui.Orange, NoWayTitle, NoWay, null, false, null);
    }

    private const string AwayTitle = "You are away from your island", NoWayTitle = "The plugin cannot walk yet", NoWay = "Install and turn on the plugin MappingTheRealm. It finds the way, now that vnavmesh is no longer kept up.";

    private string Away => $"This is how it looked on {this.Snapshot.TakenAt.ToString("d MMM, HH:mm", English)}. The buttons work once you are there.";

    /// <summary>How a job ended. Always why, never only that it is over: a job that ends at once looks broken without its reason.</summary>
    private (string Title, string Text) Tell(JobReport report) => (
        report.Problems > 0 ? report.Steps.Count > 1 ? $"{report.Name}: not everything worked" : $"{report.Name}: that did not work"
            : report.Stopped ? $"{report.Name}: stopped" : report.Idle != null ? $"{report.Name}: nothing to do right now" : $"{report.Name}: finished",
        report.Idle ?? string.Join("\n", new[] { host.LastError ?? report.Told, report.Summary() }.Where(t => t.Length > 0)));

    private static void Banner(string id, FontAwesomeIcon icon, Vector4 color, string title, string text, string? button, bool danger, Action? click, Action? close = null) => Ui.Panel(id, () =>
    {
        var top = ImGui.GetCursorPosY();
        var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        var width = button == null ? 0 : 96 * Ui.Scale;
        Ui.Tile(icon, color, 40);
        using (ImRaii.Group())
        using (ImRaii.TextWrapPos(right - width - (14 * Ui.Scale)))
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 2)))
        {
            using (Ui.HeadingFont())
                ImGui.TextUnformatted(title);
            using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted))
                ImGui.TextUnformatted(text);
        }

        if (button == null)
            return;
        var bottom = ImGui.GetCursorPosY();
        ImGui.SetCursorPos(new Vector2(right - width, top));
        if (Ui.Button(button + "##" + id, new Vector2(width, 40 * Ui.Scale), danger: danger))
            click!();
        if (close != null)
        {
            ImGui.SetCursorPosX(right - width);
            if (Ui.Button("OK##close" + id, new Vector2(width, 32 * Ui.Scale)))
                close();
        }

        ImGui.SetCursorPosY(Math.Max(bottom, ImGui.GetCursorPosY()));
    });

    /// <summary>A button that starts a job. It explains itself, and is grey when it cannot work.</summary>
    /// <param name="blocked">Why the job would have nothing to do now. Null if it can run.</param>
    private void JobButton(JobKind job, string label, Vector2 size, bool primary = false, FontAwesomeIcon? icon = null, string? blocked = null, Pic? pic = null)
    {
        using (ImRaii.Disabled(this.Busy || !host.Live || blocked != null))
        {
            if (Ui.Button($"{label}##{job}", size, primary, icon, pic: pic))
                host.Start(job);
        }

        Ui.Tooltip(!host.Live ? "Go to your island first." : this.Busy ? "Something is running already." : blocked ?? this.Explain(job));
    }

    private string Explain(JobKind job)
    {
        switch (job)
        {
            case JobKind.Everything:
                return "First chooses what your workshops will make. Then it does what those recipes need: animals, crops, granaries and gathering, and it finishes and upgrades buildings. At the end it puts the same crafts into the agenda.\n\nIf one step fails, the next one still runs.";
            case JobKind.Quest:
                return "Goes to everyone the quest needs, reads on, gives the first answer when asked, and completes it. You can watch the scenes or skip them with Esc.\n\nIf a step does not work, it stops and tells you which one. Do that step yourself and press the button again.";
            case JobKind.Animals:
                return "Collects what your animals dropped, then feeds the hungry ones. Greenfeed that you have goes to the animals in the best mood, the others get Sweetfeed. It makes more Sweetfeed from apples if there is not enough.";
            case JobKind.Catch:
                return "Goes where the recommended animals live, makes the nets and other restraints, catches the animals and feeds them. It takes only animals that are there right now, and only materials that your planned crafts and buildings do not need.\n\nIt stops when the pasture is full, and never releases an animal.";
            case JobKind.Crops:
                return "Harvests what is ripe, sows what the workshops need and waters what is dry. Missing seeds are bought for 2 cowries each, after asking you, or gathered.";
            case JobKind.FixCrops:
                return host.Agenda is { Fixes.Count: > 0 } plan
                    ? "Gets the seeds, digs up plants that no craft needs, and sows what is missing:\n" + string.Join("\n", plan.Fixes.Select(f => $"Plot {f.Plot + 1}: {Planner.Short(f.New.Crop)} instead of {Planner.Short(f.Old.Crop)}")) + "\n\nThen it does the same as \"Tend crops\". It asks you before it digs anything up, unless you turned that off."
                    : "Checks again, and tends the crops as usual if nothing has to be replaced.";
            case JobKind.Buildings:
                var ready = this.Plan.Goals.Where(g => g.Upgrade != null && g.Status == GoalStatus.Ready).ToList();
                return "Clicks the sign of everything that is finished, then starts the upgrades you have materials for." +
                    (ready.Count == 0 ? string.Empty : "\n\nThis spends materials on:\n" + string.Join("\n", ready.Select(g => $"{g.Name}: {string.Join(", ", g.Materials.Select(m => $"{m.Value} {Planner.Short(m.Key)}"))}")));
            case JobKind.Granaries:
                return "Collects what the granaries found and sends them out again. Each day costs 50 cowries for each granary. It asks you before it spends them, unless you turned that off." + (host.Agenda is { } a
                    ? "\n\n" + string.Join("\n", a.Granaries.Select(g => $"Granary {g.Granary + 1}: {host.Data.Expeditions.First(e => e.Id == g.Expedition).Name}, {g.Reason}"))
                    : string.Empty);
            case JobKind.Gather:
                return "Gathers on the island until you have:\n" + string.Join("\n", Chores.MissingToGather(host.Agenda).Select(t => $"{t.Value} {Planner.Short(t.Key)}"));
            case JobKind.FarmExp:
                return "Goes around the route you picked and gathers everything on the way. You can stop it at any time.";
            case JobKind.FarmItems:
                return "Gathers the items in your list until each one has reached its goal. It takes the route that gives most of what is left, and never sells anything.";
            default:
                return "Opens the workshop agenda and fills every empty day of this week and the next. It may also move next week's rest days, if that earns more and those days are empty. Days that already have crafts stay as they are.\n\nMaterials are only used when a craft starts, so days are also filled while some are still growing. You can change both in the settings.";
        }
    }

    private void ItemIcon(uint item)
    {
        var size = new Vector2(ImGui.GetTextLineHeight() * 1.2f);
        if (host.ItemIcon(item) is { } texture)
            ImGui.Image(texture, size);
        else
            ImGui.Dummy(size);
        ImGui.SameLine(0, 7 * Ui.Scale);
    }
}
