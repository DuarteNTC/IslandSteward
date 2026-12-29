using System;
using System.Collections.Generic;
using System.Globalization;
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
    // What catching one animal of each size takes.
    private static readonly (string Name, uint Id, string Materials)[] Restraints =
    [
        ("Makeshift Net", 37615, "1 Branch and 2 Vine"),
        ("Makeshift Restraint", 37616, "3 Hemp and 1 Copper Ore"),
        ("Makeshift Soporific", 37617, "2 Laver, 1 Sap and 2 Jellyfish"),
    ];

    private readonly Dictionary<int, (DateTime Start, DateTime End)?> chances = [];

    private bool onlyThereNow;

    private void DrawPasture()
    {
        var s = this.Snapshot;
        if (host.Pasture is not { } plan)
        {
            Header(Pic.Pasture, "Pasture", s.Pasture.Level == 0 ? "You have no pasture yet." : "Comparing animals for the next weeks. " + AnalysisTime);
            if (s.Pasture.Level > 0)
            {
                this.AnalyzeButton();
                this.DrawAnalysis();
            }

            return;
        }

        var swap = plan.Animals.Any(a => a.Extra > 0);
        Header(Pic.Pasture, $"{plan.Used} of {plan.Slots} animals", (plan.ToCatch, (plan.WeekThen - plan.WeekNow) / 100 * 100) switch
        {
            (var n and > 0, var more) when swap => $"Your pasture is full. {Animals(n)} of another kind would earn you about {more:N0} more cowries a week, once this week and the next are over.",
            (0, _) => "Your pasture is full, and these animals suit your crafts well.",
            (var n, > 0 and var more) => $"{Animals(n)} more would earn you about {more:N0} more cowries a week, once this week and the next are over, and up to {n * PastureRules.ExpPerAnimal:N0} more EXP a day.",
            (var n, _) => $"There is room for {Animals(n)} more. They bring up to {n * PastureRules.ExpPerAnimal:N0} more EXP a day.",
        });

        this.AnalyzeButton();
        if (plan.ToCatch > 0 && !swap)
            this.CatchButton(plan);
        this.DrawAnalysis();
        if (host.PastureAt is { } at)
            Ui.Note($"Compared at {at.ToLocalTime().ToString("HH:mm", English)}, for the crafts of this week and next and the {PastureRules.WeeksAhead} weeks after them.");

        var urgent = plan.Animals.Where(a => a.Urgent > 0).ToList();
        if (urgent.Count > 0)
            this.DrawAnimals("urgent", "Catch these first: planned crafts wait for them", urgent, a => a.Urgent);
        this.DrawAnimals("catch", urgent.Count > 0 ? "Then catch these" : swap ? "Better animals for you" : "Animals to catch", [.. plan.Animals.Where(a => a.Catch > a.Urgent)], a => a.Catch - a.Urgent);
        if (swap)
        {
            Ui.Panel("extra", () =>
            {
                Ui.Heading("Could make room");
                Ui.Note("You have more of these than your crafts use. The plugin never releases an animal: the game asks you when you catch one with a full pasture.");
                foreach (var a in plan.Animals.Where(a => a.Extra > 0))
                    ImGui.TextWrapped($"{a.Extra} x {a.Animal.Name}");
            });
        }

        Ui.Panel("mine", () =>
        {
            Ui.Heading("Your animals");
            foreach (var kind in s.Animals.GroupBy(a => a.Type).OrderBy(g => g.Key))
            {
                var animal = WildAnimal.All.First(a => a.Row == kind.Key);
                ImGui.TextWrapped($"{kind.Count()} x {animal.Name}");
                Ui.Note($"{Short(animal.Leaving)} every day, and {Short(animal.Bonus)} on some: " +
                    string.Join(", ", kind.GroupBy(a => a.Mood).OrderByDescending(m => m.Key).Select(m => $"{m.Count()} {Moods[Math.Clamp(m.Key, 0, Moods.Length - 1)].ToLowerInvariant()} ({100 * PastureRules.Bonus(m.Key):0}%)")));
            }

            if (s.Animals.Count == 0)
                Ui.Note("None yet.");
            this.JobButton(JobKind.Animals, "Take care of them", new Vector2(Ui.WidthOf("Take care of them"), 36 * Ui.Scale));
        });
        this.DrawRatings(plan);
        this.DrawLeavings(plan);
        this.DrawFeeds(plan);
    }

    /// <summary>Only offers what can be caught now. For the rest it says when the next one comes, so nobody has to click to find out.</summary>
    private void CatchButton(PasturePlan plan)
    {
        var wanted = plan.Animals.Where(a => a.Catch > 0).Select(a => (a.Animal, a.Catch, Chance: this.ChanceOf(a.Animal))).ToList();
        var later = wanted.Where(w => !this.IsThere(w.Animal, w.Chance)).OrderBy(w => w.Chance?.Start ?? DateTime.MaxValue).ToList();
        var there = plan.ToCatch - later.Sum(w => w.Catch);
        var why = later.Count == 0 ? null : Catching.WhyNot(later[0].Animal, later[0].Chance, host.ForecastWorks, host.UtcNow) + (later.Count > 1 ? " The others come later, the list below says when." : string.Empty);

        var label = there == 0 || there == plan.ToCatch ? $"Catch {Animals(plan.ToCatch)}" : $"Catch {there} of {Animals(plan.ToCatch)} now";
        var size = new Vector2(Ui.WidthOf(label, true), 40 * Ui.Scale);
        ImGui.SameLine(0, 10 * Ui.Scale);
        if (ImGui.GetContentRegionAvail().X < size.X)
            ImGui.NewLine();
        this.JobButton(JobKind.Catch, label, size, there > 0, FontAwesomeIcon.Paw, there > 0 ? null : why);
        if (why == null)
            return;
        using (ImRaii.PushColor(ImGuiCol.Text, Ui.Accent))
            ImGui.TextWrapped(why);
    }

    private const string AnalysisTime = "This takes about ten seconds, or a minute or more if much of your agenda is still empty.";

    private void DrawAnalysis()
    {
        if (host.Analysis is not { } analysis)
            return;
        Ui.Note($"{analysis.Step}: {(int)(100 * analysis.Part)}%");
        Ui.Bar(analysis.Part, 11);
    }

    private void AnalyzeButton()
    {
        var size = new Vector2(Ui.WidthOf("Analyze animals", true), 40 * Ui.Scale);
        using (ImRaii.Disabled(this.Busy || host.Analyzing))
        {
            if (Ui.Button($"{(host.Analyzing ? "Comparing..." : "Analyze animals")}###analyze", size, false, FontAwesomeIcon.Search))
                host.AnalyzeAnimals();
        }

        Ui.Tooltip(this.Busy ? "Something is running already." : host.Analyzing ? AnalysisTime
            : "Compares all 43 animals of the island for your workshops: first what the planned crafts still lack, then what earns most in the weeks after them. It only calculates and does not move your character.");
    }

    private void DrawRatings(PasturePlan plan) => Ui.Panel("ratings", () =>
    {
        Ui.Heading("All animals, best first");
        ImGui.Checkbox("Only animals that are there now", ref this.onlyThereNow);
        var shown = plan.Ratings.Select(r => (Rating: r, Chance: this.ChanceOf(r.Animal))).Where(x => !this.onlyThereNow || (x.Rating.Use != AnimalUse.Closed && this.IsThere(x.Rating.Animal, x.Chance))).ToList();
        if (shown.Count == 0)
        {
            Ui.Note("None right now.");
            return;
        }

        using var table = ImRaii.Table("ratings", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;
        ImGui.TableSetupColumn("Animal", ImGuiTableColumnFlags.WidthStretch, 1.3f);
        ImGui.TableSetupColumn("For you", ImGuiTableColumnFlags.WidthStretch, 1.1f);
        ImGui.TableSetupColumn("Brings", ImGuiTableColumnFlags.WidthStretch, 1.2f);
        ImGui.TableSetupColumn("When", ImGuiTableColumnFlags.WidthStretch, 1.3f);
        ImGui.TableHeadersRow();
        foreach (var (r, chance) in shown)
        {
            var (text, color) = r.Use switch
            {
                AnimalUse.Needed => ("Needed now", Ui.Orange),
                AnimalUse.Best => ("Best", Ui.Good),
                AnimalUse.Good => ($"Good, {r.Score}%", Ui.Accent),
                AnimalUse.Enough => ($"Not needed, {r.Score}%", Ui.Muted),
                _ => (r.Animal.Rank > this.Snapshot.Rank ? $"From rank {r.Animal.Rank}" : "Cave is closed", Ui.Muted),
            };
            ImGui.TableNextColumn();
            ImGui.TextWrapped(r.Have > 0 ? $"{r.Animal.Name} (you have {r.Have})" : r.Animal.Name);
            this.RatingTooltip(r, chance);
            ImGui.TableNextColumn();
            using (ImRaii.PushColor(ImGuiCol.Text, color))
                ImGui.TextWrapped(text);
            this.RatingTooltip(r, chance);
            ImGui.TableNextColumn();
            ImGui.TextWrapped($"{Short(r.Animal.Leaving)}, sometimes {Short(r.Animal.Bonus)}");
            ImGui.TableNextColumn();
            var now = this.IsThere(r.Animal, chance);
            using (ImRaii.PushColor(ImGuiCol.Text, now ? Ui.Good : Ui.Muted))
                ImGui.TextWrapped(r.Animal.Always ? "Always" : now ? $"Now, until {chance!.Value.End.ToLocalTime().ToString("HH:mm", English)}"
                    : host.ForecastWorks && chance is { } c ? c.Start.ToLocalTime().ToString("ddd d MMM, HH:mm", English) : r.Animal.When);
        }
    });

    private bool IsThere(WildAnimal animal, (DateTime Start, DateTime End)? chance) => Catching.IsThere(animal, chance, host.ForecastWorks, host.UtcNow);

    private void RatingTooltip(AnimalRating r, (DateTime Start, DateTime End)? chance)
    {
        if (!ImGui.IsItemHovered())
            return;
        var use = r.Use switch
        {
            AnimalUse.Needed => "A planned craft waits for what it brings.",
            AnimalUse.Best => "Part of the mix that earns most.",
            AnimalUse.Good => $"Nearly as good: it could take the place of {r.Instead?.Name}.",
            AnimalUse.Enough => "Your animals and the recommended ones already bring enough of its items.",
            _ => "You cannot catch it yet.",
        };
        var crafts = host.Workshops.Crafts.Where(x => x.Rank <= this.Snapshot.Rank && x.Materials.ContainsKey(r.Animal.Leaving)).Select(x => Planner.Short(x.Name)).ToList();
        Ui.Tooltip($"{use}\n\nAround {Chores.Place(r.Animal)}, with a {r.Animal.Restraint}\n{this.When(r.Animal, chance)}\n\n{Short(r.Animal.Leaving)} is used for: {(crafts.Count == 0 ? "nothing at your rank" : string.Join(", ", crafts))}");
    }

    private void DrawAnimals(string id, string title, List<AnimalChoice> animals, Func<AnimalChoice, int> count)
    {
        if (animals.Count == 0)
            return;
        Ui.Panel(id, () =>
        {
            Ui.Heading(title);
            foreach (var (choice, chance) in animals.Select(a => (a, Chance: this.ChanceOf(a.Animal))).OrderBy(x => x.a.Animal.Always ? 0 : 1).ThenBy(x => x.Chance?.Start ?? DateTime.MaxValue).ThenBy(x => x.a.Animal.Row))
            {
                var animal = choice.Animal;
                var top = ImGui.GetCursorPosY();
                var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
                var width = 70 * Ui.Scale;
                using (ImRaii.Group())
                using (ImRaii.TextWrapPos(right - width - (14 * Ui.Scale)))
                using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 1)))
                {
                    ImGui.TextUnformatted($"{count(choice)} x {animal.Name}");
                    using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted))
                    {
                        ImGui.TextUnformatted($"{Short(animal.Leaving)} every day, sometimes {Short(animal.Bonus)}");
                        ImGui.TextUnformatted($"Around {Chores.Place(animal)}, with a {animal.Restraint}");
                    }

                    using (ImRaii.PushColor(ImGuiCol.Text, animal.Always ? Ui.Good : Ui.Accent))
                        ImGui.TextUnformatted(this.When(animal, chance));
                }

                var bottom = ImGui.GetCursorPosY();
                ImGui.SetCursorPos(new Vector2(right - width, top));
                if (Ui.Button($"Map##{id}{animal.Row}", new Vector2(width, 32 * Ui.Scale)))
                    host.ShowOnMap(animal.MapX, animal.MapY, animal.Name);
                Ui.Tooltip("Opens the map with a flag in the middle of the area where it lives.");
                ImGui.SetCursorPosY(Math.Max(bottom, ImGui.GetCursorPosY()));
            }

            var needed = Restraints.Select(r => (r, Count: animals.Where(a => a.Animal.Restraint == r.Name).Sum(count))).Where(r => r.Count > 0);
            Ui.Note("To take along: " + string.Join("; ", needed.Select(n => $"{n.Count} {n.r.Name} (you have {this.Snapshot.Stock.GetValueOrDefault(n.r.Id)}, each takes {n.r.Materials})")) + ". An animal can break free, so take some more.");
        });
    }

    private string When(WildAnimal animal, (DateTime Start, DateTime End)? chance)
    {
        if (animal.Always)
            return "Always there";
        if (!host.ForecastWorks || chance is not { } c)
            return "Only there: " + animal.When;
        var until = c.End.ToLocalTime().ToString("HH:mm", English);
        return c.Start <= host.UtcNow ? $"There now, until {until} ({animal.When})"
            : $"Next chance: {c.Start.ToLocalTime().ToString("ddd d MMM, HH:mm", English)} to {until} ({animal.When})";
    }

    private (DateTime Start, DateTime End)? ChanceOf(WildAnimal animal)
    {
        if (animal.Always)
            return null;
        if (!this.chances.TryGetValue(animal.Row, out var chance) || (chance is { } c && !Catching.StillFits(c, host.UtcNow)))
            this.chances[animal.Row] = chance = Catching.NextChance(animal, host.UtcNow);
        return chance;
    }

    private void DrawLeavings(PasturePlan plan) => Ui.Panel("leavings", () =>
    {
        Ui.Heading("What they bring");
        Ui.Note("On average in a week. \"Best crafts\" is what the best crafts of a later week would use if you had enough of everything.");
        using var table = ImRaii.Table("leavings", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;
        ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch, 1.3f);
        foreach (var name in new[] { "You have", "Planned", "Now", "With these", "Best crafts" })
            ImGui.TableSetupColumn(name, ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableHeadersRow();
        foreach (var l in plan.Leavings.OrderByDescending(l => l.PerWeek))
        {
            ImGui.TableNextColumn();
            this.ItemIcon(l.Id);
            ImGui.TextWrapped(Short(l.Item));
            Number($"{l.Stock}", Ui.Text);
            Number($"{l.Planned}", l.Planned > 0 ? Ui.Text : Ui.Muted);
            Number($"{7 * l.Now:0}", 7 * l.Now < l.PerWeek ? Ui.Warn : Ui.Good);
            Number($"{7 * l.Then:0}", 7 * l.Then < l.PerWeek ? Ui.Warn : Ui.Good);
            Number($"{l.PerWeek:0}", Ui.Muted);
        }

        static void Number(string text, Vector4 color)
        {
            ImGui.TableNextColumn();
            ImGui.TextColored(color, text);
        }
    });

    private void DrawFeeds(PasturePlan plan) => Ui.Panel("feeds", () =>
    {
        Ui.Heading("Food");
        Ui.Note($"Food decides the mood, and the mood decides how often an animal drops a second item. For {plan.Used + plan.ToCatch - plan.Animals.Sum(a => a.Extra)} animals that eat once a day:");
        using (var table = ImRaii.Table("feeds", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
        {
            if (table)
            {
                ImGui.TableSetupColumn("Food", ImGuiTableColumnFlags.WidthStretch, 1.4f);
                ImGui.TableSetupColumn("Mood", ImGuiTableColumnFlags.WidthStretch, 1.3f);
                foreach (var name in new[] { "Items a day", "Crops a day", "Cowries a week" })
                    ImGui.TableSetupColumn(name, ImGuiTableColumnFlags.WidthStretch, 1);
                ImGui.TableHeadersRow();
                foreach (var f in plan.Feeds)
                {
                    foreach (var text in new[] { f.Feed.Name, $"{Moods[f.Feed.Mood]}, {100 * PastureRules.Bonus(f.Feed.Mood):0}%", $"{f.PerDay:0}", f.Produce == 0 ? "0 (apples)" : $"{f.Produce:0}", $"{f.Week:N0}" })
                    {
                        ImGui.TableNextColumn();
                        ImGui.TextWrapped(text);
                    }
                }
            }
        }

        Ui.Note("Do not give Sweetfeed to an animal that is chipper or gleeful: it lowers the mood to content. The plugin gives your Greenfeed to the best moods first. It makes only Sweetfeed by itself.");
    });

    private static string Animals(int n) => n == 1 ? "1 animal" : $"{n} animals";

    private static string Short(string leaving) => Planner.Short(leaving).Replace("Sanctuary ", string.Empty);
}
