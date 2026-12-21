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
| M1 (#237) | **Triggered conversations are never played.** 189 scene markers carry `TriggeredConversation` (528128/528129), often with `TriggerDistance`: trigger volumes (`SphereTrigger`, `BoxTrigger`, `ProximityTrigger`, `CampfireTrigger`) and NPCs (`TristramGuard_Bow02_West` → 79978). Examples: `PlayerCathedralEntered` (77312), follower level-area callouts (`Fol_*`), `Leah_CainsRoom`. | `Actor.cs:1180` stores the tag in `_snoTriggeredConversation`; nothing reads it. | Likely part of #234; every missing "on entering X" line from the hero, followers or NPCs. |
| M2 (#238) | **Hero callouts are mostly missing.** The data has 61 `PlayerCallout` conversations; server code starts 3 of them. Some are not referenced by any data file and are fired by retail's server code, e.g. `Player_EnteredGame_Float` (100913). | `rg` for the ids in `src/`; `d3data refs 100913` finds nothing. | #235 |
| M3 (#239) | **Conversation eligibility is approximate.** Lists are synthesized per actor type, not per marker; the quest-step gate can't use `I3` as an exact step (retail plays 136980, 108743, 136945, 108687 at step 42 while their rows say 46). `AmbientFloat` lines of later steps leaked in, and menu rows of other copies of the same actor showed up. **Rule (implemented in `ConversationEligibility`):** (1) per-marker list scoping (never merged per actor type; untagged roles declare their own list explicitly); (2) quest/step gating via `SpecialEventFlag`, `SNOQuestRange`, active `HadConversation` trigger, and retail-pinned `ConversationGate` overrides (never exact `I3` matching); (3) strict type partitioning (`AmbientFloat` = proximity bark only, never a menu row even with a stray `MenuLabel`; `AmbientGossip` = click float only; menu types require a non-empty `MenuLabel` to render as menu rows); (4) at most one `AmbientFloat` bark per visit so walking away after a bark never fires a second line. | `ConversationEligibility.cs`, `InteractiveNPC.UpdateConversationList` / `OnPlayerApproaching`; `mpqdata.db` CL `18151` | #234 (fixed) |
| M4 | **Hand-written quest steps contradict the data's `QuestRange`s.** Actor visibility is set in `ActI.cs`/`ActII.cs`… step callbacks instead of following each marker's `QuestRange`. | `ActI.cs:96-98` hide the mayor and his cart at 87700 step 42, while their `QuestRange` 91615 `Tristram_WagonBlock` keeps them from 87700#-1 to 72095#-3. The Blacksmith's `QuestRange` 80977 starts at 72095#32. | #215, part of #233 |
| M5 | **Scripted encounters are hand-built and start late.** The opening fight is spawned only after talking to Rumford. | `ActI.cs:48` (step -1) only listens for conversation 151087; the waves start at step 66 (`ActI.cs:61`). | #233 |
| M6 | **No interaction lock during scripted beats.** NPCs and vendors stay talkable while a scene or fight is running, and while the NPC is speaking. | No lock exists. | #224, part of #233 |

## Pinned beats

The expected retail behavior, one row per beat. HeadlessPlay checks for parity issues should assert these rows,
not the implementation. Clip times are seconds into the tester's retail clip.

### Act I opening: Overlook Road → New Tristram → Slaughtered Calf Inn (quest 87700 `ProtectorOfTristram`)

| Beat | Quest/step | Where | Retail | Ids | Source | Status |
|---|---|---|---|---|---|---|
| Hero arrival line | 87700, unassigned step | `trOUT_Town`, Overlook Road spawn | ~3 s after a new game starts, after a few steps, the hero says "This place reeks of the dead. The fallen star must be near." Once. | conv 100913 `Player_EnteredGame_Float` (PlayerCallout, class/gender lines). No data reference. | #235, streamable `0l4i4s` t=3.0 s | missing (M2) |
| Rumford at the gate | 87700, unassigned step | New Tristram gate | Rumford and his guards are already fighting the last undead when the hero arrives. Gold `!` over Rumford and on the minimap. | conv 151087 completes the step | #233, streamable `009c70` | wrong (M5) |
| After the gate fight | 87700 step 66 → 42 | gate | No yellow ring under Rumford. Guards go back to their posts; Rumford goes back to his spot, back to the gate, facing the forest. Rumford can't be talked to (the objective points to the inn). | | #233, streamable `nkkrm7` | wrong (M5, M6) |
| Mayor and cart block the road | 87700 → 72095#-3 | town square | Mayor Holus, his cart and Nek the Brawler are there. No Blacksmith yet. | `QuestRange` 91615 `Tristram_WagonBlock`; Blacksmith `QuestRange` 80977 starts at 72095#32 | #215, streamable `j9z208` | wrong (M4) |
| Outdoor villager by the mayor | 87700 step 42 | town square | Approach: bark "Don't you dare lift a finger to help our mayor fix his wagon...". Click: floating line, no menu. No blue asterisk. | 136980 (AmbientFloat), 101029 | #216 | fixed in 1.7.0 |
| Corpse-cart guard | 87700 step 42 | by the pyre | Approach / crossing checkpoint: "Burn those corpses before they rise again!" Menu: **The Burning Bodies** only (not *Leah and Cain*). | bark 136945 `CorpsewagonCallout` (primary 5997 `TristramFloatGuard`, alt 136964 invisible guard, no CASC refs/M1 tag); menu 17693 `TristramGuardBodies`; gated until 87700#46: 86674 `Guard_About_LeahAndCain` (CL 18151) | #234, streamable `8rafjs` t=3.5 s, 13.5 s | fixed (M3) |
| Guard by the Blacksmith's spot | 87700 step 42 | by Haedrig's future spot | Approach: "I promised Marko I'd protect him, and now he's dead." No menu (stray `MenuLabel` "The Troubles" ignored). | 108687 `Tristram_PanickedGuard` (AmbientFloat, primary 5997, no CL tag on marker, no CASC refs/M1 tag) | #234, streamable `8rafjs` t=56.0 s | fixed (M3) |
| Malachi the Healer | 87700 step 42 | square | Approach: "Zakarum has fallen to disgrace..." Nothing on walking away at this stage. | 108743 `Tristram_PriestLastRites`; gated until 87700#46: 137270 `tristram_PriestProphecy1` | #234, streamable `8rafjs` t=39.0 s, 47–55 s | fixed (M3) |
| Inn villager by the door | 87700 step 42 | Slaughtered Calf Inn | Menu: *Tristram's Families* only. No asterisks in the inn. | 160629 | #216, #225 | fixed in 1.7.0 |
| Leah's inn fight | 87700 step 75 | Slaughtered Calf Inn | Leah is inside. During the fight nobody in the inn can be talked to or traded with, and there are no blue asterisks. | | #224 | wrong (M6) |

Add a section per story segment as issues come in. Keep each row short: the clip and the ids carry the detail.
