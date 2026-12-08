// project-rail "반딧불이" 희귀 날씨의 반딧불이 한 마리. 중심은 움직이지 않는다(게임이 개체마다 경로·시간 차를
// 주어 옮기고, 지난 위치에 낮은 알파로 다시 그려 꼬리를 만든다). 한 루프: 한동안 어둡다 → 빠르게 켜진다 →
// 머문다 → 천천히 꺼진다. blink2는 다 꺼진 뒤 짧게 한 번 더 깜빡인다.
// depth 0 먼 것(1px 점과 빛), 1 중간(1~2px 심과 빛), 2 가까운 것(어두운 몸, 떠는 날개, 꼬리 등불, 절정의 십자 반짝임).
// 모양은 pixelfx의 weather/fireflies.js(Sprite Fusion fireflies 각색, MIT, Copyright (c) 2026 Hugo Duprez)를 참고했다.
import { fit, mix } from "../../core/index.js";
import { clip } from "../weather/_lib.js";

export const meta = {
  name: "Firefly",
  desc: "One firefly glowing in place on a 4 s breath (dark, fast glow-up, hold, slow fade); far, mid or near with a dark body, wings and tail lantern; optional double blink.",
  tags: ["weather", "firefly", "night", "glow", "ambient", "loop"],
  size: [32, 32],
  origin: [16, 16],
  duration: 4,
  loop: true,
  fps: 30,
  bg: "sky",
  options: {
    // 어두운 몸 → 라임 금빛 → 옅은 크림
    palette: ["#1a1622", "#5a6a1c", "#a8d23a", "#dcf060", "#f4f8b8", "#fffdea"],
    depth: 2,
    blink2: 0,
  },
};

const D = 4;
// 비대칭 숨: 빠르게 켜지고(0.05), 머물고(0.18), 천천히 꺼진다(0.45). 처음과 끝은 어둡다
const pulse = (v, rise = 0.05, hold = 0.18, fall = 0.45) =>
  v < 0 ? 0 : v < rise ? v / rise : v < rise + hold ? 1 : v < rise + hold + fall ? 1 - (v - rise - hold) / fall : 0;

export function draw(p, t, o) {
  const q = clip(p, meta), C = fit(o.palette, 6), depth = Math.round(o.depth ?? 2), u = t / D;
  let g = pulse(u - 0.12);
  if (o.blink2) g = Math.max(g, 0.8 * pulse(u - 0.85, 0.025, 0.035, 0.09));
  if (depth === 0) {
    if (g < 0.1) return;
    q.dot(0, 0, g > 0.6 ? C[4] : C[3], Math.min(1, g * 1.8));
    q.glow(0.5, 0.5, 6, C[2], 0.5 * g);
    return;
  }
  if (depth === 1) {
    if (g < 0.05) return;
    q.px(0, 0, g > 0.55 ? C[5] : g > 0.2 ? C[3] : C[1]);
    if (g > 0.45) q.px(0, 1, C[2]);
    q.glow(0.5, 0.5, 10, C[2], 0.45 * g);
    q.glow(0.5, 0.5, 4, C[4], 0.5 * g);
    return;
  }
  // 가까운 것: 등불(0,0) 오른쪽에 어두운 몸 2칸, 그 위에서 떠는 날개. 게임이 진행 방향에 맞춰 좌우 반전한다
  const beat = Math.floor(t * 15) % 2, w = Math.max(g, 0.3);
  // 절정의 십자 반짝임(몸이 그 위를 가린다)
  if (g > 0.75) for (const [ex, ey] of [[0, -2], [0, 2], [-2, 0], [2, 0]]) q.dot(-1 + ex, ey, C[3], (g - 0.75) * 4);
  q.px(1, 0, C[0]);
  q.px(2, 0, C[0]);
  q.dot(1, -1 - beat, mix(C[0], C[5], 0.45), 0.25 + 0.35 * w);
  q.dot(2, -1, mix(C[0], C[5], 0.35), (beat ? 0.2 : 0.45) * w);
  q.px(0, 0, g > 0.3 ? C[5] : g > 0.08 ? C[2] : C[1]);
  q.px(-1, 0, g > 0.5 ? C[4] : g > 0.15 ? C[3] : C[1]);
  if (g > 0.6) q.px(-1, 1, C[3]);
  q.glow(0, 0.5, 14, C[2], 0.4 * g);
  q.glow(0, 0.5, 7, C[4], 0.5 * g);
  q.glow(0, 0.5, 3, C[5], 0.5 * g);
}
