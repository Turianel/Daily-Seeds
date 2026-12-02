-- QoL Unknown is now required by Daily Seeds: it generates every seeded world. With its default options a run
-- stays Vanilla (its gameplay options still mean Modded, runs.modded_options).
INSERT INTO mods (guid, name, category, note, updated_at) VALUES
  ('org.bepinex.plugins.qol_unknown', 'QoL Unknown', 'vanilla', 'required: generates the seeded world', 0)
ON CONFLICT (guid) DO UPDATE SET category = excluded.category, note = excluded.note, updated_at = excluded.updated_at;
