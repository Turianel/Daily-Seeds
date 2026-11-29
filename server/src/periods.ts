// Leaderboard periods. Must match DailySeeds.Core.SeedSchedule in the client exactly:
// Daily "D-yyyy-MM-dd" (UTC day), Weekly "W-yyyy-Www" (ISO 8601 week, Monday start, UTC).

export type Mode = "Daily" | "Weekly";

export interface Period {
  mode: Mode;
  id: string;
  start: number; // unix ms, inclusive
  end: number; // unix ms, exclusive
}

const DAY = 86_400_000;
const pad = (n: number) => String(n).padStart(2, "0");

export function periodAt(mode: Mode, now: number): Period {
  const day = Math.floor(now / DAY) * DAY;
  const d = new Date(day);
  if (mode === "Daily") {
    const id = `D-${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}-${pad(d.getUTCDate())}`;
    return { mode, id, start: day, end: day + DAY };
  }
  const dayOfWeek = (d.getUTCDay() + 6) % 7; // Monday = 0
  const monday = day - dayOfWeek * DAY;
  const thursday = new Date(monday + 3 * DAY);
  const isoYear = thursday.getUTCFullYear();
  const dayOfYear = Math.floor((thursday.getTime() - Date.UTC(isoYear, 0, 1)) / DAY) + 1;
  const week = Math.floor((dayOfYear - 1) / 7) + 1;
  return { mode, id: `W-${isoYear}-W${pad(week)}`, start: monday, end: monday + 7 * DAY };
}

/** Parses a period id back to its period (null when malformed). */
export function periodById(id: string): Period | null {
  let m = /^D-(\d{4})-(\d{2})-(\d{2})$/.exec(id);
  if (m) {
    const p = periodAt("Daily", Date.UTC(+m[1], +m[2] - 1, +m[3]));
    return p.id === id ? p : null;
  }
  m = /^W-(\d{4})-W(\d{2})$/.exec(id);
  if (m) {
    // ISO week 1 contains January 4th.
    const jan4 = Date.UTC(+m[1], 0, 4);
    const p = periodAt("Weekly", jan4 + (+m[2] - 1) * 7 * DAY);
    return p.id === id ? p : null;
  }
  return null;
}

export const DIFFICULTIES = ["normal", "relaxed", "paradise", "desolate", "unchipped", "endless"] as const;
export type Difficulty = (typeof DIFFICULTIES)[number];
export const isDifficulty = (s: unknown): s is Difficulty => DIFFICULTIES.includes(s as Difficulty);
