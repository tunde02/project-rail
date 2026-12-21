// project-rail 희귀 날씨 "가랑비"의 하늘 타일. 게임이 1720x350 하늘에 가로·세로로 깔아 그리므로 모든 빗줄기의
// x, y를 타일 크기로 감싸(wrap) 그리고, 빗방울 하나하나는 한 루프에 정수 번 떨어진다(weather/_lib.js의 trips).
// 세 깊이의 기운 빗줄기: 먼 것은 어두운 점·2 px 줄, 중간은 짧은 두 톤 줄, 가까운 것은 드물고 긴 줄에 밝은 머리와 작은 빛.
// 줄기를 깊이별로 나누고 두 톤으로 칠하는 방식은 Sprite Fusion의 rain(https://www.spritefusion.com/pixel-art-vfx/rain),
// MIT License, Copyright (c) 2026 Hugo Duprez 를 따랐다.
import { fit, rand, wrap, TAU } from "../../core/index.js";

export const meta = {
  name: "Rain tile (drizzle)",
  desc: "A gentle lavender drizzle that tiles seamlessly on both axes: far dots, mid two-tone streaks, a few long near streaks with bright heads.",
  tags: ["weather", "rain", "drizzle", "tile", "loop"],
  size: [256, 160],
  origin: [0, 0],
  duration: 2,
  loop: true,
  fps: 30,
  bg: "sky",
  options: {
    palette: ["#2a3058", "#3a4470", "#4e5a8a", "#6a78a8", "#8c9ac8", "#b4c2e8", "#dce8ff"],
    density: 1,
    seed: 5,
  },
};

const W = 256, H = 160, D = 2, SLANT = -0.2;
// 깊이별: 칸 수, 한 루프에 떨어지는 횟수, 속도(px/s), 줄 길이(프레임당 이동 v/30 <= len으로 끊김 방지), 색
const LAYERS = [
  { n: 36, m: [1, 2], v: 64, len: 3, col: [0, 1, 3] },
  { n: 25, m: [1, 2], v: 112, len: 7, col: [1, 3, 4] },
  { n: 10, m: [1, 2], v: 165, len: 12, col: [2, 4, 6], near: true },
];

// 타일 안에서 감싸 찍는다
// (디더 대신 진짜 반투명: 1 px 줄이 점선으로 끊기지 않게)
const put = (p, x, y, c, a) => a >= 0.98 ? p.px(wrap(Math.floor(x), W), wrap(Math.floor(y), H), c) : a > 0.02 && p.blend(wrap(Math.floor(x), W), wrap(Math.floor(y), H), c, a);
// 빛은 가장자리 너머 복사본까지 찍어 이음매가 없게
function glint(p, x, y, r, c, k) {
  for (const dx of [-W, 0, W])
    for (const dy of [-H, 0, H]) {
      const X = x + dx, Y = y + dy;
      if (X > -r && X < W + r && Y > -r && Y < H + r) glow(p, X, Y, r, c, k);
    }
}
function glow(p, x, y, r, c, k) {
  for (let py = Math.max(0, Math.floor(y - r)); py <= Math.min(H - 1, Math.ceil(y + r)); py++)
    for (let px = Math.max(0, Math.floor(x - r)); px <= Math.min(W - 1, Math.ceil(x + r)); px++) {
      const dx = (px + 0.5 - x) / r, dy = (py + 0.5 - y) / r, d = dx * dx + dy * dy;
      if (d < 1) p.light(px, py, c, (1 - Math.sqrt(d)) ** 2 * k);
    }
}

// 돌풍: 타일을 가로로 한 번 훑고 지나가는 진하고 옅은 띠(가로·세로·시간 모두 감김)
const gust = (x, y, ph) => 0.72 + 0.2 * Math.sin(TAU * (x / W - y / H - ph)) + 0.08 * Math.sin(TAU * (2 * x / W + ph * 2));

export function draw(p, t, o) {
  t = Math.round(t * 3e4) / 3e4;
  const C = fit(o.palette, 7), S = o.seed;
  LAYERS.forEach((L, li) => {
    const sd = S * 13 + li, n = Math.round(L.n * o.density), [c0, c1, c2] = L.col.map((i) => C[i]);
    for (let i = 0; i < n; i++) {
      const m = L.m[0] + Math.floor(rand(sd, i, 1) * (L.m[1] - L.m[0] + 1)), s = (t / D) * m + rand(sd, i, 2), k = Math.floor(s), u = s - k, j = wrap(k, m);
      // 칸마다 가로 자리를 나눠 맡기고(층화) 낙하마다 황금비만큼 옮겨, 한 장면에 고르게 퍼지게
      const x0 = wrap(((i + 0.8 * rand(sd, i, j, 3)) / n + j * 0.618 + rand(sd, i, 7)) * W, W), y0 = rand(sd, i, j, 4) * H;
      // 이 낙하가 시작된 때의 돌풍 세기로 나올지 정한다(도중에 꺼지지 않게)
      if (rand(sd, i, j, 5) > gust(x0, y0, j / m)) continue;
      const dist = (L.v * D) / m, y = y0 + dist * u, x = x0 + (y - y0) * SLANT;
      // 생겨날 때와 사라질 때 옅어진다
      const a = Math.min(1, u * 6, (1 - u) * 4);
      if (a <= 0) continue;
      if (L.len <= 1) {
        put(p, x, y, c2, a * 0.8);
        if (rand(sd, i, j, 6) < 0.5) put(p, x - SLANT, y - 1, c1, a * 0.6);
        continue;
      }
      // 꼬리(옅게 사라짐) → 몸통 → 머리. 가까운 줄기는 머리 2 px
      for (let d = L.len; d >= 0; d--) {
        const v = d / L.len, head = d === 0 || (L.near && d === 1);
        const c = head ? (d === 0 ? c2 : C[5]) : v > 0.5 ? c0 : c1, k = head ? 1 : v > 0.5 ? 0.25 + 0.6 * (1 - v) / 0.5 : 0.85;
        put(p, x - d * SLANT, y - d, c, a * k);
      }
      if (L.near) glint(p, x, y - 1, 4, C[5], 0.35 * a);
    }
  });
}
