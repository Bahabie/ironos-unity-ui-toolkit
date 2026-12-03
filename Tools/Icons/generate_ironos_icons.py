#!/usr/bin/env python3
"""
generate_ironos_icons.py
Iron Legacy: Industrial Rise — IronOS Desktop Launcher Icons Generator

Generates flat, static, minimalist, pure white (#FFFFFF) vector-style icons
for the IronOS desktop launcher:
- Icon_Supplies.png: A clean, minimalist outline of a shipping box / crate
- Icon_Management.png: A clean, minimalist outline of an industrial cog / gear
- Icon_Bank.png: A clean, minimalist outline of a circular currency badge with a bold '$' symbol

Specifications:
- Canvas: 256x256, 32-bit RGBA, transparent background
- Color: 100% Pure White (#FFFFFF), alpha varying only for anti-aliasing
- Stroke: 10-12px effective line width (supersampled at 4x for smooth AA)
- Style: Flat, static, modern OS desktop vector iconography (no pixel art, no gradients, no animation)
"""

import os
import math
from PIL import Image, ImageDraw, ImageFont


def draw_pill_line(draw, p1, p2, width, fill="#FFFFFF"):
    """Draws an anti-aliased line with rounded end caps."""
    draw.line([p1, p2], fill=fill, width=width)
    r = width / 2.0
    draw.ellipse([p1[0] - r, p1[1] - r, p1[0] + r, p1[1] + r], fill=fill)
    draw.ellipse([p2[0] - r, p2[1] - r, p2[0] + r, p2[1] + r], fill=fill)


def generate_supplies_icon(output_path, size=256):
    """
    Renders a minimalist, pure-white isometric shipping box / cargo crate outline.
    """
    S = 1024
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    w = 38  # ~9.5px when downscaled to 256

    top = (512, 160)
    top_r = (830, 344)
    bot_r = (830, 712)
    bot = (512, 896)
    bot_l = (194, 712)
    top_l = (194, 344)
    center = (512, 528)

    pts = [top, top_r, bot_r, bot, bot_l, top_l]

    # Outer hexagon contour
    for i in range(6):
        draw_pill_line(draw, pts[i], pts[(i + 1) % 6], w)

    # Interior crease seams (solid box: center to bottom, center to top-left, center to top-right)
    draw_pill_line(draw, center, bot, w)
    draw_pill_line(draw, center, top_l, w)
    draw_pill_line(draw, center, top_r, w)

    final_img = img.resize((size, size), Image.Resampling.LANCZOS)
    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    final_img.save(output_path, "PNG")
    print(f"Generated {output_path} (Pure White Minimalist Shipping Box)")


def generate_management_icon(output_path, size=256):
    """
    Renders a minimalist, pure-white 6-tooth industrial gear outline with center hub bore and 3 flush spokes.
    """
    S = 1024
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    w = 38  # ~9.5px when downscaled to 256
    cx, cy = 512, 512

    r_out = 380
    r_in = 270
    r_hub = 130
    teeth = 6

    gear_pts = []
    for i in range(teeth):
        a_center = i * (2 * math.pi / teeth)
        a1 = a_center - 0.24
        a2 = a_center - 0.14
        a3 = a_center + 0.14
        a4 = a_center + 0.24
        gear_pts.append((cx + r_in * math.cos(a1), cy + r_in * math.sin(a1)))
        gear_pts.append((cx + r_out * math.cos(a2), cy + r_out * math.sin(a2)))
        gear_pts.append((cx + r_out * math.cos(a3), cy + r_out * math.sin(a3)))
        gear_pts.append((cx + r_in * math.cos(a4), cy + r_in * math.sin(a4)))

    # Outer gear contour with rounded joints
    for i in range(len(gear_pts)):
        draw_pill_line(draw, gear_pts[i], gear_pts[(i + 1) % len(gear_pts)], w)

    # Inner circular hub bore
    draw.ellipse([cx - r_hub, cy - r_hub, cx + r_hub, cy + r_hub], outline="#FFFFFF", width=w)

    # 3 symmetric industrial spokes cleanly meeting the hub and inner rim
    for i in range(3):
        ang = i * (2 * math.pi / 3) - math.pi / 2
        p1 = (cx + (r_hub + 5) * math.cos(ang), cy + (r_hub + 5) * math.sin(ang))
        p2 = (cx + (r_in - 15) * math.cos(ang), cy + (r_in - 15) * math.sin(ang))
        draw_pill_line(draw, p1, p2, w)

    final_img = img.resize((size, size), Image.Resampling.LANCZOS)
    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    final_img.save(output_path, "PNG")
    print(f"Generated {output_path} (Pure White Minimalist Industrial Gear)")


def get_bold_font(size):
    """Finds an available bold sans-serif font across macOS, Linux, and Windows."""
    candidates = [
        "/System/Library/Fonts/Supplemental/Arial Bold.ttf",
        "/System/Library/Fonts/Helvetica.ttc",
        "/System/Library/Fonts/Supplemental/Arial.ttf",
        "/Library/Fonts/Arial Bold.ttf",
        "/Library/Fonts/Arial.ttf",
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/truetype/freefont/FreeSansBold.ttf",
        "C:\\Windows\\Fonts\\arialbd.ttf",
        "C:\\Windows\\Fonts\\arial.ttf",
        "Arial Bold",
        "Helvetica",
        "Arial",
    ]
    for fp in candidates:
        try:
            return ImageFont.truetype(fp, size)
        except Exception:
            continue
    return None


def generate_bank_icon(output_path, size=256):
    """
    Renders a minimalist, pure-white circular badge with a bold '$' currency symbol.
    """
    S = 1024
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    w = 38  # ~9.5px when downscaled to 256
    cx, cy = 512, 512

    # Outer circular token / coin frame
    r_frame = 380
    draw.ellipse([cx - r_frame, cy - r_frame, cx + r_frame, cy + r_frame], outline="#FFFFFF", width=w)

    # Render bold '$' glyph
    font = get_bold_font(560)
    if font:
        bbox = draw.textbbox((0, 0), "$", font=font)
        tx = cx - (bbox[0] + bbox[2]) / 2.0
        ty = cy - (bbox[1] + bbox[3]) / 2.0
        draw.text((tx, ty), "$", font=font, fill="#FFFFFF")
    else:
        # Vector geometric fallback for headless environments with no TTF fonts
        draw_pill_line(draw, (cx, 210), (cx, 814), w)
        pts = []
        for deg in range(10, 220, 4):
            rad = math.radians(deg)
            pts.append((cx + 126 * math.cos(rad), 415 - 105 * math.sin(rad)))
        for deg in range(30, 240, 4):
            rad = math.radians(deg)
            pts.append((cx + 126 * math.cos(math.pi + rad), 609 - 105 * math.sin(math.pi + rad)))
        for i in range(len(pts) - 1):
            draw_pill_line(draw, pts[i], pts[i + 1], w)

    final_img = img.resize((size, size), Image.Resampling.LANCZOS)
    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    final_img.save(output_path, "PNG")
    print(f"Generated {output_path} (Pure White Minimalist Currency Badge)")


def main():
    script_dir = os.path.dirname(os.path.abspath(__file__))
    target_dir = os.path.join(script_dir, "Assets", "Scripts", "UI", "IronOS", "Icons")
    if not os.path.isdir(target_dir):
        target_dir = script_dir

    supplies_path = os.path.join(target_dir, "Icon_Supplies.png")
    management_path = os.path.join(target_dir, "Icon_Management.png")
    bank_path = os.path.join(target_dir, "Icon_Bank.png")

    generate_supplies_icon(supplies_path, 256)
    generate_management_icon(management_path, 256)
    generate_bank_icon(bank_path, 256)
    print("All IronOS flat white minimalist icons successfully generated!")


if __name__ == "__main__":
    main()
