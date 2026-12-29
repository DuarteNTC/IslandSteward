using System;
using System.Linq;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;

namespace IslandSteward.Windows;

/// <summary>The fonts of the window: Alegreya and Alegreya Sans, made smaller by tools/make_art.py. Their licences are in images/fonts.</summary>
public sealed class WindowFonts : IDisposable
{
    // Latin letters and the few signs around them. Everything else comes from Dalamud's own font.
    private static readonly ushort[] Letters = [0x20, 0x7e, 0xa0, 0x17f, 0x2013, 0x2026, 0];

    private readonly IFontHandle[] handles;

    public WindowFonts(IUiBuilder ui)
    {
        this.handles =
        [
            Font("title.ttf", Ui.TitleSize), Font("title.ttf", Ui.SectionSize), Font("strong.ttf", Ui.HeadingSize), Font("strong.ttf", Ui.TextSize), Font("text.ttf", Ui.TextSize),
        ];
        (Ui.TitleFont, Ui.SectionFont, Ui.HeadingFont, Ui.StrongFont, Ui.TextFont) = (this.handles[0].Push, this.handles[1].Push, this.handles[2].Push, this.handles[3].Push, this.handles[4].Push);
        Ui.IconFont = ui.IconFontHandle.Push;

        // Players who chose a larger font in Dalamud get a larger one here too.
        IFontHandle Font(string file, float size) => ui.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk =>
        {
            var pixels = size * Math.Clamp(UiBuilder.DefaultFontSizePx / 16, .75f, 1.5f);
            var font = tk.AddFontFromStream(typeof(WindowFonts).Assembly.GetManifestResourceStream(file)!, new SafeFontConfig { SizePx = pixels, GlyphRanges = Letters }, false, file);
            tk.AttachExtraGlyphsForDalamudLanguage(new SafeFontConfig { SizePx = pixels, MergeFont = font });
            tk.Font = font;
        }));
    }

    public void Dispose()
    {
        foreach (var handle in this.handles)
            handle.Dispose();
    }
}
