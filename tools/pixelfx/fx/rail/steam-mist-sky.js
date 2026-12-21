// project-rail 조율 기상 "황금 증기 안개"의 하늘 전체 타일.
// 레일 위 짙은 증기 띠(steam-mist-band.js)와 함께 하늘 전체에 가로·세로로 이음매 없이 깔아
// 선로뿐 아니라 하늘·도시 전체가 부드러운 황금빛 연무에 감싸인 날씨로 느껴지게 한다.
// 눈부심 기준(하단 바 정지 휘도 x1.05 이하)을 지키기 위해 알파는 0.24 이하로 절제한다.
import { fit, rand, wrap, TAU } from "../../core/index.js";
import { pass, field, sample } from "../weather/_lib.js";

export const meta = {
  name: "Golden steam mist sky tile",
  desc: "Soft amber atmospheric fog veil that tiles seamlessly on both axes across the whole sky with gentle drifting wisps and faint golden dust.",
  tags: ["weather", "steam", "mist", "fog", "sky", "tile", "loop"],
  size: [256, 160],
  origin: [0, 0],
  duration: 4,
  loop: true,
  fps: 12,
  bg: "sky",
  options: {
    palette: ["#3c2418", "#5a3a24", "#7c5430", "#a0723c", "#c8964c", "#e4b464", "#f4c878"],
    seed: 9,
  },
};

const W = 256, H = 160, D = 4;
const A = new Float32Array(W * H);

function puffs(S) {
  const n = 14;
  return Array.from({ length: n }, (_, i) => ({
    i,
    ph: i / n + rand(S, i, 1) * 0.06,
    x: ((i * 5) % n) / n * W + rand(S, i, 2) * 24,
    y: ((i * 3) % n) / n * H + rand(S, i, 3) * 18,
    w: 44 + rand(S, i, 4) * 38,
    h: 12 + rand(S, i, 5) * 14,
    drift: 20 + rand(S, i, 6) * 20,
    k: 0.45 + rand(S, i, 7) * 0.45,
  }));
}

export function draw(p, t, o) {
  t = Math.round(t * 3e4) / 3e4;
  const C = fit(o.palette, 7), S = o.seed;
  const B = puffs(S).map((b) => {
    const f = wrap(t / D + b.ph, 1), env = Math.sin(Math.PI * f) ** 2;
    return { ...b, cx: b.x + f * b.drift, cy: b.y - f * 3, cw: b.w * (0.85 + 0.3 * f), ch: b.h * (0.9 + 0.2 * f), env };
  });
  const F = field(S * 7 + 3, 64, 32, [4, 8, 16]);
  A.fill(0);
  for (const b of B) {
    if (b.env < 0.02) continue;
    const y0 = Math.floor(b.cy - b.ch), y1 = Math.ceil(b.cy + b.ch);
    const x0 = Math.floor(b.cx - b.cw), x1 = Math.ceil(b.cx + b.cw);
    for (let yy = y0; yy <= y1; yy++) {
      const dy = (yy + 0.5 - b.cy) / b.ch;
      const wy = wrap(yy, H), row = wy * W;
      for (let xx = x0; xx <= x1; xx++) {
        const rx = xx + 0.5 - b.cx, dx = rx / b.cw, d = dx * dx + dy * dy;
        if (d >= 1) continue;
        const grain = 0.65 + 0.7 * sample(F, rx / 3.8 + b.i * 5.7, (yy + 0.5 - b.cy) / 1.5 + b.i * 2.9);
        const v = (1 - d) * (1 - d) * b.env * b.k * grain;
        A[row + wrap(xx, W)] += v;
      }
    }
  }
  // 아주 옅은 균일 연무 바탕(0.05) + 흘러가는 안개 구름층(최대 0.22)
  pass(p, meta, 0, H - 1, (x, y, out) => {
    const a = A[Math.floor(y) * W + Math.floor(x)];
    const total = 0.05 + Math.min(0.18, 0.22 * a);
    if (total < 0.03) return;
    const step = a > 0.6 ? 4 : a > 0.3 ? 3 : 2;
    out.c = C[step];
    out.a = total;
    out.b = 1;
  });
  // 하늘 전체에 드물게 떠다니는 금빛 안개 티끌
  const n = 10;
  for (let i = 0; i < n; i++) {
    const f = wrap(t / D + rand(S, i, 51), 1);
    const x = wrap(((i + 0.7 * rand(S, i, 52)) / n) * W + f * 18, W);
    const y = wrap(rand(S, i, 53) * H - f * 6, H);
    const tw = Math.sin(TAU * (2 * (t / D) + rand(S, i, 54)));
    const k = Math.min(1, f * 5, (1 - f) * 5) * Math.max(0, tw);
    if (k < 0.25) continue;
    p.blend(Math.floor(x), Math.floor(y), k > 0.7 ? C[6] : C[5], k * 0.65);
  }
}
