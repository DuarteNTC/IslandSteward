using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

public sealed partial class Dashboard
{
    private const float CardWidth = 165, DayWidth = 92, DayHeight = 112;
    private static readonly CultureInfo English = CultureInfo.InvariantCulture;

    /// <summary>The week the strip shows: 0 this one, 1 the next, null = the plugin chooses.</summary>
    private int? week;

    private void DrawToday()
    {
        var gather = Chores.MissingToGather(host.Agenda).Count > 0;
        var things = this.chores.Sum(c => c.Tasks) + (gather ? 1 : 0);
        var label = "Do everything";
        var button = new Vector2(Ui.WidthOf(label, true) + (24 * Ui.Scale), 48 * Ui.Scale);
        var top = ImGui.GetCursorPosY();
        var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        using (ImRaii.TextWrapPos(right - button.X - (14 * Ui.Scale)))
        using (ImRaii.Group())
        {
            using (Ui.TitleFont())
                ImGui.TextUnformatted(things == 0 ? "Your island is all set for now" : $"Your island needs {things} {(things == 1 ? "thing" : "things")} today");
            using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted))
                ImGui.TextUnformatted(things == 0 ? "You can still pick something below." : "Do them all at once, or pick one below.");
        }

        var bottom = ImGui.GetCursorPosY();
        ImGui.SetCursorPos(new Vector2(right - button.X, top));
        this.JobButton(JobKind.Everything, label, button, true, FontAwesomeIcon.Play);
        ImGui.SetCursorPosY(Math.Max(bottom, ImGui.GetCursorPosY()) + (4 * Ui.Scale));

        this.DrawCards();
        this.DrawWeek();
        this.DrawMissing(false);
        this.DrawYourself();
    }

    private void DrawCards()
    {
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var width = ImGui.GetContentRegionAvail().X;
        var columns = width >= ((CardWidth * 4 * Ui.Scale) + (gap * 3)) ? 4 : 2;
        var each = MathF.Floor((width - (gap * (columns - 1))) / columns);
        for (var i = 0; i < this.chores.Count; i++)
        {
            var chore = this.chores[i];
            if (i % columns != 0)
                ImGui.SameLine();
            var (icon, color, job) = chore.Kind switch
            {
                ChoreKind.Animals => (FontAwesomeIcon.Paw, Ui.Orange, JobKind.Animals),
                ChoreKind.Crops => (FontAwesomeIcon.Seedling, Ui.Green, JobKind.Crops),
                ChoreKind.Buildings => (FontAwesomeIcon.Hammer, Ui.Violet, JobKind.Buildings),
                _ => (FontAwesomeIcon.Warehouse, Ui.Gold, JobKind.Granaries),
            };
            Ui.Box("card" + chore.Kind, "cards", each, Ui.Card, () =>
            {
                var at = ImGui.GetCursorPosY();
                Ui.Tile(icon, color, 34);
                ImGui.SetCursorPosY(at + (((34 * Ui.Scale) - ImGui.GetTextLineHeight()) / 2));
                ImGui.Text(chore.Kind.ToString());
                ImGui.SetCursorPosY(at + (44 * Ui.Scale));
                using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 3)))
                using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted, chore.Tasks == 0))
                    Ui.Heading(chore.Headline);
                Ui.Note(chore.Detail);
                var height = 38 * Ui.Scale;
                Ui.ToBottom("cards", height);
                this.JobButton(chore.Action == Chores.FixCrops ? JobKind.FixCrops : job, chore.Action, new Vector2(ImGui.GetContentRegionAvail().X, height));
            });
        }
    }

    private void DrawWeek()
    {
        if (host.Agenda is not { } plan)
        {
            Ui.Panel("week", () => Ui.Note(host.Calculating ? "Working out the best crafts for your workshops..." : "There is no workshop plan to show yet."));
            return;
        }

        var season = plan.Days[0].Season;
        var free = plan.Days.Any(d => d.Season == season && d is { Rest: false, Existing: false, Value: > 0 });
        var shown = this.week ?? (free ? 0 : 1);
        var days = plan.Days.Where(d => d.Season == season + shown).ToList();
        Ui.Panel("week", () =>
        {
            Ui.Heading(shown == 0 ? $"The rest of this week earns about {plan.ThisWeek:N0} cowries" : $"Next week could earn about {plan.NextWeek:N0} cowries");
            if (Choice("This week", shown == 0))
                this.week = 0;
            ImGui.SameLine(0, 6 * Ui.Scale);
            if (Choice("Next week", shown == 1))
                this.week = 1;

            var open = days.Any(d => d is { Rest: false, Existing: false, Value: > 0 });
            var label = open ? "Use this plan" : "Already set";
            var size = new Vector2(Ui.WidthOf(label), ImGui.GetFrameHeight());
            ImGui.SameLine();
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - size.X);
            using (ImRaii.Disabled(!open))
                this.JobButton(JobKind.Agenda, label, size);

            this.DrawDays(days);
            if (host.Calculating)
                Ui.Note("Calculating again...");
            foreach (var note in plan.Notes)
                Ui.Note(note, Ui.Warn);
        });
    }

    private static bool Choice(string text, bool on)
    {
        using var back = ImRaii.PushColor(ImGuiCol.Button, on ? Ui.Control : Ui.Side);
        using var color = ImRaii.PushColor(ImGuiCol.Text, on ? Ui.Text : Ui.Muted);
        return ImGui.Button(text);
    }

    private void DrawDays(List<PlannedDay> days)
    {
        var gap = 7 * Ui.Scale;
        var width = ImGui.GetContentRegionAvail().X;
        var columns = Math.Clamp((int)((width + gap) / ((DayWidth * Ui.Scale) + gap)), 1, 7);
        var size = new Vector2(MathF.Floor((width - (gap * (columns - 1))) / columns), DayHeight * Ui.Scale);
        var best = days.Where(d => !d.Rest).Select(d => d.Value).DefaultIfEmpty().Max();
        using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(gap));
        for (var i = 0; i < days.Count; i++)
        {
            if (i % columns != 0)
                ImGui.SameLine();
            this.DrawDay(days[i], size, days[i].Value == best && best > 0);
        }
    }

    private void DrawDay(PlannedDay day, Vector2 size, bool best)
    {
        var (back, hover, text) = day.Rest ? (Ui.Side, Ui.Side, Ui.Muted) : best ? (Ui.Accent, Ui.AccentHover, Ui.OnAccent) : (Ui.Raised, Ui.Control, Ui.Text);
        using (ImRaii.PushColor(ImGuiCol.Button, back))
        using (ImRaii.PushColor(ImGuiCol.ButtonHovered, hover))
        using (ImRaii.PushColor(ImGuiCol.ButtonActive, back))
        {
            if (ImGui.Button($"##day{day.Season}-{day.Day}", size) && !day.Rest)
                this.Current = Page.Workshops;
        }

        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var list = ImGui.GetWindowDrawList();
        var color = ImGui.GetColorU32(text);
        var line = ImGui.GetTextLineHeight();
        var padding = 9 * Ui.Scale;
        var inner = size.X - (padding * 2);
        list.AddText(min + new Vector2(padding), color, day.Start.ToLocalTime().ToString("ddd d", English));
        var last = new Vector2(min.X + padding, max.Y - padding - line);
        if (day.Rest)
        {
            list.AddText(last, color, "Rest day");
            return;
        }

        var names = this.CraftsOf(day);
        for (var i = 0; i < Math.Min(2, names.Count); i++)
            list.AddText(new Vector2(min.X + padding, min.Y + padding + ((line + (3 * Ui.Scale)) * (i + 1.25f))), color, Ui.Fit(names[i], inner));
        Ui.Icon(FontAwesomeIcon.Coins, last + new Vector2(line / 2), text);
        list.AddText(last + new Vector2(line * 1.3f, 0), color, $"{day.Value:N0}");
        if (day.Existing)
            Ui.Icon(FontAwesomeIcon.Check, new Vector2(max.X - padding - (line * .4f), min.Y + padding + (line / 2)), text);
        Ui.Tooltip($"{day.Start.ToLocalTime().ToString("dddd d MMMM", English)}{(day.Existing ? ", already in your agenda" : string.Empty)}\n\n{string.Join("\n", names)}\n\nClick to see the hours.");
    }

    /// <summary>What a day makes, the most frequent first.</summary>
    private List<string> CraftsOf(PlannedDay day) =>
        [.. day.Workshops.SelectMany(w => w).GroupBy(s => s.Craft).OrderByDescending(g => g.Count() * host.Workshops.Crafts[g.Key - 1].Value).Select(g => host.Workshops.Crafts[g.Key - 1].Name)];

    /// <summary>What has to be done so that the planned crafts get their materials, grouped by who can get it. What is on the way comes last.</summary>
    private void DrawMissing(bool withBuildings)
    {
        if (host.Agenda is not { } plan)
            return;
        var lines = plan.Supply.Where(l => withBuildings || l.Needed != DateTime.MaxValue || l.State is SupplyState.DoNow or SupplyState.OnTheWay).ToList();
        Ui.Panel("missing", () =>
        {
            var now = lines.Any(l => l.State is SupplyState.DoNow or SupplyState.Replace or SupplyState.TooLate);
            Ui.Heading(lines.Count == 0 ? "You have everything the crafts need" : now ? "To do for the planned crafts"
                : lines.Any(l => l.State == SupplyState.Later) ? "Nothing to do for the planned crafts right now" : "Everything the crafts still need is on its way");
            foreach (var row in lines.Where(l => l.State is not (SupplyState.OnTheWay or SupplyState.Closed)).GroupBy(l => l.Source).OrderBy(g => g.Min(l => l.State)))
            {
                // A button only where it does something now.
                var ready = row.Any(l => l.State == SupplyState.DoNow);
                var late = row.All(l => l.State == SupplyState.TooLate);
                var (icon, color, title, action, job) = row.Key switch
                {
                    SourceKind.Animal => (FontAwesomeIcon.Paw, Ui.Orange, "Animals to catch", "Show me", (JobKind?)null),
                    SourceKind.Crop when row.Any(l => l.State == SupplyState.Replace) => (FontAwesomeIcon.Seedling, Ui.Green, "To replace and plant", Chores.FixCrops, JobKind.FixCrops),
                    SourceKind.Crop => (FontAwesomeIcon.Seedling, Ui.Green, ready ? "To plant" : late ? "Crops at risk" : "To plant after the next harvest", ready ? "Tend crops" : null, JobKind.Crops),
                    SourceKind.Granary => (FontAwesomeIcon.Warehouse, Ui.Gold, "From the granaries", ready ? "Send granaries" : null, JobKind.Granaries),
                    _ => (FontAwesomeIcon.Leaf, Ui.Blue, "To gather", "Gather", JobKind.Gather),
                };
                this.DrawRow(icon, color, title, string.Join("\n", row.Select(l => l.Source == SourceKind.Gather ? $"{l.Lacking} {Name(l)}" : $"{(l.Short > 0 ? l.Short : l.Lacking)} {Name(l)}. {l.Text}")), action, job);
            }

            var coming = lines.Where(l => l.State == SupplyState.OnTheWay).ToList();
            if (coming.Count > 0)
                this.DrawRow(FontAwesomeIcon.Check, Ui.Good, "On the way, in time", string.Join(", ", coming.Select(l => $"{l.Lacking} {Name(l)}")), null, null);
            var closed = lines.Where(l => l.State == SupplyState.Closed).ToList();
            if (closed.Count > 0)
                this.DrawRow(FontAwesomeIcon.Lock, Ui.Grey, "Not reachable yet, needs a tool or flying", string.Join(", ", closed.Select(l => $"{l.Lacking} {Name(l)}")), null, null);
        });

        static string Name(SupplyLine l) => Planner.Short(l.Item).Replace("Sanctuary ", string.Empty);
    }

    private void DrawRow(FontAwesomeIcon icon, Vector4 color, string title, string text, string? action, JobKind? job)
    {
        var top = ImGui.GetCursorPosY();
        var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        var width = 140 * Ui.Scale;
        Ui.Tile(icon, color, 34);
        using (ImRaii.Group())
        using (ImRaii.TextWrapPos(right - (action == null ? 0 : width + (14 * Ui.Scale))))
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 1)))
        {
            ImGui.TextUnformatted(title);
            using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted))
                ImGui.TextUnformatted(text);
        }

        if (action == null)
            return;
        var bottom = ImGui.GetCursorPosY();
        ImGui.SetCursorPos(new Vector2(right - width, top));
        if (job is { } kind)
            this.JobButton(kind, $"{action}##row", new Vector2(width, 34 * Ui.Scale));
        else if (Ui.Button($"{action}##{title}", new Vector2(width, 34 * Ui.Scale)))
            this.Current = Page.Pasture;
        ImGui.SetCursorPosY(Math.Max(bottom, ImGui.GetCursorPosY()));
    }

    /// <summary>Goals that are possible now, but that the plugin cannot do.</summary>
    private void DrawYourself()
    {
        var goals = this.Plan.Goals.Where(g => g.Status == GoalStatus.Ready && g.Upgrade == null).ToList();
        if (goals.Count == 0)
            return;
        Ui.Panel("yourself", () =>
        {
            Ui.Heading("Only you can do these");
            foreach (var goal in goals)
            {
                ImGui.Bullet();
                ImGui.SameLine();
                using (ImRaii.Group())
                {
                    ImGui.TextWrapped(goal.Name + (goal.Exp > 0 ? $", {goal.Exp:N0} EXP" : string.Empty));
                    if (goal.Note.Length > 0)
                        Ui.Note(goal.Note);
                }
            }
        });
    }
}
