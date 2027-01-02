# HeadlessPlay: scripted bots against the real game server

HeadlessPlay hosts the real game server in-process and drives one or more bot players over the real
game-server wire protocol: a TCP connection, `GameBitBuffer` framing and the production `GameMessage`
classes in both directions. No Diablo III client, display or Wine is involved, so scenarios run in a
few seconds and reproduce gameplay bugs deterministically.

What is real and what is stubbed:

| Part | In HeadlessPlay |
| --- | --- |
| Game server listener, `GameClient` parsing, game loop, worlds, actors, powers, quests | Real (production code) |
| Game creation | Real `GsBackend` handling the same `diiiscg` message the battle server sends |
| Battle server (BGS, login, matchmaking) | Stub: `FakeBattleBackend` on a private port records what the game server reports |
| Battle.net session (`GameClient.BnetClient`) | A `BattleClient` on a null channel that is never active; the notifications sent to it are recorded (`Bot.Bnet`) instead of written |
| Account database | A throwaway database (`diiis_headless` by default); `--fresh` recreates it |
| Game data | The installed CASC data (`--game`) |

It refuses to use the `diiis` and `worlds` databases for accounts, listens on its own port (21345, the
stub backend on 21346) and never connects to the live battle server, so it can run next to a live server.

## Run

`tools/check.sh ci` runs `login`, and `tools/check.sh play /path/to/DiabloIII [SCENARIO ...]` the gameplay suite or the
scenarios you name, both on a temporary PostgreSQL. By hand, from the repository root with PostgreSQL running (`login`
alone needs no `--game`):

```bash
dotnet publish src/DiIiS-NA -c Release -o /tmp/publish
dotnet run --project tests/HeadlessPlay -c Release -- \
  --publish /tmp/publish --game /path/to/DiabloIII [--fresh] [--bots 2] [--act 0] [--class Barbarian] [--female] smoke party rejoin
```

Exit code 0 means every scenario passed. The server log goes to `<publish>/logs/headless.log`; `-v` also
echoes it. `HEADLESS_FIRST_CHANCE=1` prints every first-chance exception thrown in server code, which finds exceptions
swallowed by background tasks.

[Campaign checks](../../docs/campaign-audit.md) has the all-act gate, `--campaign-trace` audits and real-client
recordings.

## Scenarios

`tools/check.sh full` runs all of them but `assets` and `autoplay`. What each one asserts in detail is in its code.

### Protocol and session

| Name | Bots | Checks |
| --- | --- | --- |
| `smoke` | 1 | Join over TCP, enter the world, receive ticks and actors |
| `login` | 0 | REST login: address in any case, broken posts answered with 400, odd account lookups, bad battle.net calls dropped |
| `probe` | 0 | Connections that close without joining cause no server error |
| `depot` | 0 | Every content handle leads to a file on the REST listener whose sha256 matches |
| `archiveindex` | 0 | Every installed file read through the archive index is what CascLib reads; a damaged, wrong or unwritable index falls back |
| `logout` | 1 | Leave Game twice on one connection, and a retry after the session is gone |
| `joinpause` | 2 | A second hero, or the same one over a new connection, ends a pause or an open menu's standstill for good |
| `full` | 5 | A fifth player is refused with result 31003 until a slot frees up; runs `monsterz` |
| `rejoin` | 2 | Leave and rejoin eight times; index stays 0-3, the host gets a fresh player message |
| `herotwice` | 2 | A hero joins again while its first, dead connection is still open, in the same and in a new game: it plays once and keeps the experience of both connections |
| `stalledreader` | 2 | A client that stops reading does not stop the game for the other; it gets everything in order when it reads again, or is dropped by time or by size and can rejoin |
| `party` | `--bots` (≥2) | Everyone is told about everyone; monster health scales with the party |
| `afk` | 1-2 | The AFK kick: party, open rift, and turned off |
| `pauseclock` | 1-2 | A lone player's pause or open menu uses up no cooldown, buff, conversation or rift time; a second hero ends an open menu's standstill |
| `lastmode` | 1 | The last played mode is saved; an Adventure game keeps the campaign quest |
| `presence` | 1 | A hero's level area reaches rich presence without moving |
| `hardcore` | 1 | A hardcore death is saved and listed among the fallen; a softcore one changes nothing |
| `dbwrites` | 1 | No SQL under the update lock for gold, shards, items, levels, paragon, statistics and a rift's end |
| `dbcut` | 1 | Database connections cut again and again while the hero earns and spends: no gold, shard or item lost or doubled |
| `dbrejoin` | 1 | Leaving with unsaved gold, shards and items and joining at once finds them all |
| `lostjoin` | 2 | A hero whose connection is lost while joining is not left in the game and can join again |
| `campaignreset` | 1 | A campaign reset restarts only the caller's hero |
| `bgsheroes` | 0 | Hero, profile, settings, collection and store requests ([coverage](../../docs/bgs-coverage.md)) |
| `bgssocial` | 0 | Account, session, presence, friends, whispers, blocks, reports |
| `bgsparty` | 0 | Party channel, settings, invites, chat, promote, kick, matchmaking |
| `adventureoff` | 1 | With Adventure Mode off, the default, asking for it resumes the hero's campaign, the menus show that campaign, Challenge Rifts still start, and the switch turns the mode back on |
| `bgsguilds` | 0 | Clans and communities |

### World, movement and travel

| Name | Bots | Checks |
| --- | --- | --- |
| `waypoints` | 1 | Every campaign waypoint of the act lands in its world and level area |
| `advwaypoints` | 1 | The same for every Adventure Mode waypoint of the five acts |
| `waypointunlocks` | 1 | Campaign waypoints open at retail's quest step, in all five acts |
| `townportal` | 1 | Town Portal cast twice still leads back to where it was cast |
| `townportallock` | 1-2 | The Town Portal is locked until the Skeleton King's crown (72221/54), which gives it to the whole party; who has it keeps it |
| `northgate` | 1 | The north-gate ladder into the Weeping Hollow and back |
| `portaldest` | 1 | The Old Ruins portal and the Blood Marsh catacomb entrances lead to the right place |
| `sidedungeons` | 1 | Side dungeons without layout data generate and can be left |
| `gardens` | 1 | Adventure Mode's Gardens of Hope tiers generate and chain both ways |
| `genstall` | 1 | New levels never stall the game loop over 100 ms. It measures time: run it alone if it fails |
| `monsterz` | 1 | No two monsters on one spot at different heights |
| `density` | 1 | Elite packs per level area of the campaign |
| `reveal` | 1 | An actor missing from the revealed objects is logged instead of throwing |
| `revealstress` | 4 | Concurrent teleports, moves and broadcasts lose no reveal |
| `longpause` | 0 | A server that stands still for 5 seconds takes 2 off cooldowns and the rift clock |
| `movestress` | 0 | Four threads on the world's position index lose no object |
| `minimap` | 1 | Act IV's vendor scenes show on the minimap |
| `scenelight` | 1 | No second copy of client scenery; each scene has its own weather, music and sound |
| `scriptdoors` | 1 | Doors nobody can open are shown open; quest gates stay shut |
| `opendoors` | 1 | Every campaign door with an open quest range: shut before it, open once it begins and for a hero who resumes in it |
| `westmgate` | 1 | Westmarch gates start open or shut as their mode and quest want |
| `ambientdeaths` | 1 | Crows, rocks and collapsing walls go off at their distance and leave the right remains; the dying guard (#363) crawls at the crawl's own pace while he speaks |
| `traps` | 1 | Every trap hurts who it should, when its animation strikes |

### Combat and monsters

| Name | Bots | Checks |
| --- | --- | --- |
| `combat` | 1 | A monster hurts the hero and the hero hurts it |
| `monsterdamage` | 2 | Monster blows, elite powers and life per vitality follow the game data; Dexterity gives no dodge, and heroes still hit each other for a tenth |
| `fixedlayouts` | 1 | Every drawn dungeon layout has its entrance, exit and a way between them on tiles its set has, and the hero arrives at the entrance |
| `massacres` | 1 | 15 kills in one go are a massacre: the banner's multiplier, and the share of what the monsters earned that it adds |
| `haedrigleads` | 1 | After "Follow me" Haedrig runs to the cellar, opens it, climbs down and fights beside the hero (72221/43) |
| `necromancerskills` | 1 | Every Necromancer attack, with each rune, hurts and costs what the client's tooltip says; Essence starts full and survives a change of world |
| `monsterfreeze` | 1 | Non-boss monsters end `PowerAction` when out of reach, ranged monsters fire at 30–40 u, stopped walks do not start `FastAttack`, stationary monsters wait cleanly, and Nigel's gang reaches the Old Mill yard (`72738/92`) |
| `wallchase` | 1 | A Risen behind a wall walks round it to the hero and strikes |
| `canyonleap`, `iceleap` | 1 | Lacuni on the cliffs of the Sundered Canyon and on the ledges of the ice caves (#515) stay at their posts until the hero is in the trigger below, then leap onto the floor beside the hero and fight |
| `monsterreach` | 1 | A zombie's blow lands within 3 units of the hero's side and not beyond, six of them all find room to strike, an archer behind a wall comes round it before shooting, and an arrow past the hero misses |
| `monstermath` | 1 | Damage and life of 17 monsters at six levels and five difficulties, worked out by hand from the tables, against the life a hero loses; armor and resistance, party sizes, and a real fight with three Risen on Normal and Hard |
| `walkpull` | 1 | A bot pulled by Vortex on its way still arrives |
| `eliteaffixes` | 1 | Elite affix rules, and the effect of each affix. An encounter of 100-199 ms is replayed once for timing |
| `storyuniqueaffixes` | 1 | Story and world uniques use Monster fixed/random affix data; elites respect per-level and disallowed affix tables |
| `affixload` | 1 | Effects of 60 elites stay bounded, end, and keep updates under 100 ms |
| `bosspowers` | 1 | Siegebreaker, Cydaea, Azmodan, Urzael, Adria and Malthael land each of their powers and leave nothing behind |
| `butcher` | 1 | The Butcher's chain hook, fan of spears, fiery charge with telegraph, staggered untargetable floor grates, and death cleanup (campaign, Adventure Mode and Rift Guardian) |
| `diablophases` | 2 | Diablo's phases and lines in the campaign, also after a lethal hit; bounties are untouched |
| `diablomechanics` | 2 | Shadow Clones and bone prisons |
| `skeletonking` | 1 | Adventure Mode raises one Skeleton King |
| `follower` | 1 | Hired followers and Leah attack beside an idle hero, never through walls |
| `followersheet` | 1 | A follower's level, attributes, damage, toughness and first gear, against retail's panels |
| `followerreturn` | 1 | A follower joins when their offer is accepted and is back in the hero's next game |
| `necro` | 1 | Command Golem's cooldown for each rune |
| `barbarian` | 1 | Attack speed buffs end cleanly; Revenge uses up its free cast |
| `resistances` | 1 | The client is told the server's resistances |
| `liferegen` | 4 | Life per Second from gear, paragon points, passives and mantras heals at the rate shown, and ends with its buff |
| `killscope` | 1 | Kills in another world don't count; story uniques stay out of the campaign's random pool |

### Items, rewards and progress

| Name | Bots | Checks |
| --- | --- | --- |
| `inventory` | 1 | A backpack survives a trip to another world |
| `itemcmd` | 2 | `!item`, artisan training, crafting levels, material tab, drop quality |
| `affixes` | 1 | Legendaries with a fixed damage affix roll no second one |
| `vendor` | 1 | Sell, buyback and repair prices |
| `crafting` | 1 | Salvage, sockets, enchants and Kadala |
| `kadala70` | 1 | Kadala at level 70 |
| `urshi` | 1 | Gem upgrade odds and attempts |
| `altar` | 1 | Altar of Rites: prices, order, bonuses, hardcore |
| `armory` | 1 | Save, rename, icon, equip and clear a loadout |
| `paragon` | 1 | GM command rights, `!levelup`, shared Paragon |
| `achievementcmd` | 1 | `!achievement` by name, number and `all` |
| `commandlist` | 1 | `!commands` per user level |
| `bountyach` | 1 | Bounties advance their achievements by one, also after a reload |
| `questrewards` | 1 | Every rewarded campaign step pays what the data says, once |
| `eventrewards` | 1 | Events, bounties and rifts pay their tiers; replay tiers and reset |
| `difficulties` | 1 | Monster health, damage and drops per difficulty |

### Rifts, set dungeons and party votes

| Name | Bots | Checks |
| --- | --- | --- |
| `rifts` | 1 | Every rift tileset has monsters and an entry |
| `riftfloors` | 1 | The second floor can be reached and completed |
| `riftparty` | 2 | A member's kills count while the leader is in town |
| `greaterrift` | 1 | Refusals, tier table, guardian |
| `pilotreach` | 1 | Monsters by walking distance on every tileset (`PILOTREACH_MAPS`, `PILOTREACH_DIAG=1`) |
| `challengerift` | 1 | The week's hero, floor, clock, victory and cache |
| `openworld` | 1 and 3 | Close Greater Rift, Enter Boss Room and Game Reset |
| `partyvotes` | 4 | Greater Rift invitation, vote kick, party guide |
| `bossvote` | 2 | Boss vote: accept, decline, continue without |
| `setdungeonmaps` | 0 | All 28 set dungeons build and can be walked |
| `setdungeon` | 1 | One set dungeon from the totem to mastery |
| `setdungeonparty` | 3 | Its invitation and votes |
| `setdungeongoals` | 7 | Both objectives of every dungeon (`SETDUNGEON=<part of a key>`) |
| `uiactions` | 1 | Client buttons: potion, skill swap, Paragon reset, cosmetics, stack split, Identify All, dyes |
| `npcsolo` | 3 | NPC portrait and menu, act travel, pause, pet, trade by portrait |

### NPCs, talks and companions

| Name | Bots | Checks |
| --- | --- | --- |
| `act1conv` | 2 | New Tristram's barks, menus and icons per hero |
| `speakers` | 1 | Story speaker aliases, inert voiceover stand-ins, chained cleanup, and `QuestRange`-gated line suppression |
| `townlists` | 1 | Vendors' callouts and greetings in every town; the freed Iron Wolves |
| `heardtopics` | 2 | A topic heard in one game keeps its row grey and its NPC without the blue asterisk in the hero's next game, and only for that hero |
| `tyraeltopics` | 1 | Tyrael's topics in Pandemonium and the hubs |
| `banter` | 1 | Camp fire and hub talks |
| `healers` | 1 | Every town's healer heals and speaks on each click |
| `followerlines` | 1 | The hired follower's lines in every talk of the data |
| `triggeredcallouts` | 1 | Marker-triggered lines, the hero's arrival lines and the elite callout |
| `retailcallouts` | 1 | Hero callouts of Acts I to III at their place |
| `barkoverlap` | 2 | A speaker's next line replaces the last; others' stay |
| `barklength` | 2 | Lines with a text per gender last their time |
| `gestures` | 1 | NPCs and heroes gesture on their lines |
| `animations` | 1 | Scripted animations carry their length, idles their tag |
| `escorts` | 2 | NPC replacement, catch-up and dismissal in each act |
| `escortstory` | 1 | Who follows the hero at which step |
| `escortcatchup` | 1 | Companions keep up with a hero in a hurry |
| `innleah` | 1 | Leah at the inn (#437) shoots once a second and hardly hurts, leaves a lone Risen alone but runs from two, looks for a clear shot behind a pillar, and goes back to her post, facing the way she did |
| `escortwinding` | 1 | Leah follows the hero through the Cathedral's corridors, never through a wall, and stops beside him |
| `adria` | 2 | The right Adria in Act III's armory |
| `hiddenmarkers` | 1 | Actors that wait for the story stay hidden until then |
| `endgameactors` | 1 | No Adventure Mode actor in the campaign, and the other way round |
| `eventmarkers` | 1 | Event actors stay in their event |

### Campaign

| Name | Bots | Checks |
| --- | --- | --- |
| `questresume` | 1 | Resuming a save at a quest's first checkpoint |
| `questopenings` | 1 | Opening steps hold until their dialogue is over |
| `questdialogue` | 1 | Imperius, the Stranger and Adria through the next opening |
| `questmarkers` | 1 | Map markers follow the quest, also to the gates of boss lairs |
| `channelteleport` | 1 | Ray of Frost ends when the hero is teleported, and comes back with the held button |
| `tornzombie` | 1 | A torn zombie dies in two and its crawler rises where the upper half lies |
| `questdots` | 1 | Red minimap dots on the right monsters, gold ones on the things an objective wants |
| `actchange` | 1 | Going from each act into the next |
| `act1` | 1, then 2 | The Fallen Star and Rescue Cain, played through |
| `oldruins` | 1 | The hunt for the Wretched Queen |
| `rumford` | 1 | Captain Rumford in town |
| `gateguards` | 1 | New Tristram's gate guards shoot as they should |
| `legacyofcain` | 1 | The Legacy of Cain: gate, hut, cellar, markers |
| `act1cain` | 2, then 1 | Cain's rescue, with skips and resumes |
| `act1handoff` | 2 | Both heroes get the next quest once |
| `jointemplar` | 1 and 2 | Reign of the Black King: Join the Templar |
| `templarritual` | 1 and 2 | Templar rescue ritual: 6 channeler beams, per-cultist cleanup, party join/return, resume, Adventure Mode |
| `wortham` | 1 | The Doom in Wortham: berserkers and priest; the chapel breaks open over its cellar, and stays so |
| `cainshouse` | 1 and 2 | Cain's House ritual: red arcs, combat suppression, blast kills, floor portal, skip cleanup |
| `spiderqueen` | 1 | Trailing the Coven: the web woman and Queen Araneae |
| `angel` | 1 | The Imprisoned Angel: the six prisoners |
| `strangerritual` | 1 and 2 | Cells of the Condemned: 6 ritual beams (102191), per-cultist cleanup, Stranger poses, hidden return portal until 120253 ends, party/resume/Adventure Mode |
| `act1mechanics` | 1 | Act I: beacons, Old Mill, Wortham, Templar, Mira |
| `act2mechanics` | 1, then 2 | Act II: levers, rituals, Hakan, Shen, Adria's portal, Belial's last scene |
| `act2story` | 1 | Act II: Enchantress, Maghda, Kulle, evacuation, siege |
| `belialportal` | 1 | The portal to Belial |
| `bossdoorparty` | 2 | A boss's door asks a party, and takes it in once both agree |
| `belialsoul` | 1 | Taking Belial's soul |
| `act3mechanics` | 1 | Act III: visions, objective rows, Sin Heart, betrayal |
| `act3story` | 1 | Act III: lift, catapults, Tyrael, Cydaea, Azmodan |
| `itherael` | 1 | Itherael appears after The Thousand Monster |
| `act4rifts` | 1 | Act IV: Hell Rifts, Auriel, act farewells |
| `act5mechanics` | 1, then 4 | Act V: guidestones, cutscenes, ending, hero spirits |
| `act5story` | 1 | Act V: siege runes, ram, boss entrances, Malthael's soulstone phase |
| `act5events` | 1 | Act V: houses of Westmarch and map events |
| `act1lines` | 1 | Story lines on the way, Act I |
| `act2lines` | 1 | The same, Act II |
| `act3lines` | 1 | The same, Act III |
| `sideevents` | 1 | Side events of Acts I and II |
| `sideevents3` | 1 | Side events of Act III |
| `strangerinneed` | 1 and 2 | A Stranger in Need: hidden Merhan speaks from closed iron maiden (218060, no stand-in), spawner hidden for Tormented Behemoth (M18 affixes), reset after opening, party death, Adventure Mode |

### Tools

| Name | Bots | Checks |
| --- | --- | --- |
| `detectors` | 1 | The [playthrough detectors](#playthrough-detectors) work inside a game |
| `autoplay` | `--autoplay-bots` (1) | Plays the campaign; see [Autoplay](#autoplay) |
| `assets` | 0 | Lists game data: `ASSET_GROUP`, `ASSET_MATCH`, `ASSET_FULL=1`, `ITEMTYPES=1`, `ITEMSETS=1`, `POWERS=<regex>` |

### Act I checkpoints

`act1` can start at a quest step: `--act1-quest QUEST --act1-step STEP`. `--act1-report FILE` saves the checkpoint table,
and `--act1-fresh-heroes` uses new level-one heroes on their own accounts, for clean comparisons.

| Quest | Steps |
| --- | --- |
| 87700 (default) | 66 gate fight, 42 inn entrance, 75 inn fight, 46 Leah, 50 Rumford, 60 Wretched Mother, 27 Wretched Queen, 55 Old Tristram waypoint |
| 72095 | 7 start, 28 Old Tristram exit, 32 back to Leah |
| 72221 | 41 Haedrig, 43 cellar, 35 north gate, 25 cemetery, 37 Defiled Crypt, 54 turn-in. Starting at 37 or later skips the artisan unlock |
| 72061 | 30 waypoint trip to the Cathedral Garden, then on to step 44 |

Bots use the accounts `bot0@`, `bot1@`, ... and heroes such as `Bot0Barbarian`. Levels and gear stay in the harness
database.

## Autoplay

### Solo run of one act

```sh
tests/HeadlessPlay/solo-act.sh 2 /tmp/solo-act2 --game ../game --port 21925
```

The arguments are the act (1-5) and a new results directory; runs side by side need their own `--port`. Without
`--publish` it starts its own PostgreSQL 17 container. One assisted hero (invulnerable, boosted damage, levelled and
geared from Act II on) plays from the act's first quest to the next act's, or to the end in Acts IV and V. It gives up after
`SOLO_STALL` seconds without progress (default 600).

Read `report.md` for one line per step and the `FINDING` lines, and `audit.log` for missing story beats or odd NPC
movement. A stall, a missing handoff or an audit failure exits nonzero; findings alone don't. `solo-act1.sh` is
`solo-act.sh 1`.

It uses `--autoplay-fast`, which joins up to four straight cells into one movement. Use ordinary autoplay for movement
timing and proximity triggers.

### General autoplay

`autoplay` plays the campaign without a script. Each step it reads the current quest triggers and does
what they wait for: kill, use, approach, talk or enter an area. It travels over portals, waypoints and
the Wortham ferryman, explores worlds it has not seen, and, when no walk reaches a target, tries the
waypoints of that world and opens closed gates. Bots are kept alive (`--autoplay-no-assist` turns that off).
`--autoplay-level N` sets the game's level only; with `--autoplay-gear` the hero also levels to N through
experience and gets a magic or rare item of its level and class in every slot, which a run without assist needs.

```sh
HeadlessPlay autoplay --autoplay-until 80322 --autoplay-stall 240 --autoplay-report act1.md
```

A fresh level-one hero plays Act I to the start of Act II (quest 80322) in about 35 minutes.
`--autoplay-quest Q --autoplay-step S` starts at a quest step, but a jump does not unlock the waypoints
a real save would have, so far-off areas (the Highlands) can be out of reach: prefer full runs.

The report has one `OK` line per step. When no step completes for `--autoplay-stall` seconds it writes a
`STALL` block (objectives, last failure, nearby actors, closed doors, the world's waypoints, the
walkable region around an unreachable target and the portals on its edge) and exits 1.
`AUTOPLAY_TRACE=1` logs every attempt.

## Playthrough detectors

The server watches every running game while the event trace is on (`GSSystem/GameSystem/PlaythroughWatch.cs`,
rules in `PlaythroughRules.cs`), so HeadlessPlay and the real-client tools report the same findings. HeadlessPlay
turns the trace on for every scenario (`--no-watch` turns it off) and prints `FINDING` lines: during `autoplay`
and when a session closes. Each finding is also a `finding` trace event (`/debug/pilot/events?kind=finding`)
with the rule, quest and step, actor SNO, world and position. A finding does not fail a scenario; read it.

| Rule | Reported when |
| --- | --- |
| `step-without-condition` | A step completes and none of its objective sets in the quest data can have been met (conversation heard, world or level area entered, actor used) |
| `needed-npc` | The speaker of an awaited conversation is hidden, unrevealed, not offering it or not interactable for 5 s |
| `npc-not-interactable` | An NPC whose `QuestRange` is active and that has menu conversations cannot be talked to for 8 s |
| `never-revealed` | A visible actor within 40 units of the hero was never revealed to the client |
| `no-marker` | An open objective's target in the hero's world has no minimap marker for 4 s. A talk without a quest icon in the game data that starts on approach is not a target |
| `waypoint-inactive` | A waypoint the hero can travel to was not sent to the client as active |
| `npc-jump` | An NPC or follower moves more than 20 units at once while the hero walks |
| `npc-inside-hero` | A follower stands inside a standing hero, having walked there |
| `npc-off-navmesh` | A walking NPC or follower is off the navmesh (into or through a wall) |
| `projectile-never-ends` | A projectile is alive for 12 s |
| `attack-without-target` | One attacker launches 3 projectiles in a step with no enemy within 90 units |

`autoplay` adds one of its own, `talk-not-clickable`: the quest waits for a talk with somebody the client would not let
its player click, by the client's own test on what it was sent (`ClientClick.cs`). A scene that opens its step by itself
is left out. A speaker who is still an escort offers no talk at all: the run stalls there.

A known and explained case goes in `PlaythroughRules.Allowed`, with its reason. Every rule has a bad and a clean
case in `tests/CombatRegression/PlaythroughRuleChecks.cs`. Not detected: what only the client draws (a menu that
opens wrongly, a waypoint the client leaves unlit although the server sent it as active).

## Movement audit

Every bot models, from its own wire and the game tick each packet carries, where the client draws each monster, NPC and companion: a walk goes from
where it is drawn to the message's end at the message's speed (`MovementAudit.cs`). Each scenario prints a `MOVEMENT`
line for what breaks it and fails on any, and `autoplay` and `solo-act.sh` report and count them
(`--no-movement-audit` turns it off). A move the server announces as a teleport, a change of world or a power
(`MovementEvents.Note`) is not counted, nor the arc and fixed moves of powers.

| Rule | Reported when |
| --- | --- |
| `snap` | A position message puts the actor more than 2.5 units from where the client draws it, with no announced move |
| `long-leg` | A walk of 15 units or more: the 2.8.0 client warps to the end of such a walk when it bumps into something |
| `through-wall` | A walk crosses a unit or more off the navmesh between two walkable points |
| `off-navmesh` | A walk from the navmesh ends off it |
| `desync` | At a new walk, the server has the actor more than 4 units from where the client draws it at the same game tick (every packet carries its tick) |
| `escort-warp` | A companion is put somewhere else more than 5 units away while a hero within 60 units can see it |
| `in-place` | An actor that stands idles on, or plays as a loop, an animation that carries a body along (`Anim.PaceOf` above 0: a crawl, a walk, a run) |
| `glide` | A walk goes with a tag the actor's animation set lacks, or with an animation played in place. An actor whose own walk stays in place, such as a ghost, is left out |

A check that places an actor itself calls `MovementAudit.Stage`.

## Writing a scenario

Add a `*Checks.cs`, register it in `Scenarios.All`, and add its row above. A `Session` is one game; `Bot` sends
client messages (`Use`, `MoveTo`, or `Client.Send(any GameMessage)`) and exposes the server-side
`Player`. Assert on server state or on decoded messages in `Bot.Client.Inbox`; use `Expect` so failures
print a reason.
