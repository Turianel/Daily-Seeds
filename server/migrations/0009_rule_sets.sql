-- Rule sets edited in /admin (Settings). kind 'loadout': loadout rules of the Prepared category (LOADOUT_CONTRACT.md),
-- handed to the client in /v1/runs/start and shown to players beforehand (/v1/loadout).
--   default: starts_on NULL; mode NULL = both modes, 'Daily' / 'Weekly' = that mode only (wins over NULL)
--   event:   starts_on (and ends_on, inclusive, NULL = open) as UTC dates; covers a period when the period
--            starts inside the range; wins over the defaults. The base for calendar events.
CREATE TABLE rule_sets (
  id          INTEGER PRIMARY KEY AUTOINCREMENT,
  kind        TEXT NOT NULL DEFAULT 'loadout',
  name        TEXT NOT NULL,
  mode        TEXT CHECK (mode IN ('Daily', 'Weekly')),
  starts_on   TEXT,
  ends_on     TEXT,
  description TEXT,          -- public, shown to players
  rules       TEXT NOT NULL, -- JSON
  enabled     INTEGER NOT NULL DEFAULT 1,
  updated_at  INTEGER NOT NULL
);

-- The loadout rules a run started with ({id, name, rules}); later edits do not change a running period.
ALTER TABLE runs ADD COLUMN loadout_rules TEXT;
-- Purchases that broke the rules: the run goes to Modded (not unranked), with these reasons.
ALTER TABLE runs ADD COLUMN loadout_issues TEXT NOT NULL DEFAULT '[]';

-- Purchases reported by the client as they happen (CasPrepared's delivered JSON) and what the check found.
CREATE TABLE loadouts (
  run_id      TEXT NOT NULL,
  idx         INTEGER NOT NULL,
  delivery    TEXT NOT NULL,
  issues      TEXT NOT NULL DEFAULT '[]',
  received_at INTEGER NOT NULL,
  PRIMARY KEY (run_id, idx)
);
