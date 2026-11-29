# Loadout mod contract for Daily Seeds — proposal (Interop API v2)

**Status:** deferred until after Daily Seeds 1.0. Kept as a draft for later agreement with the loadout mod authors (CasPrepared, Starter Kits). Version 1.0 only detects these mods (see DESIGN.md, Prepared run).

## Why

Daily Seeds runs a **Prepared** leaderboard subcategory: everyone plays the same seed *and* the
same loadout rules (budget, prices, allowed items or traits). These rules come from the
leaderboard server per period. During a seeded run they must override the loadout mod's own
configuration, without touching the player's saved settings.

## Ground rules

- **Soft coupling only.** Daily Seeds finds members by reflection, by full type name and name. Neither mod references the other at compile time. CasPrepared already does this with `CasPrepared.Interop.LoadoutInterop` (API v1). v2 only adds members, so v1 callers keep working.
- **Strings across the boundary.** Rules and reports are JSON strings, so no shared types are needed.
- **Do not trust, verify.** Daily Seeds records the delivered order and the player's inventory itself. The server recomputes the cost from the period's price list. The mod's report is evidence, not the verdict.

## Already used (v1, unchanged)

| Member | Use |
|---|---|
| `int ApiVersion` | feature detection |
| `string ItemProvider` | `none` / `pending` / `casprepared` / `starterkits`, recorded at run start and end |
| `bool AllowStarterKitsPhysical` | recorded at run start |

## Proposed additions (v2), on `CasPrepared.Interop.LoadoutInterop`

```csharp
public const int ApiVersion = 2;

/// Applies rules for the current/next run. In memory only: never written to the BepInEx config
/// or the items JSON. Survives WorldGeneration.Awake (the run starts after this call).
/// While set, settings commands and UI toggles that would change them are locked.
/// Returns false with an error for malformed or unsupported rules (nothing is applied then).
public static bool SetRunRules(string rulesJson, out string error);

/// Back to the player's own configuration.
public static void ClearRunRules();

/// FNV-1a 64 (hex) of the canonical rules as applied, or null when none are set.
public static string RunRulesHash { get; }

/// Incremented every time a loadout is delivered; LastDeliveredJson describes the latest one.
public static int DeliveredCount { get; }
public static string LastDeliveredJson { get; }
```

### Rules JSON

```json
{
  "version": 1,
  "provider": "casprepared",
  "budget": 150,
  "priceMultiplier": 1.0,
  "allowOnly": true,
  "prices": { "bandage": 5, "pistol": 60 },
  "banned": [],
  "maxPerItem": 10,
  "maxTotalItems": 40,
  "starterKitsPhysical": false
}
```

- `provider`: who gives items this run. `"none"` means a Prepared run without items (for example, traits only via Starter Kits).
- `allowOnly: true`: only items listed in `prices` are available, at exactly those prices. The server can then validate an order without game data.
- `allowOnly: false`: the vanilla catalog plus `prices`/`banned`, like the existing item rules.
- Unknown keys are an error, not ignored. Otherwise an older mod version could silently run with laxer rules.

### Delivered JSON

```json
{ "rulesHash": "…", "gameTime": 12.3, "budget": 150, "cost": 140,
  "items": [ { "id": "bandage", "count": 4, "unitPrice": 5 } ] }
```

## Determinism requirements (both mods)

The world must stay identical for players with and without the mod:

- no `UnityEngine.Random` calls and no item spawning inside world generation (`WorldGeneration.GenerateWorld` and its nested coroutines);
- spawning after generation, as CasPrepared does now (when the player settles, or on purchase), is fine.

This is checked by comparing Daily Seeds layer fingerprints with and without the mod on the same seed.

## Starter Kits

Same pattern, on a type of its own choosing (to be agreed with the author): `SetRunRules` with
allowed kits, traits, a budget and skill limits, plus `LastDeliveredJson` with the chosen kit and
the traits actually applied. A traits schema needs to be designed together with the author.

## Multiplayer build

Rules are applied on the host. Clients receive them through the mod's existing status sync. This
matters only for the Multiplayer category.
