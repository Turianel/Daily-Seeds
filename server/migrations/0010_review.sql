-- Review: per-layer vitals (damage, sleep, meals, drinks; cumulative), drill-pod arrivals, run review status.
ALTER TABLE layers ADD COLUMN vitals TEXT;
-- NULL: the client did not say (before 0.5.0).
ALTER TABLE layers ADD COLUMN arrived_by_pod INTEGER;
ALTER TABLE runs ADD COLUMN vitals TEXT;
-- NULL | needs (automatic) | video (admin asked for a video) | approved | verified (video checked)
ALTER TABLE runs ADD COLUMN review TEXT;
ALTER TABLE runs ADD COLUMN review_reasons TEXT NOT NULL DEFAULT '[]';
ALTER TABLE runs ADD COLUMN review_note TEXT;
ALTER TABLE runs ADD COLUMN video_url TEXT;
CREATE INDEX IF NOT EXISTS runs_review ON runs (review);
