/**
 * Review flags: runs that look implausible next to the other players on the same worlds get "Need verifying".
 * Nothing here unranks or hides a run: an admin decides (approve, ask for a video, hide, ban). Automatic flags are
 * recomputed as more runs come in, so a flag that no longer holds clears itself; an admin's decision is never
 * overwritten.
 */

/** Damage, sleep and needs counted by the client from the start of the run (cumulative). */
export interface Vitals {
  hits: number;
  damage: number;
  bonesBroken: number;
  limbsLost: number;
  sleeps: number;
  sleepGameSeconds: number;
  meals: number;
  foodEaten: number;
  drinks: number;
  waterDrunk: number;
}

const VITAL_KEYS: [keyof Vitals, string][] = [
  ["hits", "Hits"], ["damage", "Damage"], ["bonesBroken", "BonesBroken"], ["limbsLost", "LimbsLost"],
  ["sleeps", "Sleeps"], ["sleepGameSeconds", "SleepGameSeconds"], ["meals", "Meals"], ["foodEaten", "FoodEaten"],
  ["drinks", "Drinks"], ["waterDrunk", "WaterDrunk"],
];

/** The client's VitalsTotals (PascalCase fields), checked; null when missing (clients before 0.5.0). */
export function parseVitals(v: unknown): Vitals | null {
  if (!v || typeof v !== "object") return null;
  const o = v as Record<string, unknown>;
  const out = {} as Vitals;
  for (const [key, field] of VITAL_KEYS) {
    const n = Number(o[field] ?? o[key]);
    out[key] = Number.isFinite(n) && n >= 0 ? Math.min(n, 1e9) : 0;
  }
  return out;
}

export function vitalsDelta(later: Vitals, earlier: Vitals | null): Vitals {
  const out = {} as Vitals;
  for (const [key] of VITAL_KEYS) out[key] = Math.max(0, later[key] - (earlier?.[key] ?? 0));
  return out;
}

/** Statuses: automatic "needs", or an admin's decision. Only "needs" and NULL are changed by the automatic check. */
export type ReviewStatus = "needs" | "video" | "approved" | "verified";
export const REVIEW_STATUSES: ReviewStatus[] = ["needs", "video", "approved", "verified"];
/** Shown on the leaderboards as "Need verifying". */
export const needsVerifying = (s: string | null | undefined) => s === "needs" || s === "video";

export const RULES = {
  /** Finishing the game faster than this (game seconds) is all but impossible honestly. */
  minGameSecondsForEnding: 3000,
  /** A layer counts as fast when it took less than this share of the median of the other players on it. */
  fastLayerShare: 0.25,
  /** Other runs needed on a layer before its time is compared. */
  minCohort: 5,
  /** Layers reached without a single hit before "no damage" is suspicious. */
  noDamageLayers: 4,
  /** Game time after which a run that never ate or never drank is suspicious. */
  needsGameSeconds: 7200,
  // Sleep is shown to the admin but judges nothing: multiplayer lobbies usually turn sleeping off. A sleep rule
  // would have to be solo only, or read the lobby's rules from Casualties: Together.
};

export interface ReviewLayer {
  idx: number;
  biomeDepth: number;
  layerSeed: string;
  gameTime: number;
  /** Came down in a drill pod; null: the client did not say (before 0.5.0). */
  arrivedByPod: boolean | null;
  vitals: Vitals | null;
}

export interface ReviewRun {
  id: string;
  outcome: string;
  gameTime: number;
  deepestBiome: number;
  /** Run totals at the end; null for clients that do not count them. */
  vitals: Vitals | null;
  layers: ReviewLayer[];
}

export interface LayerSpan {
  biomeDepth: number;
  layerSeed: string;
  seconds: number;
  /** Left in a drill pod (a short stay is normal); null: not known. */
  leftByPod: boolean | null;
  /** Left for the next layer or finished the game there; false: the run ended on it (death, quit). */
  completed: boolean;
}

/** Game time spent on each layer: up to the next checkpoint, the last one up to the end of the run. */
export function layerSpans(run: ReviewRun): LayerSpan[] {
  const out: LayerSpan[] = [];
  for (let i = 0; i < run.layers.length; i++) {
    const l = run.layers[i], next = run.layers[i + 1];
    const end = next ? next.gameTime : run.outcome === "Abandoned" ? null : run.gameTime;
    if (end == null) continue;
    out.push({ biomeDepth: l.biomeDepth, layerSeed: l.layerSeed, seconds: Math.max(0, end - l.gameTime),
      leftByPod: next ? next.arrivedByPod : false, completed: !!next || run.outcome.startsWith("Ending") });
  }
  return out;
}

export function median(values: number[]): number {
  const s = [...values].sort((a, b) => a - b);
  const m = s.length >> 1;
  return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2;
}

/** layerSeed -> times of the runs that got through that layer on foot (drill-pod exits and deaths left out). */
export type Cohorts = Map<string, { runId: string; seconds: number }[]>;

export function buildCohorts(runs: ReviewRun[]): Cohorts {
  const cohorts: Cohorts = new Map();
  for (const run of runs)
    for (const span of layerSpans(run)) {
      if (span.leftByPod === true || !span.completed) continue;
      const list = cohorts.get(span.layerSeed) ?? [];
      list.push({ runId: run.id, seconds: span.seconds });
      cohorts.set(span.layerSeed, list);
    }
  return cohorts;
}

/** Why a run needs verifying (empty: nothing found). */
export function reviewReasons(run: ReviewRun, cohorts: Cohorts): string[] {
  const reasons: string[] = [];
  if (run.outcome.startsWith("Ending") && run.gameTime < RULES.minGameSecondsForEnding) reasons.push("fast_game");

  // Only layers walked through: dying fast is no advantage, and a drill pod (or not knowing about one) explains a short stay.
  for (const span of layerSpans(run)) {
    if (span.leftByPod !== false || !span.completed) continue;
    const others = (cohorts.get(span.layerSeed) ?? []).filter((c) => c.runId !== run.id).map((c) => c.seconds);
    if (others.length < RULES.minCohort) continue;
    if (span.seconds < median(others) * RULES.fastLayerShare) reasons.push("fast_layer:" + span.biomeDepth);
  }

  const v = run.vitals ?? run.layers[run.layers.length - 1]?.vitals ?? null;
  if (v) {
    const layersReached = Math.max(run.deepestBiome, run.layers.length - 1);
    if (v.hits === 0 && layersReached >= RULES.noDamageLayers) reasons.push("no_damage");
    if (run.gameTime >= RULES.needsGameSeconds && v.meals === 0) reasons.push("no_food");
    if (run.gameTime >= RULES.needsGameSeconds && v.drinks === 0) reasons.push("no_water");
  }
  return reasons;
}

/** What the automatic check writes, given the current status: an admin's decision is kept. */
export function nextReview(current: string | null, reasons: string[]): string | null {
  if (current !== null && current !== "needs") return current;
  return reasons.length > 0 ? "needs" : null;
}
