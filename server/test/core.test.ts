import { test } from "node:test";
import assert from "node:assert/strict";
import { fnv1a64, layerSeed, splitMix64, toHex } from "../src/seedmath.ts";
import { periodAt, periodById } from "../src/periods.ts";
import { categorise, missingRequired, score, worldGenOptions, worldMismatch } from "../src/score.ts";
import { ratingPoints } from "../src/rating.ts";
import { checkDelivery, validateRules } from "../src/loadout.ts";

// Values taken from a real client log (BepInEx/LogOutput.log).
test("seed math matches the C# client", () => {
  assert.equal(toHex(splitMix64(fnv1a64("dailyseeds-dev|W-2026-W48|relaxed"))), "4d8afbe71efe18d2");
  assert.equal(layerSeed("4d8afbe71efe18d2", 0, 0, 0, false), "a0c443c427dc695c");
  assert.equal(layerSeed("2733ec7355e41d79", 0, 0, 0, false), "b6e0501c4ca4548a");
});

test("periods match the client ids", () => {
  const t = Date.UTC(2026, 10, 28, 17, 0); // 2026-11-28, a Saturday
  assert.equal(periodAt("Daily", t).id, "D-2026-11-28");
  assert.equal(periodAt("Weekly", t).id, "W-2026-W48");
  assert.equal(periodAt("Weekly", Date.UTC(2027, 0, 1)).id, "W-2026-W53"); // ISO year boundary
  assert.equal(periodAt("Weekly", Date.UTC(2026, 0, 1)).id, "W-2026-W01");
  for (const id of ["D-2026-11-28", "W-2026-W48", "W-2026-W53", "W-2026-W01"]) assert.equal(periodById(id)?.id, id);
  assert.equal(periodById("D-2026-02-30"), null);
});

test("score formula", () => {
  // 10 per metre, minus 1 per second.
  assert.equal(score({ maxDepth: 291.7, deepestBiome: 3, outcome: "Death", gameTime: 382 }), 2910 - 382);
  // Descent finished (+20000) and credits (+2000).
  assert.equal(score({ maxDepth: 3000, deepestBiome: 11, outcome: "EndingEscape", gameTime: 7200 }), 30000 + 20000 + 2000 - 7200);
  // Entered the ascent but died there: no credits.
  assert.equal(score({ maxDepth: 3000, deepestBiome: 10, outcome: "Death", gameTime: 7000 }), 30000 + 20000 - 7000);
  assert.equal(score({ maxDepth: 5, deepestBiome: 0, outcome: "Death", gameTime: 900 }), 0);
});

test("categories from the registry", () => {
  const reg = new Map<string, any>([["net.cucorelib", "vanilla"], ["com.casprepared.loadout", "prepared"], ["x.bad", "banned"]]);
  assert.deepEqual(categorise([{ guid: "net.cucorelib" }], false, reg).category, "vanilla");
  assert.deepEqual(categorise([{ guid: "unknown.mod" }], false, reg).category, "modded");
  assert.equal(categorise([{ guid: "com.casprepared.loadout" }], false, reg).category, "prepared");
  // Modded wins over Prepared.
  assert.equal(categorise([{ guid: "com.casprepared.loadout" }, { guid: "unknown.mod" }], false, reg).category, "modded");
  // Multiplayer is not a category.
  assert.equal(categorise([], true, reg).category, "vanilla");
  assert.deepEqual(categorise([{ guid: "x.bad" }], false, reg).bannedMods, ["x.bad"]);
  assert.equal(categorise([{ guid: "x.bad" }], false, reg).category, "modded");
  // A gameplay option of an allowed mod means Modded.
  assert.equal(categorise([{ guid: "net.cucorelib" }], false, reg, ["qol.game.disableradline"]).category, "modded");
});

test("no mod is required (QoL Unknown is optional again)", () => {
  assert.deepEqual(missingRequired([{ guid: "net.cucorelib" }]), []);
});

test("QoL options that change world generation are caught", () => {
  assert.deepEqual(worldGenOptions(["qol.game.disableradline", "qol.game.v6ilmenite"]), ["qol.game.v6ilmenite"]);
  assert.deepEqual(worldGenOptions(["qol.game.minigameqol"]), []);
});

test("rating points (placeholder table)", () => {
  assert.equal(ratingPoints(1, 50, "Daily"), 25);
  assert.equal(ratingPoints(10, 50, "Daily"), 1);
  assert.equal(ratingPoints(11, 50, "Daily"), 0);
  assert.equal(ratingPoints(1, 50, "Weekly"), 75);
});

test("loadout rules validation", () => {
  assert.equal(validateRules({ version: 1, budget: 150 }), null);
  assert.equal(validateRules({ version: 2 }), "version must be 1");
  assert.match(validateRules({ version: 1, budgett: 1 }) ?? "", /unknown rule/);
  assert.match(validateRules({ version: 1, allowOnly: true }) ?? "", /allowOnly/);
  assert.equal(validateRules({ version: 1, allowOnly: true, prices: { bandage: 5 } }), null);
});

test("loadout purchase check", () => {
  const rules = { version: 1, budget: 150, allowOnly: true, prices: { bandage: 5, pistol: 60 }, maxPerItem: 10 };
  const ok = { rulesHash: "h", kind: "first", budget: 150, cost: 80, items: [{ id: "bandage", count: 4, unitPrice: 5, cost: 20 }, { id: "pistol", count: 1, unitPrice: 60, cost: 60 }] };
  assert.deepEqual(checkDelivery(rules, "h", ok), []);
  assert.ok(checkDelivery(rules, "h", { ...ok, cost: 200, items: [{ id: "pistol", count: 3, unitPrice: 60, cost: 180 }] }).some((i) => i.startsWith("over budget")));
  assert.ok(checkDelivery(rules, "h", { ...ok, items: [{ id: "rifle", count: 1, unitPrice: 80, cost: 80 }] }).some((i) => i.includes("allowed list")));
  assert.ok(checkDelivery(rules, "h", { ...ok, rulesHash: null }).some((i) => i.includes("did not use")));
  assert.ok(checkDelivery(rules, "h", { ...ok, rulesHash: "other" }).some((i) => i.includes("changed")));
  // no server rules: CasPrepared's defaults (budget 100)
  assert.deepEqual(checkDelivery(null, null, { rulesHash: null, kind: "first", budget: 100, cost: 90, items: [{ id: "x", count: 2, unitPrice: 45, cost: 90 }] }), []);
  assert.ok(checkDelivery(null, null, { rulesHash: null, kind: "repeat", budget: 100, cost: 10, items: [] }).includes("repeat purchase not allowed"));
});

test("a broken loadout means Modded", () => {
  const reg = new Map<string, any>([["com.casprepared.loadout", "prepared"]]);
  assert.equal(categorise([{ guid: "com.casprepared.loadout" }], false, reg, [], ["over budget (160 of 150)"]).category, "modded");
});

test("world mismatch needs the other runs to agree", () => {
  assert.equal(worldMismatch(0, 2, 1), true); // two others agree, this one differs
  assert.equal(worldMismatch(1, 2, 1), false); // someone has the same tiles
  assert.equal(worldMismatch(0, 1, 1), false); // one other run is not enough
  assert.equal(worldMismatch(0, 2, 2), false); // the others disagree too: the layer is not reproducible yet
});

import { buildCohorts, layerSpans, nextReview, parseVitals, reviewReasons } from "../src/review.ts";
import type { ReviewRun } from "../src/review.ts";

const vit = (hits: number, meals: number, drinks: number) => parseVitals({ Hits: hits, Meals: meals, Drinks: drinks })!;
const reviewRun = (id: string, layerSeconds: number[], opts: Partial<ReviewRun> = {}): ReviewRun => {
  let t = 0;
  const layers = layerSeconds.map((s, i) => { const l = { idx: i, biomeDepth: i, layerSeed: "seed" + i, gameTime: t, arrivedByPod: false as boolean | null, vitals: null }; t += s; return l; });
  return { id, outcome: "Death", gameTime: t, deepestBiome: layerSeconds.length - 1, vitals: vit(5, 3, 3), layers, ...opts };
};

test("review: layer times come from the checkpoints, drill-pod exits are marked", () => {
  const r = reviewRun("a", [100, 200]);
  r.layers[1].arrivedByPod = true;
  const spans = layerSpans(r);
  assert.deepEqual(spans.map((s) => [s.seconds, s.leftByPod, s.completed]), [[100, true, true], [200, false, false]]);
  assert.equal(layerSpans({ ...r, outcome: "Abandoned" }).length, 1); // no end for the last layer
});

test("review: a layer far faster than everyone else on it is flagged", () => {
  const others = ["b", "c", "d", "e", "f"].map((id) => reviewRun(id, [600, 600]));
  const fast = reviewRun("a", [100, 600]);
  const cohorts = buildCohorts([...others, fast]);
  assert.deepEqual(reviewReasons(fast, cohorts), ["fast_layer:0"]);
  assert.deepEqual(reviewReasons(others[0], cohorts), []);
  // too few others: no comparison
  assert.deepEqual(reviewReasons(fast, buildCohorts([...others.slice(0, 4), fast])), []);
  // left in a drill pod: a short stay is normal
  const pod = reviewRun("a", [100, 600]);
  pod.layers[1].arrivedByPod = true;
  assert.deepEqual(reviewReasons(pod, buildCohorts([...others, pod])), []);
  // an older client that does not say whether it drilled: not compared
  const unknown = reviewRun("a", [100, 600]);
  unknown.layers[1].arrivedByPod = null;
  assert.deepEqual(reviewReasons(unknown, buildCohorts([...others, unknown])), []);
  // dying fast on a layer is no advantage
  const dead = reviewRun("a", [600, 60]);
  assert.deepEqual(reviewReasons(dead, buildCohorts([...others, dead])), []);
});

test("review: ending under an hour, no damage, no food or water", () => {
  const none = buildCohorts([]);
  assert.deepEqual(reviewReasons(reviewRun("a", [500, 500], { outcome: "EndingEscape" }), none), ["fast_game"]);
  assert.deepEqual(reviewReasons(reviewRun("a", [1000, 1000, 1000, 1000, 1000], { vitals: vit(0, 2, 2) }), none), ["no_damage"]);
  assert.deepEqual(reviewReasons(reviewRun("a", [4000, 4000], { vitals: vit(3, 0, 0) }), none), ["no_food", "no_water"]);
  assert.deepEqual(reviewReasons(reviewRun("a", [4000, 4000], { vitals: null }), none), []); // old clients: nothing to judge
});

test("review: an admin's decision is never overwritten", () => {
  assert.equal(nextReview(null, ["fast_game"]), "needs");
  assert.equal(nextReview("needs", []), null);
  assert.equal(nextReview("approved", ["fast_game"]), "approved");
  assert.equal(nextReview("video", []), "video");
});
