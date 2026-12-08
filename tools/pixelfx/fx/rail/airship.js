// 황동 비행선 편대의 한 척. 게임이 3척을 하늘에 띄워 오른쪽으로 천천히 날리고 위아래 흔들림도 게임이 준다.
// 여기서는 제자리에서 도는 것만: 뒤 프로펠러, 꼬리 뒤로 나부끼는 깃발 줄, 흔들리는 두 등불, 굴뚝에서 뒤로 흩어지는 증기.
// 기낭은 왼쪽 위에서 빛을 받는 회전체로 칸마다 법선을 구해 딱 끊긴 황동 단계로 칠한다(lightning/tesla-coil의 금속 음영 방식).
// small = 1이면 호위선: 같은 그림을 70% 치수로 다시 그린다(픽셀을 줄여 뽑지 않는다).
import { fit, hex, mix, clamp, wrap, TAU } from "../../core/index.js";

export const meta = {
  name: "Brass airship",
  desc: "A steampunk dirigible cruising right: a riveted brass envelope lit from the upper left, red band, glowing gondola windows, spinning propeller, bunting, swaying lanterns, steam.",
  tags: ["vehicle", "airship", "steampunk", "brass", "sky", "loop", "rail"],
  size: [150, 90],
  origin: [84, 40],
  duration: 2,
  loop: true,
  fps: 30,
  bg: "dark",
  options: {
    // 황동: 가장 어두운 그늘 .. 크림빛 하이라이트
    palette: ["#1c1218", "#36221f", "#583722", "#83552b", "#ad7b35", "#d2a64e", "#ead08a", "#fbefc6"],
    // 붉은 띠
    band: ["#240a10", "#461218", "#6e1a1c", "#9c2a24", "#c84a34", "#ea7a50"],
    // 곤돌라 나무 몸체
    wood: ["#160c12", "#28161c", "#3c2226", "#563230"],
    // 창과 등불의 불빛: 짙은 호박 .. 흰빛에 가까운 노랑
    glow: ["#8a3a18", "#d8702a", "#ffaa44", "#ffd884", "#fff4d0"],
    small: 0,
    seed: 1,
  },
};

const D = meta.duration;
const norm = (v) => { const n = Math.hypot(...v); return v.map((c) => c / n); };
const L3 = norm([-0.5, -0.72, 0.48]);
const H3 = norm([L3[0], L3[1], L3[2] + 1]);

export function draw(p, time, o) {
  const t = wrap(time, D), S = o.small ? 0.7 : 1, R = (v) => Math.round(v * S);
  const C = fit(o.palette, 8), Rb = fit(o.band, 6), W = fit(o.wood, 4), G = fit(o.glow, 5);
  // ---- 기낭 모양: 앞(오른쪽)은 둥글고 꼬리는 길게 빠진다
  const A = 52 * S, B = 16 * S;
  const rad = (x) => {
    const u = x / A;
    if (u >= 1 || u <= -1) return 0;
    return u > 0 ? B * Math.pow(1 - Math.pow(u, 2.3), 1 / 2.3) : B * Math.pow(1 - Math.pow(-u, 1.65), 1 / 1.65);
  };
  const inEnv = (x, y) => Math.abs(y) < rad(x);
  // 칸 중심의 법선과 왼쪽 위 빛으로 밝기 단계를 정한다
  const lit = (x, y) => {
    const r = rad(x), ny = clamp(y / r, -1, 1), nz = Math.sqrt(1 - ny * ny), s = (rad(x + 0.5) - rad(x - 0.5)) * 1.6;
    const N = norm([-s, ny, nz]);
    const dif = Math.max(0, N[0] * L3[0] + N[1] * L3[1] + N[2] * L3[2]);
    const spec = Math.pow(Math.max(0, N[0] * H3[0] + N[1] * H3[1] + N[2] * H3[2]), 40);
    return { dif, spec, ny };
  };
  // 밝기 -> 황동 단계: 그늘을 넓게, 크림빛은 위쪽 좁은 띠에만
  const step = (dif, spec) => (spec > 0.62 ? 7 : spec > 0.3 ? 6 : clamp(Math.floor(Math.pow(dif, 1.2) * 5.4) + 1, 1, 5));
  // 이음매: 둘레 늑골(세로)과 길이 방향 판 이음(위아래로 휘는 선)
  const ribs = [];
  for (let x = -A + 9 * S; x < A - 4 * S; x += 9.5 * S) ribs.push(Math.round(x));
  const bandX0 = R(14), bandX1 = R(21), capX = Math.round(A - 6 * S), tailCap = Math.round(-A + 4 * S);

  // ---- 뒤쪽부터: 깃발 줄(위 지느러미 끝에서 뒤로)
  bunting(p, t, S, [R(-49), R(-23)], C, Rb);
  // ---- 위·아래 꼬리 지느러미
  for (const sgn of [-1, 1]) fin(p, S, sgn, rad, C, Rb);

  // ---- 의장: 기낭 아래에서 곤돌라 지붕으로 내려오는 줄
  const gx0 = R(-17), gx1 = R(17), gy = R(22);
  for (const [ax, bx] of [[-24, -16], [-10, -10], [4, 4], [16, 14], [25, 16]]) {
    const X = Math.round(ax * S), Y = Math.round(rad(ax * S)) - 1;
    p.line(X, Y, Math.round(bx * S), gy - 2, (u) => (u < 0.4 ? C[3] : C[2]));
  }

  // ---- 기낭
  p.shade(-A - 1, -B - 2, A + 1, B + 2, (x, y) => {
    if (!inEnv(x, y)) {
      // 바깥 1px 테두리: 빛을 받는 위쪽은 짙은 황동, 나머지는 가장 어둡게
      if (inEnv(x + 1, y) || inEnv(x - 1, y) || inEnv(x, y + 1) || inEnv(x, y - 1)) return y < -B * 0.35 && x < A * 0.3 ? C[2] : C[0];
      return 0;
    }
    const { dif, spec, ny } = lit(x, y), xi = Math.floor(x), yi = Math.floor(y);
    let k = step(dif, spec);
    // 아래쪽 가장자리: 창빛·등불을 받은 따뜻한 반사광 한 줄
    const bounce = ny > 0.8 && !inEnv(x, y + 1.5);
    // 붉은 띠와 금 테두리, 띠 위 리벳
    if (xi >= bandX0 && xi <= bandX1) {
      const kb = clamp(Math.floor(Math.pow(dif, 1.2) * 5.2 + spec * 1.5), 0, 5);
      if (xi === bandX0 || xi === bandX1) return C[clamp(k + 1, 2, 7)];
      if ((xi === bandX0 + 1 || xi === bandX1 - 1) && yi % 3 === 0) return C[clamp(k, 2, 6)];
      return bounce ? Rb[2] : Rb[kb];
    }
    // 코 캡과 꼬리 캡: 어두운 이음 고리
    if (xi === capX || xi === tailCap) return C[Math.max(1, k - 2)];
    if (xi > capX) k = Math.min(7, k + (k >= 2 ? 1 : 0));
    // 늑골: 한 단 어둡고, 밝은 쪽에는 리벳이 박힌다
    for (const rx of ribs)
      if (xi === rx) return yi % 3 === 0 && k >= 3 ? C[Math.min(7, k + 1)] : C[Math.max(1, k - 1)];
    // 길이 방향 판 이음 두 줄
    for (const s of [-0.55, 0.25]) if (Math.abs(y - s * rad(x)) < 0.5) return C[Math.max(1, k - 1)];
    if (bounce && k <= 2) return C[3];
    if (k === 1 && ny > 0.35) return C[1];
    return C[k];
  });
  // 기낭 위 하이라이트의 아주 약한 빛
  p.glow(-12 * S, -11 * S, 24 * S, C[6], 0.07);

  // ---- 옆 꼬리 지느러미(우리 쪽으로 뻗은 수평판): 기낭 앞에
  sideFin(p, S, C);
  // ---- 뒤 프로펠러
  propeller(p, t, S, -A, C);
  // ---- 곤돌라(굴뚝 포함)와 굴뚝 증기
  const pipe = gondola(p, t, S, gx0, gx1, gy, C, W, G);
  steam(p, t, S, pipe[0], pipe[1]);
  // ---- 등불 두 개: 기낭 앞쪽 아래와 곤돌라 고물 용골 밑에 매달려 흔들린다
  lantern(p, t, S, 33 * S, rad(33 * S) - 0.5, 7 * S + 2, 0.37, C, G);
  lantern(p, t, S, gx0 + R(4), gy + Math.max(5, R(7)) + Math.max(2, R(4)) + 2, 4 * S + 1, 0, C, G);
  // ---- 코의 항해등: 1초에 한 번 깜빡
  const blink = wrap(t, 1) < 0.18, nx = Math.round(A - 1);
  p.px(nx, -1, blink ? G[4] : G[1]);
  if (blink) p.glow(nx + 0.5, -0.5, 6 * S + 2, G[2], 0.4);
  else p.glow(nx + 0.5, -0.5, 3, G[1], 0.15);
}

// ---------------------------------------------------------------- 부품

function fin(p, S, sgn, rad, C, Rb) {
  // 꼬리 지느러미: 황동 테두리 안에 한 단 어두운 판, 판을 가르는 리브, 끝에 붉은 띠. 위는 빛을 받고 아래는 그늘.
  const X0 = -25 * S, X1 = -51 * S, H = (sgn < 0 ? 23 : 19) * S, top = sgn < 0;
  const pts = [[X0, sgn * (rad(X0) - 1.5)], [-44 * S, sgn * H], [X1, sgn * H], [X1, sgn * 3]];
  const lo = top ? 1 : 0;
  // 판
  p.poly(pts, (x, y) => {
    const v = Math.abs(y) / H, u = (X0 - x) / (X0 - X1);
    if (v > 0.8 && u > 0.55) return top ? Rb[4] : Rb[2];
    return top ? (u < 0.5 ? C[4] : C[3]) : u < 0.5 ? C[2] : C[1];
  });
  // 리브 두 개
  for (const k of [0.4, 0.72]) {
    const x = X0 + (X1 - X0) * k, xt = -44 * S + (X1 + 44 * S) * k;
    p.line(x, sgn * (rad(x) + 0.5), xt, sgn * (H - 1), top ? C[5] : C[3]);
  }
  // 테두리: 앞전은 빛을 받아 밝게, 바깥 끝과 뒷전은 어둡게
  p.line(pts[0][0], pts[0][1], pts[1][0], pts[1][1], top ? C[6] : C[3]);
  p.line(pts[1][0], pts[1][1], pts[2][0], pts[2][1], top ? C[7] : C[2]);
  p.line(pts[2][0], pts[2][1], pts[3][0], pts[3][1], top ? C[3] : C[1]);
  p.line(pts[0][0] + 1, pts[0][1] + (top ? 0 : 0), pts[1][0] + 1, pts[1][1], C[0]);
  p.line(pts[1][0], pts[1][1] - sgn, pts[2][0], pts[2][1] - sgn, C[0]);
  p.line(pts[2][0] - 1, pts[2][1] - sgn, pts[3][0] - 1, pts[3][1], C[0]);
  void lo;
}

function sideFin(p, S, C) {
  // 우리 쪽으로 뻗은 수평 꼬리판: 아래에서 올려다본 얇은 쐐기, 앞 윗면이 밝다
  const pts = [[-29 * S, 1], [-44 * S, 4 * S + 1], [-51 * S, 4 * S + 1], [-51 * S, 1]];
  p.poly(pts, (x, y) => (y < 2 + S ? C[4] : C[2]));
  p.line(pts[0][0], 0, pts[3][0], 0, C[6]);
  p.line(pts[1][0], pts[1][1] + 1, pts[2][0], pts[2][1] + 1, C[0]);
  p.line(pts[0][0] + 1, pts[0][1], pts[1][0] + 1, pts[1][1] + 1, C[0]);
}

function propeller(p, t, S, tailX, C) {
  const hx = Math.round(tailX - 5 * S), R = 12 * S, tx = Math.round(tailX);
  // 축
  p.rect(hx, -1, tx - hx + 1, 2, C[2]);
  p.line(hx, -1, tx, -1, C[5]);
  // 회전 자국: 옅은 세로 원판, 끝 쪽이 조금 더 진하다(날개 끝이 가장 빠름)
  for (let y = -Math.round(R); y <= Math.round(R); y++) {
    const e = Math.abs(y + 0.5) / R;
    if (e > 1) continue;
    const a = 0.16 + 0.24 * e * e;
    p.blend(hx - 2, y, C[4], a * 0.8);
    p.blend(hx - 1, y, C[6], a);
    p.blend(hx, y, C[5], a * 0.5);
  }
  // 날개 세 장: 2초에 네 바퀴. 지금 자리는 진하게, 바로 전 두 자리는 옅게(모션 블러)
  const rev = 4;
  for (let g = 2; g >= 0; g--) {
    const ang = (t / D) * rev * TAU - g * 0.3, al = g === 0 ? 1 : g === 1 ? 0.5 : 0.25;
    for (let b = 0; b < 3; b++) {
      const th = ang + (b * TAU) / 3, tip = Math.cos(th) * R, front = Math.sin(th) > 0;
      const n = Math.round(Math.abs(tip)), sg = Math.sign(tip) || 1;
      for (let k = 2; k <= n; k++) {
        const y = sg > 0 ? k - 1 : -k, wide = k > 3 && k < n;
        const c1 = front ? C[5] : C[3], c2 = front ? C[6] : C[2];
        if (al >= 1) {
          p.px(hx - 1, y, k === n ? C[1] : c2);
          if (wide) p.px(hx - 2, y, c1);
        } else {
          p.blend(hx - 1, y, c2, al);
          if (wide) p.blend(hx - 2, y, c1, al);
        }
      }
    }
  }
  // 허브: 뒤로 뾰족한 원뿔
  p.px(hx - 1, -1, C[6]); p.px(hx, -1, C[7]); p.px(hx - 1, 0, C[3]); p.px(hx, 0, C[4]);
  p.px(hx - 2, -1, C[4]); p.px(hx - 2, 0, C[2]); p.px(hx - 3, 0, C[1]); p.px(hx - 3, -1, C[3]);
}

function gondola(p, t, S, x0, x1, y0, C, W, G) {
  const R = (v) => Math.round(v * S), h = Math.max(5, R(7)), y1 = y0 + h, keel = Math.max(2, R(4));
  // 몸체: 어두운 나무, 아래 용골은 뒤로 완만히, 앞(오른쪽)은 뱃머리처럼 둥글게 좁아진다
  const rowL = (y) => (y <= y1 ? x0 : x0 + Math.round(((y - y1) / keel) ** 2 * 6 * S) + 1);
  const rowR = (y) => (y <= y1 ? x1 + (y > y0 + 1 ? 1 : 0) : x1 - Math.round(((y - y1) / keel) ** 1.5 * 10 * S));
  for (let y = y0; y <= y1 + keel; y++) {
    const l = rowL(y), r = rowR(y);
    for (let x = l; x <= r; x++) {
      let c = y === y0 ? W[3] : y > y1 ? (y === y1 + keel ? W[0] : W[1]) : W[2];
      if (x === l && y > y0) c = W[3];
      p.px(x, y, c);
    }
    p.px(l - 1, y, C[0]);
    p.px(r + 1, y, C[0]);
  }
  p.line(rowL(y1 + keel), y1 + keel + 1, rowR(y1 + keel), y1 + keel + 1, C[0]);
  // 지붕: 황동 처마, 난간 기둥, 난간
  p.rect(x0 - 1, y0 - 1, x1 - x0 + 4, 1, C[5]);
  p.line(x0 - 1, y0 - 1, x0 + 6, y0 - 1, C[6]);
  p.px(x1 + 2, y0 - 1, C[3]);
  p.line(x0, y0 - 4, x1, y0 - 4, C[4]);
  for (let x = x0; x <= x1; x += 4) p.line(x, y0 - 3, x, y0 - 2, C[3]);
  // 황동 띠(창 아래)와 용골 위 테
  p.line(x0, y1, x1 + 1, y1, C[4]);
  p.line(x0, y1, x0 + 5, y1, C[6]);
  p.line(rowL(y1 + 2), y1 + 2, rowR(y1 + 2) - 1, y1 + 2, C[2]);
  // 창: 위가 둥근 창틀 안에 따뜻한 불빛, 은은하게 일렁인다(루프 안에서 정수 주기)
  const n = S < 1 ? 3 : 4, span = x1 - x0 - 9, wy = y0 + 2, wh = Math.max(3, R(4));
  for (let i = 0; i < n; i++) {
    const wx = Math.round(x0 + 5 + (span * i) / (n - 1));
    const fl = 0.5 + 0.5 * Math.sin((t / D) * TAU * (2 + i) + i * 1.7);
    p.rect(wx - 1, wy, 4, wh + 1, C[2]);
    p.line(wx, wy - 1, wx + 1, wy - 1, C[3]);
    p.px(wx - 1, wy, C[4]);
    for (let yy = 0; yy < wh; yy++)
      for (let xx = 0; xx < 2; xx++) p.px(wx + xx, wy + yy, yy === 0 ? G[3] : yy === wh - 1 ? G[1] : G[2]);
    p.px(wx, wy, G[4]);
    p.glow(wx + 1, wy + wh / 2, 6 * S + 2, G[2], 0.2 + 0.08 * fl);
    p.glow(wx + 1, wy + wh / 2, 2.5, G[3], 0.22);
  }
  // 뱃머리 전조등
  p.px(x1 + 2, y0 + 2, G[4]);
  p.glow(x1 + 3, y0 + 2.5, 6, G[2], 0.3);
  // 고물 배기관: 몸체 뒤로 빠져나온 황동 관, 끝이 나팔처럼 벌어진다
  const py = y0 + 3, pl = Math.max(3, R(5)), ex = x0 - 1 - pl;
  p.rect(ex, py, pl + 1, 2, C[3]);
  p.line(ex, py, x0 - 1, py, C[5]);
  p.line(ex - 1, py - 1, ex - 1, py + 2, C[4]);
  p.px(ex - 1, py - 1, C[6]);
  p.px(ex - 1, py + 2, C[1]);
  return [ex - 2, py + 0.5];
}

function lantern(p, t, S, ax, ay, len, ph, C, G) {
  // 1초 주기 진자: 2초 루프에 두 번
  const a = 0.3 * Math.sin(TAU * (t + ph));
  const X = ax + Math.sin(a) * len, Y = ay + Math.cos(a) * len;
  p.line(ax, ay, X, Y - 1, C[2]);
  const x = Math.round(X), y = Math.round(Y);
  // 갓, 유리통, 받침
  p.px(x - 1, y, C[5]); p.px(x, y, C[6]); p.px(x + 1, y, C[3]);
  p.px(x - 1, y + 1, C[3]); p.px(x, y + 1, G[4]); p.px(x + 1, y + 1, C[1]);
  p.px(x - 1, y + 2, C[2]); p.px(x, y + 2, G[3]); p.px(x + 1, y + 2, C[1]);
  p.px(x, y + 3, C[3]);
  const fl = 0.85 + 0.15 * Math.sin(TAU * (t * 3 + ph * 7));
  p.glow(x + 0.5, y + 1.5, 9 * S + 3, G[2], 0.3 * fl);
  p.glow(x + 0.5, y + 1.5, 3, G[3], 0.4);
}

function bunting(p, t, S, [fx, fy], C, Rb) {
  // 위 지느러미 끝에서 뒤로 늘어진 깃발 줄: 바람에 물결치고(0.5초·1초 주기), 삼각기가 뒤로 젖혀져 나부낀다
  const len = 28 * S, N = 28;
  const pt = (u) => {
    const wave = Math.sin(TAU * (t / 0.5) - u * 7) * 1.3 * u + Math.sin(TAU * t - u * 4) * 0.8 * u;
    return [fx - u * len, fy + u * 8 * S + u * u * 4 * S + wave];
  };
  const pts = [];
  for (let i = 0; i <= N; i++) pts.push(pt(i / N));
  p.polyline(pts, C[3]);
  const cols = [Rb[4], C[6], Rb[3], C[5]];
  const n = S < 1 ? 3 : 5;
  for (let i = 0; i < n; i++) {
    const u = (i + 0.6) / n, [x, y] = pt(u), [x2, y2] = pt(Math.min(1, u + 3.2 / len));
    const flap = Math.sin(TAU * (t / 0.5) - u * 7 + 1.4), h = Math.max(3, 5 * S), back = 1.5 + flap * 1.3;
    const c = cols[i % cols.length], tipx = (x + x2) / 2 - back, tipy = Math.max(y, y2) + h;
    p.tri(x, y + 1, x2, y2 + 1, tipx, tipy, c);
    // 아래쪽 그늘과 끝 한 칸
    p.line(x2, y2 + 1, tipx, tipy, mix(c, C[0], 0.4));
  }
}

function steam(p, t, S, ex, ey) {
  // 배기관에서 일정한 박자로 나오는 증기 덩이: 뒤(왼쪽)로 밀리며 부풀고 옅어진다.
  // 출생 시각이 정해져 있어 이음매 없이 돈다. 밑면은 남보라 그늘, 윗면은 빛을 받는다.
  const N = 4, LIFE = 1.9, SHADE = hex("#85789a"), MID = hex("#c2b6c8"), LIT = hex("#f2eaea");
  for (let i = 0; i < N; i++) {
    const age = wrap(t - (i * D) / N, D);
    if (age >= LIFE) continue;
    const k = age / LIFE, j = Math.sin(i * 2.3) * 1.5;
    const x = ex - age * 12 * S - age * age * 5 * S;
    const y = ey - (1 - Math.exp(-age * 2.5)) * 3 * S + j * k + age * age * 0.6;
    const r = (1.5 + Math.sqrt(k) * 5.5) * (S < 1 ? 0.75 : 1), a = 0.6 * Math.min(1, age * 7) * Math.pow(1 - k, 1.5);
    // 덩이 하나는 나이 들수록 벌어지는 작은 뭉치 세 개: 밑은 남보라 그늘, 위는 빛을 받는다
    for (let l = 0; l < 3; l++) {
      const ang = i * 2.1 + l * 2.3 + age * 0.8, spread = r * (0.35 + 0.35 * k);
      const lx = x + Math.cos(ang) * spread, ly = y + Math.sin(ang) * spread * 0.7, lr = r * (l === 0 ? 0.75 : 0.58);
      p.disc(lx + 0.3, ly + 0.4, lr, SHADE, a * 0.45);
      p.disc(lx - 0.2, ly - 0.3, lr * 0.78, MID, a * 0.7);
      p.disc(lx - lr * 0.3, ly - lr * 0.4, lr * 0.42, LIT, a * 0.95);
    }
    // 갓 나온 증기는 창빛을 받아 살짝 따뜻하게 빛난다
    if (k < 0.4) p.glow(x, y, r + 2, hex("#ffb070"), 0.12 * (1 - k / 0.4));
  }
}
