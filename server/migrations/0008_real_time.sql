-- Real (played) time next to game time: the client's run clock (0.2.4+) excludes loading screens and pauses
-- from both. Game time is what the character lived (scored), real time what the player spent (shown).
ALTER TABLE runs ADD COLUMN real_time REAL;
ALTER TABLE layers ADD COLUMN real_time REAL;
