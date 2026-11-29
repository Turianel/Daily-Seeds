-- Boards are now: solo / multiplayer -> Daily / Weekly -> Vanilla / Prepared / Modded -> difficulty.
-- Multiplayer stops being a category (runs.multiplayer is the top level) and Prepared becomes a category
-- (Modded wins over it). Recompute the category of every existing run from its mod list.
UPDATE runs SET subcategory = NULL, category = CASE
  WHEN EXISTS (
    SELECT 1 FROM json_each(runs.plugins) j LEFT JOIN mods m ON m.guid = json_extract(j.value, '$.guid')
    WHERE m.guid IS NULL OR m.category = 'modded') THEN 'modded'
  WHEN EXISTS (
    SELECT 1 FROM json_each(runs.plugins) j JOIN mods m ON m.guid = json_extract(j.value, '$.guid')
    WHERE m.category = 'prepared') THEN 'prepared'
  ELSE 'vanilla'
END;

DROP INDEX runs_board;
CREATE INDEX runs_board ON runs (period_id, multiplayer, difficulty, generation, category, ranked, score DESC);
