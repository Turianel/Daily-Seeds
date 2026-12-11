// Loadout rules of the Prepared category (LOADOUT_CONTRACT.md, CasPrepared Interop API v2): which rule set applies
// to a period, validation of rule JSON typed in /admin, and the check of every purchase a client reports.

import { periodById } from "./periods.ts";

type Kind = "int" | "number" | "bool" | "prices" | "ids" | "provider";

/** Every rule key CasPrepared accepts (format version 1). Unknown keys are refused, like CasPrepared does. */
export const RULE_KEYS: Record<string, Kind> = {
  version: "int", provider: "provider", allowOnly: "bool", prices: "prices", banned: "ids",
  maxPerItem: "int", maxTotalItems: "int", budget: "int", priceMultiplier: "number",
  windowSeconds: "int", maxDistance: "number", crateLifetimeSeconds: "int", starterKitsPhysical: "bool",
  randomCondition: "bool", conditionMinPercent: "int", conditionMaxPercent: "int", wetChancePercent: "int",
  fillMinPercent: "int", fillMaxPercent: "int", quickstartCrate: "bool", quickstartRandomCondition: "bool",
  repeatEnabled: "bool", repeatEveryLayers: "int", repeatBudget: "int",
};

/** CasPrepared's defaults: they apply to every key a rule set leaves out, and to seeded runs without rules. */
export const DEFAULTS = { budget: 100, priceMultiplier: 1, maxPerItem: 50, maxTotalItems: 200, repeatEnabled: false, repeatBudget: 0 };

/** Problem with a rule set typed in /admin, or null. CasPrepared checks item ids itself when the run starts. */
export function validateRules(rules: unknown): string | null {
  if (!rules || typeof rules !== "object" || Array.isArray(rules)) return "rules must be a JSON object";
  const r = rules as Record<string, unknown>;
  if (r.version !== 1) return "version must be 1";
  for (const [key, value] of Object.entries(r)) {
    const kind = RULE_KEYS[key];
    if (!kind) return `unknown rule '${key}'`;
    if (kind === "int" && !Number.isInteger(value)) return `${key} must be a whole number`;
    if (kind === "number" && typeof value !== "number") return `${key} must be a number`;
    if (kind === "bool" && typeof value !== "boolean") return `${key} must be true or false`;
    if (kind === "provider" && !["casprepared", "starterkits", "none"].includes(value as string)) return "provider must be casprepared, starterkits or none";
    if (kind === "ids" && !(Array.isArray(value) && value.every((x) => typeof x === "string"))) return `${key} must be a list of item ids`;
    if (kind === "prices" && !(value && typeof value === "object" && !Array.isArray(value) && Object.values(value).every((x) => typeof x === "number" && x >= 0)))
      return "prices must map item ids to prices";
  }
  if (r.maxPerItem !== undefined && ((r.maxPerItem as number) < 1 || (r.maxPerItem as number) > 50)) return "maxPerItem must be 1-50";
  if (r.maxTotalItems !== undefined && ((r.maxTotalItems as number) < 1 || (r.maxTotalItems as number) > 200)) return "maxTotalItems must be 1-200";
  if (r.allowOnly === true) {
    if ((r.provider ?? "casprepared") === "casprepared" && Object.keys((r.prices as object) ?? {}).length === 0) return "allowOnly needs at least one item in prices";
    if (r.priceMultiplier !== undefined && r.priceMultiplier !== 1) return "allowOnly needs priceMultiplier 1";
  }
  return null;
}

export interface ResolvedRules {
  id: number;
  name: string;
  description: string | null;
  event: boolean;
  rules: Record<string, any>;
}

const isoDate = (ms: number) => new Date(ms).toISOString().slice(0, 10);

/** Rule set of a period: an event covering the period's start, else the mode's default, else the common default. */
export async function resolveRules(db: D1Database, periodId: string, kind = "loadout"): Promise<ResolvedRules | null> {
  const period = periodById(periodId);
  if (!period) return null;
  const day = isoDate(period.start);
  const row =
    (await db.prepare(
      `SELECT * FROM rule_sets WHERE kind = ? AND enabled = 1 AND starts_on IS NOT NULL AND starts_on <= ? AND (ends_on IS NULL OR ends_on >= ?)
         AND (mode IS NULL OR mode = ?) ORDER BY (mode IS NULL), starts_on DESC, id DESC LIMIT 1`
    ).bind(kind, day, day, period.mode).first<any>()) ??
    (await db.prepare(
      `SELECT * FROM rule_sets WHERE kind = ? AND enabled = 1 AND starts_on IS NULL AND (mode IS NULL OR mode = ?)
       ORDER BY (mode IS NULL), id DESC LIMIT 1`
    ).bind(kind, period.mode).first<any>());
  if (!row) return null;
  try {
    return { id: row.id, name: row.name, description: row.description, event: row.starts_on != null, rules: JSON.parse(row.rules) };
  } catch {
    return null;
  }
}

/**
 * Problems of one purchase (CasPrepared's delivered JSON) under the run's rules; empty when it is fine.
 * <paramref name="rules"/> null: the run had no server rules and CasPrepared's defaults applied.
 * <paramref name="startHash"/>: CasPrepared's hash of the rules right after Daily Seeds set them.
 */
export function checkDelivery(rules: Record<string, any> | null, startHash: string | null, d: any): string[] {
  const issues: string[] = [];
  if (!d || typeof d !== "object") return ["purchase report unreadable"];
  const r = { ...DEFAULTS, ...(rules ?? {}) } as Record<string, any>;
  const hash = typeof d.rulesHash === "string" ? d.rulesHash : null;
  if (rules && !hash) issues.push("CasPrepared did not use the period's rules");
  if (!rules && hash) issues.push("loadout rules that did not come from the server");
  if (rules && hash && startHash && hash !== startHash) issues.push("loadout rules changed during the run");
  if (r.provider === "none") issues.push("items bought in a run without items");

  const kind = String(d.kind ?? "");
  if (kind === "repeat" && !r.repeatEnabled) issues.push("repeat purchase not allowed");
  const budget = kind === "repeat" && r.repeatBudget > 0 ? r.repeatBudget : r.budget;
  if (Number(d.budget) !== budget) issues.push(`budget ${d.budget} instead of ${budget}`);

  const prices: Record<string, number> = r.prices ?? {};
  const banned = new Set<string>(r.banned ?? []);
  const items: any[] = Array.isArray(d.items) ? d.items : [];
  let total = 0, count = 0;
  for (const it of items) {
    const id = String(it?.id ?? "?");
    const n = Number(it?.count) || 0;
    const cost = Number(it?.cost) || 0;
    count += n;
    total += cost;
    if (n > r.maxPerItem) issues.push(`${n}x ${id} (at most ${r.maxPerItem})`);
    if (banned.has(id)) issues.push(`${id} is banned`);
    if (r.allowOnly && !(id in prices)) issues.push(`${id} is not on the allowed list`);
    if (id in prices && Number(it?.unitPrice) !== prices[id]) issues.push(`${id} priced ${it?.unitPrice} instead of ${prices[id]}`);
    if (r.priceMultiplier === 1 && Math.abs(cost - Math.ceil((Number(it?.unitPrice) || 0) * n)) > 1) issues.push(`${id} cost does not match its price`);
  }
  if (count > r.maxTotalItems) issues.push(`${count} items (at most ${r.maxTotalItems})`);
  if (Math.abs(total - (Number(d.cost) || 0)) > 1) issues.push("total cost does not match the items");
  if (Math.max(total, Number(d.cost) || 0) > budget) issues.push(`over budget (${Math.max(total, Number(d.cost) || 0)} of ${budget})`);
  return [...new Set(issues)];
}

/** Short public summary of a rule set for players (menu, site). */
export function publicRules(res: ResolvedRules | null) {
  if (!res) return null;
  const r = { ...DEFAULTS, ...res.rules } as Record<string, any>;
  return {
    name: res.name,
    description: res.description,
    event: res.event,
    provider: r.provider ?? "casprepared",
    budget: r.budget,
    priceMultiplier: r.priceMultiplier,
    allowOnly: !!r.allowOnly,
    prices: r.prices ?? {},
    banned: r.banned ?? [],
    maxPerItem: r.maxPerItem,
    maxTotalItems: r.maxTotalItems,
    repeat: r.repeatEnabled ? { everyLayers: r.repeatEveryLayers ?? 3, budget: r.repeatBudget > 0 ? r.repeatBudget : r.budget } : null,
    rules: res.rules,
  };
}
