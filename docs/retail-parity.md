# Retail parity: mechanism gaps and pinned beats

Testers compare this server with retail clip by clip (`[Bug] Act …` issues: missing barks, wrong menu rows,
NPCs present too early, scripted fights). Those reports come in families. Past fixes patched one NPC or one
scene, so the same kind of bug came back in the next one. This page lists the **mechanisms** behind those
families and the **beats** that are already pinned down from retail footage. Read it before you fix a parity
issue. When you fix one, update it.

## Where the truth is

| Source | Has | Doesn't have |
|---|---|---|
| Client data (CASC) | Conversations (type, speakers, tree, lines, `MenuLabel`), quests and steps, `QuestRange`s, scene markers with their tags (`ConversationList` 526080, `QuestRange` 524544, `TriggeredConversation` 528128/528129, `TriggerDistance` 528384) | Anything retail's server decides in its own code |
| `src/DiIiS-NA/DataBase/mpqdata.db` | `ConversationList` contents | Real per-marker lists. CASC has no ConversationList assets; 135 of the 136 non-empty lists here are synthesized from "every conversation whose primary NPC is this actor" (`AutofilledConvList`). |
| Conversation type | A `QuestStandard` talk the hero hasn't heard plays on the click (unless the NPC also has a shop or service). `TalkMenuGossip` and `QuestEvent` rows open the menu. | |
| Tester clips and screenshots | What retail actually does, when, and for whom | Ids. Map the quoted lines to conversation ids with the data. |

So a parity fix needs both: the clip for *what and when*, the data for *which ids*. If a conversation is referenced
by no data file at all, retail's server fires it from code, and we have to fire it from code too. Say so in the PR.

On the Linux dev host, the outer workspace has two read-only helpers for this: `tools/clipframes <streamable url>`
(timestamped contact sheets of a clip) and `tools/d3data` (`say "<line>"`, `conv`, `marker`, `quest`, `refs`).

## Mechanism gaps

Each row is a data-driven feature that the server ignores or hand-codes. Fixing the row fixes the whole family;
fixing one issue in it does not. Each row has a `parity-mechanism` issue; M4–M6 are tracked by the tester issues they explain until a generic fix is scoped.

| # | Gap | Evidence | Issues it explains |
|---|---|---|---|
| M1 (#237) | **Triggered conversations are never played.** 189 scene markers carry `TriggeredConversation` (528128/528129), often with `TriggerDistance`: trigger volumes (`SphereTrigger`, `BoxTrigger`, `ProximityTrigger`, `CampfireTrigger`) and NPCs (`TristramGuard_Bow02_West` → 79978). Examples: `PlayerCathedralEntered` (77312), follower level-area callouts (`Fol_*`), `Leah_CainsRoom`. | **Fixed in M1:** `Actor.cs` reads `528128`, `528129` (20 values, none in `SNOGroup.Conversation`), `528384` (`TriggerDistance`), box dims (`524292`/`524293`/`524294`), `QuestRange` (`524544`/`544768`), `StoryModeOnly` (`526341`), and actor tags `65840` (one-shot), `65868` (shape), `65822` (cooldown). `ConversationManager` resolves active followers, handles `ConvNodeType == 6` branches, and skips stand-in spawns for triggered floats. Verified by `HeadlessPlay triggeredcallouts`. | Likely part of #234; every missing "on entering X" line from the hero, followers or NPCs. |
| M2 (#238) | **Hero callouts are mostly missing.** The data has 61 `PlayerCallout` conversations; server code starts 3 of them. Some are not referenced by any data file and are fired by retail's server code, e.g. `Player_EnteredGame_Float` (100913). | **Audited below (all 61 classified).** 5 data-triggered (`528128`) now play through M1; 5 code-triggered wired (`100913`, `132451`, `130225`, `134565`, `205783`); remaining 51 have no aligned CASC ref outside `.cnv`/`.scn` and need retail footage or event hooks before wiring. | #235 |
| M3 (#239) | **Conversation eligibility is approximate.** Lists are synthesized per actor type, not per marker; the quest-step gate can't use `I3` as an exact step (retail plays 136980, 108743, 136945, 108687 at step 42 while their rows say 46). `AmbientFloat` lines of later steps leaked in, and menu rows of other copies of the same actor showed up. **Rule (implemented in `ConversationEligibility`):** (1) per-marker list scoping (never merged per actor type; untagged roles declare their own list explicitly); (2) quest/step gating via `SpecialEventFlag`, `SNOQuestRange`, active `HadConversation` trigger, and retail-pinned `ConversationGate` overrides (never exact `I3` matching); (3) strict type partitioning (`AmbientFloat` = proximity bark only, never a menu row even with a stray `MenuLabel`; `AmbientGossip` = click float only; menu types require a non-empty `MenuLabel` to render as menu rows); (4) at most one `AmbientFloat` bark per visit so walking away after a bark never fires a second line. | `ConversationEligibility.cs`, `InteractiveNPC.UpdateConversationList` / `OnPlayerApproaching`; `mpqdata.db` CL `18151` | #234 (fixed) |
| M4 | **Hand-written quest steps contradict the data's `QuestRange`s.** Actor visibility is set in `ActI.cs`/`ActII.cs`… step callbacks instead of following each marker's `QuestRange`. | **New Tristram fixed (#215):** the mayor and both his carts follow 91615 `Tristram_WagonBlock` and 116077 `Tristram_WagonUnBlock`; ranges that start at the end of a quest (`#-3`, 43 of them, e.g. 116077) used to never start. Other step callbacks still hide actors by hand. | #215, part of #233 |
| M5 | **Scripted encounters are hand-built and start late.** | **Gate attack fixed (#233):** two Risen (markers with `QuestRange` 193432) attack as the hero arrives, and Rumford only has time for 151087 once they are dead (`ActI.FallenStar.cs`). Other encounters are still scripted by hand in `ActI.cs`… | #233, #250, #248 |
| M6 | **No interaction lock during scripted beats.** | **Rule (implemented in `World.LockNpcs`/`UnlockNpcs`):** a locked NPC has no icon, can't be clicked and doesn't trade. Used for the gate fight and the inn fight (#224, #233, #236); new scripted fights must lock their NPCs the same way. | #224, #233, #236 |
| M7 | **Step scripts read actor visibility before it is updated.** `QuestManager.Advance` runs a step's `OnAdvance` before `OnQuestProgress` applies the new `QuestRange`s, and a `Spawner` never updates its visibility after it is created. | **Fixed for quest spawns:** `QuestRegistry.SpawnAt` takes only the position from the marker actor. Itherael (113910/66) was never spawned in a continuous game; verified by `HeadlessPlay itherael`. | Act IV solo run |
| M8 | **The server sends what the client already has.** The client builds a scene's `ActorType.Environment` markers (lamps, candles, corpses, rocks) by itself, quest ranges included. A second copy doubles each lamp, and the client then drops lights from some ground tiles. | **Rule (implemented in `Environment.ClientBuilt`):** scenery of a scene's own marker sets stays on the server; scenery from event sets, encounters and scripts is still sent. Checked by `HeadlessPlay scenelight`. | #219 |
| M9 | **One weather and one sound for a whole world.** `Scene.RevealMessage` gave every scene its world's `Environment` weather, music and ambient sound, so all of `trOUT_Town` had Old Tristram's light and New Tristram's music, and all of `caOUT_Town` the Stinging Winds'. | **Rule (implemented in `World.AreaValues`):** in a world whose scenes hold several values, each scene keeps its own, or its area's if it has none. In a world with one, the environment's wins: the Hidden Camp's scenes still hold weather 87426 `a2dun_Cald_Weather`, an outdated one. The scenes of `caOUT_Town` name no sound, so the Desolate Sands' (from `P76_Boneyard`) and the Dahlgur Oasis' are set in `Scene.ActTwoSound`. Light compared with retail footage area by area; music by matching the game's tracks with the sound of the full-act videos (New Tristram, Fields of Misery, Festering Woods, Highlands, Stinging Winds, Oasis, Desolate Sands) and of the real client. The inn and the cellars have no music in the video, nor here. | #219 |

The playthrough detectors ([HeadlessPlay README](../tests/HeadlessPlay/README.md#playthrough-detectors)) report
symptoms of these gaps in any run, headless or real client: `needed-npc` and `npc-not-interactable` (M3, M4, M6),
`step-without-condition` (M4, M5). They do not replace a pinned beat.

## Pinned beats

The expected retail behavior, one row per beat. HeadlessPlay checks for parity issues should assert these rows,
not the implementation. Clip times are seconds into the tester's retail clip.

### Act I opening: Overlook Road → New Tristram → Slaughtered Calf Inn (quest 87700 `ProtectorOfTristram`)

| Beat | Quest/step | Where | Retail | Ids | Source | Status |
|---|---|---|---|---|---|---|
| Hero arrival line | 87700, unassigned step | `trOUT_Town`, Overlook Road spawn | ~3 s after a new game starts, after a few steps, the hero says "This place reeks of the dead. The fallen star must be near." Once. | conv 100913 `Player_EnteredGame_Float` (PlayerCallout, class/gender lines). No data reference. | #235, streamable `0l4i4s` t=3.0 s | fixed (M2, `Player.cs` first step on Overlook Road + 60 ticks) |
| Rumford at the gate | 87700, unassigned step | New Tristram gate | Rumford and his guards are already fighting the last undead when the hero arrives. Gold `!` over Rumford and on the minimap. | conv 151087 completes the step | #233, streamable `009c70` | fixed (M5) |
| After the gate fight | 87700 step 66 → 42 | gate | No yellow ring under Rumford. Guards go back to their posts; Rumford goes back to his spot, back to the gate, facing the forest. Rumford can't be talked to (the objective points to the inn). | | #233, streamable `nkkrm7` | fixed (M5, M6) |
| Mayor and cart block the road | 87700 → 72095#-3 | town square | Mayor Holus, his cart and Nek the Brawler are there. No Blacksmith yet; he is there from 72221#35. His station stands packed up: anvil, side cart, crates, tarp-covered wagon. | `QuestRange` 91615 `Tristram_WagonBlock`; Nek 272558 `QuestRange` 183111, conv 275450. The Blacksmith's marker has no `QuestRange`, so the server gates him. The props are his three `PT_Blacksmith_*Shortcut` actors (always revealed, clickable with him) and `Blacksmith_Crafting_Backbone`; the client dresses them from the account's crafting data, sent only with him (#305) | #215, streamable `j9z208` t=16 s, 28 s; #305, `2m6xi8` | fixed (M4) |
| Clicking Mayor Holus | 87700 → 72095#-3 | town square | He can be clicked. First click plays "Move the Cart" (the hero: "Can you move this thing?"), no menu; the next click opens the menu with that row used. | 108672 `TristramCart_NPC` (`QuestStandard`), list 108677 on his `Tristram_WagonBlock` marker | #306, streamable `dwsp5m` t=27 s, 66 s, 83 s | fixed |
| Outdoor villager by the mayor | 87700 step 42 | town square | Approach: bark "Don't you dare lift a finger to help our mayor fix his wagon...". Click: floating line, no menu. No blue asterisk. | 136980 (AmbientFloat), 101029 | #216 | fixed in 1.7.0 |
| Corpse-cart guard | 87700 step 42 | by the pyre | Approach / crossing checkpoint: "Burn those corpses before they rise again!" Menu: **The Burning Bodies** only (not *Leah and Cain*). | bark 136945 `CorpsewagonCallout` (primary 5997 `TristramFloatGuard`, alt 136964 invisible guard, no CASC refs/M1 tag); menu 17693 `TristramGuardBodies`; gated until 87700#46: 86674 `Guard_About_LeahAndCain` (CL 18151) | #234, streamable `8rafjs` t=3.5 s, 13.5 s | fixed (M3) |
| Guard by the Blacksmith's spot | 87700 step 42 | by Haedrig's future spot | Approach: "I promised Marko I'd protect him, and now he's dead." No menu (stray `MenuLabel` "The Troubles" ignored). | 108687 `Tristram_PanickedGuard` (AmbientFloat, primary 5997, no CL tag on marker, no CASC refs/M1 tag) | #234, streamable `8rafjs` t=56.0 s | fixed (M3) |
| Malachi the Healer | 87700 step 42 | square | Approach: "Zakarum has fallen to disgrace..." Nothing on walking away at this stage. | 108743 `Tristram_PriestLastRites`; gated until 87700#46: 137270 `tristram_PriestProphecy1` | #234, streamable `8rafjs` t=39.0 s, 47–55 s | fixed (M3) |
| Inn villager by the door | 87700 step 42 | Slaughtered Calf Inn | Menu: *Tristram's Families* only. No asterisks in the inn. | 160629 | #216, #225 | fixed in 1.7.0 |
| Leah's inn fight | 87700 step 75 | Slaughtered Calf Inn | Leah is inside. During the fight nobody in the inn can be talked to or traded with, and there are no blue asterisks. Leah shoots her bow. The objective completes, then the barkeep says "This is killing business", and Leah has the gold `!` again. | bark 151156 | #224, #236, streamable `z0nujp` | fixed (M6) |
| The hunt for the Wretched Queen | 87700 step 27 | Old Tristram Road, The Old Ruins | Each living Wretched Mother is a red minimap dot until the bonus is 3/3; no other monster of Act I has one. The yellow ring points to the Wretched Queen. About 4 s after the hero reaches The Old Ruins: "Old Tristram. Diablo himself once walked this place." Once. | The client draws the dot: `MinimapActive`, `MinimapIconOverride`, `Quest_Monster`, `Quest_MonsterEffect` and `Bounty_Objective` do not turn it on for a mother. Conv 174619, no data reference | #223, tester screenshots and a full Act I retail video | fixed, except the red dots |
| Rumford in town | 72095, unassigned step | New Tristram, near Leah | He stands there and offers *Captain Daltyn* and *Tell Me About Yourself*, no row of The Fallen Star. Leah has the gold `!`. | | #299, streamable `dfh5mn` | fixed |
| Adria's hut and cellar | 72095 steps 28 → 47 | Old Tristram | Leah talks on the way (167034 about a second after a hero walks through the gate onto Old Tristram Road, area 101351 by the nav cells' level area bits, `World.LevelAreaAt`; 167051), calls out the hidden cellar and climbs down before the hero, and calls Captain Daltyn by name when he rises near the cauldron. After the fight she stands by the table, facing the hero, with the gold `!`. | barks 167034, 167051, 167088, 167115; topic 167540 | #250, streamable `6vga7i` | fixed |
| Followers' attacks | any | everywhere (reported past the bridge to Adria's hut and inside it) | Leah shoots when she draws, at the enemy in front of her, and stops when the fight does. | `Attacks_Per_Second` (unset: the total floors at 0.01, so the contact frame is 50 s late) | #307 | fixed (`Living`, `HeadlessPlay follower`, `regress/follower-shoots`) |
| Leah's bow | any | everywhere she is armed (not beside Cain in his house) | On her back at rest, in her hands when she shoots. | `VisualInventoryMessage`, main hand `Bow_001`: the client draws only the weapon the server names, and only on an actor sent with bit 0 of `ACDEnterKnown.Flags` | #307, streamable `q260fj`, `rilw7f` | fixed (`Actor.OnReveal`, `HeadlessPlay follower`, `regress/leah-bow`) |
| Friendly ranged attackers | any | everywhere (seen headless only) | Leah, followers, hirelings and armed NPCs shoot only at what they can reach: no arrow loosed again and again into a wall. | nav cell flags `AllowWalk`/`AllowProjectile` (`World.HasClearShot`, the projectile's own stop rule) | #307 | fixed (`Brain.CanAttack`, `HeadlessPlay follower`) |
| Leah joins | 72095, first step | New Tristram | She starts to follow from where she stands, in front of the hero. | | #307 | fixed |
| Companions and walls | every escort | Adria's hut | A companion walks around walls; one with no way to the hero (a closed door) waits, and jumps to them only beyond its leash. | navmesh `AllowWalk` | #307 | fixed |
| Markers on the way to the ruins | 72095 steps 7 and 28 | New Tristram, The Old Ruins | The New Tristram waypoint pulses on the minimap; the closed Old Tristram Gate has a ring, and a yellow arrow while it is off the minimap. "Go to the Old Tristram Gate" completes when Leah has said 166678: she appears beside the hero, says it as she sets off for the gate, and the hero can still be on the waypoint. | | #307, streamable `q260fj` (retail), quest data 72095/28 | fixed (`act1cain`) |
| Quest ring labels | 72095 step 28 and every quest that marks a door or a monster | minimap | Pointing at the ring shows the name of what it marks ("Old Tristram Gate"). | `MapMarkerInfoMessage` string list + label: `Gizmos` 52003 under the actor's name, `Monsters` 52021 under the monster's | #307 | fixed (`QuestManager.MarkerName`, `legacyofcain`) |
| Open waypoints glow | every waypoint | New Tristram, The Old Ruins | An open waypoint is lit. | `WaypointActivatedMessage` | #307, streamable `q260fj` | fixed |
| Open waypoints can be clicked | 72095 step 7, and every quest that opens a waypoint | any campaign waypoint | Once a second waypoint is open, pointing at an open one outlines it and names it, and a click opens the map. | `PlayerSavedData.WaypointFlags` in `HeroStateMessage`: the client targets a waypoint only while it holds that one and another; `Game.UnlockTeleport` resends it | #332, client test | fixed |
| Leah in the hut and the cellar | 72095 steps 41 → 51 | Adria's hut, cellar | Short of the hut she puts a hand to her hair, then calls out the cellar. Below she walks to the foot of the ladder, faces the hero for their line and steps closer to answer. | 9010 take 2 (`Leah_Town_Idle_02`), conv 167051, 167088 | #307, streamable `q260fj` t=62 s, 69-77 s | fixed |
| Into the Cathedral | 72095 steps 47 → 11 | Cathedral door, level 1 | At the door the hero says "Tristram Cathedral. The fallen star lies within.". Level 1 opens with the hero dropping in and landing, then a line at the crater. A dying guard speaks as the hero comes near. | conv 132451, 77312, 157896; start marker tag 527872 = animation 409600 (`jumpdown_land` of each class); marker set 157889 (no data places it, so `ActI.RescueCain.cs` does) | #268, streamable `fraslb` t=4.7, 11.3, 60 s | fixed (the guard's spot is our choice) |
| Elite packs per level area | any campaign step | every campaign level area (Adventure Mode and rifts unchanged) | A few champion or rare packs per area: at most three in any area of a full Act I on Hard, none seen in Old Tristram Road or Cathedral level 1. Monster count per area is not measured. | no `SpawnPopulation` in the client's level areas; one pack per eight scenes, at most three, is an estimate from the video | #222, full Act I retail video | elite packs fixed; monster count open (`HeadlessPlay density`) |
| "A foe worth killing!" | any | anywhere | The hero calls out a champion or rare pack on first sight. | conv 355439 `x1_Hero_EliteSighted`, no data reference; 40 yards, once per pack and at most once a minute are estimates | #268, streamable `fraslb` t=54 s | fixed |
| Cain's rescue | 72095 step 11 → 17 | Leoric's Passage | The skeletons chasing Cain die as the ledge falls. King Leoric raises four around Cain, who parries them with his staff; three more rise as the hero comes down, then the Headcleaver with four. Cain can't be talked to until all are dead. | spawner markers of `trDun_Cath_Cain_Intro_01` (`QuestRange` 152014), animation tag 409664, conv 87604 | #248, streamable `yxncty` | fixed (M5, M6) |
| Cain leads the way out | 72095 steps 17 → 32 | Leoric's Passage, Cathedral garden, New Tristram | Cain stops at the bookshelf, opens it and fades there; in the garden he walks to the waypoint, turns to the hero and fades. In town only Leah has the gold `!`, Cain waits. | conv 72496, 72498, 198617 | #248, streamable `yxncty` | fixed |
| Leah's and Cain's menus | 87700 step 50, 72095 step 47, 72221 steps -1 and 41 | inn, Adria's cellar, New Tristram | Finished quest rows stay on top until the next quest begins; a quest's topics stay through the next quest; a topic another one leads to waits until that one is heard. Leah after the inn: only *The Fallen Star*. Cellar: *The Legacy of Cain*, *Tristram*, *Adria's Death*. In town, Leah: *The Legacy of Cain*, *Adria's Death*, *Life with Cain*, *Adria*; Cain: *A Shattered Crown*, *Who Are You?*, *Your Adopted Niece*, *Prophecy of the End Days*, *Mad King Leoric*. | `ConversationEligibility.cs` | #236, #248, #250 | fixed; when retail adds *The Worldstone*, *Leah and Cain's Travels* and *Leah's Childhood* is not known |
| Quest hand-ins | each quest's completion → the next one's unassigned step | New Tristram | The *Quest Complete* window stays until dismissed, the finished objectives leave the tracker, and the next quest waits with a gold `!` over its giver. | Leah 198541 and 198713; Cain 198691, 80681 and 198706; the Stranger 120357 (menu labels "QUEST: …") | `quests.txt` unassigned steps (`HadConversation`); #251 screenshots | #251 fixed (`QuestManager.Advance`) |
| Join the Templar | 72061 steps 42 → 56 → 44 | Cathedral level 3 (`a1trdun_level05_templar`) | Killing Jondar completes "Find and kill Jondar" and opens "Join the Templar" (56); Kormac's talk plays during step 56, then the bone wall breaks, the Templar unlocks, and "Search for the Royal Crypts" (44) opens. | conv 104676 `TemplarIntro_DestroysWall`, QuestRanges 105776 (`72061#-1..56`) and 80825 (`72061#44..`) | #286, walkthrough OCR 0:53:04–0:53:28 | fixed (`ActI.cs`, `HeadlessPlay jointemplar`) |
| Doom in Wortham: berserkers and priest | 73236 steps 11 → 16 → 63 → 65 | Wortham (`trout_townattack`) | After Urzel Mordreg dies, "Kill the Dark Berserkers: 0/3" counts 0/3 → 3/3 only for the step's 3 berserkers (not earlier town-fight berserkers), completes at 3/3, and opens "Talk to the Priest"; the priest offers his line when spoken to, and its end opens "Enter the Wortham Chapel Cellar" (65). | `TaskIndex = 1` (`EventReceived cnt3`), `140867:Priest` (`QuestRange` 119171 `73236#63..#-3`), conv 120372 `TownAttack_Priest` (0 CASC refs, offered in code) | #292, retail Act I playthrough | fixed (`ActI.cs`, `Priest.cs`, `HeadlessPlay wortham`) |
| Imprisoned Angel: prisoners' remains | 72801 steps 34 → 17 → 19 | The Cursed Hold (`trdun_jail_level01`) | After Queen Asylla's talk, 6 distinct prisoners' remains spawn across the jail; freeing each increments "Prisoners' Remains freed: n/6" once (1/6 → 6/6) and clears its minimap marker, re-clicking a freed one does not count, and the 6th opens "Kill the Warden" (19). | conv 103388 `Quest_Jail_Queen_01`, `102927:Ghost_Jail_Prisoner` (`InteractWithActor cnt6`, `TaskIndex = 0`) | #294, retail Act I playthrough 2:37–2:38 | fixed (`ActI.cs`, `SpawnSouls.cs`, `QuestProgress.cs`, `QuestManager.cs`, `LootContainer.cs`, `HeadlessPlay angel`) |
| Chamber of Queen Araneae | 72546 steps 8 → 17 → 31 → 19 → 21 | Caverns & Chamber of Queen Araneae (`a1dun_spidercave_01`, `a1dun_spidercave_02`) | Entering the Caverns checks off "Enter the Caverns of Araneae above Wortham" (8); entering the Chamber opens "Talk to the woman trapped in the web" (31) with no boss bar yet; approaching the cocoon plays Karyna's `WebGuyIntro`, and its end wakes a single Queen Araneae and opens "Kill Queen Araneae" (19). | conv 191494 `WebGuyIntro` (primary `104545:a2dun_Spider_Queen_Web_Door`), QuestRange 228844 `SpiderQueen_Asset` (`72546#17..19`) | #293 | fixed (`ActI.cs`, `Boss.cs`, `HeadlessPlay spiderqueen`) |

Add a section per story segment as issues come in. Keep each row short: the clip and the ids carry the detail.

## `PlayerCallout` (type 5) classification (M2 / #238)

All 61 `PlayerCallout` conversations scanned against 51,763 CASC files (`*.qst`, `*.mrk`, `*.scn`, `*.lvl`, `*.wrl`, `*.qsr`, `*.enc`, `*.act`, `*.cnd`, `*.acr`, `*.glo`, `*.gam`, `*.cnv`) for 4-byte aligned references outside `.cnv`/`.scn` and against `markers.tsv` tags `528128`/`528129`:

- **5 data-triggered (`528128`):** play through M1 (`77312`, `101585`, `123267`, `123303`, `294218`).
- **5 code-triggered (wired):** `100913` (#235), `132451` (#268), `130225`, `134565`, `205783`.
- **51 unknown (pending):** no aligned CASC reference outside `.cnv`/`.scn`; do not guess hooks without retail footage or matching event code.

| ID | Name | Trigger / Source | Status |
|---|---|---|---|
| 77312 | `PlayerCathedralEntered` | data (M1 `528128`: trDun_Cath_S_02_Stranger:3461:BoxTrigger (One Shot)) | wired (M1) |
| 86044 | `Event_House1000Undead_End` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 86917 | `Event_FamilyThatBurrows` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 96958 | `TristramSummonersKilled` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 100913 | `Player_EnteredGame_Float` | code (`Player.cs`, Act I Q87700 step -1, +60 ticks after first step on Overlook Road; #235) | wired |
| 101585 | `TownAttackCultistKilled` | data (M1 `528128`: trOut_TownAttack_E10_S15:90008:TownAttackCultistMelee) | wired (M1) |
| 111968 | `FesteringWoods_Ambush_PlayerEntersArea` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 114636 | `OasisSwarmWave_PlayerEnd` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 114739 | `OasisSwarmWave_PlayerIntro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 123267 | `DefiledCrypts_False1` | data (M1 `528128`: trdun_Crypt_E_DungeonStone_Exit_01:4893:ProximityTrigger, trdun_Crypt_N_DungeonStone_Exit_01:4893:ProximityTrigger (+2)) | wired (M1) |
| 123280 | `DefiledCrypts_False2` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 123303 | `DefiledCrypts_TheRightOne` | data (M1 `528128`: trDun_Crypt_NW_Special_01:103772:ConductorProxyMaster) | wired (M1) |
| 130225 | `PlayerSwordOfJusticeCaveCallout` | code (`ActI.cs:1094,1637`, Q117779 step 3 / Q73236 step 69) | wired |
| 130329 | `Event_OldTristCellar_QuillDemonChase_PlayerCallout1` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 131124 | `Player_SwordOfJustice_Callout_Mid` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 131508 | `Player_FarmAmbushFlyer_Mid` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 131510 | `Player_PuppyLove_Intro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 131511 | `Player_RoadsideAssistance_Outtro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 131512 | `Player_TheOldMan_Intro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 131513 | `Player_TheOldMan_Outtro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 131827 | `Player_VendorCurios_Intro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 131925 | `Player_HellportalSummoningMachine_Intro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 131927 | `Player_HellPortalSummoningMachine_Outtro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 132451 | `Player_CathedralFront` | code: the hero reaches the Cathedral door (72095 step 47, `ActI.cs`; #268) | wired |
| 132531 | `Player_SwordOfJustice_Callout_CultistsDead` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 134565 | `Player_MaghdaMansion_Mid` | code (`ActI.cs:1870`, chained after conv 134968) | wired |
| 134578 | `Player_MaghdaMansion_Outtro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 134607 | `Player_SpiderCavesGoblinCocooned_Intro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 134777 | `Event_A1_Wilderness_MultiCoffin_PlayerCallout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 134987 | `Event_A1OldTristram_ZombieTree_PlayerCallout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 135416 | `Player_QuillDemonFamily_Intro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 137582 | `Player_SpiderCaveStomachAcheCallout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 137626 | `Player_SpiderCaveHermitCallout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 138273 | `Event_A1_Wilderness_MultiCoffin_PlayerCallout_Mid` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 138837 | `Quest_trOut_Nephalem_Powers_FoundFirstKey` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 138850 | `Quest_trOut_Nephalem_Powers_FoundSecondtKey` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 138921 | `Player_FesteringWoodsAmbush_Callout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 138995 | `Player_SkeletonMassGrave_Callout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 139142 | `Player_SpiderCavesGoblinCocooned_Mid` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 139637 | `Player_GoatmanPyre_Callout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 139658 | `Player_GoatmanPyre_CalloutOutro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 139993 | `Player_RabbitHole_Callout2` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 140361 | `Event_GameHunters_PlayerCalloutOutro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 140446 | `Player_QuillDemonFamily_Outro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 140481 | `Event_A1_Wilderness_MultiCoffin_PlayerCallout_Outro` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 140533 | `Player_Tinkerer_Callout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 146440 | `Fol_TP_Borderlands3b` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 156702 | `Event_OldTristram_BlackMushroom` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 158354 | `Fol_TP_BorderlandsAlcarnus1a` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 184813 | `A2_CoiledSerpent_PlayerCallout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 195284 | `Player_ThousandPounderFloat` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 203241 | `Fol_Player_TP_Wrld_38` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 203560 | `A4_Corruption_PlayerCallout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 204930 | `Player_ZKHeadDungeonTrigger` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 205516 | `Player_AngelCorpse_Callout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 205783 | `Player_DemonGateEnd` | code (`ActIV.cs:624`, phase 3 boss death) | wired |
| 207515 | `Player_TorturedAngel_Callout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 294218 | `X1_Abattoir_EntranceBanter` | data (M1 `528128`: x1_abattoir_E_Entrance_01:3462:BoxTrigger, x1_abattoir_N_Entrance_01:3462:BoxTrigger (+2)) | wired (M1) |
| 344958 | `X1_Westm_KingEvent02_PlayerCallout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 344976 | `X1_Westm_KingEvent02_PlayerCallout02` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |
| 377054 | `x1_Catacombs_AdriaBossIntro_PlayerCallout` | unknown (no aligned CASC ref outside `.cnv`/`.scn`; likely retail event/quest code) | pending |

### Note on tag `528129` (`TriggeredConversation1`)

The 20 unique values of tag `528129` across the 189 triggered markers are not Conversation SNOs. Two of them (`140617` `Fol_Hero_Camp_Act1`, `104412` `TemplarIntro_Exposition`) are listed in `mpqdata.db`'s `TOC` table as `ConversationList`; the other 18 are in neither the TOC nor the conversation data. CASC carries no `ConversationList` assets, so `Actor.cs` resolves `528129` only when a matching asset exists in `SNOGroup.ConversationList` (or `SNOGroup.Conversation`) instead of failing on missing conversation ids.
