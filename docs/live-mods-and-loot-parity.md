# Live Mod Config Reload & Loot Parity Changes

Branch: `feat/live-mods-and-loot-parity`  
Date: 2026-12-20

This document summarizes the changes made to prepare a clean, reviewable PR for `blizzless-extended`.

## 1. Live `config.mods.json` Hot-Reload (No Restart Required)

### Problem
- `GameModsConfig.CreateInstance()` previously called `Program.Shutdown(ex)` on JSON parse errors even during manual reloads (`!game reload-mods`).
- It rewrote `config.mods.json` on every load, which would cause a feedback loop with a file watcher.
- There was no automatic watcher for file edits.
- `Instance` was not `volatile` for thread-safe reference swapping.
- `docker-compose.yml` did not bind-mount `config.mods.json`.

### Changes
- **`src/DiIiS-NA/D3-GameServer/GameModsConfig.cs`**
  - Switched `Instance` to a `volatile` backing field (`_instance`) for atomic swaps.
  - Added a debounced (250 ms) `FileSystemWatcher` on `config.mods.json` handling `Changed`, `Created`, and `Renamed` events (supports atomic editor saves).
  - Opened the file with `FileShare.ReadWrite | FileShare.Delete` so reloads work safely while editors write.
  - On reload failures (empty file, malformed JSON, deserialized `null`, I/O error), kept the previous valid `Instance` and logged an error instead of shutting down the server. Initial startup still fails fast if the file is broken.
  - Stopped rewriting `config.mods.json` on load to avoid watcher loops and preserve user formatting.
  - Changed `ReloadSettings()` return type from `void` to `bool`.
- **`src/DiIiS-NA/D3-GameServer/CommandManager/Commands/GameCommand.cs`**
  - Updated `!game reload-mods` to report success with active `Exp`/`Gold`/`Drop` values or failure while keeping previous settings.
- **`docker-compose.yml`**
  - Mounted `./src/DiIiS-NA/config.mods.json:/app/config.mods.json` on the `server` service so edits on the host trigger live reloads inside the container without rebuilding.

### Usage
Edit `src/DiIiS-NA/config.mods.json` and save — the server reloads automatically within ~250 ms. You can also run `!game reload-mods` in-game or in the server console.

---

## 2. Loot & Drop Parity Rules

Reference: Diablo III RoS rules verified across `blizzless-extended` PC 2.8.0 `GameBalance` data and Switch 2.7.6 (`Switch2RECOMP` / `d3hack` symbol `sym_LootRollForAncientLegendary` → `F_8891DE0` in `code_072.c`).

### 2.1 Primal Ancient (Solo GR70 Unlock + Perfect Rolls)
- **`src/DiIiS-NA/D3-GameServer/GSSystem/ItemsSystem/AffixGenerator.cs`**
  - Added `[ThreadStatic] internal static bool PrimalsUnlocked;`
  - Added `private const double PrimalChance = 0.0025;` (1 in 400 once solo GR70 is unlocked).
  - Extended `Ancient_Rank` rolling to support `2` (Primal Ancient) alongside `0` (normal) and `1` (Ancient).
  - For Primal Ancients (`Ancient_Rank >= 2`), kept `upranks = 2` (same tier as Ancient) and forced `result = maxValue` on stat affixes (`AttributeId != 380`). Socket affixes roll max sockets on Chest (3) and Bracer (2).
- **`src/DiIiS-NA/D3-GameServer/GSSystem/ItemsSystem/ItemGenerator.cs`**
  - `CreateItemForClass(...)` sets `AffixGenerator.PrimalsUnlocked = owner is Player p && p.Toon.DbToon.HighestSoloRift >= 70;` and restores previous thread-static values in `finally`.
- **`src/DiIiS-NA/D3-GameServer/GSSystem/PlayerSystem/Player.cs`**
  - In `RecordGreaterRift()`, when a hero clears solo Greater Rift `>= 70` for the first time (`best && prevSoloBest < 70 && tier >= 70`) and has not yet received the unlock drop (`!ReceivedPrimalWhenUnlocking`), sets `ReceivedPrimalWhenUnlocking = true` and drops 1 guaranteed level-70 Primal Ancient (`ForcedAncientRank = 2`).

### 2.2 Torment I–V Ancient Drop Scaling
- **`src/DiIiS-NA/D3-GameServer/GSSystem/ItemsSystem/AffixGenerator.cs`**
  - Added `[ThreadStatic] internal static double? AncientChanceOverride;`
  - Added `internal static double WorldAncientChance(int difficulty)`:
    - Difficulty `< 4` (Normal–Master): `0%`
    - Difficulty `4` (Torment I): `1%`
    - Difficulty `5` (Torment II): `2%`
    - Difficulty `6` (Torment III): `3%`
    - Difficulty `7` (Torment IV): `5%`
    - Difficulty `8` (Torment V): `7%`
    - Difficulty `9+` (Torment VI–XVI): `10%`
  - Crafting, Kadala, and Kanai's Cube leave `AncientChanceOverride` as `null`, keeping the full `10%` live rate.
- **`src/DiIiS-NA/D3-GameServer/GSSystem/ItemsSystem/ItemGenerator.cs`**
  - Threaded optional `double? ancientChance = null` through `GenerateRandomEquip` → `CreateLegendary` → `CreateItemForClass`.
  - Preserved explicit `ForcedAncientRank` when `!torment` so guaranteed GR70 unlock drops cannot be zeroed out.
- **`src/DiIiS-NA/D3-GameServer/GSSystem/MapSystem/World.cs`**
  - In `SpawnRandomEquip`, passed `Game.GreaterRiftRow.AncientChance` inside Greater Rifts and `AffixGenerator.WorldAncientChance(Game.Difficulty)` otherwise.

### 2.3 Sub-Level-70 Base Item Selection
- **`src/DiIiS-NA/D3-GameServer/GSSystem/ItemsSystem/ItemGenerator.cs`**
  - In `GenerateRandomEquip`, changed `maxLevel` below level 70 from `Math.Min(level + 3, 73)` to `Math.Clamp(level, 1, 70)`.
  - Dropped/gambled items below 70 no longer pick base items higher than the drop level unless no base exists at/below that level (the existing fallback loop still steps upward when `pool.Count == 0`).

### 2.4 Kadala Magic / Rare / Legendary Split
- **`src/DiIiS-NA/D3-GameServer/GSSystem/ItemsSystem/ItemGenerator.cs`**
  - In `GetRandomItemOfType`, replaced the 50/50 non-legendary split (`RandomHelper.Next(3, 9)`) with:
    - `10%` Legendary
    - `70%` Rare (`RandomHelper.Next(6, 9)` with probability `7.0 / 9.0` of the remaining 90%)
    - `20%` Magic (`RandomHelper.Next(3, 6)`)

### 2.5 Magic / Rare Primary–Secondary Affix Count Rules
- **`src/DiIiS-NA/D3-GameServer/GSSystem/ItemsSystem/AffixGenerator.cs`**
  - For non-unique items (`!isUnique && primaryCount == 0 && secondaryCount == 0`), split `affixesCount` into primary and secondary pools using live RoS caps (max 4 primary, max 2 secondary):
    - `1` → 1 Primary, 0 Secondary
    - `2` → 1 Primary, 1 Secondary
    - `3` → 2 Primary, 1 Secondary
    - `4` → 3 Primary, 1 Secondary
    - `5` → 3 Primary, 2 Secondary
    - `6` → 4 Primary, 2 Secondary
  - Any shortfall (if a pool runs out of valid families) backfills from the combined pool so the item keeps its full affix count.

---

## 3. Environment Note (Windows Docker Build)
The following local line-ending / compose changes exist in the working tree for running Docker from Windows and are separate from the PR feature diff:
- `docker-compose.yml`: added `DIIIS_REST_PUBLIC=true`, `DIIIS_REST_PUBLICIP=127.0.0.1`, `DIIIS_NAT_PUBLICIP=127.0.0.1` so Windows clients do not receive `0.0.0.0:8083` on login (fixes error `14001`).
- `tools/build-casclib.sh`, `tools/casclib-linux.patch`, `tools/casclib-read-only.patch`, and 2 files in `external/CascLib`: converted CRLF → LF for Linux container builds.
