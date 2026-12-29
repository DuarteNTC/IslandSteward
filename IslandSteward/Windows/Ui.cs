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
        Back = Rgb(0x2a1846), Side = Rgb(0x1c0f32), TitleBar = Rgb(0x150a26), Raised = Rgb(0x4b2f78), Control = Rgb(0x55327c), ControlHover = Rgb(0x6f4798), Edge = Rgb(0x6a4596),
        Text = Rgb(0xfff6ee), Muted = Rgb(0xd2c0e6), MenuText = Rgb(0xd6c6e8), Group = Rgb(0xff9f92), Accent = Rgb(0xf8c968), AccentHover = Rgb(0xffe09a), OnAccent = Rgb(0x331706),
        Good = Rgb(0x92e0a2), Warn = Rgb(0xffb778), Red = Rgb(0xd92f3a), White = Rgb(0xffffff), Ink = Rgb(0x211008),
        PaperText = Rgb(0x331706), PaperMuted = Rgb(0x6b4638), PaperRed = Rgb(0xb81d33),
        Orange = Rgb(0xd0703a), Green = Rgb(0x3f9457), Violet = Rgb(0x8a63c4), Gold = Rgb(0xc8832f), Blue = Rgb(0x3f7fc4), Grey = Rgb(0x6d5f80);

    /// <summary>How a box or button is painted: an ink outline, a light line inside it, and a fill from top to bottom.</summary>
    public sealed record Skin(Vector4 Top, Vector4 Bottom, Vector4 Edge, float Round = 11);

    public static readonly Skin
        Card = new(Rgb(0x3f2766), Rgb(0x351f56), Rgb(0x6a4596)),
        DoneCard = new(Rgb(0x24503c), Rgb(0x1c3f35), Rgb(0x4c8a68)),
        Picked = new(Rgb(0x7d52a6), Rgb(0x5c3784), Rgb(0xb88ed8), 9),
        Unpicked = new(Rgb(0x2a1846), Rgb(0x24133d), Rgb(0x4b2f78)),
        Paper = new(Rgb(0xfff7ea), Rgb(0xf7e4ca), Rgb(0xffffff)),
        Bubble = new(Rgb(0xffffff), Rgb(0xfdeee4), Rgb(0xffffff), 20),
        Primary = new(Rgb(0xf4574c), Rgb(0xb81d33), Rgb(0xff9c8c), 9),
        Plain = new(Rgb(0x6f4798), Rgb(0x55327c), Rgb(0xa67cc8), 9),
        Light = new(Rgb(0xffffff), Rgb(0xf3e6f5), Rgb(0xffffff), 9),
        Golden = new(Rgb(0xffe9a6), Rgb(0xe2a042), Rgb(0xfff6cf), 9);

    private static readonly Dictionary<string, float> Heights = [];
    private static readonly Dictionary<string, float> Measured = [];
    private static readonly HashSet<string> Unseen = [];
    private static int pushedColors, pushedVars;
    private static bool bottomed;

    private const int FramesToHide = 5;

    private static readonly Dictionary<string, int> FramesFit = [];

    /// <summary>The player's UI scale. Every pixel size is multiplied by it.</summary>
    public static float Scale { get; set; } = 1;

    /// <summary>The height of a line in each font, before scaling.</summary>
    public const float TitleSize = 35, SectionSize = 24, HeadingSize = 22, TextSize = 20;

    public static Func<IDisposable> TextFont { get; set; } = () => Nothing.Instance;

    public static Func<IDisposable> TitleFont { get; set; } = () => Nothing.Instance;

    /// <summary>For the name of a whole section, smaller than a title.</summary>
    public static Func<IDisposable> SectionFont { get; set; } = () => Nothing.Instance;

    public static Func<IDisposable> HeadingFont { get; set; } = () => Nothing.Instance;

    /// <summary>The size of the text, but bold.</summary>
    public static Func<IDisposable> StrongFont { get; set; } = () => Nothing.Instance;

    public static Func<IDisposable> IconFont { get; set; } = () => Nothing.Instance;

    public static Vector2 Size(float x, float y) => new Vector2(x, y) * Scale;

    /// <summary>Called before the window opens. <see cref="PopTheme"/> undoes it.</summary>
    public static void PushTheme()
    {
        Color(ImGuiCol.WindowBg, Back);
        Color(ImGuiCol.TitleBg, TitleBar);
        Color(ImGuiCol.TitleBgActive, TitleBar);
        Color(ImGuiCol.TitleBgCollapsed, TitleBar);
        Color(ImGuiCol.ChildBg, default);
        Color(ImGuiCol.PopupBg, Rgb(0x351f56));
        Color(ImGuiCol.Border, Edge);
        Color(ImGuiCol.Text, Text);
        Color(ImGuiCol.TextDisabled, Muted);
        Color(ImGuiCol.Button, Control);
        Color(ImGuiCol.ButtonHovered, ControlHover);
        Color(ImGuiCol.ButtonActive, Raised);
        Color(ImGuiCol.Header, Raised);
        Color(ImGuiCol.HeaderHovered, Control);
        Color(ImGuiCol.HeaderActive, Control);
        Color(ImGuiCol.FrameBg, Side);
        Color(ImGuiCol.FrameBgHovered, Raised);
        Color(ImGuiCol.FrameBgActive, Raised);
        Color(ImGuiCol.CheckMark, Accent);
        Color(ImGuiCol.TableHeaderBg, Raised);
        Color(ImGuiCol.TableRowBg, default);
        Color(ImGuiCol.TableRowBgAlt, new Vector4(1, 1, 1, .03f));
        Color(ImGuiCol.TableBorderLight, Raised);
        Color(ImGuiCol.Separator, Edge);
        Color(ImGuiCol.SliderGrab, Accent);
        Color(ImGuiCol.SliderGrabActive, AccentHover);
        Color(ImGuiCol.TextSelectedBg, ControlHover);
        Color(ImGuiCol.TableBorderStrong, Raised);
        Color(ImGuiCol.ScrollbarBg, default);
        Color(ImGuiCol.ScrollbarGrab, Control);
        Color(ImGuiCol.ScrollbarGrabHovered, ControlHover);
        Color(ImGuiCol.ScrollbarGrabActive, ControlHover);
        Color(ImGuiCol.ResizeGrip, Control);
        Color(ImGuiCol.ResizeGripHovered, ControlHover);
        Color(ImGuiCol.ResizeGripActive, ControlHover);
        Var(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        Var(ImGuiStyleVar.ItemSpacing, Size(10, 7));
        Var(ImGuiStyleVar.CellPadding, Size(6, 5));
        Var(ImGuiStyleVar.FramePadding, Size(9, 5));
        Round(ImGuiStyleVar.FrameRounding, 8);
        Round(ImGuiStyleVar.ChildRounding, 12);
        Round(ImGuiStyleVar.PopupRounding, 8);
        Round(ImGuiStyleVar.WindowRounding, 8);
        Round(ImGuiStyleVar.FrameBorderSize, 1);
        Round(ImGuiStyleVar.PopupBorderSize, 1);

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

    public static void Section(string text)
    {
        using (SectionFont())
            ImGui.TextWrapped(text);
    }

    public static void Strong(string text)
    {
        using (StrongFont())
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
    public static void Box(string id, string group, float width, Skin skin, Action content)
    {
        var padding = Size(14, 13);
        var min = ImGui.GetCursorScreenPos();
        Plate(ImGui.GetWindowDrawList(), min, min + new Vector2(width > 0 ? width : ImGui.GetContentRegionAvail().X, PanelHeight(group)), skin);
        using (ImRaii.PushColor(ImGuiCol.ChildBg, default(Vector4)))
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

    /// <summary>Paints a box, a button or anything else with corners.</summary>
    public static void Plate(ImDrawListPtr list, Vector2 min, Vector2 max, Skin skin)
    {
        var round = skin.Round * Scale;
        var ink = new Vector2(Pixels(2));
        var line = Pixels(1);
        list.AddRectFilled(min, max, ImGui.GetColorU32(Ink), round);
        Fill(list, min + ink, max - ink, skin.Top, skin.Bottom, round - ink.X);
        list.AddRect(min + ink + new Vector2(line / 2), max - ink - new Vector2(line / 2), ImGui.GetColorU32(skin.Edge), round - ink.X, ImDrawFlags.None, line);
    }

    /// <summary>A rectangle that changes its colour from top to bottom.</summary>
    public static void Fill(ImDrawListPtr list, Vector2 min, Vector2 max, Vector4 top, Vector4 bottom, float round)
    {
        var from = list.VtxBuffer.Size;
        list.AddRectFilled(min, max, ImGui.GetColorU32(Vector4.One), round);
        Shade(list, from, min.Y, max.Y, top, bottom);
    }

    public static void FillCircle(ImDrawListPtr list, Vector2 center, float radius, Vector4 top, Vector4 bottom)
    {
        var from = list.VtxBuffer.Size;
        list.AddCircleFilled(center, radius, ImGui.GetColorU32(Vector4.One), 40);
        Shade(list, from, center.Y - radius, center.Y + radius, top, bottom);
    }

    /// <summary>A line thickness in whole pixels, at least one.</summary>
    public static float Pixels(float size) => Math.Max(1, MathF.Round(size * Scale));

    /// <summary>ImGui can only fill round shapes with one colour, so the corners that were just added get theirs here. Their transparency stays: it smooths the edge.</summary>
    private static unsafe void Shade(ImDrawListPtr list, int from, float y0, float y1, Vector4 top, Vector4 bottom)
    {
        var corners = list.VtxBuffer.Data;
        for (var i = from; i < list.VtxBuffer.Size; i++)
        {
            var color = Vector4.Lerp(top, bottom, Math.Clamp((corners[i].Pos.Y - y0) / (y1 - y0), 0, 1));
            corners[i].Col = (corners[i].Col & 0xff000000) | (ImGui.ColorConvertFloat4ToU32(color) & 0x00ffffff);
        }
    }

    public static bool Button(string label, Vector2 size, bool primary = false, FontAwesomeIcon? icon = null, bool danger = false, Pic? pic = null, bool light = false)
    {
        var (skin, text) = primary || danger ? (Primary, White) : light ? (Light, Control) : (Plain, Text);
        var clicked = ImGui.InvisibleButton("##" + label, size);
        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var list = ImGui.GetWindowDrawList();
        Plate(list, min, max, ImGui.IsItemActive() ? Mix(skin, Ink, .18f) : ImGui.IsItemHovered() ? Mix(skin, light ? Violet : White, .16f) : skin);
        using var font = StrongFont();
        var text1 = label.Split("##")[0];
        var line = ImGui.GetTextLineHeight();
        var iconWidth = icon == null && pic == null ? 0 : line * 1.45f;
        var textSize = ImGui.CalcTextSize(text1);
        var start = new Vector2(MathF.Round((min.X + max.X - textSize.X - iconWidth) / 2), MathF.Round((min.Y + max.Y - textSize.Y) / 2));
        if (pic is { } p)
            Art.DrawCentered(list, p, start + new Vector2(line * .5f, textSize.Y / 2), line * 1.3f);
        else if (icon is { } i)
            Icon(i, start + new Vector2(line * .5f, textSize.Y / 2), text);
        list.AddText(start + new Vector2(iconWidth, 0), ImGui.GetColorU32(text), text1);
        return clicked;
    }

    public static Skin Mix(Skin skin, Vector4 with, float part) => skin with { Top = Vector4.Lerp(skin.Top, with, part), Bottom = Vector4.Lerp(skin.Bottom, with, part) };

    /// <summary>Width a button needs for its text.</summary>
    public static float WidthOf(string label, bool icon = false)
    {
        using var font = StrongFont();
        return MathF.Ceiling(ImGui.CalcTextSize(label.Split("##")[0]).X + (32 * Scale) + (icon ? ImGui.GetTextLineHeight() * 1.45f : 0));
    }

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
        Plate(ImGui.GetWindowDrawList(), at, at + new Vector2(size), new Skin(Vector4.Lerp(color, White, .18f), color, Vector4.Lerp(color, White, .45f), 9));
        Icon(icon, at + new Vector2(size / 2), White);
        ImGui.Dummy(new Vector2(size));
        ImGui.SameLine();
    }

    public static void Bar(float part, float height)
    {
        var size = new Vector2(ImGui.GetContentRegionAvail().X, height * Scale);
        var at = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var ink = new Vector2(Pixels(2));
        list.AddRectFilled(at, at + size, ImGui.GetColorU32(Ink), size.Y / 2);
        list.AddRectFilled(at + ink, at + size - ink, ImGui.GetColorU32(TitleBar), (size.Y / 2) - ink.X);
        if (part > 0)
            Fill(list, at + ink, at + new Vector2(Math.Max(size.Y, size.X * Math.Min(1, part)), size.Y) - ink, Rgb(0xff8a78), Red, (size.Y / 2) - ink.X);
        ImGui.Dummy(size);
    }

    public static void Tooltip(string text)
    {
        if (text.Length == 0 || !ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            return;
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Size(12, 10));
        using var light = ImRaii.PushColor(ImGuiCol.Text, Text); // the box under the mouse may have dark text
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

    public static Vector4 Rgb(uint c) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, 1);

    private sealed class Nothing : IDisposable
    {
        public static readonly Nothing Instance = new();

        public void Dispose()
        {
        }
    }
}
