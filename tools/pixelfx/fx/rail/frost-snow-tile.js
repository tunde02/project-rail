// project-rail 조율 기상 "은빛 서리눈"의 하늘 타일. 게임이 레일 위 하늘 전체에 가로·세로로 깔아 그리므로 모든 눈송이의
// x, y를 타일 크기로 감싸(wrap) 그리고, 눈송이 하나하나는 한 루프에 정수 번 내려온다(rain-tile.js와 같은 방식).
// 세 깊이: 먼 것은 1 px 점, 중간은 2 px 부드러운 조각, 가까운 것은 드물게 3x3 결정(+ 십자와 x 십자가 번갈아 돈다).
// 그 사이로 은빛 육각·사각 반짝임이 드물게 맺혔다 사라진다. 차가운 흰색 대신 황혼 하늘에 맞춘 은청빛.
// 깊이별로 속도·흔들림을 나누는 눈 방식은 Sprite Fusion의 snow(https://www.spritefusion.com/pixel-art-vfx/snow),
// MIT License, Copyright (c) 2026 Hugo Duprez 를 따랐다.
import { fit, rand, wrap, TAU } from "../../core/index.js";

export const meta = {
  name: "Frost snow tile",
  desc: "Silver-blue snow that tiles seamlessly on both axes: far specks, soft mid flakes, rare spinning near crystals and a few silver glints.",
  tags: ["weather", "snow", "frost", "tile", "loop"],
  size: [256, 160],
  origin: [0, 0],
  duration: 4,
  loop: true,
  fps: 15,
  bg: "sky",
  options: {
    palette: ["#405478", "#566c94", "#6e86ae", "#8aa2c8", "#aac0e0", "#ccdcf2", "#eaf4ff"],
    density: 1,
    seed: 7,
  },
};

const W = 256, H = 160, D = 4, SLANT = -0.35;
// 깊이별: 칸 수, 한 루프에 내려오는 횟수, 속도(px/s), 좌우 흔들림(px), 흔들림 횟수(낙하당)
const LAYERS = [
  { n: 46, m: [1, 2], v: 16, sway: 1.5, wig: 1 },
  { n: 40, m: [1, 2], v: 26, sway: 3, wig: 1 },
  { n: 8, m: [1, 1], v: 38, sway: 5, wig: 2, near: true },
];

// 타일 안에서 감싸 찍는다(진짜 반투명: 점이 체크무늬로 끊기지 않게)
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

export function draw(p, t, o) {
  t = Math.round(t * 3e4) / 3e4;
  const C = fit(o.palette, 7), S = o.seed;
  LAYERS.forEach((L, li) => {
    const sd = S * 17 + li, n = Math.round(L.n * o.density);
    for (let i = 0; i < n; i++) {
      const m = L.m[0] + Math.floor(rand(sd, i, 1) * (L.m[1] - L.m[0] + 1)), s = (t / D) * m + rand(sd, i, 2), k = Math.floor(s), u = s - k, j = wrap(k, m);
      const R = (q) => rand(sd, i, j, q);
      // 칸마다 가로 자리를 나눠 맡기고(층화) 낙하마다 황금비만큼 옮겨 고르게 퍼지게
      const x0 = wrap(((i + 0.8 * R(3)) / n + j * 0.618 + rand(sd, i, 7)) * W, W), y0 = R(4) * H;
      const dist = (L.v * D) / m * (0.85 + 0.3 * R(5)), y = y0 + dist * u;
      const x = x0 + (y - y0) * SLANT + L.sway * Math.sin(TAU * L.wig * u + R(6) * TAU);
      // 생겨날 때와 사라질 때 옅어진다
      const a = Math.min(1, u * 5, (1 - u) * 5);
      if (a <= 0) continue;
      if (li === 0) {
        put(p, x, y, R(8) < 0.6 ? C[1] : C[2], a * 0.8);
        continue;
      }
      if (li === 1) {
        // 부드러운 2x2 조각: 왼쪽 위가 밝고 오른쪽 아래로 옅어진다. 큰 것은 옅은 테두리를 한 겹 두른다.
        const big = R(8) < 0.35, X = Math.floor(x), Y = Math.floor(y);
        put(p, X, Y, big ? C[5] : C[4], a);
        put(p, X + 1, Y, C[3], a * 0.7);
        put(p, X, Y + 1, C[3], a * 0.6);
        put(p, X + 1, Y + 1, C[2], a * 0.45);
        if (big) for (const [dx, dy] of [[-1, 0], [0, -1], [2, 0], [2, 1], [0, 2], [1, 2], [-1, 1], [1, -1]]) put(p, X + dx, Y + dy, C[2], a * 0.22);
        continue;
      }
      // 가까운 결정: 3x3 십자(+)와 대각(x)이 번갈아 돌고, 흰 심지에 절제된 빛
      // 타일이 512 px마다 되풀이되므로 결정은 한 단 옅게 두어 같은 자리의 무늬가 별처럼 튀지 않게 한다
      crystal(p, x, y, Math.floor(u * 6 + R(9) * 2) % 2, C, a * 0.8);
      glint(p, x + 0.5, y + 0.5, 5, C[5], 0.18 * a);
    }
  });
  sparkles(p, t, S, C);
}

const PLUS = [[1, 0], [-1, 0], [0, 1], [0, -1]];
// 5x5 결정: 긴 갈래 네 개(2칸) + 짧은 가지 네 개(1칸). 십자 판과 대각 판을 번갈아 그려 천천히 도는 것처럼 보인다.
const CROSS = [[1, 1], [-1, -1], [1, -1], [-1, 1]];
function crystal(p, x, y, turn, C, a) {
  const X = Math.round(x), Y = Math.round(y), long = turn ? CROSS : PLUS, short = turn ? PLUS : CROSS;
  // 위·왼쪽 갈래가 밝고 아래·오른쪽 갈래는 한 단 어둡다(왼쪽 위 광원)
  for (const [dx, dy] of long) {
    const lit = dx + dy < 0 || (dx + dy === 0 && dy < 0);
    put(p, X + dx, Y + dy, lit ? C[6] : C[5], a);
    put(p, X + 2 * dx, Y + 2 * dy, lit ? C[4] : C[3], a * 0.55);
  }
  for (const [dx, dy] of short) put(p, X + dx, Y + dy, C[3], a * 0.6);
  put(p, X, Y, C[6], a);
}

// 드문 반짝임: 한 루프에 정수 번 맺혔다 사라지는 은빛 별(육각 = 6갈래, 사각 = 4갈래)
function sparkles(p, t, S, C) {
  const n = 3;
  for (let i = 0; i < n; i++) {
    const c = 1 + Math.floor(rand(S, i, 61) * 2), ph = rand(S, i, 62), s = wrap((t / D) * c + ph, 1);
    // 한 번 반짝일 때 전체의 0.22만 보인다
    if (s > 0.22) continue;
    const k = Math.sin((Math.PI * s) / 0.22), j = Math.floor((t / D) * c + ph), jj = wrap(j, c);
    const x = Math.floor(((i + 0.7 * rand(S, i, jj, 63)) / n) * W), y = Math.floor(rand(S, i, jj, 64) * H), hexa = rand(S, i, jj, 65) < 0.5;
    // 가는 빛살: 사각은 위아래·좌우 3칸, 육각은 세로 3칸 + 비스듬한 2칸씩. 끝으로 갈수록 옅다.
    const arm = 1 + Math.round(k * 2);
    put(p, x, y, C[6], k);
    for (let d = 1; d <= arm; d++) {
      const aa = k * (1 - (d - 1) / 3) * 0.9, cc = d === 1 ? C[6] : d === 2 ? C[5] : C[4];
      put(p, x, y - d, cc, aa);
      put(p, x, y + d, cc, aa);
      if (hexa) {
        if (d <= 2) for (const sx of [-1, 1]) for (const sy of [-1, 1]) put(p, x + sx * d, y + sy * Math.ceil(d / 2), cc, aa * 0.75);
      } else {
        put(p, x - d, y, cc, aa);
        put(p, x + d, y, cc, aa);
      }
    }
    glint(p, x + 0.5, y + 0.5, 6, C[5], 0.22 * k);
  }
}
