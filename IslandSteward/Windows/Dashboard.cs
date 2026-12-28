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

    private const float MenuWidth = 190, NarrowMenu = 56, NarrowWindow = 760;

    private List<Chore> chores = [];

    public Page Current { get; set; } = Page.Today;

    private IslandSnapshot Snapshot => host.Snapshot!;

    private Plan Plan => host.Plan!;

    private bool Busy => host.RunningJob != null;

    public void Draw()
    {
        if (host.Snapshot == null || host.Plan == null)
        {
            ImGui.SetCursorPos(Ui.Size(24, 24));
            using var group = ImRaii.Group();
            Ui.Title("Welcome to Island Steward");
            Ui.Note("Travel to your own Island Sanctuary once, so the plugin can read it.");
            return;
        }

        this.chores = Chores.Today(this.Snapshot, this.Plan, host.Agenda, host.GranaryDays, DateTime.UtcNow);
        var narrow = ImGui.GetContentRegionAvail().X < NarrowWindow * Ui.Scale;
        using (ImRaii.PushColor(ImGuiCol.ChildBg, Ui.Side))
        using (ImRaii.PushStyle(ImGuiStyleVar.ChildRounding, 0))
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, narrow ? Ui.Size(6, 10) : Ui.Size(12, 12)))
        // No scrollbar, because it would make the menu narrower. In a very low window the mouse wheel still scrolls.
        using (var menu = ImRaii.Child("menu", new Vector2((narrow ? NarrowMenu : MenuWidth) * Ui.Scale, 0), false, ImGuiWindowFlags.AlwaysUseWindowPadding | ImGuiWindowFlags.NoScrollbar))
        {
            if (menu)
                this.DrawMenu(narrow);
        }

        ImGui.SameLine(0, 0);
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Ui.Size(18, 16)))
            Ui.ScrollPage("page" + this.Current, this.DrawPage);

        Ui.EndFrame();
    }

    private void DrawLogo(bool narrow)
    {
        if (host.Logo is not { } logo)
            return;
        var size = new Vector2((narrow ? 36 : 40) * Ui.Scale);
        if (narrow)
            ImGui.SetCursorPosX((ImGui.GetWindowWidth() - size.X) / 2);
        var top = ImGui.GetCursorPosY();
        ImGui.Image(logo, size);
        if (!narrow)
        {
            ImGui.SameLine();
            using (Ui.HeadingFont())
            {
                ImGui.SetCursorPosY(top + ((size.Y - ImGui.GetTextLineHeight()) / 2));
                ImGui.Text("Island Steward");
            }
        }

        ImGui.SetCursorPosY(top + size.Y + (10 * Ui.Scale));
    }

    private void DrawMenu(bool narrow)
    {
        this.DrawLogo(narrow);
        this.MenuItem(Page.Today, FontAwesomeIcon.Star, "Today", narrow, this.chores.Sum(c => c.Tasks) + (Chores.MissingToGather(host.Agenda).Count > 0 ? 1 : 0));
        this.MenuItem(Page.Workshops, FontAwesomeIcon.Hammer, "Workshops", narrow);
        this.MenuItem(Page.Shopping, FontAwesomeIcon.ShoppingBasket, "Shopping list", narrow);
        this.MenuItem(Page.Farm, FontAwesomeIcon.Leaf, "Farm EXP", narrow);
        this.MenuItem(Page.Pasture, FontAwesomeIcon.Paw, "Pasture", narrow, host.Pasture?.Animals.Sum(a => a.Urgent) ?? 0);
        this.MenuItem(Page.Goals, FontAwesomeIcon.Flag, "Goals", narrow);
        this.MenuItem(Page.Quests, FontAwesomeIcon.Scroll, "Quests", narrow, Quests.Open(this.Snapshot) != null ? 1 : 0);
        this.MenuItem(Page.Island, FontAwesomeIcon.Umbrella, "My island", narrow);
        this.MenuItem(Page.History, FontAwesomeIcon.History, "History", narrow);
        if (MenuButton(FontAwesomeIcon.Cog, "Settings", narrow, false, 0))
            host.OpenSettings();
        if (narrow)
            return;

        // The box sits at the bottom, unless the window is too low for that.
        ImGui.SetCursorPosY(Math.Max(ImGui.GetCursorPosY() + (6 * Ui.Scale), ImGui.GetWindowHeight() - Ui.PanelHeight("rank") - (12 * Ui.Scale)));
        Ui.Panel("rank", () =>
        {
            var s = this.Snapshot;
            Ui.Heading($"Rank {s.Rank}");
            if (s.Rank < Planner.MaxRank)
            {
                var needed = host.Data.RankExp[s.Rank - 1];
                Ui.Bar((float)s.Exp / needed, 8);
                Ui.Note($"{s.Exp:N0} / {needed:N0} EXP");
            }

            Ui.Icon(FontAwesomeIcon.Coins, ImGui.GetCursorScreenPos() + new Vector2(ImGui.GetTextLineHeight() / 2), Ui.Accent);
            ImGui.Dummy(new Vector2(ImGui.GetTextLineHeight()));
            ImGui.SameLine(0, 7 * Ui.Scale);
            ImGui.Text($"{s.SeafarerCowries:N0} cowries");
        });
    }

    private void MenuItem(Page page, FontAwesomeIcon icon, string text, bool narrow, int badge = 0)
    {
        if (MenuButton(icon, text, narrow, this.Current == page, badge))
            this.Current = page;
    }

    private static bool MenuButton(FontAwesomeIcon icon, string text, bool narrow, bool on, int badge)
    {
        bool clicked;
        using (ImRaii.PushColor(ImGuiCol.Button, on ? Ui.Raised : default))
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(8, 4)))
            clicked = ImGui.Button("##" + text, new Vector2(ImGui.GetContentRegionAvail().X, 40 * Ui.Scale));
        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var middle = (min.Y + max.Y) / 2;
        var list = ImGui.GetWindowDrawList();
        Ui.Icon(icon, new Vector2(narrow ? (min.X + max.X) / 2 : min.X + (22 * Ui.Scale), middle), on ? Ui.Accent : Ui.Muted);
        if (!narrow)
            list.AddText(new Vector2(min.X + (42 * Ui.Scale), middle - (ImGui.GetTextLineHeight() / 2)), ImGui.GetColorU32(on ? Ui.Text : Ui.Muted), text);
        else
            Ui.Tooltip(text);
        if (badge > 0)
        {
            var number = $"{badge}";
            var radius = (narrow ? 8 : 11) * Ui.Scale;
            var center = narrow ? new Vector2(max.X - radius, min.Y + radius) : new Vector2(max.X - radius - (8 * Ui.Scale), middle);
            list.AddCircleFilled(center, radius, ImGui.GetColorU32(Ui.Red));
            list.AddText(center - (ImGui.CalcTextSize(number) / 2), ImGui.GetColorU32(Ui.White), number);
        }

        return clicked;
    }

    private void DrawPage()
    {
        this.DrawBanners();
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
            var (icon, color, title) = report.Problems > 0 ? (FontAwesomeIcon.ExclamationTriangle, Ui.Orange, report.Steps.Count > 1 ? $"{report.Name}: not everything worked" : $"{report.Name}: that did not work")
                : report.Stopped ? (FontAwesomeIcon.Stop, Ui.Grey, $"{report.Name}: stopped") : (FontAwesomeIcon.Check, Ui.Green, $"{report.Name}: finished");
            Banner("report", icon, color, title, host.LastError is { } error ? error + "\n" + report.Summary() : report.Summary(), "See log", false, () => this.Current = Page.History, host.Dismiss);
        }

        if (!host.Live)
            Banner("away", FontAwesomeIcon.Umbrella, Ui.Blue, "You are away from your island", $"This is how it looked on {this.Snapshot.TakenAt:g}. The buttons work once you are there.", null, false, null);
        else if (!host.CanWalk)
            Banner("walk", FontAwesomeIcon.ShoePrints, Ui.Orange, "The plugin cannot walk yet", "Install and turn on the plugin vnavmesh. It finds the way.", null, false, null);
    }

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
    private void JobButton(JobKind job, string label, Vector2 size, bool primary = false, FontAwesomeIcon? icon = null)
    {
        using (ImRaii.Disabled(this.Busy || !host.Live))
        {
            if (Ui.Button($"{label}##{job}", size, primary, icon))
                host.Start(job);
        }

        Ui.Tooltip(!host.Live ? "Go to your island first." : this.Busy ? "Something is running already." : this.Explain(job));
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
