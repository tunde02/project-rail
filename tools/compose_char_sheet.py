"""Compose character sheet v3 into a clean layout on a shared ground line.

Supports three modes:
1. Single split-layout base image (legacy v3f mode):
   python tools/compose_char_sheet.py <base_input> <output>
2. Separate portraits + full-body images (v3g mode):
   python tools/compose_char_sheet.py --portraits <portraits_img> --fullbody <fullbody_img> <output> [--girl-height-ratio 0.74]
3. Mix full-body sprites 1:1 (NO scaling) from a scientist source and a girl source (v3j mode):
   python tools/compose_char_sheet.py --sci-source <sci_img> --girl-source <girl_img> <output>

Layout:
- 2-row mode: Top row has 2 portraits; bottom row has 4 full-body standing sprites.
- Mix full-body mode: Single horizontal row of 4 full-body standing sprites (scientist front,
  scientist side, girl front, girl side) at 1:1 original scale on one continuous ground line.
- Background: freshly painted dark twilight navy-to-deep-purple gradient with
  subtle warm center vignette, with foreground masks eliminating rectangular edges.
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
        base_r = 22.0 + 6.0 * ty
        base_g = 23.0 - 2.0 * ty
        base_b = 44.0 + 1.0 * ty
        dy = (y - cy) * inv_ry
        dy2 = dy * dy
        for x in range(width):
            tx = abs((x / max(1, width - 1)) - 0.5) * 2.0
            dx = (x - cx) * inv_rx
            dist2 = dx * dx + dy2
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
    """Detect the two framed square portraits in the lower-right quadrant of a split base sheet."""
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


def find_standalone_portrait_boxes(src: Image.Image) -> tuple[tuple[int, int, int, int], tuple[int, int, int, int]]:
    """Detect two framed portraits occupying a standalone side-by-side portrait image."""
    w, h = src.size
    px = src.load()
    mid_y = h // 2
    mid_x = w // 2

    def is_brass(r: int, g: int, b: int) -> bool:
        return r >= 90 and g >= 70 and (r - b) >= 10

    def is_dark_outline(r: int, g: int, b: int) -> bool:
        return (r + g + b) < 35

    # Find left portrait outer brass edges in [0, mid_x) and right portrait in [mid_x, w)
    l_xs = [x for x in range(0, mid_x) if is_brass(*px[x, mid_y])]
    r_xs = [x for x in range(mid_x, w) if is_brass(*px[x, mid_y])]
    lx0 = min(l_xs)
    lx1 = max(l_xs)
    rx0 = min(r_xs)
    rx1 = max(r_xs)

    # Expand outward across dark frame outline
    while lx0 > 0 and is_dark_outline(*px[lx0 - 1, mid_y]):
        lx0 -= 1
    while lx1 < w - 1 and is_dark_outline(*px[lx1 + 1, mid_y]):
        lx1 += 1
    while rx0 > 0 and is_dark_outline(*px[rx0 - 1, mid_y]):
        rx0 -= 1
    while rx1 < w - 1 and is_dark_outline(*px[rx1 + 1, mid_y]):
        rx1 += 1

    # Detect top/bottom brass frame at center of left portrait
    qx = (lx0 + lx1) // 2
    ys = [y for y in range(h) if is_brass(*px[qx, y])]
    py0 = min(ys)
    py1 = max(ys)
    while py0 > 0 and is_dark_outline(*px[qx, py0 - 1]):
        py0 -= 1
    while py1 < h - 1 and is_dark_outline(*px[qx, py1 + 1]):
        py1 += 1

    return (lx0, py0, lx1 + 1, py1 + 1), (rx0, py0, rx1 + 1, py1 + 1)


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


def find_fullbody_ground_y(src: Image.Image) -> int:
    """Locate the horizontal ground line near the bottom of a full-body sprite image."""
    w, h = src.size
    px = src.load()
    x0 = int(w * 0.12)
    x1 = int(w * 0.88)
    best_y = int(h * 0.945)
    best_score = -1
    for y in range(int(h * 0.84), h - 3):
        score = 0
        for x in range(x0, x1):
            r, g, b = px[x, y]
            # Ground line is muted brass/taupe (brighter than dark twilight bg)
            if r > 70 and g > 50 and b > 40:
                score += 1
        if score > best_score:
            best_score = score
            best_y = y
    if best_score < int((x1 - x0) * 0.35):
        # Fallback: no horizontal ground line detected; use bottom edge margin
        return h - 8
    return best_y


def find_sprite_rois(
    src: Image.Image,
    ground_y: int,
    *,
    expected_counts: tuple[int, ...] = (4,),
) -> list[tuple[int, int, int, int]]:
    """Find N horizontal sprite ROIs above ground_y in a single-row full-body image."""
    w, h = src.size
    px = src.load()
    y_limit = max(24, ground_y - 1)

    occ = []
    for x in range(w):
        cnt = 0
        for y in range(16, y_limit):
            r, g, b = px[x, y]
            r2, g2, b2 = px[min(w - 1, x + 1), y]
            r3, g3, b3 = px[x, min(h - 1, y + 1)]
            if abs(r - r2) + abs(g - g2) + abs(b - b2) > 26 or abs(r - r3) + abs(g - g3) + abs(b - b3) > 26:
                cnt += 1
        occ.append(cnt)

    segs: list[tuple[int, int]] = []
    in_seg = False
    s0 = 0
    for x, c in enumerate(occ):
        if c > 5 and not in_seg:
            in_seg = True
            s0 = x
        elif c <= 5 and in_seg:
            in_seg = False
            if x - s0 >= 20:
                segs.append((s0, x - 1))
    if in_seg and w - s0 >= 20:
        segs.append((s0, w - 1))

    # Merge tiny internal gaps (e.g. narrow gap between sprite hair and wind-up key)
    merged: list[tuple[int, int]] = []
    for sp in segs:
        if merged and sp[0] - merged[-1][1] < 32:
            merged[-1] = (merged[-1][0], sp[1])
        else:
            merged.append(sp)

    # Filter out small noise blobs if still > max expected
    merged = [sp for sp in merged if (sp[1] - sp[0] + 1) >= 45]

    if len(merged) not in expected_counts:
        raise RuntimeError(
            f"Expected {expected_counts} full-body sprites, detected {len(merged)}: {merged}"
        )

    rois: list[tuple[int, int, int, int]] = []
    last_idx = len(merged) - 1
    for idx, (x0, x1) in enumerate(merged):
        left_bound = 4 if idx == 0 else (merged[idx - 1][1] + x0) // 2
        right_bound = w - 4 if idx == last_idx else (x1 + merged[idx + 1][0]) // 2
        rx0 = max(left_bound, x0 - 24)
        rx1 = min(right_bound, x1 + 24)
        rois.append((rx0, 8, rx1, y_limit))
    return rois


def find_four_sprite_rois(src: Image.Image, ground_y: int) -> list[tuple[int, int, int, int]]:
    """Find 4 horizontal sprite ROIs above ground_y in a single-row full-body image."""
    return find_sprite_rois(src, ground_y, expected_counts=(4,))


def _render_layout(
    portrait_left: Image.Image,
    portrait_right: Image.Image,
    sprites: list[Image.Image],
    output_path: Path,
) -> tuple[int, int]:
    """Place 2 portraits on top row and 4 full-body sprites on shared ground line in 16:9."""
    sci_front, sci_side, girl_front, girl_side = sprites

    max_portrait_h = max(portrait_left.height, portrait_right.height)
    max_sprite_h = max(s.height for s in sprites)

    top_margin = 42
    mid_gap = 54
    bottom_margin = 52
    needed_h = top_margin + max_portrait_h + mid_gap + max_sprite_h + bottom_margin

    unit = math.ceil(needed_h / 9.0)
    canvas_h = max(1152, unit * 9)
    canvas_w = (canvas_h * 16) // 9

    pair_gap_sci = 110
    pair_gap_girl = 120
    center_gap = 180
    total_s_w = (
        sci_front.width
        + pair_gap_sci
        + sci_side.width
        + center_gap
        + girl_front.width
        + pair_gap_girl
        + girl_side.width
    )
    min_needed_w = total_s_w + 180
    if canvas_w < min_needed_w:
        unit_w = math.ceil(min_needed_w / 16.0)
        canvas_w = unit_w * 16
        canvas_h = unit_w * 9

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
    sx = (canvas_w - total_s_w) // 2

    line_pad = 76
    line_x0 = max(40, sx - line_pad)
    line_x1 = min(canvas_w - 40, sx + total_s_w + line_pad)
    draw = ImageDraw.Draw(canvas)
    draw.line([(line_x0, ground_y + 2), (line_x1, ground_y + 2)], fill=(12, 10, 18), width=2)
    draw.line([(line_x0, ground_y), (line_x1, ground_y)], fill=(126, 99, 86), width=2)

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


def compose_sheet(input_path: Path, output_path: Path) -> tuple[int, int]:
    """Compose the 2-row character sheet from a single split-layout base image."""
    src = Image.open(input_path).convert("RGB")
    sw, sh = src.size

    p_left_box, p_right_box = find_portrait_boxes(src)
    portrait_left = src.crop(p_left_box).convert("RGBA")
    portrait_right = src.crop(p_right_box).convert("RGBA")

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

    return _render_layout(portrait_left, portrait_right, [sci_front, sci_side, girl_front, girl_side], output_path)


def compose_from_parts(
    portraits_path: Path,
    fullbody_path: Path,
    output_path: Path,
    *,
    girl_height_ratio: float = 0.74,
    portrait_scale: float = 0.5,
) -> dict[str, object]:
    """Compose the 2-row sheet from separate portrait and full-body images."""
    p_src = Image.open(portraits_path).convert("RGB")
    f_src = Image.open(fullbody_path).convert("RGB")
    _, fh = f_src.size

    p_left_box, p_right_box = find_standalone_portrait_boxes(p_src)
    portrait_left = p_src.crop(p_left_box).convert("RGBA")
    portrait_right = p_src.crop(p_right_box).convert("RGBA")

    # Resize portraits with nearest-neighbor (exact 0.5x preserves crisp pixel grid)
    if portrait_scale != 1.0:
        portrait_left = portrait_left.resize(
            (max(1, int(round(portrait_left.width * portrait_scale))), max(1, int(round(portrait_left.height * portrait_scale)))),
            Image.NEAREST,
        )
        portrait_right = portrait_right.resize(
            (max(1, int(round(portrait_right.width * portrait_scale))), max(1, int(round(portrait_right.height * portrait_scale)))),
            Image.NEAREST,
        )

    ground_y = find_fullbody_ground_y(f_src)
    bg_sample_y = min(fh - 1, ground_y + 10)
    rois = find_four_sprite_rois(f_src, ground_y)

    sci_front = extract_sprite_rgba(f_src, rois[0], bg_threshold=28.0, clear_enclosed_bg_holes=False, bottom_sample_y=bg_sample_y)
    sci_side = extract_sprite_rgba(f_src, rois[1], bg_threshold=28.0, clear_enclosed_bg_holes=False, bottom_sample_y=bg_sample_y)
    girl_front_raw = extract_sprite_rgba(f_src, rois[2], bg_threshold=28.0, clear_enclosed_bg_holes=True, bottom_sample_y=bg_sample_y)
    girl_side_raw = extract_sprite_rgba(f_src, rois[3], bg_threshold=28.0, clear_enclosed_bg_holes=True, bottom_sample_y=bg_sample_y)

    # Scale girl sprites with NEAREST so girl top stays within girl_height_ratio of scientist height
    sci_h = min(sci_front.height, sci_side.height)
    girl_raw_h = max(girl_front_raw.height, girl_side_raw.height)
    girl_scale = (sci_h * girl_height_ratio) / girl_raw_h

    girl_front = girl_front_raw.resize(
        (max(1, int(round(girl_front_raw.width * girl_scale))), max(1, int(round(girl_front_raw.height * girl_scale)))),
        Image.NEAREST,
    )
    girl_side = girl_side_raw.resize(
        (max(1, int(round(girl_side_raw.width * girl_scale))), max(1, int(round(girl_side_raw.height * girl_scale)))),
        Image.NEAREST,
    )

    canvas_w, canvas_h = _render_layout(
        portrait_left,
        portrait_right,
        [sci_front, sci_side, girl_front, girl_side],
        output_path,
    )
    return {
        "canvas": (canvas_w, canvas_h),
        "sci_heights": (sci_front.height, sci_side.height),
        "girl_raw_heights": (girl_front_raw.height, girl_side_raw.height),
        "girl_scaled_heights": (girl_front.height, girl_side.height),
        "girl_scale": girl_scale,
        "girl_ratio": max(girl_front.height, girl_side.height) / sci_h,
        "portrait_size": portrait_left.size,
        "portrait_scale": portrait_scale,
    }


def compose_fullbody_mix(
    sci_source_path: Path,
    girl_source_path: Path,
    output_path: Path,
) -> dict[str, object]:
    """Mix scientist (2 sprites) and girl (2 sprites) at 1:1 original scale on a shared ground line."""
    sci_src = Image.open(sci_source_path).convert("RGB")
    girl_src = Image.open(girl_source_path).convert("RGB")

    sci_ground_y = find_fullbody_ground_y(sci_src)
    sci_bg_sample_y = min(sci_src.height - 1, sci_ground_y + 10)
    sci_rois = find_sprite_rois(sci_src, sci_ground_y, expected_counts=(2, 4))[:2]

    girl_ground_y = find_fullbody_ground_y(girl_src)
    girl_bg_sample_y = min(girl_src.height - 1, girl_ground_y + 10)
    girl_rois = find_sprite_rois(girl_src, girl_ground_y, expected_counts=(2, 4))[-2:]

    sci_front = extract_sprite_rgba(
        sci_src, sci_rois[0], bg_threshold=28.0, clear_enclosed_bg_holes=False, bottom_sample_y=sci_bg_sample_y
    )
    sci_side = extract_sprite_rgba(
        sci_src, sci_rois[1], bg_threshold=28.0, clear_enclosed_bg_holes=False, bottom_sample_y=sci_bg_sample_y
    )
    girl_front = extract_sprite_rgba(
        girl_src, girl_rois[0], bg_threshold=28.0, clear_enclosed_bg_holes=True, bottom_sample_y=girl_bg_sample_y
    )
    girl_side = extract_sprite_rgba(
        girl_src, girl_rois[1], bg_threshold=28.0, clear_enclosed_bg_holes=True, bottom_sample_y=girl_bg_sample_y
    )

    sprites = [sci_front, sci_side, girl_front, girl_side]
    max_sprite_h = max(s.height for s in sprites)

    top_margin = 44
    bottom_margin = 44
    needed_h = top_margin + max_sprite_h + bottom_margin
    unit = math.ceil(needed_h / 9.0)
    canvas_h = max(768, unit * 9)
    canvas_w = (canvas_h * 16) // 9

    pair_gap_sci = 96
    pair_gap_girl = 104
    center_gap = 148
    total_s_w = (
        sci_front.width
        + pair_gap_sci
        + sci_side.width
        + center_gap
        + girl_front.width
        + pair_gap_girl
        + girl_side.width
    )
    min_needed_w = total_s_w + 150
    if canvas_w < min_needed_w:
        unit_w = math.ceil(min_needed_w / 16.0)
        canvas_w = unit_w * 16
        canvas_h = unit_w * 9

    canvas = make_twilight_background(canvas_w, canvas_h)
    ground_y = canvas_h - bottom_margin
    sx = (canvas_w - total_s_w) // 2

    line_pad = 68
    line_x0 = max(36, sx - line_pad)
    line_x1 = min(canvas_w - 36, sx + total_s_w + line_pad)
    draw = ImageDraw.Draw(canvas)
    draw.line([(line_x0, ground_y + 2), (line_x1, ground_y + 2)], fill=(12, 10, 18), width=2)
    draw.line([(line_x0, ground_y), (line_x1, ground_y)], fill=(126, 99, 86), width=2)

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

    sci_avg_h = (sci_front.height + sci_side.height) / 2.0
    girl_avg_h = (girl_front.height + girl_side.height) / 2.0
    return {
        "canvas": (canvas_w, canvas_h),
        "ground_y": ground_y,
        "sci_sizes": (sci_front.size, sci_side.size),
        "girl_sizes": (girl_front.size, girl_side.size),
        "sci_heights": (sci_front.height, sci_side.height),
        "girl_heights": (girl_front.height, girl_side.height),
        "total_height_ratio": girl_avg_h / sci_avg_h,
    }


def main() -> None:
    parser = argparse.ArgumentParser(description="Compose character sheet or mix full-body sprites.")
    parser.add_argument(
        "paths",
        nargs="+",
        type=Path,
        help="Either <input> <output>, or <output> with --portraits/--fullbody or --sci-source/--girl-source",
    )
    parser.add_argument("--portraits", type=Path, default=None, help="Standalone side-by-side portraits image path")
    parser.add_argument("--fullbody", type=Path, default=None, help="Standalone 4-sprite full-body image path")
    parser.add_argument("--girl-height-ratio", type=float, default=0.74, help="Target girl-to-scientist height ratio (default 0.74)")
    parser.add_argument("--portrait-scale", type=float, default=0.5, help="Nearest-neighbor scale for standalone portraits (default 0.5)")
    parser.add_argument("--sci-source", type=Path, default=None, help="Source image for scientist front/side sprites (1:1 mix mode)")
    parser.add_argument("--girl-source", type=Path, default=None, help="Source image for clockwork girl front/side sprites (1:1 mix mode)")
    args = parser.parse_args()

    if args.sci_source is not None or args.girl_source is not None:
        if args.sci_source is None or args.girl_source is None or len(args.paths) != 1:
            parser.error("Mix mode requires --sci-source <path> --girl-source <path> <output>")
        info = compose_fullbody_mix(args.sci_source, args.girl_source, args.paths[0])
        cw, ch = info["canvas"]
        print(
            f"Saved 1:1 full-body mix to {args.paths[0]} ({cw}x{ch}, ground_y={info['ground_y']}) | "
            f"sci_heights={info['sci_heights']} girl_heights={info['girl_heights']} "
            f"(total incl. ahoge ratio={info['total_height_ratio'] * 100:.1f}%)"
        )
    elif args.portraits is not None or args.fullbody is not None:
        if args.portraits is None or args.fullbody is None or len(args.paths) != 1:
            parser.error("Dual-input mode requires --portraits <path> --fullbody <path> <output>")
        info = compose_from_parts(
            args.portraits,
            args.fullbody,
            args.paths[0],
            girl_height_ratio=args.girl_height_ratio,
            portrait_scale=args.portrait_scale,
        )
        cw, ch = info["canvas"]
        print(
            f"Saved composed sheet to {args.paths[0]} ({cw}x{ch}) | "
            f"girl_scale={info['girl_scale']:.4f}x (ratio={info['girl_ratio']:.3f}, "
            f"raw={info['girl_raw_heights']} -> scaled={info['girl_scaled_heights']}, sci={info['sci_heights']}) | "
            f"portrait_scale={info['portrait_scale']}x (size={info['portrait_size']})"
        )
    else:
        if len(args.paths) != 2:
            parser.error("Single-input mode requires <input> <output>")
        w, h = compose_sheet(args.paths[0], args.paths[1])
        print(f"Saved composed sheet to {args.paths[1]} ({w}x{h})")


if __name__ == "__main__":
    main()
