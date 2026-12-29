using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;

namespace IslandSteward.Windows;

public enum Pic { Today, Workshop, List, Island, Pasture, Farm, Goals, Quests, History, Settings, Crops, Granary, Cowries, Loop, Logo, Face, Raccoon, Paws, Sky }

/// <summary>The painted pictures of the window. All are in one texture, each in several sizes. tools/make_art.py builds it.</summary>
public static class Art
{
    private sealed record Map(int[] Size, float PanelTop, float PawsTop, Dictionary<string, int[][]> Pictures);

    private static readonly Map All = Load();
    private static readonly int[][][] Rects = [.. Enum.GetNames<Pic>().Select(n => All.Pictures[n.ToLowerInvariant()])];

    /// <summary>The texture with all pictures, or null while it loads.</summary>
    public static Func<ImTextureID?> Texture { get; set; } = () => null;

    /// <summary>Where the edge is that the raccoon leans on, from the top of its picture, as a part of the picture's width.</summary>
    public static float PanelTop => All.PanelTop;

    /// <summary>Where the picture of the paws begins, measured the same way.</summary>
    public static float PawsTop => All.PawsTop;

    public static float HeightOf(Pic pic, float width) => MathF.Round(width * Rects[(int)pic][^1][3] / Rects[(int)pic][^1][2]);

    public static void Draw(ImDrawListPtr list, Pic pic, Vector2 at, float width)
    {
        if (Texture() is not { } texture)
            return;

        // The next larger size, because ImGui makes a picture smaller better than larger. Whole pixels keep it sharp.
        var r = Rects[(int)pic].FirstOrDefault(s => s[2] >= width - 1) ?? Rects[(int)pic][^1];
        at = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));
        list.AddImage(texture, at, at + new Vector2(MathF.Round(width), HeightOf(pic, width)), Uv(r[0], r[1]), Uv(r[0] + r[2], r[1] + r[3]), ImGui.GetColorU32(Vector4.One));
    }

    public static void DrawCentered(ImDrawListPtr list, Pic pic, Vector2 center, float width) =>
        Draw(list, pic, center - (new Vector2(width, HeightOf(pic, width)) / 2), width);

    /// <summary>Fills a rectangle with the sky and cuts off what does not fit.</summary>
    public static void DrawSky(ImDrawListPtr list, Vector2 min, Vector2 max)
    {
        if (Texture() is not { } texture)
            return;
        var r = Rects[(int)Pic.Sky][0];
        var size = max - min;
        var part = size / Math.Max(size.X / r[2], size.Y / r[3]); // what is seen of it: all of one side, less of the other
        var left = (r[2] - part.X) / 2;
        list.AddImage(texture, min, max, Uv(r[0] + left, r[1]), Uv(r[0] + left + part.X, r[1] + part.Y), ImGui.GetColorU32(Vector4.One));
    }

    /// <summary>A picture as an item in the text flow. The next item goes to its right.</summary>
    public static void Item(Pic pic, float width)
    {
        Draw(ImGui.GetWindowDrawList(), pic, ImGui.GetCursorScreenPos(), width);
        ImGui.Dummy(new Vector2(width, HeightOf(pic, width)));
        ImGui.SameLine();
    }

    private static Vector2 Uv(float x, float y) => new(x / All.Size[0], y / All.Size[1]);

    private static Map Load()
    {
        using var stream = typeof(Art).Assembly.GetManifestResourceStream("art.json") ?? throw new InvalidOperationException("art.json is missing");
        return JsonSerializer.Deserialize<Map>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }
}
