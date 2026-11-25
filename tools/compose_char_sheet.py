"""Compose character sheet v3 from a split-layout base image into a 2-row sheet.

Layout:
- Top row: 2 square portraits (with borders) side by side, centered horizontally.
- Bottom row: 4 full-body standing sprites (scientist front, scientist side,
  girl front, girl side) aligned on one continuous horizontal ground line,
  preserving original relative scales (girl head below scientist shoulder).
- Background: freshly painted dark twilight navy-to-deep-purple gradient with
  subtle warm center vignette, matching the original sheet mood.
"""

from __future__ import annotations

import argparse
from collections import deque
import math
from pathlib import Path
from PIL import Image, ImageDraw


def make_twilight_background(width: int, height: int) -> Image.Image:
    """Create a dark twilight navy-to-deep-purple background with subtle warm vignette."""
    img = Image.new("RGB", (width, height))
    px = img.load()
    cx = width * 0.50
    cy = height * 0.56
    inv_rx = 1.0 / (width * 0.42)
    inv_ry = 1.0 / (height * 0.46)

    for y in range(height):
        ty = y / max(1, height - 1)
        # Top-to-bottom subtle navy (#16182C) to deep purple (#201A31)
        base_r = 22.0 + 6.0 * ty
        base_g = 23.0 - 2.0 * ty
        base_b = 44.0 + 1.0 * ty
        dy = (y - cy) * inv_ry
        dy2 = dy * dy
        for x in range(width):
            tx = abs((x / max(1, width - 1)) - 0.5) * 2.0
            dx = (x - cx) * inv_rx
            dist2 = dx * dx + dy2
            # Soft warm twilight glow near the center, cooler darker edges
            warm = math.exp(-dist2 * 1.45)
            edge = min(1.0, (tx * tx + (ty - 0.5) ** 2) * 0.55)
            r = base_r + 32.0 * warm - 4.0 * edge
            g = base_g + 13.0 * warm - 3.0 * edge
            b = base_b - 2.0 * warm - 5.0 * edge
            px[x, y] = (
                max(0, min(255, int(round(r)))),
                max(0, min(255, int(round(g)))),
                max(0, min(255, int(round(b)))),
            )
    return img


def _bg_estimate(
    px,
    x0: int,
    y0: int,
    x1: int,
    y1: int,
    *,
    bottom_sample_y: int | None = None,
):
    """Estimate smooth local background RGB inside [x0, x1) x [y0, y1) from pure-bg borders."""
    bw = x1 - x0
    bh = y1 - y0
    top = [px[x, y0] for x in range(x0, x1)]
    bot_y = bottom_sample_y if bottom_sample_y is not None else (y1 - 1)
    bot = [px[x, bot_y] for x in range(x0, x1)]
    left = [px[x0, y] for y in range(y0, y1)]
    right = [px[x1 - 1, y] for y in range(y0, y1)]

    def at(lx: int, ly: int) -> tuple[float, float, float]:
        u = lx / max(1, bw - 1)
        v = ly / max(1, bh - 1)
        lr_r = left[ly][0] * (1.0 - u) + right[ly][0] * u
        lr_g = left[ly][1] * (1.0 - u) + right[ly][1] * u
        lr_b = left[ly][2] * (1.0 - u) + right[ly][2] * u
        tb_r = top[lx][0] * (1.0 - v) + bot[lx][0] * v
        tb_g = top[lx][1] * (1.0 - v) + bot[lx][1] * v
        tb_b = top[lx][2] * (1.0 - v) + bot[lx][2] * v
        return (
            0.5 * (lr_r + tb_r),
            0.5 * (lr_g + tb_g),
            0.5 * (lr_b + tb_b),
        )

    return at


def _color_dist(c1: tuple[float, float, float], c2: tuple[float, float, float]) -> float:
    dr = c1[0] - c2[0]
    dg = c1[1] - c2[1]
    db = c1[2] - c2[2]
    return math.sqrt(dr * dr + dg * dg + db * db)


def extract_sprite_rgba(
    src: Image.Image,
    roi: tuple[int, int, int, int],
    *,
    bg_threshold: float = 28.0,
    outline_luma_max: float = 24.0,
    clear_enclosed_bg_holes: bool = False,
    bottom_sample_y: int | None = None,
) -> Image.Image:
    """Extract a foreground sprite with transparent background using border flood-fill."""
    x0, y0, x1, y1 = roi
    bw = x1 - x0
    bh = y1 - y0
    px = src.load()
    bg_at = _bg_estimate(px, x0, y0, x1, y1, bottom_sample_y=bottom_sample_y)

    is_bg = [[False] * bw for _ in range(bh)]
    dists = [[0.0] * bw for _ in range(bh)]
    lumas = [[0.0] * bw for _ in range(bh)]
    for ly in range(bh):
        sy = y0 + ly
        for lx in range(bw):
            r, g, b = px[x0 + lx, sy]
            dists[ly][lx] = _color_dist((r, g, b), bg_at(lx, ly))
            lumas[ly][lx] = 0.299 * r + 0.587 * g + 0.114 * b

    # Border BFS for exterior background
    q: deque[tuple[int, int]] = deque()
    for lx in range(bw):
        for ly in (0, bh - 1):
            if dists[ly][lx] <= bg_threshold + 12.0 and lumas[ly][lx] >= outline_luma_max * 0.55:
                if not is_bg[ly][lx]:
                    is_bg[ly][lx] = True
                    q.append((lx, ly))
    for ly in range(bh):
        for lx in (0, bw - 1):
            if dists[ly][lx] <= bg_threshold + 12.0 and lumas[ly][lx] >= outline_luma_max * 0.55:
                if not is_bg[ly][lx]:
                    is_bg[ly][lx] = True
                    q.append((lx, ly))

    while q:
        lx, ly = q.popleft()
        for nx, ny in ((lx - 1, ly), (lx + 1, ly), (lx, ly - 1), (lx, ly + 1)):
            if 0 <= nx < bw and 0 <= ny < bh and not is_bg[ny][nx]:
                if lumas[ny][nx] < outline_luma_max and dists[ny][nx] > 10.0:
                    continue
                if dists[ny][nx] <= bg_threshold:
                    is_bg[ny][nx] = True
                    q.append((nx, ny))

    # Clear small enclosed background holes (e.g. inside brass wind-up key loops)
    if clear_enclosed_bg_holes:
        visited = [[False] * bw for _ in range(bh)]
        for ly in range(1, bh - 1):
            for lx in range(1, bw - 1):
                if is_bg[ly][lx] or visited[ly][lx]:
                    continue
                if dists[ly][lx] <= 28.0 and lumas[ly][lx] >= outline_luma_max * 0.7:
                    comp: list[tuple[int, int]] = []
                    cq: deque[tuple[int, int]] = deque([(lx, ly)])
                    visited[ly][lx] = True
                    while cq:
                        cx, cy = cq.popleft()
                        comp.append((cx, cy))
                        for nx, ny in ((cx - 1, cy), (cx + 1, cy), (cx, cy - 1), (cx, cy + 1)):
                            if 0 <= nx < bw and 0 <= ny < bh and not is_bg[ny][nx] and not visited[ny][nx]:
                                if dists[ny][nx] <= 30.0 and lumas[ny][nx] >= outline_luma_max * 0.7:
                                    visited[ny][nx] = True
                                    cq.append((nx, ny))
                    if 10 <= len(comp) <= 1000:
                        xs = [p[0] for p in comp]
                        ys = [p[1] for p in comp]
                        brass_hits = 0
                        ring_count = 0
                        for ry in range(max(0, min(ys) - 6), min(bh, max(ys) + 7)):
                            for rx in range(max(0, min(xs) - 6), min(bw, max(xs) + 7)):
                                if is_bg[ry][rx] or visited[ry][rx]:
                                    continue
                                r, g, b = px[x0 + rx, y0 + ry]
                                ring_count += 1
                                if r > 80 and g > 48 and r > b + 20:
                                    brass_hits += 1
                        if ring_count > 0 and brass_hits / ring_count >= 0.16:
                            for cx, cy in comp:
                                is_bg[cy][cx] = True

    # Keep only meaningful foreground components (drop tiny isolated JPEG specks)
    fg_visited = [[False] * bw for _ in range(bh)]
    for ly in range(bh):
        for lx in range(bw):
            if is_bg[ly][lx] or fg_visited[ly][lx]:
                continue
            comp = []
            fq: deque[tuple[int, int]] = deque([(lx, ly)])
            fg_visited[ly][lx] = True
            while fq:
                cx, cy = fq.popleft()
                comp.append((cx, cy))
                for nx, ny in ((cx - 1, cy), (cx + 1, cy), (cx, cy - 1), (cx, cy + 1)):
                    if 0 <= nx < bw and 0 <= ny < bh and not is_bg[ny][nx] and not fg_visited[ny][nx]:
                        fg_visited[ny][nx] = True
                        fq.append((nx, ny))
            if len(comp) < 25:
                for cx, cy in comp:
                    is_bg[cy][cx] = True

    # Build RGBA with soft 1-pixel fringe attenuation for JPEG halo pixels adjacent to bg
    out = Image.new("RGBA", (bw, bh), (0, 0, 0, 0))
    opx = out.load()
    min_x, min_y, max_x, max_y = bw, bh, -1, -1
    for ly in range(bh):
        sy = y0 + ly
        for lx in range(bw):
            if is_bg[ly][lx]:
                continue
            r, g, b = px[x0 + lx, sy]
            adj_bg = False
            for nx, ny in ((lx - 1, ly), (lx + 1, ly), (lx, ly - 1), (lx, ly + 1)):
                if 0 <= nx < bw and 0 <= ny < bh and is_bg[ny][nx]:
                    adj_bg = True
                    break
            if adj_bg and dists[ly][lx] < bg_threshold * 1.45 and lumas[ly][lx] >= outline_luma_max:
                alpha = int(max(0, min(255, (dists[ly][lx] - bg_threshold * 0.75) / (bg_threshold * 0.70) * 255)))
            else:
                alpha = 255
            if alpha > 0:
                opx[lx, ly] = (r, g, b, alpha)
            if alpha >= 180:
                if lx < min_x:
                    min_x = lx
                if lx > max_x:
                    max_x = lx
                if ly < min_y:
                    min_y = ly
                if ly > max_y:
                    max_y = ly

    if max_x < min_x or max_y < min_y:
        return out
    return out.crop((min_x, min_y, max_x + 1, max_y + 1))


def find_portrait_boxes(src: Image.Image) -> tuple[tuple[int, int, int, int], tuple[int, int, int, int]]:
    """Detect the two framed square portraits in the lower-right quadrant of the base sheet."""
    w, h = src.size
    px = src.load()

    scan_x0 = int(w * 0.50)
    scan_y0 = int(h * 0.54)
    scan_x1 = w - 2
    scan_y1 = h - 2

    mid_y = int(h * 0.76)
    brass_xs = []
    for x in range(scan_x0, scan_x1):
        r, g, b = px[x, mid_y]
        if r >= 95 and g >= 75 and (r - b) >= 12:
            brass_xs.append(x)

    runs: list[tuple[int, int]] = []
    for x in brass_xs:
        if not runs or x > runs[-1][1] + 5:
            runs.append((x, x))
        else:
            runs[-1] = (runs[-1][0], x)

    if len(runs) >= 4:
        mid_x = int(w * 0.735)
        left_runs = [r for r in runs if r[1] < mid_x]
        right_runs = [r for r in runs if r[0] >= mid_x]
        lx0 = left_runs[0][0] - 2
        lx1 = left_runs[-1][1] + 3
        rx0 = right_runs[0][0] - 2
        rx1 = right_runs[-1][1] + 3
    else:
        lx0, lx1 = 710, 1000
        rx0, rx1 = 1023, 1313

    mid_lx = (lx0 + lx1) // 2
    brass_ys = []
    for y in range(scan_y0, scan_y1):
        r, g, b = px[mid_lx, y]
        if r >= 95 and g >= 75 and (r - b) >= 12:
            brass_ys.append(y)
    y_runs: list[tuple[int, int]] = []
    for y in brass_ys:
        if not y_runs or y > y_runs[-1][1] + 5:
            y_runs.append((y, y))
        else:
            y_runs[-1] = (y_runs[-1][0], y)

    if len(y_runs) >= 2:
        py0 = y_runs[0][0] - 2
        py1 = y_runs[-1][1] + 3
    else:
        py0, py1 = 439, 734

    return (lx0, py0, lx1, py1), (rx0, py0, rx1, py1)


def find_girl_ground_y(src: Image.Image) -> int:
    """Locate the dark horizontal ground line beneath the upper-right girl sprites."""
    w, h = src.size
    px = src.load()
    x0 = int(w * 0.56)
    x1 = int(w * 0.92)
    best_y = int(h * 0.525)
    best_dark = -1
    for y in range(int(h * 0.48), int(h * 0.56)):
        dark = 0
        for x in range(x0, x1):
            r, g, b = px[x, y]
            if r + g + b < 25:
                dark += 1
        if dark > best_dark:
            best_dark = dark
            best_y = y
    return best_y


def compose_sheet(input_path: Path, output_path: Path) -> tuple[int, int]:
    """Compose the 2-row character sheet and save it to output_path."""
    src = Image.open(input_path).convert("RGB")
    sw, sh = src.size

    # 1. Detect portrait boxes (including dark outer border)
    p_left_box, p_right_box = find_portrait_boxes(src)
    portrait_left = src.crop(p_left_box).convert("RGBA")
    portrait_right = src.crop(p_right_box).convert("RGBA")

    # 2. Extract 4 full-body sprites cleanly without ground line or background boxes
    girl_ground_y = find_girl_ground_y(src)
    girl_y1 = girl_ground_y - 1
    girl_bg_sample_y = min(sh - 1, girl_ground_y + 5)

    sci_front_roi = (int(sw * 0.02), int(sh * 0.03), int(sw * 0.27), int(sh * 0.985))
    sci_side_roi = (int(sw * 0.27), int(sh * 0.03), int(sw * 0.50), int(sh * 0.985))
    girl_front_roi = (int(sw * 0.53), int(sh * 0.04), int(sw * 0.745), girl_y1)
    girl_side_roi = (int(sw * 0.76), int(sh * 0.04), int(sw * 0.96), girl_y1)

    sci_front = extract_sprite_rgba(src, sci_front_roi, bg_threshold=28.0, clear_enclosed_bg_holes=False)
    sci_side = extract_sprite_rgba(src, sci_side_roi, bg_threshold=28.0, clear_enclosed_bg_holes=False)
    girl_front = extract_sprite_rgba(
        src,
        girl_front_roi,
        bg_threshold=28.0,
        clear_enclosed_bg_holes=True,
        bottom_sample_y=girl_bg_sample_y,
    )
    girl_side = extract_sprite_rgba(
        src,
        girl_side_roi,
        bg_threshold=28.0,
        clear_enclosed_bg_holes=True,
        bottom_sample_y=girl_bg_sample_y,
    )

    # 3. Choose 16:9 canvas preserving 1:1 original pixel fidelity (no blur/resampling)
    max_portrait_h = max(portrait_left.height, portrait_right.height)
    max_sprite_h = max(sci_front.height, sci_side.height, girl_front.height, girl_side.height)

    top_margin = 44
    mid_gap = 64
    bottom_margin = 52
    needed_h = top_margin + max_portrait_h + mid_gap + max_sprite_h + bottom_margin

    # Round up to a clean 16:9 resolution (multiples of 16x9)
    unit = math.ceil(needed_h / 9.0)
    # Prefer standard clean 16:9 size (e.g. 2048x1152) if close
    canvas_h = max(1152, unit * 9)
    canvas_w = (canvas_h * 16) // 9

    # Ensure horizontal fit with comfortable padding
    sprites = [sci_front, sci_side, girl_front, girl_side]
    min_needed_w = sum(s.width for s in sprites) + 420
    if canvas_w < min_needed_w:
        unit_w = math.ceil(min_needed_w / 16.0)
        canvas_w = unit_w * 16
        canvas_h = unit_w * 9

    # Verify portrait row vertical placement & ground line
    canvas = make_twilight_background(canvas_w, canvas_h)

    # Top row: 2 portraits centered horizontally
    portrait_gap = 56
    total_p_w = portrait_left.width + portrait_gap + portrait_right.width
    p_x0 = (canvas_w - total_p_w) // 2
    p_y = top_margin
    canvas.paste(portrait_left, (p_x0, p_y), portrait_left)
    canvas.paste(portrait_right, (p_x0 + portrait_left.width + portrait_gap, p_y), portrait_right)

    # Bottom row: 4 sprites standing on the exact same horizontal ground line
    ground_y = canvas_h - bottom_margin
    # Grouped spacing: pair scientist sprites, pair girl sprites, wider center gap
    pair_gap_sci = 120
    pair_gap_girl = 140
    center_gap = 210
    total_s_w = (
        sci_front.width
        + pair_gap_sci
        + sci_side.width
        + center_gap
        + girl_front.width
        + pair_gap_girl
        + girl_side.width
    )
    sx = (canvas_w - total_s_w) // 2

    # Draw thin ground line spanning slightly past the outer sprites (like v2 sheet)
    line_pad = 84
    line_x0 = max(40, sx - line_pad)
    line_x1 = min(canvas_w - 40, sx + total_s_w + line_pad)
    draw = ImageDraw.Draw(canvas)
    # Subtle dark shadow line + thin muted brass/taupe ground line
    draw.line([(line_x0, ground_y + 2), (line_x1, ground_y + 2)], fill=(12, 10, 18), width=2)
    draw.line([(line_x0, ground_y), (line_x1, ground_y)], fill=(126, 99, 86), width=2)

    # Paste each sprite so its bottom-most foot pixels touch ground_y
    x_positions = [
        sx,
        sx + sci_front.width + pair_gap_sci,
        sx + sci_front.width + pair_gap_sci + sci_side.width + center_gap,
        sx + sci_front.width + pair_gap_sci + sci_side.width + center_gap + girl_front.width + pair_gap_girl,
    ]
    for sprite, x_pos in zip(sprites, x_positions):
        y_pos = ground_y - sprite.height + 1
        canvas.paste(sprite, (x_pos, y_pos), sprite)

    output_path.parent.mkdir(parents=True, exist_ok=True)
    save_kwargs = {"quality": 95, "subsampling": 0} if output_path.suffix.lower() in (".jpg", ".jpeg") else {}
    canvas.save(output_path, **save_kwargs)
    return canvas_w, canvas_h


def main() -> None:
    parser = argparse.ArgumentParser(description="Compose 2-row character sheet from split base image.")
    parser.add_argument("input", type=Path, help="Input base character sheet image path")
    parser.add_argument("output", type=Path, help="Output composed character sheet image path")
    args = parser.parse_args()

    w, h = compose_sheet(args.input, args.output)
    print(f"Saved composed sheet to {args.output} ({w}x{h})")


if __name__ == "__main__":
    main()
