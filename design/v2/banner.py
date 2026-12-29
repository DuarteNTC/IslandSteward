"""Makes docs/images/banner.png out of the logo, the sky and the picture of the Today page. Run it from the repository root."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

SRC, OUT, S = Path("design/v2"), Path("docs/images"), 2
W, H = 1280 * S, 640 * S


def font(name, size, weight=None):
    f = ImageFont.truetype(str(SRC / "fonts" / name), size * S)
    if weight:
        f.set_variation_by_axes([weight])
    return f


sky = Image.open(SRC / "sky/plum.jpg").convert("RGB")
k = max(W / sky.width, H / sky.height)
sky = sky.resize((round(sky.width * k), round(sky.height * k)), Image.LANCZOS).crop((0, 0, W, H))
back = np.array([0x2A, 0x19, 0x45])
fade = np.clip((np.arange(H) / H - .35) / .5, 0, 1)[:, None, None] * .85 + .1
im = Image.fromarray((np.asarray(sky) * (1 - fade) + back * fade).astype(np.uint8)).convert("RGBA")

page = Image.open(OUT / "today.png").convert("RGBA").crop((0, 0, 1500, 1040))
page = page.resize((round(page.width * .56 * S), round(page.height * .56 * S)), Image.LANCZOS)
mask = Image.new("L", page.size)
ImageDraw.Draw(mask).rounded_rectangle((0, 0, page.width - 1, page.height - 1), 12 * S, fill=255)
at = (548 * S, 40 * S)
shadow = Image.new("RGBA", im.size)
shadow.paste((8, 3, 18, 200), (at[0], at[1] + 8 * S), mask)
im.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(18 * S)))
layer = Image.new("RGBA", im.size)
layer.paste(page, at, mask)
im.alpha_composite(layer)

logo = Image.open(SRC / "icon_full.png").convert("RGBA")
logo.thumbnail((250 * S, 250 * S), Image.LANCZOS)
im.alpha_composite(logo, (56 * S, 48 * S))
d = ImageDraw.Draw(im)
d.text((64 * S, 312 * S), "Island Steward", font=font("alegreya_Alegreya_wght.ttf", 66, 800), fill="#fff6ee")
d.multiline_text((66 * S, 404 * S), "Your Island Sanctuary, planned\nand looked after. A Dalamud\nplugin for FINAL FANTASY XIV.", font=font("alegreyasans_AlegreyaSans-Medium.ttf", 30), fill="#e4d6f4", spacing=8 * S)
im.convert("RGB").resize((1280, 640), Image.LANCZOS).save(OUT / "banner.png", optimize=True)
