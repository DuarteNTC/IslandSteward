using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace IslandSteward.Windows;

/// <summary>Colours and the few building blocks every page uses.</summary>
public static class Ui
{
    public static readonly Vector4
        Back = Rgb(0x17181a), Side = Rgb(0x1f2022), Card = Rgb(0x262729), DoneCard = Rgb(0x1f3527), Raised = Rgb(0x3a3b3e), Control = Rgb(0x45474b), ControlHover = Rgb(0x585b60),
        Text = Rgb(0xf3f3f1), Muted = Rgb(0xb9bab6), Accent = Rgb(0xffb02e), AccentHover = Rgb(0xffc45f), OnAccent = Rgb(0x241700),
        Good = Rgb(0x6fd08c), Warn = Rgb(0xffb86b), Red = Rgb(0xc93a3f), RedHover = Rgb(0xdd5257), White = Rgb(0xffffff),
        Orange = Rgb(0xc4632a), Green = Rgb(0x2e8b47), Violet = Rgb(0x7a63d1), Gold = Rgb(0xa97708), Blue = Rgb(0x2f78b7), Grey = Rgb(0x5b5e63);

    private static readonly Dictionary<string, float> Heights = [];
    private static readonly Dictionary<string, float> Measured = [];
    private static readonly HashSet<string> Unseen = [];
    private static int pushedColors, pushedVars;
    private static bool bottomed;

    private const int FramesToHide = 5;

    private static readonly Dictionary<string, int> FramesFit = [];

    /// <summary>The player's UI scale. Every pixel size is multiplied by it.</summary>
    public static float Scale { get; set; } = 1;

    public static Func<IDisposable> TitleFont { get; set; } = () => Nothing.Instance;

    public static Func<IDisposable> HeadingFont { get; set; } = () => Nothing.Instance;

    public static Func<IDisposable> IconFont { get; set; } = () => Nothing.Instance;

    public static Vector2 Size(float x, float y) => new Vector2(x, y) * Scale;

    /// <summary>Called before the window opens. <see cref="PopTheme"/> undoes it.</summary>
    public static void PushTheme()
    {
        Color(ImGuiCol.WindowBg, Back);
        Color(ImGuiCol.TitleBg, Rgb(0x0e0f10));
        Color(ImGuiCol.TitleBgActive, Rgb(0x0e0f10));
        Color(ImGuiCol.TitleBgCollapsed, Rgb(0x0e0f10));
        Color(ImGuiCol.ChildBg, default);
        Color(ImGuiCol.PopupBg, Rgb(0x2b2c2f));
        Color(ImGuiCol.Border, Raised);
        Color(ImGuiCol.Text, Text);
        Color(ImGuiCol.TextDisabled, Muted);
        Color(ImGuiCol.Button, Control);
        Color(ImGuiCol.ButtonHovered, ControlHover);
        Color(ImGuiCol.ButtonActive, Raised);
        Color(ImGuiCol.Header, Raised);
        Color(ImGuiCol.HeaderHovered, Control);
        Color(ImGuiCol.HeaderActive, Control);
        Color(ImGuiCol.FrameBg, Raised);
        Color(ImGuiCol.FrameBgHovered, Control);
        Color(ImGuiCol.FrameBgActive, Control);
        Color(ImGuiCol.CheckMark, Accent);
        Color(ImGuiCol.TableHeaderBg, Raised);
        Color(ImGuiCol.TableRowBg, default);
        Color(ImGuiCol.TableRowBgAlt, new Vector4(1, 1, 1, .03f));
        Color(ImGuiCol.TableBorderLight, Raised);
        Color(ImGuiCol.TableBorderStrong, Raised);
        Color(ImGuiCol.ScrollbarBg, default);
        Color(ImGuiCol.ScrollbarGrab, Control);
        Var(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        Var(ImGuiStyleVar.ItemSpacing, Size(10, 7));
        Var(ImGuiStyleVar.CellPadding, Size(6, 5));
        Var(ImGuiStyleVar.FramePadding, Size(9, 5));
        Round(ImGuiStyleVar.FrameRounding, 8);
        Round(ImGuiStyleVar.ChildRounding, 12);
        Round(ImGuiStyleVar.PopupRounding, 8);
        Round(ImGuiStyleVar.WindowRounding, 8);

        static void Color(ImGuiCol what, Vector4 color)
        {
            ImGui.PushStyleColor(what, color);
            pushedColors++;
        }

        static void Var(ImGuiStyleVar what, Vector2 value)
        {
            ImGui.PushStyleVar(what, value);
            pushedVars++;
        }

        static void Round(ImGuiStyleVar what, float value)
        {
            ImGui.PushStyleVar(what, value * Scale);
            pushedVars++;
        }
    }

    public static void PopTheme()
    {
        ImGui.PopStyleColor(pushedColors);
        ImGui.PopStyleVar(pushedVars);
        pushedColors = pushedVars = 0;
    }

    public static void Title(string text)
    {
        using (TitleFont())
            ImGui.TextWrapped(text);
    }

    public static void Heading(string text)
    {
        using (HeadingFont())
            ImGui.TextWrapped(text);
    }

    public static void Note(string text) => Note(text, Muted);

    public static void Note(string text, Vector4 color)
    {
        using var pushed = ImRaii.PushColor(ImGuiCol.Text, color);
        ImGui.TextWrapped(text);
    }

    /// <summary>A rounded box as high as its content. The height is the one measured in the frame before.</summary>
    public static void Panel(string id, Action content) => Box(id, id, -1, Card, content);

    /// <summary>Boxes with the same group get the same height.</summary>
    public static void Box(string id, string group, float width, Vector4 color, Action content)
    {
        var padding = Size(14, 13);
        using (ImRaii.PushColor(ImGuiCol.ChildBg, color))
        using (ImRaii.PushStyle(ImGuiStyleVar.ChildRounding, 12 * Scale))
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, padding))
        using (var child = ImRaii.Child(id, new Vector2(width, PanelHeight(group)), false,
            ImGuiWindowFlags.AlwaysUseWindowPadding | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            if (!child)
            {
                Unseen.Add(group);
                return;
            }

            var outer = bottomed; // this box can be inside another one
            bottomed = false;
            content();
            if (!bottomed)
                Measured[group] = Math.Max(Measured.GetValueOrDefault(group), ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + padding.Y);
            bottomed = outer;
        }
    }

    /// <summary>The height a box gets in this frame.</summary>
    public static float PanelHeight(string group) => Heights.GetValueOrDefault(group, 100 * Scale);

    /// <summary>
    /// The rest of the window, with a scrollbar when it is needed. The scrollbar makes the page narrower, so texts wrap and boxes get higher,
    /// but the boxes only know that one frame later. ImGui would hide and show the scrollbar in turns, so it goes away only after the page has fit for a while.
    /// </summary>
    public static void ScrollPage(string id, Action content)
    {
        var fits = FramesFit.GetValueOrDefault(id, FramesToHide);
        using var page = ImRaii.Child(id, Vector2.Zero, false,
            ImGuiWindowFlags.AlwaysUseWindowPadding | (fits < FramesToHide ? ImGuiWindowFlags.AlwaysVerticalScrollbar : ImGuiWindowFlags.NoScrollbar));
        if (!page)
            return;
        FramesFit[id] = ImGui.GetScrollMaxY() > 0 ? 0 : Math.Min(fits + 1, FramesToHide);
        content();
    }

    /// <summary>Called once at the end of a frame.</summary>
    public static void EndFrame()
    {
        // A box that is scrolled out of sight is not measured. It may be the highest of its group, so the group does not shrink then.
        foreach (var (group, height) in Measured)
            Heights[group] = Unseen.Contains(group) ? Math.Max(MathF.Ceiling(height), PanelHeight(group)) : MathF.Ceiling(height);
        Measured.Clear();
        Unseen.Clear();
    }

    /// <summary>Lets the rest of a box in a group start at the bottom, however high the others are.</summary>
    public static void ToBottom(string group, float height)
    {
        // The height it needs by itself is measured from here, not from the place it moves to.
        bottomed = true;
        var y = ImGui.GetCursorPosY();
        var padding = 13 * Scale;
        Measured[group] = Math.Max(Measured.GetValueOrDefault(group), y + height + padding);
        ImGui.SetCursorPosY(Math.Max(y, Heights.GetValueOrDefault(group) - height - padding));
    }

    public static bool Button(string label, Vector2 size, bool primary = false, FontAwesomeIcon? icon = null, bool danger = false)
    {
        var (back, hover, text) = primary ? (Accent, AccentHover, OnAccent) : danger ? (Red, RedHover, White) : (Control, ControlHover, Text);
        bool clicked;
        using (ImRaii.PushColor(ImGuiCol.Button, back))
        using (ImRaii.PushColor(ImGuiCol.ButtonHovered, hover))
        using (ImRaii.PushColor(ImGuiCol.ButtonActive, back))
            clicked = ImGui.Button("##" + label, size);

        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var text1 = label.Split("##")[0];
        var iconWidth = icon == null ? 0 : (ImGui.GetTextLineHeight() * 1.45f);
        var textSize = ImGui.CalcTextSize(text1);
        var start = new Vector2((min.X + max.X - textSize.X - iconWidth) / 2, (min.Y + max.Y - textSize.Y) / 2);
        if (icon is { } i)
            Icon(i, start + new Vector2(ImGui.GetTextLineHeight() * .5f, textSize.Y / 2), text);
        ImGui.GetWindowDrawList().AddText(start + new Vector2(iconWidth, 0), ImGui.GetColorU32(text), text1);
        return clicked;
    }

    /// <summary>Width a button needs for its text.</summary>
    public static float WidthOf(string label, bool icon = false) =>
        ImGui.CalcTextSize(label.Split("##")[0]).X + (32 * Scale) + (icon ? ImGui.GetTextLineHeight() * 1.45f : 0);

    public static void Icon(FontAwesomeIcon icon, Vector2 center, Vector4 color)
    {
        using var font = IconFont();
        var text = icon.ToIconString();
        ImGui.GetWindowDrawList().AddText(center - (ImGui.CalcTextSize(text) / 2), ImGui.GetColorU32(color), text);
    }

    /// <summary>A coloured square with an icon. The next item goes to its right.</summary>
    public static void Tile(FontAwesomeIcon icon, Vector4 color, float size)
    {
        size *= Scale;
        var at = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(size), ImGui.GetColorU32(color), 8 * Scale);
        Icon(icon, at + new Vector2(size / 2), White);
        ImGui.Dummy(new Vector2(size));
        ImGui.SameLine();
    }

    public static void Bar(float part, float height)
    {
        var size = new Vector2(ImGui.GetContentRegionAvail().X, height * Scale);
        var at = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(at, at + size, ImGui.GetColorU32(Control), size.Y / 2);
        if (part > 0)
            list.AddRectFilled(at, at + new Vector2(Math.Max(size.Y, size.X * Math.Min(1, part)), size.Y), ImGui.GetColorU32(Accent), size.Y / 2);
        ImGui.Dummy(size);
    }

    public static void Tooltip(string text)
    {
        if (text.Length == 0 || !ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            return;
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Size(12, 10));
        using var tooltip = ImRaii.Tooltip();
        using var wrap = ImRaii.TextWrapPos(350 * Scale);
        ImGui.TextUnformatted(text);
    }

    /// <summary>Shortens a text to fit on one line.</summary>
    public static string Fit(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width)
            return text;
        var length = text.Length - 1;
        while (length > 1 && ImGui.CalcTextSize(text[..length].TrimEnd() + "...").X > width)
            length--;
        return text[..length].TrimEnd() + "...";
    }

    private static Vector4 Rgb(uint c) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, 1);

    private sealed class Nothing : IDisposable
    {
        public static readonly Nothing Instance = new();

        public void Dispose()
        {
        }
    }
}
