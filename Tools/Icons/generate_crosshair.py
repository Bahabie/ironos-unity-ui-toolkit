#!/usr/bin/env python3
"""
generate_crosshair.py
Generates a high-resolution 256x256 circular anti-aliased micro-dot sprite
for the first-person HUD crosshair in Iron Legacy.
"""

import os
import math
from PIL import Image

def generate_crosshair(
    output_path="Assets/Scripts/UI/IronOS/Icons/Crosshair_Circle_AA.png",
    size=256,
    center_x=128.0,
    center_y=128.0,
    radius=100.0,
    feather=3.5
):
    """
    Renders an optically smooth, anti-aliased circular sprite.
    - Canvas: 256x256, 32-bit RGBA
    - Center: (128, 128)
    - Radius: 100
    - Edge transition: 3.5px smoothstep band (3-4 pixel falloff)
    - Fill: #FFFFFF
    """
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    pixels = img.load()
    
    inner_radius = radius - feather
    
    for y in range(size):
        for x in range(size):
            dx = x - center_x
            dy = y - center_y
            dist = math.sqrt(dx * dx + dy * dy)
            
            if dist <= inner_radius:
                alpha = 255
            elif dist >= radius:
                alpha = 0
            else:
                t = (radius - dist) / feather
                # Cubic Hermite smoothstep for optical anti-aliasing
                alpha = int(round(t * t * (3.0 - 2.0 * t) * 255.0))
            
            pixels[x, y] = (255, 255, 255, alpha)
            
    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    img.save(output_path, "PNG")
    print(f"Generated {output_path} (size={size}x{size}, center=({center_x}, {center_y}), radius={radius}, feather={feather})")

if __name__ == "__main__":
    base_dir = os.path.dirname(os.path.abspath(__file__))
    target = os.path.join(base_dir, "Crosshair_Circle_AA.png")
    generate_crosshair(target)
