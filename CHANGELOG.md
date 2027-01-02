# Blizzless Extended Patch Notes

**Blizzless Extended** is a fork of [Blizzless DiIiS](https://github.com/blizzless/blizzless-diiis), the open-source Diablo III server, which targets the 2.7.4.84161 client. These notes list everything that has changed since upstream. All credit for the original server goes to the DiIiS developers.

The work comes in these versions:

- **[Patch 2.7.1](#patch-271)**: the cinematics at the end of Acts I to IV play again, the blue asterisks over NPCs stay gone for topics you have heard, and monsters, NPCs and companions walk without jumping or sliding through walls.
- **[Patch 2.7.0](#patch-270)**: ordinary monsters hit as hard as the game's data says instead of up to four times that, blows and arrows only hit what they can reach, and Adventure Mode is off unless you turn it on.
- **[Patch 2.6.1](#patch-261)**: the README's steps for playing with friends let everyone sign in, not only the player on the server's own machine.
- **[Patch 2.6.0](#patch-260)**: monsters, elites, followers and pets fight with the game data's damage and health, the Necromancer's skills do what they say, Primal Ancient items drop, Act I plays closer to the live game, and a faster server: saves and bad connections no longer freeze the game, and it starts quicker on about half the memory.
- **[Patch 2.5.0](#patch-250)**: full-campaign retail parity across Acts I–V: six more bosses fight with their own powers and data health, Diablo's Shadow Clones and Bone Prisons work, Caldeum's evacuation, Kulle's ghost, Stonefort catapults, Azmodan's visions, the Paths of the Drowned puzzle, guarded siege runes, Act V's closing cinematic and credits, 23 side events, hired follower lines, town NPC conversation lists, companion catch-up, Evasive Fire attack-speed pacing, and the area-change inventory crash fix.
- **[Patch 2.4.0](#patch-240)**: Act I fixes from playtests that reach every act: story characters gesture, pose and fade out as on live, Deckard Cain's rescue plays like the live game, waypoints open on the live game's schedule, traps hurt, campfire banter plays, quest, event, bounty and rift rewards follow the live game, and endgame and event objects stay out of the campaign.
- **[Patch 2.3.0](#patch-230)**: a command to unlock achievements, an Achievements panel that keeps up while you play, and a `!commands` list that shows what you can use.
- **[Patch 2.2.3](#patch-223)**: Leah carries her bow, quest rings on the minimap say what they mark, speech bubbles no longer pile up, your hero no longer freezes on entering the Cathedral, New Tristram's gate guards shoot with real bows, healers light you up when they heal you, the monsters you are hunting are red dots on the minimap, and Act I areas get their own number of elite packs.
- **[Patch 2.2.2](#patch-222)**: the ground around lamps stays lit, and each area of Acts I and II has its own light, music and ambient sound again.
- **[Patch 2.2.1](#patch-221)**: Act IV can be played through without reloading, *The Legacy of Cain* plays closer to the live game, companions walk around walls and shoot at what they can hit, and quest markers and waypoints show on the minimap.
- **[Patch 2.2.0](#patch-220)**: Act I fixes from full playthroughs beside retail footage: quest steps and counters in Wortham, the Cathedral and the Cursed Hold, the hunt around Old Tristram, new skills placed on your bar, and Ray of Frost's beam.
- **[Patch 2.1.0](#patch-210)**: Act I plays much closer to the live game: the gate attack, Cain's rescue, Adria's hut, hero and NPC lines, conversation menus and quest markers, plus monsters that no longer pile up.
- **[Patch 2.0.0](#patch-200)**: internal code quality, modernized .NET stack, formal verification (`TlaCs`, TLC, `CsCheck`, live trace replay), concurrent isolated checks, and agent-ready workflows.
- **[Patch 1.8.0](#patch-180)** improves quest follower movement, fixes duplicate Mystic appearances in Westmarch and adds campaign regression checks across all five acts.
- **[Patch 1.7.0](#patch-170)**: New Tristram villagers and Act I NPCs use their own per-marker conversation lists, barks, gossip bubbles and per-hero icons; Leah and Deckard Cain follow Act I's story as on live, with the ledge scene, Leoric's ghost, Adria's cellar and town NPC visibility fixed.
- **[Patch 1.6.1](#patch-161)**: Mystic enchant tooltips show the chosen value, full elemental resistances apply on game join, far Electrified/Molten elites no longer slow down the game, public-game party edge cases and Challenge Hub / Set Dungeon UI polish are fixed, and achievement updates stay thread-safe.
- **[Patch 1.6.0](#patch-160)**: Set Dungeons (all 28), Challenge Rifts, the Altar of Rites, every remaining 2.8.0 client game message answered (party votes, Mystic property choice, Identify All, dyes, stack split drop, NPC menu travel/pause/trade, Dungeon Finder & Open World reset), plus Reflects Damage, script-only doors, hexmaze layouts and movement-index thread safety.
- **[Patch 1.5.2](#patch-152)**: Adventure Mode Gardens of Hope tiers and Greater Rift floor numbers fixed, Westmarch gates open, hardcore deaths and social notes saved, season rebirth clears gear, and friend presence stays accurate.
- **[Patch 1.5.1](#patch-151)**: Greater Rift corpse revives stay available after repeated deaths, plus steadier automated checks.
- **[Patch 1.5.0](#patch-150)**: the level-70 endgame (Greater Rifts, Urshi's odds, Paragon, every Torment level), the armory and appearance tabs, a fuller battle.net side, and no more pauses when a new level loads.
- **[Patch 1.4.0](#patch-140)**: rifts that can always be finished, solo or in a party, Kadala, the Mystic and Urshi fixed, and a server that starts three times faster on half the memory.
- **[Patch 1.3.0](#patch-130)**: trade with your party, real numbers on the character sheet and hero profile, armor that protects, and the Skeleton King in Adventure Mode.
- **[Patch 1.2.0](#patch-120)**: parties, friends and menus work natively, and Act I leads into Act II.
- **[Patch 1.1.0](#patch-110)**: your friends list shows what each friend is doing again.
- **[Patch 1.0.0](#patch-100)**, Blizzless Extended: Linux and Docker, the whole campaign made playable, multiplayer, adventure mode, loot and combat fixes, and the test bots.
- **[Patch 0.1.0](#patch-010-from-noxeramas-fork)**, [Noxeramas' fork](https://github.com/Noxeramas/blizzless-diiis), the fork this one started from: the move to the 2.8.0 client and .NET 10, the generated certificate, the first loot, crafting, Kanai's Cube and Wizard work.

For the highlights, see the [README](README.md#-whats-new). Numbers like (#80) are [issues](https://github.com/Mateleo/blizzless-extended/issues). Downloads are on the [releases page](https://github.com/Mateleo/blizzless-extended/releases).

New changes go under a new version at the top. Once a version is tagged, it gets a date.

---

# Patch 2.7.1

*Not released yet*

### The story

- **The cinematic at the end of an act plays again** ([#514](https://github.com/Mateleo/blizzless-extended/issues/514)). Leaving Act I for Caldeum shows Cain's funeral before the Act II map, as in the live game, and the end of Acts II, III and IV shows the Black Soulstone, Heaven's gate and the Reaper of Souls opening before their maps. Before, only the map played. Everyone in the party sees it; a hero who joins afterwards does not.
- **Wortham's chapel breaks open over its cellar** ([#523](https://github.com/Mateleo/blizzless-extended/issues/523)). When the last Dark Berserker falls, the steeple comes down, the side door bursts and the chapel burns, as in the live game, so the way into the cellar no longer looks shut. Doors the story has opened are also open when you come back to your game later: New Tristram's northwest gate, the Khazra barricade, Leoric's Manor, the Dahlgur aqueducts (whose way in refused your click), Siegebreaker's gates, the way to Cydaea and the sigil door before Diablo, which never opened.
- **Adria's hut is searched as soon as you step in** ([#442](https://github.com/Mateleo/blizzless-extended/issues/442)). The objective waited until you stood right by the hole in the floor, so you could fight through the hut, break its furniture and still not hear Leah's "Look, a hidden cellar! Follow me!". It now ends at the doorway, as in the live game.
- **Deckard Cain's first scene with the Skeleton King plays like the live game** ([#444](https://github.com/Mateleo/blizzless-extended/issues/444)). Cain trips as he runs from the breaking ledge, slides on and gets up instead of stumbling on the spot and snapping sideways. The skeletons fall with the floor, no rubble lands in him, and he backs away from the king and comes forward again as the guards rise. After the fight he faces the stairs you came from.
- **Eirena can be clicked at the Black Canyon Bridge** ([#513](https://github.com/Mateleo/blizzless-extended/issues/513)). In *Shadows in the Desert* you were asked to talk to the Enchantress, but nothing happened when you clicked her, so Act II stopped there. She now stops following you at the bridge and waits for you to click her, as in the live game, and so does any companion a quest asks you to talk to.
- **The gate to a boss is marked** ([#444](https://github.com/Mateleo/blizzless-extended/issues/444)). When your objective lies behind a boss gate, as with Cain, the Skeleton King or Maghda, the gate has its pulsing ring and its icon on the minimap, in every act.
- **Leah fights in the Slaughtered Calf Inn as in the live game** ([#437](https://github.com/Mateleo/blizzless-extended/issues/437)). She shoots an arrow a second from where she stands, and runs clear across the room when several Risen close in or one is upon her, a little faster than you do. She keeps at it until the last Risen is dead instead of walking back to the counter in between. Her arrows barely hurt them, as in the live game: killing them is up to you.
- **The dying guard on Cathedral Level 1 really crawls** ([#363](https://github.com/Mateleo/blizzless-extended/issues/363)). He played his crawl without moving. He now lies still until you come near, drags himself a few steps towards you while he speaks, and dies where he got to.

### Walking

- **Monsters, NPCs and companions walk instead of jumping** ([#437](https://github.com/Mateleo/blizzless-extended/issues/437), [#444](https://github.com/Mateleo/blizzless-extended/issues/444)). They used to stumble in place, snap sideways, slide through walls and suddenly appear somewhere else, as Leah did at the inn while the zombies came in. Everything that walks now finds its way around walls and through doors and walks it at a steady pace, and what you see is where it really is.
- **Companions stay with you.** Leah and the other escorts and followers run when you run, come back to you before they join a fight, and stop a few steps beside you. They only appear next to you when you have left them so far behind that you could not see them.
- **NPCs stop to talk.** An NPC you click while it walks stops where it is and turns to you, then goes on its way. Leah goes back to her post at the inn after the fight and faces the room again.
- **Monsters find their way to you.** One that chases you around a wall walks around it to reach you, and archers step out from behind corners and come closer before they shoot, instead of firing every arrow into the corner. A pack that comes from one side goes round you until each has room to strike, instead of standing inside one another.
- **Pets arrive with you.** When your hero teleports, skeletons, dogs and other pets appear beside you instead of sliding in from where you left.

### Conversations

- **Topics you have heard stay heard** ([#516](https://github.com/Mateleo/blizzless-extended/issues/516)). The blue asterisk over an NPC, and the new look of a topic in their menu, came back in every new game. Each hero now keeps the topics they have listened to, so the asterisks left are the ones with something new for that hero. Topics heard before this patch show as new once more.

### Monsters

- **Big monsters fight beside you instead of standing inside you** ([#522](https://github.com/Mateleo/blizzless-extended/issues/522)). Since 2.7.0 a Savage Beast and other large monsters walked into your hero before striking, so it looked as if you had mounted a horse. They now stop at your side, within reach of their blow.
- **Lacuni leap down from the cliffs** ([#515](https://github.com/Mateleo/blizzless-extended/issues/515)). The Huntresses on the cliffs of the Sundered Canyon stayed up there for good. They now wait until you walk below, then jump down next to you and attack, as in the live game. The ones on the ledges of Act III's ice caves do the same.

### Life regeneration

- **Life per Second on your gear heals you.** The character sheet showed it, but your life never went up from it (#511). It heals quietly, without green numbers.
- **Paragon points in Life per Second and Life on Hit work.** They gave nothing. Each point now gives what the game says, 214.57 Life per Second and 160.93 Life on Hit at level 70 (#511).
- **Standing near a monk with Mantra of Healing no longer spoils your healing.** Once you walked away, none of your life regeneration worked for the rest of the game. The mantra also heals for the amount in its tooltip (#511).
- **Brooding, Vigilant and Inspiring Presence give what their tooltips say** (#511), and War Cry now strengthens your allies instead of counting twice for you.
- The character sheet no longer shows a little Life per Second on a hero who has none (#511).
- **Healing over time and resource regeneration keep their pace when the server is busy.** They could stop for several seconds and then come back all at once.

### Server

- **Less network traffic in every game.** The server told each hero 60 times a second that six skills it does not use had no charges. That was about a fifth of everything it sent to a player.

---

# Patch 2.7.0

*January 1, 2027*

Ordinary monsters hit far too hard in 2.6.0 and 2.6.1. If you play one of those, update.

### Monsters

- **Ordinary monsters no longer hit several times too hard**, on every difficulty ([#512](https://github.com/Mateleo/blizzless-extended/issues/512)). The game's data gives each monster a share of its level's damage and health: 0.3 of the damage for a Risen, 0.4 for a zombie. The server added 1 to it, so a Risen hit for 1.3, over four times too much. Patch 2.6.0 took away the cut that had hidden this. Elites hit for less in the same way, because their blow is a multiple of the ordinary one. Bosses hit as before.
- **Ordinary monsters have the health of the game's data.** The same mistake gave a Risen more than twice its health. They still give as much experience.
- **Champions and rares keep their extra health.** Champions have four times an ordinary monster's health and rares five times, with three times for their minions. They lost it whenever someone in the game levelled up, joined or left, or the difficulty changed.
- **Monsters have to stand next to you to hit you.** Their plain blow reached 10 units, where the data says 3. They struck at the air, and you were hit by monsters you had stepped away from.
- **Archers no longer shoot at walls.** A monster that shoots and has a wall between you and it walks around it first. Before, arrows kept flying at you out of nowhere and broke on the wall.
- **Arrows that fly past you miss.** They used to hit up to 5 units beside you.

### Server settings

- **Adventure Mode is off by default** ([#462](https://github.com/Mateleo/blizzless-extended/issues/462)), because too much of it doesn't work properly yet. Heroes who were last there are back in their campaign. If the server no longer knows where they were in it, they start at *The Fallen Star*, and you can pick another quest under Game Settings. The game's own menu still shows the Adventure button, but it starts your campaign and the chat says why. Bounties, Nephalem Rifts and Greater Rifts are part of Adventure Mode, so they are off too. Challenge Rifts still work. To turn it on, add `"AdventureMode": { "Enabled": true }` to `config.mods.json`.

---

# Patch 2.6.1

*December 31, 2026*

A correction to the instructions for playing with friends. The game and the server are the same as in 2.6.0.

### Server settings

- **Friends can sign in when you follow the README.** The LAN steps left out one setting: `Public = true` under `[REST]` in `config.ini`. Without it, `PublicIP` there is ignored and every player is sent to their own machine to sign in, which only works on the server itself. If you host for others, add it to your `config.ini` ([#507](https://github.com/Mateleo/blizzless-extended/pull/507)).
- **The README lists the right ports:** TCP 1119, 1345 and 8083. The server never used 9800.

---

# Patch 2.6.0

*December 31, 2026*

Monsters, followers and pets now fight with the numbers of the game's data, Act I plays much closer to the live game after a full comparison with retail footage, and the server is faster: saving no longer pauses the game, one player's bad connection no longer freezes the others, and it starts quicker on about half the memory.

### Speed

- **The game no longer waits for the database.** Gold, blood shards, items, levels and rift rewards are saved in the background, in order, and saved again if the connection drops. A slow or remote database used to freeze everyone in the game at each save, and a dropped connection or a quick exit could lose what you had just picked up.
- **One player's hung game or lost connection no longer freezes the game for everyone in it.** The others play on. If that client takes in nothing for 30 seconds while a backlog waits, or falls 8 MB behind, it is disconnected and its hero can join again.
- **A server that stands still for a moment no longer uses up your time.** After a long pause, cooldowns, buffs and the Greater Rift clock had run on by all of it. Now the game loses two seconds at most.
- **The leaderboard, hero list and player profiles open quickly on busy servers and with a remote database.** Opening the leaderboard used to read every account one by one, and everyone else waited for it.
- **The server starts about a third faster on a normal PC.** It loads the Diablo III data while it prepares the database, not after.
- **The server needs about 280 MB less memory, and starts faster from its second start on.** It remembers where the Diablo III files lie (3 MB, kept beside its certificate) instead of loading the names of the whole game each time. A patched or repaired game is noticed.
- **Servers with many accounts or a remote database start much faster.** Accounts, friends, clans and the check of the database are read in a few queries instead of thousands: a test server with 1,000 accounts and a slow link went from 61 to 8.5 seconds.
- **Large account databases stay fast** on login, hero lists, joining a game and saving. The server adds the missing indexes by itself when it starts.
- **Redirected server logs use less idle CPU when `TERM=dumb` or `TERM=linux` reports an invalid screen size.** Interactive consoles keep showing new messages after the first 100 rows.

### Connections, pauses and errors

- **Coming back after a lost connection keeps your experience.** The hero you left behind could stay in its game for minutes: what it had earned was missing when you returned, and could be lost for good. It now leaves and is saved before you join.
- **A player who loses the connection while joining no longer stays in the game as a ghost.** The hero kept its place, made monsters stronger and could stop you from joining again.
- **A request the server fails to handle now shows an error in the game**, instead of a window that keeps loading.
- **The server no longer crashes now and then while starting its first game.** Two threads could set up logging at the same moment.
- **A server that has heroes but cannot find the Diablo III data says so** when it stops, instead of ending in a null reference error.
- **A pause no longer uses up time.** While you pause a solo game or have a menu open, cooldowns, buffs, conversations and the Greater Rift clock stand still, as they do on your screen.
- **Joining a paused game no longer freezes it.** The game goes on for both heroes, also when you lose the connection and join your own paused game again.

### Altar of Rites

- **Primordial Ashes work.** Salvage a Primal Ancient item for 55, and spend them on the Altar's powers. Ancient items give 3 Forgotten Souls and Primal Ancients 15.
- **Props no longer stand inside the Altar in New Tristram** ([#257](https://github.com/Mateleo/blizzless-extended/pull/257)).

### Kanai's Cube

- **A fourth Cube slot that takes any power.** Turn on `FourthKanaiCubeSlot` under `Items` in `config.mods.json`. The choice is saved, and armory sets remember it ([#258](https://github.com/Mateleo/blizzless-extended/pull/258)).

### Act I and the story

A round of Act I fixes, each checked against footage of the live game, that reach the other acts too.

- **A Defiled Crypt no longer leaves you on a loading screen for good.** Half of all games drew the crypt of the *Jar of Souls* event without an entrance. The second floors of a cave in the Fields of Misery and of an Act III keep dungeon, and an Act II cave, had none in any game. One floor of the Flooded Memories crypt had a hole in the place of its entrance.
- **A massacre pays what it says.** Killing 15 monsters or more in one go multiplies what they earned you, from 1.5X at 15 to 4X at 400. It used to add a few points, and to count from 11. As on live, there are no massacres in rifts.
- **Haedrig runs ahead to the cellar of the damned**, opens it and climbs down, instead of staying where he was.
- **The *Jar of Souls* plays like the live game.** You hold out for 60 seconds, not 55, while souls rise from the glowing jar. When the time is up everything still alive gets its ring and red dot, and Tartus appears. He used to come halfway through, and the glow lasted under a second.
- **The *Time left* bar shows and runs down** in the Jar of Souls and while you lead the people out of Caldeum. In the Act II vault, at the cursed glacier and at the Act III catapults the bar was there but showed a character's life instead.
- **Chests, books and the Skeleton King's sword finish their opening animation.** It was cut off after less than a second.
- **Act I's crypts and Act V's Catacombs have only their own monsters.** Skeletons of the *Darkening of Tristram* event, King Leoric, the cows of a rift event and an Act III summoner also turned up there, as did a few doors that belong elsewhere.
- **You walk straight into a boss's room when you play alone.** The *Accept* window with its countdown is there for parties, which still vote.
- **Wortham's Dark Berserkers come once, as three champions.** They rise side by side a few seconds after Urzel Mordreg dies. Ordinary ones used to roam the streets before that, and could wait for you on the dock.
- **The Town Portal comes with the Skeleton King's crown**, as on live: a new hero's button is locked until then. A hero who has it keeps it, and so does everyone who is past the crown, in a later act or in Adventure Mode.
- A channeled skill such as Ray of Frost stops cleanly when you are teleported or thrown to another place, instead of firing on and shaking across the screen ([#439](https://github.com/Mateleo/blizzless-extended/issues/439)).
- **People you pass speak one after the other.** Several used to start at once, and all but the first were silent or cut off. Whoever has to wait now speaks once it is quiet ([#435](https://github.com/Mateleo/blizzless-extended/issues/435)).
- Leah keeps moving when the sick turn in the Slaughtered Calf Inn: she runs clear instead of walking a few steps and standing still among the Risen. Everyone who fights beside you in the story does the same ([#437](https://github.com/Mateleo/blizzless-extended/issues/437)).
- The minimap shows a gold dot inside the ring around a thing your objective wants you to use or reach, such as the Cathedral's door or the Chancellor's altar ([#438](https://github.com/Mateleo/blizzless-extended/issues/438)).
- The guards on New Tristram's gate towers shoot burning arrows ([#436](https://github.com/Mateleo/blizzless-extended/issues/436)).
- *Reached Checkpoint* appears as you find Adria's hut, not some way past it. Every checkpoint and savepoint now has the size the game's data gives it, and counts for each player of a party, not only the first to arrive ([#440](https://github.com/Mateleo/blizzless-extended/issues/440)).
- At Adria's hut, Leah speaks, runs to the cellar's stairs, stops and only then fades. Below, she waits right in front of the ladder ([#442](https://github.com/Mateleo/blizzless-extended/issues/442)).
- Deckard Cain's meeting with the Skeleton King plays like the live game: he looks down over the broken ledge, backs away from it as the king rises, and faces him ([#444](https://github.com/Mateleo/blizzless-extended/issues/444)).
- **Templar rescue ritual (`Reign of the Black King`)**: the six channeling cultists hold red ritual beams onto the kneeling Templar while the seventh cultist fights, each beam ends the moment its cultist dies, the Templar stands up once freed, and late-joining or returning players see only the beams still held.
- **Cells of the Condemned (`The Imprisoned Angel` / `Return to New Tristram`)**: the six Dark Ritualists channel red ritual beams onto the floating Stranger while the outer cultists fight, each beam breaks as its ritualist dies and the Stranger falls to the floor once freed, and the blue portal back to New Tristram opens only after Tyrael finishes his closing speech (while staying available in Adventure Mode).
- **Cain's House ritual (`The Doom in Wortham`)**: heroes, minions and hirelings stay out of combat while scripted cutscenes run; the five cultists channel red ritual beams and bind rings until Leah's blast kills them all and shatters the nearby table at any level or difficulty; Maghda opens the floor portal that pulls the Stranger down before fading out, Cain fuses the three sword shards into El'druin, Leah delivers her closing line, and skipping or leaving the room releases the camera without leaving players on a black screen.
- **Unique monsters fight with their own affixes, and early elites draw from their level's pool.** Story, world and bounty uniques now use the fixed and optional random affixes defined in their monster data (such as Headcleaver's Extra Health, Mira Eamon's Fast and Knockback, Urzel Mordreg's Molten and The Warden's Jailer, Molten and Fast), and Champions and Rares respect the per-level affix tables and per-monster disallowed affixes.
- **Missing dialogue speakers no longer spawn live bosses or hostile monsters.** Maghda's lines in Cain's House now use her cutscene copy instead of summoning a live Act II boss into the room, lines whose speaker has already left the scene no longer leak afterwards, and offscreen voiceovers across every act use an inert stand-in.
- **A zombie that crawls on is really cut in two.** Its legs stay behind and the upper half crawls away from there. Before, the whole body stayed and a second torso appeared ([#443](https://github.com/Mateleo/blizzless-extended/issues/443)).
- **The Butcher fights with his full kit and arena fire.** He now casts his blue chain hook with pull and stun, his ten-spear Fan of Chains, and his telegraphed Fiery Charge; multiple floor grates warn and burn on a staggered schedule, heroes' pets no longer target the grates, and every burning panel extinguishes as soon as he dies.
- **Campaign areas are no longer overrun.** Every piece of the map used to get the same four or five packs, however small, so small caves were packed. The number now follows the ground there is to stand on, which gives Act I's open country about as many monsters as the live game. Small caves are half as full as before and still a bit fuller than live. Adventure Mode and rifts are unchanged ([#222](https://github.com/Mateleo/blizzless-extended/issues/222)).
- **Queen Araneae fights with her full kit in Campaign and Adventure Mode.** She drops from the ceiling on her web, lays green venom pools, spits slowing white webs, rushes across the arena, vomits spiderlings, and retreats into the cavern to send Brood Daughters before dropping back down. All pools, webs and adds clear when she dies.
- **The Scoundrel leads you into the Old Mill (`The Broken Blade`).** He now walks to the closed entrance gate while telling you about Sasha, runs up the hill ahead of you once the gate opens, stands facing the brigands during their exchange, and waits beside Sasha after the fight (including when resuming mid-quest).
- **Maghda's Drowned Temple ambush (`The Broken Blade`) begins during her threat.** Dark Zealots now emerge from ground-spawn runes across the bridge as soon as her final line starts while her projection stays visible, fading out when the line ends (or flushing immediately if you skip the dialogue).
- **A Stranger in Need (`Halls of Agony Level 2`)**: Merhan now calls for help from the closed iron maiden instead of spawning a floating copy overhead, the Tormented Behemoth rises in place of its spawner marker, and leaving mid-event cleanly closes the iron maiden and hides Merhan again.
- **Companions and town NPCs walk cleanly and stay beside you.** Story escorts and hired followers start beside you instead of standing inside your hero (including after waypoints, portals and resuming quests), hired followers pathfind on walkable ground and catch up cleanly around corners, NPCs returning to their posts (such as Captain Rumford at the New Tristram gate) walk at true speed without overshooting, and proximity quest conversations with a quest icon (such as finding the Scoundrel at the Old Mill) show on the minimap.
- **Monsters no longer freeze in place when a hero is more than 30 units away.** Non-boss monsters, champions, rares and uniques now finish an attack action when their target is out of reach, ranged monsters fire up to their power's range instead of dropping targets past 30 units, walks that end out of range no longer launch an attack, and stationary monsters wait without burning cooldowns — so encounters like Nigel Cutthroat's wave at the Old Mill charge straight into the fight. Ordinary packs still notice you from no farther than before.
- Imperius stays beside the first siege rune while he speaks, even when enemies are nearby.

### Combat

- **Monsters hit as hard as in the live game.** Every blow a monster or trap landed on you was cut to a tenth, so you could stand among demons unharmed. Now you lose what the game's data says, which matches the life lost in a full retail playthrough. Expect to need potions, armor and Vitality: the Butcher takes about a tenth of a level 26 hero's life with each plain blow on Hard. Blows between heroes, and on your pets, are as before.
- **Elite powers use the damage of the game's data**, such as Molten explosions, Desecrator pools, Arcane beams and Mortar shells. Armor used to stop the Molten explosion altogether. Overlapping pools of one power now burn you one at a time, and an Illusionist's copies deal a quarter of the damage.
- **Common monsters' own attacks follow the data too**: the Skeleton King, quill fiends, winged demons, succubi, skeleton mages, goatman shamans and Fallen Lunatics. The Skeleton King's cleave hit twice with each swing, and his whirlwind six times too hard.
- **Goatman spearmen throw spears** instead of a fallen shaman's fireballs, and the goatman shaman's ice ball flies. It used to hang in front of him.
- **Followers grow with you.** The Templar, the Scoundrel and the Enchantress stayed at the level you hired them at, with made-up attributes and almost no life of their own, and without a weapon their damage read 0. They now level up with you and have the live game's attributes, life, damage and toughness, armor protects them, and their main attribute adds to their hits.
- **Your follower is still with you when you come back to the game.** You had to hire them again every time.
- **The Enchantress comes along when you accept her offer.** Your yes did nothing.
- **Followers bring their own weapon**: the Templar a spear and shield, the Scoundrel a crossbow, the Enchantress a magic staff. Followers you hired before get theirs too, if their hands are empty.
- **Vitality is worth what it should.** Every point gave 10 life once you rejoined a game, at any level. It now gives 10 up to level 35, 35 at level 60 and 100 at level 70, for you and for hired followers.
- **Monsters no longer gain hidden health and damage from your level and Paragon**, up to 30% more of both at high Paragon.
- **Higher difficulties give the experience and gold they promise.** The two bonuses were swapped: Torment XVI gives 17,000% more experience and 7,000% more gold.
- **Dexterity no longer makes you dodge.** It gives armor, as in the live game since patch 2.1. Items and skills that raise your dodge chance still do.

- **The Necromancer's skills do what their tooltips say.** Damage, reach, cost and cooldown now come from the game's data, with every rune. The largest changes:
  - Skeletal Mages dealt eight times their damage. Army of the Dead's *Unconventional Warfare* dealt all its 50,000% to every monster in reach; it now strikes 40 times and shares it.
  - Golems hit for 450% instead of 100%, and their runes work: the Bone Golem's whirlwind, the Blood Golem's veins, the Decay Golem's meals and the Ice Golem's blast.
  - Command Skeletons' runes were mixed up. Skeletons attack whom you send them at, *Kill Command* makes them explode, and the fallen rise again one by one.
  - Corpse Explosion goes off at the corpse, once. Corpse Lance no longer weakens you instead of the enemy.
  - Grim Scythe's *Execution* killed 95% of weakened enemies instead of 5%.
  - Bone Armor's *Limited Immunity* protects you. It used to protect nobody and take away your damage.
  - Blood Rush costs health and has its 5 second cooldown. Bone Armor, Devour, Revive, Bone Spirit, Frailty and Decrepify are corrected as well.
- **Your Necromancer starts with full Essence**, not an empty globe.
- **Pets grow with you.** They kept the main stat and critical hits you had when they appeared, so a Necromancer's skeletons could still fight like level 1 at level 70. This goes for every class.
- **Cone attacks no longer miss an enemy exactly straight ahead**, nor one you stand on.

### Loot

- **Primal Ancient items drop.** Finish a solo Greater Rift 70 to unlock them; the first one is guaranteed, and every property rolls at its best.
- **Ancient items get more common from Torment I to VI**, instead of dropping at full rate at once.
- **Kadala gives more rares**, magic and rare items split their primary and secondary properties like the live game, and items below level 70 no longer drop above your level.
- **Legendary drops show on the minimap** ([#256](https://github.com/Mateleo/blizzless-extended/pull/256)).

### Items and heroes

- **Hardcore heroes have their own gold and stash size again.** They saw the gold of the account's normal heroes and could not pay with it, and stash space they bought went to the normal heroes.
- **Quivers work with every bow, crossbow and one-handed weapon**, and putting one on swaps out a two-handed weapon that does not fit. With a full bag the swap is refused, instead of leaving the old weapon both worn and on the ground.
- **The solo Greater Rift leaderboards rank by tier, then by the fastest clear**, and show both. They used to list everyone with tier 0. Clears from before this update count with the full 15 minutes until you beat them. Leaderboards the server has no results for, such as groups and conquests, are empty.
- **Hatred, Discipline and the other resources keep their value when you change area.**
- **Rift floors have one way back**, not several stacked portals ([#255](https://github.com/Mateleo/blizzless-extended/pull/255)).

### Rifts and Treasure Goblins

- **Treasure Goblins run.** They no longer stand still, have the health the game gives them, and no longer show a boss health bar.
- **Townsfolk no longer turn up inside rifts.** Urshi and your follower stay.
- **Monsters forget heroes who died, left or are out of reach.**
- **Very high experience bonuses no longer overflow**, and ordinary gems drop at their intended rate ([#230](https://github.com/Mateleo/blizzless-extended/pull/230)).

### Server settings

- **Changes to `config.mods.json` apply while the server runs**, including experience, gold and monster health and damage in games already open. A file with a mistake is reported once and the last good settings stay ([#254](https://github.com/Mateleo/blizzless-extended/pull/254)).

---

# Patch 2.5.0

*December 28, 2026*

A full-campaign retail parity update across Acts I–V and Adventure Mode, built from a complete playthrough review beside the live game. Bosses fight with their own powers and health, major story scenes and puzzles play out in full, companions keep up and speak up, town vendors and Tyrael use their full conversation lists, and 23 side events are playable.

### Campaign and story

- **Story fights count in the right place.** Killing monsters elsewhere no longer skips campaign fights. Mira stays in the cellar and the Soul Grinder guardian stays at her post. Haedrig stops following when Mira dies even if you have already left the cellar. Adventure Mode bounties are unchanged.
- **Companions keep up with you**, in all five acts. Lorath, Leah and every other story companion used to drop far behind, even out of sight, when you hurried ahead. They now run through winding corridors instead of strolling from corner to corner, and one you have left behind for a moment is back at your side ([#400](https://github.com/Mateleo/blizzless-extended/issues/400)).
- Quest markers now lead you to story characters who wait for a click in Acts I, II, III and V. You can hear the missing quest introductions, Haedrig repairing the crown, the Stranger revealing his identity and Kulle awakening.
- Story characters no longer stand around before their time: one Adria in her prison, no onlookers when you fight Zoltun Kulle, Belial or Malthael, no demons in Bastion's Keep before they attack, and no second Lorath or early Myriam in Westmarch.
- Going from one act straight into the next now starts its first quest properly: Leah has her talk in the Hidden Camp, Tyrael his in Bastion's Keep, and the quest shows on your tracker.
- Quests with two objectives, such as the ballistae and the trebuchet, now count each one on its own line.

### Bosses

- **Six more bosses fight with their own powers**, in the campaign and in Adventure Mode, instead of only swinging at you: Siegebreaker stomps, grabs and charges, Cydaea fires pain bolts, spins webs and calls spiderlings, Azmodan throws globes and corpses and burns the ground with his laser, Urzael fires his cannon, leaps and brings down the ceiling, Adria spits, sweeps and floods the room, and Malthael changes his powers as he weakens.
- **Bosses have the health of the game's data.** They had twice as much, until something like a level-up reset it. An existing `config.mods.json` keeps its old value: set `HealthMultiplier` under `Boss` to 1 there.
- **The Realm of Terror sends your own shadow after you**: the Shadow of Diablo summons a Shadow Clone of every hero there, of the same class, and also uses his ring of fire and bone prisons.
- Diablo speaks before banishing you and again on your return to the Crystal Arch. Even a lethal opening hit now takes you through the Realm of Terror.
- Diablo's bone prisons rise one after another around you, and you can step out before they close. Until now one always held you on the spot. Breaking out of one no longer frees you from another monster's root, such as a Jailer's.
- **Act V's bosses make their entrance.** Urzael and Malthael speak before the fight begins, and Adria completes her ritual and becomes the demon before your eyes. Nobody can be hurt until then. In Adventure Mode they still fight at once.
- **Malthael takes the power of the Black Soulstone** when he is down to a third of his health. No hit, however strong, skips that part of the fight.
- Urzael's first burning beam always falls on you if you stand still. About one in five came down beside you.

### Act I

- Act I's story fights and companions play like the live game. The freed warrior talks before he leads you to his gear and puts on his armor there. Lyndon calls for help, the brigands attack before Nigel does, and Lyndon asks to join you at the waypoint instead of at the mill. Each beacon ticks its own objective. In the Drowned Temple you fight Ezek and his three brothers, and Maghda's cult ambushes you at the shard. Leah comes along to Wortham and leaves once the village is saved, and Maghda's image no longer lingers there.

### Act II

- *The Black Soulstone* now sends you back to the Hidden Camp to talk to Adria, instead of ending in Kulle's chamber.
- Leah no longer turns invisible while she follows you through Caldeum, leaves when the sewers' own scene takes over, and no longer follows you twice or into Belial's room.
- In the sewers of Caldeum, Leah waits to tell of her mother until you are near her, instead of a second Leah appearing beside you.
- Once the evacuation of Caldeum begins, the Leah by the sewers leaves, so there are no longer two of her.
- Act II's story steps wait for you: the waterfall needs both levers, the two rituals end when you have killed their cultists, Hakan finishes his warning in the sewers, and Gavin the Thief has to die before you take the crucible.
- The cultists' footprints on the Howling Plateau stay hidden until the Enchantress reveals them.
- Adria's portal out of the sewers stays open and takes you to the Hidden Camp. Shen explains his craft once you hold the crucible, and Hakan's *Belial's Identity* in the Archives is a topic you can click instead of talking over his arrival.
- In a party, Belial's last scene gives every player the camera back, and only one Belial rises.
- **Zoltun Kulle's ghost comes along through Act II.** He travels with you from the hunt for his body to its last piece, comments on the way, and leaves when he has his body back. His return, his betrayal and the scene in which you take the Black Soulstone now play.
- **You can save the people of Caldeum.** During the evacuation you have three minutes to open the refugee carts and lead the people under them to the sewers, while Belial's fire falls and his snakemen attack. The rescued are counted on the quest tracker, and the story goes on when time runs out or everyone is safe.
- The way to Belial's palace stays barred until you kill Kamyr. The palace gate opens once Adria has spoken there, and she and Leah stay behind at it. Taking Belial's soul now has its scene.
- Maghda greets you before you can fight her in Alcarnus, and has her last words when she dies.
- The Enchantress walks with you into the cultists' ambush, and you have to kill all seven of them. At the end of her quest she tells you her true story.
- **The freed Iron Wolves are back in Khamsin Outpost** in *City of Blood*, each with a line to say (#399).

### Act III

- **Azmodan taunts you through Act III.** His burning head appears in Bastion's Keep, on the Skycrown Battlements, in the Breach, on Rakkis Crossing and in both craters, and his voice follows the fall of the siege machines.
- In Act III, returning to Bastion's Keep completes the quest step as soon as you arrive, Captain Lavail has his talk in town only, and the Bridge of Korsikk step ends once you are across.
- There is only one Siegebreaker now, behind the demonic seal.
- A red dome protects the first Sin Heart until you kill its three Daughters of Pain.
- Tyrael, Adria and Leah now speak their own lines when Adria betrays you.
- **Raising the catapults in Stonefort is a fight again.** Each of the three has its event: free Burroughs' recruits, protect Lavail's soldiers from the siege beasts, or turn Clyfton's winch, and the catapult goes up once you have won. On the way, Captain Haile holds the lift against an ambush led by Dragus. All four pay their event rewards.
- Tyrael fights beside you from Rakkis Crossing until Siegebreaker is dead.
- Tyrael breaks the demonic gate open, and Siegebreaker charges out of it.
- **You meet Cydaea in the first tower.** She introduces herself, fights you, and leaves you to her Daughters at half health. She also taunts you through your second fight.
- Azmodan speaks to you before the last fight of Act III. When he has fallen, click his soul to watch Adria and Leah bind it into the Black Soulstone.
- **One collector instead of two** stands in Bastion's Keep in Adventure Mode (#399).

### Act IV

- Act IV's Hell Rifts play like the live game: slaying the Corrupt Growth reveals the rift, Auriel appears to speak and open the way out once the Oculus falls, Diablo answers in the Gardens, and leaving for Bastion's Keep no longer leaves the quest stuck.
- Diablo sends Iskatu before the fight in the Vestibule, Auriel and Tyrael talk after Imperius falls, and Izual and Diablo have their lines on the Great Span.
- Accepting the prompt after Auriel's farewell now takes you from Act IV to Act V.

### Act V

- Lorath waits behind when you enter the Ruins of Corvus, with his parting words, instead of trailing you to the end of Act V and standing beside himself in Westmarch.
- Myriam waits outside Nobles' Rest while you destroy the Master Soul Crucible, then has her talk ready for you to click.
- **The Paths of the Drowned puzzle works.** Only one of the four passages leads to the Ruins of Corvus, and walking into a dead end no longer counts as finding them. Each of the three guidestones strikes out a wrong sigil, the last one names the right passage, and Lorath and your hero talk about it on the way.
- Act V's cutscenes play when they should: the first on leaving Westmarch for the Blood Marsh, the second on entering the Path of War, the third after you have met the spirit from your past in the Pandemonium Fortress. Ending the game after Malthael's death asks your client for the closing cinematic and the credits.
- The spirit from your past meets you again beside the Soul Grinder, and has more to tell you both times. Female Crusaders now meet theirs: until now they only heard a voice.
- Myriam talks to you all the way through the cemetery, and no longer thanks you a second time for her rescue when you are back in Westmarch.
- Malthael leaves Urzael's arena after his words, and Adria's human self no longer stands beside the demon she has become.
- **Siege runes have guardians.** On the Battlefields of Eternity each rune appears once the demon guarding it is dead, your quest marker leads you to him, and every map now has both guardians.
- Tyrael fights beside you on the Battering Ram, and you have to destroy the four Siege Hooks as well as Mordrath before it moves on.
- Westmarch's opening tells its story: Kasadya strikes down the townsfolk in the alley, and the general calls you to the Cathedral and leads you in. Drygha, Lamiel and Imperius have their lines too, and Imperius lands beside the first siege rune.
- Lorath, Tyrael and the Soulstone sliver say more of their lines on the way through Act V.

### Followers and conversations

- **Your follower speaks up.** The Templar, the Scoundrel and the Enchantress you hired join in your talks with others and comment on the places you enter, in all five acts and in Adventure Mode. Hundreds of their lines never played (#398).
- **No lines from followers you didn't hire.** A follower who isn't with you no longer answers from out of sight (#398).
- **Town vendors speak up.** In every act and in Adventure Mode they call out their new goods when you come near and greet you when you click them. Each callout is heard once. Some vendors used to say nothing, and the miners could repeat another miner's line (#399).
- **Tyrael has more to say in Adventure Mode.** Click him in town for *Bounties*, *The Horadrim Reborn*, *A New Cause*, *Kadala* and *Keeping Watch*. In Act V he also talks about Pandemonium beside the battering ram (#399).
- **Bounties of Acts II to V can be handed in to Tyrael.** Clicking him did nothing (#399).
- Your hero, your companions and the people you meet say about 90 more of their lines on the way through Acts I to III, from the guards at the barricade to Covetous Shen in the tunnels. Each is said once a game and never over another line.

### Side events

- **Eleven side events of Acts I to III now play**, in the campaign and in Adventure Mode. Open the Jar of Souls and hold out for 55 seconds behind closed gates, free a stranger from Leoric's iron maiden, release the Guardian Spirits, save Lugo the Miner from the fallen, protect Maldonado while he forges, and lead a succubus's prisoner out of the crater. Leave an event halfway and it starts over when you return.
- **The Cursed Glacier's chest works**: beat its five waves before time runs out and bonus chests appear.
- **Twelve side events of Act V can be played.** Doors in the streets of Westmarch lead to *Last Stand*, *A Shameful Death*, *The Rebellious Rabble*, *The Lost Patrol*, *Noble Deaths*, *Magic Misfire* and *True Son of the Wolf*. *Walk in the Park*, *Research Problems*, *The Lost Treasure*, *The Hive* and *The War that Time Forgot* wait on the way, though not every map has all of them.

### Combat

- **Evasive Fire follows your attack speed.** Clicking faster no longer fires extra shots ([#229](https://github.com/Mateleo/blizzless-extended/pull/229)).

### Stability

- **No more inventory crash when entering another area.** Entering the Slaughtered Calf Inn or any other door, portal or waypoint no longer re-initializes your hero's inventory on the way out, which stopped assertion-enabled clients and leaked memory on every area change (#403).
- Killing monsters for a bounty that hunts a unique can no longer freeze the server.

---

# Patch 2.4.0

*December 25, 2026*

A big Act I round from tester reports, each fix carried to every act and to Adventure Mode: characters move and speak like on live, the Legacy of Cain scenes play closer to the live game, traps and rewards work, and the campaign loses objects that belong to endgame content or to other events.

### Cutscenes and story characters

- **Characters no longer freeze at the end of a gesture.** The ghost of King Leoric hovers again once he has risen from the ledge, and Deckard Cain straightens up after parrying a blow instead of staying bent over, also when the fight is won. The same goes for story characters in every act (#368).
- **Story characters keep the pose the story gives them.** It used to be lost, for example on the cultists who hold up their hands (#368).
- **Characters fade away when they leave.** Deckard Cain fades out at the library passage and again at the waypoint to New Tristram, instead of vanishing. Leah does too as she climbs down into Adria's cellar and when she leaves you in the Drowned Temple, and so do Poltahr in Act II and Adria at the end of Act III (#368).
- **Deckard Cain's rescue plays closer to the live game.** The skeletons chase him well apart from each other. He stumbles over the breaking floor, catches himself and turns to face King Leoric, and the skeletons drop only as the floor gives way. While they besiege him he crouches, turns to each attacker, parries, and strikes back now and then (#368).

### Campaign

- **Waypoints open when they do on live, in all five acts.** New Tristram's stays dark until you kill the Wretched Queen; her death lights the one in the Old Ruins and lets you travel back to town. Until now it was already lit after the fight in the Slaughtered Calf Inn. Later waypoints open at the quest step the live game uses, or earlier if you step on them, and the quest now opens Act V's second Catacombs waypoint, which it never did (#364).
- **No more Set Dungeon pillars in the campaign.** The Tome of Set Dungeons and the green pillars around it on Overlook Road are gone, and so are the single pillars on Old Tristram Road, in the Old Ruins and in every other act. They are still there in Adventure Mode (#365).
- **Infernal Machine bosses no longer placed in Act III.** Its Siegebreaker and Zoltun Kulle were on the battlefield before Arreat Crater, hidden, in the campaign and in Adventure Mode. They now belong to their own realm only (#365).
- **Events keep to their own places**, in every act and in Adventure Mode. Cultists of another event no longer wait in Leoric's crypts, Dirgest and his followers no longer stand in the Dahlgur Oasis, Whimsyshire loses a few bears and portals that were never part of it, and townsfolk and an exit from *His Brother's Keeper* are gone from the streets of Westmarch (#391).
- **Open cellars look open.** In Stinging Winds, Alcarnus, the Dahlgur Oasis and the Battlefields, a closed door stood on the entrance of cellars you can enter (#391).
- **The prison event of the Battlefields of Eternity** no longer has its demon spawners twice in Adventure Mode (#365).
- **Traps, falling rocks and crumbling walls go off when they should**, in all acts and in Adventure Mode. Each now has its own distance, as on live: crows take off before you reach them, and big statues no longer fall while you are still far away. The rockfalls of Stinging Winds come again after five minutes instead of once a game.
- **What has collapsed stays collapsed**, in all acts. Statues, walls, bannisters and log traps stood up whole again seconds after they fell, and when you left and came back.
- **Traps hurt**, in all acts and in Adventure Mode. They went off and did nothing; now the punji gates of Tristram, falling logs, the oasis plants of Act II, the demon mines of Act III and the falling rocks and mines of Pandemonium all strike when you see them strike, monsters as well as heroes. Lure a pack into a log trap: it takes a large part of their health, and what it kills drops loot. Demon mines throw you back, molten rocks leave a burning pool, some rocks break into rocklings, and the corpse piles of Act I and the scavenger holes bring out their monsters (#388).
- **Pandemonium's ordnance mines go off** as you come near. They used to just stand there (#388).
- **The Cathedral's chandeliers and crumbling walls** crush and stun the monsters under them, as they should when you bring them down (#388).
- **Taking Belial's soul** at the end of Act II no longer raises a server error halfway through the click.

### Act I

- **Crows that fly away are gone.** The crows feeding on the dead militiaman at the Old Ruins took off, then popped back beside the body and twitched there. They now leave for good, and so do the crows and flocks of the other acts and the rocks that fall in the Spire (#367).
- **The dying guard dies.** The wounded guard on Cathedral Level 1 crawled on forever after his last words. He now collapses as they end, lies there for good and drops some gold (#363).

### Conversations

- **Your followers talk to each other at the camp fire.** The Templar, the Scoundrel and the Enchantress, once they have joined you, chat as you come near, in the towns of all five acts and in Adventure Mode: about something else each time, stories in the right order, and what they say alone follows the act. Tyrael and Lorath do the same in the Adventure Mode towns. None of it ever played before (#389).
- **Conversations no longer open with an empty line from your hero.** 39 of them, in all acts, start with a choice between lines that the server took for a line (#389).
- **Lines are no longer cut off for heroines.** Brother Malachi's bubble in *A Shattered Crown* vanished as soon as it came up if you play a woman. So did lines in more than 300 other conversations of all acts, wherever women get their own version of a line, and in about 120 for men (#362).
- **The Traveling Scholar talks to you.** He stood in New Tristram unable to be clicked through all of Act I. He now lights up and tells you why he came, and has something new to say as the story goes on. So does the villager on the inn side of town (#343).
- **People move their hands when they talk.** They used to stand like statues through every conversation. Now they nod, point, shrug or plead as each line asks, in all five acts and Adventure Mode, and Leah puts a hand to her hair (#366).
- **So does your hero**, of every class and gender, on the lines that ask for it: they point, shrug, nod or shake their head. You can walk off at any time (#392).

### Leah and other archers

- **Leah's arrows leave from her bow, not from between her legs.** The same goes for every other archer and knife thrower whose shots started at ground level: skeleton archers, grave robbers, the Necromancer's revived archers, the Crusader's Avatars of the Order and the Witch Doctor's fetish hunters (#366).

### Quest rewards

- **The Quest Complete box appears wherever the live game shows it**, not only at the end of a quest: after Leah's talk in the Hidden Cellar, the Skeleton King, the Warden, the Butcher and some fifty other moments across the five acts (#366). *The Broken Blade* and *The Doom in Wortham* pay along the way and, as on live, show no box when they end.
- **Quest XP and gold follow your level and difficulty**, with the live game's amounts, instead of one fixed sum per quest. A quest your hero has already completed pays less, also as on live.
- **Quests give items again**: 39 campaign steps put a magic item for your class in the box and in your backpack (at your feet if it is full).
- **Events, bounties and Nephalem Rifts pay the live game's amounts too**, for your level and difficulty, instead of sums of our own. Many events paid next to nothing (*Last Stand of the Ancients* gave 100 XP and 100 gold) and some nothing at all. A bounty now pays less gold and a closed rift far more experience. An event that pays less the second time remembers that your hero has done it (#390).
- **Cursed chests and *Carrion Farm* finish like on live**: the waves end with a last pack to kill, and the farmer thanks you before you are paid (#390).
- **No more stray item in Act V.** Four moments, such as reaching the Survivors' Enclave, gave a magic item when you replayed the quest. The live game gives nothing there (#390).
- **Resetting your campaign also resets what events have paid**, as the game's own warning says: all quest rewards start over (#390).

### The Legacy of Cain: Adria's hut

- **"Find Adria's Hut" ends at the checkpoint outside and "Search Adria's Hut" in the hut.** Both used to complete together (#366).
- **The hut's back wall stands until you climb out of the cellar.** Then the Risen tear it down. Any pack that happened to stand behind it used to break it before you arrived; the same goes for the other doors and barricades that belong to a quest.
- **Leah calls out the hidden cellar the moment you step into the hut** and runs ahead of you. Down in the cellar she stands beside the ladder, turns to you and stays there.

---

# Patch 2.3.0

*December 24, 2026*

A small release: unlock any achievement, or all of them, with a command, and see the ones you earn in the Achievements panel right away.

## GM Commands

- New: `!achievement <name>` unlocks an achievement at once, for example `!achievement Instant Karma` (#354). The game shows it as earned, pays its platinum, and also unlocks the easier tiers that lead up to it. Type the name as your Achievements panel shows it; capitals and punctuation don't matter.
- Only know part of the name? `!achievement karma` lists the achievements that contain it, each with a number that unlocks it: `!achievement <number>`.
- `!achievement all` unlocks every achievement your hero can earn, hidden ones too, and pays all their platinum (#354). It skips the pop-ups, which would take the better part of an hour. As when you earn them, artisans and followers count as unlocked from your next game on.
- `!commands` lists the commands you can use. It used to list only those you can't, and GMs couldn't use it at all (#356). `!help <command>` explains one.

## Achievements

- An achievement you earn while playing now shows in the Achievements panel right away, not only after you log in again.

---

# Patch 2.2.3

*December 24, 2026*

Fixes for New Tristram and the start of Act I, among them the freeze on entering the Cathedral, plus healers, minimap markers and elite packs.

### New Tristram's gate

- **The guards shoot with real bows.** The two on the ground and the two on the towers used to stand stiff with empty hands while arrows came out of their waists. They now carry a bow, draw it and shoot from it (#334).
- **No more stray arrows.** A guard with a monster just out of reach fired at your hero instead, a tower guard could freeze for good, and the empty towers kept shooting once the guards had left them (#334).

### Conversations

- **Speech bubbles no longer pile up.** Clicking someone while their bubble is up replaces it with what they say next, and it closes when their dialog box opens (#335).
- **New Tristram's people say what they should.** The villagers by the well speak of the militia again, the villager by the mayor and the militiaman near the smithy are still heard in *The Legacy of Cain*, the merchant calls out his new things, Brother Malachi moves on to his next prophecy with the story, and "Burn those corpses" comes from the gate checkpoint instead of the man by the corpse wagon (#338).

### Healers

- **Being healed looks and sounds like it should.** Brother Malachi and the healers of the other acts now light your hero with a healing glow and its chime, and bless you on every click. A second click used to open a menu instead (#336).
- **The healer in Act V speaks again.** He healed without a word (#336).

### Companions

- **Leah's bow is no longer invisible.** She carries it on her back and draws it to shoot, on the road to Adria's hut and wherever else she is armed in Acts I, II and III. She used to have it only in the Slaughtered Calf Inn (#307).
- **Leah gives ground.** In the Slaughtered Calf Inn and wherever else she fights on her own, she steps back from monsters that close in, keeps shooting, and returns to her place afterwards. Monsters chasing you no longer stop inside her or another friendly fighter (#331).

### Monsters

- **Act I areas get their own number of elite packs.** Each campaign area now has as many champion and rare packs as the game's own data lists for it, instead of an estimate from the area's size. The Halls of Agony, which often had none, now have their elites, and Old Tristram Road has none (#222).

### Gameplay and UI

- The yellow ring under a unique, champion, rare or boss goes out when it dies, instead of staying on the ground (#243).
- **Entering Cathedral Level 1 no longer freezes your hero.** After the jump down, no click did anything until you left the game. The hero also no longer stands there for a moment before falling in. Diablo's entrance in Act IV gets the same treatment (#329).
- **Quest rings on the minimap show a name** when you point at one that marks a door or a monster: "Old Tristram Gate" before Leah opens it, or "Wretched Queen" (#307).
- **The monsters you are hunting are red dots on the minimap,** as on live: the Wretched Mothers, Captain Daltyn and the Risen, the Dark Berserkers, the waves of cursed chests and shrines, the enraged boggits and the Corpse Piles of Act V, among others. The gate attack, the inn and the other fights live leaves unmarked stay unmarked (#223).
- **The town's waypoint answers the mouse during Leah's escort.** It had no outline and ignored clicks after *The Legacy of Cain* opened the Old Ruins, so the hero had to walk there (#332).

---

# Patch 2.2.2

*December 23, 2026*

A small patch for the light and sound of the outdoor areas in Acts I and II.

### Lighting

- **Light around street lamps and candles** no longer breaks off in hard edges on the ground or shifts as you move. Every lamp used to shine twice, and the game dropped the light from parts of the ground (#219).
- **Each area has its own light again.** New Tristram, the Cemetery of the Forsaken, the Fields of Misery, the Festering Woods and the Highlands all had the blue night of Old Tristram, and Act II's Dahlgur Oasis and Desolate Sands were lit like the Stinging Winds. They now look as on the live game (#219).

### Sound

- **Each area has its own music and ambient sound again.** The Fields of Misery, the Festering Woods, the Highlands and the Cemetery of the Forsaken all played New Tristram's, and the Dahlgur Oasis and the Desolate Sands played the Stinging Winds'. Each now has its own.

---

# Patch 2.2.1

*December 23, 2026*

A fix for a quest that could not go on in Act IV, and more of Act I as on the live game.

### Act IV story

- **Restoration of Hope:** Itherael now appears once The Thousand Monster is dead. He used to be missing, so the quest could not go on unless you left the game and loaded it again.

### Act I story

- **The blacksmith's corner of New Tristram:** before Haedrig sets up shop, his anvil, cart, crates and covered wagon stand there packed, instead of leaving only their shadows, and even if your account already unlocked the Blacksmith. They open when he arrives (#305).
- **Mayor Holus** can be talked to in *The Legacy of Cain* while his cart still blocks the road, and your first click plays the talk right away; click again for the menu (#306).
- **Go to the Old Tristram Gate** now completes as on live: Leah says "Here, let me open the gate" as she sets off from beside you, and the objective is done when she has said it, even if you stay on the waypoint. She talks about Adria once you are on the road behind it (#307).
- **Adria's hut and cellar:** Leah stops to tidy her hair before she calls out the hidden cellar, and down there she steps to the ladder, turns to your hero and comes closer to answer (#307).

### Companions

- **They join where they stand:** when Leah starts to follow you, she sets off from where you spoke with her instead of vanishing and reappearing inside your hero. This goes for every companion who was standing near you (#307).
- **They stay inside the walls:** Leah and every other story companion now walk around walls and buildings, such as Adria's hut, instead of through them (#307).
- **No more stray arrows around Adria's hut.** Leah's arrows now leave as she draws. Each one used to leave nearly a minute late, so they kept flying at enemies long dead (#307). Every story companion now attacks at a normal speed.
- **No more arrows loosed into walls.** Followers, hirelings and armed townsfolk now shoot only at monsters they have a clear shot at (#307).

### Gameplay and UI

- **Quest givers' story talks:** clicking someone whose story conversation your hero hasn't heard plays it at once instead of opening a menu (#306).
- **Minimap quest markers:** the New Tristram waypoint pulses when the quest sends you to it, the Old Tristram Gate is ringed before it opens, and markers set by the story itself in Acts I, II and V and in Adventure Mode are no longer erased right away (#307).
- **Waypoints are lit:** an open waypoint now glows, such as the ones in New Tristram and The Old Ruins (#307).
- **Town Portal takes you back.** If the cast reached the server twice, the portal sent you straight back to town, or led to the town itself. It now always returns you to where you cast it.
- **Fewer elite packs in the campaign.** A level area now holds at most three champion or rare packs, close to the live game; the biggest areas used to hold up to eleven (#222). Adventure Mode and rifts are unchanged.

---

# Patch 2.2.0

*December 22, 2026*

More of Act I now matches the live game. These fixes come from playing the whole act next to retail footage.

### Act I story

- **The Fallen Star:** the hunt around Old Tristram is closer to the live game's: the yellow ring points to the Wretched Queen, and your hero remarks on Old Tristram when you reach The Old Ruins (#223).
- **The Legacy of Cain:** when you load the game at this quest, Captain Rumford stays at his place in New Tristram instead of walking off to the gate, and his menu shows *Captain Daltyn* and *Tell Me About Yourself* without the finished rows of The Fallen Star (#299).
- **Wretched Mothers** no longer come several to a pack: about eight between the barricade and The Old Ruins instead of thirty. Quill Fiends now appear in The Old Ruins (#222).
- **The Imprisoned Angel:** freeing each of the six prisoners' remains in the Cursed Hold now clears its minimap quest marker as the tracker counts from 1/6 to 6/6, leaves the other jail skeletons intact, and no longer spawns stray prisoners when resuming at *Kill the Warden* (#294).
- **The Doom in Wortham:** *Kill the Dark Berserkers* now counts only the three berserkers spawned by that step from 0/3 to 3/3 on the tracker, and *Talk to the Priest* now shows up and waits for you to speak with the priest outside the chapel before opening the cellar (#292).
- **Join the Templar:** defeating Jondar now completes *Find and kill Jondar* and shows *Join the Templar* while Kormac speaks before breaking the bone wall and moving on to *Search for the Royal Crypts* (#286).
- **Trailing the Coven (Chamber of Queen Araneae):** entering the Caverns of Araneae now checks off *Enter the Caverns of Araneae above Wortham*; entering the chamber shows *Talk to the woman trapped in the web* without a premature boss bar, plays Karyna's `WebGuyIntro` conversation before advancing to *Kill Queen Araneae*, and wakes a single Queen Araneae for the fight (#293).

### Gameplay and UI

- **New active skills** go straight onto your skill bar when you level up, if their slot is still empty (#284).
- **Ray of Frost** no longer loses its beam after many casts in the same area (#218).
- Resuming a campaign or joining a friend's game shows the yellow quest ring right away, not only after the next objective or loading screen.
- Entering a game no longer shows a "You have reached Paragon Level" banner when no Paragon level was gained; your Paragon level still appears on your portrait and your points remain available in the Paragon window (#285).
- Gaining a Paragon level now displays the new Paragon level in the level-up banner instead of the previous one (#285).
- **Altar of Rites:** the pet that salvages rare and lower items now takes off-hand items such as orbs, mojos and phylacteries too.
- Quest followers such as Leah now announce "is now following you!" once when they join instead of repeating the chat line on every teleport, world change, or quest step, while keeping their top-left portrait (#287).

---

# Patch 2.1.0

*December 22, 2026*

Act I now plays much closer to the live game, from the attack on New Tristram's gate to the Cathedral. Most of this comes from testers' side-by-side clips. Thank you!

### Act I story

- **The gate of New Tristram** is already under attack when you arrive. Captain Rumford and his guards fight, then go back to their posts, and he only talks to you once the dead are down (#233).
- **The Slaughtered Calf Inn:** nobody chats or trades in the middle of the fight, and Leah shoots her bow properly (#224, #236).
- **New Tristram** has the right people at the right time: Mayor Holus and his cart block the road, Nek the Brawler is there, and Haedrig no longer shows up too early (#215).
- **Adria's hut:** Leah talks on the way, leads you down into the hidden cellar, and waits by the table after the fight (#250).
- **Cain's rescue:** King Leoric raises his skeletons around Cain, more join as you come down the stairs, and Cain leads you out instead of vanishing (#248).
- **Leoric's Passage** no longer shows an event window when you walk in alone. Parties still vote (#249).
- **The Cathedral:** your hero speaks at the door and drops in on arrival, and a dying guard has a few last words (#268).

### Voices and conversations

- Many lines that were never spoken now play, including your hero's first words on the road to New Tristram (#235, #237, #238).
- Your hero calls out champion and rare packs, in every act (#268).
- Townspeople say the right things at the right time, and their menus no longer offer topics too early (#234, #236, #239).

### Quests and menus

- The Quest Complete window stays open until you close it or start talking (#251).
- When a quest begins, it waits for you to talk to the right person, who has the golden `!` (#251, #275).
- Quest selection no longer shows `!!Missing!!` in place of a quest step (#244).
- The broken red portal in the Cathedral is gone (#245).

### Combat

- Monsters chasing you spread out instead of piling up on one spot, in every act (#269).
- Fixed a rare server error when a monster disappears just as a hero teleports.

### Adventure Mode

- In Act I, the portals between New Tristram and the road outside work both ways, and the northwest gate is open (#252).
- Town Portal takes you back to the town of the act you are in (#252).

### Known issues

- A yellow ring can stay on the ground after some unique monsters die (#243).
- Monster density and elite numbers still differ from the live game (#222).

### For developers

- Test servers can drive and record the real game client, which is how most of these fixes were checked. The old client scripts are gone (#253).

---

# Patch 2.0.0

*December 21, 2026*

### Code quality and modernization

- Removed redundant comments and dead commented-out code across the server and tests, keeping only high-signal protocol and concurrency notes.
- Standardized all remaining code, `#region` labels, log messages, and filenames to English.
- Resolved all C# compiler and NuGet package warnings, centralized build and package management (`Directory.Build.props`, `Directory.Packages.props`, `tests/Blizzless-Tests.sln`), added `.editorconfig`, [CONTRIBUTING.md](CONTRIBUTING.md), and [AGENTS.md](AGENTS.md).
- Replaced legacy dependencies with stdlib/modern equivalents: `DotNetty` with a native `TcpListener`/`SslStream`/WebSocket `BNetServer`, `Nini` with `IniDocument`, `WatsonTcp` with direct in-process `IBattleBackend`/`IGameServerBackend` dispatch, runtime Roslyn compilation of scripted attributes with `System.Linq.Expressions`, `Newtonsoft.Json` with `System.Text.Json` in the server's own code, vendored JZlib and `SharpZipLib` with `System.IO.Compression`, `EntityFrameworkCore.Sqlite` with `Microsoft.Data.Sqlite`, and dropped the unused vendored DLLs (`CrystalMpq`, `Gibbed.IO`, `PowerCollections`, old `NHibernate`/`FluentNHibernate` copies). Startup/shutdown sleeps are gone, and configuration and databases can be isolated per process (`DIIIS_CONFIG_DIR`, `DIIIS_DB_*`).
- Upgraded `Npgsql` 7.0.10 → 10.0.4, `NHibernate` 5.5.4 → 5.7.1, `FluentNHibernate` 3.1.0 → 3.5.0, `Spectre.Console` 0.46.0 → 0.57.2 and `Discord.Net` 3.9.0 → 3.20.2. The optional Discord bot (`[Discord]` section in `config.ini`, off by default) is kept as is.
- Refactored the DRLG world generator with explicit grid collision tracking and cap selection, hardened `BNetTransport` FIFO packet ordering and `BNetServer` HTTP-to-WebSocket handoff, and removed private-field reflection across 16 `HeadlessPlay` test files.

### Concurrency and performance

- Replaced 41 broken locks on transient `GameAccount.DBGameAccount` queries with a per-account `GameAccount.DbLock`.
- Collapsed `Inventory.UpdateCurrencies()` from 17 separate PostgreSQL queries per call down to 1.
- Published Act I quest handoffs once without duplicate objectives, fixed `InventoryGridModel.Resize` orphaned cell cleanup, fixed `GenerationStallChecks` reset ordering, and hoisted monster scaling and multi-level stat/world refreshes out of inner loops.

### Formal verification and testing

- Added `tests/TlaCs` (C# TLA+ model checker, deterministic `.tla`/`.cfg` transpiler, and JSONL trace validator) and `tests/FormalProofs` covering 7 production state machines (`RiftLifecycle`, `PartyVote`, `PlayerSlot`, `QuestVisibilityAndLock`, `ChanneledSkill`, `ChannelMembership`, `InventoryGrid`) plus 8 `CsCheck` property-based suites.
- Added `ServerTrace` live trace replay (`CHECK_TRACES=1`) and checksum-pinned TLC cross-checking (`tools/tla-check.sh`) in GitHub Actions CI.
- Isolated `tools/check.sh` (`fast`, `ci`, `play`) with disposable PostgreSQL 17 containers, temporary configs, `flock`-coordinated port blocks, scenario selection, and timing reports (`CHECK_TIMINGS=1`).
- Added `tools/check.sh full`, which runs every `HeadlessPlay` scenario across parallel isolated containers (`CHECK_JOBS`, default 2, max 4) as the pre-release gate.
- Added repeatable packet fragmentation tests, `act1handoff`, fresh party rejoin notifications, and two-way waypoint inventory checks.

### Contributor workflow

- Pull requests now target `dev`: a CI policy check blocks other PRs into `main`, and a PR template lists the checks to run.
- `tools/review-pr.sh <PR#>` test-merges a pull request onto `dev` in a disposable worktree, runs `tools/check.sh` and prints a verification report.
- The Release workflow publishes tags such as `v2.0.0-rc.1` as pre-releases, using the `# Patch 2.0.0` notes. Stable tags must be on `main` and pass `tools/check.sh ci` before building, and each release ships a `SHA256SUMS.txt` next to its archives.
- Issue forms for retail-parity bugs, general bugs and feature requests, and Dependabot updates for NuGet, GitHub Actions and Docker targeting `dev`.
- Opt-in shared Git hooks (`git config core.hooksPath .githooks`) block AI `Co-Authored-By` lines and accidental pushes to `main`.
- `tools/client-harness/` is the single copy of the real-client scripts (`d3c`, `d3pilot`, `d3redeploy`).
- Added [docs/retail-parity.md](docs/retail-parity.md): the data-driven mechanisms behind recurring retail-parity bugs (triggered conversations, hero callouts, conversation eligibility, quest ranges, scripted encounters, interaction locks) and the Act I opening beats pinned from retail footage, plus a retail-parity section in [AGENTS.md](AGENTS.md).

---

# Patch 1.8.0

*December 20, 2026*

### Campaign

- Quest followers catch up in short movement steps and adjust course as the hero moves. They can resume following when a combat target dies or leaves the world.
- In Act V, the Westmarch quest now hides both Mystic variants when the scene ends. Previously it hid the same variant twice.

### Testing

- HeadlessPlay and the local client harness can record what each hero sees. The campaign audit checks for duplicate or missing NPCs, stuck followers, abrupt movement and missing story actions.
- Two-player checks cover follower replacement, movement and dismissal across Acts I–V, plus Adria's appearances in the Act III armory.
- The new solo Act I runner records each quest transition and checks the Rescue Cain scenes. Autoplay recognizes completed one-time triggers, so it can leave the Cathedral Garden after Cain's walk.

A fresh assisted solo hero completed all ten Act I quests and reached Act II in 27.4 minutes. The audit found no issues in 6,564 samples. Testing in Acts II–V covered selected scenarios.

---

# Patch 1.7.0

*December 20, 2026*

Act I story, NPC conversation, and visibility fixes following Patch 1.6.1.

- The people of New Tristram talk as on live: each has their own conversations (the villagers outside gossip, the one in the inn tells of Tristram's families), they call out once when you come near, a click plays their line or opens a menu with only titled topics, and the icon over them shows for each hero only what that hero hasn't heard (#216).
- Act I's rescue of Deckard Cain plays as on live: one Leah walks and fights at your side to the Old Ruins gate and through your waypoint trips, Captain Daltyn and his Risen attack in Adria's cellar while she goes to her mother's book, the ledge scene with Cain, the collapsing bridge and Leoric's ghost plays in order and can be skipped, and Cain opens the bookshelf passage, walks to the waypoint and takes his place in town. Story characters no longer linger, double up or stay invisible when the quest moves on (#220).

# Patch 1.6.1

*December 19, 2026*

QA polish and stability fixes following Patch 1.6.0.

- The Challenge Hub no longer keeps an empty 0% progress bar and the weekly quest's bonus line on the tracker after you come back from a rift, and the Set Dungeon "Continue?" window closes by itself when its 60 seconds run out instead of staying up with an OK that does nothing (#206).
- Your hero's elemental resistances include Intelligence and all-resistance as soon as you join a game, instead of only after the next gear change (#203).
- After enchanting an item at the Mystic, its tooltip shows the value you picked instead of a different roll, and only the enchanted property can be enchanted again, as on live (#202).
- The game no longer slows down the longer you play in New Tristram's fields: Electrified, Molten and Missile Dampening elites far from any hero no longer leave thousands of bolts, fire trails and bubbles behind (#204).
- In public games, a party member who followed the leader in and is promoted to guide now gets Promote to Party Guide, Join Game no longer fails with code 300005 after leaving one, and a third player joining Adventure Mode no longer reshuffles the crypt portals (#205).
- Earning achievements no longer causes a rare error when the game or your profile reads them at the same moment (#207).

# Patch 1.6.0

*December 19, 2026*

All 34 previously unanswered 2.8.0 client game messages now have server handlers (#165), alongside Set Dungeons, Challenge Rifts, the Altar of Rites, and combat/world fixes.

- Gates, bridges and shields that nothing could open are no longer shown shut where your hero could not click them: among others the crypt's Udder Chaos gates, Zoltun Kulle's sand bridges, the Fortress prison shields and a lowering door in rift crypts (#188).
- Reflects Damage now deals back 60% of the elite's own minimum damage per hit, as in the game data, instead of a quarter of your hit capped at a tenth of your life; its shield takes 1 second to rise, lasts 4 seconds and comes back every 9 to 12 seconds (#168).
- Party votes work: a Greater Rift now invites everyone, who can accept, empower, decline or pay a keystone to join late; declining a boss fight at its start, Vote Kick and Promote to Party Guide do what they say (#182).
- The Mystic now offers the old property and two new rolls and enchants the one you pick; artisans offer Identify All while you carry unidentified items, the Dye tab lists every dye, and dropping part of a stack on the ground works (#183).
- Moving while something else moves you or a monster beside you (a teleport, a knockback, a party member) can no longer lose track of where you stand, which made that move fail and could leave a hero or monster out of reach of skills and area effects (#190).
- The NPC menu's portrait buttons talk to an NPC and open a vendor's shop, its act travel moves the campaign to that act, End Game leaves the game, Summon vanity pet brings your pet back, Dismiss helper sends a follower away, an item dropped on a party member's portrait asks to trade, and opening a menu in a solo game pauses the game until it closes (#184).
- Set Dungeons are playable, all 28 of them: wear a full class set, use its totem, go in alone or invite your party, and clear its kills and two objectives for the basic tier or mastery, with their achievements. On the way, Plague of Toads deals damage again and a demon hunter keeps at most 2 sentries, 3 with Custom Engineering (#185).
- Hexmaze rift floors no longer have stretches of maze nobody can walk into: every monster on them can now be reached, and so can the way to the next floor (#189).
- Challenge Rifts work: pick the mode once you have finished a solo Greater Rift, and play the week's ready-made hero, with its own gear, skills and Paragon, through a rift that is the same for everyone and every attempt. The obelisk starts a run, the clock shows the time to beat, and the first win each week hands the Challenge Rift cache to the hero you came in with, in its backpack the next time it plays. Your own hero is left as it was. Seven builds, one per class, change every Tuesday (#186).
- The Altar of Rites stands in New Tristram and its 26 seals can be unlocked with the original offerings, for all heroes of the account; Orek can close your Greater Rift, and `!openworld reset` starts Adventure Mode afresh with new bounties, with the Game Reset window and countdown the party gets for it (#187).

# Patch 1.5.2

*December 18, 2026*

- A hardcore hero that dies is now saved as dead with its time of death, so it can be archived and shows in the Hall of Fallen Heroes (#162).
- A party member who joins an Adventure Mode game and stands still now shows to friends as being in the game instead of "In Menus" (#169).
- Westmarch's iron gates in rifts stand open on screen too, so they no longer stop you at a gate nobody can open (#160).
- The floor of a Greater Rift now shows on the HUD as "Greater Rift Floor 1" instead of "Floor -1" (#158).
- The Adventure Mode Gardens of Hope 2nd and 3rd Tiers now generate: their waypoints work, and their portals lead from the 1st Tier through both to the Crystal Arch and back (#161).
- The Recent Players list and the notes you write on friends are now stored in the database, so they are still there after the server restarts; removing a friend also removes the note (#163).
- A hero reborn into the season now starts without its old equipment, backpack and follower gear, with only the class starter gear, as on live (#164).

# Patch 1.5.1

*December 18, 2026*

- In a Greater Rift, reviving at the corpse no longer uses up corpse charges, so the death screen's revive buttons stay available after many deaths (#157).
- The elite affix check measures game updates during combat and excludes time spent waiting for the test to set up each encounter (#166).
- The Act I bot check no longer gives up on the walk to Adria's cellar when a Vortex pack pulls the hero off the road more than once (#159).

# Patch 1.5.0

*December 16, 2026*

The level-70 endgame, the client buttons that did nothing, and a smoother server. Every change has a headless bot check, and the endgame was played on two real 2.8.0 clients.

## Greater Rifts and the Endgame

- **Greater Rifts work solo and in a party.** Opening one takes a keystone from each member (empowered rifts also take the gold), the timer runs, monsters scale with the tier, the guardian drops gear by tier (up to 12 items), and the results screen shows success or failure. A rift that runs out of time gives no Urshi.
- **Urshi upgrades with live's success chance**: 100% when the cleared tier is 10 or more above the gem's rank, down to 1% far below it. A failed roll spends the attempt and the client shows the failure. You get 3 attempts, plus one for a deathless clear and one for an empowered rift; gems stop at their maximum rank.
- Each hero keeps their best solo Greater Rift and the tiers they have unlocked.
- Urshi's panel and the gem's tooltip show the new rank right after an upgrade; a gem picked up in town stayed at Rank 0 on screen although the upgrade was saved.
- The Greater Rift's way out opens next to Urshi instead of under her, so it can be clicked.
- The rift screen showed "Rift Difficulty 1,094,713,345" instead of the tier.
- **Empowered Greater Rifts work with the real client:** the Empower Rift box now charges its gold and gives the extra Urshi attempt (the server looked for the choice in the wrong place).
- **The obelisk says why it won't open a Greater Rift** (a party member below 70, a missing keystone, a locked tier or not enough gold for an empowered rift), where Accept used to do nothing.
- The profile counts Nephalem and Greater Rifts completed (it showed "--"), and every hero of the account shows the new Paragon level right away instead of after a server restart.
- **Paragon:** experience past level 70 turns into Paragon levels (several at once, and very large grants), and the points arrive right away.
- **Every difficulty from Normal to Torment XVI** scales monsters, experience and gold from the game's tables, applies to monsters spawned after a change in game, and unlocks like live (Torment VI before 70, XVI at 70). Death's Breath drops from level 61.
- Kadala sells every slot at level 70, including the Necromancer's phylactery; legendaries roll for your class most of the time.
- GM accounts: `./d3off account level <login> user|tester|gm` (harness), and `!levelup` works for GMs.

## Buttons That Now Work

- **The armory:** save, rename, clear and equip loadouts (ten per hero), with the tab icon. Equipping puts the saved gear, skills, passives, cube powers and potion back on. Loadouts are kept between sessions.
- **Cosmetics** (Shop > Collection, in the lobby and in a game): wings, pennants, pets and portrait frames are worn, shown to everyone in the game, kept, and taken off again. Pets now actually follow the hero, and the Collection is no longer empty inside a game. The portrait frame shows on the in-game portrait too, for you and your party, and changes as soon as you equip or remove it; the hero's own face no longer turns into a random object there.
- Dragging a skill onto another button swaps them for good; two quick skill changes no longer overwrite each other.
- A potion dropped on the potion button stays there, after rejoining and after a server restart; a loadout with the default potion shows it instead of a missing icon.
- Clicking away while casting Town Portal or a banner cancels the cast.
- Paragon Reset refunds only the tab you are on.
- With the packet dump on, a few client requests were dropped; they no longer are.
- `docs/client-message-coverage.md` lists all 203 messages the client can send and what the server does with each.

## Battle.net Side

- **Heroes:** deleted heroes leave the hero list and can be restored (a restored hero showed as "Invalid"); rename and season rebirth work; profiles show real fallen and hardcore counts.
- **Resume Game keeps the hero in Adventure Mode** after a server restart; a new hero came back in Campaign Act V. Adventure games no longer overwrite the hero's campaign quest, which showed "!!Missing!!" in Game Settings.
- **Friends see you "In Game"** while you play in someone else's game, instead of "In Menus".
- **Friends and chat:** whispering an offline or blocking player gets an answer right away instead of hanging ("That player is offline."); block and recent players work; friend notes are kept (until a restart).
- **Report player** saves a report, with the comment you typed.
- **Party:** invite requests, promotion, and a chosen quest in the party's game settings are kept; leadership only passes to a connected member. When one of two members logs out, the other stays in the game instead of being sent to the menu.
- **Clans and communities:** create, invite, roster, message of the day, news, ranks and leaving.
- All 80 hero, profile and settings requests the client can send have a handler. `docs/bgs-coverage.md` lists them.

## Stability and Performance

- **No more pause when a new level loads.** A new rift floor or dungeon froze the game for up to 0.9 s; levels are now built in the background and the monsters of far scenes arrive over a few ticks. The worst tick is now under 100 ms.
- **Elite monsters:** the number of affixes follows the monster's level, the picks follow the 2.8.0 table, Illusionist clones give no loot or progress, and Reflects Damage and Molten's death blast hurt (they did 0).
- **An item picked up while still flying** (by a pet or the potion pickup) was also put back on the ground and lost its owner, so it could be duplicated and saving it failed. It now stays where it went.
- A game closing while a follower or player left could throw; buffs of removed monsters no longer run.
- **Client crashes fixed:** the Orbiter elite's orbs crashed the client (this was the crash in Greater Rifts), and so did a Vortex or Wormhole elite pulling the hero twice.
- A death to a rare elite names it instead of "!! MISSING RARE NAME!!".
- An account's achievements reloaded at login could be read half-loaded by another thread and show as empty.
- A login can no longer crash the server: mixed-case logins work, a login shared by two accounts is refused, a stale ticket gets a clean error, and a failing request is caught.
- **AFK kick:** during an open rift, an idle party member is kept while another member plays. `AfkTimeoutSeconds = 0` turns the kick off.

## Tools

- `d3pilot` hunts by walking distance, skips monsters it can't reach, walks over progress orbs, and `d3pilot N HERO rift` clears a rift floor by floor until the guardian dies. The pilot endpoint reports the rift's state.
- The CascLib read-only patch from upstream also applies on Linux.
- GM commands: `!spawn elite <affix>` spawns an elite pack with that affix; `!powerful` gives a large finite damage (it showed NaN); `!item` drops can be picked up in a party.
- `d3redeploy` can deploy another server checkout (`D3SRC`) and name the leader's hero (`D3HERO`); `d3off account` commands write to the server's own account database.

## Known Issues

- A Greater Rift's floor shows as "GREATER RIFT FLOOR -1" (#158).
- After several deaths in a Greater Rift, the revive buttons can stay greyed; leave the game to get out (#157).
- The extra Urshi attempt of an empowered rift and the profile's rift counts are checked by the bots, not yet on the real client (#167).
- Recent players and friend notes are lost when the server restarts (#163); hardcore deaths are not saved (#162); season rebirth keeps the gear (#164).

---

# Patch 1.4.0

*December 12, 2026*

Rifts you can always finish, crafting that does what it shows, and a lighter server. Each rift fix was found by playing rifts on two real 2.8.0 clients; the bots open a rift on all seven rift maps and check every one.

## Rifts

- **A first floor that ends in a dungeon stone leads to the second floor.** On the ice caves, crypt and corrupted spire maps, the stone at the end of the first floor took you back to town, so the rift couldn't be finished (#151).
- **Clearing the last floor brings the guardian.** If you skipped most of the first floor, the bar could stop around 98% with nothing left to kill on the second. Killing the last monster of the last floor now summons the guardian (#152).
- **The blue portals in Westmarch's fenced squares carry you through.** They did nothing, so a party that walked into one of those squares was stuck (#154).
- On the Zoltun ruins map, an always-open gate no longer hides the portal to the second floor (#155).
- The hexmaze no longer spawns 20 of Eirena's campaign voice-over triggers as monsters out of reach past the map's edge (#156).
- Seven spawn-table entries named monsters that don't exist in the game data; Westmarch rifts logged errors for them (#153).

## Rifts in a Party

- **The guardian appears beside the party,** next to whoever finished the rift. It used to spawn at the leader's position, even when the leader was in town (#142).
- A Greater Rift with two players ends once: the second player no longer crashes the timer or gets a second Urshi and exit portal (#142).
- Kills on a rift's second floor count toward progress (#143).
- Closing a rift grants the bonus experience its reward screen shows, and every member gets their own platinum and achievements (#144).

## Crafting and Items

- **Kadala gambles at any level.** A mystery item with no base in your level range (shoulders at level 1, an orb at 20) used to take your Blood Shards and give nothing; she now picks a base a little higher, and never charges without an item (#145).
- Necromancer phylacteries can be gambled and drop as non-legendary items again (#146).
- **A Mystic reroll takes off exactly what the old property gave.** Rerolling used to leave part of the old value behind for good (Thorns 260 became 26, Vitality 211 became -1), and could add a property the item already had (#148). Items made before this update keep the old behaviour, but no stat goes below zero.
- **Urshi only upgrades a legendary gem when you have an attempt left.** She upgraded whatever the client asked for. Every upgrade still succeeds; there is no success chance as on live.
- Soul Shards no longer drop as random magic items from level 1 (#149).
- Opening a Horadric Cache shows the right Death's Breath and crafting material counts right away (#150).
- Fixed a formula error that divided by zero for some item properties (#147).

## Performance

- **The server loads the game data in about 4 seconds instead of 13**, and uses about 770 MB after loading instead of 1.5 GB.
- With two players idle in town, the server's memory fell from 2.6 GB to 1.6 GB.
- Opening the first rift after a start froze the game for up to a second; it now takes about a tenth of that.
- The server keeps only its newest 20 log folders (`[Logging] KeepSessions`, 0 keeps all). With the packet dump on, a folder grew about 330 MB per hour of play, and nothing removed them.

## Tools

- The debug pilot (`PilotDebug = true`) can list monsters beyond 60 units with `mr=RADIUS`.
- New bot scenarios: `riftparty`, `riftfloors` (all seven rift maps) and `crafting` (salvage, Kadala, Mystic, Jeweler, Horadric Caches, Urshi).

---

# Patch 1.3.0

*December 11, 2026*

Party trading, an honest character sheet and armor that counts. These fixes were tested on two real 2.8.0 clients in a party, and the bots ran 29 scenarios with no failures.

## Parties

- **You can trade with a party member.** Right-click their portrait and pick **Trade**: the window opens for both of you, each side offers up to five items from the backpack, and the swap happens once both accept. Cancelling, changing area or leaving the game closes the window for both, and nothing changes hands. Account-bound items can't be offered, and gold trading stays disabled, as the client shows (#135).
- **The boss vote handles a decline.** When a party member declines to enter a boss fight, the players who accepted are asked whether to continue without them, as on retail: Continue takes only them in, Cancel closes the vote, and a vote everyone declines closes for all. Declining used to do nothing, and the window stayed open.

## Character Sheet and Profile

- **Equipped armor now counts.** Armor on your gear used to add nothing to your Armor, Toughness or the damage you take (#138).
- **Critical hits show correctly.** The sheet showed 0% Critical Hit Chance and +100% Critical Hit Damage; it now shows your real chance and +50%. The damage a crit deals is unchanged (#139).
- **Dual wielding shows the right attack speed.** With a weapon in each hand, Attacks per Second showed the two weapons' speeds added together (#140).
- **The hero profile shows real Damage, Toughness and Recovery,** worked out the way the character sheet does, as well as your monster and elite kills. They used to be placeholders (#136).
- A hero's profile now shows the Strength, Dexterity, Intelligence and Vitality from the character sheet. It showed only the bonuses from gear, and 0 for a hero whose gear had never changed.

## AFK

- Trading, managing your inventory or stash, shopping and using the menus now count as activity. A player doing any of these without walking was kicked after 15 minutes (#141).

## Worlds

- The Hidden Camp no longer has an unclickable test wardrobe (#137).

## Adventure Mode

- **The Skeleton King fight works.** The throne room gate opens, the crypt holds one throne instead of two, using it raises one Skeleton King, and the exit portal behind the throne opens once he dies. Adventure Mode no longer shows campaign actors whose quest step is over (#122).

## Menus

- **Raise Difficulty and Lower Difficulty work from the game menu.** Both buttons were always greyed out, with "Difficulty Changing Disabled while an Echoing Nightmare is Active": the server told the client an Echoing Nightmare was running.

## Items

- Broken weapons no longer leave a dual-wielding hero with negative damage, and repairing or breaking gear now updates the hero's stats right away.
- Vendors now charge what the client shows. An item sells for 4% of its value, and buying it back costs what it sold for; it used to cost the full price. Repair All and Repair Equipped charge the repair window's price, and the single-item repair slot works.

## Server

- Fixed an error when a hero entered a boss world, such as the Skeleton King's, at a spot outside every scene.

## Documentation and Tools

- `docs/native-ui-audit.md` now covers vendors, artisans, the game menu, the portrait menu and the boss vote.
- `tools/protocol` can snapshot a running client on Linux (Wine or Proton) for the protocol dumper.
- The debug pilot (`PilotDebug = true`) can dump a hero's attributes with `attrs=Name,...`.

---

# Patch 1.2.0

*December 9, 2026*

Parties, friends and the in-game menus now work the way the 2.8.0 client expects. These fixes were tested on two real clients in a party, and Act I was played from two new heroes into Act II with no GM commands.

## Parties

- **Party invites work natively.** Inviting a friend, accepting, following the leader into their game and party chat now work from the client's own buttons (#121).
- Party members now enter the leader's game right away instead of after a 6-second wait (#123).
- The party leader can now pull a new member into a game in progress. Members who join the party after the leader enters a game can now see and join that game (#119).
- **Leave Game** now keeps you in the party, and **Resume Game** takes you back to the party's game (#118, #123).
- A member who disconnects now leaves the party. Before, a kicked leader left a ghost party that both accounts had to log out of (#132).
- Party portraits now show a member's new level when they level up.
- Other players now see one "has left the game" message, not a second "[Unknown] has left the game".
- In a party, each hero now speaks their own lines in conversations. The second player used to hear the leader's voice and name.
- **Teleport to Player** on a party portrait now works (#120).

## Friends

- **Add Friend** now works with a BattleTag (#113).
- A removed friend can now be added again, and a friend invitation can now be revoked (#117).

## Games and Menus

- **Resume Game** now starts from the hero's own save, not from the act and quest another hero last left in Game Settings (#125).
- **Make Game Public** now opens a running game to matchmaking (#114).
- **Reset Quests** now works on the 2.8.0 client (#112).
- **Leave Game** now completes even after a repeated logout (#115).
- The hero menu now shows the next quest after you finish one. It used to show Act V until the next save (#133).
- Your campaign status shows from the first step of Act I, not "In Menus" (#124).
- Saving a banner design in game now keeps it, and clicking a banner now opens the customizer only for your own.
- The waypoint map now marks the waypoint you're standing at, not always New Tristram's.
- Play time is now saved every 5 minutes, so a server restart or crash no longer loses it (#127).

## AFK

- A hero idle for 15 minutes now goes back to the hero menu with "Removed from game" and stays in the party. The client used to close, or show a version mismatch message (#131).
- Fighting in place now counts as activity, so you're no longer kicked mid-fight.
- Players joining a game older than 15 minutes are no longer kicked while loading (#116).
- The timeout is `AfkTimeoutSeconds` in `config.ini` (900 by default).

## Quests

- **Travelling to Act II works.** Accepting the Caravan Leader's offer used to disconnect both players with "The game assets between the client and the server don't match". The act change is now also saved right away.
- **The Imprisoned Angel:** The Halls of Agony no longer have red portals that skip to the Butcher, past the boss vote.
- Stand-in speakers no longer stay in the world after a conversation, and resuming a game no longer replays Cain's line about the fallen star (#130).
- The arrival buff now ends 30 seconds after each load. After a world change it used to never end.

## Worlds and Monsters

- Scenes no longer place the same object more than once. New Tristram's crypt entrances had every portal three times (#128).
- Melee monsters now stop at your edge instead of standing inside your hero.

## Items

- Fixed a crash when an item rolled more sockets than its type allows.

## Server

- Fixed a crash when the web login received a burst of connections.
- Messages from the client the server doesn't handle are now logged.

## Documentation

- Removed outdated docs: the October Wizard audits, the combat lag investigation, the commands list, the world settings page, the item naming guide and the report form. In game, `!commands` lists the GM commands.
- `docs/native-ui-audit.md` lists every client menu and button checked against the server, with results.

---

# Patch 1.1.0

*December 3, 2026*

## Friends

- **Status lines are back.** Your friends list now shows what each friend is doing, as the game showed it on Battle.net: "Torment I - Act I - The Fallen Star", "Master - In Town", "Torment VI - Nephalem Rift" or "Greater Rift Level 70", next to their hero. The server now hands out the text for these lines, which Blizzard no longer serves (#107).
- A friend who logs in after you now sees your current status right away, not only when it next changes.

---

# Patch 1.0.0

*December 2, 2026*

The first Blizzless Extended release: Diablo III's latest client, 2.8.0.99920, on your own server, on Linux, Windows or Docker, with the whole campaign playable from start to finish.

## Before You Update

- The bundled 2.7.4 game data has been removed. The server needs your Diablo III install; set `GameDataPath` in `config.ini` if it doesn't find it.
- The web login has moved from port 83 to 8083. If you changed the `[REST]` port in `config.ini`, check it.

## General

- **Linux support.** The server now runs natively on Linux. `dotnet publish` builds the CascLib library from source on first build.
- **Docker support.** `docker compose up -d --build` now runs the whole server and its database, reading the game from the folder set in `.env`.
- **New Linux launcher.** `play.sh` trusts the server's certificate in the system store that Wine and Proton read, and points the game at the server only while it runs. It's the Linux counterpart of `play.bat`.
- Any `config.ini` setting can now be set with an environment variable named `DIIIS_<SECTION>_<KEY>`.
- The databases can now be set up in one step on any PostgreSQL, including on Windows, with `db/initdb/dump.sql`.
- The web login now listens on port 8083 instead of 83, so the server doesn't need root on Linux.
- The bundled 2.7.4 game archives (430 MB) and their asset name lists have been removed. They were never used with the 2.8.0 client. Without game data, the server now stops and says where to set it.
- Logins now work whatever the case of the email you type. An account created with an upper-case letter could never log in (#39).
- Linux, Windows and Docker builds are now made automatically for each change.

## Achievements

- **The Achievements panel is now filled in.** The server now hands the 2.8.0 client the achievements, rich presence and chat filter files it downloads. The client previously had no address to download them from (#104).
- Bounty achievements now count up correctly (#23).

## Quests

> **Developer's Note:** Upstream's quest scripts could get stuck in many places, with no way to finish the act. We built a bot that plays the campaign by itself, reading each quest's objectives the way the game does. It now plays all five acts, and almost every fix below is a place where it got stuck.

**General**

- Campaign games started from the game client now run as campaign games. Every game used to start in Bounties mode, so campaign cutscenes such as Cain's intro never played (#31).
- A saved game now resumes at the next step you can play. Resuming at a finished quest step could replay the rest of the act (#49).
- Quest markers on the map now show every objective of a step: objects to use, people to talk to, and the way into an area, even one behind a closed door. Up to eight markers can show at once (#84).
- Opening a door now reveals every portal behind it, including for a player standing still next to it (#61, #64, #101).
- An error in an area's scripted event no longer stops the quest step that set it up (#82, #83).

**Act I**

- Fixed an issue where the Tristram gate waves would not start in a game created at that quest step (#43).
- Fixed an issue where the Tristram Inn fight would not start (#45).
- Fixed an issue where the Old Tristram waypoint would not complete its objective (#47, #48).
- **Rescue Cain:** Cain's skeleton now always spawns, Leah now appears in Adria's cellar after Captain Daltyn dies, and loading a save mid-quest no longer breaks the step (#58, #59, #63).
- **A Shattered Crown:** New Tristram's north-west gate now stays locked until the quest asks for it. Opening it early made the quest impossible to finish (#76).
- **A Shattered Crown:** The blacksmith's cellar now loads from its door in town (#64).
- The Blacksmith, Jeweler and Mystic are now unlocked for players who join a game after their quest. Haedrig used to hide from them, so the crown couldn't be turned in (#69).
- The red portal from the Halls of Agony to the Butcher's lair now works (#77).
- The Cathedral Level 1 portal from the ruins now always lands at the entrance instead of in a dead end (#32).
- Resuming a save after the Spider Queen now opens the Southern Highlands waypoint. The Highlands were unreachable on foot (#81).

**Act II**

- **Shadows in the Desert:** The Enchantress is now visible, so you can talk to her and continue the quest.
- **The Road to Alcarnus:** Walking or taking a waypoint back to camp now completes the step, not only a Town Portal.
- **The Scouring of Caldeum:** The evacuation of Caldeum now ends when Asheara's conversation ends. It waited for refugees who never spawned.
- **Blood and Sand:** The Waterlogged Passage now opens (#82). The Ancient Waterway's levers and grate now work, and the Western Channel's ladders lead somewhere (#84, #87).
- **Lord of Lies:** Fixed five issues that could prevent the fight with Belial from starting (#95, #96, #98, #100, #101):
  - The palace gate now always shows the portal to his room.
  - His cutscene no longer waits on a hidden copy of the boy emperor.
  - The boy emperor can no longer be killed before the cutscene.
  - Snakemen killed elsewhere, even in Caldeum, no longer start his second stage.
  - Adria and Leah no longer break the room's opening event.
- Fixed a crash when entering the Stinging Winds random cellar (#93).

**Act III and Act IV**

- The cutscenes in Adria's tower and Belial's room now play, and no longer use a full CPU core while waiting for you.
- **Gardens of Hope:** Killing the hellrift corruption now always opens the rift to Hell. It was a 10% chance. Only the second demonic rift now counts for the "find another rift" step.
- **Gardens of Hope:** Fixed an issue where killing the unique demon at the Crystal Colonnade portal too early made Act IV impossible to finish (#97).

**Act V**

- A game saved in the Survivors' Enclave now resumes there, without replaying the intro (#73).
- The street to Westmarch's giant iron door is now walkable in every layout.
- The soldiers that the battering ram step waits for now spawn (#92).
- **Souls of the Dead:** Melee attacks can now hit the Master Soul Crucible from the edge of its pit, as the client allows (#90).
- After defeating Adria, talking to Lorath now ends the step instead of breaking the act (#91).
- The Wortham ferryman now keeps his crossing during the attack on Wortham. Leaving during the attack could lock you out (#102).

## Adventure Mode

- Nephalem and Greater Rifts now always have an entrance. Some crypt layouts had none, so the rift portal did nothing (#19).
- Map waypoints now work after you switch acts on the world map, and in worlds with no waypoint (#74).
- Torment VII to XVI now drop proper loot and blood shards (see [Items](#items)).

## Worlds and Dungeons

- **Six optional dungeons are now open.** The installed game has no layout data for the Act V bog caves, the Portal Roulette worlds and some Act II cellars, so their entrances did nothing. They're now built from their own tiles, filled with monsters, and their exits lead back to where you came in (#99).
- Random dungeons that use tiles missing from the game now fail cleanly instead of crashing, and no longer send you into an empty world (#80).
- The ladders out of the Path to Corvus dead ends now lead back to the Blood Marsh (#35).
- Monster packs, uniques and treasure goblins now spawn on walkable ground at the right height, not inside the floor or stacked on each other (#38).
- The last Act IV vendor area now shows on the minimap (#23).

## Multiplayer

- Up to four players per game. A fifth player now gets the "game full" message instead of being disconnected with no reason (#6).
- Monster health now scales with the number of players as they join and leave (#2, #5).
- Players who leave and rejoin now get their slot back, and two players joining at once can no longer take the same slot (#1).
- A player whose join fails is now dropped cleanly (#3, #4).
- Monsters and objects now appear reliably for every player in a game (#7).
- Games now tell the client the right port to connect to, so games from matchmaking and party invites connect.

## Items

- **Torment VII to XVI** now use Torment VI's item quality and blood shard tables. Every drop above Torment VI was a common item, and elites dropped no blood shards (#18).
- The Mystic now charges the enchanting cost and saves the rerolled item (#18).
- Crafting materials, bounty materials and keys you pick up now count their whole stack (#35).
- Gold above 2,147,483,647 is now kept (#34).
- Items can now only be equipped in the slots they belong in. A shield could go on your wrists and a belt on a finger (#103).

## Classes and Combat

**Barbarian**

- Attack speed from buffs such as Frenzy, auras and passives is no longer lost when you change gear. Heroes could end up attacking slower than with no buff at all (#18).
- Fixed an error on every Revenge cast.

**Monk**

- The Guardian's Path now applies to the right Monk loadout.

**Necromancer**

- Command Golem now uses its 45-second cooldown for every rune. It was 5 seconds, and none with Bone Golem or Blood Golem (#35).
- Clicking repeatedly on a channelled skill such as Bone Spikes no longer attacks faster than holding it (#37).

**Followers**

- The Templar now attacks. He had no attack skill at all (#26).
- Followers' projectiles no longer cause errors when they hit.

**Monsters**

- Monster damage and health on Normal difficulty now match the game data.
- Monsters whose summon or suicide attack is missing from the game data no longer interrupt the game.

## Performance and Stability

- Quest progress is now saved in the background, so a slow database never holds up the game (#70).
- The server no longer uses a full CPU core when it runs without a console, such as in Docker or as a service (#79).
- The server console and log no longer stop updating after a while (#89).

## GM Commands

- `!tp <worldSno> [x y]` now teleports like a portal, with a loading screen and the area's quest triggers, and lands on the nearest walkable spot.
- New: `!encounter <snoBossEncounter>` offers a boss encounter the way its portal does.

## Testing Tools

> **Developer's Note:** These tools are why the quest list above is so long. Bots run the real server and play it the way a client does, so a bug found once stays fixed.

- **HeadlessPlay** ([guide](tests/HeadlessPlay/README.md)) runs the real game server with bot players: login, waypoints, parties, rejoining, combat, followers, rifts, inventory, side dungeons and more. A set of these checks runs before every release.
- **Autoplay** plays the campaign from the quest data: it kills, uses, talks and explores across portals, waypoints and teleport pads. It plays Act I to Act V, and a new hero finishes Act I in about 35 minutes. When it gets stuck, it writes a report of what it was looking for and what stood in the way (#75, #80).
- `tools/casc_probe` reads and compares game data outside the server.

---

# Patch 0.1.0: From Noxeramas' Fork

*October 2026*

These changes come from [Noxeramas' fork](https://github.com/Noxeramas/blizzless-diiis), which Blizzless Extended is built on. It moved the server to Diablo III's latest client, 2.8.0.99920.

## Before You Update

- Only the 2.8.0 client can connect. A 2.7.4 client no longer works.
- Paragon bonuses saved by the old .NET 7 build don't carry over.
- `bnetserver.p12` has been removed. The server generates its own certificate on first start.

## General

- **The server now runs the 2.8.0.99920 client.** It reads the game data of your installed Diablo III through CascLib, and finds the install by itself on Windows.
- Moved from .NET 7, which is out of support, to .NET 10.
- Updated DotNetty to 0.7.6 (the TLS handshake in 0.7.5 hangs on .NET 8 and later), NHibernate to 5.5.4 (earlier versions reject every entity on .NET 9, and 5.5.4 fixes a SQL injection advisory) and Npgsql to 7.0.10 (security advisory).
- Paragon bonuses are now saved as plain bytes. They used BinaryFormatter, which .NET 8 disables.

## Login and Privacy

- **The server now makes its own login certificate** on first start, signed by a local certificate authority whose key only exists in memory. The old bundled `bnetserver.p12` was the same for everyone, and its private key is public.
- `play.bat` trusts the certificate once and points the Battle.net login at the server while the game runs, then removes the redirect when the game closes. `play.bat -Undo` also removes the certificate.
- Telemetry and crash reports are now redirected too, so nothing from an offline session reaches Blizzard.
- The login server now logs the connection steps of a new client, to help when a new client version won't connect.

## Game Data and Protocol

- Game data readers have been updated for 2.8.0: item records, Paragon bonuses, game balance tables and cube recipes.
- The game folder only needs to be readable. CascLib asked for write access when it checked .build.info, so a read-only install fell back to the 2.7.4 MPQs. tools/build-casclib.ps1 now applies a small patch that opens those files read-only.
- 2.8.0's new game requests are now translated to the ones the server knows.
- Updated message layouts for hero state, game flags, saved quests and conversations, loadouts with four legendary power slots, loadout items and trickle updates.
- Fixed attribute encoding: narrow values are packed the way the client reads them, two attributes changed type, and eight attributes are no longer shifted twice.
- Unknown messages are now logged and skipped instead of being read as garbage.
- `tools/protocol` holds the scripts used to compare the client's message layouts and data formats with the server's.

## Performance

> **Developer's Note:** Most of the lag in fights came from the server, not the network. These changes make big pulls feel like live.

- Messages from the client no longer cancel the running game update. The client sends messages constantly while you move and fight, so most updates were being skipped.
- The game now updates every 50 ms instead of 100 ms, which halves the delay the loop adds.
- The Windows timer now runs at 1 ms, and game connections send packets right away.
- Logging is much lighter: the console keeps the last 100 rows, the log file is written in batches, packet dumps are only built when recorded, and a warning that was logged thousands of times is logged once.
- Fixed monsters freezing and the game lagging when you hit many monsters at once. Monster flinches no longer block the threads that handle your actions, and monsters no longer stay stuck in place after a second hit.
- Monsters no longer send a hit effect five times a second when nothing hits them. In a rift this was about 500 messages a second.
- **Teleport** now moves you right away instead of after 0.3 seconds. Wormhole's follow-up teleports keep their 0.3 seconds, as on live.
- **Arcane Torrent** now ticks with your attack speed, as on live: more attack speed means more, smaller hits for the same damage per second.
- The server now tracks walking monsters step by step. Monsters used to be 20 to 40 yards from where you saw them, so attacks landed elsewhere and area damage hit monsters that weren't near it on screen.
- **Energy Twister**'s damage now follows the tornado, and tornadoes keep moving instead of standing still for most of their duration.
- The server now logs how long your actions wait before they're handled.

## Bug Fixes

- Fixed being stuck on the loading screen. Vendors had nothing to stock and world generation crashed.
- Fixed a crash when going back to the local map.
- Fixed the first waypoint click on the map doing nothing.
- Fixed projectiles hitting only after they had passed their target.
- Fixed Ray of Frost aiming into the ground.
- Fixed loot and projectiles ending up inside the ground in outdoor areas.
- Item drops have their arc and sound again, and identifying an item has its animation and sound.
- "Select a Play Mode" no longer appears at every login. Account settings, options and hero settings are now saved.
- Tutorials no longer show with tutorials turned off, and ones you've seen no longer come back.
- Fixed the Ruins of Corvus waypoint sometimes not working until you restarted the game.
- The Ruins of Sescheron and the Eternal Woods now have monsters, including the Eternal Woods' uniques Kashyyk, Lap'yin, Deadeye and Quillflurry.
- Fixed errors and freezes when entering some areas, killing a bounty unique, breaking a container twice, and creating an item with no item definition.

## Crafting

- Crafting several items now makes as many as you asked for, pulling materials from your materials tab, backpack and stash, and stops when something runs out or your bags are full.
- Crafting a single item now works.
- Artisan workshops now show your artisan's real level, and training plays the right animation from level 10.
- Training an artisan to level 11 no longer costs an extra Death's Breath.

## Kadala

- **Kadala now gambles.** Nothing handled the request before.
- Blood shards you pick up now count right away.
- The phylactery is back in her stock.

## Kanai's Cube

> **Developer's Note:** Before this, only the cow level portal worked. Every other recipe either kept your items or gave you something for free.

- Recipes now come from the game's own recipe table.
- These recipes now work: Reforge Legendary, Upgrade Rare Item, Convert Set Item, crafting material conversion and the cow level portal.
- Rare helms, chests and belts can now be upgraded.
- A failed transmute now shows the game's error message, such as "Missing core ingredients.", and resets the cube.

## Loot

- **Smart Loot:** 85% of drops are now for your class, with your main stat. Drops used to ignore your class.
- **Legendaries now come from the game's own drop table.** Firebird's, Raekor's, Marauder's, Inna's, Akkhan's, the Necromancer sets and items like Nilfur's Boast now drop. Crafted sets and old item versions no longer do. The drop pool matches live, except one item where the installed game is a patch newer.
- Ancestors' Grace is now Hardcore-only, as on live. Season theme items don't drop, since there are no seasons.
- Six legendaries that DiIiS had disabled are back, because live drops them.
- Legendary affixes: fixed affixes are applied, primary and secondary counts are right, skill bonuses are for your class, tiers match the item level, and Cooldown Reduction and Area Damage roll again.
- Drops, Kadala and the cube now share the same item pool.
- Legendary stats now roll in live's ranges. They were a tier too low.
- **Ancient items:** 10% of level 70 legendary and set items are now Ancient, with live's higher stat ranges. Primal Ancients are not in yet.
- Cosmetic items with no stats, such as Conqueror's Shako and the Helm of the Hierarch, no longer drop or come from gambling.
- Level 70 magic and rare items now only use level 70 bases.
- Magic and rare items now always drop identified, and legendary and set items always drop unidentified, as on live. An existing `config.mods.json` keeps its old values: set `UnidentifiedDropChances` to 100 and 0 there.

## Legendary Powers

**Wizard**

- New equipped powers: Aquila Cuirass, Stone Gauntlets, Ice Climbers, Hergbrash's Binding, Ashnagarr's Blood Bracer, Stone of Jordan, Convention of Elements, Squirt's Necklace and Leoric's Crown, with their buff icons and combat meter labels. Ward capacity and channelled skill costs have been fixed. See the [legendary powers registry](docs/legendary-powers.md).
- **Etched Sigil:** Now casts its free Energy Twisters and adds its damage bonus, following channel ticks and attack speed breakpoints. See [Etched Sigil](docs/legendary-powers.md#energy-twister-items).
- **The Twisted Sword:** Now adds its Energy Twister damage bonus, with the three-stack cap, automatic Raging Storm and up to five merged casts. See [Twisted Sword](docs/legendary-powers.md#energy-twister-items).
- **Mantle of Channeling:** Now works for the three Wizard channelled skills. Also fixed: the Twisted Sword and Galvanizing Ward icons, Flame Ward's element and damage reduction, Arcane Torrent's damage ramp, Deflection's stacking shields, Wormhole's single follow-up, and Astral Presence and Audacity's values.
- **Valthek's Rebuke** and **Ranslor's Folly** now work, equipped or in the cube. See [Twister cube](docs/legendary-powers.md#energy-twister-items).

## Legendary Gems

- **Legacy of Dreams now works.** With no set bonus active, each legendary or set item you wear adds damage and damage reduction, and Ancient items count double from rank 25. It boosts your pets too. Other legendary gems don't do anything yet.
- Gem ranks are now saved. A socketed gem used to go back to rank 1 after a relog.
- Upgrading a gem socketed in equipped jewelry with Urshi now works.
- Greater Rift Guardians can now drop Legacy of Dreams.
- Removing gems from an equipped item now removes their bonuses right away.

## Combat Meter

- New [combat meter](docs/combat-meter.md) overlay for Windows: shows every hit the server calculates, outgoing and incoming, per player. Press F8 to show or hide it.

## GM Commands

- New: `!materials [count]` adds every crafting material.
- New: `!shards [count]` adds blood shards.
- New: `!lootpool <type> [class] [level]` lists which legendaries an item type can roll for a class.
- `!unlockart` now takes a level.
- `!item` now rolls an item's affixes for your class, and `!item <name> [amount] ancient` spawns Ancient legendaries.
- `!item <gem> rank <rank>` spawns a legendary gem at that rank, for example `!item Unique_Gem_023_x1 rank 99` for Legacy of Dreams.
