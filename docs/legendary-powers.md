# Legendary powers and Kanai's Cube

Target: Diablo III PC **2.8.0.99920**. This is the list of legendary powers that were implemented and reviewed. A saved
affix, an orange tooltip, an extraction or a Cube slot does **not** mean the combat effect exists. A power that is not
listed is **not audited**, even if DiIiS has a handler for it.

"Implemented" means the described server behavior has regression coverage. Values come from the installed game data;
hidden timing, proc rules and interactions were not compared with a live PC client.

The code is in `PowerSystem/Implementations/General`, `HeroSkills/Wizard.cs`, `HeroSkills/PassiveBuffs.cs`,
`Payloads/HitPayload.cs` and the equipment and resource hooks in `PlayerSystem`. Handlers read a power through
`Player.GetLegendaryPowerValue` or the keyed `Inventory.GetItemBonus`, which cover equipped and cubed copies. The Cube's
best roll replaces an equipped copy; the two never add up.

## Equipment and Cube powers

| Power | SNO / attribute | Implemented | Checks and open points |
|---|---:|---|---|
| Etched Sigil | 484596 | For the Wizard's three channels: Energy Twister multiplier, free casts of the selected rune without item procs | `EtchedSigilChecks`; [details](#energy-twister-items) |
| The Twisted Sword | 484709 | Multiplier per active Twister cast, capped at three; Raging Storm on top of the selected rune; up to five merged casts; stack icon | `TwistedSwordChecks`; [details](#energy-twister-items) |
| Valthek's Rebuke | 484597 | Twister multiplier and straight travel; Wicked Wind stays still | `TwisterCubeChecks`; [details](#energy-twister-items) |
| Ranslor's Folly | 478491 | Twister multiplier and a 30-yard pull of normal monsters | `TwisterCubeChecks`; [details](#energy-twister-items) |
| Mantle of Channeling | 446640 | Rolled damage bonus and 25% damage reduction during Arcane Torrent, Disintegrate and Ray of Frost; pets too | `WizardChannelingChecks`. Other classes' channels are **not wired**. The power has no icon of its own |
| Aquila Cuirass | 449064 | 50% damage reduction above the roll's primary resource threshold, polled every quarter second; icon | `EquippedLegendaryChecks`. Open: behavior at exactly the threshold |
| Stone Gauntlets | 483519 | Up to five +50% armor stacks for five seconds, with movement and attack penalties; stack icon | `EquippedLegendaryChecks`, with Ice Climbers worn. Open: the penalties without them |
| Hergbrash's Binding | 449048 | Cost reduction for the three Wizard channels; percentage reductions apply before flat ones | `EquippedLegendaryChecks` |
| Ice Climbers | 318741 | Prevents and removes freeze and root; suppresses the Stone Gauntlets' penalties; no general slow or stun immunity | `EquippedLegendaryChecks` |
| Ashnagarr's Blood Bracer | 449043 | Larger shields from Deflection, Galvanizing Ward, Dominance, Barrier Blades and Diamond Skin | `EquippedLegendaryChecks` for Deflection and Ward. Not audited: the other skills, shield order and recharge |
| Stone of Jordan | 484282 | Raises the class's elements to the highest static equipment bonus | `EquippedLegendaryChecks`, Wizard only |
| Convention of Elements | 430674 | Separate multiplier on the current element, four seconds each, with its icon; pets too | `EquippedLegendaryChecks`, Wizard cycle. Open: the first element, and death or world changes |
| Squirt's Necklace | 483552 | Ten stacks of +10% damage dealt and +5% taken; one per second; health damage clears them, shields don't | `EquippedLegendaryChecks` |
| Leoric's Crown | attribute 727 | Multiplies the normal gem in the helm by 1 + roll | Installed gem checks. Equipped only: the Cube catalog resolves `Item_Power_Passive`, which this power doesn't use |

Older versions of these items (legacy Sigil and Sword) are not implemented.

## Energy Twister items

The four multiply independently, and with Mantle. Hits read the current equipment; merging is decided at the cast.

| Formula of the installed power | Value |
|---|---|
| Channel period, floored to whole 60 Hz frames | Disintegrate SF18 = 1 / (APS × 3); Arcane Torrent SF10 = 1 / (APS × SF1), SF1 = 3, 2 with Death Blossom, 1.5 with Arcane Mines; Ray of Frost SF15 = 1 / (APS × 2) |
| Cost per tick | SF22 = 18 / 3; SF30 = 16 / SF1; SF19 = (16 − rune reduction) / 2 |
| Twister | SF11 tick 0.5 s; SF7 radius 8 yd, SF6 merged 15 yd; SF0 damage, SF2 merged damage; SF4/SF8 six seconds |
| Ranslor's pull (also Twister SF24-26) | SF0 = every 2 s, SF1 = 30 yd, SF2 = 6 s lockout per target (a wiki says 5; the data says 6) |

- **Etched Sigil:** the first free cast comes at least 60 frames into a channel, the next ones on the first channel tick
  more than 59 frames after the last
  ([published breakpoints](https://us.forums.blizzard.com/en/d3/t/etched-sigil-proc-mechanics-as-icd/11355)). Its casts
  have no proc coefficient and give no Life on Hit. The bonus applies only while channeling, and not to the channel.
- **Twisted Sword:** the damage cap is three stacks
  ([2.7.7](https://news.blizzard.com/en-us/article/24046224/season-30-the-lords-of-hell-has-concluded); the item's web
  page still says five), the merge limit five casts. Without the sword, Raging Storm merges two. A merge keeps the oldest
  cast as parent, refreshes the six seconds and turns toward the newest aim; a full tornado takes no sixth cast.

  | Casts | 1 | 2 | 3 | 4 | 5 |
  |---|---|---|---|---|---|
  | Weapon damage, normal rune | 1525% | 3200% | 4725% | 6250% | 7775% |
  | Weapon damage, Wicked Wind | 835% | 3200% | 4035% | 4870% | 5705% |

  From [player measurements of 2020](https://us.forums.blizzard.com/en/d3/t/raging-storm-wicked-wind-twisters-bugged/24013?page=3).
- **Ranslor's Folly** never pulls elites, rare minions, bosses, large monsters or knockback-immune ones. The lockout is
  per Wizard. A pull that can't land doesn't use it up.
- **Open:** first-cast and first-pull timing, collision with walls (live
  [removes a stopped twister](https://news.blizzard.com/en-us/article/20210379/patch-2-4-2-now-live)), buff snapshots,
  Area Damage, and crowd-control resistance. The server updates every 50 ms, so nothing is frame-exact.

## Legendary gems

Every gem gets its rank attributes and its rank-25 secondary from the item data on creation, load, socketing and upgrade
(`LegendaryGemChecks`). Only **Legacy of Dreams** (483319 / 483320) has a combat effect:

- 3.75% damage per rank + 1 and 2% damage reduction for each legendary or set item worn; ancient items count twice from
  rank 25; any active set bonus turns it off. Pets get the bonus. At rank 99 with thirteen ancients: +9750% damage
  (98.5×) and 52% less damage taken.
- The tooltip's first line shows the value per item (375% at rank 99), not the total.
- `Items_Legendary.gam`, 1408-byte record: base attribute at offset 624, per-rank attribute at 1248, secondary at 1272,
  unlock rank at 1296.
- `CombatRegression --gem-tooltips` with `D3_LOD_GAMEBALANCE` set to an extracted `Items_Legendary.gam` checks the
  tooltip values against the installed data.

## Kanai's Cube

**Implemented:** extraction, the three power slots, Reforge Legendary, Upgrade Rare, Convert Set, material conversion
and the cow level portal. **Not implemented:** Remove Level Requirement, Convert Gems, Augment, Primalize, the Greed
portals, Blackrock Ledger, and the fourth or unrestricted slots of seasons. These answer "Transmute failed" (164).

- Recipes come from the `TransmuteRecipes` table (440-byte recipes, 20-byte ingredients).
- Extraction resolves an item to its replacement's power, takes the best roll, and saves the item, currency and collection
  in one transaction. Duplicates are compared by power SNO.
- Collections are per account, separately for normal or hardcore and per season. They live in `craft_data` under artisan
  `KanaiCube`, with `Level` as the season (0 for none). There is no rollover at the end of a season.
- A hero's slots are `skills.LegendaryPower0/1/2`, -1 when empty.
- Which legendaries can drop, be gambled or come from the Cube is described in [2.8.0 compatibility](2.8.0-compatibility.md#items).

Client evidence, as RVAs of the 2.8.0.99920 executable:

| What | Where |
| --- | --- |
| Extraction ingredient | `0x7f57af`: the power must resolve and flag `0x01000000` must be clear |
| Collection eligibility | `0x755a10` |
| Power of an item | `0x75ba20`: follow the replacement at record offset `0x4d8`, then base `Item_Power_Passive` (1293), else the fixed affixes |
| Best roll | `0x75bc30`: item flag `0x10000000` means the lower end |
| Duplicates | `0x753bb0` |
| Slot categories and class | `0x75bbc0`, `0x75fe20`, `0x7dfcc0` (tag `0x507b0`, `PowerKeys.ClassRestriction`) |
| Collection messages | opcodes 289 and 290 carry a `BitPackedGbidArray` of item GBIDs (`0x754270`); 291 loads the icons |
| Results | `0x401880`; error codes near `0x10902d8`: 160 filled sockets, 161 unidentified, 162 missing ingredients, 164 failed, 165 already extracted, 166 no power, 170 missing item, 173 set of fewer than three pieces; opcode 361 reports one |

`tests/CubeRegression` covers it: plain, with `--assets` (needs the installed client and a terminal), and with
`--database-config=<local account config>` (makes and drops its own database).

## Updating this page

Change the row with the code: SNO, classes and runes, equipped and Cube behavior, timers, stacking, proc exclusions,
checks, and what is still unverified.
