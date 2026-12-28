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

From the repository root, `tools/check.sh ci` runs the `login` scenario with a temporary PostgreSQL container. Running `login` alone skips game initialization and accepts an omitted `--game`. Use `tools/check.sh play /path/to/DiabloIII` for the gameplay suite with a fresh database.

```bash
dotnet publish src/DiIiS-NA -c Release -o /tmp/publish
dotnet run --project tests/HeadlessPlay -c Release -- \
  --publish /tmp/publish --game /path/to/DiabloIII [--fresh] [--bots 2] [--act 0] [--class Barbarian] [--female] smoke party rejoin
```

Exit code 0 means every scenario passed. The server log goes to `<publish>/logs/headless.log`; `-v` also
echoes it. `HEADLESS_FIRST_CHANCE=1` prints every
first-chance exception thrown in server code, which finds exceptions swallowed by background tasks.

See [campaign regression checks](../../docs/campaign-audit.md) for the all-act gate,
`--campaign-trace`, per-hero checks and native client recordings.

## Scenarios

| Name | Bots | Checks |
| --- | --- | --- |
| `escorts` | 2 | Exercise NPC replacement, lost targets, catch-up and dismissal in each act, comparing the pilot with both clients |
| `escortstory` | 1 | Who follows the hero at which step: hiding an NPC's variants leaves its escort alone in every act; Leah and Adria in Act II, Lorath and Myriam in Act V join once, stay in sight and leave on time; Leah's words in the sewers wait until the hero is near her; Myriam waits at Nobles' Rest with a talk to click |
| `actchange` | 1 | Going from each act into the next: the NPCs of the arrival world offer what they do in a new game of that act, and the client is told its first quest begins |
| `adria` | 2 | Verify the two Act III armory quest ranges reveal the right Adria to both clients |
| `smoke` | 1 | Join over TCP, enter the world, receive ticks and actors, hero has HP |
| `waypoints` | 1 | Every waypoint of the act through `TryWaypointMessage` lands in the waypoint's world and level area |
| `party` | `--bots` (≥2) | Everyone is told about everyone; monster HP scales with party size and keeps injuries; leaving is clean |
| `rejoin` | 2 | Leave and rejoin the same game 8 times; the host receives a fresh message with the returning hero’s name and slot each time, and the returning player's index stays in 0-3 |
| `logout` | 1 | The client's own Leave Game flow twice on one connection: LogoutContextMessage gets the countdown, LogoutComplete gets the QuitGameMessage, and a retried pair is answered even after the player and the game session are gone (#115) |
| `full` | 5 | Four players take slots 0-3; a fifth connection is refused and its battle.net session gets matchmaking result 31003 (game full); matchmaking stops offering the game until a slot frees up |
| `combat` | 1 | A nearby monster hurts the hero and the hero's primary attack hurts it |
| `probe` | 0 | Connections that open and close without joining are dropped without an error in the server log |
| `reveal` | 1 | An actor missing from a player's revealed objects is named in a warning instead of throwing |
| `revealstress` | 4 | Concurrent teleports, moves and broadcasts finish without missing reveals, duplicate dynamic IDs or game-logic exceptions |
| `movestress` | 0 | The world's position index alone, with four threads moving the same objects while others spawn, remove and query: nothing throws, no query misses an object or returns it twice, and afterwards every object is indexed where it stands (#190; `revealstress` hits this race only once in dozens of runs) |
| `questresume` | 1 | Resume from the final Fallen Star save and decode the first Rescue Cain checkpoint, then verify Karyna waits for a click with her icon and map marker |
| `questopenings` | 1 | Resume thirteen campaign quests in Acts I, II, III and V and verify their unassigned steps hold through the opening dialogue |
| `questdialogue` | 1 | Approach Imperius without a click, then click the Stranger and Adria and verify the conversations through the following quest opening |
| `act1` | Solo, then 2 (or solo with `--bots 1`) | Play The Fallen Star and Rescue Cain, ending at the start of A Shattered Crown; test Crown separately from its checkpoints |
| `act1cain` | 2 (then 1 for resumes) | Rescue Cain story checks (#220): Leah opens the Old Ruins gate, follows into Adria's cellar and fights Daltyn and the Risen before walking to the book; Leoric's Passage collapse, visible Leoric, single Cain, bookshelf exit, Garden Cain walk to the waypoint, and one Leah and one Cain in New Tristram; skipping or leaving the ledge scene ends it cleanly, and quest resumes restore Leah, Daltyn and town NPCs |
| `barklength` | 2 | A line with its own text for women lasts its full time for a heroine: Malachi's bubble in *A Shattered Crown*, then every timed line of the game data (#362) |
| `gestures` | 1 | NPCs move their hands while they talk (#366): the animation a line names, on top of their talk idle until their turn ends; no gesture while they walk. Heroes of every class and gender do so on their own lines (#392), for one pass and with a reason that leaves them free to move |
| `act1conv` | 2 | What the people of New Tristram say (#216): each NPC has its own marker's conversations; they call out once to each hero who comes near; a click plays a line or opens a menu that holds only titled topics, new or heard for that hero; quest and other icons per hero; no campaign conversations in Adventure Mode |
| `jointemplar` | 1 and 2 | Reign of the Black King (#286): killing Jondar completes step 42 and opens Join the Templar (56) before conversation 104676 plays; the exit bone wall stands until 104676 ends, which advances to 44, breaks the wall, removes the quest follower, unlocks waypoint 3 and the Templar (solo swap / party no-swap), and saves resumed at 72061/56 or 72061/44 complete cleanly |
| `wortham` | 1 | The Doom in Wortham (#292): step 16 counts only its 3 spawned Dark Berserkers on objective index 1 (0/3 → 3/3) while ignoring ambient `_townattack_berserker` kills; step 63 shows *Talk to the Priest* without auto-starting conversation 120372, the Priest offers 120372 with a quest icon, talking through it advances to step 65 and clears the offer, and saves resumed at 73236/63 or 73236/16 restore the offer and spawns |
| `angel` | 1 | The Imprisoned Angel (#294): step 17 spawns 6 distinct `_ghost_jail_prisoner` actors with minimap quest markers, frees each once from 1/6 to 6/6 while clearing its marker and ignoring re-clicks or untracked prisoners, advances to *Kill the Warden* (19) only on the 6th, works when resumed at 72801/17, and spawns no stray prisoners when resumed at 72801/19 |
| `spiderqueen` | 1 | Trailing the Coven (#293): entering Caverns of Araneae sends `QuestCounterMessage` (checked) for step 8 before advancing to 17; entering the Chamber of Queen Araneae opens Talk to the woman trapped in the web (31) with Queen Araneae hidden and inactive (no boss bar); approaching `_a2dun_spider_queen_web_door` plays conversation 191494 (`WebGuyIntro`) and its end advances to 19, waking a single Queen Araneae in the arena whose death advances to 21 and enables the Pool of Venom; saves resumed at 72546/31 and 72546/19 complete cleanly |
| `walkpull` | 1 | On the walk from Old Tristram's gate to Adria's cellar, champions cast Vortex at the hero four times; the bot plans its route again after each pull and still arrives (#159) |
| `inventory` | 1 | A new hero's backpack and equipment are kept, and still known to the client, after a waypoint into another world and back, with the same item IDs and counts (#36) |
| `affixes` | 1 | Legendaries with a fixed weapon or elemental damage affix roll no further random damage affix (#23) |
| `eliteaffixes` | 1 | Elite affixes follow the 2.8.0 table: 1-4 random affixes by monster level (not difficulty) plus the elite's marker, at most one defensive and one crowd-control affix, champion-only and rare-only affixes kept apart, and a rare's minions carry only the inheritable ones; for each of the 28 affixes (plus Extra Health and Vampiric) an elite spawned with it tells the client its affix list (RareMonsterNamesMessage) and shows the affix's effect on the hero or itself (cast hazard and damage, root, fear, pull, knockback, shield, reflect (and the reflected amount: 0.6 x the elite's minimum damage, whatever the hit), clones, sibling enrage, shared damage...) without a server error, and the client is never sent a path message with a DPath it cannot play (DPath 0 stops the 2.8 client); Orbiter orbs keep circling their focal point at radius 7 and the client gets the legs of the circle; a hero killed by a rare gets its name GBIDs and level in the VictimMessage. Tick actions and world updates during combat must take under 100 ms, excluding waits for the test's setup lock. One encounter at 100–199 ms gets a single replay for timing. Gameplay and server errors count on both attempts. |
| `affixload` | 1 | Affix effects stay bounded in trout_town (#204): 60 Electrified, Molten and Missile Dampening elites far from the hero leave no effects after 15 s; an effect and a projectile out of everyone's range still time out, once; a pack's effects end when the hero leaves and when the pack dies, stop growing while it fights, and updates stay under 100 ms |
| `minimap` | 1 | Every Act IV vendor scene revealed through the waypoints is visible on the minimap (#23) |
| `scenelight` | 1 | The client gets no second copy of the lamps and other scenery it builds from the scene markers itself. Every scene of the Act I and Act II overworlds is sent to the client with its own area's weather (New Tristram, Weeping Hollow, Desolate Sands ...), or its world's when it has none, and most scenes of an area with its own music and ambient sound (#219) |
| `gateguards` | 1 | New Tristram's gate guards (#334): they carry a bow, draw it, shoot from bow height only at monsters (also one past 30 units), stop when none is left, and nothing shoots from the towers after 87700 step 27 |
| `questrewards` | 1 | Campaign steps pay what the data says, with one Quest Complete box: first and repeated amounts, an item in the backpack, a quest that ends without one, and every rewarded step of the five acts is one the scripts play (#366); Act V steps typed as a recipe pay nothing, first or repeated (#390) |
| `eventrewards` | 1 | Events, bounties and Nephalem Rifts pay the tiers of the data once: 30 events, a cursed chest played through its waves and last pack, the farmer's thanks, two bounties and a rift turn-in; a repeated event pays its replay tier, and the first one again after a campaign reset (#390) |
| `follower` | 1 | The Templar, Scoundrel and Enchantress, set up as Hireling.OnHire does, attack a monster next to their idle player (#26). Leah is sent with her bow, alone and following, shoots at once and never through walls (#307) |
| `escortcatchup` | 1 | Every companion the campaign gives the hero keeps up (#400): Lorath in one of Act V's levels and all twelve on Act I's roads, behind a hero who runs 400 units faster than they can, are never out of sight nor lost, end beside the hero on walkable floor, and run to a near corner when the hero is far beyond it; the detectors find no jump |
| `itemcmd` | 2 | `!item` legendaries for level-70 heroes are level 70 and carry only the hero's class main stat (#28, #30) ; artisans train to level 12 for their recipes' cost, crafted items up to level 35 can be worn at 35, picked-up materials go to the currency tab with their whole stack, and gems stack (#35); quality rolls give magic or better items and blood shards on every Torment level (#18) |
| `necro` | 1 | A Necromancer commanding the golem with each rune starts the Command Golem cooldown from the power data (45 s) (#35) |
| `rifts` | 1 | A Nephalem rift opens from the obelisk and leads into a populated rift world; every rift tileset, generated eight times, has monsters and an entry start point, and a crypt layout without start point 172 can still be entered (#19, #20) |
| `pilotreach` | 1 | `/debug/pilot?reach=1` on every rift tileset: monsters ordered by walking distance over the navmesh (`pd`), none shorter than the straight line, a route to the nearest and a bot walking to it; a monster placed off the navmesh is reported unreachable (`pd: null`, listed last). Every tile of the layout with walkable ground is reached by a walk from the start (#189: hexmaze edges grew cut-off branches). `PILOTREACH_MAPS=hexmaze` limits the tilesets, `PILOTREACH_DIAG=1` lists the unreachable monsters |
| `afk` | 1-2 | The AFK kick with `AfkTimeoutSeconds = 4`: an idle player is removed; outside a rift an idle party member is removed while the other plays; with an open Nephalem Rift the idle member stays while the other plays, and both go once nobody does; `AfkTimeoutSeconds = 0` turns the kick off |
| `lastmode` | 1 | A hero entering an Adventure game gets last played mode 1 in its ToonSettings, a campaign game 0, in memory and in the database: the client resumes a hero in that mode, and a new hero with none came back in Campaign Act V after a restart; an adventure game keeps the hero's campaign quest, and a hero saved at the open-world quest is offered The Fallen Star |
| `killscope` | 1 | Wrong-world Mira and mummy kills, Haedrig dismissal outside the cellar, and campaign versus Adventure Mode unique pools |
| `act3mechanics` | 1 | Act III steps against retail: Azmodan's visions show, speak and fade (93697/18 waits for his words, none in Adventure Mode), the returns to Bastion's Keep end on entering it, Lavail talks in town only and on a click, one Siegebreaker at 101750/10 and none at /17, second objectives tick their own row (Acts II and III), the dome guards the first Sin Heart until the Daughters are dead, the Bridge of Korsikk ends 101756/9, and the betrayal's lines come from its cast |
| `act3story` | 1 | Act III's scenes and events: Haile's lift ambush, the three catapult events (one at a time, each raises its catapult at the end, walking away resets it), Tyrael follows until Siegebreaker is dead, the demonic gate breaks before Siegebreaker comes, Cydaea leaves her first fight at half health, her taunts and the second dome, Azmodan speaks before the fight (not in Adventure Mode), and his soul is bound on a click |
| `retailcallouts` | 1 | The 14 retail `PlayerCallout`s of Acts I to III, and 144295, are each said at their place or event, once |
| `act1lines` | 1 | Act I's story lines on the way: each is said at its step and condition, not before |
| `act2lines` | 1 | The same for Act II |
| `act3lines` | 1 | The same for Act III |
| `sideevents` | 1 | Side events of Acts I and II: Jar of Souls, A Stranger in Need (also deserted and started over), Guardian Spirits, Lugo and the small scenes, with their rewards |
| `sideevents3` | 1 | Side events of Act III: Cursed Glacier with its bonus chests, Forged in Battle and the Submissive Prisoner |
| `northgate` | 1 | Down the north-gate ladder into the Weeping Hollow and back up the far ladder, whose adventure-hub destination is redirected in the campaign (#14) |
| `monsterz` | 1 | Run by `full`: in every waypoint world of the act, no two monsters stand at the same spot at different heights, and monsters off the navmesh height are listed (#38) |
| `sidedungeons` | 1 | Side dungeons without layout data are built from their tileset or their own scene: the Act V bog caves, the Portal Roulette worlds and the Act II cellars generate, the hero stands in them, and the way out of a bog cave lands beside the portal taken in (#99) |
| `gardens` | 1 | Adventure Mode's Gardens of Hope 2nd and 3rd tiers, which have no layout data, are built from their scenes' grid in several games: each in its own level area, their waypoints land there, and the portals chain 1st floor, 2nd tier, 3rd tier and Crystal Arch both ways; the campaign floors are unchanged (#161) |
| `scriptdoors` | 1 | Doors the client can't click that nothing opens are shown open (#188): each is spawned beside the hero from its own marker in the game data, told to the client with no collision and the open animation, and opening it again plays nothing; clickable doors, quest gates and markers that don't start open stay shut |
| `ambientdeaths` | 1 | Every proximity gizmo of the game data (crows, falling rocks, collapsing walls and floors), spawned beside the hero: those without a dead pose are gone once their animation ends, the others stay as wreckage, also for a hero who comes back (#367). Each goes off at the distance its marker or its type gives, not before, and those with a cooldown go off again after it. The dying guard of Cathedral Level 1 crawls, collapses once his line is over, then drops gold once, and is dead for a hero who comes back (#363) |
| `traps` | 1 | Every trap of the game data (punji gates, falling logs, demon and ordnance mines, Pandemonium's asteroids, ambush piles) goes off on the hero who walks up to it: the hero is hurt when the animation strikes, monsters lose a share of their health, nobody outside the radius or on the other side of a punji gate is touched, and the piles bring out their monsters. The Cathedral's chandelier and wall hurt and stun monsters, and what a trap kills gives experience and loot (#388) |
| `townlists` | 1 | Every callout list a marker names has lines; in each act's town the vendors call out their goods once each, greet a click and open the shop, the Act I miner is silent before the zombie attack, and the freed Iron Wolves say their lines (#399) |
| `tyraeltopics` | 1 | Tyrael's topics by the ram in Pandemonium and in the four Adventure Mode hubs, each after the one that leads to it; handing in bounties opens no menu; the hubs' vendors as in `townlists` (#399) |
| `banter` | 1 | The camp fire of each act's town and the Adventure Mode hubs (#389): the followers, or Tyrael and Lorath, talk as the hero comes within the reach of the marker or of its type, not before, with everyone the talk needs there, a different talk on each visit, and a story's next part only after the one before |
| `followerlines` | 1 | The hired follower's lines (#398): every talk of the game data with a line for the Templar, the Scoundrel or the Enchantress is played with each of them hired, then with nobody. The hired one speaks wherever the data has a line for them that isn't one of several picked at random; no other follower does. Then one callout of the map in each act and in Adventure Mode, as the hero walks into its trigger |
| `detectors` | 1 | The playthrough detectors run inside a game: an NPC beside the hero raises nothing while it is revealed, and once the client is made to lose it, `never-revealed` is reported and published in the event trace (see [Playthrough detectors](#playthrough-detectors)) |
| `assets` | 0 | Development: lists game-data assets (`ASSET_GROUP`, default `Scene`; `ASSET_MATCH` regex). Worlds also show their scene list and DRLG tiles; `ITEMTYPES=1` lists item types with their body slots; `POWERS=<regex>` lists the matching powers' script formulas with their source text, value and opcodes; `ITEMSETS=1` lists the item sets with their pieces; `ASSET_FULL=1` prints every field of the matching assets |
| `login` | 0 | The REST login endpoint accepts an address in any case (#39) and answers a login post without a body, or with a truncated one, with 400 (#25); account lookups on a missing, null, duplicate or legacy mixed-case address never throw, a login shared by two accounts is refused, and a battle.net call with an unknown method, a stale ticket or a throwing handler is dropped without escaping the channel handler |
| `depot` | 0 | Every content handle the server gives out (achievements, rich presence, profanity filter) carries a `proto_url` that, expanded as the 2.8.0 client does, is a URL on the REST listener answering the file whose sha256 is the handle hash; the server loads the same achievements table (#104) |
| `bountyach` | 1 | Five bounties completed in Adventure Mode: each advances every bounty-count achievement by one and the bounty criteria 3367569 by one, only the 5-bounty achievements are earned, and the counts are the same after reloading from the database (#23) |
| `achievementcmd` | 1 | `!achievement` (#354): refused below GM; Instant Karma by name unlocks the regular one for a non-seasonal hero, not the seasonal one of the same name, and tells the client (452) so its Achievements panel follows; part of a name or a name two achievements share only lists them; a number unlocks that one; a later tier brings the earlier ones; `all` unlocks the 939 of regular play at once and pays their platinum once; all still unlocked after reloading from the database |
| `commandlist` | 1 | `!commands` lists what each user level may use, and nothing above it, from User to Owner (#356) |
| `animations` | 1 | A one-shot scripted animation is sent with its length, a looping one without end, and a scripted idle as its anim set tag, also to a hero who comes back (#368) |
| `skeletonking` | 1 | Adventure Mode crypt: the throne room gate is open, one throne shows, and a double use raises one Skeleton King |
| `bosspowers` | 1 | Siegebreaker, Cydaea (campaign and rift), Azmodan, Urzael, Adria and Malthael: each has its own powers, goes from one to the next on a hero, lands every one of them (Urzael's burning beams on their own, in 24 casts), throws nothing, and leaves no projectile, pool or spiderling behind when it dies; Adventure Mode's Siegebreaker and Azmodan have the same powers |
| `diablomechanics` | 2 | The Shadow of Diablo summons a hostile, visible, damageable Shadow Clone of each hero (Necromancer, Barbarian; the table covers all 14); killing one keeps the phase running, and none is left after the Shadow's death, a wipe or a hero's departure. One bone prison cast, in the Arch, its last phase and Adventure Mode: 6 to 8 separate prisons that warn first, miss a hero who moves clear, root one who stays, and leave other roots alone |
| `vendor` | 1 | Selling pays 4% of a magic item's value and buying it back costs the same; the repair slot and Repair All charge the client's repair price, (1 - durability) x value x 2% below item level 50 |
| `bossvote` | 2 | Boss vote: the player at the portal is asked to start the fight (298), the other to join it (295); when one player declines, starter (299) or not, the one who accepted is asked to continue without them, and Continue takes only that player in; a vote everyone declines is cancelled for both |
| `belialportal` | 1 | End of the Road: the uprising's boss portal names Belial's room as its level area, is offered on click and completes the step on accept |
| `belialsoul` | 1 | End of the Road: taking Belial's soul advances the quest, whose next step removes the soul; the rest of the click still runs |
| `partyvotes` | 4 | Party votes (#182). Greater Rift: invitation, decline, continue, cancel, accept with Empower, a late keystone at the portal or by teleport, and the leader closing the obelisk; each player who enters pays. Vote kick: try, reason, yes / no / no answer, cooldown, and the leader's Kick from Party. Party guide: promotion and the guide leaving |
| `challengerift` | 1 | Challenge Rifts (#186): the mode's game puts the player on the week's hidden hero (gear, skills, passives, Paragon) in the Challenge Hub; the obelisk or the dialog's accept (467) opens the same seeded floor every attempt; clock, guardian, victory screen against the time to beat, way back, the cache mailed once a week, handed to the real hero's backpack in its next game, and opened; the game is created at act 3000, as the real client does; the real hero and its achievements are untouched; every week's build joins and enters its floor; 467 outside the mode is ignored |
| `uiactions` | 1 | Client buttons that had no or a wrong handler (`docs/client-message-coverage.md`): a potion dragged onto the potion button (119) is saved and shown on it, one it doesn't carry is refused; dragging skill 0 onto button 1 (542) swaps them and saves both; a paragon tab's Reset (461) refunds only that tab; cancelling a looping cast (89) stops it before its result; wings, pennant, pet and portrait frame (518) are worn, saved, shown in the visual inventory and the battle.net appearance, and taken off one slot at a time (519); joining sends the owned cosmetics (511, the in-game Collection was empty), the pet is an actor following the hero at a visible size, and the pet and frame attributes go out as ints |
| `openworld` | 1 and 3 | Adventure Mode requests (#187): Orek's menu closes a Greater Rift (332) only while one is open, Enter Boss Room (486) brings the guardian once the bar is full and later leads to it, and the Game Reset window (488/489, for a party 490/491 with a countdown) puts everyone in town in rebuilt worlds with new bounties |
| `altar` | 1 | Altar of Rites (#187): a click opens its window (558), all 26 seals are bought (556, answered by 557) for exactly their price and refused out of turn, from afar or with anything missing, their bonuses apply once, they are kept in the next game, and a hardcore hero has its own |
| `resistances` | 1 | The elemental resistances the client is told equal the server's and include Intelligence and all-resistance (#203): on joining a game, after taking a helm off and putting it on again, and under an all-resistance buff |
| `npcsolo` | 3 | NPC menu, solo and portrait messages (#184): an NPC's portrait talks (164) and opens a vendor's shop (165) only while the hero is near, the menu's act travel (404) restarts the campaign at that act for a lone hero or the guide and is ignored in Adventure Mode, End Game (403) tells the hero to leave, the vanity pet summon (478) brings the worn pet back and ignores any other actor, solo soft pause (473) stops the game tick and is confirmed, a party never pauses, Dismiss helper (109) sends a hireling away, and an item dropped on a portrait (118) asks that hero to trade. |
| `armory` | 1 | The armory's ten tabs are sent on join; Save (531) stores the worn items, skills and passives and answers with the loadout (537); Rename (535) and the tab icon (534) are saved; after another weapon and a skill swap, Equip (530) puts the saved weapon and skill back and lists the weapon taken off (541); Clear (532) empties the loadout, keeps its icon and tells the client (539); an empty loadout equips nothing |
| `bgsheroes` | 0 | Battle.net side, called on the production services (GameUtilities through v2 ProcessTask as the 2.8.0 client does): create a hero of every class incl. Necromancer, hardcore and seasonal, each with its own starter items; select, rename, delete (the hero leaves the list), restore; archive, list and delete a fallen hardcore hero; rebirth; career and hero profiles; banner, account/hero settings, options and tutorial flags read back; collection; challenge rift, achievements and leaderboards; store, Warden, region transfer and web proxy requests all answered; see `docs/bgs-coverage.md` |
| `bgssocial` | 0 | Battle.net side: connection echo, account and game account state, sessions, presence subscribe/query, friend invite/accept/note/list/remove, whispers to an online, unknown (status 4), logged-out (316802, the client's "player offline" text) and blocking (403) player, recent players add/clear, block/unblock/session block, player reports saved |
| `bgsparty` | 0 | Battle.net side: party channel create/list/info, one of two members leaving keeps the party for the other, Game Settings in the party (a chosen campaign quest and Adventure Mode are kept), invite and accept, ask-to-invite reaches the leader, join, party chat, promote, kick, dissolve; JoinGame on a missing game answers 31001; matchmaking stats |
| `bgsguilds` | 0 | Battle.net side: clan create/search/summaries/details, invite and accept, roster, MOTD, description, news post/edit/delete, ranks, notes, search settings, leader transfer, leave, disband and re-create; community create, privacy, join request, chat enter/leave, kick |
| `genstall` | 1 | New levels are generated off the game loop: opening a rift on four tilesets and taking its town portal, map waypoints into eight unvisited worlds and the first portal from each into an unvisited level; the game loop never stalls over 100 ms during a trip (worst gap between updates, watched from outside) |
| `endgameactors` | 1 | No Adventure Mode actor in the campaign (#365): in every world each act's waypoints and portals lead to, nothing stands from a marker set labelled "(Set Dungeons)", "(Adventure Mode)", "(Open World)" and the like, nor a Set Dungeon totem or tome placed by server code; the same for every such marker of the game data, whatever the random layout. Adventure Mode still gets all 28 totems and the tome. `ENDGAME` lines list what is found, per act No world outside the uber realms has the actors of the "(UberBoss)" sets, in either mode, and the realms' scenes still get their bosses. An actor a scene has in a story and an Adventure Mode set comes once in each mode. |
| `act2mechanics` | 1, then 2 | Act II steps that ended early or on the wrong thing: both waterfall levers (57335/40), the cultists of both rituals and the hidden footprints (80322/91), Hakan's warning (78266/34), Gavin alive, or dead before he is met, then Shen's talk (57335/60 to 44), Adria's portal after 10 s and where it leads (78264/21), the Archives lobby (57337/35), and Belial's last scene for a party of two (62229) |
| `act2story` | 1 | Act II's story: the Enchantress's ambush and true story (80322/61, 117), Maghda's greeting and last words (74128/26), Kulle's ghost with his lines, return and betrayal and the soulstone scene (57335/34 to 57337/33), the evacuation of Caldeum by rescue and by timeout (121792/21, takes the event's three minutes), Kamyr's barrier, the palace gate and Belial's soul (57339/12, 13) |
| `hiddenmarkers` | 1 | Markers tagged 526337 wait for the story: one Adria in her prison (78264/2), nobody but Kulle in the Soulstone Chamber, where no actor ends 57337/33 while Adria in the Hidden Camp does, no allies in Belial's room, no demons in Bastion's Keep before 93697/20 or after it, one Lorath and one Tyrael and no early Myriam in Westmarch, and Tyrael in Malthael's arena only at 273408/21, where his talk ends the campaign. The same rooms in Adventure Mode |
| `eventmarkers` | 1 | Event actors stay in their event (#391): the marker sets of events with worlds of their own ("(DateDungeon)", "(ScoundrelEvent)", "(LootRun)" and the like) load there and in no other world, whatever the random layout, and no "(NoCellar)" door stands on an open cellar. Cursed chests, bounty events, cellars and the Blood Marsh's exits still load. Then the same in every world each act's waypoints and portals lead to, in both modes. `EVENT` lines list what is found |
| `setdungeonmaps` | 0 | Set Dungeons (#185), all 28: the floor plan builds, every monster and elite has a place one can walk to from the entrance, the quests, achievements and season criteria behind it exist, and the totems in Tristram and Caldeum's outskirts can be walked to |
| `setdungeon` | 1 | A totem turns away a hero without the set and offers the dungeon (468) to one who wears it; Accept (469) opens it. Kills, both objectives, the basic tier, mastery, results (527), achievements, the time limit, a lost set piece, fatal damage, the way out and a second visit |
| `setdungeonparty` | 3 | The invitation (310) and its answers (313, 312), continue without the one who declined (314) or cancel (315), no answer, a player who leaves during the vote, kills shared and the owner leaving |
| `setdungeongoals` | 7 | Both objectives of every dungeon (the one of `setdungeon` apart), with that set's skills on its own monsters. `SETDUNGEON=<part of a key>` picks the dungeons |
| `presence` | 1 | A hero joining an Adventure game is told its own level area in a type-1 trickle after the act transition, so the client's rich presence leaves "In Menus" without the hero moving (#107, #169) |
| `campaignreset` | 1 | Battle.net's campaign reset (GameUtilities v2) restarts only the caller's own hero at The Fallen Star in Campaign mode, clears its quest history and keeps its siblings and other accounts' heroes |
| `hardcore` | 1 | A hardcore hero that dies is saved dead with its time of death, listed among the fallen heroes and kept out of play; a softcore hero's death changes nothing |
| `act1mechanics` | 1 | What six stretches of Act I wait for and in which order: a beacon per objective, Ezek with his brothers and the cult's ambush, the Old Mill up to Lyndon's hire prompt, Leah in Wortham, the Templar's rescue and armor, and Mira's cellar |
| `act5mechanics` | 1, then 4 | Act V against retail: the bog's guidestones, dead ends and right passage (257120/73 to 110, also resumed at each sigil's step), when the three cutscenes play, the ending's quit reason, no leftover Malthael, Adria or Urzael, each class's spirit on both Fortress levels with its topics and without watch findings, Myriam's lines, and Lorath's at 257120/67 |
| `act5story` | 1 | Act V's scenes against retail: both guarded siege runes on every map, one kill and one rune at a time, Tyrael, Mordrath and the hooks on the Battering Ram, Kasadya, the general, Drygha, Lamiel and Imperius, the entrances of Urzael, Adria and Malthael (a lethal hit does nothing before they end), Malthael's soulstone phase, and none of it for the bosses in Adventure Mode |
| `act5events` | 1 | Act V's side events against retail, each from its first step to one reward: the seven houses of Westmarch and their doors, Walk in the Park, Research Problems, The Lost Treasure, The Hive and The War that Time Forgot, with the hero's lines 344958 and 344976 in Noble Deaths; story lines of Lorath, Tyrael, the Soulstone and the hero; the health of bosses on Hard from the data, unchanged by a refresh; and the pilot's `gear` with a full bag, which keeps the quest item |
| `act1handoff` | 2 | The end of Rescue Cain in a party: both heroes are handed the next quest (A Shattered Crown) exactly once |
| `oldruins` | 1 | The Fallen Star's hunt: Wretched Mothers never crowd a scene and stop being quest targets after three kills, a resumed game marks the Wretched Queen, and the hero remarks on Old Tristram |
| `rumford` | 1 | A game loaded at The Legacy of Cain: Captain Rumford stays at his place in town and offers only his two gossip topics (#299) |
| `townportal` | 1 | Town Portal cast twice in a row: the return portal still leads to the spot it was cast from, in the campaign's shared world and from an adventure zone, and the hero stays there |
| `waypointunlocks` | 1 | A new hero's New Tristram waypoint stays dark, even when stepped on, until the Wretched Queen dies; heroes resumed before and after that see the same; and stepping through all five acts opens every campaign waypoint at retail's quest step (#364) |
| `legacyofcain` | 1 | The Legacy of Cain: Leah joins where she stands and goes around walls; the New Tristram waypoint is lit and marked, the closed gate and the Cathedral entrance are marked, and Leah answers at the cellar ladder (#307, #275); the hut's two objectives end apart and its wall stands until the hero leaves the cellar (#366) |
| `advwaypoints` | 1 | Every Adventure Mode map waypoint of the five acts (TeleportToWaypoint, 477) lands in its world |
| `portaldest` | 1 | The Old Ruins portal lands in the Stranger's room of ten generated Cathedrals; the Blood Marsh catacomb entrances each have a portal back that lands in the marsh |
| `act4rifts` | 1 | Act IV beats: a Corrupt Growth's death reveals each Hell Rift and ends its search step, Auriel speaks and opens the way out once the Oculus is dead, leaving for Bastion's Keep counts, nothing points back at the first rift, the lines of Iskatu's, Imperius' and Izual's scenes play from speakers in sight, each act's farewell (and nothing else) leads to the next act, and none of the story plays in Adventure Mode |
| `itherael` | 1 | Restoration of Hope: Itherael appears in the arena where The Thousand Monster died, in a world generated before his step, and reaching him advances the quest |
| `questdots` | 1 | Monsters an objective or waved event wants dead get the client's red minimap dot (#223): a Corpse Pile of Souls of the Dead, Kasadya and every monster of a waved invasion are quest targets on the client's minimap list |
| `questmarkers` | 1 | Map markers follow the quest: the Ancient Waterway entrance in Dahlgur Oasis, then both Flow Control levers inside |
| `westmgate` | 1 | Westmarch gates on rift floors start open (shown open, no collision); Gideon's Court's quest gate starts open in Adventure Mode and shut at the start of the Act V campaign (its quest range, #252) |
| `riftfloors` | 1 | Rift floors on several tilesets: the way to the second floor exists and is shown, no campaign voice-over monsters, the second floor completes only with its last monster, no server errors |
| `riftparty` | 2 | A Nephalem Rift in a party: a member's kills fill the progress and the guardian spawns beside that member while the leader is in town |
| `greaterrift` | 1 | Greater Rift refusals (no keystone, under level 70, a locked tier, an Empowered rift without the gold), each told in chat with the rift canceled; the tier table; the guardian at full progress |
| `urshi` | 1 | Urshi's legendary gem upgrades: the success odds by level gap, rank and upgrade counts, and refused attempts past the allowance |
| `difficulties` | 1 | Torment VI before level 70 and Torment XVI at 70; each difficulty's monster health and damage, item level and drop flags |
| `kadala70` | 1 | Kadala for a geared level 70 Necromancer: 17 slots including the phylactery, gambles pay blood shards and give level 70 items of magic quality or better |
| `paragon` | 1 | GM-only commands are refused to users; `!levelup` to 70, the first Paragon levels and large experience awards are saved and shared with the account's other heroes |
| `crafting` | 1 | Salvaging a magic item gives crafting materials, deletes its row, and the item does not come back after a trip to another world and back; Kadala's blood-shard gambles |
| `barbarian` | 1 | Attack speed buffs (Frenzy's bonus, a percent buff) survive a gear refresh and end cleanly; casting Revenge on a free cast without a target uses the free cast up |
| `autoplay` | `--autoplay-bots` (1) | Diagnostic, not in the gate: play the campaign from the quest data until `--autoplay-until <quest>`; see below |

For Act I diagnostics, set `HEADLESS_FIRST_CHANCE=1` and pass `--act1-report <file>` to save
the checkpoint table. `--act1-step 66` starts at the gate-defense checkpoint, `--act1-step 42`
starts at the Tristram Inn entrance, and `--act1-step 75` starts at the inn fight. Steps `46` and `50`
start at Leah's follow-up and the return to Rumford, respectively. Steps `60`, `27`, and `55` start at
the Wretched Mother, Wretched Queen, and Old Tristram waypoint objectives. Pass
`--act1-quest 72095 --act1-step 7` to start directly at Rescue Cain. Steps `28` and `32` start at
the Old Tristram exit and the return to Leah, respectively. For A Shattered Crown (`--act1-quest 72221`),
steps `41`, `43`, `35`, and `25` start at Haedrig, the cellar entrance, the north gate, and the
cemetery approach, respectively. The cemetery checkpoint uses the in-world ladder into
the Weeping Hollow. It checks a decoded position sync and the destination level area
before walking to the cemetery gate and expecting step `37` (#66).
Step `37` starts at the Defiled Crypt objective and checks the story portal, both crypt
transitions, the interaction with Leoric's crown holder (#67), the Chancellor fight,
the crown pickup (#68), and the town portal back to Haedrig. Use step `41` or `43` to
include the cellar conversation that unlocks the artisan before the turn-in. Direct starts
at `37` or `54` can reach the turn-in without that unlock (#69); they do not replace the
continuous Crown run.
`--act1-quest 72061 --act1-step 30` tests the New Tristram waypoint trip to the
Cathedral Garden and checks that each bot decodes step `28`. It continues through the Hall of
Leoric and the next two Cathedral levels, frees the templar, opens his stash, kills Jondar
(step `56`), hears his conversation and ends at step `44`.
Give each run a separate `--log` file outside the live publish directory.

Bots use separate accounts (`bot0@`, `bot1@`, ...) and heroes (`Bot0Barbarian`, `Bot1Wizard`, ...).
Their levels and gear persist in the harness database. For a clean Act I comparison, use
`--act1-fresh-heroes`; each bot count starts with its own level-one heroes on new test accounts.
This does not reset the harness database or affect the other scenarios.

## Autoplay

### Solo run of one act, with compact output

From the repository root, use a new results directory, an unused game port and
a dedicated test database. The database is retained after the run.

```sh
tests/HeadlessPlay/solo-act.sh 2 /tmp/solo-act2 --game ../game --port 21925
```

Without `--publish` it starts its own disposable PostgreSQL 17 container (removed on exit) and writes the
configuration into the results directory; pass `--publish DIR` (and `--db NAME`) to use an existing setup.

The first argument is the act (1-5). A single assisted hero starts the act's first quest (level 1, 20, 35, 45
or 60, geared from Act II on) and plays up to the next act's first quest; Act V plays to the campaign's end.
Assistance grants invulnerability and boosted damage. The runner keeps detailed logs and a per-hero trace on
disk. Follow `report.md` for one line per transition and its `FINDING` lines. Check `audit.log` for missing
story coverage or suspicious NPC behavior (the story beats are only required for Act I). A stalled run, missing
handoff or audit failure returns a nonzero exit; findings alone do not. `solo-act1.sh` is `solo-act.sh 1`.

The optional `--autoplay-fast` switch used by this runner combines up to four
straight walkable cells into one movement request. Turns, approaches, steep terrain
and travel with followers keep the smaller steps. Use ordinary autoplay for
movement timing comparisons and for reproducing proximity-trigger failures.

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

A known and explained case goes in `PlaythroughRules.Allowed`, with its reason. Every rule has a bad and a clean
case in `tests/CombatRegression/PlaythroughRuleChecks.cs`. Not detected: what only the client draws (a menu that
opens wrongly, a waypoint the client leaves unlit although the server sent it as active).

## Writing a scenario

Add a method to `Scenarios.cs` and register it in `Scenarios.All`. A `Session` is one game; `Bot` sends
client messages (`Use`, `MoveTo`, or `Client.Send(any GameMessage)`) and exposes the server-side
`Player`. Assert on server state or on decoded messages in `Bot.Client.Inbox`; use `Expect` so failures
print a reason.
