// 노을빛 철새 떼의 한 마리. 게임이 V자 편대로 15마리쯤 프레임을 어긋나게 그려 왼쪽으로 날린다.
// 제자리에서 왼쪽을 보고 날갯짓 두 번(위, 중간, 아래, 중간) 뒤 짧게 활공한다. 몸은 어두운 자두·남색 실루엣,
// 날개와 등의 윗변에만 노을빛 1px 테두리가 걸린다. 기법은 critters/bird.js(포즈 보간, 내려칠 때 몸이 뜸)에서 빌렸다.
// 새는 살짝 아래에서 본 3/4 시점: 날개를 수평으로 펴면 가까운 날개는 화면 아래로, 먼 날개는 위로 보인다.
import { fit, lerp, wrap, ease, smooth } from "../../core/index.js";
import { Grid } from "../critters/_lib.js";

export const meta = {
  name: "Sunset bird",
  desc: "A bird of a migrating flock at sunset: a slender dark plum silhouette facing left, two wingbeats and a short glide, a thin orange-gold rim of backlight on its wings and back.",
  tags: ["critter", "bird", "flying", "silhouette", "sunset", "loop", "rail"],
  size: [48, 40],
  origin: [24, 20],
  duration: 1.2,
  loop: true,
  fps: 30,
  bg: "dark",
  options: {
    // 실루엣: 가장 어두운 그늘 .. 몸통 윗면
    palette: ["#0c0716", "#1a0f28", "#271838", "#382349", "#4b2e58"],
    // 노을 역광: 짙은 주황 .. 금빛 .. 가장 밝은 끝
    rim: ["#8e3a34", "#d8683a", "#ffa84a", "#ffe09a"],
    seed: 1,
  },
};

const D = meta.duration, DEG = Math.PI / 180;
const GRID = new Grid(-24, -20, 48, 40);
// 새는 왼쪽으로 날며 몸을 YAW만큼 저쪽으로 틀고(등 쪽이 조금 보임), 우리는 아래(PITCH)에서 올려다본다.
// 그래서 날개를 펴면 가까운 날개는 왼쪽(앞)으로, 먼 날개는 오른쪽 뒤로 뻗어 날개폭이 가로로 읽힌다.
const L = 19, YAW = -22 * DEG, PITCH = 22 * DEG;
const SY = Math.sin(YAW), CY = Math.cos(YAW), SP = Math.sin(PITCH), CP = Math.cos(PITCH);
// 3D(x 오른쪽, y 위, z 우리 쪽) -> 화면(x, 아래 +)
const proj = (x, y, z) => [x, -y * CP + z * SP];

// 날갯짓 두 번(0..FLAP)과 활공. 각도(위 +)와 접힘(올릴 때 손목이 접혀 끝이 뒤로 빠짐).
// 키 포즈: 위 47°, 중간 0°, 아래 -40°, 중간. 내려치기가 빠르고 올리기가 느리다.
const FLAPS = 2, FLAP = 0.84, UP = 47, DOWN = -40, GLIDE = 16;
function wing(t) {
  t = wrap(t, D);
  if (t < FLAP) {
    const u = ((t / FLAP) * FLAPS) % 1;
    if (u < 0.42) {
      const k = ease.inOutSine(u / 0.42);
      return { a: lerp(UP, DOWN, k) * DEG, fold: 0, down: true };
    }
    const k = ease.inOutSine((u - 0.42) / 0.58);
    return { a: lerp(DOWN, UP, k) * DEG, fold: Math.sin(Math.PI * k), down: false };
  }
  // 활공: 위에서 내려와 거의 수평으로 펴고 버티다가 다시 위로
  const g = (t - FLAP) / (D - FLAP), into = smooth(0, 0.35, g), out = smooth(0.72, 1, g);
  return { a: lerp(lerp(UP, GLIDE, into), UP, out) * DEG, fold: 0, down: false };
}
// 내려칠 때 몸이 1px쯤 뜨고, 활공 동안 살짝 가라앉는다
function lift(t) {
  t = wrap(t, D);
  let y = 0;
  for (let k = 0; k < 4; k++) if (wing(t - k * 0.03).down) y -= 0.3;
  if (t >= FLAP) y += 1.1 * Math.sin(Math.PI * ((t - FLAP) / (D - FLAP)));
  return y;
}

// 날개 평면형: [날개 길이 방향 0..1, 시위 방향(뒤 +) px]. 앞전은 손목에서 앞으로 나왔다가 뾰족한 끝으로 휜다.
const LEAD = [[0, -2.5], [0.36, -3.6], [0.62, -2.2], [0.84, 0.2], [1, 3.4]];
const TRAIL = [[0.9, 3.8], [0.66, 4.4], [0.34, 5.6], [0, 4.5]];
const SH = [-1, -1.2];
function wingPoly(w, side) {
  // 날개 축(가까운 쪽 side 1): 수평 성분은 몸에 수직, 수직 성분은 각도
  const c = Math.cos(w.a), s = Math.sin(w.a);
  const ax = side * SY * c, ay = s, az = side * CY * c;
  const span = L * (1 - 0.22 * w.fold);
  return [...LEAD, ...TRAIL].map(([u, v]) => {
    v += w.fold * 4 * u * u;
    // 뒤쪽 방향 B = (cos yaw, 0, -sin yaw)
    const [px, py] = proj(u * span * ax + v * CY, u * span * ay, u * span * az - v * SY);
    return [SH[0] + px, SH[1] + py];
  });
}

// 다각형을 칸마다 부위 표시(tag)와 함께 칠한다: 역광 색을 부위별로 고르기 위해서다
function fill(g, pts, c, tag) {
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
  for (const [x, y] of pts) (x0 = Math.min(x0, x)), (x1 = Math.max(x1, x)), (y0 = Math.min(y0, y)), (y1 = Math.max(y1, y));
  g.shade(x0, y0, x1, y1, (x, y, o) => {
    let inside = false;
    for (let i = 0, j = pts.length - 1; i < pts.length; j = i++) {
      const [xi, yi] = pts[i], [xj, yj] = pts[j];
      if (yi > y !== yj > y && x < ((xj - xi) * (y - yi)) / (yj - yi) + xi) inside = !inside;
    }
    o.t = tag;
    return inside ? (typeof c === "function" ? c(x, y) : c) : 0;
  });
}
const FAR = 1, TAIL = 2, BODY = 3, HEAD = 4, NEAR = 5;

function bird(g, C, w) {
  g.clear();
  // 먼 날개: 몸 뒤, 가장 어두운 그늘
  fill(g, wingPoly(w, -1), C[1], FAR);
  // 짧은 쐐기 꼬리, 끝이 살짝 갈라진다
  fill(g, [[4, -1.6], [9.5, -1.4], [8.4, -0.3], [9.5, 0.9], [4, 1]], C[1], TAIL);
  // 가는 몸통: 가슴이 두툼하고 꼬리로 가늘어진다. 윗면 한 단 밝게.
  const inBody = (x, y) => ((x + 0.5) / 6.5) ** 2 + ((y + 0.3) / (x < -0.5 ? 2.4 : 2.1)) ** 2 <= 1;
  const inHead = (x, y) => (x + 7.6) ** 2 + (y + 1.3) ** 2 <= 1.9 ** 2;
  g.shade(-11, -5, 7, 3, (x, y, o) => {
    if (inHead(x, y)) return (o.t = HEAD), C[3];
    if (!inBody(x, y)) return 0;
    o.t = BODY;
    return y < -1.2 ? C[3] : C[2];
  });
  fill(g, [[-9, -2.1], [-12.5, -1.1], [-9, -0.6]], C[2], HEAD);
  // 가까운 날개: 앞전 쪽 띠가 조금 밝고 뒷전으로 어두워진다
  const wp = wingPoly(w, 1);
  const [ax, ay] = wp[1], [bx, by] = wp[4];
  fill(g, wp, (x, y) => {
    const dx = bx - ax, dy = by - ay, n = Math.hypot(dx, dy) || 1, d = Math.abs(((x - ax) * dy - (y - ay) * dx) / n);
    return d < 1.6 ? C[4] : C[3];
  }, NEAR);
}

// 역광: 위가 비어 있는 칸(윗변)에만 노을빛 1px을 건다. 머리와 앞전이 가장 밝고, 등과 꼬리로 갈수록 식는다.
// 아래가 비어 있는 칸은 가장 어두운 그늘로 실루엣을 닫는다.
function rim(g, C, R) {
  const filled = (x, y) => g.get(x, y) !== 0;
  const hits = [];
  for (let y = g.y0; y < g.y0 + g.h; y++)
    for (let x = g.x0; x < g.x0 + g.w; x++) {
      if (!filled(x, y)) continue;
      const tag = g.tagAt(x, y);
      // 윗변, 그리고 왼쪽 위가 트인 왼쪽 변(가파른 앞전이 점선으로 끊기지 않게)
      const top = !filled(x, y - 1);
      if (top || (!filled(x - 1, y) && !filled(x - 1, y - 1) && tag !== BODY)) {
        let k = 1;
        if (tag === HEAD) k = 3;
        else if (tag === TAIL) k = 0;
        else if (tag === BODY) k = x < -3 ? 2 : x < 3 ? 1 : 0;
        else if (tag === NEAR) k = x < SH[0] ? 2 : 1;
        else if (tag === FAR) k = x < SH[0] + 4 ? 1 : 0;
        hits.push([x, y, top ? k : Math.max(0, k - 1)]);
      } else if (!filled(x, y + 1)) hits.push([x, y, -1]);
    }
  for (const [x, y, k] of hits) g.set(x, y, k < 0 ? C[0] : R[k], 1, g.tagAt(x, y));
}

export function draw(p, time, o) {
  const t = wrap(time, D), C = fit(o.palette, 5), R = fit(o.rim, 4), w = wing(t), y = Math.round(lift(t));
  const g = GRID;
  bird(g, C, w);
  rim(g, C, R);
  // 눈에 걸린 작은 노을빛
  g.set(-8, -2, R[3]);
  g.draw(p, 1, 0, y);
  // 머리와 등을 스치는 아주 약한 노을 빛
  p.glow(-5, y - 3, 9, R[1], 0.12);
}
