"""Draws the app icon (src/UnderMyDesk.App/Assets/UnderMyDesk.ico).

Run: python tools/icon/make_icon.py   (needs Pillow)

Every size is drawn on its own: slats only read from 48 px up, so smaller
sizes get a solid arc instead.
"""

import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "src" / "UnderMyDesk.App" / "Assets" / "UnderMyDesk.ico"

SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
SUPER = 8  # supersampling factor; Pillow draws without anti-aliasing

TOP = (46, 150, 108)
BOTTOM = (24, 104, 74)
FILL = 0.72  # share of the ring drawn as "done"
OFF_ALPHA = 90


def tile(size: int) -> Image.Image:
    s = size * SUPER
    gradient = Image.new("RGBA", (s, s))
    px = gradient.load()
    for y in range(s):
        t = y / (s - 1)
        c = tuple(round(TOP[i] + (BOTTOM[i] - TOP[i]) * t) for i in range(3))
        for x in range(s):
            px[x, y] = (*c, 255)
    # Small sizes use the full square so the tray icon stays legible.
    inset = 0 if size <= 24 else round(s * 0.04)
    radius = round(s * (0.22 if size > 24 else 0.18))
    mask = Image.new("L", (s, s), 0)
    ImageDraw.Draw(mask).rounded_rectangle((inset, inset, s - 1 - inset, s - 1 - inset), radius, fill=255)
    out = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    out.paste(gradient, (0, 0), mask)
    return out


def ring(img: Image.Image, size: int) -> None:
    # Unfilled and filled parts go on separate layers: drawing a translucent
    # colour straight onto an RGBA image replaces the alpha instead of blending.
    s = size * SUPER
    off_layer = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    on_layer = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    draw_ring(ImageDraw.Draw(off_layer), ImageDraw.Draw(on_layer), size)
    off_layer.putalpha(off_layer.getchannel("A").point(lambda a: a * OFF_ALPHA // 255))
    img.alpha_composite(off_layer)
    img.alpha_composite(on_layer)


def draw_ring(d_off: ImageDraw.ImageDraw, d_on: ImageDraw.ImageDraw, size: int) -> None:
    s = size * SUPER
    c = s / 2
    white = (255, 255, 255, 255)
    if size < 48:
        r = s * (0.33 if size <= 24 else 0.31)
        w = max(round(s * (0.13 if size <= 24 else 0.11)), SUPER)
        box = (c - r, c - r, c + r, c + r)
        start = -90
        end = start + 360 * FILL
        d_off.arc(box, end, start + 360, fill=white, width=w)
        d_on.arc(box, start, end, fill=white, width=w)
        # round caps on the done arc
        for a in (start, end):
            rad = math.radians(a)
            x = c + (r - w / 2) * math.cos(rad)
            y = c + (r - w / 2) * math.sin(rad)
            d_on.ellipse((x - w / 2, y - w / 2, x + w / 2, y + w / 2), fill=white)
        return
    big = size >= 128
    slats = 48 if big else 28
    r1, r2 = s * (0.25 if big else 0.22), s * 0.36
    w = s * (0.024 if big else 0.042)
    done = round(slats * FILL)
    for i in range(slats):
        a = math.radians(-90 + 360 * i / slats)
        x1, y1 = c + r1 * math.cos(a), c + r1 * math.sin(a)
        x2, y2 = c + r2 * math.cos(a), c + r2 * math.sin(a)
        d = d_on if i < done else d_off
        d.line((x1, y1, x2, y2), fill=white, width=round(w))
        for x, y in ((x1, y1), (x2, y2)):
            d.ellipse((x - w / 2, y - w / 2, x + w / 2, y + w / 2), fill=white)


def frame(size: int) -> Image.Image:
    img = tile(size)
    ring(img, size)
    return img.resize((size, size), Image.LANCZOS)


def main() -> None:
    frames = [frame(n) for n in SIZES]
    OUT.parent.mkdir(parents=True, exist_ok=True)
    largest = frames[-1]
    largest.save(OUT, format="ICO", sizes=[(n, n) for n in SIZES], append_images=frames[:-1])
    if len(sys.argv) > 1:
        preview = Image.new("RGBA", (sum(SIZES) + 10 * len(SIZES), 256), (240, 240, 240, 255))
        x = 0
        for img in frames:
            preview.paste(img, (x, 256 - img.height), img)
            x += img.width + 10
        preview.save(sys.argv[1])
    print(f"wrote {OUT}")


if __name__ == "__main__":
    main()
