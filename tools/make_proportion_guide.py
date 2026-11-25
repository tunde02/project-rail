"""Generate a clean proportion & layout guide image for full-body sprite sheets.

Creates a 1376x768 guide image with NO text and NO character drawings:
- Continuous horizontal ground line near the bottom
- 2 scientist slots (left half): 7 intervals of 1H (head height) + top 1H head box
- 2 clockwork girl slots (right half): crown height line (~4.7H from floor) + 0.95H head box

Usage:
    python tools/make_proportion_guide.py [output_path]
"""

from __future__ import annotations

import math
import sys
from pathlib import Path
from PIL import Image, ImageDraw


def draw_dashed_hline(
    draw: ImageDraw.ImageDraw,
    x0: int,
    x1: int,
    y: int,
    color: tuple[int, int, int],
    dash: int = 8,
    gap: int = 8,
    width: int = 1,
) -> None:
    x = x0
    while x < x1:
        draw.line([(x, y), (min(x + dash, x1), y)], fill=color, width=width)
        x += dash + gap


def make_twilight_background(width: int, height: int) -> Image.Image:
    """Create a dark twilight navy-to-deep-purple background (#16182C to #241D35)."""
    img = Image.new("RGB", (width, height))
    px = img.load()
    cx, cy = width * 0.5, height * 0.48
    max_d = math.hypot(cx, cy)
    for y in range(height):
        ty = y / max(1, height - 1)
        # Subtle vertical blend #16182C -> #241D35
        base_r = 22 + 14 * ty
        base_g = 24 + 5 * ty
        base_b = 44 + 9 * ty
        for x in range(width):
            d = math.hypot(x - cx, y - cy) / max_d
            vig = max(0.0, 1.0 - d * d) * 10.0
            r = max(0, min(255, int(base_r + vig * 0.9)))
            g = max(0, min(255, int(base_g + vig * 0.45)))
            b = max(0, min(255, int(base_b + vig * 0.65)))
            px[x, y] = (r, g, b)
    return img


def generate_guide(
    output_path: Path,
    width: int = 1376,
    height: int = 768,
    head_h: int = 96,
    sci_heads: float = 7.0,
    girl_height_heads: float = 4.7,
    girl_head_ratio: float = 0.95,
) -> dict[str, float]:
    img = make_twilight_background(width, height)
    draw = ImageDraw.Draw(img)

    ground_y = height - 38  # 730
    sci_top_y = int(round(ground_y - sci_heads * head_h))  # 58
    girl_crown_y = int(round(ground_y - girl_height_heads * head_h))  # 279
    girl_head_h = int(round(head_h * girl_head_ratio))  # 91

    # Slot centers matching a clean 4-character horizontal row
    sci_centers = [206, 520]
    girl_centers = [864, 1170]
    sci_slot_half_w = 104
    girl_slot_half_w = 94

    sci_head_w = int(round(head_h * 0.90))  # 86
    girl_head_w = int(round(girl_head_h * 0.90))  # 82

    col_ground = (190, 165, 145)
    col_sci_grid = (110, 175, 225)
    col_sci_head = (150, 215, 255)
    col_girl_line = (240, 195, 105)
    col_girl_head = (255, 215, 130)
    col_chest_ref = (145, 125, 95)

    # Continuous horizontal ground line
    draw.line([(48, ground_y), (width - 48, ground_y)], fill=col_ground, width=2)

    # Subtle horizontal chest-height alignment reference across the whole width
    draw_dashed_hline(draw, 80, width - 80, girl_crown_y, col_chest_ref, dash=6, gap=10, width=1)

    # Scientist slots: 7 horizontal intervals of 1H + 1H head box at top
    for cx in sci_centers:
        x0, x1 = cx - sci_slot_half_w, cx + sci_slot_half_w
        # Faint vertical center axis
        for y in range(sci_top_y, ground_y, 14):
            draw.line([(cx, y), (cx, min(y + 5, ground_y))], fill=(62, 74, 104), width=1)
        # 7 intervals (8 horizontal ticks from ground_y up to sci_top_y)
        for i in range(1, int(sci_heads) + 1):
            y = int(round(ground_y - i * head_h))
            w_line = 2 if i == int(sci_heads) else 1
            draw.line([(x0, y), (x1, y)], fill=col_sci_grid, width=w_line)
        # Top 1H head box
        hx0 = cx - sci_head_w // 2
        hx1 = hx0 + sci_head_w
        draw.rectangle([hx0, sci_top_y, hx1, sci_top_y + head_h], outline=col_sci_head, width=2)

    # Girl slots: crown height line (~4.7H from floor) + 0.95H head box
    for cx in girl_centers:
        x0, x1 = cx - girl_slot_half_w, cx + girl_slot_half_w
        # Faint vertical center axis from crown to floor
        for y in range(girl_crown_y, ground_y, 14):
            draw.line([(cx, y), (cx, min(y + 5, ground_y))], fill=(88, 76, 68), width=1)
        # Crown height line (excluding ahoge)
        draw.line([(x0, girl_crown_y), (x1, girl_crown_y)], fill=col_girl_line, width=2)
        # 0.95H head box right below crown height line
        hx0 = cx - girl_head_w // 2
        hx1 = hx0 + girl_head_w
        draw.rectangle(
            [hx0, girl_crown_y, hx1, girl_crown_y + girl_head_h],
            outline=col_girl_head,
            width=2,
        )

    output_path.parent.mkdir(parents=True, exist_ok=True)
    img.save(output_path)

    return {
        "width": width,
        "height": height,
        "ground_y": ground_y,
        "head_h": head_h,
        "sci_total_h": sci_heads * head_h,
        "girl_crown_h": girl_height_heads * head_h,
        "girl_head_h": girl_head_h,
        "girl_to_sci_height_ratio": (girl_height_heads * head_h) / (sci_heads * head_h),
        "girl_to_sci_head_ratio": girl_head_h / head_h,
        "girl_own_heads": (girl_height_heads * head_h) / girl_head_h,
    }


def main() -> None:
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("docs/moodboard/refs/v3i_proportion_guide.png")
    stats = generate_guide(out)
    print(f"Saved guide: {out}")
    for k, v in stats.items():
        if isinstance(v, float):
            print(f"  {k}: {v:.4f}")
        else:
            print(f"  {k}: {v}")


if __name__ == "__main__":
    main()
