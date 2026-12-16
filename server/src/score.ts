// Score and category rules. Clients only report facts; everything here is decided by the server.

export type Outcome = "Death" | "EndingResolved" | "EndingEscape" | "EndingMerc" | "Abandoned" | "InProgress";
export const OUTCOMES: Outcome[] = ["Death", "EndingResolved", "EndingEscape", "EndingMerc", "Abandoned", "InProgress"];
const ENDINGS: Outcome[] = ["EndingResolved", "EndingEscape", "EndingMerc"];

/** biomeDepth of the ascent layer (the 11th): reaching it means the 10 descent layers are done. */
export const ASCENT_LAYER = 10;

export const SCORE = {
  perMetre: 10,
  descentComplete: 20_000, // finished layer 10 and entered the ascent (layer 11)
  credits: 2_000, // reached an ending (final credits)
  perSecond: 1, // subtracted per second of in-game time
};

export interface ScoreInput {
  /** Deepest point on the descent layers (biomeDepth 0..9) in metres. The ascent counts from ~300 m back to 0 and is ignored. */
  maxDepth: number;
  deepestBiome: number;
  outcome: Outcome;
  gameTime: number; // seconds
}

export function score(r: ScoreInput): number {
  let s = Math.floor(Math.max(0, r.maxDepth)) * SCORE.perMetre;
  if (r.deepestBiome >= ASCENT_LAYER) s += SCORE.descentComplete;
  if (ENDINGS.includes(r.outcome)) s += SCORE.credits;
  s -= Math.floor(Math.max(0, r.gameTime)) * SCORE.perSecond;
  return Math.max(0, s);
}

/** Mods every seeded run needs. Empty since determinism 4: Daily Seeds seeds the world alone (QoL is optional). */
export const REQUIRED_MODS: { guid: string; name: string }[] = [];

/**
 * QoL Unknown options that change world generation (v6ilmenite: the alpha versions' ilmenite blocks). A seeded run
 * cannot start with one, and one reported by the finished run makes it unranked, whichever list the client put it in
 * (0.3.x clients report it as a Modded option).
 */
export const WORLDGEN_OPTIONS = ["qol.game.v6ilmenite"];
export const worldGenOptions = (options: string[]): string[] => options.filter((o) => WORLDGEN_OPTIONS.includes(o));

/** Names of the required mods missing from a plugin list. */
export function missingRequired(plugins: PluginInfo[]): string[] {
  return REQUIRED_MODS.filter(r => !plugins.some(p => p.guid === r.guid)).map(r => r.name);
}

export type ModCategory = "vanilla" | "prepared" | "modded" | "banned";
export interface PluginInfo {
  guid: string;
  name?: string;
  version?: string;
  sha256?: string;
}

export interface Categorised {
  category: "vanilla" | "prepared" | "modded";
  /** Unused since categories became Vanilla / Prepared / Modded; kept for the column. */
  subcategory: null;
  unknownMods: string[];
  bannedMods: string[];
}

/**
 * Category from the mod registry. Modded wins over Prepared (a loadout mod together with any other
 * gameplay mod is Modded). Unknown mods count as Modded; a banned mod makes the run unranked.
 * Multiplayer is not a category: it is the top level of the boards (runs.multiplayer).
 */
export function categorise(plugins: PluginInfo[], _multiplayer: boolean, registry: Map<string, ModCategory>, moddedOptions: string[] = [],
  loadoutIssues: string[] = []): Categorised {
  // Gameplay options of an otherwise allowed mod (e.g. QoL Unknown's "disable rad line") also mean Modded,
  // and so does a loadout that broke the period's rules (LOADOUT_CONTRACT.md).
  let modded = moddedOptions.length > 0 || loadoutIssues.length > 0;
  let prepared = false;
  const unknownMods: string[] = [];
  const bannedMods: string[] = [];
  for (const p of plugins) {
    const c = registry.get(p.guid);
    if (c === undefined) {
      unknownMods.push(p.guid);
      modded = true;
    } else if (c === "modded") modded = true;
    else if (c === "prepared") prepared = true;
    else if (c === "banned") bannedMods.push(p.guid);
  }
  // A banned mod (e.g. one that changes world generation) also files the run as Modded, so its worlds
  // never serve as the reference for fingerprint checks.
  if (bannedMods.length > 0) modded = true;
  return { category: modded ? "modded" : prepared ? "prepared" : "vanilla", subcategory: null, unknownMods, bannedMods };
}

/**
 * Whether a layer's tiles count as a different world: at least two other runs on the same layer seed, none of them
 * with these tiles, and those others agreeing with each other. When the others disagree among themselves the layer
 * is not reproducible for anyone yet, so nobody is flagged for it.
 */
export function worldMismatch(same: number, diff: number, variants: number): boolean {
  return same === 0 && diff >= 2 && variants === 1;
}
