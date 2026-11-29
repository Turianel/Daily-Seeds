// Port of DailySeeds.Core.SeedMath (64-bit unsigned arithmetic with BigInt).

const MASK = (1n << 64n) - 1n;
const FNV_OFFSET = 14695981039346656037n;
const FNV_PRIME = 1099511628211n;

export function fnv1a64(text: string): bigint {
  let h = FNV_OFFSET;
  for (const b of new TextEncoder().encode(text)) {
    h ^= BigInt(b);
    h = (h * FNV_PRIME) & MASK;
  }
  return h;
}

export function splitMix64(x: bigint): bigint {
  x = (x + 0x9e3779b97f4a7c15n) & MASK;
  x = ((x ^ (x >> 30n)) * 0xbf58476d1ce4e5b9n) & MASK;
  x = ((x ^ (x >> 27n)) * 0x94d049bb133111ebn) & MASK;
  return x ^ (x >> 31n);
}

/** Mix(seed, long value): the long is reinterpreted as ulong like the C# unchecked cast. */
export function mix(seed: bigint, ...values: number[]): bigint {
  let h = seed;
  for (const v of values) h = splitMix64(h ^ splitMix64(BigInt.asUintN(64, BigInt(v))));
  return h;
}

export const toHex = (v: bigint) => v.toString(16).padStart(16, "0");
export const fromHex = (s: string) => BigInt("0x" + s);

/** Layer seed exactly as DeterminismPatches.GenerateWorldPostfix computes it. */
export function layerSeed(runSeedHex: string, biomeDepth: number, totalTraveled: number, endlessLoops: number, mercRun: boolean): string {
  return toHex(mix(fromHex(runSeedHex), biomeDepth, totalTraveled, endlessLoops, mercRun ? 1 : 0));
}

/** Run seed of a period and difficulty: HMAC-SHA256(secret, "seed|period|difficulty"), first 8 bytes. */
export async function runSeed(secret: string, periodId: string, difficulty: string): Promise<string> {
  const key = await crypto.subtle.importKey("raw", new TextEncoder().encode(secret), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  const mac = new Uint8Array(await crypto.subtle.sign("HMAC", key, new TextEncoder().encode(`seed|${periodId}|${difficulty}`)));
  return [...mac.slice(0, 8)].map((b) => b.toString(16).padStart(2, "0")).join("");
}
