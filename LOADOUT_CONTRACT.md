# Loadout mod contract for Daily Seeds (Interop API v2)

**Status:** CasPrepared implements API v2 since 1.4 (`CasPrepared.Interop.LoadoutInterop`). Daily Seeds uses it (`Integrity/LoadoutBridge.cs`): rules come from the server's rule sets (`/admin` → Settings) in `/v1/runs/start` and are public beforehand (`GET /v1/loadout`); Daily Seeds calls `SetRunRules` before `StartRun` and before a save is resumed; every purchase goes to `POST /v1/runs/{id}/loadout` as it happens and with the result. The server checks it (`server/src/loadout.ts`); a purchase that breaks the rules moves the run to **Modded** and the player gets a warning. The Starter Kits part is still a proposal.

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

## Added in v2, on `CasPrepared.Interop.LoadoutInterop`

```csharp
public const int ApiVersion = 2;

/// Applies rules for the current/next run. In memory only: never written to the BepInEx config
/// or the items JSON. Survives the world load, so call it before StartRun (and before resuming a save).
/// While set, settings, console setters and the item list editor are locked.
/// Returns false with an error for malformed or unsupported rules; whatever applied before stays.
public static bool SetRunRules(string rulesJson, out string error);

/// Back to the player's own configuration. Also happens by itself when the game returns to the
/// main menu after a run.
public static void ClearRunRules();

/// Hash of the effective rules (defaults included), or null when none are set. Read it right after
/// SetRunRules and compare it at the end of the run. It is not the same in both CasPrepared builds.
public static string RunRulesHash { get; }

/// Loadouts handed out on this machine since the game started (on a host: to every player).
public static int DeliveredCount { get; }
public static string LastDeliveredJson { get; }
public static string DeliveredJson(int index); // 0 .. DeliveredCount - 1
```

In multiplayer only the host's rules matter.

Split of work:

- **Daily Seeds does all networking:** it downloads the rules, calls `SetRunRules`, reads the deliveries, builds the report and sends it. CasPrepared only exposes data and never contacts the leaderboard.
- **CasPrepared detects the seeded run itself** through `DailySeeds.DailySeedsApi.SeededRunActive` (reflection, GUID `dailyseeds.cu`). While it is true and no rules were set, CasPrepared uses its default settings and locks them; `RunRulesHash` stays null. Keep that member public and stable.
- **Cosmetic settings stay the player's own** and are not valid rule keys: delivery effect, purchase icon, menu key. With the delivery effect off the crate comes a few seconds sooner.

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

- `version` (1) is the only required key. **A missing key takes CasPrepared's default, not the player's own setting.**
- `provider`: who gives items this run. `"none"` means a Prepared run without items (for example, traits only via Starter Kits). `"starterkits"` is refused when Starter Kits is not installed.
- `allowOnly: true`: only items listed in `prices` are available, at exactly those prices (`priceMultiplier` must be 1). The server can then validate an order without game data.
- `allowOnly: false`: the trader catalog plus `prices`/`banned`. A priced item is available even when traders do not sell it.
- `maxPerItem` is 1-50 and `maxTotalItems` 1-200 (the defaults are the upper ends).
- Unknown keys and unknown item ids are an error, not ignored. Otherwise an older mod version could silently run with laxer rules.

Other keys, all optional:

| Key | Default | Meaning |
|---|---|---|
| `maxDistance` | 100 | Tiles from spawn before the purchase closes |
| `windowSeconds` | 300 | Time limit, 0 = none. Multiplayer only: single player has no time limit |
| `crateLifetimeSeconds` | 300 | Supply crate lifetime |
| `repeatEnabled`, `repeatEveryLayers`, `repeatBudget` | false, 3, 0 | Another purchase every N layers; budget 0 = same as `budget` |
| `randomCondition` | false | Items arrive in random condition. Not seeded: differs between players |
| `conditionMinPercent`, `conditionMaxPercent`, `wetChancePercent`, `fillMinPercent`, `fillMaxPercent` | 50, 100, 10, 30, 100 | Ranges of `randomCondition` |
| `quickstartCrate`, `quickstartRandomCondition` | true, true | Runs that start below the first layer get a random crate. Not seeded either |

### Delivered JSON

```json
{ "rulesHash": "…", "kind": "first", "local": true, "layer": 0, "budget": 150, "cost": 140,
  "items": [ { "id": "bandage", "count": 4, "unitPrice": 5, "cost": 20 } ] }
```

- `kind`: `first`, `repeat` or `quickstart`. `local: false` is another player of a hosted session.
- `layer` is 0-based and keeps counting through Endless loops. `cost` of a line is after the multiplier, rounded up.
- Reported when the order is accepted. Daily Seeds adds its own timestamp.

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
