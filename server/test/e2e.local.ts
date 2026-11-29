// End-to-end check against `npm run dev` (AUTH_MODE=trust, ADMIN_TOKEN from .dev.vars.example).
// Run: node test/e2e.local.ts   (not part of `npm test`, it needs the local server)
import assert from "node:assert/strict";
import { layerSeed } from "../src/seedmath.ts";

const BASE = process.env.BASE ?? "http://127.0.0.1:8787";
const ADMIN = process.env.ADMIN ?? "local-dev-admin-token";
const steamId = "765611980" + String(Math.floor(Math.random() * 1e8)).padStart(8, "0");

async function call(method: string, path: string, body?: unknown, admin = false) {
  const res = await fetch(BASE + path, {
    method,
    headers: { "content-type": "application/json", ...(admin ? { authorization: `Bearer ${ADMIN}` } : {}) },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  return { status: res.status, body: (await res.json()) as any };
}

const plugins = [{ Guid: "net.cucorelib", Name: "CUCoreLib", Version: "1.0", Sha256: "aa" }];
const BUILD_A = "a".repeat(64);
const game = { gameHash: BUILD_A, gameVersion: "1.0.2", determinism: 1, modVersion: "0.1.0" };
const periods = await call("GET", "/v1/periods");
assert.equal(periods.status, 200);
console.log("periods", periods.body.daily.id, periods.body.weekly.id);

// Daily: one attempt per difficulty.
const start = await call("POST", "/v1/runs/start", { ...game, steamId, mode: "Daily", difficulty: "normal", plugins, multiplayer: false, character: 0, modVersion: "0.2.0" });
assert.equal(start.status, 200, JSON.stringify(start.body));
const { runId, token, seed } = start.body;
const again = await call("POST", "/v1/runs/start", { ...game, steamId, mode: "Daily", difficulty: "normal", plugins });
assert.equal(again.status, 409);
console.log("second daily attempt refused:", again.body.error);

// Three descent layers.
let traveled = 0;
for (let i = 0; i < 3; i++) {
  const r = await call("POST", `/v1/runs/${runId}/layer`, {
    token, idx: i, biomeDepth: i, totalTraveled: traveled, endlessLoops: 0, layerSeed: layerSeed(seed, i, traveled, 0, false),
    blocks: "00000000000000" + i + "a", entities: "1", entityNames: "2", fluid: "3", gameTime: 1 + i, maxDepth: traveled + 50,
  });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  traveled += 300;
}
// Replaying layer 1 (older save) is noted.
const replay = await call("POST", `/v1/runs/${runId}/layer`, { token, idx: 1, biomeDepth: 1, totalTraveled: 300, endlessLoops: 0, layerSeed: layerSeed(seed, 1, 300, 0, false), gameTime: 2, maxDepth: 350 });
assert.equal(replay.body.replayed, true);

const finish = await call("POST", `/v1/runs/${runId}/finish`, {
  token,
  record: { Outcome: "Death", MaxDescentDepthMeters: 812.4, DeepestBiome: 2, GameTime: 3, Character: 1, Integrity: { Plugins: plugins } },
});
assert.equal(finish.status, 200, JSON.stringify(finish.body));
console.log("finish", finish.body);
assert.equal(finish.body.score, 8120 - 3);
assert.deepEqual(finish.body.reasons, ["layer_replayed"]);

// A clean Weekly run appears on the board.
const w = await call("POST", "/v1/runs/start", { ...game, steamId, mode: "Weekly", difficulty: "relaxed", plugins, character: 2 });
const wl = await call("POST", `/v1/runs/${w.body.runId}/layer`, { token: w.body.token, idx: 0, biomeDepth: 0, totalTraveled: 0, endlessLoops: 0, layerSeed: layerSeed(w.body.seed, 0, 0, 0, false), gameTime: 1, maxDepth: 40 });
assert.equal(wl.status, 200);
const wf = await call("POST", `/v1/runs/${w.body.runId}/finish`, { token: w.body.token, record: { Outcome: "Death", MaxDescentDepthMeters: 120, DeepestBiome: 0, GameTime: 2, Character: 2, Integrity: { Plugins: plugins } } });
assert.equal(wf.body.ranked, true, JSON.stringify(wf.body));
const board = await call("GET", `/v1/leaderboard?period=${periods.body.weekly.id}&difficulty=relaxed`);
assert.ok(board.body.entries.some((e: any) => e.score === 1198));
console.log("weekly board top:", board.body.entries[0]);

// Wrong layer seed is caught.
const bad = await call("POST", "/v1/runs/start", { ...game, steamId, mode: "Weekly", difficulty: "paradise", plugins });
await call("POST", `/v1/runs/${bad.body.runId}/layer`, { token: bad.body.token, idx: 0, biomeDepth: 0, totalTraveled: 0, endlessLoops: 0, layerSeed: "0123456789abcdef", gameTime: 1, maxDepth: 10 });
const badF = await call("POST", `/v1/runs/${bad.body.runId}/finish`, { token: bad.body.token, record: { Outcome: "Death", MaxDescentDepthMeters: 10, GameTime: 1, Integrity: { Plugins: plugins } } });
assert.ok(badF.body.reasons.includes("layer_seed_mismatch"));

// Admin: an unknown mod moves the run to Modded; registering it as vanilla moves it back.
const m = await call("POST", "/v1/runs/start", { ...game, steamId, mode: "Weekly", difficulty: "desolate", plugins: [...plugins, { Guid: "test.unknown.mod", Name: "Unknown" }] });
await call("POST", `/v1/runs/${m.body.runId}/layer`, { token: m.body.token, idx: 0, biomeDepth: 0, totalTraveled: 0, endlessLoops: 0, layerSeed: layerSeed(m.body.seed, 0, 0, 0, false), gameTime: 1, maxDepth: 10 });
const mf = await call("POST", `/v1/runs/${m.body.runId}/finish`, { token: m.body.token, record: { Outcome: "Death", MaxDescentDepthMeters: 10, GameTime: 1, Integrity: { Plugins: [...plugins, { Guid: "test.unknown.mod", Name: "Unknown" }] } } });
assert.equal(mf.body.category, "modded");
assert.equal((await call("GET", "/v1/admin/mods/seen", undefined, false)).status, 401);
const seen = await call("GET", "/v1/admin/mods/seen", undefined, true);
assert.ok(seen.body.some((x: any) => x.guid === "test.unknown.mod"));
const put = await call("PUT", "/v1/admin/mods/test.unknown.mod", { name: "Unknown", category: "vanilla" }, true);
assert.ok(put.body.recategorised > 0);
const vb = await call("GET", `/v1/leaderboard?period=${periods.body.weekly.id}&difficulty=desolate&category=vanilla`);
assert.ok(vb.body.entries.length > 0);
await call("DELETE", "/v1/admin/mods/test.unknown.mod", undefined, true);

// Cancel before the first layer gives the daily attempt back.
const c = await call("POST", "/v1/runs/start", { ...game, steamId, mode: "Daily", difficulty: "endless", plugins });
assert.equal((await call("POST", `/v1/runs/${c.body.runId}/cancel`, { token: c.body.token })).status, 200);
assert.equal((await call("POST", "/v1/runs/start", { ...game, steamId, mode: "Daily", difficulty: "endless", plugins })).status, 200);

// ---- game builds ----
// Old mod without a game hash is told to update.
const old = await call("POST", "/v1/runs/start", { steamId, mode: "Weekly", difficulty: "normal", plugins, modVersion: "0.0.9" });
assert.equal(old.status, 426);

async function playLayer0(build: string, blocks: string, difficulty: string) {
  const s = await call("POST", "/v1/runs/start", { ...game, gameHash: build, steamId, mode: "Weekly", difficulty, plugins });
  assert.equal(s.status, 200, JSON.stringify(s.body));
  const l = await call("POST", `/v1/runs/${s.body.runId}/layer`, { token: s.body.token, idx: 0, biomeDepth: 0, totalTraveled: 0, endlessLoops: 0,
    layerSeed: layerSeed(s.body.seed, 0, 0, 0, false), blocks, gameTime: 1, maxDepth: 5 });
  assert.equal(l.status, 200);
  return s.body;
}
// Reference on build A, then a minor patch B with the same tiles joins the generation.
const genA = (await playLayer0(BUILD_A, "00000000000000b1", "unchipped")).generation;
const b = await playLayer0("b".repeat(64), "00000000000000b1", "unchipped");
assert.equal(b.buildPending, true);
let builds = (await call("GET", "/v1/admin/builds", undefined, true)).body.builds;
assert.equal(builds.find((x: any) => x.game_hash === "b".repeat(64)).status, "same");
// Build C changes generation: new generation, A and B retired.
await playLayer0("c".repeat(64), "00000000000000c1", "unchipped");
builds = (await call("GET", "/v1/admin/builds", undefined, true)).body.builds;
const buildC = builds.find((x: any) => x.game_hash === "c".repeat(64));
assert.equal(buildC.status, "new");
assert.equal(buildC.generation, genA + 1);
const retired = await call("POST", "/v1/runs/start", { ...game, steamId, mode: "Weekly", difficulty: "normal", plugins });
assert.equal(retired.status, 409);
assert.equal(retired.body.error, "outdated_game");
// Seeds of the new generation differ.
const c2 = await call("POST", "/v1/runs/start", { ...game, gameHash: "c".repeat(64), steamId, mode: "Weekly", difficulty: "relaxed", plugins });
assert.notEqual(c2.body.seed, w.body.seed);
// History and public page.
assert.ok((await call("GET", "/v1/periods/history")).body.periods.length > 0);
assert.equal((await fetch(BASE + "/leaderboard")).status, 200);

console.log("e2e OK");
