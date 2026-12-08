// project-rail: one coach of the express on the far track, drawn end to end behind express-loco. Same livery,
// same 0.8 s loop and the same rolling speed, so its wheels turn in step with the engine's.
import { fit, hex, rand, TAU } from "../../core/index.js";
import { pixelShape } from "../projectiles/_lib.js";

export const meta = {
  name: "Express coach",
  desc: "A passenger coach of the express running left: navy sides banded in brass, a lit roof, a row of warm windows with passengers, two bogies rolling in step.",
  tags: ["vehicle", "train", "loop", "rail"],
  size: [64, 30],
  origin: [0, 28],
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
    seed: 2,
  },
};

const D = meta.duration;
const WIN = [8, 18, 28, 38, 48]; // window left columns, 7 wide
const WHEELS = [10, 17, 46, 53]; // two bogies, radius 3

// the coach as a palette-letter grid: navy 0-4, brass a-e, steel s-v, window w-y, passenger p, outline o
const BODY = pixelShape(0, -28, 64, 29, (set) => {
  // roof: rounded ends, a long highlight on its crown
  for (let x = 7; x <= 56; x++) set(x, -25, x < 30 ? "4" : "3");
  for (let x = 4; x <= 59; x++) set(x, -24, x < 8 ? "3" : x < 44 ? "4" : "3");
  for (let x = 3; x <= 60; x++) set(x, -23, "2");
  for (let x = 3; x <= 60; x++) set(x, -22, "0"); // the eave's shadow
  // sides: lighter high up, darker low, a brass trim line and a brass lower edge
  for (let y = -21; y <= -7; y++) for (let x = 3; x <= 60; x++) {
    const ch = y === -14 ? "c" : y === -8 ? "a" : y <= -17 ? "2" : y <= -11 ? "1" : "0";
    set(x, y, x === 60 && ch !== "c" && ch !== "a" ? (y <= -17 ? "1" : "0") : x === 3 && y <= -15 ? "3" : ch);
  }
  // windows: a brass frame lit top-left, warm glass in hard steps, a passenger in some
  WIN.forEach((wx, i) => {
    for (let y = -21; y <= -15; y++) for (let x = wx; x <= wx + 6; x++) {
      const edge = y === -21 || y === -15 || x === wx || x === wx + 6;
      set(x, y, edge ? (y === -21 || x === wx ? "c" : "b") : y <= -19 ? "y" : y === -18 ? "x" : "w");
    }
    // a head over a pair of shoulders, sitting at a different spot in each window (or no one)
    const who = [2, 0, 4, 1, 3][i];
    if (who) {
      const hx = wx + who;
      set(hx, -19, "p"), set(hx + 1, -19, "p"), set(hx, -18, "p"), set(hx + 1, -18, "p");
      for (let x = hx - 1; x <= hx + 2; x++) if (x > wx && x < wx + 6) set(x, -17, "p"), set(x, -16, "p");
    }
  });
  // doors at both ends: a seam and a brass handle
  for (const dx of [5, 58]) for (let y = -21; y <= -9; y++) if (y !== -14) set(dx, y, "0");
  set(4, -12, "d"), set(59, -12, "d");
  // roof vents
  for (const vx of [16, 34, 50]) set(vx, -26, "t"), set(vx + 1, -26, "s");
  // the gangway bellows at the leading end, ribbed
  for (let y = -20; y <= -9; y++) for (let x = 1; x <= 2; x++) set(x, y, y % 2 ? "s" : x === 1 ? "u" : "t");
  // the underframe and two bogie frames
  for (let x = 6; x <= 57; x++) set(x, -6, "s");
  for (const bx of [8, 44]) for (let x = bx; x <= bx + 11; x++) set(x, -5, x === bx ? "u" : "t");
});

// a small wheel turned to th: a steel tyre lit top-left, a red centre, a brass crank dot that shows it rolling
function wheel(p, cx, cy, r, th, W, S, B) {
  p.shade(cx - r - 1, cy - r - 1, cx + r + 1, cy + r + 1, (x, y) => {
    const dx = x - cx, dy = y - cy, d = Math.hypot(dx, dy);
    if (d > r) return;
    const lit = (-dx - dy) / (d || 1);
    if (d > r - 1) return lit > 0.7 ? S[4] : lit > 0 ? S[3] : lit > -0.6 ? S[2] : S[1];
    return lit > 0 ? W[2] : W[1];
  });
  p.px(cx + Math.cos(th) * 1.4 - 0.5, cy + Math.sin(th) * 1.4 - 0.5, B[3]);
}

export function draw(p, t, o) {
  const N = fit(o.palette, 6), B = fit(o.brass, 5), W = fit(o.wheel, 4), S = fit(o.steel, 5), Y = fit(o.warm, 5);
  // the engine's 6 px driving wheels turn once a loop; these 3 px ones roll at the same speed, twice as fast
  const th = (-(t / D) * TAU + 0.4) * 2;
  p.sprite(BODY.rows, {
    o: N[0], 0: N[1], 1: N[2], 2: N[3], 3: N[4], 4: N[5],
    a: B[0], b: B[1], c: B[2], d: B[3], e: B[4],
    s: S[1], t: S[2], u: S[3], v: S[4],
    w: Y[1], x: Y[2], y: Y[3], p: hex("#2a1220"),
  }, BODY.x0, BODY.y0);
  for (const wx of WHEELS) wheel(p, wx, -3, 3, th, W, S, B);

  // light: each window glows warm, breathing a little out of step with the others
  const fr = Math.round(t * meta.fps) % Math.round(D * meta.fps);
  WIN.forEach((wx, i) => {
    const k = 0.9 + 0.1 * rand(fr, o.seed, i);
    p.glow(wx + 3.5, -18, 6, Y[3], 0.26 * k);
  });
}
