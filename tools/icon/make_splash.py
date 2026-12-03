"""Draws the installer splash (build/splash.png) that vpk pack shows while Setup runs.

Run: python tools/icon/make_splash.py   (needs Pillow and the Segoe UI fonts of Windows)

Same green gradient and ring as the app icon, with the app name and tagline next to the ring.
"""

import os
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

from make_icon import BOTTOM, OFF_ALPHA, SUPER, TOP, draw_ring

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "build" / "splash.png"
FONTS = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts"

WIDTH, HEIGHT = 600, 360
SCALE = 2  # drawn at twice the size, then scaled down for smooth edges
RING = 160  # ring tile size in px, including the empty edge that is cropped off
NAME = "Under My Desk"
TAGLINE = "A tracker for your walking pad"


def gradient(w: int, h: int) -> Image.Image:
    img = Image.new("RGBA", (w, h))
    px = img.load()
    for y in range(h):
        t = y / (h - 1)
        c = tuple(round(TOP[i] + (BOTTOM[i] - TOP[i]) * t) for i in range(3))
        for x in range(w):
            px[x, y] = (*c, 255)
    return img


def ring(size: int) -> Image.Image:
    # The icon's ring on a transparent tile, drawn the same way as the 128 px icon and up.
    s = size * SUPER
    off_layer = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    on_layer = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    draw_ring(ImageDraw.Draw(off_layer), ImageDraw.Draw(on_layer), size)
    off_layer.putalpha(off_layer.getchannel("A").point(lambda a: a * OFF_ALPHA // 255))
    off_layer.alpha_composite(on_layer)
    return off_layer.resize((size, size), Image.LANCZOS)


def main() -> None:
    w, h = WIDTH * SCALE, HEIGHT * SCALE
    img = gradient(w, h)

    tile = ring(RING * SCALE)
    tile = tile.crop(tile.getbbox())
    name_font = ImageFont.truetype(str(FONTS / "seguisb.ttf"), 44 * SCALE)
    tag_font = ImageFont.truetype(str(FONTS / "segoeui.ttf"), 19 * SCALE)
    gap = 28 * SCALE
    text_width = max(name_font.getlength(NAME), tag_font.getlength(TAGLINE))
    # Ring and text centred as one group, a little above the middle to stay clear of the progress bar.
    left = round((w - tile.width - gap - text_width) / 2)
    centre_y = h // 2 - 12 * SCALE
    img.alpha_composite(tile, (left, centre_y - tile.height // 2))

    # Text goes on its own layer: drawing a translucent colour straight onto the image would replace its alpha.
    text = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(text)
    text_left = left + tile.width + gap
    draw.text((text_left, centre_y - 6 * SCALE), NAME, font=name_font, fill=(255, 255, 255, 255), anchor="ls")
    draw.text((text_left + 2 * SCALE, centre_y + 30 * SCALE), TAGLINE, font=tag_font,
              fill=(255, 255, 255, 215), anchor="ls")
    img.alpha_composite(text)

    out = img.resize((WIDTH, HEIGHT), Image.LANCZOS).convert("RGB")
    OUT.parent.mkdir(parents=True, exist_ok=True)
    out.save(OUT, optimize=True)
    print(f"wrote {OUT}")


if __name__ == "__main__":
    main()
