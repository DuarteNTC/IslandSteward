using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using IslandSteward.Planning;

namespace IslandSteward.Windows;

/// <summary>The top of the Today page: the raccoon leans on what happens next, and says how things are.</summary>
public sealed partial class Dashboard
{
    private const float BubbleGap = 28, StepWidth = 128, PopupWidth = 470;
    private const string PopupName = "whatwoulditdo";

    private void DrawDesk(List<string> open)
    {
        var steps = NextSteps.Coming(this.Snapshot, open, host.Agenda, host.Data, host.Workshops, host.UtcNow);
        var (page, list) = ((Min: ImGui.GetWindowPos(), Max: ImGui.GetWindowPos() + ImGui.GetWindowSize()), ImGui.GetWindowDrawList());
        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;

        // The raccoon goes when there is no room for it beside what it says.
        var raccoon = (width >= 720 * Ui.Scale ? 327 : width >= 600 * Ui.Scale ? 240 : 0) * Ui.Scale;
        var bubble = raccoon == 0 ? width : MathF.Floor(Math.Min(width - raccoon - (BubbleGap * Ui.Scale), 520 * Ui.Scale));
        Ui.Box("bubble", "bubble", bubble, Ui.Bubble, () => this.Speak(open, steps));

        var said = ImGui.GetItemRectMax();
        var panel = said.Y + (12 * Ui.Scale);
        var head = Vector2.Zero;
        if (raccoon > 0)
        {
            // The panel is as low as the raccoon needs it, or lower if there is much to say.
            panel = Math.Max(panel, start.Y + (raccoon * Art.PanelTop) - (12 * Ui.Scale));
            head = new Vector2(said.X + (BubbleGap * Ui.Scale), panel - (raccoon * Art.PanelTop));
            Art.Draw(list, Pic.Raccoon, head, raccoon);
            DrawPointer(list, new Vector2(said.X - Ui.Pixels(2), Math.Clamp(head.Y + (raccoon * .36f), start.Y + (34 * Ui.Scale), said.Y - (40 * Ui.Scale))));
        }

        ImGui.SetCursorScreenPos(start with { Y = MathF.Round(panel) });
        Ui.Box("next", "next", -1, Ui.Paper, () =>
        {
            using (ImRaii.PushColor(ImGuiCol.Text, Ui.PaperText))
                DrawTimeline(steps, host.UtcNow);
            if (raccoon == 0)
                return;

            // The paws hang over the edge, so they come last and may leave the box.
            var top = ImGui.GetWindowDrawList();
            top.PushClipRect(page.Min, page.Max, false);
            Art.Draw(top, Pic.Paws, head with { Y = MathF.Round(panel) - (raccoon * (Art.PanelTop - Art.PawsTop)) }, raccoon);
            top.PopClipRect();
        });
    }

    /// <summary>What the raccoon says, with the buttons that belong to it.</summary>
    private void Speak(List<string> open, List<NextStep> steps)
    {
        using var ink = ImRaii.PushColor(ImGuiCol.Text, Ui.PaperText);
        if (host.RunningJob is { } job)
        {
            Say(job, host.Status);
            if (Ui.Button("Stop", new Vector2(Ui.WidthOf("Stop", true), 44 * Ui.Scale), danger: true, icon: FontAwesomeIcon.Stop))
                host.Stop();
            return;
        }

        if (host is { NewReport: true, Reports: [var report, ..] })
        {
            var (title, text) = this.Tell(report);
            Say(title, text);
            var size = new Vector2(Ui.WidthOf("See log"), 44 * Ui.Scale);
            if (Ui.Button("OK", size, true))
                host.Dismiss();
            ImGui.SameLine();
            if (Ui.Button("See log", size, light: true))
                this.Current = Page.History;
            return;
        }

        if (!host.Live)
            Say(AwayTitle, this.Away);
        else if (!host.CanWalk)
            Say(NoWayTitle, NoWay);
        else if (open.Count > 0)
            Say($"Your island needs {open.Count} {(open.Count == 1 ? "thing" : "things")} today", open.Count == 1 ? "One click does it." : "Do them all at once, or pick one below.");
        else if (steps.Find(x => x.ByPlayer) is { } next)
            Say("Everything on your island is taken care of", $"Nothing to do until {NextSteps.WhenLong(next, host.UtcNow)}. Then {next.Then}");
        else
            Say("Everything on your island is taken care of", "There is nothing to do right now.");

        const string Do = "Do everything", What = "What would it do?";
        this.JobButton(JobKind.Everything, Do, new Vector2(Ui.WidthOf(Do, true), 44 * Ui.Scale), true, pic: Pic.Loop);
        ImGui.SameLine();
        var width = Ui.WidthOf(What);
        if (ImGui.GetContentRegionAvail().X < width)
            ImGui.NewLine();
        if (Ui.Button(What, new Vector2(width, 44 * Ui.Scale), light: true))
            ImGui.OpenPopup(PopupName);
        Ui.Tooltip("Lists what \"Do everything\" would do now. It does not start anything.");
        this.DrawPopup();

        static void Say(string title, string text)
        {
            using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 3)))
            {
                Ui.Title(title);
                Ui.Note(text, Ui.PaperMuted);
            }

            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (3 * Ui.Scale));
        }
    }

    /// <summary>The tip of the speech bubble, from its right edge towards the raccoon.</summary>
    private static void DrawPointer(ImDrawListPtr list, Vector2 at)
    {
        const int Parts = 12;
        var size = Ui.Size(38, 30);
        Vector2 Upper(float t) => at + (new Vector2(t, (.16f * t) + (.44f * t * t)) * size);
        Vector2 Lower(float t) => at + (new Vector2(t, 1 - (.12f * t) - (.28f * t * t)) * size);

        // Without smoothing, or lines would show where the pieces meet. The ink covers the edges.
        var flags = list.Flags;
        list.Flags &= ~ImDrawListFlags.AntiAliasedFill;
        var fill = ImGui.GetColorU32(Vector4.Lerp(Ui.Bubble.Top, Ui.Bubble.Bottom, .6f));
        for (var i = 0; i < Parts; i++)
            list.AddQuadFilled(Upper((float)i / Parts), Upper((i + 1f) / Parts), Lower((i + 1f) / Parts), Lower((float)i / Parts), fill);
        list.Flags = flags;
        for (var i = 0; i <= Parts; i++)
            list.PathLineTo(Upper((float)i / Parts));
        for (var i = Parts; i >= 0; i--)
            list.PathLineTo(Lower((float)i / Parts));
        list.PathStroke(ImGui.GetColorU32(Ui.Ink), ImDrawFlags.None, Ui.Pixels(2));
    }

    private static void DrawTimeline(List<NextStep> steps, DateTime utcNow)
    {
        Ui.Section("What happens next");
        var width = ImGui.GetContentRegionAvail().X;
        var columns = Math.Min(5, (int)(width / (StepWidth * Ui.Scale)));
        var list = ImGui.GetWindowDrawList();
        var start = ImGui.GetCursorPos();
        var at = ImGui.GetCursorScreenPos();
        using var tight = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 0));
        if (columns < 3)
        {
            // One below the other in a narrow window.
            var small = 40 * Ui.Scale;
            foreach (var step in steps.Take(4))
            {
                var top = ImGui.GetCursorPosY();
                DrawMedal(list, ImGui.GetCursorScreenPos() + new Vector2(small / 2), small, step);
                ImGui.Dummy(new Vector2(small));
                ImGui.SameLine();
                using (ImRaii.Group())
                {
                    using (ImRaii.PushColor(ImGuiCol.Text, Ui.PaperRed, step.Kind == NextKind.Now))
                        Ui.Strong($"{NextSteps.When(step, utcNow)}: {step.Title}");
                    Ui.Note(step.Detail, Ui.PaperMuted);
                }

                ImGui.SetCursorPosY(Math.Max(ImGui.GetCursorPosY(), top + small) + (6 * Ui.Scale));
            }

            return;
        }

        var medal = 48 * Ui.Scale;
        var each = MathF.Floor(width / columns);
        DrawTrack(list, at + new Vector2(medal / 2), at.X + width);
        var bottom = start.Y;
        for (var i = 0; i < Math.Min(columns, steps.Count); i++)
        {
            var step = steps[i];
            DrawMedal(list, at + new Vector2((i * each) + (medal / 2), medal / 2), medal, step);
            var left = start.X + (i * each);
            ImGui.SetCursorPos(new Vector2(left, start.Y + medal + (5 * Ui.Scale)));
            using (ImRaii.Group())
            using (ImRaii.TextWrapPos(left + each - (12 * Ui.Scale)))
            {
                using (Ui.StrongFont())
                {
                    using (ImRaii.PushColor(ImGuiCol.Text, i == 0 ? Ui.PaperRed : Ui.PaperMuted))
                        ImGui.TextUnformatted(NextSteps.When(step, utcNow));
                    ImGui.TextUnformatted(step.Title);
                }

                using (ImRaii.PushColor(ImGuiCol.Text, Ui.PaperMuted))
                    ImGui.TextUnformatted(step.Detail);
            }

            bottom = Math.Max(bottom, ImGui.GetCursorPosY());
        }

        ImGui.SetCursorPos(new Vector2(start.X, bottom));
    }

    /// <summary>The golden arrow on which the stops are.</summary>
    private static void DrawTrack(ImDrawListPtr list, Vector2 from, float right)
    {
        var (half, ink, tip) = (Ui.Pixels(3.5f), Ui.Pixels(2), Ui.Size(24, 14));
        var y = MathF.Round(from.Y);
        var neck = right - tip.X;
        var dark = ImGui.GetColorU32(Ui.Ink);
        list.AddRectFilled(new Vector2(from.X, y - half - ink), new Vector2(neck + ink, y + half + ink), dark);
        list.AddTriangleFilled(new Vector2(neck - ink, y - tip.Y - ink), new Vector2(right + ink, y), new Vector2(neck - ink, y + tip.Y + ink), dark);
        Ui.Fill(list, new Vector2(from.X, y - half), new Vector2(neck + ink, y + half), Ui.Golden.Top, Ui.Golden.Bottom, 0);
        list.AddTriangleFilled(new Vector2(neck + (ink / 2), y - tip.Y + (ink * 1.5f)), new Vector2(right - (ink * 1.5f), y), new Vector2(neck + (ink / 2), y + tip.Y - (ink * 1.5f)), ImGui.GetColorU32(Ui.Accent));
    }

    private static void DrawMedal(ImDrawListPtr list, Vector2 center, float size, NextStep step)
    {
        var (radius, ink) = (size / 2, Ui.Pixels(2));
        var ring = size * .062f;
        list.AddCircleFilled(center, radius, ImGui.GetColorU32(Ui.Ink), 40);
        Ui.FillCircle(list, center, radius - ink, Ui.Rgb(0xfff2c0), Ui.Gold);
        list.AddCircleFilled(center, radius - ink - ring, ImGui.GetColorU32(Ui.Ink), 40);
        Ui.FillCircle(list, center, radius - (ink * 2) - ring, Ui.Rgb(0x7d52a6), Ui.Rgb(0xb48bd2));
        if (step.Kind == NextKind.Now)
            Art.DrawCentered(list, Pic.Face, center, size * .9f);
        else
            Art.DrawCentered(list, step.Kind switch { NextKind.Crops => Pic.Crops, NextKind.Animals => Pic.Pasture, NextKind.Granary => Pic.Granary, _ => Pic.Workshop }, center, size * .66f);
    }

    /// <summary>What "Do everything" would do now, step by step.</summary>
    private void DrawPopup()
    {
        ImGui.SetNextWindowPos(ImGui.GetCursorScreenPos() + Ui.Size(0, 6), ImGuiCond.Appearing);
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Ui.Size(18, 16));
        using var popup = ImRaii.Popup(PopupName);
        if (!popup)
            return;
        using var color = ImRaii.PushColor(ImGuiCol.Text, Ui.Text);
        ImGui.Dummy(new Vector2(PopupWidth * Ui.Scale, 0)); // the window is as wide as its content
        using var wrap = ImRaii.TextWrapPos(ImGui.GetCursorPosX() + (PopupWidth * Ui.Scale));
        using (Ui.SectionFont())
            ImGui.TextUnformatted("What \"Do everything\" would do now");
        foreach (var step in NextSteps.Everything(this.Snapshot, this.Plan, host.Agenda, host.Data, host.GranaryDays, host.ReplacesCrops, host.AsksBefore, host.UtcNow))
        {
            var line = ImGui.GetTextLineHeight();
            Ui.Icon(step.Does ? FontAwesomeIcon.Check : FontAwesomeIcon.Minus, ImGui.GetCursorScreenPos() + new Vector2(line / 2), step.Does ? Ui.Good : Ui.Muted);
            ImGui.Dummy(new Vector2(line));
            ImGui.SameLine();
            using (ImRaii.Group())
            using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Ui.Size(10, 0)))
            {
                using (Ui.StrongFont())
                using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted, !step.Does))
                    ImGui.TextUnformatted(step.Name);
                using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted))
                    ImGui.TextUnformatted(step.Text);
            }
        }

        using (ImRaii.PushColor(ImGuiCol.Text, Ui.Muted))
            ImGui.TextUnformatted("The crafts are chosen again first, so what is planted, sent for and gathered can still change.");
        ImGui.Spacing();
        const string Do = "Do everything";
        this.JobButton(JobKind.Everything, Do, new Vector2(Ui.WidthOf(Do, true), 42 * Ui.Scale), true, pic: Pic.Loop);
        ImGui.SameLine();
        if (Ui.Button("Close", new Vector2(Ui.WidthOf("Close"), 42 * Ui.Scale)))
            ImGui.CloseCurrentPopup();
    }
}
