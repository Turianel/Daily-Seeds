-- Daily Seeds leaderboard schema.

CREATE TABLE players (
  steam_id    TEXT PRIMARY KEY,
  persona     TEXT,
  avatar      TEXT,
  profile_at  INTEGER,                    -- unix ms of the last profile refresh
  banned      INTEGER NOT NULL DEFAULT 0,
  created_at  INTEGER NOT NULL
);

-- Mod registry, edited through the admin API / page without code changes.
--   vanilla   does not change the category (e.g. libraries, bug fixes)
--   prepared  loadout mod: Prepared subcategory
--   modded    Modded category (also the default for mods missing here)
--   banned    the run is unranked
CREATE TABLE mods (
  guid        TEXT PRIMARY KEY,
  name        TEXT NOT NULL,
  category    TEXT NOT NULL CHECK (category IN ('vanilla', 'prepared', 'modded', 'banned')),
  note        TEXT,
  updated_at  INTEGER NOT NULL
);

CREATE TABLE runs (
  id               TEXT PRIMARY KEY,
  token_hash       TEXT NOT NULL,
  steam_id         TEXT NOT NULL,
  verified         INTEGER NOT NULL,       -- 1 when the identity came from a Steam ticket
  mode             TEXT NOT NULL CHECK (mode IN ('Daily', 'Weekly')),
  period_id        TEXT NOT NULL,
  difficulty       TEXT NOT NULL,
  seed             TEXT NOT NULL,
  status           TEXT NOT NULL CHECK (status IN ('started', 'active', 'finished', 'abandoned', 'cancelled')),
  started_at       INTEGER NOT NULL,
  finished_at      INTEGER,
  mod_version      TEXT,
  multiplayer      INTEGER NOT NULL DEFAULT 0,
  plugins          TEXT NOT NULL DEFAULT '[]',   -- JSON [{guid,name,version,sha256}]
  character        INTEGER,
  category         TEXT,                   -- vanilla | modded | multiplayer
  subcategory      TEXT,                   -- prepared | NULL
  ranked           INTEGER NOT NULL DEFAULT 0,
  unranked_reasons TEXT NOT NULL DEFAULT '[]',   -- JSON string list
  outcome          TEXT,
  max_depth        REAL,
  deepest_biome    INTEGER,
  game_time        REAL,
  score            INTEGER,
  hidden           INTEGER NOT NULL DEFAULT 0,
  record           TEXT                    -- full client record (JSON) for review
);

-- One Daily attempt per player, period and difficulty (a cancelled start gives it back).
CREATE UNIQUE INDEX runs_daily_attempt ON runs (steam_id, period_id, difficulty)
  WHERE mode = 'Daily' AND status <> 'cancelled';
CREATE INDEX runs_board ON runs (period_id, difficulty, category, ranked, score DESC);
CREATE INDEX runs_open ON runs (status, period_id);
CREATE INDEX runs_player ON runs (steam_id, started_at);

-- Layer checkpoints, sent when each layer finishes generating.
CREATE TABLE layers (
  run_id          TEXT NOT NULL,
  idx             INTEGER NOT NULL,        -- 0-based order within the run
  biome_depth     INTEGER NOT NULL,
  total_traveled  INTEGER NOT NULL,
  endless_loops   INTEGER NOT NULL,
  layer_seed      TEXT NOT NULL,
  blocks          TEXT,
  entities        TEXT,
  entity_names    TEXT,
  fluid           TEXT,
  game_time       REAL NOT NULL,
  max_depth       REAL NOT NULL,
  received_at     INTEGER NOT NULL,
  PRIMARY KEY (run_id, idx)
);
CREATE INDEX layers_fingerprint ON layers (layer_seed, blocks);

INSERT INTO mods (guid, name, category, note, updated_at) VALUES
  ('dailyseeds.cu', 'Daily Seeds', 'vanilla', 'this mod', 0),
  ('net.cucorelib', 'CUCoreLib', 'vanilla', 'library', 0),
  ('mcshooturface.casualtiesunknown.safespawnfix', 'Safe Spawn Fix', 'vanilla', 'bug fix', 0),
  ('CasualtiesMP', 'Casualties Together', 'vanilla', 'multiplayer is its own category, decided by the session', 0),
  ('com.casprepared.loadout', 'CasPrepared', 'prepared', 'loadout mod', 0),
  ('com.casprepared.standalone', 'CasPrepared Standalone', 'prepared', 'loadout mod', 0),
  ('mcshooturface.casualtiesunknown.starterkits', 'Starter Kits', 'prepared', 'loadout mod', 0),
  ('org.bepinex.plugins.qol_unknown', 'QoL Unknown', 'banned', 'changes world generation; the client refuses seeded runs with it', 0);
