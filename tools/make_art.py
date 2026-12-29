"""Builds the pictures and fonts of the window from design/v2: images/art.png, art.json, icon.png and images/fonts.
Needs Pillow and fontTools. Run it from the repository's folder: python tools/make_art.py

ImGui makes no smaller versions of a picture by itself, and shrinks badly. So every picture is in the atlas in several sizes."""
import json
from pathlib import Path
from PIL import Image

SRC, OUT = Path("design/v2"), Path("images")
INK = (33, 16, 8)
SIZES = {"icon": [28, 36, 48, 64, 96], "logo": [40, 56, 80, 120, 160], "face": [44, 66, 92, 132], "raccoon": [240, 330, 490], "loop": [26, 38, 52]}
WIDTH, GAP, SKY = 1024, 2, 1024
PANEL_TOP = 410  # where the panel's edge is in the raccoon's picture, whose lower part it hides


def load(path):
    return Image.open(SRC / path).convert("RGBA")


def shrink(im, width):
    im = im.resize((width, round(im.height * width / im.width)), Image.LANCZOS)
    # What is fully clear still counts when ImGui mixes neighbouring pixels, so it gets the colour of the outline.
    back = Image.new("RGBA", im.size, INK + (0,))
    back.paste(im, mask=im.getchannel("A").point(lambda a: 255 if a else 0))
    return back


def pictures():
    for f in sorted((SRC / "icons").glob("*.png")):
        yield f.stem, load(f"icons/{f.name}"), SIZES["icon"]
    yield "loop", load("up/loop.png"), SIZES["loop"]
    yield "logo", load("icon_full.png"), SIZES["logo"]
    yield "face", load("up/face.png"), SIZES["face"]
    head, paws = load("up/deskhead.png"), load("up/deskpaws.png")
    height = paws.getbbox()[3] + 2
    yield "raccoon", head.crop((0, 0, head.width, height)), SIZES["raccoon"]
    top = paws.getbbox()[1] - 2
    yield "paws", paws.crop((0, top, paws.width, height)), SIZES["raccoon"]
    places.update(panelTop=PANEL_TOP / head.width, pawsTop=top / head.width)


def fonts():
    from fontTools import subset
    from fontTools.ttLib import TTFont
    from fontTools.varLib import instancer
    (OUT / "fonts").mkdir(exist_ok=True)
    keep = [*range(0x20, 0x7F), *range(0xA0, 0x180), 0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2026, 0x20AC]
    for name, file, weight in (("title", "alegreya_Alegreya_wght.ttf", 800), ("text", "alegreyasans_AlegreyaSans-Medium.ttf", None), ("strong", "alegreyasans_AlegreyaSans-Bold.ttf", None)):
        font = TTFont(SRC / "fonts" / file)
        if weight:
            font = instancer.instantiateVariableFont(font, {"wght": weight})
        # The fonts have old-style digits by default, which jump up and down. ImGui knows no font features, so the even ones take their place.
        lining = next(r.Feature.LookupListIndex for r in font["GSUB"].table.FeatureList.FeatureRecord if r.FeatureTag == "lnum")
        swap = {}
        for i in lining:
            for table in font["GSUB"].table.LookupList.Lookup[i].SubTable:
                swap.update(getattr(table, "ExtSubTable", table).mapping)
        for table in font["cmap"].tables:
            for code in range(0x30, 0x3A):
                if code in table.cmap:
                    table.cmap[code] = swap.get(table.cmap[code], table.cmap[code])
        if weight:
            up, down = round(font["head"].unitsPerEm * 0.83), round(font["head"].unitsPerEm * 0.25)  # ImGui takes the height of a line from these
            font["hhea"].ascent, font["hhea"].descent, font["hhea"].lineGap = up, -down, 0
            font["OS/2"].sTypoAscender, font["OS/2"].sTypoDescender, font["OS/2"].sTypoLineGap = up, -down, 0
            font["OS/2"].usWinAscent, font["OS/2"].usWinDescent = up, down
        options = subset.Options(layout_features=["kern"], hinting=False, name_IDs=[0, 1, 2, 3, 4, 5, 6, 13, 14], legacy_kern=True)
        cut = subset.Subsetter(options)
        cut.populate(unicodes=keep)
        cut.subset(font)
        font.save(OUT / "fonts" / f"{name}.ttf")
        print(name, (OUT / "fonts" / f"{name}.ttf").stat().st_size)
    for name in ("alegreya", "alegreyasans"):
        (OUT / "fonts" / f"{name}-OFL.txt").write_text((SRC / "fonts" / f"{name}_OFL.txt").read_text(encoding="utf-8"), encoding="utf-8")


places = {}
parts = [(name, shrink(im, w)) for name, im, sizes in pictures() for w in sizes if w <= im.width]
sky = Image.open(SRC / "sky/plum.jpg").convert("RGBA")
parts.append(("sky", sky.resize((SKY - 2 * GAP, round(sky.height * (SKY - 2 * GAP) / sky.width)), Image.LANCZOS)))
spots, x, y, row = {}, GAP, GAP, 0
for name, im in sorted(parts, key=lambda p: (-p[1].height, p[0])):
    if x + im.width + GAP > WIDTH:
        x, y, row = GAP, y + row + GAP, 0
    spots.setdefault(name, []).append((im, x, y))
    x, row = x + im.width + GAP, max(row, im.height)
atlas = Image.new("RGBA", (WIDTH, y + row + GAP), INK + (0,))
for some in spots.values():
    for im, px, py in some:
        atlas.paste(im, (px, py))
atlas.save(OUT / "art.png", optimize=True)
rects = {name: sorted([px, py, im.width, im.height] for im, px, py in some) for name, some in sorted(spots.items())}
json.dump({"size": atlas.size, **places, "pictures": {n: sorted(r, key=lambda q: q[2]) for n, r in rects.items()}}, open(OUT / "art.json", "w"), separators=(",", ":"))
load("icon_full.png").resize((512, 512), Image.LANCZOS).save(OUT / "icon.png", optimize=True)
print(atlas.size, (OUT / "art.png").stat().st_size, places)
fonts()
