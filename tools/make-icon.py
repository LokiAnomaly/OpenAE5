#!/usr/bin/env python3
# OpenAE5 - open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus.
# Copyright (C) 2026 OpenAE5 contributors
# SPDX-License-Identifier: GPL-3.0-or-later
#
# Regenerates assets/OpenAE5.ico and assets/icon-256.png (needs Pillow: pip install pillow).
# The icon is an original design (equalizer sliders), not a Creative logo.
#
#   python tools/make-icon.py

import os
from PIL import Image, ImageDraw

SS = 1024  # drawing resolution; every size is downsampled from this

def gradient(size, top, bottom):
    """Vertical gradient image (RGB)."""
    g = Image.linear_gradient("L").resize((size, size))
    return Image.composite(Image.new("RGB", (size, size), bottom), Image.new("RGB", (size, size), top), g)

def rounded_mask(size, radius):
    m = Image.new("L", (size, size), 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, size - 1, size - 1), radius=radius, fill=255)
    return m

def render(px):
    """Draw the icon for a target size of px pixels and return it as an RGBA image at SS x SS."""
    img = Image.new("RGBA", (SS, SS), (0, 0, 0, 0))
    bg = gradient(SS, (34, 44, 66), (14, 19, 30))
    img.paste(bg, (0, 0), rounded_mask(SS, int(SS * 0.22)))
    d = ImageDraw.Draw(img)

    small = px <= 24
    if small:
        heights = [0.50, 0.85, 0.65]          # 3 fat bars survive 16 px
        n, margin, gap = 3, 0.17, 0.07
    else:
        heights = [0.50, 0.78, 0.42, 0.88, 0.62]
        n, margin, gap = 5, 0.16, 0.05
    inner = SS * (1 - 2 * margin)
    bar_w = (inner - gap * SS * (n - 1)) / n
    top_y, bottom_y = SS * 0.17, SS * 0.83
    accent = gradient(SS, (64, 224, 208), (59, 130, 246))   # teal -> blue, same for all bars

    layer = Image.new("RGBA", (SS, SS), (0, 0, 0, 0))
    ld = ImageDraw.Draw(layer)
    knobs = []
    for i in range(n):
        x0 = SS * margin + i * (bar_w + gap * SS)
        x1 = x0 + bar_w
        h = (bottom_y - top_y) * heights[i]
        y0 = bottom_y - h
        if not small:
            # faint full-height track behind the bar
            tw = bar_w * 0.22
            cx = (x0 + x1) / 2
            ld.rounded_rectangle((cx - tw / 2, top_y, cx + tw / 2, bottom_y), radius=tw / 2, fill=(255, 255, 255, 40))
            bw = bar_w * 0.46                                # slimmer bar with a round knob on top
            bx0, bx1 = cx - bw / 2, cx + bw / 2
            ld.rounded_rectangle((bx0, y0, bx1, bottom_y), radius=bw / 2, fill=(255, 255, 255, 255))
            knobs.append((cx, y0, bar_w * 0.40))
        else:
            ld.rounded_rectangle((x0, y0, x1, bottom_y), radius=bar_w * 0.28, fill=(255, 255, 255, 255))
    # bars use the accent gradient through the layer's alpha
    colored = Image.new("RGBA", (SS, SS), (0, 0, 0, 0))
    colored.paste(accent, (0, 0), layer.split()[3])
    img = Image.alpha_composite(img, colored)
    # faint tracks are drawn white-ish translucent: re-add them (they were tinted above) and the knobs on top
    d = ImageDraw.Draw(img)
    for cx, cy, r in knobs:
        d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=(245, 248, 252, 255))
        ri = r * 0.45
        d.ellipse((cx - ri, cy - ri, cx + ri, cy + ri), fill=(40, 52, 80, 255))
    return img

def main():
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.join(here, "..", "assets")
    os.makedirs(out, exist_ok=True)
    sizes = [16, 24, 32, 48, 64, 128, 256]
    frames = []
    for s in sizes:
        frames.append(render(s).resize((s, s), Image.LANCZOS))
    ico = os.path.join(out, "OpenAE5.ico")
    frames[-1].save(ico, format="ICO", sizes=[(s, s) for s in sizes], append_images=frames[:-1])
    frames[-1].save(os.path.join(out, "icon-256.png"))
    print("wrote", ico)

if __name__ == "__main__":
    main()
