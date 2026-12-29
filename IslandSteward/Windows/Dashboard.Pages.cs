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

/// <summary>The pages behind the Today page.</summary>
public sealed partial class Dashboard
{
    private static readonly string[] Roman = ["-", "I", "II", "III", "IV", "V"];
    private static readonly string[] Moods = ["Hostile", "Unhappy", "Content", "Chipper", "Gleeful"];

    private void DrawWorkshops()
    {
        Header(Pic.Workshop, "Workshops", "What your workshops make, and what it earns.");
        this.DrawWeek();
        if (host.Agenda is not { } plan)
            return;

        var season = plan.Days[0].Season;
        foreach (var days in plan.Days.GroupBy(d => d.Season))
        {
            Ui.Panel("hours" + (days.Key - season), () =>
            {
                Ui.Heading(days.Key == season ? "This week, hour by hour" : "Next week, hour by hour");
                this.DrawAgendaTable([.. days]);
            });
        }

        using (ImRaii.Disabled(host.Calculating))
        {
            if (ImGui.Button(host.Calculating ? "Calculating..." : "Calculate again"))
                host.Recalculate();
        }

        Ui.Note("When each craft peaks was recorded by the Overseas Casuals community.");
    }

    private void DrawAgendaTable(List<PlannedDay> days)
    {
        var count = days.Max(d => d.Workshops.Count);
        var narrow = ImGui.GetContentRegionAvail().X < (150 + (110 * count)) * Ui.Scale;
        using var table = ImRaii.Table(narrow ? "agendanarrow" : "agenda", (narrow ? 1 : count) + 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;
        string Hours(PlannedDay day, int workshop) => string.Join("\n", day.Workshops[workshop].Select(s => $"{day.Start.AddHours(s.Hour).ToLocalTime().ToString("HH:mm", English)}  {host.Workshops.Crafts[s.Craft - 1].Name}"));

        ImGui.TableSetupColumn("Day", ImGuiTableColumnFlags.WidthFixed, 82 * Ui.Scale);
        for (var w = 0; w < (narrow ? 1 : count); w++)
            ImGui.TableSetupColumn(narrow ? "Crafts" : $"Workshop {w + 1}", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Cowries", ImGuiTableColumnFlags.WidthFixed, 62 * Ui.Scale);
        ImGui.TableHeadersRow();
        foreach (var day in days)
        {
            ImGui.TableNextColumn();
            ImGui.Text(day.Start.ToLocalTime().ToString("ddd d MMM", English));
            if (day.Existing)
                Ui.Note("In agenda", Ui.Good);
            for (var w = 0; w < count; w++)
            {
                if (w == 0 || !narrow)
                    ImGui.TableNextColumn();
                if (day.Rest)
                {
                    if (w == 0)
                        ImGui.TextDisabled("Rest day");
                    continue;
                }

                if (narrow)
                    Ui.Strong($"Workshop {w + 1}");
                ImGui.TextWrapped(Hours(day, w));
            }

            ImGui.TableNextColumn();
            ImGui.Text(day.Rest ? "-" : $"{day.Value:N0}");
        }
    }

    private void DrawShopping()
    {
        Header(Pic.List, "Shopping list", "What the planned crafts and your goals still need.");
        this.DrawMissing(true);
        if (host.Agenda is { Supply.Count: > 0 } plan)
            Ui.Panel("needs", () => this.DrawSupply(plan));
        if (host.Agenda is { Crops.Count: > 0 } agenda)
            Ui.Panel("cropcheck", () => this.DrawCropCheck(agenda));
        Ui.Panel("materials", () =>
        {
            Ui.Heading("Everything for your goals up to rank 20");
            Ui.Note("Items the workshops will use are not subtracted here.");
            this.DrawMaterials();
        });
    }

    /// <summary>What grows, against what the crafts of this week and the next take.</summary>
    private void DrawCropCheck(AgendaPlan plan)
    {
        Ui.Heading("Your cropland and the planned crafts");
        Ui.Note(plan.Fixes.Count == 0 ? "No plant has to be replaced for the crafts in your agenda."
            : "Some crafts only get their crops if you replace plants that nothing needs: " + string.Join(", ", plan.Fixes.GroupBy(f => (f.Old, f.New)).Select(g => $"{g.Count()} x {Planner.Short(g.Key.New.Crop)} instead of {Planner.Short(g.Key.Old.Crop)}")) + ".",
            plan.Fixes.Count == 0 ? Ui.Muted : Ui.Warn);
        using (var table = ImRaii.Table("cropcheck", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
        {
            if (table)
            {
                ImGui.TableSetupColumn("Crop", ImGuiTableColumnFlags.WidthStretch, 1);
                ImGui.TableSetupColumn("Plots", ImGuiTableColumnFlags.WidthFixed, 44 * Ui.Scale);
                ImGui.TableSetupColumn("In stock", ImGuiTableColumnFlags.WidthFixed, 62 * Ui.Scale);
                ImGui.TableSetupColumn("Needed", ImGuiTableColumnFlags.WidthFixed, 58 * Ui.Scale);
                ImGui.TableSetupColumn("Result", ImGuiTableColumnFlags.WidthStretch, 1);
                ImGui.TableHeadersRow();
                foreach (var crop in plan.Crops)
                {
                    ImGui.TableNextColumn();
                    this.ItemIcon(host.Data.Item(crop.Crop.Crop).Id);
                    ImGui.TextWrapped(Planner.Short(crop.Crop.Crop));
                    ImGui.TableNextColumn();
                    ImGui.Text($"{crop.Plots}");
                    ImGui.TableNextColumn();
                    ImGui.Text($"{crop.Free}");
                    ImGui.TableNextColumn();
                    ImGui.Text($"{crop.Needed}");
                    ImGui.TableNextColumn();
                    var state = plan.Supply.FirstOrDefault(l => l.Item == crop.Crop.Crop)?.State;
                    var (text, color) = crop.Short > 0 ? state switch
                        {
                            SupplyState.Later => ("Sow more after the harvest", Ui.Text),
                            SupplyState.DoNow => ("Sow more now", Ui.Accent),
                            SupplyState.Replace => ("Fix crops", Ui.Warn),
                            _ => ($"{crop.Short} too few", Ui.Warn),
                        }
                        : crop.Spare > 0 ? ($"{crop.Spare} {(crop.Spare == 1 ? "plot" : "plots")} to spare", Ui.Muted) : ("Enough", Ui.Good);
                    using (ImRaii.PushColor(ImGuiCol.Text, color))
                        ImGui.TextWrapped(text);
                }
            }
        }

        Ui.Tooltip("One plot gives 5. Stock that your next buildings need is not counted.");
        this.JobButton(JobKind.FixCrops, plan.Fixes.Count > 0 ? Chores.FixCrops : "Check and fix crops", new Vector2(Ui.WidthOf("Check and fix crops", true), 38 * Ui.Scale), plan.Fixes.Count > 0, FontAwesomeIcon.Seedling);
    }

    /// <summary>For every missing item: where it comes from, whether that is in time, and which animals drop it.</summary>
    private void DrawSupply(AgendaPlan plan)
    {
        Ui.Heading("Item by item");
        var narrow = ImGui.GetContentRegionAvail().X < 520 * Ui.Scale;
        using var table = ImRaii.Table(narrow ? "needsnarrow" : "needs", narrow ? 2 : 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;
        ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 1);
        if (!narrow)
            ImGui.TableSetupColumn("Missing", ImGuiTableColumnFlags.WidthFixed, 62 * Ui.Scale);
        ImGui.TableSetupColumn("How to get it", ImGuiTableColumnFlags.WidthStretch, narrow ? 1.7f : 2.2f);
        if (!narrow)
            ImGui.TableSetupColumn("Needed", ImGuiTableColumnFlags.WidthFixed, 80 * Ui.Scale);
        ImGui.TableHeadersRow();
        foreach (var line in plan.Supply)
        {
            var needed = line.Needed == DateTime.MaxValue ? "Building" : line.Needed.ToLocalTime().ToString("ddd d MMM", English);
            ImGui.TableNextColumn();
            this.ItemIcon(line.Id);
            ImGui.TextWrapped(line.Item);
            if (narrow)
            {
                ImGui.TextColored(Ui.Accent, $"{line.Lacking} missing");
                Ui.Note(line.Needed == DateTime.MaxValue ? "For a building" : $"For {needed}");
            }
            else
            {
                ImGui.TableNextColumn();
                ImGui.TextColored(Ui.Accent, $"{line.Lacking}");
            }

            ImGui.TableNextColumn();
            var (word, color) = line.State switch
            {
                SupplyState.OnTheWay => ("On the way", Ui.Good),
                SupplyState.DoNow => ("Do this now", Ui.Accent),
                SupplyState.Replace => ("Fix crops", Ui.Warn),
                SupplyState.Later => ("Soon", Ui.Text),
                SupplyState.TooLate => ("At risk", Ui.Warn),
                _ => ("Not yet", Ui.Muted),
            };
            ImGui.TextColored(color, word);
            ImGui.TextWrapped(line.Text);
            if (line.Catch.Count > 0)
                this.DrawCatch(line);
            if (narrow)
                continue;
            ImGui.TableNextColumn();
            ImGui.Text(needed);
        }
    }

    private void DrawCatch(SupplyLine line)
    {
        Ui.Note(line.State == SupplyState.OnTheWay ? "To get more of it, catch:" : "Catch:");
        foreach (var animal in line.Catch)
        {
            if (ImGui.SmallButton($"Map##{line.Id}-{animal.Row}"))
                host.ShowOnMap(animal.MapX, animal.MapY, animal.Name);
            Ui.Tooltip("Opens the map with a flag in the middle of the area where it lives.");
            ImGui.SameLine();
            ImGui.TextWrapped($"{animal.Name}: around {Chores.Place(animal)}, {animal.When}, with a {animal.Restraint}");
        }
    }

    private void DrawMaterials()
    {
        using var table = ImRaii.Table("materials", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;
        ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("Have / need", ImGuiTableColumnFlags.WidthFixed, 92 * Ui.Scale);
        ImGui.TableSetupColumn("Missing", ImGuiTableColumnFlags.WidthFixed, 62 * Ui.Scale);
        ImGui.TableSetupColumn("Rank", ImGuiTableColumnFlags.WidthFixed, 42 * Ui.Scale);
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthStretch, 1.3f);
        ImGui.TableHeadersRow();
        foreach (var m in this.Plan.Materials)
        {
            ImGui.TableNextColumn();
            this.ItemIcon(m.Item.Id);
            ImGui.TextWrapped(m.Item.Name);
            ImGui.TableNextColumn();
            ImGui.Text($"{m.Have} / {m.Need}");
            ImGui.TableNextColumn();
            ImGui.TextColored(m.Missing > 0 ? Ui.Accent : Ui.Good, m.Missing > 0 ? $"{m.Missing}" : "Done");
            ImGui.TableNextColumn();
            ImGui.Text($"{m.FirstRank}");
            ImGui.TableNextColumn();
            ImGui.TextWrapped(m.Source);
        }
    }

    private void DrawGoals()
    {
        var s = this.Snapshot;
        Header(Pic.Goals, s.Rank < Planner.MaxRank ? $"Rank {s.Rank}, about {this.Plan.Forecast.Sum(f => f.Days):0} days to rank {Planner.MaxRank}" : "You reached the highest rank", $"Vision: {this.Plan.Vision}. {this.Plan.Objective}");
        if (this.Plan.Advice.Count > 0)
        {
            Ui.Panel("advice", () =>
            {
                Ui.Heading("What helps most now");
                foreach (var line in this.Plan.Advice)
                {
                    ImGui.Bullet();
                    ImGui.SameLine();
                    ImGui.TextWrapped(line);
                }
            });
        }

        this.DrawYourself();
        foreach (var rank in this.Plan.Goals.GroupBy(g => g.Rank))
        {
            var open = rank.Count(g => g.Status != GoalStatus.Done);
            if (open == 0 && !host.ShowDoneGoals)
                continue;
            var exp = rank.Where(g => g.Status != GoalStatus.Done).Sum(g => g.Exp);
            if (ImGui.CollapsingHeader($"Rank {rank.Key}: {(open == 0 ? "done" : $"{open} left, {exp:N0} EXP")}###rank{rank.Key}", rank.Key <= s.Rank ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None))
                this.DrawGoalTable($"goals{rank.Key}", rank.Where(g => host.ShowDoneGoals || g.Status != GoalStatus.Done));
        }

        if (ImGui.CollapsingHeader("How long each rank takes"))
            this.DrawExp();
        var showDone = host.ShowDoneGoals;
        if (ImGui.Checkbox("Show finished goals", ref showDone))
            host.ShowDoneGoals = showDone;
    }

    private static (string Text, Vector4 Color) Describe(GoalStatus status) => status switch
    {
        GoalStatus.Confirm => ("Finished", Ui.Good),
        GoalStatus.Ready => ("Ready", Ui.Good),
        GoalStatus.NeedMaterials => ("Missing items", Ui.Accent),
        GoalStatus.Blocked => ("Waiting", Ui.Warn),
        GoalStatus.InProgress => ("Building", Ui.Warn),
        GoalStatus.Done => ("Done", Ui.Muted),
        _ => ("Later", Ui.Muted),
    };

    private void DrawGoalTable(string id, IEnumerable<Goal> goals)
    {
        using var table = ImRaii.Table(id, 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;

        ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthFixed, 96 * Ui.Scale);
        ImGui.TableSetupColumn("Goal", ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn("EXP", ImGuiTableColumnFlags.WidthFixed, 52 * Ui.Scale);
        ImGui.TableSetupColumn("What to do", ImGuiTableColumnFlags.WidthStretch, 1.3f);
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
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Ui.Size(12, 10));
        using var tooltip = ImRaii.Tooltip();
        foreach (var (name, count) in goal.Materials)
        {
            var item = host.Data.Item(name);
            this.ItemIcon(item.Id);
            ImGui.Text($"{this.Snapshot.Stock.GetValueOrDefault(item.Id)} / {count} {name}");
        }

        if (goal.Hours > 0)
            ImGui.Text($"Takes about {goal.Hours} h to build");
    }

    private void DrawExp()
    {
        Ui.Note($"With workshops running 5 days a week (about {this.Plan.DailyWorkshopExp:N0} EXP a day), crops and animals tended every day (up to {this.Plan.DailyCareExp:N0} more), and every goal done.");
        using var table = ImRaii.Table("exp", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;
        ImGui.TableSetupColumn("Rank");
        ImGui.TableSetupColumn("EXP left");
        ImGui.TableSetupColumn("From goals");
        ImGui.TableSetupColumn("Days");
        ImGui.TableHeadersRow();
        foreach (var f in this.Plan.Forecast)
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
    }

    private void DrawIsland()
    {
        var s = this.Snapshot;
        Header(Pic.Island, "My island", "How everything stands, as the plugin read it.");
        Ui.Panel("buildings", () =>
        {
            Ui.Heading("Buildings");
            using var table = ImRaii.Table("buildings", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
            if (!table)
                return;
            Line("Flying", Flying.Describe(s));
            Line("Cozy cabin", $"Level {Roman[Math.Clamp(s.Cabin, 0, 5)]}");
            for (var i = 0; i < s.Workshops.Count; i++)
                Line($"Workshop {i + 1}", Building(s.Workshops[i]));
            for (var i = 0; i < s.Granaries.Count; i++)
                Line($"Granary {i + 1}", Building(s.Granaries[i]) + this.Expedition(i));
            Line("Cropland", Building(s.Cropland));
            Line("Pasture", Building(s.Pasture));
            for (var i = 0; i < s.Landmarks.Count; i++)
            {
                var l = s.Landmarks[i];
                Line($"Landmark {i + 1}", l.Id == 0 ? "Empty" : (host.Data.Landmarks.FirstOrDefault(x => x.Id == l.Id)?.Name ?? "Unknown") + Construction(l.HoursLeft, l.Constructing));
            }
        });
        Ui.Panel("animals", () =>
        {
            Ui.Heading($"Animals ({s.Animals.Count})");
            using var table = ImRaii.Table("animals", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
            if (!table)
                return;
            foreach (var a in s.Animals)
            {
                Line(host.Data.Animals.GetValueOrDefault(a.Type, "Unknown"), (a.Mood < Moods.Length ? Moods[a.Mood] : "Unknown mood") +
                    (a.Food == 0 ? ", starving" : $", food for {a.Food} h") + (!a.Cared && FeedingRules.HoursToNextMeal(a.Food) > 0 ? ", has eaten" : string.Empty) + (a.LeavingsReady ? ", leavings ready" : string.Empty) + Care(a.Cared, a.CareHalted, 0));
            }
        });
        Ui.Panel("crops", () =>
        {
            Ui.Heading($"Crops ({s.Crops.Count(c => c.Type != 0)} of {s.Crops.Count} plots used)");
            using var table = ImRaii.Table("crops", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
            if (!table)
                return;
            foreach (var (row, plots, state) in Chores.Cropland(s, host.UtcNow))
                Line($"{plots} x {host.Data.Crops.GetValueOrDefault(row, "Unknown")}", state);

            if (s.Crops.Any(c => c.Type == 0))
                Line($"{s.Crops.Count(c => c.Type == 0)} empty plots", "Ready to plant");
        });

        static void Line(string name, string text)
        {
            ImGui.TableNextColumn();
            ImGui.TextWrapped(name);
            ImGui.TableNextColumn();
            Ui.Note(text);
        }
    }

    private static string Building(BuildingState b) => b.Level == 0 ? "Not built" : $"Level {Roman[Math.Clamp(b.Level, 0, 5)]}{Construction(b.HoursLeft, b.Constructing)}";

    private static string Construction(int hours, bool constructing) =>
        !constructing ? string.Empty : hours == 0 ? ", finished, click its sign" : $", ready in {hours} h";

    private static string Care(bool cared, bool halted, int stored) =>
        !cared ? string.Empty : (halted ? ", paid care stopped" : ", paid care") + (stored > 0 ? $", {stored} stored" : string.Empty);

    private string Expedition(int i)
    {
        var s = this.Snapshot;
        if (s.Granaries[i].Level == 0 || i >= s.GranaryRuns.Count)
            return string.Empty;
        if (!s.GranariesKnown)
            return ", expedition not checked yet";
        var run = s.GranaryRuns[i];
        return run.DaysLeft == 0 ? ", waiting for you"
            : $", {host.Data.Expeditions.FirstOrDefault(e => e.Id == run.Expedition)?.Name} for {run.DaysLeft} more {(run.DaysLeft == 1 ? "day" : "days")}{(run.RareWaiting == GranaryRun.Unknown ? ", something to collect" : $", {run.RareWaiting} rare items to collect")}";
    }

    private void DrawHistory()
    {
        if (this.Busy == false && host.NewReport)
            host.Dismiss();
        Header(Pic.History, "History", "What the plugin did, the newest first.");
        if (host.Reports.Count == 0)
            Ui.Panel("none", () => Ui.Note("Nothing yet."));
        for (var i = 0; i < host.Reports.Count; i++)
        {
            var report = host.Reports[i];
            var number = i;

            // Named by its start time, so a report stays open or closed when a new one comes in.
            var id = $"report{report.Start.Ticks}";
            Ui.Panel(id, () => DrawReport(report, id, number == 0));
        }

        if (host.Log.Count == 0 || !ImGui.CollapsingHeader("Every message"))
            return;
        Ui.Panel("log", () =>
        {
            for (var i = host.Log.Count - 1; i >= 0; i--)
                ImGui.TextWrapped(host.Log[i]);
        });
    }

    private static void DrawReport(JobReport report, string id, bool open)
    {
        ImGui.SetNextItemOpen(open, ImGuiCond.Once);
        bool shown;
        using (Ui.HeadingFont())
            shown = ImGui.TreeNodeEx($"{report.Name}, {report.Start.ToString("ddd d MMM, HH:mm", English)}###{id}", ImGuiTreeNodeFlags.NoTreePushOnOpen);
        Ui.Note(report.End == null ? "Running now" : report.Summary());
        if (!shown)
            return;
        ImGui.Spacing();
        foreach (var step in report.Steps)
        {
            var (icon, color) = step.State switch
            {
                StepState.Done => (FontAwesomeIcon.Check, step.Idle == null ? Ui.Good : Ui.Muted),
                StepState.Problem => (FontAwesomeIcon.ExclamationTriangle, Ui.Warn),
                StepState.Running => (FontAwesomeIcon.Running, Ui.Accent),
                StepState.Stopped => (FontAwesomeIcon.Stop, Ui.Muted),
                _ => (FontAwesomeIcon.Minus, Ui.Muted),
            };
            var line = ImGui.GetTextLineHeight();
            Ui.Icon(icon, ImGui.GetCursorScreenPos() + new Vector2(line / 2), color);
            ImGui.Dummy(new Vector2(line));
            ImGui.SameLine();
            using var group = ImRaii.Group();
            using var tight = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 3));
            using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted, step.State == StepState.Waiting))
                ImGui.TextWrapped(step.State == StepState.Waiting ? step.Name + (report.End == null ? string.Empty : ": not reached") : step.Name);
            foreach (var text in step.Lines)
                Ui.Note(text);
        }
    }
}
