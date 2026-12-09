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
  { file: "rain_tile", id: "rail/rain-tile", fps: 20 },
  { file: "rain_ground", id: "rail/rain-ground", fps: 20 },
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
