"""Draws the app and tray icons (needs Pillow). Run: python make_icons.py <assets-dir>"""
import sys
from PIL import Image, ImageDraw

OUT = sys.argv[1]
PADS = [
    "#00E05A", "#FF5400", "#2A2A2E", "#3D7BFF",
    "#FF5400", "#00E05A", "#00E05A", "#2A2A2E",
    "#2A2A2E", "#FF2D55", "#FF5400", "#00E05A",
    "#3D7BFF", "#2A2A2E", "#00E05A", "#FF5400",
]

def icon(size, dot=None):
    s = 4  # supersample
    W = size * s
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    r = int(W * 0.2)
    d.rounded_rectangle([0, 0, W - 1, W - 1], r, fill="#141416")
    margin, gap = W * 0.16, W * 0.04
    cell = (W - 2 * margin - 3 * gap) / 4
    for i, c in enumerate(PADS):
        x = margin + (i % 4) * (cell + gap)
        y = margin + (i // 4) * (cell + gap)
        d.rounded_rectangle([x, y, x + cell, y + cell], int(cell * 0.18), fill=c)
    if dot:
        R = W * 0.22
        d.ellipse([W - 2 * R - 2, W - 2 * R - 2, W - 2, W - 2], fill=dot, outline="#141416", width=int(W * 0.04))
    return img.resize((size, size), Image.LANCZOS)

big = icon(1024)
big.save(f"{OUT}/app.png")
icon(256).save(f"{OUT}/app.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
big.save(f"{OUT}/app.icns")
for name, color in [("ok", "#22C55E"), ("warn", "#F59E0B"), ("off", "#EF4444")]:
    icon(64, color).save(f"{OUT}/tray-{name}.png")
