// project-rail "유성우" 희귀 날씨의 유성 하나(한 번 재생). 게임이 하늘 여러 곳에 이것을 뿌린다. 오른쪽 위에서
// 들어와 왼쪽 아래로 같은 복사점 방향(수평 아래 약 34도)으로 타 내려가고, 머리는 흰빛, 꼬리는 흰빛 → 옅은 금빛
// → 장밋빛 → 보랏빛으로 식는다. 지나간 자리에는 살짝 비틀리며 보랏빛으로 사라지는 흔적(train)이 남는다.
// big: 더 밝고 길고, 끝에서 십자 섬광과 함께 3~5조각으로 부서져 흩어진다.
// 흔적·색 단계 기법은 pixelfx의 weather/shooting-stars.js(Sprite Fusion sparkle 각색, MIT,
// Copyright (c) 2026 Hugo Duprez)를 참고했다.
import { fit, rand, at, TAU, WHITE, sparkle } from "../../core/index.js";
import { clip } from "../weather/_lib.js";

export const meta = {
  name: "Meteor",
  desc: "One meteor of a shower: a white-hot head burns down-left trailing gold, rose and violet, leaving a twisting train; big ones flare and break into fragments.",
  tags: ["weather", "meteor", "shooting star", "night", "sky", "oneshot"],
  size: [220, 120],
  origin: [212, 6],
  duration: 2.4,
  loop: false,
  fps: 30,
  bg: "sky",
  options: {
    // 보랏빛 → 장밋빛 → 살구 → 옅은 금빛 → 흰빛
    palette: ["#3a1e5a", "#7a3a8a", "#e0607a", "#ffa86a", "#ffe6a8", "#ffffff"],
    seed: 3,
    big: 0,
  },
};

const A = (34 * Math.PI) / 180, CA = -Math.cos(A), SA = Math.sin(A), NX = -SA, NY = CA;
const END = 2.3; // 이때까지 모든 빛이 꺼진다

export function draw(p, t, o) {
  const q = clip(p, meta), S = o.seed, C = fit(o.palette, 6), big = o.big ? 1 : 0;
  const R = (n) => rand(S, 17, n);
  // 길이·속도·비틀림은 seed로, 방향은 고정
  const len = big ? 150 + R(1) * 14 : 96 + R(1) * 44, life = big ? 0.72 + R(2) * 0.08 : 0.5 + R(2) * 0.16, v = len / life;
  const twF = 0.06 + R(3) * 0.06, twP = R(4) * TAU, twA = big ? 2.5 + R(5) * 2 : 1.2 + R(5) * 1.6, s = big ? 1.4 : 0.8;
  const pos = (d) => [CA * d, SA * d];
  const burn = Math.min(t, life), head = v * burn;

  train(q, t, S, C, v, life, head, twF, twP, twA, s, big);
  if (t < life) headAndTail(q, t, C, v, life, head, s, big);
  if (big) breakup(q, t, S, C, v, life, pos);
}

// 흔적: 지나간 길 전체가 남아 조금씩 넓어지고 비틀리며 장밋빛에서 보랏빛으로 식어 사라진다
function train(q, t, S, C, v, life, head, twF, twP, twA, s, big) {
  const fadeT0 = life, fadeT1 = END - 0.05;
  const K = t < fadeT0 ? 1 : 1 - (t - fadeT0) / (fadeT1 - fadeT0);
  if (K <= 0) return;
  for (let d = 2; d < head; d += 1) {
    const passed = t - d / v;
    if (passed < 0.1) continue;
    const env = Math.sin((Math.PI * d) / (head + 4)) ** 0.6, g = K * Math.min(1, (passed - 0.1) * 5) * env * (big ? 0.95 : 0.7) * (1 - Math.min(0.45, passed * 0.3));
    if (g < 0.05) continue;
    const tw = Math.sin(d * twF + twP + passed * 1.3) * Math.min(twA, passed * 3.5);
    const x = CA * d + NX * tw - passed * 2.5, y = SA * d + NY * tw + passed * 1.5;
    // 밝기가 떨어질수록 색 단계를 한 칸씩 내린다(부드러운 그라데이션 대신)
    const c = passed < 0.3 && g > 0.6 ? C[3] : g > 0.5 && passed < 0.9 ? C[2] : C[1];
    q.dot(x, y, c, Math.min(1, g * 1.25));
    if (big && g > 0.5 && passed < 1) q.dot(x + NX, y + NY, C[1], (g - 0.5) * 1.2);
    if (d % 4 === 0) q.glow(x, y, 5 + passed * 4, passed < 0.5 ? C[2] : C[1], 0.12 * g * s);
  }
}

// 머리와 꼬리: 빠르게 밝아지고, 머무르고, 끝에서 타 버린다. 꼬리는 흰빛에서 보랏빛으로 식는다
function headAndTail(q, t, C, v, life, head, s, big) {
  const u = t / life, k = Math.min(1, u * 5) * (u > 0.78 ? Math.max(0, 1 - (u - 0.78) / 0.22) : 1);
  if (k <= 0) return;
  const hx = CA * head, hy = SA * head, L = Math.min(head, (big ? 60 : 40) * Math.min(1, u * 3 + 0.2) * (0.5 + 0.5 * k));
  const ramp = [WHITE, C[4], C[3], C[2], C[1]];
  for (let d = 0; d <= L; d += 0.5) {
    const w = d / L, x = hx - CA * d, y = hy - SA * d;
    q.dot(x, y, at(ramp, w * 0.99), k * (w < 0.55 ? 1 : (1 - w) / 0.45));
    // 큰 유성은 꼬리 앞쪽이 두 줄 굵기
    if (big && w < 0.45) q.dot(x - NX * 0.9, y - NY * 0.9, w < 0.15 ? C[4] : C[3], k * (1 - w / 0.45));
  }
  q.px(hx, hy, WHITE);
  if (big) (q.px(hx - 1, hy, WHITE), q.px(hx, hy - 1, C[4]));
  else if (k > 0.6) q.px(hx + 1, hy - 1, C[4]);
  q.glow(hx, hy, 7 + 7 * s, C[4], 0.42 * k);
  q.glow(hx, hy, 3, WHITE, 0.4 * k);
  q.glow(hx - CA * L * 0.35, hy - SA * L * 0.35, 8 + 6 * s, C[3], 0.18 * k);
}

// 큰 유성의 끝: 짧은 십자 섬광, 그리고 3~5조각이 앞으로 이어 날아가며 식어 사라진다
function breakup(q, t, S, C, v, life, pos) {
  const t0 = life * 0.84, dur = 0.7;
  if (t < t0 || t > t0 + dur) return;
  const f = (t - t0) / dur, [fx, fy] = pos(v * t0);
  if (f < 0.32) {
    const e = Math.sin((Math.PI * f) / 0.32);
    sparkle(q, fx, fy, Math.round(2 + 6 * e), C[4], C[3], 0.45 * e);
    q.glow(fx, fy, 30, C[3], 0.35 * e);
  }
  const n = 3 + Math.floor(rand(S, 23, 0) * 3);
  for (let j = 0; j < n; j++) {
    const R = (m) => rand(S, 23, j + 1, m), da = (j / (n - 1) - 0.5) * 0.7 + (R(1) - 0.5) * 0.15, sp = v * (0.3 + R(2) * 0.3), life2 = 0.45 + R(3) * 0.3;
    const tt = t - t0, g = 1 - tt / life2;
    if (g <= 0) continue;
    const dx = -Math.cos(A + da), dy = Math.sin(A + da), dd = sp * tt * (1 - tt / (life2 * 2.2));
    const x = fx + dx * dd, y = fy + dy * dd, L = (6 + 8 * R(4)) * (0.4 + 0.6 * g) + 2;
    for (let d = 0; d <= L; d += 0.5) {
      const w = d / L;
      const c = w < 0.3 ? C[4] : w < 0.65 ? C[3] : C[2];
      if (w < 0.5 && g > 0.35) q.px(x - dx * d, y - dy * d, c);
      else q.dot(x - dx * d, y - dy * d, c, g * (1 - w * 0.6) * 1.3);
    }
    q.px(x, y, g > 0.55 ? WHITE : g > 0.25 ? C[4] : C[3]);
    q.glow(x, y, 5 + 3 * g, C[3], 0.35 * g);
    q.glow(x - dx * L * 0.5, y - dy * L * 0.5, 4, C[2], 0.15 * g);
  }
}
