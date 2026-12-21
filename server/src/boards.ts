// One leaderboard board: period -> solo / multiplayer -> category -> difficulty, within one generation.

export interface BoardKey {
  periodId: string;
  multiplayer: number;
  category: string;
  difficulty: string;
  generation: number;
}

export interface BoardRow {
  id: string;
  review: string | null;
  video_url: string | null;
  steam_id: string;
  score: number;
  max_depth: number | null;
  game_time: number | null;
  real_time: number | null;
  outcome: string | null;
  character: number | null;
  finished_at: number;
  persona: string | null;
  avatar: string | null;
}

/** Ranked runs of a board, best run per player, best first (equal scores: earlier finish first). */
export async function boardRows(db: D1Database, b: BoardKey, limit: number): Promise<BoardRow[]> {
  const rows = await db.prepare(
    `SELECT * FROM (
       SELECT r.id, r.steam_id, r.score, r.max_depth, r.game_time, r.real_time, r.outcome, r.character, r.finished_at, r.review, r.video_url, p.persona, p.avatar,
              ROW_NUMBER() OVER (PARTITION BY r.steam_id ORDER BY r.score DESC, r.finished_at ASC) AS best
       FROM runs r JOIN players p ON p.steam_id = r.steam_id
       LEFT JOIN builds b ON b.build_key = r.build_key
       WHERE r.period_id = ? AND r.multiplayer = ? AND r.difficulty = ? AND r.generation = ? AND r.category = ? AND r.ranked = 1 AND r.hidden = 0
         AND p.banned = 0 AND r.status IN ('finished', 'abandoned') AND (b.status IS NULL OR b.status <> 'pending'))
     WHERE best = 1 ORDER BY score DESC, finished_at ASC LIMIT ?`
  ).bind(b.periodId, b.multiplayer, b.difficulty, b.generation, b.category, limit).all<BoardRow>();
  return rows.results;
}

/** Every board of a period that has ranked runs. */
export async function periodBoards(db: D1Database, periodId: string): Promise<BoardKey[]> {
  const rows = await db.prepare(
    `SELECT DISTINCT r.multiplayer, r.category, r.difficulty, r.generation
     FROM runs r LEFT JOIN builds b ON b.build_key = r.build_key
     WHERE r.period_id = ? AND r.ranked = 1 AND r.hidden = 0 AND r.status IN ('finished', 'abandoned')
       AND (b.status IS NULL OR b.status <> 'pending')`
  ).bind(periodId).all<{ multiplayer: number; category: string; difficulty: string; generation: number }>();
  return rows.results.map((r) => ({ periodId, ...r }));
}

export interface AllBoardRow extends BoardRow {
  multiplayer: number;
  category: string;
}

/**
 * The top of every board of one period, difficulty and generation (solo / multiplayer x category) in one query:
 * best run per player and board, at most `limit` rows per board. The game shows them all from one request.
 */
export async function allBoardRows(db: D1Database, periodId: string, difficulty: string, generation: number, limit: number): Promise<AllBoardRow[]> {
  const rows = await db.prepare(
    `SELECT * FROM (
       SELECT *, ROW_NUMBER() OVER (PARTITION BY multiplayer, category ORDER BY score DESC, finished_at ASC) AS place FROM (
         SELECT r.id, r.steam_id, r.multiplayer, r.category, r.score, r.max_depth, r.game_time, r.real_time, r.outcome, r.character,
                r.finished_at, r.review, r.video_url, p.persona, p.avatar,
                ROW_NUMBER() OVER (PARTITION BY r.multiplayer, r.category, r.steam_id ORDER BY r.score DESC, r.finished_at ASC) AS best
         FROM runs r JOIN players p ON p.steam_id = r.steam_id
         LEFT JOIN builds b ON b.build_key = r.build_key
         WHERE r.period_id = ? AND r.difficulty = ? AND r.generation = ? AND r.ranked = 1 AND r.hidden = 0
           AND p.banned = 0 AND r.status IN ('finished', 'abandoned') AND (b.status IS NULL OR b.status <> 'pending'))
       WHERE best = 1)
     WHERE place <= ? ORDER BY multiplayer, category, place`
  ).bind(periodId, difficulty, generation, limit).all<AllBoardRow>();
  return rows.results;
}
