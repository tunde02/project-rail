"""DesktopRail: Clockwork — AI 생성 도트 시트 후처리 파이프라인.

기능:
1. 순수 마젠타(#FF00FF) 크로마키 배경 제거(알파 채널 추출 + 외곽 마젠타 프린지 억제)
2. 균일 cols × rows 그리드 분할 + 내용 바운딩 박스 기준 중앙 정렬
3. 정수 논리 해상도(예: 24×24, 32×32)로 Nearest(또는 Box+Nearest) 다운샘플링해 단일 도트 격자 통일
4. 오너 검수용 6× 확대 미리보기 시트 생성(어두운 황혼 배경 + 체커보드 비교)

사용 예:
    python tools/process_pixel_sheet.py docs/ai-log/assets/art-pilot-1/icons_raw_v1.png \
        --cols 3 --rows 3 --size 24 \
        --names coin,gear,fuel,zone_engine,zone_inn,zone_workshop,mat_joy_letter,mat_joy_candle,emotion_joy \
        --out-dir game/assets/art/icons \
        --preview docs/ai-log/assets/art-pilot-1/icons_preview_v1.png
"""

from __future__ import annotations

import argparse
from pathlib import Path
from PIL import Image


def remove_magenta_bg(img: Image.Image, tol: int = 85) -> Image.Image:
    """마젠타(#FF00FF) 배경을 투명화하고 반투명/경계 마젠타 프린지를 억제한다."""
    rgba = img.convert("RGBA")
    px = rgba.load()
    w, h = rgba.size

    # 모서리 4픽셀 평균으로 실제 생성된 배경색을 보정(완벽한 #FF00FF에서 약간 벗어난 경우 대응)
    corners = [px[2, 2], px[w - 3, 2], px[2, h - 3], px[w - 3, h - 3]]
    bg_r = sum(c[0] for c in corners) / 4.0
    bg_g = sum(c[1] for c in corners) / 4.0
    bg_b = sum(c[2] for c in corners) / 4.0

    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            dist = abs(r - bg_r) + abs(g - bg_g) + abs(b - bg_b)
            # 명백한 마젠타 계열(R,B 높고 G 낮음)도 함께 제거
            is_magenta_hue = (r > 160 and b > 160 and g < 110 and abs(r - b) < 70)
            if dist <= tol or is_magenta_hue:
                px[x, y] = (0, 0, 0, 0)
            elif dist <= tol * 1.6 and r > g + 45 and b > g + 45:
                # 외곽 안티앨리어싱 마젠타 프린지 제거
                px[x, y] = (0, 0, 0, 0)
            elif r > g + 22 and b > g + 22 and abs(r - b) < 75:
                # 남은 미세 마젠타/분홍 탈색(despill): 어두운 황혼 외곽선 톤으로 보정
                despilled_rb = min(r, b, g + 18)
                px[x, y] = (despilled_rb, g, despilled_rb, a)
    return rgba


def crop_and_downscale_cell(cell: Image.Image, target_size: int, pad: int = 1, use_nearest: bool = True) -> Image.Image:
    """투명 배경을 트리밍하고 정사각형 캔버스에 중앙 배치한다. target_size <= 0이면 원본 해상도를 그대로 유지한다."""
    bbox = cell.getbbox()
    if bbox is None:
        s = target_size if target_size > 0 else 64
        return Image.new("RGBA", (s, s), (0, 0, 0, 0))

    cropped = cell.crop(bbox)
    cw, ch = cropped.size
    side = max(cw, ch)
    if target_size <= 0:
        margin = max(4, side // 24)
        out_side = side + margin * 2
        out = Image.new("RGBA", (out_side, out_side), (0, 0, 0, 0))
        out.paste(cropped, ((out_side - cw) // 2, (out_side - ch) // 2))
        return out

    square = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    square.paste(cropped, ((side - cw) // 2, (side - ch) // 2))

    inner = max(1, target_size - pad * 2)
    resample = Image.Resampling.NEAREST if use_nearest else Image.Resampling.BOX
    down = square.resize((inner, inner), resample)
    dpx = down.load()
    for y in range(inner):
        for x in range(inner):
            r, g, b, a = dpx[x, y]
            if a < 128:
                dpx[x, y] = (0, 0, 0, 0)
            else:
                dpx[x, y] = (r, g, b, 255)

    out = Image.new("RGBA", (target_size, target_size), (0, 0, 0, 0))
    out.paste(down, (pad, pad))
    return out


def build_preview(icons: list[tuple[str, Image.Image]], cols: int, scale: int = 6) -> Image.Image:
    """황혼 어두운 배경 위에 검수 시트를 만든다."""
    rows = (len(icons) + cols - 1) // cols
    cell_px = max(ic.size[0] for _, ic in icons) * scale
    pad = 16
    w = cols * (cell_px + pad) + pad
    h = rows * (cell_px + pad) + pad

    canvas = Image.new("RGBA", (w, h), (20, 18, 28, 255))
    for idx, (_, ic) in enumerate(icons):
        r, c = divmod(idx, cols)
        x = pad + c * (cell_px + pad)
        y = pad + r * (cell_px + pad)
        card = Image.new("RGBA", (cell_px, cell_px), (34, 30, 46, 255))
        canvas.paste(card, (x, y))
        up = ic.resize((ic.size[0] * scale, ic.size[1] * scale), Image.Resampling.NEAREST) if scale != 1 else ic
        ox = x + (cell_px - up.size[0]) // 2
        oy = y + (cell_px - up.size[1]) // 2
        canvas.alpha_composite(up, (ox, oy))
    return canvas


def main() -> int:
    ap = argparse.ArgumentParser(description="AI 픽셀 시트 크로마키·분할·도트 정규화")
    ap.add_argument("input", type=Path)
    ap.add_argument("--cols", type=int, default=3)
    ap.add_argument("--rows", type=int, default=3)
    ap.add_argument("--size", type=int, default=24)
    ap.add_argument("--names", type=str, required=True, help="쉼표로 구분된 출력 파일명(확장자 제외)")
    ap.add_argument("--out-dir", type=Path, required=True)
    ap.add_argument("--preview", type=Path, required=True)
    ap.add_argument("--tol", type=int, default=85)
    ap.add_argument("--resample", choices=["nearest", "box"], default="nearest")
    ap.add_argument("--preview-scale", type=int, default=4)
    args = ap.parse_args()

    names = [n.strip() for n in args.names.split(",") if n.strip()]
    if len(names) != args.cols * args.rows:
        raise SystemExit(f"names count ({len(names)}) != cols*rows ({args.cols * args.rows})")

    src = Image.open(args.input)
    clean = remove_magenta_bg(src, tol=args.tol)
    w, h = clean.size
    cell_w = w / args.cols
    cell_h = h / args.rows

    args.out_dir.mkdir(parents=True, exist_ok=True)
    args.preview.parent.mkdir(parents=True, exist_ok=True)

    results: list[tuple[str, Image.Image]] = []
    use_nearest = args.resample == "nearest"
    for idx, name in enumerate(names):
        r, c = divmod(idx, args.cols)
        box = (int(round(c * cell_w)), int(round(r * cell_h)), int(round((c + 1) * cell_w)), int(round((r + 1) * cell_h)))
        cell = clean.crop(box)
        icon = crop_and_downscale_cell(cell, args.size, use_nearest=use_nearest)
        out_path = args.out_dir / f"{name}.png"
        icon.save(out_path)
        results.append((name, icon))

    preview = build_preview(results, args.cols, scale=args.preview_scale)
    preview.save(args.preview)
    print(f"OK: saved {len(results)} icons ({args.size}x{args.size}) to {args.out_dir} and preview to {args.preview}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
