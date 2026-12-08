// project-rail: the express engine that passes on the far track (rare sighting). It runs left; the coaches
// (express-coach) follow it end to end and share its 0.8 s loop so every wheel turns in step.
import { clamp, smooth, fit, hex, rand, TAU, WHITE } from "../../core/index.js";
import { beat, wake, cloud, pixelShape } from "../projectiles/_lib.js";

export const meta = {
  name: "Express engine",
  desc: "A streamlined steampunk express engine running left: navy and brass casing, bright headlamp, red driving wheels with churning rods, steam streaming back.",
  tags: ["vehicle", "train", "steam", "smoke", "loop", "rail"],
  size: [136, 58],
  origin: [16, 55],
  duration: 0.8,
  loop: true,
  fps: 15,
  bg: "dark",
  options: {
    palette: ["#0a0914", "#10122a", "#1a1f40", "#263056", "#36457a", "#5466a0"],
    brass: ["#4a2e12", "#7c5520", "#b8862e", "#e0b850", "#fff0a0"],
    wheel: ["#3c0e16", "#7a1a22", "#b4302a", "#e2603c"],
    steel: ["#16141e", "#2c2a38", "#4a4858", "#767486", "#b0aec0"],
    warm: ["#5a2410", "#b85a1a", "#f0a030", "#ffd070", "#fff4c8"],
    smoke: ["#211d2c", "#332d40", "#4a4256", "#655b70", "#857a8e", "#a99eae", "#cfc6d0"],
    speed: 70,
    seed: 4,
  },
};

const D = meta.duration;
const DRIVE = [35, 49, 63]; // driving wheel centres; radius 6, on the rail
const LEAD = [8, 16]; // the leading bogie under the nose, radius 3
const TRAIL = 84; // the trailing wheel under the cab
const STACK = 22; // the smokestack's centre column

// the nose's left edge by row: a rounded bullet top, a sloped pilot below the lamp
function noseEdge(y) {
  const cy = y + 0.5;
  if (cy < -10.5) {
    const q = (cy + 10.5) / 11;
    return 17 - 17 * Math.sqrt(Math.max(0, 1 - q * q));
  }
  return Math.max(0, (y + 7) * 1.3);
}

// the engine's still parts as a palette-letter grid: navy ramp 0-4 (shadow to light), brass a-e, steel s-v,
// window w-z, lamp L, outline o (added round the lot)
const BODY = pixelShape(-2, -30, 100, 31, (set) => {
  const navy = { "-21": "3", "-20": "4", "-19": "3", "-18": "2", "-17": "2", "-16": "2", "-15": "1", "-14": "c", "-13": "1", "-12": "0" };
  // casing and nose
  for (let y = -21; y <= -12; y++) {
    const xl = Math.ceil(noseEdge(y) - 0.35);
    for (let x = xl; x <= 69; x++) {
      let ch = navy[y];
      const e = x - xl;
      // the nose's face turns to the light on its upper rows
      if (x < 17 && ch !== "c") {
        if (y <= -17) ch = e === 0 ? "4" : e < 3 ? "3" : ch;
        else if (y <= -15) ch = e === 0 ? "3" : e < 2 ? "2" : ch;
        else ch = e === 0 ? "2" : ch;
      }
      set(x, y, ch);
    }
  }
  // brass bands round the casing, lit on top
  for (const bx of [31, 45, 59]) for (let y = -21; y <= -12; y++) if (y !== -14) set(bx, y, y <= -19 ? "d" : y <= -16 ? "c" : "b");
  // a brass chevron sweeping down the nose to the lamp
  for (let x = 1; x <= 16; x++) set(x, -14, x < 6 ? "d" : "c");
  // the pilot skirt under the nose
  for (let y = -11; y <= -5; y++) {
    const xl = Math.ceil(noseEdge(y) - 0.35);
    for (let x = xl; x <= 19; x++) set(x, y, y <= -11 ? "1" : y <= -9 ? (x - xl < 1 ? "2" : "1") : "0");
  }
  for (let x = 1; x <= 19; x++) set(x, -8, x < 4 ? "c" : "b"); // a brass rib along the skirt // a brass rib along the skirt
  // running board over the wheels, a brass lip
  for (let x = 18; x <= 70; x++) set(x, -11, "b"), set(x, -10, "0");
  // cylinder and slide bars behind the skirt
  for (let y = -10; y <= -4; y++) for (let x = 20; x <= 26; x++) set(x, y, y === -10 ? "t" : y <= -8 ? "u" : y <= -6 ? "t" : "s");
  for (let y = -10; y <= -4; y++) set(20, y, "v");
  // the cab: flat sides, a roof that overhangs, a warm window
  for (let y = -25; y <= -8; y++) for (let x = 70; x <= 93; x++) set(x, y, y === -14 ? "c" : x === 93 ? (y <= -20 ? "1" : "0") : y <= -24 ? "3" : y <= -20 ? "2" : y <= -12 ? "1" : "0");
  for (let x = 71; x <= 92; x++) set(x, -8, "a"); // the cab's lower edge
  for (let y = -7; y <= -5; y++) set(88, y, "t"), set(89, y, "s"); // the cab step
  set(87, -5, "u"), set(88, -5, "u");
  for (let y = -22; y <= -15; y++) set(85, y, y === -22 ? "d" : "b"); // a brass grab rail
  for (let x = 69; x <= 94; x++) set(x, -27, x < 74 ? "4" : "3"), set(x, -26, "1");
  for (let y = -25; y <= -8; y++) set(70, y, y <= -20 ? "3" : y === -14 ? "c" : "2"); // the cab front edge in the light
  for (let y = -23; y <= -16; y++) for (let x = 75; x <= 82; x++) {
    const edge = y === -23 || y === -16 || x === 75 || x === 82;
    set(x, y, edge ? (y === -23 || x === 75 ? "c" : "b") : y <= -21 ? "y" : y <= -19 ? "x" : "w");
  }
  for (let y = -22; y <= -17; y++) set(78, y, "b"); // the window's mullion
  for (let y = -12; y <= -9; y++) set(93, y, "s"); // the rear coupler plate
  // smokestack: short, in a fairing, a brass lip
  for (let y = -25; y <= -22; y++) for (let x = STACK - 2; x <= STACK + 2; x++) set(x, y, x === STACK - 2 ? "3" : x === STACK + 2 ? "1" : "2");
  for (let x = STACK - 3; x <= STACK + 3; x++) set(x, -26, x <= STACK - 1 ? "d" : "c");
  set(STACK - 1, -26, "e");
  // brass domes, lit top-left
  const dome = (cx, rx, h) => {
    for (let y = -21 - h; y <= -22; y++) {
      const q = (y + 21.5) / (h + 0.5), w = rx * Math.sqrt(Math.max(0, 1 - q * q));
      for (let x = Math.round(cx - w); x <= Math.round(cx + w) - 1; x++) {
        const u = (x + 0.5 - cx) / rx;
        set(x, y, u < -0.3 && y < -22 ? "e" : u < 0.2 ? "d" : u < 0.6 ? "c" : "b");
      }
    }
  };
  dome(38, 4, 3);
  dome(53, 3.5, 2);
  set(64, -22, "c"), set(64, -23, "d"), set(64, -24, "e"); // whistle
  // the headlamp in a brass ring
  set(0, -14, "c"), set(1, -15, "c"), set(1, -13, "b"), set(2, -14, "b");
  set(1, -14, "L");
});

// a spoked wheel at (cx, cy) turned to th: a steel tyre lit top-left, red spokes on a dark well, a counterweight
// across from the crank pin, a brass hub
function wheel(p, cx, cy, r, th, W, S, B, spokes) {
  const ink = hex("#120b14");
  p.shade(cx - r - 1, cy - r - 1, cx + r + 1, cy + r + 1, (x, y) => {
    const dx = x - cx, dy = y - cy, d = Math.hypot(dx, dy);
    if (d > r) return;
    const lit = (-dx - dy) / (d || 1);
    if (d > r - 1) return lit > 0.7 ? S[4] : lit > 0 ? S[3] : lit > -0.6 ? S[2] : S[1];
    if (d < 1.25) return lit > 0 ? B[3] : B[2];
    if (spokes) {
      for (let i = 0; i < spokes; i++) {
        const a = th + (i * TAU) / spokes, ca = Math.cos(a), sa = Math.sin(a);
        if (dx * ca + dy * sa > 0 && Math.abs(dx * sa - dy * ca) < 0.62) return lit > 0.2 ? W[3] : W[2];
      }
      const cw = -(dx * Math.cos(th) + dy * Math.sin(th));
      if (cw > r * 0.38 && d > 2) return W[1];
      return d > r - 2 ? W[0] : ink;
    }
    return lit > 0 ? W[2] : W[1];
  });
  if (!spokes) p.px(cx + Math.cos(th) * 1.4 - 0.5, cy + Math.sin(th) * 1.4 - 0.5, B[3]); // a crank dot shows it rolling
}

export function draw(p, t, o) {
  const N = fit(o.palette, 6), B = fit(o.brass, 5), W = fit(o.wheel, 4), S = fit(o.steel, 5), Y = fit(o.warm, 5), SM = fit(o.smoke, 7);
  const sd = o.seed, ph = t / D, fr = Math.round(t * meta.fps) % Math.round(D * meta.fps);
  const th = -ph * TAU + 0.4; // turning anticlockwise: rolling left
  const left = -meta.origin[0], right = meta.size[0] - meta.origin[0], top = -meta.origin[1];

  // steam: puffs blown up out of the stack, streaming back over the cab, swelling, thinning and fading
  const list = [];
  beat(t, D, 20, sd + 1, (r) => r.range(1.0, 1.3), (age, life, r) => {
    const [x, y] = wake(STACK + r.range(-0.5, 0.5), -26, r.range(-6, 6), -r.range(55, 80), age, -o.speed, r.range(2.4, 3.2), 0);
    const k = age / life, rise = 3 * age * age, sway = Math.sin(age * 3 + r.range(0, TAU)) * age * 1.5;
    const rad = r.range(2.2, 2.8) + (r.chance(0.3) ? r.range(9, 11) : r.range(4.5, 7.5)) * (1 - Math.exp(-2.4 * age));
    const yy = Math.max(top + rad + 1, y - rise + sway);
    const a = Math.min(1, 0.4 + age * 12) * Math.pow(1 - k, 1.3) * 0.75 * (1 - smooth(right - 30, right - 2, x + rad));
    if (a > 0.02) list.push({ x, y: yy, r: rad, a, b: clamp(1 - k * 0.7 + r.range(-0.08, 0.08)), w: 0 });
  });
  cloud(p, list, SM, SM, { dens: 1.2, lit: 1.8 });

  // the leading bogie and trailing wheel sit behind the skirt and cab
  for (const lx of LEAD) wheel(p, lx, -3, 3, th * 2, W, S, B, 0);
  wheel(p, TRAIL, -3.5, 3.5, th * 1.7, W, S, B, 0);
  p.sprite(BODY.rows, {
    o: N[0], 0: N[1], 1: N[2], 2: N[3], 3: N[4], 4: N[5],
    a: B[0], b: B[1], c: B[2], d: B[3], e: B[4],
    s: S[1], t: S[2], u: S[3], v: S[4],
    w: Y[1], x: Y[2], y: Y[3], L: WHITE,
  }, BODY.x0, BODY.y0);

  // driving wheels in front of the casing, then the rods
  for (const cx of DRIVE) wheel(p, cx, -6, 6, th, W, S, B, 5);
  const rc = 3.2, pin = (cx) => [cx + Math.cos(th) * rc, -6 + Math.sin(th) * rc];
  const [p0x, p0y] = pin(DRIVE[0]), [p2x] = pin(DRIVE[2]);
  p.rect(Math.round(p0x), Math.round(p0y) - 1, Math.round(p2x) - Math.round(p0x) + 1, 2, S[3]);
  p.line(Math.round(p0x), Math.round(p0y) - 1, Math.round(p2x), Math.round(p0y) - 1, S[4]);
  const [mx, my] = pin(DRIVE[1]), hx = mx - Math.sqrt(Math.max(0, 22 * 22 - (my + 7) * (my + 7)));
  p.line(27, -7, Math.round(hx), -7, S[4]); // piston rod
  p.rect(Math.round(hx) - 1, -8, 3, 3, S[2]); // crosshead
  p.px(Math.round(hx) - 1, -8, S[4]);
  p.line(Math.round(hx), -7, Math.round(mx), Math.round(my), W[2]); // main rod, painted
  for (const cx of DRIVE) { const [qx, qy] = pin(cx); p.px(Math.round(qx), Math.round(qy), B[4]); }

  // sparks now and then where the wheels bite the rail, flung back and dropping
  beat(t, D, 4, sd + 7, (r) => r.range(0.12, 0.22), (age, life, r) => {
    if (r.next() < 0.35) return;
    const k = 1 - age / life, x0 = DRIVE[r.int(0, 2)] + r.range(-2, 2);
    const x = x0 + r.range(30, 70) * age, y = -0.5 - r.range(10, 30) * age + 160 * age * age;
    const c = k > 0.6 ? Y[4] : k > 0.3 ? Y[3] : Y[2];
    p.px(x, Math.min(y, 1.5), c);
    p.px(x - 1, Math.min(y, 1.5), Y[1]);
    p.glow(x, y, 3, Y[3], 0.4 * k);
  });

  // light: the headlamp's hot core and halo, a short cone ahead fading out, the cab's warm window
  p.glow(1.5, -13.5, 6, Y[4], 0.5);
  p.glow(1.5, -13.5, 12, Y[3], 0.22);
  p.shade(left, -22, 1, -4, (x, y, out) => {
    const u = 1.5 - x, v = Math.abs(y + 13.5);
    if (u < 0) return;
    const w = 1.5 + u * 0.32;
    if (v > w) return;
    out.l = Y[3];
    out.k = 0.3 * (1 - smooth(0, -left - 1, u)) * (1 - 0.5 * v / w);
  });
  const flick = 0.9 + 0.1 * rand(fr, sd, 3);
  p.glow(78.5, -19.5, 7, Y[3], 0.32 * flick);
  p.glow(4, -13.5, 3, WHITE, 0.3);
}
