// project-rail 조율 기상 "황금 증기 안개"의 고가선 띠. y = 0이 레일 윗면이고, 게임이 이 띠를 레일을 따라 가로로 이어 깐다
// (rain-ground.js와 같은 배치). 레일 위로 낮게 깔린 호박·황동빛 증기 덩어리들이 옆으로 흘러가며 부풀었다 옅어지고,
// 레일에서 가는 증기 줄기가 피어올라 말려 흩어지며, 그 사이에 금빛 티끌이 드물게 반짝인다.
// 덩어리는 모두 한 루프 안에서 생겨나 사라지고(x는 타일 폭으로 감김), 위·아래 끝에서는 알파가 0으로 잦아들어
// 타일의 사각 테두리가 보이지 않는다.
import { fit, rand, wrap, smooth, TAU } from "../../core/index.js";
import { pass, clip, field, sample } from "../weather/_lib.js";

export const meta = {
  name: "Golden steam mist band",
  desc: "Low amber steam rolling along a rail line: soft lit clouds drifting and swelling, thin wisps curling up, a few golden motes. Tiles in x, fades out top and bottom.",
  tags: ["weather", "steam", "mist", "fog", "tile", "loop"],
  size: [256, 96],
  origin: [0, 88],
  duration: 4,
  loop: true,
  fps: 12,
  bg: "dark",
  options: {
    palette: ["#3c2418", "#5a3a24", "#7c5430", "#a0723c", "#c8964c", "#e4b464", "#f4c878"],
    seed: 5,
  },
};

const W = 256, D = 4, TOP = -88, BOT = 8, HH = BOT - TOP;
// 덩어리 짙기(A)와 그중 윗면 몫(T)을 모으는 버퍼: 덩어리마다 자기 사각 범위만 훑는다
const A = new Float32Array(W * HH), T = new Float32Array(W * HH);
// 띠의 세로 감쇠: 위로 70 px 넘어가면 사라지고, 레일 아래 6 px 안에서 0이 된다
const vEnv = (y) => smooth(-74, -36, y) * (1 - smooth(-1, 6, y));

function clouds(S) {
  const n = 18;
  return Array.from({ length: n }, (_, i) => ({
    i,
    ph: i / n + rand(S, i, 1) * 0.05,
    x: ((i * 7) % n) / n * W + rand(S, i, 2) * 20,
    y: -6 - rand(S, i, 3) * 26,
    w: 38 + rand(S, i, 4) * 36,
    h: 6 + rand(S, i, 5) * 6,
    drift: 16 + rand(S, i, 6) * 16,
    k: 0.7 + rand(S, i, 7) * 0.5,
  }));
}

export function draw(p, t, o) {
  t = Math.round(t * 3e4) / 3e4;
  const C = fit(o.palette, 7), S = o.seed;
  const B = clouds(S).map((b) => {
    const f = wrap(t / D + b.ph, 1), env = Math.sin(Math.PI * f) ** 2;
    return { ...b, cx: b.x + f * b.drift, cy: b.y - f * 4, cw: b.w * (0.8 + 0.35 * f), ch: b.h * (0.85 + 0.3 * f), env };
  });
  const F = field(S * 3 + 1, 64, 32, [4, 8, 16]);
  A.fill(0);
  T.fill(0);
  for (const b of B) {
    if (b.env < 0.02) continue;
    const y0 = Math.max(TOP, Math.floor(b.cy - b.ch)), y1 = Math.min(BOT - 1, Math.ceil(b.cy + b.ch)), x0 = Math.floor(b.cx - b.cw), x1 = Math.ceil(b.cx + b.cw);
    for (let y = y0; y <= y1; y++) {
      const dy = (y + 0.5 - b.cy) / b.ch, row = (y - TOP) * W;
      for (let xx = x0; xx <= x1; xx++) {
        const rx = xx + 0.5 - b.cx, dx = rx / b.cw, d = dx * dx + dy * dy;
        if (d >= 1) continue;
        // 덩어리 안의 결: 덩어리와 함께 움직이는 옆으로 긴 잡음(가로로 늘인 실오라기)
        const grain = 0.62 + 0.76 * sample(F, rx / 3.2 + b.i * 7.3, (y + 0.5 - b.cy) / 1.1 + b.i * 3.1);
        const v = (1 - d) * (1 - d) * b.env * b.k * grain, i = row + wrap(xx, W);
        A[i] += v;
        if (dy < -0.25) T[i] += v;
      }
    }
  }
  for (const w of wispList(t, S)) {
    const y0 = Math.max(TOP, Math.floor(w.y - w.r)), y1 = Math.min(BOT - 1, Math.ceil(w.y + w.r));
    for (let y = y0; y <= y1; y++)
      for (let xx = Math.floor(w.x - w.r); xx <= Math.ceil(w.x + w.r); xx++) {
        const dx = (xx + 0.5 - w.x) / w.r, dy = (y + 0.5 - w.y) / w.r, d = dx * dx + dy * dy;
        if (d < 1) A[(y - TOP) * W + wrap(xx, W)] += (1 - d) * w.k;
      }
  }
  pass(p, meta, TOP, BOT - 1, (x, y, out) => {
    const ve = vEnv(y);
    if (ve <= 0) return;
    const i = (Math.floor(y) - TOP) * W + Math.floor(x), a = A[i] * ve;
    if (a < 0.03) return;
    // 색은 짙기로 계단을 나누고, 덩어리 윗면은 한 단 밝게(위에서 비치는 등불빛)
    const lit = T[i] * ve > a * 0.4;
    const step = a > 0.85 ? 5 : a > 0.55 ? 4 : a > 0.3 ? 3 : 2;
    out.c = C[Math.min(6, step + (lit ? 1 : 0))];
    // 게임 화면(밤·황혼 도시 위)에서 띠가 읽히도록 짙은 곳은 절반 남짓까지 덮는다(열차 실루엣은 비친다)
    out.a = Math.min(0.56, 0.5 * a);
    out.b = 1;
    if (a > 0.45) {
      out.l = C[5];
      out.k = Math.min(0.24, 0.18 * (a - 0.45));
    }
  });
  motes(p, t, S, C);
}

// 레일에서 피어올라 말리며 흩어지는 가는 증기 줄기: 한 루프에 한 번씩, 줄기마다 원 몇 개로 이룬다
function wispList(t, S) {
  const out = [], n = 6;
  for (let i = 0; i < n; i++) {
    const f = wrap(t / D + rand(S, i, 21), 1), x0 = ((i + 0.6 * rand(S, i, 22)) / n) * W, rise = 34 + rand(S, i, 23) * 20;
    const fade = Math.sin(Math.PI * f) ** 1.5;
    for (let s = 0; s < 4; s++) {
      const u = Math.max(0, f - s * 0.11), y = -3 - u * rise, curl = 5 * Math.sin(TAU * (u * 1.1 + rand(S, i, 24)));
      out.push({ x: x0 + curl + u * 10, y, r: 3 + u * 6, k: 0.42 * fade * (1 - s * 0.18) * (1 - u * 0.55) });
    }
  }
  return out;
}

// 안개 속 금빛 티끌: 옆으로 흘러가며 정수 번 깜빡인다
function motes(p, t, S, C) {
  const n = 8, q = clip(p, meta);
  for (let i = 0; i < n; i++) {
    const f = wrap(t / D + rand(S, i, 31), 1), x = wrap(((i + 0.7 * rand(S, i, 32)) / n) * W + f * 20, W), y = -4 - rand(S, i, 33) * 26 - f * 5;
    const tw = Math.sin(TAU * (2 * (t / D) + rand(S, i, 34))), k = Math.min(1, f * 5, (1 - f) * 5) * Math.max(0, tw);
    if (k < 0.15) continue;
    p.blend(Math.floor(x), Math.floor(y), k > 0.7 ? C[6] : C[5], k);
    for (const dx of [-W, 0, W]) q.glow(Math.floor(x) + 0.5 + dx, Math.floor(y) + 0.5, 4, C[5], 0.2 * k);
  }
}
