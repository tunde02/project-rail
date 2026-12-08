// project-rail 희귀 날씨 "가랑비"의 고가선 띠. y = 0이 레일 윗면이고, 게임이 이 띠를 레일을 따라 가로로 이어 깐다.
// 레일 위로 떨어지는 빗방울의 작은 왕관 물보라(weather/_lib.js의 crown, weather/rain.js처럼), 가끔 통통 튀는 물방울,
// 레일 바로 위를 흘러가는 아주 옅은 물안개. 모두 x를 타일 폭으로 감싸 그리고, 한 루프에 정수 번 되풀이한다.
import { fit, rand, wrap, hex, TAU } from "../../core/index.js";
import { crown, pass } from "../weather/_lib.js";

export const meta = {
  name: "Rain ground strip (drizzle)",
  desc: "Drizzle landing on a rail line: tiny crown splashes, an odd bouncing droplet and a faint mist wisp drifting just above the rail. Tiles in x.",
  tags: ["weather", "rain", "drizzle", "splash", "tile", "loop"],
  size: [256, 24],
  origin: [0, 18],
  duration: 4,
  loop: true,
  fps: 30,
  bg: "dark",
  options: {
    palette: ["#2a3058", "#3a4470", "#4e5a8a", "#6a78a8", "#8c9ac8", "#b4c2e8", "#dce8ff"],
    mist: "#9aa6d4",
    seed: 3,
  },
};

const W = 256, D = 4, SLANT = -0.2, FALL = 0.07; // 마지막 FALL 초 동안 띠 위쪽에서 떨어져 들어온다

// x를 타일 폭으로 감싸는 painter(crown이 쓰는 px만 바꾼다)
function wrapped(p) {
  const q = Object.create(p);
  q.px = (x, y, c) => p.px(wrap(Math.floor(x), W), y, c);
  q.dot = (x, y, c, a) => p.dot(wrap(Math.floor(x), W), y, c, a);
  q.blend = (x, y, c, a) => p.blend(wrap(Math.floor(x), W), y, c, a);
  return q;
}
function glint(p, x, y, r, c, k) {
  for (let py = Math.floor(y - r); py <= Math.ceil(y + r); py++)
    for (let px = Math.floor(x - r); px <= Math.ceil(x + r); px++) {
      const dx = (px + 0.5 - x) / r, dy = (py + 0.5 - y) / r, d = dx * dx + dy * dy;
      if (d < 1 && py >= -18 && py < 6) p.light(wrap(px, W), py, c, (1 - Math.sqrt(d)) ** 2 * k);
    }
}

export function draw(p, t, o) {
  t = Math.round(t * 3e4) / 3e4;
  const C = fit(o.palette, 7), S = o.seed, q = wrapped(p), col = { hot: C[5], cool: C[3], white: C[6] };
  mist(p, t, S, typeof o.mist === "string" ? hex(o.mist) : o.mist);
  const n = 18;
  for (let i = 0; i < n; i++) {
    const m = 2 + Math.floor(rand(S, i, 1) * 3), dur = D / m, s = (t / D) * m + rand(S, i, 2), k = Math.floor(s), u = s - k;
    const at = (kk) => { const j = wrap(kk, m); return { j, x: ((i + 0.8 * rand(S, i, j, 3)) / n + j * 0.382) * W, size: 0.15 + 0.6 * rand(S, i, j, 4) }; };
    // 이번 낙하: 착지한 지 age초
    const A = at(k), age = u * dur;
    if (crown(q, A.x, 0, age, A.size, col, rand(S, i, A.j, 5)) && age < 0.08) glint(p, A.x, -1, 4, C[5], 0.25 * (1 - age / 0.08));
    // 가끔 물방울 하나가 레일을 따라 두 번 통통 튄다
    if (rand(S, i, A.j, 6) < 0.4) hop(q, A.x, age, rand(S, i, A.j, 7), C);
    // 다음 낙하가 떨어져 들어오는 줄기
    const left = (1 - u) * dur;
    if (left < FALL) {
      const B = at(k + 1), y = -(left / FALL) * 16, len = 5;
      for (let d = len; d >= 0; d--) {
        const yy = y - d;
        if (yy < -18 || yy > -1) continue;
        q.blend(B.x + yy * SLANT, Math.floor(yy), d === 0 ? C[6] : C[4], d === 0 ? 1 : 0.85 - d * 0.12);
      }
    }
  }
}

// 착지 뒤 0.06초에 튀어 올라 두 번 뛰고 레일에 멎는 물방울
function hop(q, x0, age, h, C) {
  const t0 = 0.06, a = age - t0;
  if (a < 0) return;
  const dir = h < 0.5 ? -1 : 1, vx = dir * (14 + 10 * h), hops = [[0.26, 4.5], [0.16, 1.8]];
  let tt = a, x = x0 + dir * 2;
  for (const [T, Hh] of hops) {
    if (tt < T) {
      const v = tt / T, y = -1 - 4 * Hh * v * (1 - v);
      q.px(x + vx * tt, Math.round(y), tt < 0.1 ? C[6] : C[5]);
      return;
    }
    x += vx * T;
    tt -= T;
  }
  // 멎은 뒤 잠깐 남는 작은 물방울
  if (tt < 0.25) q.blend(x, -1, C[4], 1 - tt / 0.25);
}

// 레일 바로 위를 천천히 흘러가는 물안개: 옆으로 긴 덩어리들이 생겨나 흐르다 사라진다(감김, 루프마다 같은 자리)
function mist(p, t, S, c) {
  const B = Array.from({ length: 9 }, (_, i) => {
    const f = wrap(t / D + i / 9 + rand(S, i, 31) * 0.08, 1);
    return { x: rand(S, i, 32) * W + f * 20, y: -3 - rand(S, i, 33) * 2.5, w: 14 + rand(S, i, 34) * 20, h: 1.6 + rand(S, i, 35) * 1.6, bend: (rand(S, i, 36) - 0.5) * 3, k: Math.sin(Math.PI * f) ** 2 };
  });
  pass(p, meta, -10, 1, (x, y, out) => {
    let a = 0;
    for (const b of B) {
      const rx = wrap(x - b.x + W / 2, W) - W / 2, dx = rx / b.w, dy = (y - b.y - b.bend * Math.sin(TAU * (rx / b.w) * 0.35)) / b.h, d = dx * dx + dy * dy;
      if (d < 1) a += (1 - d) * (1 - d) * b.k;
    }
    // 레일 면 아래로는 스며들지 않게
    if (y > 0) a *= 0.3;
    if (a > 0.02) {
      out.c = c;
      out.a = Math.min(0.2, 0.15 * a);
      out.b = 1;
    }
  });
}
