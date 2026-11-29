-- Game builds and generations.
-- A build is one game assembly (SHA-256 of Assembly-CSharp) combined with the mod's determinism version.
-- A generation is a span of time in which every accepted build produces the same worlds. A build that
-- changes world generation starts a new generation: boards of the running periods close (final) and
-- continue as a new part with fresh Daily attempts. A patch that leaves generation alone joins the
-- current generation and changes nothing for players.

CREATE TABLE generations (
  id          INTEGER PRIMARY KEY,
  started_at  INTEGER NOT NULL,
  reason      TEXT
);
INSERT INTO generations (id, started_at, reason) VALUES (1, 0, 'initial');

CREATE TABLE builds (
  build_key     TEXT PRIMARY KEY,         -- "<game sha256>:<determinism version>"
  game_version  TEXT,
  game_hash     TEXT NOT NULL,
  determinism   INTEGER NOT NULL,
  generation    INTEGER,                  -- NULL while pending
  status        TEXT NOT NULL CHECK (status IN ('pending', 'same', 'new', 'retired')),
  first_seen    INTEGER NOT NULL,
  decided_at    INTEGER,
  decided_by    TEXT,                     -- 'auto' (fingerprints) | 'admin' | 'first'
  evidence      TEXT
);

-- Server settings editable from /admin (e.g. min_mod_version).
CREATE TABLE settings (
  key    TEXT PRIMARY KEY,
  value  TEXT NOT NULL
);

ALTER TABLE runs ADD COLUMN build_key TEXT;
ALTER TABLE runs ADD COLUMN game_version TEXT;
ALTER TABLE runs ADD COLUMN generation INTEGER NOT NULL DEFAULT 1;

DROP INDEX runs_daily_attempt;
CREATE UNIQUE INDEX runs_daily_attempt ON runs (steam_id, period_id, difficulty, generation)
  WHERE mode = 'Daily' AND status <> 'cancelled';
DROP INDEX runs_board;
CREATE INDEX runs_board ON runs (period_id, difficulty, generation, category, ranked, score DESC);
CREATE INDEX runs_build ON runs (build_key);
