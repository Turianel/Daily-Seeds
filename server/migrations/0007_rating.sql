-- Player rating (groundwork, not live until the setting rating_enabled is "1"): when a period closes, every ranked
-- player of every board gets a place and points (src/rating.ts). Stored per period so a rebalanced formula can
-- recompute old periods (rating_periods.rules).
CREATE TABLE rating_awards (
  period_id    TEXT NOT NULL,
  multiplayer  INTEGER NOT NULL,
  category     TEXT NOT NULL,
  difficulty   TEXT NOT NULL,
  generation   INTEGER NOT NULL,
  steam_id     TEXT NOT NULL,
  run_id       TEXT NOT NULL,
  rank         INTEGER NOT NULL,
  entrants     INTEGER NOT NULL,
  points       INTEGER NOT NULL,
  awarded_at   INTEGER NOT NULL,
  PRIMARY KEY (period_id, multiplayer, category, difficulty, generation, steam_id)
);
CREATE INDEX rating_awards_player ON rating_awards (steam_id, period_id);

CREATE TABLE rating_periods (
  period_id   TEXT PRIMARY KEY,
  rules       TEXT NOT NULL,
  awarded_at  INTEGER NOT NULL
);
