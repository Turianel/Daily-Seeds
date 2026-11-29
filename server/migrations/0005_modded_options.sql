-- Gameplay options of allowed mods (e.g. QoL Unknown's "disable rad line") that put a run in Modded.
ALTER TABLE runs ADD COLUMN modded_options TEXT NOT NULL DEFAULT '[]';
