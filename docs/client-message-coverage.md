# Client → server game messages (2.8.0.99920)

Every game-server message the 2.8.0.99920 PC client can send, the UI action that sends it, the server code that
answers it and how far that is verified. Game-server protocol only (GameMessage opcodes); battle.net (BGS) and
REST calls are covered elsewhere.

## How the list was built

- **Which opcodes the client sends.** The client's receive dispatcher is a jump table over opcodes 2–559
  (`Diablo III64.exe` RVA `0x5ba910`). An opcode that falls to the default case (`0x5ba5e1`) is one the client
  never receives, so one it sends: 203 opcodes. `tools/protocol/client_requests.py` lists them with their name in
  `Opcodes.cs`, their message class and where `GameClient` routes them.
- **Send sites.** Every message goes out through `0x1404a33f0(opcode, message, size, …)`; protobuf blob messages
  through `0x1404a3350`. A scan of the direct calls to these (with the opcode loaded into `ecx`) found 156 send
  sites. *Sites* below counts them per opcode. Some messages are sent without a direct call with a constant opcode
  (518 SwitchCosmetic and 495 Gamble have no site but are sent), so *no send site* means "not found", not "never".
- **UI action.** The client registers its UI callbacks in `0x140035190` as `{name, hash, function}` entries (411
  of them, e.g. `UI_EquipmentManager_SaveLoadout`). Walking up to four callers from each send site to a registered
  callback, then reading the decompiled function, names the button. Where that was not done the column says
  *not identified*.
- **Message types.** `0x1408a6e00(opcode, &type, &size)` is the client's own opcode → message class table; its answer
  beats a guess from the layout (332 SimpleMessage, 489 OpenWorldModeChangeMessage, 556 ActivateNodeMessage).
- **Real sessions.** The live server's session logs (12 sessions, 4.3 GB) list 25 incoming opcodes, nearly all from
  the pilot; their counts are given as evidence. None of them logged an unhandled message.
- **HeadlessPlay.** Scenario names in back-quotes send the message over TCP the way the client does and check the
  server's answer and saved state (see `tests/HeadlessPlay/README.md`).

## Status

| Status | Meaning | Count |
| --- | --- | --- |
| works | Answered, with the evidence named (a HeadlessPlay scenario, a regression test, or real sessions) | 87 |
| handled | The routed consumer has a branch for it; not exercised in this survey | 45 |
| missing | The client sends it (a send site exists) and nothing answers it | 0 |
| ignored-by-design | Sent, but there is nothing for the server to do (acks, preferences, console/LAN, PVP) | 25 |
| not-sent | No send site found, or no UI in 2.8.0 that reaches it; console, LAN or older-version messages | 46 |

Fixed in this change (each with a HeadlessPlay check): 89 cancel a looping cast, 119 potion button, 461 paragon
tab reset (reset all tabs before), 518/519 cosmetics (only frames worked, none came off), 528/530/531/532/534/535
the armory, 542 skill swap. Also: a message class whose `AsText` threw made `GameClient` drop the request when
packet dumps were on (`LoggingRegression`), and the saved skills row lost one of two quick changes.

## Table

| Opcode | Name (Opcodes.cs) | Class | UI action | Handler | Status | Evidence |
| --- | --- | --- | --- | --- | --- | --- |
| 3 | QuitGameMessage | QuitGameMessage | — | none | not-sent | no send site in the PC client |
| 13 | SetKeepTOCLoaded | — | — | none | not-sent | no send site in the PC client |
| 14 | RequestLANGameParamsMessage | DWordDataMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 15 | ? | — | — | none | not-sent | no send site in the PC client |
| 16 | JoinBNetGameMessage | JoinBNetGameMessage | Join the game (after battle.net matchmaking) | ClientManager.OnJoinGame | works | every scenario; 27 in real sessions |
| 17 | JoinLANGameMessage | JoinLANGameMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 18 | JoinConsoleGameMessage | JoinConsoleGameMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 19 | LeaveConsoleGame | SimpleMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 20 | VersionsMessage | VersionsMessage | — | none | not-sent | no send site in the PC client |
| 22 | ArtisanWindowClosedMessage | ArtisanWindowClosedMessage | Close the blacksmith/jeweler/mystic window | Player.OnArtisanWindowClosed | handled | 2 in real sessions |
| 24 | RequestBuyItemMessage | RequestBuyItemMessage | Vendor: buy (right-click or drag from the shop / buyback tab) | Player.OnRequestBuyItem | works | `vendor` |
| 25 | RequestSellItemMessage | RequestSellItemMessage | Vendor: sell (right-click an item while the shop is open) | Player.OnRequestSellItem | works | `vendor` |
| 26 | StackPortionMessage | StackPortionMessage | — | none | not-sent | no send site in the PC client |
| 27 | LogoutContextMessage | LogoutContextMessage | Game menu → Leave Game | LogoutContextMessage.Handle | works | `logout` |
| 28 | LogoutTickTimeMessage | LogoutTickTimeMessage | — | none | not-sent | no send site in the PC client |
| 29 | LogoutComplete | LogoutComplete | Leave Game countdown finished | LogoutComplete.Handle | works | `logout` |
| 30 | LogoutCancel | LogoutContextMessage | Leave Game → Cancel | LogoutContextMessage.Handle | handled |  |
| 33 | RessurectionPlayerMessage | RessurectionPlayerMessage | Death menu: revive at corpse / checkpoint / in town (Choice 0/1/2) | Player.OnResurrectOption | works | CampaignNavigation (act1); 186 in real sessions |
| 38 | ClientStashIconStateMessage | StashIconStateAssignMessage | Stash: pick a tab icon / tab filter | Player.OnStashIconsAssign | handled |  |
| 40 | CombatLogToogleMessage | SimpleMessage | — | none | not-sent | no send site in the PC client |
| 41 | ConnectionEstablishedMessage | ConnectionEstablishedMessage | — | none | not-sent | no send site in the PC client |
| 42 | ConnectionAddPlayerMessage | — | — | none | not-sent | no send site in the PC client |
| 43 | GameSetupMessage | GameSetupMessage | — | none | not-sent | no send site in the PC client |
| 44 | GameSetupMessageFinished | GameSetupMessageAck | Game setup acknowledged | GameSetupMessageAck.Handle | works | every scenario; 27 in real sessions |
| 45 | GameSetupMessageDone | SimpleMessage | — | none | not-sent | no send site in the PC client |
| 84 | TargetMessage | TargetMessage | Click to move / attack / interact (mouse or force-move) | Player.OnObjectTargeted | works | every scenario; 189316 in real sessions |
| 85 | SecondaryAnimationPowerMessage | SecondaryAnimationPowerMessage | Secondary power animation | Player.OnSecondaryAnimationPowerMessage | handled | 3166 in real sessions |
| 86 | LoopingAnimationPowerMessage | LoopingAnimationPowerMessage | Channelled/looping power tick | Player.OnLoopingAnimationPowerMessage | handled | 3 in real sessions |
| 87 | ExecuteNonPrimaryPowerMessage | MiscPowerMessage | Use a skill (non-primary button) | Player.OnMiscPowerMessage | handled |  |
| 88 | CancelChanneledSkillMessage | CancelChanneledSkillMessage | Release a channelled skill | Player.OnCancelChanneledSkill | handled | 30133 in real sessions |
| 89 | CancelLoopingSkillMessage | DWordDataMessage | Click away during a looping cast (town portal, banner, …) | Player.Consume → StopCasting (routed to Player in GameClient) | works | `uiactions` (fixed: was unhandled) |
| 90 | CancelWalkMessageg | DWordDataMessage | Cancel a walk-to-target (client-side path cancel) | none | ignored-by-design | the client stops on its own; nothing to undo on the server |
| 91 | TryChatMessage | TryChatMessage | Type in chat when no battle.net chat channel is open | none | ignored-by-design | chat goes through the BGS chat channel in this server (other agent's scope) |
| 93 | DropItemMessage | InventoryDropItemMessage | Drop an item on the ground | Inventory.OnInventoryDropItemMessage | handled |  |
| 94 | InventoryRequestMoveMessage | InventoryRequestMoveMessage | Drag an item: bag ↔ equipment ↔ stash | Inventory.HandleInventoryRequestMoveMessage | works | `inventory`, `armory` |
| 95 | InventoryRequestQuickMoveMessage | InventoryRequestQuickMoveMessage | Right-click/shift-click to move an item between bag and stash | Inventory.HandleInventoryRequestQuickMoveMessage | handled |  |
| 96 | InventoryRequestSocketMessage | InventoryRequestSocketMessage | Drop a gem on a socketed item | Inventory.OnSocketMessage | works | `crafting` |
| 97 | InventoryRequestMoveMessage1 | InventoryRequestMoveMessage | (alternate move opcode) | Inventory.HandleInventoryRequestMoveMessage | handled |  |
| 98 | InventorySplitStackMessage | InventorySplitStackMessage | Shift-drag a stack to split it | Inventory.OnInventorySplitStackMessage | handled |  |
| 99 | InventoryDropStackPortion | StackPortionMessage | Split a stack (shift-click), then click the ground with the part on the cursor | Inventory.OnDropStackPortion | works | `uiactions`; send site `0x1404a632d`: item ANN at +8, amount (int64) at +0x10, the layout of 26 |
| 100 | InventoryStackTransferMessage | InventoryStackTransferMessage | Merge two stacks | Inventory.OnInventoryStackTransferMessage | handled |  |
| 101 | GoldTransferMessage | GoldTransferMessage | — | none | not-sent | no send site in the PC client |
| 107 | InventorySwapToBody | ANNDataMessage | — | none | not-sent | no send site in the PC client |
| 108 | InventoryRequestUseMessage | InventoryRequestUseMessage | Right-click to use an item / the potion button | Inventory.OnInventoryRequestUseMessage | works | `crafting`; 381 in real sessions |
| 109 | HelperDetachMessage | HelperDetachMessage | Dismiss a helper (follower detach) | Player.DismissHelper | works | `npcsolo`; dismisses a hireling or a summoned follower, never the cosmetic pet | |
| 110 | AssignSkillMessage | AssignSkillMessage | Skills panel: put a skill on a button | Player.OnAssignActiveSkill | works | `armory` (Equip path) |
| 111 | UnassignSkillMessage | UnassignSkillMessage | Skills panel: clear a button | Player.OnUnassignActiveSkill | handled |  |
| 112 | AssignTraitsMessage | AssignTraitsMessage | Skills panel: passives | Player.OnAssignPassiveSkills | handled |  |
| 113 | AssignLegendaryPowerMessage | AssignLegendaryPowerMessage | Kanai's Cube: set a cube power | KanaiCubePowers.AssignPower | handled | CubeRegression |
| 117 | HirelingRequestLearnSkillMessage | HirelingRequestLearnSkillMessage | Follower panel: pick a skill | Player.OnHirelingRequestLearnSkill | handled |  |
| 118 | TryPortraitDropMessage | ANNDataMessage | Drop an item on a player portrait (give) | PlayerTrade.RequestFromPortrait | works | `npcsolo`; asks the hero on that portrait to trade, as the menu's Trade entry | |
| 119 | ChangeUsableItemMessage | ChangeUsableItemMessage | Drag a potion onto the potion button | Player.OnEquipPotion | works | `uiactions` (fixed: went to Inventory, which had no branch; the button was always reset) |
| 135 | ACDClientTranslateMessage | ACDClientTranslateMessage | Movement | Player.OnPlayerMovement | works | every scenario; 50451 in real sessions |
| 136 | PlayerTranslateFacingMessage | PlayerTranslateFacingMessage | Facing | Player (facing) | works | 152379 in real sessions |
| 137 | ACDTranslateAckMessage | ACDTranslateAckMessage | Movement ack | none | ignored-by-design | acknowledgement only |
| 154 | AcceptConfirmMessage | AcceptConfirmMessage | Accept a confirmation dialog | Player.OnConfirm | handled | 1 in real sessions |
| 155 | AcceptResurrectMessage | SimpleMessage | Death menu: confirm revive in town | none | ignored-by-design | the choice itself comes as 33; 155 only closes the client's confirm dialog |
| 158 | GameTickMessage | GameTickMessage | — | none | not-sent | no send site in the PC client |
| 162 | TryWaypointMessage | TryWaypointMessage | Waypoint map: click a waypoint | Player.TeleportToWaypoint | works | `waypoints` |
| 164 | NPCTalkRequestMessage | ANNDataMessage | Click an NPC's portrait to talk | Player.OnNpcPortrait | works | `npcsolo`; as clicking the NPC, only while the hero is within 60 yards | |
| 165 | NPCVendorRequestMessage | ANNDataMessage | Open an NPC's shop from its conversation menu | Player.OnNpcPortrait | works | `npcsolo`; opens a vendor's shop window and selects it | |
| 183 | PlayerBusyMessage | BoolDataMessage | Open/close a panel (busy flag) | Player (Busy attribute) | works | 32 in real sessions |
| 184 | PlayerLorePlayingMessage | BoolDataMessage | Lore book playing | Player (LorePlaying attribute) | handled |  |
| 185 | ClientTradeMessage | TradeMessage | Trade window | PlayerTrade.Handle | handled |  |
| 187 | InspectStartMessage | PlayerIndexMessage | Inspect a player | Player: InspectStartMessage (profile comes from bnet) | handled |  |
| 188 | InspectEndMessage | SimpleMessage | Close the inspect window | none | ignored-by-design | nothing to close server-side |
| 217 | Ping | SimpleMessage | Keep-alive | dropped | ignored-by-design | 5427 in real sessions |
| 220 | AdvanceConvMessage | AdvanceConvMessage | Conversation: skip a line | ConversationManager | works | `act1` |
| 221 | UpdateConvAutoAdvanceMessage | UpdateConvAutoAdvanceMessage | Conversation: auto-advance | ConversationManager | works | 21 in real sessions |
| 222 | RequestCloseConversationWindowMessage | RequestCloseConversationWindowMessage | Close the conversation window | ConversationManager | handled |  |
| 226 | HirelingSwapAgreeMessage | HirelingSwapAgreeMessage | Follower swap: agree | Player.OnHirelingSwapAgreeMessage | handled |  |
| 249 | AVCameraModeToogleMessage | — | — | none | not-sent | no send site in the PC client |
| 250 | AVCameraLocationMessage | — | — | none | not-sent | no send site in the PC client |
| 264 | RequestBuySharedStashSlotsMessage | RequestBuySharedStashSlotsMessage | Stash: buy a tab | Inventory.OnBuySharedStashSlots | handled |  |
| 268 | TrySalvageMessage | TrySalvageMessage | Blacksmith: salvage one item | Inventory.OnTrySalvageMessage | works | `crafting` |
| 269 | TrySalvageAllMessage | TrySalvageAllMessage | Blacksmith: salvage all of a quality | Inventory.OnTrySalvageAllMessage | handled |  |
| 293 | RequestDebugActorTooltipMessage | ANNDataMessage | — | none | not-sent | no send site in the PC client |
| 296 | BossJoinAcceptMessage | BossEncounterAcceptMessage | Boss vote: Accept (join) | Game.AcceptBossEncounter | works | `bossvote` |
| 297 | BossStartAcceptMessage | BossEncounterAcceptMessage | Boss vote: Accept (start, the player who used the portal) | Game.AcceptBossEncounter | works | `bossvote`; real client |
| 299 | BossStartDeclinedMessage | SimpleMessage | Boss vote: Decline (start, the player who used the portal) | Game.DeclineBossEncounter | works | `bossvote`; real client (was unhandled, and the server never opened the start window, 298) |
| 300 | BossJoinDeclinedMessage | SimpleMessage | Boss vote: Decline (join) | Game.DeclineBossEncounter | works | `bossvote` |
| 305 | BossVoteContinueMessage | SimpleMessage | Boss vote: Continue without | Game.ContinueBossEncounter | works | `bossvote` |
| 306 | BossVoteCancelMessagge | SimpleMessage | Boss vote: Cancel | Game.CancelBossEncounter | works | `bossvote` |
| 312 | SetDungeonJoinDeclinedMessage | SimpleMessage | Set Dungeon vote: Decline (also sent when its 30 s countdown ends) | SetDungeonEntry.Answer | works | `setdungeonparty` |
| 313 | SetDungeonJoinAcceptedMessage | SimpleMessage | Set Dungeon vote: Accept | SetDungeonEntry.Answer | works | `setdungeonparty` |
| 314 | SetDungeonVoteContinueMessage | SimpleMessage | Set Dungeon vote: Continue without those who declined | SetDungeonEntry.Continue | works | `setdungeonparty` |
| 315 | SetDungeonVoteCancelMessage | SimpleMessage | Set Dungeon vote: Cancel instead of continuing | SetDungeonEntry.Continue | works | `setdungeonparty` |
| 317 | RiftStartAcceptedMessage | RiftStartAcceptedMessage | Rift obelisk: start a rift | Player.OpenNephalem | works | `rifts`; 10 in real sessions |
| 318 | RiftStartDeclinedMessageg | SimpleMessage | Rift obelisk: window closed without Accept | PartyVotes.CloseRiftWindow | works | `partyvotes`; real client (was unhandled) |
| 321 | RiftJoinDeclinedMessage | SimpleMessage | Greater Rift invitation: Cancel, or its 30 s ran out | PartyVotes.DeclineRift | works | `partyvotes`; real client (was unhandled) |
| 322 | RiftJoinAcceptedMessage | BoolDataMessage | Greater Rift invitation: Accept (bool: own Empower tick) | PartyVotes.AcceptRift | works | `partyvotes`; real client (was unhandled) |
| 323 | RiftJoinInfoRequest | SimpleMessage | Rift join info | none | not-sent | no send site |
| 327 | RiftVoteContinueMessage | BoolDataMessage | "… has declined the Greater Rift. Continue?": OK | PartyVotes.ContinueRift | works | `partyvotes`; real client (was unhandled) |
| 328 | RiftVoteCancelMessage | SimpleMessage | "… has declined the Greater Rift. Continue?": Cancel | PartyVotes.CancelRift | works | `partyvotes`; real client (was unhandled) |
| 330 | RiftPaymentAcceptedMessage | BoolDataMessage | "You must pay a rift keystone fragment": OK (bool: at the portal) | PartyVotes.PayRift | works | `partyvotes`; real client at the portal (was unhandled) |
| 332 | CloseGreaterRiftMessage | SimpleMessage | Orek's menu: Close Greater Rift | Player → Rifts.CloseGreaterRift | works | `openworld`; NPC menu entry type 11, which the server offers and the client greys out in a party; real client (was unhandled, and the entry was never offered) |
| 342 | ReforgeMessage | ANNDataMessage | Old vendor reforge panel (Kanai's Cube reforge is 359) | none | not-sent | send site `0x1403f9976` in `UIReforge_OnUpdate` (`vendor_dialog_mainPage.reforge_dialog`), but no 2.8.0 vendor shows that panel: the Mystic has Enchant/Transmogrify/Dye/Train, the blacksmith Forge/Salvage/Repair/Train (real client); the only other code that touches the dialog (`0x140278820`, quick-move to a slot) acts only once it is already open |
| 344 | EnchantAffixMessage | EnchantAffixMessage | Mystic: enchant a property | Inventory.OnEnchantAffixMessage | works | `crafting` |
| 346 | ServerChooseEnchantAffix | IntDataMessage | Mystic: pick one of the offered properties (Select Property) | Inventory.OnChooseEnchantAffix | works | `crafting`, `itemcmd`, real client; 345 offers the old property (-1) and two new rolls by seed, 346 carries the list index, 347 answers with the item |
| 348 | RepairMessage | ANNDataMessage | Repair one item (repair slot) | Inventory.RepairItem | works | `vendor` |
| 349 | RepairAllMessage | InventoryRepairAllMessage | Repair All | Inventory.RepairAll | works | `vendor` |
| 350 | RepairEquippedMessage | InventoryRepairEquippedMessage | Repair equipped | Inventory.RepairEquipment | handled |  |
| 353 | TryTransmogItem | TryTransmogItemMessage | Transmogrify | Inventory.OnTryTransmogItemMessage | handled |  |
| 355 | DyeItemMessage | DyeItemMessage | Dye an item | Inventory.OnDyeItemMessage | handled |  |
| 357 | UnlockedDyesRequestMessage | GenericBlobMessage | Mystic: open the Dye tab (`UIDyeItem_OnUpdate`, once) | Inventory.SendUnlockedDyes | works | `uiactions`, real client (one 357 per opening); 358 `UnlockedDyesData` lists every dye |
| 359 | TransmuteItemsMessage | TransmuteItemsMessage | Kanai's Cube: Transmute | Player.TransmuteItemsPlayer | handled | CubeRegression |
| 362 | RequestTrainArtisanMessage | RequestTrainArtisanMessage | Train an artisan | Player.TrainArtisan | works | 2 in real sessions |
| 364 | MysteyItemResultsMessage | ANNDataMessage | — | none | not-sent | no send site in the PC client |
| 365 | JewelUpgradeMessage | JewelUpgradeMessage | Urshi: upgrade a legendary gem | Player.JewelUpgrade | works | `crafting` |
| 369 | CraftItemMessage | GBIDDataMessage | Craft one item | Inventory.CraftRecipe | handled |  |
| 370 | CraftItemsMessage | CraftItemsMessage | Craft N items | Inventory.CraftRecipe | handled |  |
| 373 | UseIdentifyItemMessage | InventoryUseIdentifyItemMessage | Identify one item | Inventory.OnInventoryUseIdentifyItemMessage | handled |  |
| 374 | UseIdentifyAllItemMessagge | SimpleMessage | NPC menu option Identify All (interaction type 6), offered by the artisans while the backpack holds unidentified items | Inventory.IdentifyAll | works | `uiactions`, real client |
| 375 | GemsExtractMessage | InventoryGemsExtractMessage | Jeweler: remove gems | Inventory.OnGemsExtractMessage | works | `crafting` |
| 378 | HirelingRetrainMessage | HirelingRetrainMessage | — | yes | not-sent | no send site in the PC client |
| 383 | TutorialShownMessage | TutorialShownMessage | Tutorial tip shown | Player.OnTutorialShown | works | 4 in real sessions |
| 384 | RequestBuffCancelMessage | RequestBuffCancelMessage | Right-click a buff to cancel it | Player.OnRequestBuffCancel | handled |  |
| 385 | DeactivateCameraCutsceneMessage | DeActivateCameraCutsceneMode | Skip a cutscene | Player.DeactivateCamera | handled |  |
| 387 | OpenGameToPublicMessage | OpenGameToPublicMessage | Open the game to the public | Game: OpenGameToPublicMessage | handled |  |
| 389 | SendPlayerPrefsMessage | DWordDataMessage | Player preferences | none | ignored-by-design | preferences are kept client-side; 27 in real sessions |
| 390 | PingMessage | PingMessage | Ping | PingMessage.Handle | works | 16247 in real sessions |
| 391 | PongMessage | PongMessage | — | none | not-sent | no send site in the PC client |
| 392 | SpingMessage | SPingMessage | Ping | SPingMessage.Handle | handled |  |
| 393 | SpongMessage | SpongMessage | Pong | none | ignored-by-design | reply to a server ping |
| 396 | LoadCompleteMessage | LoadCompleteMessage | World loaded | LoadCompleteMessage.Handle | works | every scenario; 83 in real sessions |
| 397 | NPCInteractCancel | SimpleMessage | Close an NPC dialog | Player (no answer) | works | 46 in real sessions |
| 398 | NPCSelectConversationMessage | NPCSelectConversationMessage | Pick a conversation in an NPC's menu | InteractiveNPC | works | `act1` |
| 399 | PetAwayMessage | PetAwayMessage | Pet away | Player.OnHirelingDismiss | handled |  |
| 400 | CraftInteractionMessage | CraftInteractionMessage | Open an artisan's window | InteractiveNPC | works | 1 in real sessions |
| 401 | HirelingHireMessage | HirelingHireMessage | Hire a follower | InteractiveNPC | handled |  |
| 402 | HirelingInventoryMessage | HirelingInventoryMessage | Follower inventory | InteractiveNPC | handled |  |
| 403 | GameEndRequestMessageg | SNODataMessage | NPC menu: end the game ("PromptToEndGame") | Player.OnGameEndRequest | works | `npcsolo`; sends this hero QuitGameMessage (left the game) | |
| 404 | ActTransitionRequestMessagge | SNODataMessage | NPC menu: travel to another act ("ActSwitchConfirm") | Player.OnActTransitionRequest | works | `npcsolo`; campaign only: the party guide (or a lone hero) restarts at that act's first quest; the SNO is read as an act id, its number or its hub world. In the 2.8.0 client the confirmation (`0x140353620`, "Gizmos:ActSwitchConfirm") opens when EndConversation (223) names the conversation in its SNO table entry 0x663, and 404 echoes that conversation's SNO, so a real client's value names no act and is only logged (#206); this server offers no menu entry that does it | |
| 405 | ActTransitionRequestOpenWorldMessage | IntDataMessage | — | none | not-sent | no send site in the PC client |
| 407 | StartVoteKick | VoteKickMessage | Vote Kick: reason entered; also Kick from Party | PartyVotes.StartKick | works | `partyvotes`; real client for the vote (was unhandled) |
| 408 | TryVoteKick | PlayerIndexMessage | Portrait menu: Vote Kick | PartyVotes.TryKick | works | `partyvotes`; real client (had no message class) |
| 411 | ClientVoteKickVote | BoolDataMessage | Vote Kick question: Yes / No | PartyVotes.VoteKick | works | `partyvotes`; real client, both answers (was unhandled) |
| 414 | PauseGameMessage | PauseGameMessage | Pause (solo) | Game: PauseGameMessage | handled |  |
| 415 | FreezeGameMessage | FreezeGameMessage | — | none | not-sent | no send site in the PC client |
| 416 | SoftPauseStateMessage | BoolDataMessage | — | none | not-sent | no send site in the PC client |
| 417 | AccountFlagsSyncMessage | DWordDataMessage | — | none | not-sent | no send site in the PC client |
| 418 | AdventureModeUnlockedMessage | — | — | none | not-sent | no send site in the PC client |
| 419 | AccountStashTabsRewardedForSeasonSyncMessagge | DWordDataMessage | — | none | not-sent | no send site in the PC client |
| 420 | TriedSalvage | SimpleMessage | Salvage (blacksmith tab) | Player (no answer) | works | 1 in real sessions |
| 421 | PoolMailMessage | SimpleMessage | — | none | not-sent | no send site in the PC client |
| 422 | FetchMailMessage | SimpleMessage | — | none | not-sent | no send site in the PC client |
| 423 | MailSendMessage | MailSendMessage | — | none | not-sent | no send site in the PC client |
| 424 | MailOperandMessage | MailReadMessage | Mail: read / claim | Player.OnMailRead / OnMailRetrieve | handled | the 2.8.0 client closes on a MailDigestMessage, so no mail is shown and this is not sent; a mailed item (the Challenge Rift cache) goes to the backpack in the hero's next game (`challengerift`, real client) |
| 430 | RedeemPVPTokens | SimpleMessage | PVP vendor: redeem tokens | none | ignored-by-design | no PVP in this server |
| 435 | ConsoleSetCameraDefaults | GenericBlobMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 436 | ConsoleValidateAccount | GenericBlobMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 437 | ConsoleSaveMessage | DWordDataMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 438 | PlayerSavedQuestUpdateMessage | PlayerSavedQuestUpdateMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 439 | PlayerQuestHistoryUpdateMessage | PlayerQuestHistoryUpdateMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 440 | PlayerQuestRewardHistoryUpdateMessage | PlayerQuestRewardHistoryUpdateMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 441 | PlayerSavedConversationsUpdateMessage | PlayerSavedConversationsUpdateMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 442 | ConsoleSyncHeroSavedConversations | IntDataMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 443 | ConsoleSyncHeroActiveHireling | DWordDataMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 444 | ConsoleSyncHeroTimePlayed | GenericBlobMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 445 | ConsoleCounterIncrementMessage | ConsoleCounterIncrementMessage | Console/LAN only | none | ignored-by-design | PC client never sends it |
| 446 | GameEndedMessage | SimpleMessage | — | none | not-sent | no send site in the PC client |
| 447 | UpdateBannerMessage | UpdateBannerMessage | Edit the banner | Player.UpdateBanner | handled |  |
| 450 | AchievementsGetSnapshot | GenericBlobMessage | Achievements panel (snapshot) | Player → GameUtilitiesService | handled |  |
| 455 | MultiplayerBuffOn | SimpleMessage | — | none | not-sent | no send site in the PC client |
| 456 | MultiplayerBuffOff | SimpleMessage | — | none | not-sent | no send site in the PC client |
| 459 | ItemJunkFlagChangedMessage | ItemJunkFlagChangedMessage | — | none | not-sent | no send site in the PC client |
| 460 | SpendParagonPointsMessage | SpendParagonPointsMessage | Paragon: spend points | Player.OnSpendParagonPointsMessage | handled |  |
| 461 | ResetParagonPointsMessage | ResetParagonPointsMessage | Paragon: Reset (current tab) | Player.OnResetParagonPointsMessage | works | `uiactions` (fixed: reset all four tabs) |
| 462 | ParagonPurchaseResetCategory | IntDataMessage | — | none | not-sent | no send site in the PC client |
| 463 | RequestPromoteToPartyGuide | ANNDataMessage | Portrait menu: Promote to Party Guide (public game) | PartyVotes.PromoteGuide | works | `partyvotes`; real client (was unhandled) |
| 467 | ChallengeAcceptMessage | SNODataMessage | Challenge rift: accept/cancel | Player.OnChallengeAccept | works | `challengerift`; in the Challenge Hub it opens the week's rift, as the obelisk does, and is ignored anywhere else. Only the dialog's Ok sends it (Cancel sends nothing), and the 2.8.0 client never opens that dialog: its challenge list (SNO group) is empty. Real client through the obelisk: mode panel, hub, rift, victory screen, cache handed to the real hero and opened |
| 469 | SetDungeonAcceptMessage | SimpleMessage | Set Dungeon totem: Accept | SetDungeonEntry.Accept | works | `setdungeon`, `setdungeonparty` |
| 472 | WarpDeadPlayerMessageg | — | — | none | not-sent | no send site in the PC client |
| 473 | RequestSoftPauseStateChangeMessage | BoolDataMessage | Soft pause (menu open in solo) | Game.SoftPause | works | `npcsolo`; a lone player stops the game tick until it asks to resume, answered with SoftPauseStateMessage; in a party it answers off | |
| 476 | TeleportToPlayerMessage | PlayerIndexMessage | Waypoint map: teleport to a party member | Player.TeleportToPlayer | works | 26 in real sessions |
| 477 | TeleportToWaypoint | DWordDataMessage | Waypoint map: teleport (adventure) | Player.TeleportToWaypoint | works | `questresume`, `advwaypoints` |
| 478 | SummonVanityPet | SNODataMessage | Vanity pet: summon | Player.OnSummonVanityPet | works | `npcsolo`; the worn pet is summoned again at the hero's side, any other actor is ignored | |
| 486 | DungeonFinderBossStart | SimpleMessage | Rift HUD: Enter Boss Room | Player → Rifts.GoToGuardian | works | `openworld`; with a full progress bar it brings the guardian, or takes the hero to the one already there (was unhandled). The 2.8.0 HUD keeps the button hidden (real client) |
| 489 | OpenWorldModeChangeMessageRequest | OpenWorldModeChangeMessage | Game Reset window, as its starter: Accept | OpenWorldModes.Request | works | `openworld`; real client. The send site is the window's Ok callback (`0x1403ea3b0`) |
| 491 | OpenWorldModeChangeAcceptMessage | SimpleMessage | Game Reset window, as another party member: Accept | OpenWorldModes.Accept | works | `openworld`; real client. Cancel only hides the window and sends nothing (was unhandled) |
| 492 | OpenWorldModeResetRequestMessage | SimpleMessage | — | OpenWorldModes.Offer (Game Reset) | not-sent | no send site in the PC client; answered like `!openworld reset` if one ever comes |
| 495 | GambleMessage | GBIDDataMessage | Kadala: gamble | Player (routed in GameClient) | works | `crafting` |
| 496 | LowGameDifficulty | LowGameDifficulty | Lower difficulty | Game: LowGameDifficulty | handled |  |
| 500 | RaiseGameDifficulty | RaiseGameDifficulty | Raise difficulty | Game: RaiseGameDifficulty | handled |  |
| 505 | ANNDataMessage43 | ANNDataMessage | — | none | not-sent | no send site in the PC client |
| 506 | ANNDataMessage44 | ANNDataMessage | — | none | not-sent | no send site in the PC client |
| 509 | SimpleMessage91 | SimpleMessage | Waypoint map tutorial step | none | ignored-by-design | tutorial tracking only |
| 513 | DWordDataMessage16 | DWordDataMessage | — | none | not-sent | no send site in the PC client |
| 516 | IntDataMessage21 | IntDataMessage | — | none | not-sent | no send site in the PC client |
| 518 | SwitchCosmeticMessage | SwitchCosmeticMessage | Appearance: wear wings / pennant / pet / frame | Player.SwitchCosmetic | works | `uiactions` (fixed: only portrait frames were saved; the pet had no actor, real client qa10) |
| 519 | RemoveCosmeticMessage | IntDataMessage | Appearance: take a cosmetic off (click the worn one) | Player.SetCosmetic(slot, -1) | works | `uiactions` (fixed: was unhandled) |
| 528 | EquipmentManagerClosedMessage | SimpleMessage | Armory window closed | Armory.Consume (no answer) | works | `armory` (was unhandled) |
| 529 | IntDataMessage23 | IntDataMessage | — | none | not-sent | no send site in the PC client |
| 530 | PlayerLoadoutEquipMessage | IntDataMessage | Armory: Equip | Armory.Equip | works | `armory` (was unhandled) |
| 531 | PlayerLoadoutSaveMessage | PlayerLoadoutSaveMessage | Armory: Save | Armory.Save | works | `armory` (was unhandled) |
| 532 | PlayerLoadoutClearMessage | IntDataMessage | Armory: Clear | Armory.Clear | works | `armory` (was unhandled) |
| 533 | PlayerLoadoutSetSlotMessage | PlayerLoadoutSetSlotMessage | Armory: set one slot | none | not-sent | no send site in the client |
| 534 | PlayerLoadoutTabIconMessage | PlayerLoadoutTabIconMessage | Armory: pick a tab icon | Armory.SetIcon | works | `armory` (was unhandled) |
| 535 | PlayerLoadoutRenameMessage | PlayerLoadoutSaveMessage | Armory: Rename | Armory.Rename | works | `armory` (was unhandled) |
| 542 | SwapSkillsMessage | SwapSkillsMessage | Skills: drag a skill onto another button (swap) | Player.OnSwapSkills | works | `uiactions` (fixed: was unhandled) |
| 543 | GBIDDataMessage5 | GBIDDataMessage | — | none | not-sent | no send site in the PC client |
| 544 | BoolDataMessage15 | BoolDataMessage | — | none | not-sent | no send site in the PC client |
| 556 | ActivateNodeMessage | ActivateNodeMessage | Altar of Rites: Sacrifice | AltarOfRites.Unlock | works | `altar`; real client. {node, item to sacrifice or -1} (was unhandled, and the altar was not in the world) |

## Still missing, by player impact

Nothing known. The last entry, the Mystic tooltip after an enchant, is fixed (#202): 2.8.0 replicates
`EnchantedAffixOld`/`New`/`Seed`/`Count` (423-426) as raw 32-bit integers. The client rolls each affix of the list
from the item's seed and swaps `EnchantedAffixOld` for `EnchantedAffixNew` rolled from `EnchantedAffixSeed`, so the
affix list keeps the property the item rolled in the enchanted slot (`Item.ClientAffixGbids`), and the client names
that one when the property is enchanted again.

Every one of the 34 messages #165 found unanswered is now answered.

## Game reset, rift guardian and Altar of Rites

Read from the client's send and receive handlers; `openworld` and `altar` run them.

**Game reset** (`openworldmode_main`, "Game Reset"). Modes: 1 Bounties, 2 Nephalem Rift, 3 Game Reset.

| Opcode | Direction | Meaning |
| --- | --- | --- |
| 488 | server → client | {mode, act, param}: opens the window with Accept and Cancel on whoever starts it |
| 489 | client → server | Accept, with the same three values |
| 490 | server → client | {player index}: opens it on the others with Accept and a countdown. Mode, act, param and the tick it ends at come from 201 (GameSyncedData, +16 to +28; mode 0 when idle), so that goes first |
| 491 | client → server | Accept from one of the others |

No button of the 2.8.0 client asks for 488, so `!openworld reset`, `bounties` or `rift` does. The reset comes when everyone
accepted or after 60 s: the rift ends, everyone stands in town, every other world is built anew with new bounties. The
client drops the old bounties only when the act changes, so it is told Act I and then Adventure Mode (193).

**Enter Boss Room** (486, `UI_DungeonFinder_OnClick`) belongs to the rift HUD. No client code shows the
button, and a real client's rift did not have it on screen; the server answers it all the same.

**Close Greater Rift** (332) is NPC menu entry 11. The client greys it out with more than one player, without an open
Greater Rift, or while a reward is being chosen.

**Altar of Rites.** 558 (server → client, the altar's actor id and an int the client never reads) opens the window. 556 pays for a node, and 557
(server → client) answers it with the unlocked nodes, also after a refusal: the window waits for it. Nodes are 0–25 the seals, 26–28
the potion powers, 29 the last one. Attribute 1481 (`Heros_Unlocked_Dark_Alchemy_Nodes`) holds the unlocked ones, a bit
each. The graph and the prices are in the client's static initialisers (`0x1400cd000`–`0x1400d3b40`) and mirrored in
`AltarOfRites`. The potion powers cost Primordial Ashes, which come from primal items; this server drops none, so nodes
26–29 stay locked.

## Party votes

Read from the client's send and receive handlers (`d3.exe` RVAs) and then seen on two real clients.

**Boss start.** 298 (`0x3e68a0`) opens the "Attention!" window on the player who used the portal, 295 the Boss Event
invitation on the others; both run 60 s. The starter answers 297 or 299, the others 296 or 300.

**Greater Rift.** 317 from the obelisk invites the rest of the party:

| Opcode | Direction | Meaning |
| --- | --- | --- |
| 320 | server → client | Invitation with the tier (from 0), 30 s countdown; the leader's index decides who reads "invites sent" |
| 319 | server → client | Accepted / pending / declined player masks, the marks on the portraits |
| 321, 322 | client → server | Decline (also sent when the countdown ends), accept with the player's own Empower tick |
| 326 | server → client | To the leader: mask of who declined; mask 0 reads "A player has disconnected. Continue the Greater Rift?" |
| 327, 328 | client → server | Continue without them (bool: empower), cancel |
| 324, 325 | server → client | Rift started / cancelled |
| 329, 330 | both | "You must pay a rift keystone fragment". Index -1: at the portal, answered `true`. A player's index: teleport to that player, answered `false` and followed at once by 476 |
| 318 | client → server | The obelisk window closed without Accept. An invitation that closes an open obelisk window sends it too, so only the leader's counts |

Each player who enters pays one keystone, and the gold if they ticked Empower.

**Vote kick.** 408 carries the target's index and 409 answers it by opening the reason box. 407 is {target index,
starter index, char[1024] reason}; 410 has the same layout and asks the others, who answer 411. 412 and 413 announce a
failed or passed vote. The client offers Vote Kick from three players up, and not within 2 minutes (`Globals`) of the
ticks in 47 {last attempt, last successful kick}. The party leader's Kick from Party in a private game sends 407 with an
empty reason and no 408; only `partyvotes` covers that.

**Party guide.** A public game has a guide instead of the party leader's crown: `GameSyncedData.PartyGuideHeroId`, a hero
id. 463 carries the promoted player's actor id, and the new guide goes out in 201 (GameSyncedData). The client offers the promotion only if
it takes the game for a public one: its `OnlineService::GameSession` flag at +0x50 (menu builder 0x1402b2240, item 32;
guide test 0x1406ee300). The client sets that flag itself only in `PartyCreateGame`/`PartyFindGame::Begin`, so a member
who followed the leader in (`BnetParty::EnterGame` builds a new session) kept a private one. The server now sends 388
(OpenedGameToPublicMessage {char[16] game name, bool party-leader update}) to every player joining a game whose battle.net
game is public, and to everyone when 387 makes the game public; the client's handler (0x1404a0300, "GameSession
promoted to public.") sets the flag (#205).

## Set Dungeons

Read from the client's handlers. A totem opens its dungeon to a hero who wears the whole set it belongs to.

| Opcode | Direction | Meaning |
| --- | --- | --- |
| 468 | server → client | {player index, label, label}: the totem's window with Accept. Both labels are the hash of `Sets_<Key>`, e.g. `Sets_Barb_Might`, looked up in `p4_SetDung_Titles` and `p4_SetDung_Descriptions` |
| 469 | client → server | Accept in that window; closing it sends nothing |
| 310 | server → client | Same fields as 468: the invitation the rest of the party gets, 30 s countdown |
| 307 | server → client | Accepted / pending / declined player masks, the marks on the portraits |
| 312, 313 | client → server | Decline (also sent when the countdown ends), accept |
| 309 | server → client | To those who accepted: mask of who declined, "Do you wish to continue?"; mask 0 reads "A player has disconnected" |
| 314, 315 | client → server | Continue without them, cancel |
| 308, 311 | server → client | Cancelled / started; both close the windows |
| 470 | server → client | The dungeon cannot be opened now |
| 527 | server → client | Results: kills, objectives and times in seconds |
| 471 | server → client | The tick at which the dungeon closes |

What the player reads inside are the dungeon's own quests (kills, two objectives, timer, mastery), whose counts come
from the game data, and lines of the `MessagesSetDungeons` string list. The totems' positions, the sets and the
achievements come from the game data too, except for three Necromancer totems and the Tome of Set Dungeons, whose
levels are missing from it (they stand outside New Tristram, by the Crusader's), and Spirit of Arachyr's, which the server
puts at its place in the Dahlgur Oasis. Which monsters stand where, the objectives' rules beyond their count and text,
and the length of the time limit (5 minutes here) are not in it. The basic tier needs its kills and one
objective; mastery every monster and both objectives within the time.

## Armory message layout

Taken from the client's receive handlers: loadouts live at `player+0xb788`, ten of them, `0x318` bytes each:
13 items × `0x30`, the potion at `+0x280`, six skills at `+0x298`, four passives at `+0x2c8`, four cube powers at
`+0x2d8`, the name (53 chars) at `+0x2e8`, the tab icon at `+0x310` and a "defined" flag at `+0x314`. 537/538
copy a loadout and mark it defined; 539 resets it to empty and sets its tab icon; 541 shows the equip
notification and highlights the items it took off. The saved form is the client's own
`D3.Hero.EquipmentManagerData` (field 11 of the saved hero definition), stored in `toons.equipmentmanager`.
Not confirmed on a real client: the order of the 13 items (taken as equipment slots 1–13, Helm to Neck) and the
two potion fields (taken as item ANN, then GBID).
