// Daily Seeds leaderboard Worker (Cloudflare Workers + D1).
// The client reports facts (checkpoints, final record); seeds, categories and scores are decided here.

import { DIFFICULTIES, isDifficulty, Mode, Period, periodAt, periodById } from "./periods.ts";
import { layerSeed, runSeed } from "./seedmath.ts";
import { buildCohorts, median, needsVerifying, nextReview, parseVitals, REVIEW_STATUSES, reviewReasons, vitalsDelta } from "./review.ts";
import type { ReviewStatus, Vitals } from "./review.ts";
import type { ReviewRun } from "./review.ts";
import { categorise, missingRequired, ModCategory, REQUIRED_MODS, Outcome, OUTCOMES, PluginInfo, score, worldGenOptions, worldMismatch } from "./score.ts";
import { authenticateTicket, playerSummary } from "./steam.ts";
import { ADMIN_PAGE } from "./admin_page.ts";
import { LEADERBOARD_PAGE } from "./leaderboard_page.ts";
import { checkEvidence, currentGeneration, decide, resolveBuild, versionAtLeast } from "./builds.ts";
import { allBoardRows, boardRows } from "./boards.ts";
import { awardClosedPeriods, awardPeriod, computeAwards } from "./rating.ts";
import { checkDelivery, publicRules, resolveRules, validateRules } from "./loadout.ts";

export interface Env {
  DB: D1Database;
  STEAM_APP_ID: string;
  AUTH_MODE: string;
  LATE_GRACE_HOURS: string;
  STEAM_WEB_API_KEY?: string;
  SEED_SECRET?: string;
  ADMIN_TOKEN?: string;
}

const MAX_BODY = 512 * 1024;
const MAX_STARTS_PER_HOUR = 20;
const PROFILE_TTL = 24 * 3600_000;
/** Fastest legitimate game speed: x5 / x20 time skip, x25 while unconscious (PlayerCamera.SetTimeScale).
 *  The console `timescale` command is a cheat and is caught by the client's cheat flag. */
const MAX_TIME_SCALE = 25;
/** Other mods may speed time up further; the client reports the highest scale, accepted up to this. */
const MAX_REPORTED_TIME_SCALE = 200;

class HttpError extends Error {
  constructor(public status: number, public code: string, message?: string) {
    super(message ?? code);
  }
}

const json = (data: unknown, status = 200) =>
  new Response(JSON.stringify(data), { status, headers: { "content-type": "application/json; charset=utf-8" } });

export default {
  async fetch(req: Request, env: Env, ctx: ExecutionContext): Promise<Response> {
    try {
      return await route(req, env, ctx);
    } catch (e) {
      if (e instanceof HttpError) return json({ error: e.code, message: e.message }, e.status);
      console.error(e);
      return json({ error: "internal" }, 500);
    }
  },

  async scheduled(_event: ScheduledController, env: Env): Promise<void> {
    const now = Date.now();
    await finaliseExpired(env, now);
    // The open periods and the ones that just closed (their late runs are still coming in).
    const ids = new Set<string>();
    for (const mode of ["Daily", "Weekly"] as const) {
      const current = periodAt(mode, now);
      ids.add(current.id);
      ids.add(periodAt(mode, current.start - 1).id);
    }
    for (const id of ids) await reviewPeriod(env, id);
    if ((await getSetting(env, "rating_enabled")) === "1") await awardClosedPeriods(env.DB, Date.now(), graceMs(env));
  },
};

async function route(req: Request, env: Env, ctx: ExecutionContext): Promise<Response> {
  const url = new URL(req.url);
  const path = url.pathname.replace(/\/+$/, "") || "/";
  const method = req.method;
  let m: RegExpExecArray | null;

  if (method === "GET" && path === "/v1/periods") return periods();
  if (method === "GET" && path === "/v1/periods/history") return periodHistory(env);
  if (method === "GET" && (path === "/" || path === "/leaderboard"))
    return new Response(LEADERBOARD_PAGE, { headers: { "content-type": "text/html; charset=utf-8" } });
  if (method === "GET" && path === "/v1/leaderboard") return edgeCached(req, ctx, 30, () => leaderboard(env, url));
  if (method === "GET" && path === "/v1/leaderboard/all") return edgeCached(req, ctx, 30, () => leaderboardAll(env, url));
  if (method === "GET" && path === "/v1/leaderboard/counts") return edgeCached(req, ctx, 60, () => boardCounts(env, url));
  if (method === "GET" && path === "/v1/mods") return modRegistry(env);
  if (method === "GET" && path === "/v1/loadout") return loadoutRules(env, url);
  if (method === "GET" && (m = /^\/v1\/runs\/([0-9a-f]{32})$/.exec(path))) {
    const id = m[1];
    return edgeCached(req, ctx, 300, () => runDetails(env, id));
  }
  if (method === "POST" && path === "/v1/runs/start") return startRun(env, ctx, await body(req));
  if (method === "POST" && (m = /^\/v1\/runs\/([0-9a-f]{32})\/(layer|loadout|finish|cancel)$/.exec(path))) {
    const data = await body(req);
    const run = await runForToken(env, m[1], data.token);
    if (m[2] === "layer") return postLayer(env, run, data);
    if (m[2] === "loadout") return postLoadout(env, run, data);
    if (m[2] === "finish") return finishRun(env, run, data);
    return cancelRun(env, run);
  }

  if (path === "/admin" && method === "GET") return new Response(ADMIN_PAGE, { headers: { "content-type": "text/html; charset=utf-8" } });
  if (path.startsWith("/v1/admin/")) {
    requireAdmin(env, req);
    return admin(env, req, path.slice("/v1/admin".length), url);
  }
  throw new HttpError(404, "not_found");
}

// ---------------------------------------------------------------- helpers

/**
 * Public reads answered from Cloudflare's edge cache for `ttl` seconds: clicking through the boards (or a script
 * hammering them) costs one database read per board per `ttl`, not one per click. Only 200 responses are kept;
 * the cache key is the full URL, so different boards never mix.
 */
async function edgeCached(req: Request, ctx: ExecutionContext, ttl: number, make: () => Promise<Response>): Promise<Response> {
  const cache = caches.default;
  const key = new Request(req.url, { method: "GET" });
  const hit = await cache.match(key);
  if (hit) return hit;
  const res = await make();
  if (res.status !== 200) return res;
  const out = new Response(res.body, res);
  out.headers.set("cache-control", `public, max-age=${ttl}`);
  ctx.waitUntil(cache.put(key, out.clone()));
  return out;
}

async function body(req: Request): Promise<any> {
  const len = Number(req.headers.get("content-length") ?? "0");
  if (len > MAX_BODY) throw new HttpError(413, "too_large");
  const text = await req.text();
  if (text.length > MAX_BODY) throw new HttpError(413, "too_large");
  try {
    const v = JSON.parse(text || "{}");
    if (typeof v !== "object" || v === null) throw new Error();
    return v;
  } catch {
    throw new HttpError(400, "bad_json");
  }
}

async function sha256Hex(s: string): Promise<string> {
  const d = new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(s)));
  return [...d].map((b) => b.toString(16).padStart(2, "0")).join("");
}

function randomHex(bytes: number): string {
  const a = crypto.getRandomValues(new Uint8Array(bytes));
  return [...a].map((b) => b.toString(16).padStart(2, "0")).join("");
}

const graceMs = (env: Env) => Math.max(0, Number(env.LATE_GRACE_HOURS) || 0) * 3600_000;
const num = (v: unknown, def = 0) => (typeof v === "number" && Number.isFinite(v) ? v : def);
const str = (v: unknown, max = 200) => (typeof v === "string" ? v.slice(0, max) : null);
const options = (v: unknown): string[] =>
  Array.isArray(v) ? v.filter((x) => typeof x === "string").map((x: string) => x.slice(0, 80)).slice(0, 50) : [];
const hex16 = (v: unknown) => (typeof v === "string" && /^[0-9a-f]{1,64}$/i.test(v) ? v.toLowerCase() : null);

function plugins(v: unknown): PluginInfo[] {
  if (!Array.isArray(v)) return [];
  return v
    .slice(0, 300)
    .filter((p) => p && typeof p.Guid === "string")
    .map((p) => ({ guid: p.Guid.slice(0, 200), name: str(p.Name) ?? undefined, version: str(p.Version, 50) ?? undefined, sha256: str(p.Sha256, 64) ?? undefined }));
}

async function registry(env: Env): Promise<Map<string, ModCategory>> {
  const rows = await env.DB.prepare("SELECT guid, category FROM mods").all<{ guid: string; category: ModCategory }>();
  return new Map(rows.results.map((r) => [r.guid, r.category]));
}

// ---------------------------------------------------------------- public

function periods(): Response {
  const now = Date.now();
  const p = (x: Period) => ({ id: x.id, start: x.start, end: x.end });
  return json({ now, daily: p(periodAt("Daily", now)), weekly: p(periodAt("Weekly", now)), difficulties: DIFFICULTIES });
}

async function startRun(env: Env, ctx: ExecutionContext, data: any): Promise<Response> {
  const mode = data.mode as Mode;
  if (mode !== "Daily" && mode !== "Weekly") throw new HttpError(400, "bad_mode");
  if (!isDifficulty(data.difficulty)) throw new HttpError(400, "bad_difficulty");
  if (!env.SEED_SECRET) throw new HttpError(503, "not_configured", "SEED_SECRET is not set");
  const minMod = (await getSetting(env, "min_mod_version")) ?? "";
  if (!versionAtLeast(str(data.modVersion, 30), minMod)) throw new HttpError(426, "outdated_mod", `Update Daily Seeds to ${minMod} or newer to play ranked.`);
  const gameHash = typeof data.gameHash === "string" && /^[0-9a-f]{64}$/.test(data.gameHash) ? data.gameHash : null;
  if (!gameHash) throw new HttpError(426, "outdated_mod", "The game build could not be identified. Update Daily Seeds to play ranked.");
  const determinism = Math.trunc(num(data.determinism, 1));

  const startPlugins = plugins(data.plugins);
  const missing = missingRequired(startPlugins);
  if (missing.length > 0) throw new HttpError(409, "required_mod_missing", `Seeded runs need ${missing.join(", ")}. Install it to play.`);
  const worldGen = worldGenOptions(options(data.moddedOptions));
  if (worldGen.length > 0)
    throw new HttpError(409, "worldgen_option", `QoL Unknown option ${worldGen.join(", ")} changes world generation. Turn it off to play seeded runs.`);

  // Identity.
  let steamId: string;
  let verified: boolean;
  if (env.AUTH_MODE === "trust") {
    steamId = str(data.steamId, 20) ?? "";
    if (!/^\d{17}$/.test(steamId)) throw new HttpError(400, "bad_steam_id");
    verified = false;
  } else {
    const r = await authenticateTicket(env.STEAM_WEB_API_KEY ?? "", env.STEAM_APP_ID, String(data.ticket ?? ""));
    if (!r.ok) throw new HttpError(401, "auth_failed", r.error);
    steamId = r.steamId;
    verified = true;
  }

  const now = Date.now();
  const player = await env.DB.prepare("SELECT banned, profile_at FROM players WHERE steam_id = ?").bind(steamId).first<{ banned: number; profile_at: number | null }>();
  if (player?.banned) throw new HttpError(403, "banned");
  if (!player) await env.DB.prepare("INSERT INTO players (steam_id, created_at) VALUES (?, ?)").bind(steamId, now).run();
  if (!player?.profile_at || now - player.profile_at > PROFILE_TTL) ctx.waitUntil(refreshProfile(env, steamId));

  const recent = await env.DB.prepare("SELECT COUNT(*) AS n FROM runs WHERE steam_id = ? AND started_at > ?").bind(steamId, now - 3600_000).first<{ n: number }>();
  if ((recent?.n ?? 0) >= MAX_STARTS_PER_HOUR) throw new HttpError(429, "too_many_starts");

  const build = await resolveBuild(env.DB, gameHash, determinism, str(data.gameVersion, 40), now);
  if (!build.ok) throw new HttpError(409, build.code, build.message);
  const generation = build.generation;

  const period = periodAt(mode, now);
  const difficulty = data.difficulty as string;
  if (mode === "Daily") {
    const used = await env.DB.prepare(
      "SELECT id FROM runs WHERE steam_id = ? AND period_id = ? AND difficulty = ? AND generation = ? AND multiplayer = ? AND mode = 'Daily' AND status <> 'cancelled'"
    ).bind(steamId, period.id, difficulty, generation, data.multiplayer ? 1 : 0).first();
    if (used) throw new HttpError(409, "attempt_used", "Today's attempt on this difficulty is used");
  }

  // A new generation gets new seeds, so nothing scouted on the old game version carries over.
  const seed = await runSeed(env.SEED_SECRET, generation > 1 ? `${period.id}#g${generation}` : period.id, difficulty);
  const startCategory = categorise(startPlugins, !!data.multiplayer, await registry(env), options(data.moddedOptions));
  const id = randomHex(16);
  const token = randomHex(24);
  // Loadout rules of the period, kept with the run: edits later in the period do not change it.
  const rules = await resolveRules(env.DB, period.id);
  const loadout = rules ? { id: rules.id, name: rules.name, description: rules.description, rules: rules.rules } : null;
  try {
    await env.DB.prepare(
      `INSERT INTO runs (id, token_hash, steam_id, verified, mode, period_id, difficulty, seed, status, started_at, mod_version, multiplayer, plugins, character,
                         category, subcategory, build_key, game_version, generation, loadout_rules)
       VALUES (?, ?, ?, ?, ?, ?, ?, ?, 'started', ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`
    ).bind(id, await sha256Hex(token), steamId, verified ? 1 : 0, mode, period.id, difficulty, seed, now,
      str(data.modVersion, 30), data.multiplayer ? 1 : 0, JSON.stringify(startPlugins), Math.trunc(num(data.character)),
      startCategory.category, startCategory.subcategory, build.build.build_key, str(data.gameVersion, 40), generation,
      loadout ? JSON.stringify(loadout) : null).run();
  } catch (e) {
    if (String(e).includes("UNIQUE")) throw new HttpError(409, "attempt_used");
    throw e;
  }
  return json({ runId: id, token, seed, periodId: period.id, periodEnd: period.end, verified, generation, buildPending: build.build.status === "pending",
    loadoutRules: loadout });
}

async function refreshProfile(env: Env, steamId: string): Promise<void> {
  const p = await playerSummary(env.STEAM_WEB_API_KEY ?? "", steamId);
  if (!p) return;
  await env.DB.prepare("UPDATE players SET persona = ?, avatar = ?, profile_at = ? WHERE steam_id = ?").bind(p.persona, p.avatar, Date.now(), steamId).run();
}

interface RunRow {
  id: string;
  steam_id: string;
  verified: number;
  mode: Mode;
  period_id: string;
  difficulty: string;
  seed: string;
  status: string;
  started_at: number;
  multiplayer: number;
  plugins: string;
  unranked_reasons: string;
  build_key: string | null;
  generation: number;
  loadout_rules: string | null;
  loadout_issues: string;
}

async function runForToken(env: Env, id: string, token: unknown): Promise<RunRow> {
  if (typeof token !== "string") throw new HttpError(401, "no_token");
  const run = await env.DB.prepare("SELECT * FROM runs WHERE id = ?").bind(id).first<RunRow & { token_hash: string }>();
  if (!run || run.token_hash !== (await sha256Hex(token))) throw new HttpError(404, "run_not_found");
  return run;
}

function deadline(env: Env, run: RunRow): number {
  return (periodById(run.period_id)?.end ?? 0) + graceMs(env);
}

function requireOpen(env: Env, run: RunRow) {
  if (run.status !== "started" && run.status !== "active") throw new HttpError(409, "run_closed", `run is ${run.status}`);
  if (Date.now() > deadline(env, run)) throw new HttpError(409, "period_over");
}

async function addReason(env: Env, run: RunRow, reason: string) {
  const reasons: string[] = JSON.parse(run.unranked_reasons || "[]");
  if (reasons.includes(reason)) return;
  reasons.push(reason);
  run.unranked_reasons = JSON.stringify(reasons);
  await env.DB.prepare("UPDATE runs SET unranked_reasons = ? WHERE id = ?").bind(run.unranked_reasons, run.id).run();
}

async function postLayer(env: Env, run: RunRow, d: any): Promise<Response> {
  requireOpen(env, run);
  const idx = Math.trunc(num(d.idx, -1));
  if (idx < 0 || idx > 500) throw new HttpError(400, "bad_idx");
  const seed = hex16(d.layerSeed);
  if (!seed) throw new HttpError(400, "bad_layer_seed");

  const next = (await env.DB.prepare("SELECT COUNT(*) AS n FROM layers WHERE run_id = ?").bind(run.id).first<{ n: number }>())?.n ?? 0;
  if (idx < next) {
    // The same layer again: an older save of this run was loaded.
    await addReason(env, run, "layer_replayed");
    return json({ ok: true, replayed: true });
  }

  await env.DB.prepare(
    `INSERT INTO layers (run_id, idx, biome_depth, total_traveled, endless_loops, layer_seed, blocks, entities, entity_names, fluid, game_time, max_depth, received_at, real_time, vitals, arrived_by_pod)
     VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`
  ).bind(run.id, idx, Math.trunc(num(d.biomeDepth)), Math.trunc(num(d.totalTraveled)), Math.trunc(num(d.endlessLoops)), seed,
    hex16(d.blocks), hex16(d.entities), hex16(d.entityNames), hex16(d.fluid), num(d.gameTime), num(d.maxDepth), Date.now(),
    d.realTime === undefined ? null : num(d.realTime), jsonOrNull(parseVitals(d.vitals)), typeof d.arrivedByPod === "boolean" ? (d.arrivedByPod ? 1 : 0) : null).run();
  if (run.status === "started") await env.DB.prepare("UPDATE runs SET status = 'active' WHERE id = ?").bind(run.id).run();
  if (run.build_key) {
    const verdict = await checkEvidence(env.DB, run.build_key, seed, hex16(d.blocks), Date.now());
    if (verdict) console.log(`build ${run.build_key.slice(0, 12)} decided: ${verdict}`);
  }
  return json({ ok: true });
}

async function cancelRun(env: Env, run: RunRow): Promise<Response> {
  // Only before the first layer exists: e.g. the multiplayer lobby was closed. Gives the Daily attempt back.
  if (run.status !== "started") throw new HttpError(409, "cannot_cancel", "the run has already begun");
  await env.DB.prepare("UPDATE runs SET status = 'cancelled', finished_at = ? WHERE id = ?").bind(Date.now(), run.id).run();
  return json({ ok: true });
}

interface LayerRow {
  idx: number;
  biome_depth: number;
  total_traveled: number;
  endless_loops: number;
  layer_seed: string;
  blocks: string | null;
  game_time: number;
  real_time: number | null;
  max_depth: number;
  received_at: number;
}

/** Rules of the run (stored at start) or null when CasPrepared's defaults applied. */
function runRules(run: RunRow): Record<string, any> | null {
  try {
    return run.loadout_rules ? JSON.parse(run.loadout_rules).rules ?? null : null;
  } catch {
    return null;
  }
}

/** Checks one purchase and stores it; problems move the run to Modded. Idempotent per index. */
async function recordLoadout(env: Env, run: RunRow, idx: number, delivery: string, rulesHash: string | null): Promise<string[]> {
  let parsed: any = null;
  try {
    parsed = JSON.parse(delivery);
  } catch {
    // reported as unreadable below
  }
  const issues = checkDelivery(runRules(run), rulesHash, parsed);
  const res = await env.DB.prepare("INSERT INTO loadouts (run_id, idx, delivery, issues, received_at) VALUES (?, ?, ?, ?, ?) ON CONFLICT DO NOTHING")
    .bind(run.id, idx, delivery.slice(0, 20_000), JSON.stringify(issues), Date.now()).run();
  if (issues.length > 0 && res.meta.changes > 0) {
    const all: string[] = JSON.parse(run.loadout_issues || "[]");
    for (const i of issues) if (!all.includes(i)) all.push(i);
    run.loadout_issues = JSON.stringify(all);
    await env.DB.prepare("UPDATE runs SET loadout_issues = ? WHERE id = ?").bind(run.loadout_issues, run.id).run();
  }
  return issues;
}

async function postLoadout(env: Env, run: RunRow, d: any): Promise<Response> {
  requireOpen(env, run);
  const idx = Math.trunc(num(d.idx, -1));
  if (idx < 0 || idx > 100 || typeof d.delivery !== "string") throw new HttpError(400, "bad_loadout");
  const issues = await recordLoadout(env, run, idx, d.delivery, str(d.rulesHash, 40));
  return json({ ok: true, issues });
}

/** Public: the loadout rules of the current periods (or of ?period=), so players can plan before they start. */
async function loadoutRules(env: Env, url: URL): Promise<Response> {
  const now = Date.now();
  const asked = url.searchParams.get("period");
  const ids = asked && periodById(asked) ? [asked] : [periodAt("Daily", now).id, periodAt("Weekly", now).id];
  const out: Record<string, unknown> = {};
  for (const id of ids) out[id] = publicRules(await resolveRules(env.DB, id));
  return new Response(JSON.stringify({ periods: out }), {
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "public, max-age=300" },
  });
}

async function finishRun(env: Env, run: RunRow, d: any): Promise<Response> {
  requireOpen(env, run);
  const rec = d.record ?? {};
  const integ = rec.Integrity ?? {};
  let outcome = (OUTCOMES.includes(rec.Outcome) ? rec.Outcome : "Abandoned") as Outcome;
  if (outcome === "InProgress") outcome = "Abandoned";

  const reasons: string[] = JSON.parse(run.unranked_reasons || "[]");
  const add = (r: string) => reasons.includes(r) || reasons.push(r);

  const recordPlugins = plugins(integ.Plugins);
  if (Array.isArray(rec.Loadouts)) {
    const known = (await env.DB.prepare("SELECT COUNT(*) AS n FROM loadouts WHERE run_id = ?").bind(run.id).first<{ n: number }>())?.n ?? 0;
    for (let i = known; i < Math.min(rec.Loadouts.length, 100); i++)
      if (typeof rec.Loadouts[i]?.Json === "string") await recordLoadout(env, run, i, rec.Loadouts[i].Json, str(rec.LoadoutRulesHash, 40));
  }
  const loadoutIssues: string[] = JSON.parse(run.loadout_issues || "[]");
  const result = await evaluate(env, run, {
    outcome,
    maxDepth: num(rec.MaxDescentDepthMeters, num(rec.MaxDepthMeters)),
    deepestBiome: Math.trunc(num(rec.DeepestBiome)),
    gameTime: num(rec.GameTime),
    maxTimeScale: num(integ.MaxTimeScale, 1),
    loadoutIssues,
    plugins: recordPlugins.length > 0 ? recordPlugins : JSON.parse(run.plugins),
    multiplayer: !!run.multiplayer || !!integ.MultiplayerDetected,
    moddedOptions: options(integ.ModdedOptions),
  }, add);

  if (integ.CheatsUsed || integ.CheatsActiveAtStart) add("cheats");
  if (integ.RunSettingsModified) add("settings_modified");
  if (integ.ModsChangedOnResume) add("mods_changed_on_resume");
  if (integ.SaveRestoreSuspected) add("save_restore");
  if (integ.ResumedAfterPeriodEnd) add("resumed_after_period_end");
  if (integ.SeedOverriddenByMod) add("seed_overridden_by_mod");
  for (const o of options(integ.UnrankedOptions)) add("option:" + o);
  for (const o of worldGenOptions(options(integ.ModdedOptions))) add("option:" + o);
  const startPlugins = new Set((JSON.parse(run.plugins) as PluginInfo[]).map((p) => p.guid));
  if (recordPlugins.length > 0 && (recordPlugins.length !== startPlugins.size || recordPlugins.some((p) => !startPlugins.has(p.guid)))) add("mods_differ_from_start");
  if (env.AUTH_MODE !== "trust" && !run.verified) add("unverified");

  const ranked = reasons.length === 0;
  const recordJson = JSON.stringify(rec);
  await env.DB.prepare(
    `UPDATE runs SET status = 'finished', finished_at = ?, character = ?, category = ?, subcategory = ?, ranked = ?, unranked_reasons = ?,
       outcome = ?, max_depth = ?, deepest_biome = ?, game_time = ?, score = ?, multiplayer = ?, plugins = ?, record = ?, modded_options = ?, real_time = ?, vitals = ? WHERE id = ?`
  ).bind(Date.now(), Math.trunc(num(rec.Character)), result.category, result.subcategory, ranked ? 1 : 0, JSON.stringify(reasons),
    outcome, result.maxDepth, result.deepestBiome, result.gameTime, result.score, result.multiplayer ? 1 : 0,
    JSON.stringify(result.plugins), recordJson.length <= MAX_BODY ? recordJson : null, JSON.stringify(options(integ.ModdedOptions)),
    rec.RealTime === undefined ? null : num(rec.RealTime), jsonOrNull(parseVitals(rec.Vitals)), run.id).run();
  await reviewPeriod(env, run.period_id);

  return json({ score: result.score, category: result.category, subcategory: result.subcategory, ranked, reasons,
    categoryNotes: loadoutIssues.map((i) => "Loadout: " + i) });
}

interface EvalInput {
  outcome: Outcome;
  maxDepth: number;
  deepestBiome: number;
  gameTime: number;
  plugins: PluginInfo[];
  multiplayer: boolean;
  moddedOptions?: string[];
  /** Highest time scale the client saw (other mods may go past the game's 25x); capped. */
  maxTimeScale?: number;
  /** Purchases that broke the loadout rules: Modded. */
  loadoutIssues?: string[];
}

/** Cross-checks the reported facts against the checkpoints, then categorises and scores. */
async function evaluate(env: Env, run: RunRow, r: EvalInput, add: (reason: string) => void) {
  const layers = (await env.DB.prepare("SELECT * FROM layers WHERE run_id = ? ORDER BY idx").bind(run.id).all<LayerRow>()).results;
  const cat = categorise(r.plugins, r.multiplayer, await registry(env), r.moddedOptions ?? [], r.loadoutIssues ?? []);
  for (const g of cat.bannedMods) add("banned_mod:" + g);

  if (layers.length === 0) add("no_checkpoints");
  const timeScale = Math.min(MAX_REPORTED_TIME_SCALE, Math.max(MAX_TIME_SCALE, r.maxTimeScale ?? 1));
  let deepestCheckpoint = -1;
  let maxTraveled = 0;
  let checkpointDepth = 0;
  let prev: LayerRow | null = null;
  for (const l of layers) {
    deepestCheckpoint = Math.max(deepestCheckpoint, l.biome_depth);
    maxTraveled = Math.max(maxTraveled, l.total_traveled);
    checkpointDepth = Math.max(checkpointDepth, l.max_depth);
    // Layer seed must follow from the run seed (merc runs mix in 1).
    const ok = [false, true].some((merc) => layerSeed(run.seed, l.biome_depth, l.total_traveled, l.endless_loops, merc) === l.layer_seed);
    if (!ok) add("layer_seed_mismatch");
    if (prev) {
      if (l.game_time + 1 < prev.game_time) add("time_went_back");
      // In-game time may run up to MAX_TIME_SCALE times faster than real time (built-in time skip).
      if (l.game_time - prev.game_time > ((l.received_at - prev.received_at) / 1000) * timeScale + 120) add("implausible_time");
    }
    prev = l;
  }
  if (r.gameTime > ((Date.now() - run.started_at) / 1000) * timeScale + 120) add("implausible_time");

  // Trust only what the checkpoints support.
  const deepestBiome = Math.min(r.deepestBiome, Math.max(deepestCheckpoint, 0));
  if (r.deepestBiome > deepestCheckpoint + 1) add("missing_checkpoints");
  const maxDepth = r.maxDepth;
  if (maxDepth > maxTraveled + 400) add("implausible_depth");

  // Same layer seed must produce the same tiles (checked for vanilla runs only: other mods may change generation).
  // Solo and multiplayer are compared apart: Casualties: Together places the host itself, and layer 0 carves the
  // start pod around the player, so a multiplayer start differs from a solo one.
  if (cat.category !== "modded") {
    for (const l of layers) {
      if (!l.blocks) continue;
      const row = await env.DB.prepare(
        `SELECT SUM(CASE WHEN l.blocks = ? THEN 1 ELSE 0 END) AS same, SUM(CASE WHEN l.blocks <> ? THEN 1 ELSE 0 END) AS diff,
                COUNT(DISTINCT CASE WHEN l.blocks <> ? THEN l.blocks END) AS variants
         FROM layers l JOIN runs r ON r.id = l.run_id
         WHERE l.layer_seed = ? AND l.run_id <> ? AND r.category IN ('vanilla', 'prepared') AND r.generation = ? AND r.multiplayer = ?`
      ).bind(l.blocks, l.blocks, l.blocks, l.layer_seed, run.id, run.generation, r.multiplayer ? 1 : 0)
        .first<{ same: number | null; diff: number | null; variants: number | null }>();
      if (worldMismatch(row?.same ?? 0, row?.diff ?? 0, row?.variants ?? 0)) {
        add("world_mismatch");
        break;
      }
    }
  }

  return {
    ...cat,
    plugins: r.plugins,
    multiplayer: r.multiplayer,
    maxDepth,
    deepestBiome,
    gameTime: r.gameTime,
    score: score({ maxDepth, deepestBiome, outcome: r.outcome, gameTime: r.gameTime }),
  };
}

/** Runs still open after their period and grace time: Abandoned at the last checkpoint. */
export async function finaliseExpired(env: Env, now: number): Promise<number> {
  const open = (await env.DB.prepare("SELECT * FROM runs WHERE status IN ('started', 'active') LIMIT 500").all<RunRow>()).results;
  let n = 0;
  for (const run of open) {
    if (now <= deadline(env, run)) continue;
    const last = await env.DB.prepare("SELECT * FROM layers WHERE run_id = ? ORDER BY idx DESC LIMIT 1").bind(run.id).first<LayerRow>();
    const reasons: string[] = JSON.parse(run.unranked_reasons || "[]");
    const add = (r: string) => reasons.includes(r) || reasons.push(r);
    const result = await evaluate(env, run, {
      outcome: "Abandoned",
      maxDepth: last?.max_depth ?? 0,
      deepestBiome: last?.biome_depth ?? 0,
      gameTime: last?.game_time ?? 0,
      plugins: JSON.parse(run.plugins),
      multiplayer: !!run.multiplayer,
      loadoutIssues: JSON.parse(run.loadout_issues || "[]"),
    }, add);
    await env.DB.prepare(
      `UPDATE runs SET status = 'abandoned', finished_at = ?, category = ?, subcategory = ?, ranked = ?, unranked_reasons = ?,
         outcome = 'Abandoned', max_depth = ?, deepest_biome = ?, game_time = ?, score = ?, real_time = ? WHERE id = ?`
    ).bind(now, result.category, result.subcategory, reasons.length === 0 ? 1 : 0, JSON.stringify(reasons),
      result.maxDepth, result.deepestBiome, result.gameTime, result.score, last?.real_time ?? null, run.id).run();
    n++;
  }
  return n;
}

const jsonOrNull = (v: unknown) => (v == null ? null : JSON.stringify(v));

type ReviewRow = { id: string; outcome: string | null; game_time: number | null; deepest_biome: number | null; vitals: string | null;
  review: string | null; review_reasons: string; generation: number; multiplayer: number; category: string | null };
type ReviewGroup = { row: ReviewRow; run: ReviewRun }[];

/** Finished runs of a period with their layers, grouped as they are compared: generation, solo / multiplayer, Modded apart. */
async function loadReviewGroups(env: Env, periodId: string): Promise<Map<string, ReviewGroup>> {
  const runs = (await env.DB.prepare(
    `SELECT r.id, r.outcome, r.game_time, r.deepest_biome, r.vitals, r.review, r.review_reasons, r.generation, r.multiplayer, r.category
     FROM runs r JOIN players p ON p.steam_id = r.steam_id
     WHERE r.period_id = ? AND r.status IN ('finished', 'abandoned') AND r.hidden = 0 AND p.banned = 0`
  ).bind(periodId).all<ReviewRow>()).results;
  const groups = new Map<string, ReviewGroup>();
  if (runs.length === 0) return groups;
  const layers = (await env.DB.prepare(
    `SELECT l.run_id, l.idx, l.biome_depth, l.layer_seed, l.game_time, l.arrived_by_pod, l.vitals
     FROM layers l JOIN runs r ON r.id = l.run_id WHERE r.period_id = ? AND r.status IN ('finished', 'abandoned') ORDER BY l.run_id, l.idx`
  ).bind(periodId).all<{ run_id: string; idx: number; biome_depth: number; layer_seed: string; game_time: number; arrived_by_pod: number | null; vitals: string | null }>()).results;

  const byRun = new Map<string, ReviewRun["layers"]>();
  for (const l of layers) {
    const list = byRun.get(l.run_id) ?? [];
    list.push({ idx: l.idx, biomeDepth: l.biome_depth, layerSeed: l.layer_seed, gameTime: l.game_time, arrivedByPod: l.arrived_by_pod == null ? null : !!l.arrived_by_pod,
      vitals: l.vitals ? parseVitals(JSON.parse(l.vitals)) : null });
    byRun.set(l.run_id, list);
  }
  for (const row of runs) {
    const key = reviewGroupKey(row);
    const run: ReviewRun = { id: row.id, outcome: row.outcome ?? "Abandoned", gameTime: row.game_time ?? 0, deepestBiome: row.deepest_biome ?? 0,
      vitals: row.vitals ? parseVitals(JSON.parse(row.vitals)) : null, layers: byRun.get(row.id) ?? [] };
    const list = groups.get(key) ?? [];
    list.push({ row, run });
    groups.set(key, list);
  }
  return groups;
}

const reviewGroupKey = (r: { generation: number; multiplayer: number; category: string | null }) =>
  `${r.generation}/${r.multiplayer}/${r.category === "modded" ? "modded" : "ranked"}`;

/**
 * Recomputes the automatic "Need verifying" flags of a period: every finished run is compared with the other runs on
 * the same layers. Run after each finish and hourly, so flags follow the growing number of runs; a status set by an
 * admin is kept.
 */
export async function reviewPeriod(env: Env, periodId: string): Promise<number> {
  const updates: D1PreparedStatement[] = [];
  for (const list of (await loadReviewGroups(env, periodId)).values()) {
    const cohorts = buildCohorts(list.map((x) => x.run));
    for (const { row, run } of list) {
      const reasons = reviewReasons(run, cohorts);
      const status = nextReview(row.review, reasons);
      const reasonsJson = status === "needs" || status === null ? JSON.stringify(reasons) : row.review_reasons;
      if (status !== row.review || reasonsJson !== row.review_reasons)
        updates.push(env.DB.prepare("UPDATE runs SET review = ?, review_reasons = ? WHERE id = ?").bind(status, reasonsJson, row.id));
    }
  }
  for (let i = 0; i < updates.length; i += 50) await env.DB.batch(updates.slice(i, i + 50));
  return updates.length;
}

/** Admin: one run next to the other players on the same layers (time, damage, sleep, meals, drinks per layer). */
async function reviewReport(env: Env, id: string): Promise<Response> {
  const r = await env.DB.prepare(
    `SELECT r.id, r.period_id, r.difficulty, r.mode, r.generation, r.multiplayer, r.category, r.outcome, r.game_time, r.real_time, r.score,
            r.deepest_biome, r.review, r.review_reasons, r.review_note, r.video_url, r.unranked_reasons, r.vitals, r.mod_version, r.hidden,
            r.steam_id, p.persona
     FROM runs r LEFT JOIN players p ON p.steam_id = r.steam_id WHERE r.id = ?`
  ).bind(id).first<any>();
  if (!r) throw new HttpError(404, "not_found");
  const group = (await loadReviewGroups(env, r.period_id)).get(reviewGroupKey(r)) ?? [];
  const cohorts = buildCohorts(group.map((x) => x.run));
  const self = group.find((x) => x.row.id === id)?.run;
  const layers = (self?.layers ?? []).map((l, i, all) => {
    const next = all[i + 1];
    const end = next ? next.gameTime : r.outcome === "Abandoned" ? null : r.game_time;
    const others = (cohorts.get(l.layerSeed) ?? []).filter((c) => c.runId !== id).map((c) => c.seconds);
    const endVitals: Vitals | null = next ? next.vitals : self?.vitals ?? null;
    return {
      biome: l.biomeDepth,
      seconds: end == null ? null : Math.max(0, end - l.gameTime),
      leftByPod: next ? next.arrivedByPod : false,
      completed: !!next || String(r.outcome ?? '').startsWith("Ending"),
      othersMedian: others.length ? median(others) : null,
      others: others.length,
      vitals: endVitals && l.vitals ? vitalsDelta(endVitals, l.vitals) : null,
    };
  });
  return json({
    ...r,
    review_reasons: JSON.parse(r.review_reasons || "[]"),
    unranked_reasons: JSON.parse(r.unranked_reasons || "[]"),
    vitals: r.vitals ? parseVitals(JSON.parse(r.vitals)) : null,
    currentReasons: self ? reviewReasons(self, cohorts) : [],
    layers,
  });
}

async function leaderboard(env: Env, url: URL): Promise<Response> {
  const period = periodById(url.searchParams.get("period") ?? "");
  if (!period) throw new HttpError(400, "bad_period");
  const difficulty = url.searchParams.get("difficulty") ?? "normal";
  if (!isDifficulty(difficulty)) throw new HttpError(400, "bad_difficulty");
  // Boards: solo / multiplayer -> period (Daily or Weekly) -> category -> difficulty.
  const multiplayer = url.searchParams.get("multiplayer") === "1" ? 1 : 0;
  const category = url.searchParams.get("category") ?? "vanilla";
  if (!["vanilla", "prepared", "modded"].includes(category)) throw new HttpError(400, "bad_category");
  const limit = Math.min(100, Math.max(1, Number(url.searchParams.get("limit")) || 50));
  const { gens, current, generation } = await periodParts(env, period, url);

  // Best run per player (Weekly allows many attempts; Daily has one per difficulty anyway).
  const rows = await boardRows(env.DB, { periodId: period.id, multiplayer, category, difficulty, generation }, limit);

  return json({
    periodId: period.id,
    difficulty,
    category,
    multiplayer: multiplayer === 1,
    generation,
    parts: gens.length > 1 ? gens : [],
    final: Date.now() > period.end + graceMs(env) || generation < current,
    entries: rows.map((r, i) => entryJson(r, i + 1)),
  });
}

/** Parts of a period: a game update that changed generation closes the running boards. Picks ?generation= or the last. */
async function periodParts(env: Env, period: Period, url: URL): Promise<{ gens: number[]; current: number; generation: number }> {
  const gens = (await env.DB.prepare(
    `SELECT DISTINCT r.generation AS g FROM runs r LEFT JOIN builds b ON b.build_key = r.build_key
     WHERE r.period_id = ? AND r.status IN ('finished', 'abandoned') AND (b.status IS NULL OR b.status <> 'pending') ORDER BY g`
  ).bind(period.id).all<{ g: number }>()).results.map((x) => x.g);
  const current = await currentGeneration(env.DB);
  const asked = Number(url.searchParams.get("generation"));
  const generation = gens.includes(asked) ? asked : gens.length > 0 ? gens[gens.length - 1] : current;
  return { gens, current, generation };
}

type EntrySource = {
  id: string; persona: string | null; avatar: string | null; score: number; max_depth: number | null; game_time: number | null;
  real_time: number | null; outcome: string | null; character: number | null; finished_at: number;
  review: string | null; video_url: string | null;
};
/** Public review state: "needs" (Need verifying: automatic flag or a video asked for), "verified", or null. */
const publicReview = (review: string | null) => (needsVerifying(review) ? "needs" : review === "verified" ? "verified" : null);
const entryJson = (r: EntrySource, rank: number) => ({
  rank,
  id: r.id,
  persona: r.persona ?? "Player",
  avatar: r.avatar ?? "",
  score: r.score,
  maxDepth: Math.floor(r.max_depth ?? 0),
  gameTime: Math.floor(r.game_time ?? 0),
  realTime: r.real_time == null ? null : Math.floor(r.real_time),
  outcome: r.outcome,
  character: r.character,
  finishedAt: r.finished_at,
  review: publicReview(r.review),
  video: r.review === "verified" ? r.video_url : null,
});

/**
 * Every board of one period and difficulty (solo / multiplayer x category) in one response, keyed "0/vanilla",
 * "1/modded"... The game and the site load this once and switch tabs locally: clicking tabs sends no requests.
 */
async function leaderboardAll(env: Env, url: URL): Promise<Response> {
  const period = periodById(url.searchParams.get("period") ?? "");
  if (!period) throw new HttpError(400, "bad_period");
  const difficulty = url.searchParams.get("difficulty") ?? "normal";
  if (!isDifficulty(difficulty)) throw new HttpError(400, "bad_difficulty");
  const limit = Math.min(100, Math.max(1, Number(url.searchParams.get("limit")) || 50));
  const { gens, current, generation } = await periodParts(env, period, url);
  const boards: Record<string, ReturnType<typeof entryJson>[]> = {};
  for (const mp of [0, 1]) for (const c of ["vanilla", "prepared", "modded"]) boards[`${mp}/${c}`] = [];
  for (const r of await allBoardRows(env.DB, period.id, difficulty, generation, limit)) {
    const list = boards[`${r.multiplayer}/${r.category}`];
    if (list) list.push(entryJson(r, list.length + 1));
  }
  return json({
    periodId: period.id,
    difficulty,
    generation,
    parts: gens.length > 1 ? gens : [],
    final: Date.now() > period.end + graceMs(env) || generation < current,
    boards,
  });
}

/**
 * Public details of a finished run, opened from a leaderboard row: the mods it used and per-layer progress.
 * New facts about a run go here (not into the leaderboard list), so the boards stay small.
 */
async function runDetails(env: Env, id: string): Promise<Response> {
  const r = await env.DB.prepare(
    `SELECT r.mode, r.period_id, r.difficulty, r.category, r.multiplayer, r.character, r.outcome, r.score, r.max_depth, r.deepest_biome,
            r.game_time, r.real_time, r.ranked, r.plugins, r.modded_options, r.mod_version, r.game_version, r.finished_at, r.review, r.video_url,
            p.persona, p.avatar
     FROM runs r JOIN players p ON p.steam_id = r.steam_id
     WHERE r.id = ? AND r.hidden = 0 AND p.banned = 0 AND r.status IN ('finished', 'abandoned')`
  ).bind(id).first<any>();
  if (!r) throw new HttpError(404, "not_found");
  const reg = await registry(env);
  const mods = (JSON.parse(r.plugins || "[]") as PluginInfo[])
    .map((p) => ({ name: p.name || p.guid, version: p.version ?? "", category: reg.get(p.guid) ?? "unknown" }))
    .sort((a, b) => a.name.localeCompare(b.name));
  const layers = (await env.DB.prepare("SELECT biome_depth, game_time, real_time, max_depth FROM layers WHERE run_id = ? ORDER BY idx").bind(id)
    .all<{ biome_depth: number; game_time: number; real_time: number | null; max_depth: number }>()).results
    .map((l) => ({ biome: l.biome_depth, gameTime: Math.floor(l.game_time), realTime: l.real_time == null ? null : Math.floor(l.real_time), maxDepth: Math.floor(l.max_depth) }));
  return json({
    id,
    persona: r.persona ?? "Player",
    avatar: r.avatar ?? "",
    mode: r.mode,
    periodId: r.period_id,
    difficulty: r.difficulty,
    category: r.category,
    multiplayer: !!r.multiplayer,
    ranked: !!r.ranked,
    character: r.character,
    outcome: r.outcome,
    score: r.score,
    maxDepth: Math.floor(r.max_depth ?? 0),
    deepestBiome: r.deepest_biome,
    gameTime: Math.floor(r.game_time ?? 0),
    realTime: r.real_time == null ? null : Math.floor(r.real_time),
    finishedAt: r.finished_at,
    modVersion: r.mod_version,
    gameVersion: r.game_version,
    mods,
    moddedOptions: JSON.parse(r.modded_options || "[]"),
    review: publicReview(r.review),
    video: r.review === "verified" ? r.video_url : null,
    layers,
  });
}

/**
 * Public mod registry for the in-game mod check: the client classifies its own mod list from it (nothing is sent).
 * Notes are written in /admin as explanations for players.
 */
async function modRegistry(env: Env): Promise<Response> {
  const rows = (await env.DB.prepare("SELECT guid, name, category, note FROM mods ORDER BY name").all()).results;
  return new Response(JSON.stringify({ required: REQUIRED_MODS.map((r) => r.guid), mods: rows }), {
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "public, max-age=300" },
  });
}

/**
 * Leaderboard entries per board of up to four periods (the numbers on the page's buttons): players with a
 * ranked run, so a player counts once per board however many attempts they made, exactly like the rows of
 * the board. One row per period, solo / multiplayer, category, difficulty and generation (part).
 */
async function boardCounts(env: Env, url: URL): Promise<Response> {
  const ids = (url.searchParams.get("periods") ?? "").split(",").filter((id) => periodById(id)).slice(0, 4);
  if (ids.length === 0) throw new HttpError(400, "bad_period");
  const rows = await env.DB.prepare(
    `SELECT r.period_id AS period, r.multiplayer AS mp, r.category, r.difficulty, COUNT(DISTINCT r.steam_id) AS runs
     FROM runs r JOIN players p ON p.steam_id = r.steam_id LEFT JOIN builds b ON b.build_key = r.build_key
     WHERE r.period_id IN (${ids.map(() => "?").join(",")}) AND r.ranked = 1 AND r.hidden = 0 AND p.banned = 0
       AND r.status IN ('finished', 'abandoned') AND (b.status IS NULL OR b.status <> 'pending')
     GROUP BY r.period_id, r.multiplayer, r.category, r.difficulty, r.generation`
  ).bind(...ids).all();
  return new Response(JSON.stringify({ counts: rows.results }), {
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "public, max-age=60" },
  });
}

/** Periods that have results, newest first (for the public page and the admin period picker). */
async function periodHistory(env: Env): Promise<Response> {
  const rows = await env.DB.prepare(
    `SELECT period_id AS id, mode, COUNT(*) AS runs, SUM(ranked) AS ranked, MAX(started_at) AS last
     FROM runs WHERE status IN ('finished', 'abandoned') GROUP BY period_id ORDER BY last DESC LIMIT 120`
  ).all();
  const now = Date.now();
  const cur = [periodAt("Daily", now).id, periodAt("Weekly", now).id];
  return json({ current: cur, periods: rows.results });
}

async function getSetting(env: Env, key: string): Promise<string | null> {
  return (await env.DB.prepare("SELECT value FROM settings WHERE key = ?").bind(key).first<{ value: string }>())?.value ?? null;
}

// ---------------------------------------------------------------- admin

function requireAdmin(env: Env, req: Request) {
  const auth = req.headers.get("authorization") ?? "";
  if (!env.ADMIN_TOKEN || auth !== `Bearer ${env.ADMIN_TOKEN}`) throw new HttpError(401, "unauthorized");
}

async function admin(env: Env, req: Request, path: string, url: URL): Promise<Response> {
  const method = req.method;
  let m: RegExpExecArray | null;

  if (method === "GET" && path === "/mods") {
    return json((await env.DB.prepare("SELECT * FROM mods ORDER BY category, name").all()).results);
  }
  if (method === "GET" && path === "/mods/seen") {
    // Mods in submitted runs that are not in the registry yet (they count as Modded).
    const rows = await env.DB.prepare(
      `SELECT json_extract(j.value, '$.guid') AS guid, MAX(json_extract(j.value, '$.name')) AS name,
              COUNT(DISTINCT r.steam_id) AS players, MAX(r.started_at) AS last_seen
       FROM runs r, json_each(r.plugins) j
       WHERE json_extract(j.value, '$.guid') NOT IN (SELECT guid FROM mods)
       GROUP BY guid ORDER BY players DESC LIMIT 200`
    ).all();
    return json(rows.results);
  }
  // Several mods at once (e.g. every unknown mod matching a search): one re-categorisation for all of them.
  if (method === "PUT" && path === "/mods") {
    const d = await body(req);
    const list = Array.isArray(d.mods) ? d.mods.slice(0, 500) : [];
    if (!["vanilla", "prepared", "modded", "banned"].includes(d.category)) throw new HttpError(400, "bad_category");
    const now = Date.now();
    const stmts = list
      .filter((x: any) => typeof x?.guid === "string" && x.guid.length > 0)
      .map((x: any) => env.DB.prepare(
        `INSERT INTO mods (guid, name, category, note, updated_at) VALUES (?, ?, ?, ?, ?)
         ON CONFLICT (guid) DO UPDATE SET category = excluded.category, updated_at = excluded.updated_at`
      ).bind(x.guid.slice(0, 200), str(x.name) ?? x.guid, d.category, null, now));
    for (let i = 0; i < stmts.length; i += 50) await env.DB.batch(stmts.slice(i, i + 50));
    return json({ ok: true, saved: stmts.length, recategorised: await recategorise(env) });
  }
  if ((m = /^\/mods\/([^/]+)$/.exec(path))) {
    const guid = decodeURIComponent(m[1]);
    if (method === "PUT") {
      const d = await body(req);
      if (!["vanilla", "prepared", "modded", "banned"].includes(d.category)) throw new HttpError(400, "bad_category");
      await env.DB.prepare(
        `INSERT INTO mods (guid, name, category, note, updated_at) VALUES (?, ?, ?, ?, ?)
         ON CONFLICT (guid) DO UPDATE SET name = excluded.name, category = excluded.category, note = excluded.note, updated_at = excluded.updated_at`
      ).bind(guid, str(d.name) ?? guid, d.category, str(d.note, 500), Date.now()).run();
      return json({ ok: true, recategorised: await recategorise(env) });
    }
    if (method === "DELETE") {
      await env.DB.prepare("DELETE FROM mods WHERE guid = ?").bind(guid).run();
      return json({ ok: true, recategorised: await recategorise(env) });
    }
  }
  if (method === "POST" && path === "/recategorise") return json({ recategorised: await recategorise(env, url.searchParams.get("period")) });
  if (method === "POST" && (m = /^\/runs\/([0-9a-f]{32})\/hide$/.exec(path))) {
    const d = await body(req);
    await env.DB.prepare("UPDATE runs SET hidden = ? WHERE id = ?").bind(d.hidden === false ? 0 : 1, m[1]).run();
    return json({ ok: true });
  }
  // Review queue: runs that need verifying (automatic flag or a video asked for); ?all=1 adds decided ones.
  if (method === "GET" && path === "/review") {
    const all = url.searchParams.get("all") === "1";
    const rows = (await env.DB.prepare(
      `SELECT r.id, r.steam_id, p.persona, p.banned, r.mode, r.period_id, r.difficulty, r.category, r.multiplayer, r.ranked, r.score,
              r.outcome, r.game_time, r.real_time, r.deepest_biome, r.review, r.review_reasons, r.review_note, r.video_url, r.hidden, r.finished_at,
              (SELECT COUNT(*) + 1 FROM runs o WHERE o.period_id = r.period_id AND o.difficulty = r.difficulty AND o.multiplayer = r.multiplayer
                 AND o.category = r.category AND o.generation = r.generation AND o.ranked = 1 AND o.hidden = 0 AND o.score > r.score) AS place
       FROM runs r LEFT JOIN players p ON p.steam_id = r.steam_id
       WHERE ${all ? "r.review IS NOT NULL" : "r.review IN ('needs', 'video') AND r.hidden = 0"}
       ORDER BY r.finished_at DESC LIMIT 300`
    ).all<any>()).results;
    return json(rows.map((r) => ({ ...r, review_reasons: JSON.parse(r.review_reasons || "[]") })));
  }
  if (method === "GET" && (m = /^\/runs\/([0-9a-f]{32})\/report$/.exec(path))) return reviewReport(env, m[1]);
  // Admin decision: status (null clears it; the automatic check may flag the run again), note, video link.
  if (method === "POST" && (m = /^\/runs\/([0-9a-f]{32})\/review$/.exec(path))) {
    const d = await body(req);
    const status = d.status === null ? null : (REVIEW_STATUSES.includes(d.status) ? (d.status as ReviewStatus) : undefined);
    if (status === undefined) throw new HttpError(400, "bad_status");
    const video = typeof d.videoUrl === "string" && /^https:\/\/\S{4,300}$/.test(d.videoUrl.trim()) ? d.videoUrl.trim() : d.videoUrl === "" ? null : undefined;
    await env.DB.prepare(
      `UPDATE runs SET review = ?, review_note = COALESCE(?, review_note), video_url = CASE WHEN ? THEN ? ELSE video_url END WHERE id = ?`
    ).bind(status, typeof d.note === "string" ? d.note.slice(0, 1000) : null, video !== undefined ? 1 : 0, video ?? null, m[1]).run();
    if (status === null) {
      const run = await env.DB.prepare("SELECT period_id FROM runs WHERE id = ?").bind(m[1]).first<{ period_id: string }>();
      if (run) await reviewPeriod(env, run.period_id);
    }
    return json({ ok: true });
  }
  if (method === "GET" && (m = /^\/runs\/([0-9a-f]{32})$/.exec(path))) {
    const run = await env.DB.prepare("SELECT * FROM runs WHERE id = ?").bind(m[1]).first<any>();
    if (!run) throw new HttpError(404, "run_not_found");
    delete run.token_hash;
    const layers = (await env.DB.prepare("SELECT * FROM layers WHERE run_id = ? ORDER BY idx").bind(m[1]).all()).results;
    const loadouts = (await env.DB.prepare("SELECT idx, delivery, issues, received_at FROM loadouts WHERE run_id = ? ORDER BY idx").bind(m[1]).all()).results;
    return json({ run, layers, loadouts });
  }
  if (method === "GET" && path === "/runs") {
    const period = url.searchParams.get("period") ?? periodAt("Daily", Date.now()).id;
    const rows = await env.DB.prepare(
      `SELECT r.id, r.steam_id, p.persona, r.mode, r.difficulty, r.status, r.category, r.multiplayer, r.ranked, r.unranked_reasons,
              r.score, r.max_depth, r.game_time, r.real_time, r.outcome, r.hidden, r.started_at, r.finished_at, r.loadout_issues
       FROM runs r LEFT JOIN players p ON p.steam_id = r.steam_id WHERE r.period_id = ? ORDER BY r.started_at DESC LIMIT 300`
    ).bind(period).all();
    return json(rows.results);
  }
  if (method === "POST" && (m = /^\/players\/(\d{17})\/ban$/.exec(path))) {
    const d = await body(req);
    await env.DB.prepare("UPDATE players SET banned = ? WHERE steam_id = ?").bind(d.banned === false ? 0 : 1, m[1]).run();
    return json({ ok: true });
  }
  // Rule sets (loadout rules now; calendar events later).
  if (method === "GET" && path === "/rule-sets") {
    const rows = (await env.DB.prepare("SELECT * FROM rule_sets ORDER BY kind, (starts_on IS NOT NULL), starts_on DESC, mode, id").all()).results;
    const now = Date.now();
    const current: Record<string, unknown> = {};
    for (const p of [periodAt("Daily", now), periodAt("Weekly", now)]) current[p.id] = (await resolveRules(env.DB, p.id))?.id ?? null;
    return json({ ruleSets: rows, current });
  }
  if (method === "PUT" && path === "/rule-sets") {
    const d = await body(req);
    const name = str(d.name, 80);
    if (!name) throw new HttpError(400, "bad_name", "A rule set needs a name.");
    const mode = d.mode === "Daily" || d.mode === "Weekly" ? d.mode : null;
    const date = (v: unknown) => (typeof v === "string" && /^\d{4}-\d{2}-\d{2}$/.test(v) ? v : null);
    const startsOn = date(d.startsOn), endsOn = date(d.endsOn);
    if (endsOn && !startsOn) throw new HttpError(400, "bad_dates", "An end date needs a start date.");
    if (startsOn && endsOn && endsOn < startsOn) throw new HttpError(400, "bad_dates", "The end date is before the start date.");
    let rules: unknown;
    try {
      rules = typeof d.rules === "string" ? JSON.parse(d.rules) : d.rules;
    } catch (e) {
      throw new HttpError(400, "bad_rules", "Rules are not valid JSON: " + String(e));
    }
    const problem = validateRules(rules);
    if (problem) throw new HttpError(400, "bad_rules", problem);
    const values = [name, mode, startsOn, endsOn, str(d.description, 500), JSON.stringify(rules), d.enabled === false ? 0 : 1, Date.now()];
    if (Number.isInteger(d.id)) {
      await env.DB.prepare("UPDATE rule_sets SET name = ?, mode = ?, starts_on = ?, ends_on = ?, description = ?, rules = ?, enabled = ?, updated_at = ? WHERE id = ?")
        .bind(...values, d.id).run();
      return json({ ok: true, id: d.id });
    }
    const r = await env.DB.prepare("INSERT INTO rule_sets (kind, name, mode, starts_on, ends_on, description, rules, enabled, updated_at) VALUES ('loadout', ?, ?, ?, ?, ?, ?, ?, ?)")
      .bind(...values).run();
    return json({ ok: true, id: r.meta.last_row_id });
  }
  if (method === "DELETE" && (m = /^\/rule-sets\/(\d+)$/.exec(path))) {
    await env.DB.prepare("DELETE FROM rule_sets WHERE id = ?").bind(Number(m[1])).run();
    return json({ ok: true });
  }

  // Rating groundwork: preview the awards of a period, or write them now (also while rating_enabled is off).
  if (method === "GET" && path === "/rating/preview") {
    const id = url.searchParams.get("period") ?? "";
    if (!periodById(id)) throw new HttpError(400, "bad_period");
    return json(await computeAwards(env.DB, id));
  }
  if (method === "POST" && path === "/rating/award") {
    const id = url.searchParams.get("period") ?? "";
    if (!periodById(id)) throw new HttpError(400, "bad_period");
    return json({ awarded: await awardPeriod(env.DB, id, Date.now()) });
  }
  if (method === "POST" && path === "/finalise") return json({ finalised: await finaliseExpired(env, Date.now()) });
  if (method === "GET" && path === "/periods") {
    const rows = await env.DB.prepare(
      `SELECT period_id AS id, mode, COUNT(*) AS runs, SUM(CASE WHEN status IN ('started', 'active') THEN 1 ELSE 0 END) AS open,
              MAX(started_at) AS last FROM runs GROUP BY period_id ORDER BY last DESC LIMIT 200`
    ).all();
    return json(rows.results);
  }
  if (method === "GET" && path === "/builds") {
    const builds = (await env.DB.prepare(
      `SELECT b.*, (SELECT COUNT(*) FROM runs r WHERE r.build_key = b.build_key) AS runs FROM builds b ORDER BY first_seen DESC`
    ).all()).results;
    const generations = (await env.DB.prepare("SELECT * FROM generations ORDER BY id DESC").all()).results;
    return json({ builds, generations });
  }
  if (method === "POST" && (m = /^\/builds\/([0-9a-f]{64}:\d+)\/decide$/.exec(path))) {
    const d = await body(req);
    if (d.verdict !== "same" && d.verdict !== "new") throw new HttpError(400, "bad_verdict");
    const generation = await decide(env.DB, m[1], d.verdict, "admin", str(d.note, 300), Date.now());
    return json({ ok: true, generation });
  }
  if (method === "GET" && path === "/settings") {
    return json((await env.DB.prepare("SELECT key, value FROM settings").all()).results);
  }
  if (method === "PUT" && (m = /^\/settings\/([a-z_]+)$/.exec(path))) {
    if (!["min_mod_version", "rating_enabled"].includes(m[1])) throw new HttpError(400, "unknown_setting");
    const d = await body(req);
    const value = str(d.value, 40) ?? "";
    if (m[1] === "rating_enabled" ? !["", "0", "1"].includes(value) : value && !/^\d+(\.\d+){0,3}$/.test(value)) throw new HttpError(400, "bad_value");
    await env.DB.prepare("INSERT INTO settings (key, value) VALUES (?, ?) ON CONFLICT (key) DO UPDATE SET value = excluded.value").bind(m[1], value).run();
    return json({ ok: true });
  }
  throw new HttpError(404, "not_found");
}

/** After a registry change: recompute category, subcategory and banned-mod reasons of finished runs. */
async function recategorise(env: Env, periodId?: string | null): Promise<number> {
  const reg = await registry(env);
  const sql = periodId
    ? env.DB.prepare("SELECT id, plugins, multiplayer, unranked_reasons, modded_options, loadout_issues FROM runs WHERE status IN ('finished', 'abandoned') AND period_id = ?").bind(periodId)
    : env.DB.prepare("SELECT id, plugins, multiplayer, unranked_reasons, modded_options, loadout_issues FROM runs WHERE status IN ('finished', 'abandoned') AND started_at > ?").bind(Date.now() - 8 * 86_400_000);
  const rows = (await sql.all<{ id: string; plugins: string; multiplayer: number; unranked_reasons: string; modded_options: string; loadout_issues: string }>()).results;
  const updates: D1PreparedStatement[] = [];
  for (const r of rows) {
    const cat = categorise(JSON.parse(r.plugins), !!r.multiplayer, reg, JSON.parse(r.modded_options || "[]"), JSON.parse(r.loadout_issues || "[]"));
    const reasons = (JSON.parse(r.unranked_reasons) as string[]).filter((x) => !x.startsWith("banned_mod:"));
    for (const g of cat.bannedMods) reasons.push("banned_mod:" + g);
    updates.push(env.DB.prepare("UPDATE runs SET category = ?, subcategory = ?, unranked_reasons = ?, ranked = ? WHERE id = ?")
      .bind(cat.category, cat.subcategory, JSON.stringify(reasons), reasons.length === 0 ? 1 : 0, r.id));
  }
  for (let i = 0; i < updates.length; i += 50) await env.DB.batch(updates.slice(i, i + 50));
  return updates.length;
}
