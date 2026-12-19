# Battle.net-side (BGS RPC + REST) coverage for the 2.8.0.99920 client

What the real Diablo III 2.8.0.99920 client asks the battle.net server for outside a game, and what this
server answers. In-game features (GameMessages on the game-server connection) are not listed here.

Status values:

- **works**: the handler does what the client asks, and there is evidence (headless check or real-client log).
- **partial**: answers cleanly, but part of the live behaviour is missing (named in the row).
- **missing**: no useful answer yet.
- **ignored-by-design**: cannot exist offline (store, Warden, region transfer, social networks); the server
  answers cleanly so the client never waits.

Evidence keys:

- `bgsheroes`, `bgssocial`, `bgsparty`, `bgsguilds`, `login`, `depot`, `presence`, `party`, `rejoin`, `full`,
  `questresume`, `campaignreset`: HeadlessPlay scenarios (see `tests/HeadlessPlay/README.md`). The `bgs*`
  scenarios call the production services directly, GameUtilities through the v2 `ProcessTask` entry point the
  2.8.0 client uses.
- `real N/26`: the call appears in N of the 26 real-client logins recorded in the live server's packet logs
  (2026-12-11 .. 2026-12-13, two clients, `RPC call ...` and `ProcessTask(N) result` lines).

## How the list was built

- **Services**: the client binary names 29 `bnet.protocol.*` services (protobuf service options in
  `Diablo III64.exe`, `strings | grep bnet.protocol`). Services the server registers but the client does not
  know (`whisper.v1.WhisperService`, `sns.SocialNetworkService`, `games.GameMaster`, `ChannelMembershipService`,
  `ChallengeService`, `game_utilities.v1`) can never be called by this client; they answer empty responses.
- **D3 GameUtilities request ids**: recovered from the client with Ghidra (`tools/re`, read-only). Every request
  goes through `FUN_140651c70`, which writes `CustomMessageId`; its nine wrappers (and four more one level up)
  are called with the id in `r8d` as an immediate (112 call sites). Each call site constructs the request message, so the
  `D3::GameMessage::*` vtable it references names the message. The table below is that list: 80 distinct
  ids. Script: `tools/re/scripts/MsgIds.java` (Ghidra headless, one level of callee vtable scan).
- **Real sessions**: no `Unimplemented service method`, `Service not found`, `unconnected service` or
  `GameUtilities: no handler` warning appears in 182 server console logs (2026-11-22 .. 2026-12-12).

## D3 GameUtilities requests (`bnet.protocol.game_utilities.v2.client.GameUtilities.ProcessTask`)

The v2 service (`GameUtilitiesServiceV2`) converts each task to the v1 shape and dispatches on the id in
`GameUtilitiesService.ProcessClientRequest`.

| Id | Client message (from the binary) | UI action | Handler | Status | Evidence |
|---|---|---|---|---|---|
| 0 | HeroDigestListRequest | hero list refresh (hero select) | `OnHeroDigestListRequest` | works | real 4/26; bgsheroes |
| 1 | OnlineService.HeroCreateParams | Create Hero: every class incl. Necromancer, male/female, hardcore, seasonal | `OnHeroCreateParams` | works | bgsheroes (7 classes, HC, seasonal; each hero gets its own starter items) |
| 2 | DeleteHero | Delete Hero | `OnHeroDeleteParams` | works: the hero leaves the list (it used to come back), the selection moves to another hero | bgsheroes |
| 3 | SelectHero | pick a hero (login, hero select) | `SwitchCharRequest` | works; unknown, deleted, fallen or another account's hero is refused | real 26/26; bgsheroes |
| 4 | Account.BannerConfiguration | Banner customizer, Save | `SaveBanner` | works | bgsheroes |
| 5 | RenameHero | rename prompt (hero flagged NeedRename) | `OnRenameHero` | works | bgsheroes |
| 6 | InitialLoginDataRequest | login | `OnInitialLoginDataRequest` | works | real 26/26; bgsheroes |
| 7 | CancelLoginDataRequest | login cancelled | answers the game account settings | ignored-by-design (client ignores the body) | bgsheroes |
| 8 | SetGameAccountSettings | Options / account flags change | `SetGameAccountSettings` | works (persisted) | real 5/26; bgsheroes |
| 9 | GetToonSettings | hero select | `OnGetToonSettings` | works | real 26/26; bgsheroes |
| 10 | SetToonSettings | per-hero UI state | `OnSetToonSettings` | works (persisted) | bgsheroes |
| 11 | GetAccountDigest | account digest refresh | `GameAccount.Digest` | works | bgsheroes |
| 14 | GetAccountProfile | Career / Profile tab | `CollectProfiles` -> `GameAccount.Profile` | works: fallen count, hardcore kills and paragon come from the database | bgsheroes |
| 15 | GetHeroProfiles | Hero profile, career heroes | `CollectHeroesProfiles` | works; death time and killer only on dead heroes | bgsheroes |
| 16 | GetAccountPrefs | Options load | `OnGetAccountPrefs` | works | real 26/26; bgsheroes |
| 17 | SetAccountPrefs | Options save (server-side options) | `OnSetAccountPrefs` | works (persisted) | bgsheroes |
| 18 | TutorialFlags | tutorial pop-up dismissed | `OnSaveTutorialFlags` | works (persisted) | bgsheroes |
| 19 | GetCosmeticItems | Collection / wardrobe | `GetCollectionAccout` | works | bgsheroes |
| 22 | UndeleteHero | Restore deleted hero | `OnUndeleteHero`: answers the restored hero's digest, which the client adds to its list | works | real (qa10); bgsheroes |
| 23 | GetFallenHeros | Hall of Fallen Heroes | `GetDeadedHeroProfs` | partial: lists archived dead hardcore heroes, but no hero ever becomes dead (see open items) | bgsheroes (hero marked dead by the test) |
| 24 | ArchiveHardcore | dismiss a dead hardcore hero to the Hall | `OnArchiveHardcore` | partial, same reason | bgsheroes |
| 25 | GetDeletedHero | restore offer on hero select | `OnGetDeletedHero` | works | bgsheroes |
| 26 | DeleteFallenHero | remove a fallen hero from the Hall | `OnDeleteFallenHero` | partial, same reason | bgsheroes |
| 27 | ResetHeroStoryProgress | Game Settings, reset campaign progress | `ResetStoryProgress` | works | real 6/26; campaignreset |
| 28 | ForceAccountMigration | none offline | empty answer | ignored-by-design | bgsheroes |
| 29 | EquipCosmeticItem | Collection, equip pet/wings/portrait | `SetCollection` | works | bgsheroes |
| 30 | NumPlayersRequest | online player count | `OnGetNumPlayers` | works | bgsheroes |
| 31 | GetHeroAttributesRequest | not identified | `OnGetHeroAttributes` (level only) | partial: only attribute 153 (level) is answered; never seen from a real client | bgsheroes |
| 32 | ChallengeRiftFetchHeroData | Challenge Rift panel | `GetChallengeRift` | partial: a fixed challenge with a future end time; no Challenge Rift game | real 26/26; bgsheroes |
| 33 | RebirthHeroRequest | Season Rebirth | `RebirthMethod` -> `Toon.RebirthToSeason` | partial: hero becomes a level-1 seasonal hero; its gear stays on it (live mails it to the non-seasonal hero) | bgsheroes |
| 41 | ClientAccountTransferRequest | region transfer | refused with a complete `TransferAccountResponse` (status 1) | ignored-by-design | bgsheroes |
| 120 | GuildCreate | Clans: Create | `CreateGuild` | works | bgsguilds |
| 121 | GuildInvite | Clans: Invite | `InviteToGuild` | works | bgsguilds |
| 122 | GuildInviteResponse | accept/decline a clan invite | `AcceptInviteToGuild` | works | bgsguilds |
| 124 | GuildSetMotd | Clan MOTD | `GuildSetMOTD` | works | bgsguilds |
| 125 | GuildSetNews | post clan news | `GuildSetNews` | works | bgsguilds |
| 127 | GuildModifyRank | rank names/permissions | `GuildModifyRankHandler` | works | bgsguilds |
| 129 / 130 | GuildPromoteMember / GuildDemoteMember | roster promote/demote | `GuildPromoteMember` / `GuildDemoteMember` | works | bgsguilds |
| 131 | GuildSetPlayerNote | roster note | `GuildSetMemberNoteHandler` | works | bgsguilds |
| 132 | GuildId | Leave clan/community | `ExitFromGuild` (leader leaving hands over, last member disbands) | works | bgsguilds |
| 133 | GuildKickMember | Kick | `GuildKickMemberP` | works | bgsguilds |
| 134 | GuildId | Disband | `GuildDisband` | works | bgsguilds |
| 136 | GuildIds | resolve clan names (profiles, chat) | `GetGuildSummaries` | works | bgsguilds |
| 138 | GroupCreate | Communities: Create | `CreateCommunity` | works | bgsguilds |
| 139 | GuildId | guild details | `GetGuildExtendedInfo` | works | bgsguilds |
| 140 / 141 | GuildId | join / leave community chat | `GroupEnterChat` / `GroupExitChat` | works | bgsguilds |
| 144 | GuildSetDescription | description | `GuildSetDescription` | works | bgsguilds |
| 145 | GuildSetLeader | transfer leadership | `GuildSetLeaderHandler` | works | bgsguilds |
| 146 | GuildId | pending invites list | `GetInviteList` | works | bgsguilds |
| 147 | GuildCancelInvite | revoke an invite | `GuildCancelInvite` | works | bgsguilds (call only) |
| 148 | GuildSuggest | Request to join | `GuildSuggest` | works | bgsguilds |
| 149 | GuildSuggestionResponse | answer a join request | `GuildSuggestionResponse` | works (not covered by a check) | code |
| 150 | GuildFetchNews | news tab | `GuildFetchNews` | works | bgsguilds |
| 152 | GuildInvite (own id) | cancel my join request (client string `Error_Clan_RequestToJoin_Cancel`) | `GuildCancelInvite` | works | bgsguilds (call only) |
| 153 | GuildSetSearchSettings | search category/language | `GuildSetSearchSettingsHandler` | works | bgsguilds |
| 154 / 155 | GuildEditNews / GuildDeleteNews | edit/delete news | handlers of the same names | works | bgsguilds |
| 156 | GuildSetLFM | "looking for members" | `GuildLFM` | works | bgsguilds |
| 157 | GroupSetPrivacyLevel | community privacy | `GroupSetPrivacyHandler` | works | bgsguilds |
| 158 | GetPlayerGuilds | someone's clan/communities | `GetPlayerGuildsHandler` | works | bgsguilds |
| 159 | GuildId | roster | `GuildFetchRosterHandler` | works | bgsguilds |
| 190 | GuildSearch | Clan/Community search | `SearchGuilds` | works | bgsguilds |
| 200 | LeaderboardList | Leaderboards | `GetRating` | partial: built from the heroes on this server (no global boards offline) | bgsheroes |
| 201 | LeaderboardFetchScores | Leaderboards, friends/clan scores | `GetRatingAlt` | partial, same | bgsheroes |
| 202 | LeaderboardGetHeroSnapshot | leaderboard hero view | `GetRatingPersonal` | partial, same | bgsheroes |
| 210 | Store.GetProductCategories | Shop | `CurrentStore` | ignored-by-design (`OnlineService.Store.Status=1`, store disabled) | bgsheroes |
| 211 | Store.GetProductList | Shop | `CurrentStore1` | ignored-by-design | bgsheroes |
| 212 | Store.GetPrimaryCurrency | Shop | `CurrentWallet` | ignored-by-design | bgsheroes |
| 213 | Store.GetBalance | Shop | `CurrentPrimaryWallet` | ignored-by-design | bgsheroes |
| 214 | (store, unnamed in the binary) | Shop | empty answer | ignored-by-design | bgsheroes |
| 215 | Store.GetProduct | Shop | empty answer | ignored-by-design | bgsheroes |
| 216 | Store.AcknowledgeMissingLicenses | login | answered as a `CSPullSnapshot` (`TestRequest`) | works (historical answer kept; real clients accept it) | real 26/26; bgsheroes |
| 217 | (store, unnamed in the binary) | Shop | empty answer | ignored-by-design | bgsheroes |
| 230 | AchievementsGetSnapshot | Achievements panel, other players' achievements | `CollectAchivementsSnapshot` (target account honoured) | works | bgsheroes; bountyach |
| 250 | MatchmakingGetStats | Create Game / public game counts | `SwitchParameters` | works | bgsparty |
| 270 | ServiceInitRequest (Warden) | login | `SendWarden3Custom` | ignored-by-design | real 26/26 |
| 271 | ServiceSendDataRequest (Warden) | none | empty answer | ignored-by-design | bgsheroes |
| 290 | HttpProxyRequest | not identified (never seen from a real client) | empty answer | ignored-by-design | bgsheroes |

The server's switch and the client's call sites cover the same 80 ids: nothing the client sends falls
through to `no handler`.

The v1 service's other methods (`GetAchievementsFile`, `GetAllValuesForAttribute`, `GetPlayerVariables`,
`OnGameAccountOnline/Offline`, `PresenceChannelCreated`, `ProcessServerRequest`) are server-to-server or v1-only;
they answer empty (achievements file: the same content handle as login).

## BGS services the client knows

Calls marked `real` were made by real clients; the rest are known to the client's protocol but were not seen.

| Service / method | UI action | Handler | Status | Evidence |
|---|---|---|---|---|
| connection.ConnectionService Connect / KeepAlive / RequestDisconnect | connect, idle, quit | `ConnectionSvc` | works | real 26/26 (KeepAlive 3974 calls) |
| ConnectionService Echo / Bind / Encrypt / ForceDisconnect | none seen | `ConnectionSvc` | works (Echo echoes; others empty) | bgssocial |
| authentication.AuthenticationServer Logon / VerifyWebCredentials / GenerateWebCredentials | login | `AuthenticationService` | works | real 26/26; login |
| AuthenticationServer SelectGameAccount, ModuleMessage, ModuleNotify, GenerateSSOToken | none seen | empty | ignored-by-design | code |
| authentication.v2.client.AuthenticationService | not used by 2.8.0 logins (v1 Logon is) | not registered | ignored-by-design | real logs: v1 only |
| account.AccountService GetAccountState | login | `AccountService` | works | real 26/26; bgssocial |
| AccountService GetGameAccountState / ResolveAccount / GetLicenses / Subscribe / Unsubscribe | none seen | `AccountService` | works | bgssocial |
| AccountService GetCAISInfo / GetGameSessionInfo / GetGameTimeRemainingInfo | play-time limits (China) | empty | ignored-by-design | code |
| session.SessionService CreateSession / DestroySession | login / logout | `SessionService` | works | real 26/26; bgssocial |
| SessionService GetSessionState, MarkSessionsAlive, UpdateSession, RefreshSessionKey | none seen | empty | ignored-by-design | bgssocial |
| presence.PresenceService Subscribe / Unsubscribe / Update / Query | friends' status, party, rich presence | `PresenceService` | works | real 117 Subscribe; presence; bgssocial |
| PresenceService BatchSubscribe / BatchUnsubscribe | none seen | `PresenceService` | works | bgssocial |
| resources.Resources GetContentHandle | rich presence, profanity filter | `ResourceService` -> `/depot/` | works | real 74 calls; depot |
| friends.FriendsService Subscribe | friends list | `FriendService` | works | real 26/26; bgssocial |
| FriendsService SendInvitation / AcceptInvitation / DeclineInvitation / IgnoreInvitation / RevokeInvitation | Add Friend (BattleTag or e-mail), accept/decline | `FriendService` + `FriendManager` | works | bgssocial |
| FriendsService RemoveFriend / ViewFriends / GetFriendList | Remove Friend, friend's friends | `FriendService` | works | bgssocial |
| FriendsService UpdateFriendState / SetAttribute | friend note | `FriendManager.SetFriendAttributes` | partial: kept until the server restarts | bgssocial |
| notification.NotificationService Subscribe / Unsubscribe | login | `NotificationService` | works | real 11/26 |
| NotificationService SendNotification (whisper) | Whisper a friend | `NotificationService` | works: unknown target answers status 4, a logged-out one 316802 (the client prints its own "player offline" text for that code), a target who blocked you 403, a whisper to yourself runs chat commands | bgssocial |
| user_manager.UserManagerService Subscribe / AddRecentPlayers | Recent Players | `UserManagerService` | partial: recent players are kept until the server restarts | real 32 AddRecentPlayers; bgssocial |
| UserManagerService ClearRecentPlayers | Recent Players, clear | `UserManager.ClearRecentPlayers` | partial, same | bgssocial |
| UserManagerService BlockPlayer / UnblockPlayer | Block / Unblock (block list persisted) | `UserManager` | works | bgssocial |
| UserManagerService BlockPlayerForSession | "ignore for this session" | `UserManager.BlockAccountForSession` | works | bgssocial |
| report.ReportService SendReport / SubmitReport | Report player | `ReportService` (new; stored in `reports`) | works | bgssocial |
| channel.ChannelOwner CreateChannel / JoinChannel / ListChannels / GetChannelInfo | party creation, join | `ChannelOwnerService` | works | real 27 CreateChannel; party; bgsparty |
| ChannelOwner SubscribeChannel | chat channel | `ChannelOwnerService` | works | code |
| channel.Channel UpdateChannelState | Game Settings in a party (mode, act, quest, difficulty, privacy) | `ChannelService` | works: Resume uses the hero's save; a chosen quest is kept; the leader's cleared `D3.Party.SearchForPublicGame.Params` reaches members empty, else their Join Game fails with 300005 (#205) | real 248 calls; bgsparty |
| Channel UpdateMemberState | party member state, Promote to leader | `ChannelService` | works | real 32 calls; bgsparty |
| Channel RemoveMember | Leave party, Kick | `ChannelService` | works | real 13 calls; bgsparty; party |
| Channel SendMessage | party chat | `ChannelService` / `Channel.SendMessage` | works | real 1; bgsparty |
| Channel Dissolve | none seen | `ChannelService` | works | bgsparty |
| channel_invitation.ChannelInvitationService Subscribe / SendInvitation / AcceptInvitation | Invite to party, accept | `ChannelInvitationService` | works | real 13 SendInvitation/AcceptInvitation; bgsparty |
| ChannelInvitationService DeclineInvitation / RevokeInvitation | decline, cancel invite | `ChannelInvitationService` | works | code |
| ChannelInvitationService SuggestInvitation | "ask the leader to invite" | `ChannelInvitationService` | works: the leader (approval id) gets the suggestion | bgsparty |
| ChannelInvitationService ListChannelCount | none seen | `ChannelInvitationService` | works | bgsparty |
| matchmaking.GameRequest QueueMatchmaking | Start Game / public game / join a friend's game | `GameRequestService` + `GameFactoryManager` | works | real 13; full |
| GameRequest JoinGame | Resume Game into the party's game, leader pull | `GameRequestService` | works; an unknown game now gets result 31001 instead of no answer | real 3; rejoin; bgsparty |
| GameRequest CancelMatchmaking | cancel search | empty | works (games start at once, nothing to cancel) | code |
| diag.DiagService | client diagnostics | not registered | ignored-by-design (never called) | real logs |
| session.v2.server.SessionService | server-side API | not registered | ignored-by-design | code |
| Listener services (AccountNotify, AuthenticationClient, ChallengeNotify, ChannelSubscriber, ChannelInvitationNotify, FriendsNotify, GameRequestListener, NotificationListener, SessionListener, UserManagerNotify) | server-to-client notifications | sent by the server | works | real clients |

### Create Game settings (QueueMatchmaking `GameCreateParams`)

| Setting | Handling | Evidence |
|---|---|---|
| Campaign, Resume | act/quest/step from the hero's save (`GameDescriptor`, #125) | questresume; real clients |
| Campaign, Choose Quest | the chosen act/quest/step becomes the hero's save | bgsparty (party path); campaignreset |
| Adventure Mode | act 3000, game tag kept | bgsparty; real clients (rifts, 2026-12-11) |
| Difficulty (Normal .. Torment XVI) | `HandicapLevel` -> game difficulty | bgsparty; difficulties (in game) |
| Public / private | creation flags 256 / 262400 make a game public; QueueMatchmaking joins a public game with a free slot | full |
| Challenge Rift / Portals (game type 9) | counted in matchmaking stats; no Challenge Rift game | bgsparty |
| Join a friend / party leader | GameRequest JoinGame, party pull | rejoin; real clients (#119, #123) |

## REST (HTTP listener)

| Path | UI action | Handler | Status | Evidence |
|---|---|---|---|---|
| `GET /battlenet/login` | login form | `RestSession.HandleConnectRequest` | works | real 26/26; login |
| `POST /battlenet/login` | login (any address case; empty or truncated body is 400) | `RestSession.HandleLoginRequest` | works | real 26/26; login |
| `GET/HEAD /depot/<sha256>.<usage>` | achievements, rich presence, profanity files | `REST/Depot.cs` | works | depot; real (2026-12-02) |
| `/client/alert` | client alert text | `HandleInfoRequest` | works | code |

## Features that do not exist offline

Real-money shop (store disabled through `OnlineService.Store.Status=1`, every store request answered), global
leaderboards (local boards only), Facebook/Google links, region transfers, Warden, Blizzard news (the main-menu
news is fetched by the client from Blizzard web hosts, not through this server). Each is answered cleanly or
never asked.

## Open items

- **Hardcore death is not persisted in-game**: a dead hardcore hero is revived like a softcore one, so
  `Toon.Dead` is never set and the Hall of Fallen Heroes (ids 23, 24, 26) stays empty. The BGS side is ready;
  the game server needs to mark the hero dead (and keep it out of games). Belongs to the in-game work.
- Recent players and friend notes live in memory only (lost when the server restarts).
- Season Rebirth leaves the hero's gear on it.
- Request 31 (GetHeroAttributesRequest): the client's use is not identified; only the level is answered.
