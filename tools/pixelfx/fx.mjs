// project-rail 전용 pixelfx 효과(tools/pixelfx/fx/rail/*.js)를 pixelfx 체크아웃에서 렌더링·검사하고,
// 게임이 읽는 스프라이트 시트(game/assets/fx/*.png + *.json)로 굽는다.
//
//   node tools/pixelfx/fx.mjs render <name> [render.mjs 옵션...]   예: render rain-tile --all
//   node tools/pixelfx/fx.mjs check <name>
//   node tools/pixelfx/fx.mjs sheets [이름 일부]                  SHEETS 표 전체(또는 일부)를 게임 자산으로 굽기
//
// pixelfx 체크아웃은 .agents/skills/pixelfx(저장소에 넣지 않음, .gitignore)에 둔다. 없으면
// https://github.com/patch-gg/pixelfx 를 그 경로에 받는다(docs/COMPANION_CONTENT_TECH.md 참고).
// 기대 상류 버전은 EXPECTED_PIXELFX_VERSION이다. 다르면 경고만 하고 진행한다(굽은 시트가 달라질 수 있으니 결과를 다시 본다).
import { cpSync, existsSync, mkdirSync, readdirSync, copyFileSync, rmSync, readFileSync, writeFileSync } from "node:fs";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { spawnSync } from "node:child_process";

const HERE = dirname(fileURLToPath(import.meta.url));
const ROOT = join(HERE, "..", "..");
const PFX = join(ROOT, ".agents", "skills", "pixelfx");
const SRC = join(HERE, "fx", "rail");
const OUT = join(ROOT, "game", "assets", "fx");

// 시트를 구운 pixelfx(patch-gg/pixelfx) 버전. 올리면 시트를 다시 굽고 게임 캡처로 확인한 뒤 이 값과 BRIEF.md·COMPANION_CONTENT_TECH.md 2.6절을 같이 고친다.
const EXPECTED_PIXELFX_VERSION = "0.3.1";

// 게임에 들어가는 시트: 파일 이름, 효과, 굽는 fps, 효과 옵션. 메모리 = 프레임 수 x 프레임 크기 x 4바이트(효과가 켜진 동안만 올린다).
const SHEETS = [
  { file: "rain_tile", id: "rail/rain-tile", fps: 30 },
  { file: "rain_ground", id: "rail/rain-ground", fps: 30 },
  { file: "firefly_far", id: "rail/firefly", fps: 15, opts: { depth: 0 } },
  { file: "firefly_mid", id: "rail/firefly", fps: 15, opts: { depth: 1 } },
  { file: "firefly_near", id: "rail/firefly", fps: 15, opts: { depth: 2 } },
  { file: "firefly_near2", id: "rail/firefly", fps: 15, opts: { depth: 2, blink2: 1 } },
  { file: "meteor_a", id: "rail/meteor", fps: 20, opts: { seed: 3 } },
  { file: "meteor_b", id: "rail/meteor", fps: 20, opts: { seed: 8, big: 1 } },
  { file: "firework_magenta", id: "explosions/firework-burst", fps: 15, opts: { seed: 9 } },
  { file: "firework_cyan", id: "explosions/firework-burst", fps: 15, opts: { seed: 4, palette: ["#0b2433", "#12506c", "#1f86ac", "#3cbde0", "#86e2f8", "#d2f6ff", "#ffffff"] } },
  { file: "firework_rose", id: "explosions/firework-burst", fps: 15, opts: { seed: 7, palette: ["#3a0a14", "#701a28", "#b02c3c", "#ee5a5a", "#ff9a86", "#ffd8c8", "#ffffff"], core: ["#2a2a40", "#4a5a7a", "#7a9ac0", "#b0d0ee", "#dceeff", "#f4faff", "#ffffff"] } },
  { file: "firework_palm", id: "explosions/firework-rocket", fps: 15, opts: { seed: 12 } },
  { file: "sunset_bird", id: "rail/sunset-bird", fps: 15 },
  { file: "airship", id: "rail/airship", fps: 15 },
  { file: "airship_small", id: "rail/airship", fps: 15, opts: { small: 1 } },
  { file: "express_loco", id: "rail/express-loco", fps: 15 },
  { file: "express_coach", id: "rail/express-coach", fps: 15 },
  // 동반자 v2 단위 ④: 조율 기상 신규 3종 + 에테르 오로라(COMPANION_V2_TECH 3.1절)
  { file: "frost_snow_tile", id: "rail/frost-snow-tile", fps: 15 },
  { file: "steam_mist_band", id: "rail/steam-mist-band", fps: 12 },
  { file: "steam_mist_sky", id: "rail/steam-mist-sky", fps: 12 },
  { file: "sunshower_tile", id: "rail/sunshower-tile", fps: 30 },
  { file: "ether_aurora", id: "rail/ether-aurora", fps: 12 },
  // 단위 ④ 복합 조건부 풍경 변종: 기존 효과에 팔레트만 바꿔 굽는다(3.2절)
  { file: "airship_gold", id: "rail/airship", fps: 15, opts: {
    palette: ["#2a1a08", "#4e3008", "#7a5008", "#a87810", "#d4a418", "#f0c830", "#fce070", "#fffad0"],
    band: ["#1c0a24", "#341040", "#521a5e", "#74307a", "#a0589a", "#e0b450"],
    wood: ["#1a0a0a", "#2e1210", "#481c16", "#64281c"],
    glow: ["#9a4a10", "#e08a20", "#ffbe40", "#ffe080", "#fff8d8"] } },
  { file: "airship_small_gold", id: "rail/airship", fps: 15, opts: {
    small: 1,
    palette: ["#2a1a08", "#4e3008", "#7a5008", "#a87810", "#d4a418", "#f0c830", "#fce070", "#fffad0"],
    band: ["#1c0a24", "#341040", "#521a5e", "#74307a", "#a0589a", "#e0b450"],
    wood: ["#1a0a0a", "#2e1210", "#481c16", "#64281c"],
    glow: ["#9a4a10", "#e08a20", "#ffbe40", "#ffe080", "#fff8d8"] } },
  { file: "sunset_bird_frost", id: "rail/sunset-bird", fps: 15, opts: {
    palette: ["#0c1222", "#16203a", "#22304e", "#304264", "#42587e"],
    rim: ["#3a6a8a", "#6aa6c8", "#a8dcf0", "#eaf8ff"] } },
  { file: "firework_ether_a", id: "explosions/firework-burst", fps: 15, opts: { seed: 17,
    palette: ["#1a0a33", "#34145e", "#56228e", "#8040c4", "#ac7aec", "#dcc4ff", "#ffffff"],
    core: ["#0a2a33", "#145a6a", "#2490a8", "#4ccce0", "#96f0fa", "#dcfcff", "#ffffff"] } },
  { file: "firework_ether_b", id: "explosions/firework-burst", fps: 15, opts: { seed: 23,
    palette: ["#062420", "#0c4a3e", "#147a62", "#24b08a", "#5ce0b4", "#b4f8dc", "#ffffff"],
    core: ["#1e1434", "#3a2a62", "#5e4a96", "#8a76c4", "#b8a8e8", "#e4dcff", "#ffffff"] } },
  { file: "express_loco_midnight", id: "rail/express-loco", fps: 15, opts: {
    palette: ["#06060e", "#0a0c1e", "#121633", "#1c2248", "#283260", "#3a4880"],
    brass: ["#2a2e3a", "#4a5262", "#768090", "#a8b4c4", "#e0e8f4"],
    wheel: ["#1a2232", "#2e3c56", "#4a6080", "#7090b4"],
    steel: ["#10121c", "#222836", "#3a4458", "#5e6c84", "#98a8c0"],
    warm: ["#103a3a", "#1e6a6a", "#3aa8a4", "#7ad8d0", "#d4fff8"],
    smoke: ["#161a2c", "#20283e", "#2e3852", "#404c68", "#56647e", "#727e98", "#9aa4bc"] } },
  { file: "express_coach_midnight", id: "rail/express-coach", fps: 15, opts: {
    palette: ["#06060e", "#0a0c1e", "#121633", "#1c2248", "#283260", "#3a4880"],
    brass: ["#2a2e3a", "#4a5262", "#768090", "#a8b4c4", "#e0e8f4"],
    wheel: ["#1a2232", "#2e3c56", "#4a6080", "#7090b4"],
    steel: ["#10121c", "#222836", "#3a4458", "#5e6c84", "#98a8c0"],
    warm: ["#103a3a", "#1e6a6a", "#3aa8a4", "#7ad8d0", "#d4fff8"] } },
];

function sync() {
  if (!existsSync(join(PFX, "tools", "render.mjs"))) {
    console.error(`pixelfx 체크아웃이 없습니다: ${PFX}`);
    process.exit(1);
  }
  checkVersion();
  const dst = join(PFX, "src", "fx", "rail");
  mkdirSync(dst, { recursive: true });
  mkdirSync(SRC, { recursive: true });
  cpSync(SRC, dst, { recursive: true });
}

function checkVersion() {
  let version = "(읽지 못함)";
  try {
    version = JSON.parse(readFileSync(join(PFX, "package.json"), "utf8")).version ?? version;
  } catch {
    // package.json이 없거나 깨졌으면 아래 경고로 알린다.
  }
  if (version !== EXPECTED_PIXELFX_VERSION) {
    console.warn(`경고: pixelfx 체크아웃 버전 ${version} ≠ 기대 ${EXPECTED_PIXELFX_VERSION}. 굽은 시트가 기존과 달라질 수 있으니 게임 캡처로 다시 확인할 것.`);
  }
}

function run(tool, args) {
  const r = spawnSync(process.execPath, [join("tools", tool), ...args], { cwd: PFX, stdio: "inherit" });
  return r.status ?? 1;
}

const [cmd, ...rest] = process.argv.slice(2);
if (cmd === "render" || cmd === "check") {
  sync();
  const [name, ...flags] = rest;
  process.exit(run(cmd === "render" ? "render.mjs" : "check.mjs", [name.includes("/") ? name : `rail/${name}`, ...flags]));
} else if (cmd === "sheets") {
  sync();
  mkdirSync(OUT, { recursive: true });
  const tmp = join(PFX, "records", "_rail_sheets");
  let failed = 0;
  for (const s of SHEETS.filter((x) => !rest[0] || x.file.includes(rest[0]))) {
    rmSync(tmp, { recursive: true, force: true });
    const args = [s.id, "--sheet", "--fps", String(s.fps), "--out", tmp];
    if (s.opts) args.push("--opts", JSON.stringify(s.opts));
    if (run("render.mjs", args) !== 0) { failed++; continue; }
    const base = s.id.split("/")[1], dir = join(tmp, s.id);
    copyFileSync(join(dir, `${base}.png`), join(OUT, `${s.file}.png`));
    const json = JSON.parse(readFileSync(join(dir, `${base}.json`), "utf8"));
    json.meta.image = `${s.file}.png`;
    // 게임은 meta.pixelfx만 읽는다. 프레임 목록은 크기만 키우므로 뺀다.
    writeFileSync(join(OUT, `${s.file}.json`), JSON.stringify({ meta: json.meta }, null, 1) + "\n");
    console.log(`  -> game/assets/fx/${s.file}.png`);
  }
  rmSync(tmp, { recursive: true, force: true });
  process.exit(failed ? 1 : 0);
} else {
  console.error("usage: node tools/pixelfx/fx.mjs render|check <name> [flags] | sheets [filter]");
  process.exit(2);
}
