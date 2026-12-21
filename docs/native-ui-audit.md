# Native UI audit (real 2.8.0 client)

Every button and menu of the real client checked against this server. Each entry was clicked on a real
client (driven by the d3offline workspace's `tools/d3c`) with two accounts in a party, without `!commands`.

Legend: **OK** works natively · **BUG #n** filed · **FIXED #n / commit** fixed in this pass · **—** not tested yet.

## Login and main menu

| UI | Result |
| --- | --- |
| Login (account name, password, Login) | OK |
| Lost Connection (Code 1016) → OK, back to login | OK |
| Anniversary / season popup close (X) | OK |
| Start Game / Resume Game (leader) | FIXED #125 (703a70f): resumes the hero's own save |
| Game Settings → Campaign → choose act / quest | OK. A fresh hero's list lacks the "Any quest" entries (side effect of 703a70f, retail-accurate) |
| Game Settings → Private / Public | — |
| Switch Hero | OK |
| Hero select: Create Hero (class, gender, name, Create) | OK |
| Hero select: Delete | OK: the retail client greys it out while the account is in a party with more than one member (#126, not a bug) |
| Hero select: Current Play Time | FIXED #127 (1404645): banked every 5 minutes |
| Hero select: Buy Hero Slot, Rebirth | — |
| Party: Leave Party (hero menu), Leave Game & Party (own portrait, in game) → confirm | OK |
| Hero menu after leaving a game | FIXED #133 (edbf183), verified live: Resume returns to The Imprisoned Angel; the menu label still shows the create-params quest (#129) |
| Quick Join (open game of a friend) | FIXED #132 (c5081df): a disconnected client leaves its party; invites reach the live connection. Checked again 2026-12-10: joins the party and enters the game |
| Logout (Esc on the hero menu) → login again | OK |
| Profile (left-click own portrait in the menu): career, heroes, class list | OK |
| Social: friend row → Invite to Party; invite toast ✓ Accept | OK |
| Accept an invite while the leader is in a game → join that game in progress | OK |
| Social panel, Clan Finder | OK (open) |
| Friends list presence for a player in game | FIXED #124 (fb4dedf) |
| Achievements (panel, achievement toast click) | OK |

## In game: panels and keys

| UI | Result |
| --- | --- |
| Inventory (I) | OK |
| Skills (S): assign secondary / action-bar skills, attune a rune, Accept, Close | OK |
| Quests journal (J) | OK |
| Paragon (P) | OK |
| Map (M): bounties, zoom, act map, travel to another act's waypoint | OK |
| Potion (Q), left/right mouse skills | OK |
| Town Portal (T, action-bar button) | OK (one unexplained no-cast in the Fields of Misery, not reproduced) |
| Stash (open, tabs, "Buy a New Tab from the Shop"), right-click an item in and out | OK |
| Materials panel (button in the inventory's gold bar) | OK |
| Vendor: sell (right-click) | FIXED 16ccdaf: pays the tooltip's Sell Value (shield: 126) |
| Vendor: buyback tab | FIXED 16ccdaf: costs what the item sold for (was the full price: 2335 for an item sold at 93). The New Tristram merchant Tashun shows no buyback tab (five tabs); the Hidden Camp vendor does. Not checked against retail |
| Repair tab: Equipped, All Items, single-item slot | FIXED 16ccdaf: charges the window's price (was 114 against 61); the slot was unhandled |
| Blacksmith: Salvage, Salvage All (confirm), Craft, Train | OK |
| Jeweler: open, Combine Gems tab | OK |
| Mystic: Enchant ("needs to be level 5" below its rank, as retail), Train, Transmogrify (500 gold, new look) | OK |
| Kanai's Cube stand (New Tristram) | No response for a hero without the cube (expected) |
| "Wardrobe" actor in the Hidden Camp | BUG #137 (test actor, unclickable) |
| Hireling dialogs ("I shall wait in town" → OK), "Inventory is limited" tutorial | OK |
| Quest Complete dialog → Continue | OK |
| NPC menu (Haedrig: Talk / Craft), Talk topic list | OK |
| Death dialog → revive | OK |
| Town banner: own banner → Customize Banner panel (X closes); party member's banner → teleport to them | OK |
| Waypoint map: open, travel, you-are-here arrow | FIXED 238f231 (arrow stayed on New Tristram); verified again for the Drowned Temple |
| NPC conversations, speaker names | FIXED d2c513d (second player saw the leader speak) |
| Boss encounter Accept dialog (Cain / Skeleton King events) | OK |
| Boss vote: one player Cancels → "<name> has declined the event. Do you wish to continue?" → OK takes only the others in; everyone declines; everyone accepts | FIXED 740de45 (decline was unhandled). Offered with `!encounter 159592` |
| Game menu (Esc) → Return to Game | OK |
| Game menu → Current Settings | #129 closed, not planned: the panel reads the party's D3.Party.GameCreateParams, which the leader's client sets |
| Game menu → Raise Difficulty / Lower Difficulty (leader, private game) → confirm | FIXED 0fcfbce: both were greyed out ("Echoing Nightmare is Active"); now change the game's difficulty for the party. Greyed in a public game, as retail |
| Game menu → Options (Video, Account, Social; Cancel), Customer Service, Open Game to Public, Leave Game | OK. The Account tab's language list is empty (client side) |
| Game menu → Exit Diablo III | — |

## In game: party portrait menu (right-click the other player's portrait)

| UI | Result |
| --- | --- |
| Teleport to Player | OK in the overworld and dungeons; failed repeatedly into Wortham (`trout_townattack`), not investigated |
| Menu of a disconnected party member (ghost entry, leader crown kept) | FIXED #132 (c5081df) |
| Own portrait menu: Invite Players (opens Social), Leave Game & Party | OK |
| View Profile, Inspect | FIXED 2728906: Strength, Dexterity, Intelligence, Vitality as on the character sheet (were gear bonuses only, 0 for Neris). Damage, Toughness, Recovery: BUG #136 |
| View Achievements | OK |
| Promote to Party Leader (and back from the other client) | OK |
| Trade | BUG #135: opens only for the player who clicked (TradeMessage 185 unhandled) |
| Vote Kick | Greyed out in a private two-player game |
| Send Message, Invite to Conversation, Set Friend Note, View Friends, Report | — |

## Gameplay seen while playing Act I

| Behaviour | Result |
| --- | --- |
| Duplicate actors at identical positions (Cain-intro spawners, Leah, crypt portals) | FIXED #128 (b4dcfb8): repeated scene markers load once |
| Floating dungeon Cain in New Tristram repeats a Legacy of Cain line | FIXED #130 (995466c) |
| Cemetery crypt entrances: one entrance has no revealed portal | OK (3 destinations for 4 entrances, as retail) |
| AFK kick after 15 minutes without moving or acting | FIXED #131 (1404645, 38ac308): "Removed from game" (was "version mismatch"), back to the hero menu, still in the party; fighting in place counts as activity |
| Rejoin the leader's game after an AFK kick | #134 closed: reproduced twice on 2026-12-10 with a 90-second AFK timeout, Resume Game rejoined both times |
| Melee monsters standing inside the hero | FIXED 4afaec5 |
| Boss Event vote dialog at a boss portal (Spider Queen) | OK |
| Entering a boss world (Skeleton King) threw a NullReferenceException in OnPlayerMovement | FIXED 43316f4 |
| Heavy REST polling of /debug/pilot crashed the server (NetworkThread race) | FIXED 0c111a8 |
| Ferryman in New Tristram → Wortham | OK |
| Halls of Agony 3: red portal straight into the Butcher's chamber (skips the boss vote) | FIXED 67bc995 (map-data dev portal removed, as on the Cathedral levels) |
| Caravan Leader "travel to the next Act?" → OK | FIXED 20e53ef: the client dropped the game with "game assets between the client and the server don't match" (server sent the client-only opcode 534); now plays the Act II intro in the Refugee Camp |
| Act change saved | FIXED 20e53ef: saved at ChangeAct; a disconnect right after it left heroes at Act I's finished last quest |

## Act I progress with two fresh heroes (native flow only)

Played with Taren (Monk) and Neris (Necromancer), created through the hero-creation UI, no `!commands`:
The Fallen Star, The Legacy of Cain, A Shattered Crown, Reign of the Black King, Sword of the Stranger,
The Broken Blade, The Doom in Wortham, Trailing the Coven, The Imprisoned Angel (Butcher killed with the
party), Return to New Tristram: done on 2026-12-09, through the Caravan Leader into Act II (80322).
