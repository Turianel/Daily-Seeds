// Game builds and generations (see migrations/0002_generations.sql).

export interface BuildRow {
  build_key: string;
  game_version: string | null;
  game_hash: string;
  determinism: number;
  generation: number | null;
  status: "pending" | "same" | "new" | "retired";
  first_seen: number;
}

export async function currentGeneration(db: D1Database): Promise<number> {
  return (await db.prepare("SELECT MAX(id) AS g FROM generations").first<{ g: number }>())?.g ?? 1;
}

export type BuildResolution =
  | { ok: true; build: BuildRow; generation: number }
  | { ok: false; code: "outdated_game"; message: string };

/**
 * Build of a starting run. The very first build becomes generation 1; later unknown builds are pending
 * (their runs are kept but hidden from boards) until fingerprints or an admin decide.
 */
export async function resolveBuild(db: D1Database, gameHash: string, determinism: number, gameVersion: string | null, now: number): Promise<BuildResolution> {
  const key = `${gameHash}:${determinism}`;
  const current = await currentGeneration(db);
  let build = await db.prepare("SELECT * FROM builds WHERE build_key = ?").bind(key).first<BuildRow>();
  if (!build) {
    const any = await db.prepare("SELECT COUNT(*) AS n FROM builds").first<{ n: number }>();
    const first = (any?.n ?? 0) === 0;
    await db.prepare(
      `INSERT INTO builds (build_key, game_version, game_hash, determinism, generation, status, first_seen, decided_at, decided_by)
       VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)`
    ).bind(key, gameVersion, gameHash, determinism, first ? current : null, first ? "same" : "pending", now, first ? now : null, first ? "first" : null).run();
    build = (await db.prepare("SELECT * FROM builds WHERE build_key = ?").bind(key).first<BuildRow>())!;
  }
  if (build.status === "retired" || (build.generation !== null && build.generation < current)) {
    return { ok: false, code: "outdated_game", message: "The game was updated and world generation changed. Update the game to play seeded runs." };
  }
  return { ok: true, build, generation: build.generation ?? current };
}

/**
 * A checkpoint of a pending build: compare its tiles with a decided build of the current generation on
 * the same layer seed (every run of a period and difficulty shares the layer-0 seed, so evidence comes
 * with the first layer). Equal tiles: minor patch. Different tiles: generation change.
 */
export async function checkEvidence(db: D1Database, buildKey: string, layerSeed: string, blocks: string | null, now: number): Promise<string | null> {
  if (!blocks) return null;
  const build = await db.prepare("SELECT * FROM builds WHERE build_key = ?").bind(buildKey).first<BuildRow>();
  if (!build || build.status !== "pending") return null;
  const current = await currentGeneration(db);
  const ref = await db.prepare(
    `SELECT l.blocks, b.build_key FROM layers l JOIN runs r ON r.id = l.run_id JOIN builds b ON b.build_key = r.build_key
     WHERE l.layer_seed = ? AND b.status IN ('same', 'new') AND b.generation = ? AND r.category IN ('vanilla', 'prepared') AND l.blocks IS NOT NULL
     LIMIT 1`
  ).bind(layerSeed, current).first<{ blocks: string; build_key: string }>();
  if (!ref) return null;
  const evidence = `layer ${layerSeed}: ${blocks} vs ${ref.blocks} (${ref.build_key.slice(0, 12)})`;
  await decide(db, buildKey, ref.blocks === blocks ? "same" : "new", "auto", evidence, now);
  return ref.blocks === blocks ? "same" : "new";
}

/** Joins the current generation ("same"), or starts a new one and retires the older builds ("new"). */
export async function decide(db: D1Database, buildKey: string, verdict: "same" | "new", by: string, evidence: string | null, now: number): Promise<number> {
  const current = await currentGeneration(db);
  if (verdict === "same") {
    await db.batch([
      db.prepare("UPDATE builds SET status = 'same', generation = ?, decided_at = ?, decided_by = ?, evidence = ? WHERE build_key = ?")
        .bind(current, now, by, evidence, buildKey),
      db.prepare("UPDATE runs SET generation = ? WHERE build_key = ?").bind(current, buildKey),
    ]);
    return current;
  }
  const next = current + 1;
  await db.batch([
    db.prepare("INSERT INTO generations (id, started_at, reason) VALUES (?, ?, ?)").bind(next, now, `build ${buildKey.slice(0, 12)} (${by})`),
    db.prepare("UPDATE builds SET status = 'retired' WHERE status IN ('same', 'new') AND generation < ?").bind(next),
    db.prepare("UPDATE builds SET status = 'new', generation = ?, decided_at = ?, decided_by = ?, evidence = ? WHERE build_key = ?")
      .bind(next, now, by, evidence, buildKey),
    db.prepare("UPDATE runs SET generation = ? WHERE build_key = ?").bind(next, buildKey),
  ]);
  return next;
}

/** "0.1.10" > "0.1.9"; missing parts count as 0. */
export function versionAtLeast(version: string | null | undefined, min: string): boolean {
  if (!min) return true;
  const a = String(version ?? "0").split(/[.+-]/).map((x) => parseInt(x, 10) || 0);
  const b = min.split(".").map((x) => parseInt(x, 10) || 0);
  for (let i = 0; i < Math.max(a.length, b.length); i++) {
    const d = (a[i] ?? 0) - (b[i] ?? 0);
    if (d !== 0) return d > 0;
  }
  return true;
}
