# Retail parity

Testers compare this server with retail clip by clip: missing barks, wrong menu rows, NPCs present too early, scripted
fights. Those reports come in families, and fixing one NPC or scene leaves the family alive. This page has the **rules**
that came out of them, the **choices** we made where retail gives no answer, and what is **still open**. Read it before
you fix a parity issue, and update it when you do.

The beats that are fixed are not listed: their scenarios hold them (see the
[HeadlessPlay guide](../tests/HeadlessPlay/README.md)). The table with their clip times and ids is in the
[2.5.0 version of this page](https://github.com/Mateleo/blizzless-extended/blob/v2.5.0/docs/retail-parity.md).

## Where the truth is

| Source | Has | Doesn't have |
|---|---|---|
| Client data (CASC) | Conversations (type, speakers, tree, lines, `MenuLabel`), quests and steps, `QuestRange`s, scene markers with their tags (`ConversationList` 526080, `QuestRange` 524544, `TriggeredConversation` 528128/528129, `TriggerDistance` 528384) | Anything retail's server decides in its own code |
| `src/DiIiS-NA/DataBase/mpqdata.db` | `ConversationList` contents, Act I's elite populations and 57 marker-set rules | Real per-marker lists. CASC has no ConversationList assets; most lists here were built from "every conversation whose primary NPC is this actor", so lists for stand-ins and callouts can be missing or empty. The server only loads lists that its `TOC` table names |
| Tester clips and screenshots | What retail does, when, and for whom | Ids. Map the quoted lines to conversation ids with the data |

A fix needs both: the clip for *what and when*, the data for *which ids*. If no data file names a conversation, retail's
server fires it from code, and so must we; say so in the PR.

On the Linux dev host, the d3offline workspace has `tools/clipframes <clip>` (contact sheets), `tools/d3data`
(`say "<line>"`, `conv`, `marker`, `quest`, `refs`) and `tools/retail/` (every campaign step, read from full-act videos).

## Mechanisms

The numbers are used in the code and in issues.

| # | Rule | Where, and its check |
|---|---|---|
| M1 | Markers with `TriggeredConversation` play it on approach (`TriggerDistance`, box size, `QuestRange`, `StoryModeOnly` 526341; actor tags 65840 one-shot, 65868 shape, 65822 cooldown). The values of 528129 are ConversationLists, not conversations. | `Actor.cs`, `ConversationManager`; `triggeredcallouts` |
| M2 | Only a few hero callouts (`PlayerCallout`) are placed by data. The others need code, and footage or a matching event first. [Pending ones](#hero-callouts-without-a-known-trigger). | `retailcallouts` |
| M3 | Conversations are offered per marker, never merged per actor type, and gated by event flag, quest range, the active `HadConversation` trigger, or a pinned `ConversationGate`. Never by an exact `I3` step. An `AmbientFloat` is only a bark, even with a `MenuLabel`; an `AmbientGossip` only a click line; a menu row needs a `MenuLabel`. A list's bark carries into the next quest until it has a newer one. One bark per visit. | `ConversationEligibility.cs`; `act1conv`, `barkoverlap` |
| M4 | Actors follow their marker's `QuestRange`, not a quest step's callback. Ranges may start at the end of a quest (`#-3`). **Open:** other step callbacks still hide actors by hand. | `act1conv` |
| M5 | A scripted encounter starts when the hero arrives, from the markers of its quest range. **Open:** many are still built by hand. | `ActI.FallenStar.cs` |
| M6 | During a scripted beat its NPCs are locked: no icon, no click, no trade. | `World.LockNpcs`/`UnlockNpcs` |
| M7 | A step's `OnAdvance` runs before the new `QuestRange`s apply, so a step script must not read an actor's visibility. Take only the position from the marker. | `QuestRegistry.SpawnAt`; `itherael` |
| M8 | The client builds a scene's `Environment` markers (lamps, corpses, rocks) itself. A second copy from the server doubles the light and breaks the ground. Scenery of event sets, encounters and scripts is still sent. | `Environment.ClientBuilt`; `scenelight` |
| M9 | Each scene keeps its own weather, music and ambient sound, or its area's, in a world that holds several. In a world with one, the environment's wins. The scenes of `caOUT_Town` name no sound, so the server sets two of them. | `World.AreaValues`, `Scene.ActTwoSound`; `scenelight` |
| M10 | A marker set's label tells which mode it is for: `(Set Dungeons)`, `(Adventure Mode)`, `(Open World)` stay out of the campaign, `(UberBoss)` loads in the uber realms only, and a story actor with an Adventure Mode copy on its spot is story only. | `Scene.PreCacheMarkers`; `endgameactors` |
| M11 | A campaign waypoint opens when a hero steps on it or when its `QuestRange` starts, and is lit only while another one is open. The client targets a waypoint only if `PlayerSavedData.WaypointFlags` holds it and another. `SNOWaypointLevelAreas` is just the map's hint. | `Game.OpenReachedWaypoints`, `Waypoint.IsLit`; `waypointunlocks` |
| M12 | `PlayAnimation` with duration -2 lasts until the next animation. Send a one-shot animation of a living actor with its length, or say `UntilReplaced`. On a hero, -2 locks that client's input. An idle is an AnimSet **tag**, not an animation SNO. An animation with a speed of its own (`Anim.PaceOf` above 0, as a crawl) is for walking at that speed, never an idle; the movement audit reports it. | `Actor.PlayAnimation`, `Actor.SetIdleAnimation`; `animations` |
| M13 | A character who walks out of the story fades: `Deleted_On_Server` (662) = 1 and `Scripted_Fade_Time` (663) in ticks, an int. One replaced by a copy, or hidden by its range, does not. | `Actor.FadeAway`; `act1cain` |
| M14 | Live loads a labelled marker set, `<scene> (Label)`, only when a rule of the world picks it. The server ties the labels of events to their worlds and loads `(NoCellar)`-like fallbacks only without their counterpart. **Open:** other alternatives of one spot all load: `(No Event)` with `(Iron Maiden Event)`, `(NoArmorer)`, `(NoOrbTrap)`, `(NoTinker)`, `(NoSiege)`, `(No Uber Boss Event)`, `(No Event Room)`. | `Scene.LabelWorlds`, `Scene.Fallbacks`; `eventmarkers` |
| M15 | Markers with tag 526337 = 1 wait for a script. Only the world and actor pairs listed obey it, because hiding all 3,485 would lose actors that no script of ours reveals. Level-exit portals gated by a campaign beat (`CampaignOnlyByWorld`, e.g. `ExitToTristram` in `a1dun_labyrinth_01`) obey it only in Campaign so Adventure Mode stays usable. To add one, reveal it in its step, or show that the story does without it. | `StartsHiddenActors`, `QuestProgress.RevealStartsHidden`; `hiddenmarkers`, `strangerritual` |
| M16 | A talk objective offers its first conversation on the NPC and waits for a click, unless retail starts it on approach. Only the current conversation of a sequence advances it. The unassigned first step holds until its opening talk is over, also on resume. | `questresume`, `questopenings`, `questdialogue` |
| M17 | A type 6 node of a conversation asks "is this speaker there?" and is decided when the talk starts. Both actor ids of a hired follower mean the hired one, and nobody stands in for a follower who isn't hired. **Open:** the callouts no data places, and lines behind a type 1 condition (310955, 287440). | `ConversationTree.Resolve`, `Conversation.FindSpeaker`; `followerlines` |
| M18 | A `Unique` takes its fixed `Monster.GBIdAffixes` plus `Monster.RandomAffixes` additional rolls (0 for most scripted and world uniques). Random affix rolls for Champions, Rares and random-rolling Uniques follow `MonsterAffixes.gam` per-level masks (`BS[0..69]` for levels 1..70) and skip `Monster.GBIdDisallowedAffixes`. | `Unique.cs`, `MonsterAffixGenerator.cs`; `storyuniqueaffixes`, `eliteaffixes` |
| M19 | Everything that walks on its own (monsters, NPCs, companions, scripted walks) walks through one `Locomotor`: a way planned over the navmesh (`NavGrid`, kept a body's width from walls where it can), sent as walks of 12 units at most at one speed, because the 2.8.0 client (`FUN_1407eb7f0`) warps an actor to the end of a walk of 15 units or more when it bumps into something. The server moves the actor along the same line each tick, so no position message ever corrects the client. A companion is put beside its hero only when no hero within 75 units sees it. A walker that is clicked stops where it is drawn and faces the hero for 3 seconds. A chase stops with the two bodies side by side, at most a unit apart and never inside each other (#522). | `Locomotor`, `NavGrid`, `Follow`, `MonsterBrain.StopDistance`; the [movement audit](../tests/HeadlessPlay/README.md#movement-audit), `escortwinding`, `wallchase`, `innleah`, `monsterreach` |

The [playthrough detectors](../tests/HeadlessPlay/README.md#playthrough-detectors) report symptoms of these in any run.

### Smaller rules

- **Town Portal:** locked until the hero takes the crown at 72221/54, which live shows as "Event Complete: Town Portal". The hero
  keeps it (`Toon.StoneOfPortal`). That Adventure Mode and later acts give it at once is ours (`townportallock`).
- **Massacres:** 15 kills or more multiply what the monsters earned the hero: 1.5 at 15, 1.75 at 30, 2 at 40, 2.25 at 50, 2.5 at
  75, 2.75 at 100, 3 at 150, 3.25 at 200, 3.5 at 300 and 4 at 400. Retail footage shows 1.5 at 24 and 29 kills and 2.5 at 95, and
  its experience bar jumps by about that extra share. The other steps, and that rifts have none, are what players report. The
  server names no step: the client does, from the count (`massacres`).
- **Kills** count only in the fight's own world. Mira (85900) and the Soul Grinder guardian (360241) are left out of the
  campaign's random uniques (`killscope`).
- **Objective rows:** in a step with several objectives, every listener after the first passes its own `taskIndex`
  (`act3mechanics`).
- **Companions** are copies of the NPC with the same SNO. Code that hides an NPC's variants (`World.ShowOnlyNumNPC`) must
  leave them alone (`escortstory`).
- **Talks with a companion:** a quest that asks for one (`OfferQuestTalk`) has the companion stop following and wait as an NPC
  ("... is no longer following you!"). The client lets nobody click a companion: its test (`FUN_1407d7840`) wants `Is_NPC` and
  refuses whoever has a `Pet_Owner` or is `NPC_Is_Escorting`. Bots skip that test; `ClientClick` repeats it (`act2story`, #513).
- **Bubbles:** a speaker has one, and their next line replaces it. A line with a text per gender has one timed child node
  per gender (`barkoverlap`, `barklength`).
- **Gestures:** an NPC plays the animation its line names and idles on its talk animation (70064). A hero's gesture has
  reason 12, since the client takes no input during a 5 (`gestures`).
- **Rewards** belong to a step, not to the quest, and pay by tier of the hero's level (`d3data quest`, `rewards`,
  `questrewards`). A completed quest pays its replay tiers until a campaign reset (`questrewards`, `eventrewards`).
- **Red minimap dots** come from `Quest_Monster` on a monster the client lists after `ACDCreateActorMessage`. Set it only on
  encounters retail marks: not on the gate attack, the inn and cellar risen, or the skeletons of Leoric and the Drowned
  Temple (`questdots`).
- **Quest rings** take their label from a string list: `Gizmos` 52003 or `Monsters` 52021 (`QuestManager.MarkerName`).
- **Boss gates** are `BossPortal`, not in `World.Portals`: they get the ring of an `EnterLevelArea` objective and their own icon
  (`ActorKeys.MinimapMarker`) as portals do (`questmarkers`).
- **Elites** lose their ground ring at death only through `PlayEffect` 24 (`eliteaffixes`).
- **Channeled skills** end when the hero is teleported or knocked away: the client creates the hero anew, and the beam's effect with it
  (`channelteleport`).
- **Barks** wait for each other: nobody starts one while the hero is spoken to, and who had to wait speaks once it is quiet
  (`barkoverlap`).
- **Dialogue speakers:** story variants alias to the cast member on stage (`_maghda` to `_maghda_nolaugh` /
  `_maghda_a_tempprojection`, `_stranger` to `_stranger_crater` / `_stranger_ritual`, `_x1_heaven_imperiusvo` to
  `_x1_imperius`, alongside the betrayal and town copies). A speaker gated out of the current world by an inactive
  `QuestRange` gets no stand-in, and any fallback voiceover or hidden speaker (such as Merhan inside the closed iron
  maiden) uses an inert `ConversationStandIn` (`NPC`, no brain, no boss bar, excluded from `World.GetActorBySNO`)
  revealed to the client as an invisible `_generic_proxy` with the speaker's `NameSNO` (`snoHandle`), positioned at the
  script-supplied container gizmo when given, and cleaned up before end-triggers chain the next talk (`speakers`,
  `strangerinneed`).
- **The gold dot** in a quest ring is `Quest_Monster` on a gizmo listed after `ACDCreateActorMessage`: what the objective wants
  used or reached, but not a way out or an NPC (`questdots`).
- **Checkpoints and savepoints** go off at their marker's or actor's trigger size, once per hero (`legacyofcain`).
- **Torn zombies** die with animation tag 71424 if their set has it, and the crawler rises where the upper half lies
  (`tornzombie`).
- **Weapons in hand:** the client draws them only for an actor sent with bit 0 of `ACDEnterKnown.Flags` (`follower`).
- **Followers' sheet** (`followersheet`): attributes are the row of `Hirelings` (game balance 19744) at level 1, plus 3 a level in the
  main one, 2 in Vitality and 1 in the others. Life is 10 a point of Vitality (`LifePerVitality`) plus 12% (Templar) or 10%
  (Enchantress) of the `Healing` table. Measured on five retail panels, levels 13 to 28; above that it is extrapolated, and the
  Scoundrel's 10% and crossbow are ours.
- **Followers' damage in the panel:** the client works it out from the weapon and needs a basic attack among the `Skill` attributes,
  `Primary_Damage_Attribute` and `Crit_Percent_Cap` (`followersheet`). The last follower comes back with the hero (`followerreturn`).
- **Red bars** (`QuestMeterMessage`) show on a step with a `Step<id>Meter` text. `annMeter` is an actor whose life fills the bar,
  0 included; -1 takes `flMeter` (`sideevents`).
- **Act cinematics:** an act change sends `ActTransitionMessage` without `OnJoin`, and the client plays the act's cinematic (Cain's funeral, the Black Soulstone, Heaven's gate, the Reaper of Souls opening), then the `PlayCutscene(0)` map queued after it. A hero who joins later gets `OnJoin` and no cinematic (`actchange`).
- **Heard topics** (`TalkMenuGossip`) are kept per hero across games: no asterisk and a grey row for them. Quest talks are not kept, so a replayed story still plays them on the click (`heardtopics`).
- **Opening animations** play whole: the Jar of Souls' lasts its 60 seconds.
- **Doors with an open quest range** (marker tag 527376) stand open throughout it, whoever opened them, also for a hero who resumes there
  (`opendoors`). Cain's bookshelf and Leah's gate are left to their scenes in the range's first step.
- **Wortham's chapel** is one gizmo, its side door included, broken by range 181342 (73236/63), which no marker names: state 1
  (70160), then the rest of the roof (70416), then it lies open (70432) (`wortham`).
- **Boss doors:** `BossEncounterMessage` is for a party. A hero alone goes straight in (`belialportal`, `bossdoorparty`).
- **Shots** leave from `SingleProjectileSkill.SetProjectile`'s height, and nobody but a boss shoots where a wall is in the way
  (`World.HasClearShot`). Who has one in the way walks around it (`monsterreach`).
- **Monsters' damage and life:** `Monster.AttributeModifiers` 55 and 4 are factors on the level's row of game balance 19760, not
  bonuses: 0.3 and 0.75 for a Risen (`monsterdamage`). In retail footage on Hard small blows take a fifth to a third of what 1 would.
- **Monsters' plain blow** (30592) reaches the data's 3 units past both bodies (`monsterreach`). Guards, followers and pets reach 10,
  which is ours.
- **Proximity gizmos** go off at marker 528384, else actor 65817. 66309 is the client's use range, not a trigger. A type
  without a `DeadDefault` animation leaves nothing behind (`ambientdeaths`).
- **Traps** cast the power of actor tag 66176 and strike with their animation (`traps`).
- **Bosses with fixed affixes or unused declared powers:** `SpiderQueen` (monster 26298) declares `Summon_Zombie_Crawler`
  (30550) with no summon actor and carries the fixed `Plagued` affix (`-1333953694` -> 231115); `Boss` removes 30550,
  registers her data powers (151218, 151219, 151516, 231115), and clears her venom pools, webs, spiderlings and Brood
  Daughters on death (`spiderqueen`, `bosspowers`).
- **Scripted cinematics** (`SceneScript.IsCinematic`) suppress player targeting/power casts and pause minion/hireling brains while active; scripted kills (`Living.Kill`) zero hit points and set `Dead = true` before applying `DeathPayload` (`cainshouse`).
- **Looping ritual ropes** (`RopeEffectMessageACDToACD`): the 2.8.0 client only ends a looping rope when an endpoint actor is removed (`FUN_1404da850`), while monster corpses stay alive during their death fade. Attach each beam to a dedicated `_generic_proxy` `EffectActor` destroyed on its channeler's death (`RitualBeamGroup`), and sync active proxies on `Actor.Revealed` so late-joining and returning heroes see only surviving beams (`templarritual`, `strangerritual`, `cainshouse`).
- **Life per Second** comes from gear, paragon points, passives and buffs. Every class's own regeneration is 0 (`HPRegen` in the hero table);
  *hit recovery* (10 + level) is about staggering, not life. Paragon points and Vigilant follow the `Healing` table: 0.0004 and 0.005 of it.
  Buffs write `Hitpoints_Regen_Per_Second_Bonus`: working out the gear's stats anew overwrites `Hitpoints_Regen_Per_Second`.

## Our choices

Retail data and footage don't give these. Correct them if a clip does.

- **Bosses:** Malthael changes form at thirds of his health; Azmodan starts his lava pools at 35%; Queen Araneae retreats
  at 75%/50%/25% health (3 Brood Daughters per wave, 2.5–10 s hide window); the Butcher burns at most 2/3/5 floor grates
  at >65%/35–65%/<35% health, one more every 2.5/2.0/1.4 s; Siegebreaker's charge speed; cooldowns the data leaves out;
  50 s between Shadow Clones, which fight hand to hand.
- **Bosses' damage:** 1 more than their factor in the data. The Butcher's is 1, and his retail blows are above that.
- **Companions:** one more than 50 units behind for a second is brought back (`Minion.EscortLeash`).
- **Elites:** areas without population data get at most three packs, one per eight scenes. "A foe worth killing!" comes
  within 40 yards, once per pack and at most once a minute.
- **New Tristram's towers:** which projectile burns. No data names it; `Ranger_BombArrow` looks like the one in the footage.
- **Monster count:** one pack per 4000 square units of walkable ground at most, set so that Act I's open areas have what a full
  retail video shows, four to nine monsters per 10,000 (`density`). Small caves hold about twelve, not six to nine. The
  populations' own `Density` fits no single unit.
- **Act I:** the dying guard's spot, which blows Cain parries, where Leah runs to in the inn and how close the Risen must be (`innleah`), the number of cultists at the
  Drowned Temple, the brigands' variants, and that topic 141854 waits for 72221/43.
- **Act II:** three people per evacuation cart. The cultists' footprints all show at once; live reveals them in stretches.
- **Act III:** wave sizes of the lift and catapult events, five turns of the winch, and where Azmodan's head appears in the
  Breach.
- **Act V:** where the second and third guidestones stand and which rune is which sigil, the houses' doors, and the timing of
  Myriam's cemetery lines and Lorath's last two in the marsh.
- **Towns:** which vendor callout and which camp fire talk comes first.
- **Traps:** the punji gate's half circle, and the larva cloud's and molten pool's damage per second.
- **Elite powers:** that the Arcane beam's damage falls at each 0.2 s refresh, that pools of one power do not add up, the
  Mortar shell's inner radius of 3, and that champions, rares and their minions swing for 2.5, 3.5 and 1.5 times a plain
  monster's blow.
- **The Skeleton King's whirlwind:** hits four times a second; the data gives each hit's share (0.3) and not how often. The
  speeds of the goatman's spear and ice ball. Gluttony's gas cloud keeps its own figures.
- **Necromancer:** Contamination's 100% falls once a second; Bone Spikes strikes within 5 units, though the data's radius is 10; Death
  Valley's strip lies across the point aimed at. All skills of all classes reach about 10 units further than their radius
  (`_GetTargetsInRadiusHelper`).
- **Pets:** monsters take a tenth of their damage from a hero's pets; no footage shows what live takes.
- **Story lines on the way:** every distance and delay.

## Still open

- **Monster count in small caves** (#222): about twelve per 10,000 square units, where footage shows six to nine.
- **Boss powers not done:** Siegebreaker's bite; Cydaea climbing her web (212136, 212237); Azmodan's demon portals; Urzael's
  stomp (361300); Adria's jump back (284247); Malthael's appendages (330063), rift (330084), orbs (347681) and lightning
  (348226, 358059); Diablo's lightning breath, charge, stomp and teleport; his Shadow's vanish (136237).
- **Necromancer:** Simulacrum does nothing. Bone Spirit's Possession doesn't charm. Siphon Blood deals 300% each half second, where the
  data says 150% and its pace isn't known. Not done: Blight's damage reduction, Decrepify's Borrowed Time, Land of the Dead's Shallow
  Graves (Frozen Lands and Land of Plenty are approximate). Cursed Scythe slows instead of cursing.
- **Not played:** the green sky of Caldeum's evacuation, Cydaea's 207632, and Act V's events 365120 (Firestorm) and 368970 (Treason's Final Reward), whose scenes no map holds.
- **Kill streaks:** ours last 4 s after a kill. In footage they end about 2.6 s after the last one, but blows seem to keep them
  going too. Destroying objects and killing with traps pay experience, where live gives speed and resource.
- **Healing skills** ignore the share of your Life per Second that their tooltips add (7% for Mantra of Healing). Except for that
  mantra's, their amounts are estimates, not the `Healing` table's.
- **Followers' skills:** a hired follower only strikes or shoots; none of the skills picked for them is used.
- **Followers in trouble:** a follower whose life runs out is back at full life at once. Their life regeneration is a guess.
- **Not placed:** Leah in the Archives lobby (57337/35).
- **Not known:** when the topics *The Worldstone*, *Leah and Cain's Travels* and *Leah's Childhood* appear, when the freed
  Iron Wolves take their place, and what a bounty's treasure class 377381 holds.
- **Not seen on a real client:** the lights of Malthael's last phase.
- **Bounty 350560** (Guardian Spirits) is not generated, so it is not offered.
- **Conversation lists without lines we can name:** 378193 (Act II miner), 104412 (the caged Templar).

### Story lines on the way

Lines of Acts I to III that no quest step waits for and no trigger starts. `StoryLines.Acts.cs` lists them with the step,
world and condition of each: once a game, campaign only, to a hero who has nothing else to listen to. The condition comes
from the speaker's marker, its actor's quest range, the conversation's listeners, or the line it answers. Left out:

| Lines | Why |
|---|---|
| 106760, 139313, 147884, 91175 | The speaker has no marker, or is never visible at that step |
| 163548, 83084, 194173, 194182 | The server doesn't place the speaker |
| 136664 | Its ghost spawners stay empty |
| 113912 | Its guards leave as the step begins |
| 134154, 175282, 181807, 181815 | Leah is elsewhere at that step |
| 164505, 165023, 177432, 187864, 212084 | Kulle's spirit takes the place of their speaker |
| 168855 | There is no ambush at the waterfall |
| 195521 | No trigger in the data |
| 146440, 165032, 193616, 198057 | Follower lines (M17) |

### Side events

`Events.SideScenes.cs` (Acts I to III) and `ActV.Events.cs` play an event where its scene is, in both modes. One the heroes
leave for 20 seconds starts over; one that is won does not come back. Ours, because the data doesn't say: the waves of the
Jar of Souls, which spawn belongs to which prison of the Guardian Spirits, the number of oasis swarms, and the time limits
of Forged in Battle (60 s) and the Cursed Glacier (90 s).

### Hero callouts without a known trigger

34 of the 61 `PlayerCallout`s. No data file outside `.cnv`/`.scn` names them, so don't guess a hook without footage or matching
event code.

- **Act I:** 86044 `Event_House1000Undead_End`, 86917 `Event_FamilyThatBurrows`, 111968
  `FesteringWoods_Ambush_PlayerEntersArea`, 130329 `Event_OldTristCellar_QuillDemonChase_PlayerCallout1`, 131124
  `Player_SwordOfJustice_Callout_Mid`, 131508 `Player_FarmAmbushFlyer_Mid`, 134578 `Player_MaghdaMansion_Outtro`, 134607 and
  139142 `Player_SpiderCavesGoblinCocooned_Intro`/`_Mid`, 137626 `Player_SpiderCaveHermitCallout`, 138837 and 138850
  `Quest_trOut_Nephalem_Powers_FoundFirstKey`/`FoundSecondtKey`, 138921 `Player_FesteringWoodsAmbush_Callout`, 156702
  `Event_OldTristram_BlackMushroom`
- **Acts II and IV:** 114636 `OasisSwarmWave_PlayerEnd`, 184813 `A2_CoiledSerpent_PlayerCallout`, 203560
  `A4_Corruption_PlayerCallout`
- **Act not established:** 131510 `Player_PuppyLove_Intro`, 131511 `Player_RoadsideAssistance_Outtro`, 131512 and 131513
  `Player_TheOldMan_Intro`/`_Outtro`, 131827 `Player_VendorCurios_Intro`, 135416 and 140446
  `Player_QuillDemonFamily_Intro`/`_Outro`, 139637 and 139658 `Player_GoatmanPyre_Callout`/`_CalloutOutro`, 139993
  `Player_RabbitHole_Callout2`, 140361 `Event_GameHunters_PlayerCalloutOutro`, 140533 `Player_Tinkerer_Callout`, 205516
  `Player_AngelCorpse_Callout`, 207515 `Player_TorturedAngel_Callout`
- **Follower talks:** 146440 `Fol_TP_Borderlands3b`, 158354 `Fol_TP_BorderlandsAlcarnus1a`, 203241 `Fol_Player_TP_Wrld_38`

## Updating this page

A new mechanism gets a row, with its code and check. A fixed one keeps its rule and loses its "open". Put a value you had to
invent under *Our choices*. The clip, its time and the ids of a single beat go in the PR and in its scenario, not here.
