// Player rating (groundwork, not live): when a period closes, every board's leaders get points. The points table is a
// placeholder until the balance is decided; nothing is awarded unless the setting rating_enabled is "1". Admins can
// preview the awards of any period (GET /v1/admin/rating/preview?period=...) to tune the formula on real results.

import { boardRows, periodBoards } from "./boards.ts";
import type { BoardKey } from "./boards.ts";
import { periodById } from "./periods.ts";

/** Version of the rules, stored with every awarded period: a rebalanced formula can find and recompute old periods. */
export const RATING_RULES = "draft-1";

/** Placeholder: points for a place on one board. */
export function ratingPoints(rank: number, _entrants: number, mode: "Daily" | "Weekly"): number {
  const table = [25, 18, 15, 12, 10, 8, 6, 4, 2, 1];
  const base = table[rank - 1] ?? 0;
  return mode === "Weekly" ? base * 3 : base;
}

export interface Award extends BoardKey {
  steamId: string;
  persona: string | null;
  runId: string;
  rank: number;
  entrants: number;
  points: number;
}

/** Awards of a period from its current boards (nothing is written). */
export async function computeAwards(db: D1Database, periodId: string): Promise<Award[]> {
  const period = periodById(periodId);
  if (!period) return [];
  const mode = periodId.startsWith("W-") ? "Weekly" : "Daily";
  const awards: Award[] = [];
  for (const board of await periodBoards(db, periodId)) {
    const rows = await boardRows(db, board, 10_000);
    rows.forEach((r, i) => awards.push({
      ...board,
      steamId: r.steam_id,
      persona: r.persona,
      runId: r.id,
      rank: i + 1,
      entrants: rows.length,
      points: ratingPoints(i + 1, rows.length, mode),
    }));
  }
  return awards;
}

/** Writes (or rewrites) the awards of a period. Every ranked player is stored, also with 0 points, for balancing. */
export async function awardPeriod(db: D1Database, periodId: string, now: number): Promise<number> {
  const awards = await computeAwards(db, periodId);
  const stmts = [db.prepare("DELETE FROM rating_awards WHERE period_id = ?").bind(periodId)];
  for (const a of awards) {
    stmts.push(db.prepare(
      `INSERT INTO rating_awards (period_id, multiplayer, category, difficulty, generation, steam_id, run_id, rank, entrants, points, awarded_at)
       VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`
    ).bind(a.periodId, a.multiplayer, a.category, a.difficulty, a.generation, a.steamId, a.runId, a.rank, a.entrants, a.points, now));
  }
  stmts.push(db.prepare(
    "INSERT INTO rating_periods (period_id, rules, awarded_at) VALUES (?, ?, ?) ON CONFLICT (period_id) DO UPDATE SET rules = excluded.rules, awarded_at = excluded.awarded_at"
  ).bind(periodId, RATING_RULES, now));
  await db.batch(stmts);
  return awards.length;
}

/** Cron: awards periods that are over (grace time included), have no open runs left and were not awarded yet. */
export async function awardClosedPeriods(db: D1Database, now: number, graceMs: number): Promise<string[]> {
  const candidates = (await db.prepare(
    `SELECT DISTINCT period_id AS id FROM runs WHERE status IN ('finished', 'abandoned')
       AND period_id NOT IN (SELECT period_id FROM rating_periods) LIMIT 20`
  ).all<{ id: string }>()).results.map((r) => r.id);
  const done: string[] = [];
  for (const id of candidates) {
    const period = periodById(id);
    if (!period || now <= period.end + graceMs) continue;
    const open = await db.prepare("SELECT COUNT(*) AS n FROM runs WHERE period_id = ? AND status IN ('started', 'active')").bind(id).first<{ n: number }>();
    if ((open?.n ?? 0) > 0) continue;
    await awardPeriod(db, id, now);
    done.push(id);
  }
  return done;
}
