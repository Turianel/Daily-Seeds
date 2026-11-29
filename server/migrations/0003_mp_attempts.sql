-- Multiplayer has its own Daily attempt per difficulty: playing a Daily alone does not use the
-- multiplayer attempt, and the other way round.
DROP INDEX runs_daily_attempt;
CREATE UNIQUE INDEX runs_daily_attempt ON runs (steam_id, period_id, difficulty, generation, multiplayer)
  WHERE mode = 'Daily' AND status <> 'cancelled';
