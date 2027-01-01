<p align="center">
  <img src="pictures/banner.jpg" alt="Blizzless Extended" width="100%">
</p>

<p align="center">
  <b>Your own Diablo III: Reaper of Souls server. Offline, on the current Battle.net client, on Linux or Windows.</b>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/client-2.8.0.99920-e85a1b?style=for-the-badge" alt="Client 2.8.0.99920">
  <img src="https://img.shields.io/badge/Linux%20%C2%B7%20Windows%20%C2%B7%20Docker-2b2b2b?style=for-the-badge&logo=linux&logoColor=white" alt="Linux, Windows, Docker">
  <img src="https://img.shields.io/badge/.NET-10-512bd4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10">
  <img src="https://img.shields.io/badge/license-AGPL--3.0-6b6b6b?style=for-the-badge" alt="AGPL-3.0">
</p>

<p align="center">
  <a href="https://github.com/sponsors/Mateleo"><img src="https://img.shields.io/badge/Sponsor_on_GitHub-b42368?style=for-the-badge&amp;logo=githubsponsors&amp;logoColor=white" alt="Sponsor Mateleo on GitHub"></a>
</p>

<p align="center">
  <a href="#-whats-new">What's new</a> ·
  <a href="#-screenshots">Screenshots</a> ·
  <a href="#-system-requirements">Requirements</a> ·
  <a href="#-get-playing">Get playing</a> ·
  <a href="#play-with-friends">Multiplayer</a> ·
  <a href="CHANGELOG.md">Patch notes</a> ·
  <a href="CONTRIBUTING.md">Contributing</a>
</p>

---

**Blizzless Extended** is a heavily reworked fork of [Blizzless DiIiS](https://github.com/blizzless/blizzless-diiis), the open-source Diablo III server. Upstream is stuck on the old 2.7.4 client and Windows. Here you play with the game you already have installed from Battle.net, today's version, and run the server wherever you like. Create a hero, play the campaign start to finish, farm rifts and gamble with Kadala, solo or with friends on your LAN.

> [!NOTE]
> You need your own copy of Diablo III. Nothing here connects to Blizzard's servers.

## Donations

If you enjoy Blizzless Extended, you can [sponsor Mateleo on GitHub](https://github.com/sponsors/Mateleo) to support development and testing. Donations are entirely optional.

## ✨ What's new

Hundreds of changes since upstream. Here are the big ones; the [full patch notes](CHANGELOG.md) list everything.

<table>
<tr>
<td width="50%" valign="top">

### 🎮 The latest client
Plays with **Diablo III 2.8.0.99920**, the latest client, the one Battle.net installs today. Upstream needs the 2.7.4 client, which you can't download anymore. The server reads the game data straight from your install, so they always match.

</td>
<td width="50%" valign="top">

### 🐧 Linux, Windows, Docker
Runs natively on Linux (Wine, Proton, Lutris, Steam) and Windows, or in one `docker compose up`. One script, `play.sh` or `play.bat`, logs you in and cleans up when you quit.

</td>
</tr>
<tr>
<td valign="top">

### ⚔️ The whole campaign, Acts I–V
Dozens of quest softlocks fixed, and story scenes, boss powers and side events matched to the live game. An autopilot bot plays through the full campaign to catch the next bug before you do.

</td>
<td valign="top">

### 💎 Loot that feels like live
Smart Loot for your class, legendaries from the game's real drop table (Firebird's, Raekor's, Inna's and friends finally drop), live stat ranges, **Ancient** items, and proper loot on Torment VII to XVI.

</td>
</tr>
<tr>
<td valign="top">

### 🧊 Kanai's Cube, Kadala, Urshi
Upstream's cube only opened the cow level. Now Reforge, Upgrade Rare, Convert Set and material conversion work. Kadala gambles, artisans craft in bulk, the Mystic enchants, and gem upgrades stick.

</td>
<td valign="top">

### 🔥 Builds that work
Wizard legendaries wired up: Convention of Elements, Etched Sigil, Twisted Sword, Mantle of Channeling, Aquila, Stone of Jordan and more. **Legacy of Dreams** works, and legendary gem ranks are saved.

</td>
</tr>
<tr>
<td valign="top">

### ⚡ Smooth combat
Much less lag in big fights. Monsters are where you see them, tornadoes keep moving, Teleport is instant, Arcane Torrent ticks with your attack speed. A [combat meter overlay](docs/combat-meter.md) shows every hit.

</td>
<td valign="top">

### 🔒 Private by default
Each install makes its own login certificate (upstream shipped one shared key that anyone could read). Telemetry and crash reports are blocked while you play.

</td>
</tr>
</table>

<details>
<summary><b>Side by side with upstream</b></summary>

| | Upstream DiIiS | Blizzless Extended |
|---|---|---|
| Game client | 2.7.4 | **2.8.0**, the one Battle.net installs |
| Runs on | Windows | **Linux, Windows, Docker** |
| Game data | 430 MB of bundled 2.7.4 files | **Read from your own install** |
| Logging in | Edit hosts and import a certificate by hand | **`play.sh` / `play.bat`** |
| Campaign | Many quests can softlock | **Acts I–V, played through end to end by an autopilot bot** |
| Loot | Ignores your class; many sets never drop | **Smart Loot, live drop table, Ancients** |
| Kanai's Cube | Cow level only | **Reforge, Upgrade Rare, Convert Set, materials** |
| Kadala | Doesn't gamble | **Gambles at any level** |
| Rifts | Some maps can't be finished | **Every rift map finishes, solo or in a party** |
| Endgame | No Greater Rifts, Paragon or Torment scaling | **Greater Rifts with Urshi, Paragon, Normal to Torment XVI** |
| Modes & Altar | No Set Dungeons, Challenge Rifts or Altar of Rites | **All 28 Set Dungeons, weekly Challenge Rifts, Altar of Rites (26 seals)** |
| Client coverage | Many client messages silently dropped | **All 203 PC 2.8.0 game-server requests handled (party votes, Mystic choice, Identify All, Open World reset)** |
| Legendary gems | Rank lost on relog | **Ranks saved; Legacy of Dreams works** |
| Parties | Invites, trading and the profile don't work | **Native invites, trading, hero profile and character sheet** |
| Runtime | .NET 7 (out of support) | **.NET 10** |

Every change is in the [patch notes](CHANGELOG.md).

</details>

## 📸 Screenshots

<p align="center">
  <img src="pictures/screenshots/hero-select-crusader.jpg" alt="Level 70 Crusader in the full Armor of Akkhan, Paragon 1000" width="100%">
</p>

<table>
<tr>
<td width="50%"><img src="pictures/screenshots/greater-rift-crusader-combat.jpg" alt="An Akkhan Crusader tearing through a pack at Torment XVI"></td>
<td width="50%"><img src="pictures/screenshots/hero-select-necromancer.jpg" alt="Level 70 Necromancer in the full Trag'Oul set, Paragon 1000"></td>
</tr>
<tr>
<td><img src="pictures/screenshots/greater-rift-portal.jpg" alt="Opening a Greater Rift in New Tristram"></td>
<td><img src="pictures/screenshots/collection-wings.jpg" alt="The wings collection"></td>
</tr>
<tr>
<td><img src="pictures/screenshots/set-items.jpg" alt="Set item tooltip"></td>
<td><img src="pictures/screenshots/kadala.jpg" alt="Gambling with Kadala"></td>
</tr>
</table>

<details>
<summary><b>More screenshots</b></summary>

<table>
<tr>
<td width="50%"><img src="pictures/screenshots/greater-rift.jpg" alt="A Greater Rift portal"></td>
<td width="50%"><img src="pictures/screenshots/transmog.jpg" alt="New transmog unlocked"></td>
</tr>
<tr>
<td><img src="pictures/screenshots/new-tristram.jpg" alt="New Tristram"></td>
<td><img src="pictures/screenshots/new-tristram-2.jpg" alt="New Tristram at night"></td>
</tr>
<tr>
<td><img src="pictures/screenshots/character-sheet.jpg" alt="Character details"></td>
<td><img src="pictures/screenshots/materials.jpg" alt="Crafting materials"></td>
</tr>
</table>

</details>

## 🖥️ System requirements

**The game:** Diablo III with Reaper of Souls, version **2.8.0.99920**, installed through the Battle.net app (about 25 GB). Your PC needs to run the game itself; see Blizzard's requirements.

**The server:**

| | Solo, on your gaming PC | LAN host for up to 4 players |
|---|---|---|
| **CPU** | Any 64-bit quad-core | 6+ cores (Ryzen 5, Core i5 or better) |
| **Memory** | 4 GB free (16 GB total with the game) | 8 GB |
| **Disk** | 1 GB, plus your Diablo III install | 2 GB, plus your Diablo III install |
| **OS** | Linux, Windows 10/11, or anything with Docker | same |
| **Software** | Docker, **or** the .NET 10 SDK + PostgreSQL | same |

With a game running, the server uses about 1.6 GB of RAM, and it loads the game data in about 4 seconds.

## 🚀 Get playing

Three steps: start the server, make an account, launch the game.

First, find your **Diablo III folder**: the one with `.build.info` and `x64/Diablo III64.exe` in it. On Windows that's usually `C:\Program Files (x86)\Diablo III`. On Linux it's inside your Wine prefix, like `~/Games/battlenet/drive_c/Program Files (x86)/Diablo III`.

Then grab the code:

```sh
git clone --recursive https://github.com/Mateleo/blizzless-extended.git
cd blizzless-extended
```

> [!TIP]
> Rather not build it? Each [release](https://github.com/Mateleo/blizzless-extended/releases) has the server ready-built for Linux and Windows. Unpack it, set up PostgreSQL as in the steps below (the database script is `db/dump.sql`), and run `server/Blizzless` or `server\Blizzless.exe`. It needs the [.NET 10 runtime](https://dotnet.microsoft.com/download/dotnet/10.0) instead of the SDK.

### 1. Start the server

The easiest way is **Docker** (Docker Desktop on Windows and macOS).

1. Create a `.env` file next to `docker-compose.yml` with your Diablo III folder, in single quotes:
   ```sh
   D3_GAME_DIR='/home/you/Games/battlenet/drive_c/Program Files (x86)/Diablo III'
   ```
2. Start everything:
   ```sh
   docker compose up -d --build
   ```
   The first start takes a minute to load the game data. Watch it with `docker compose logs -f server`.

<details>
<summary><b>Without Docker, on Linux</b></summary>

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), PostgreSQL, git, cmake and a C/C++ compiler (`sudo apt install git cmake build-essential` on Debian/Ubuntu, `sudo pacman -S git cmake base-devel` on Arch, `sudo dnf install git cmake gcc-c++ make` on Fedora).

1. Start PostgreSQL. `docker compose up -d db` gives you one that's already set up. To use your distribution's instead:
   ```sh
   sudo -u postgres psql -c "ALTER USER postgres PASSWORD 'postgres'"
   sudo -u postgres psql -f db/initdb/dump.sql
   ```
2. Build:
   ```sh
   dotnet publish src/DiIiS-NA/Blizzless.csproj -c Release -o publish
   ```
3. In `publish/config.ini`, under `[Storage]`, set `GameDataPath` to your Diablo III folder.
4. Run it: `cd publish && ./Blizzless`

</details>

<details>
<summary><b>Without Docker, on Windows</b></summary>

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and PostgreSQL.

1. Start PostgreSQL. With Docker Desktop, `docker compose up -d db` gives you one that's already set up. Or install [PostgreSQL](https://www.enterprisedb.com/downloads/postgres-postgresql-downloads), give the `postgres` user the password `postgres`, and from PostgreSQL's `bin` folder run:
   ```bat
   psql -U postgres -f db\initdb\dump.sql
   ```
2. Build:
   ```bat
   dotnet publish src\DiIiS-NA\Blizzless.csproj -c Release -o publish
   ```
3. Run `publish\Blizzless.exe`. It finds your Diablo III install by itself. If it doesn't, set `GameDataPath` under `[Storage]` in `publish\config.ini`.

</details>

If your `postgres` password isn't `postgres`, change it in `publish/database.Account.config` and `publish/database.Worlds.config`. `Failed to connect to 127.0.0.1:5432` means the database isn't running.

### 2. Create your account

Type this in the server console (with Docker, open it with `docker attach diiis-server` and leave with Ctrl+P then Ctrl+Q):

```
!account add you@ YourPassword YourTag owner
```

That's the login `you@`, a password of 8 to 16 characters, and the BattleTag `YourTag`. `owner` unlocks the GM commands (`!commands` lists them in game: spawn items, teleport, level up, unlock achievements…). Leave it off for friends' accounts.

### 3. Launch the game

**Windows:** run `play.bat` and click Yes on the prompts.

**Linux:** tell `play.sh` where the game is and how you run it, in `.env` or your environment:

```sh
D3_GAME_DIR='/home/you/Games/battlenet/drive_c/Program Files (x86)/Diablo III'
WINEPREFIX='/home/you/Games/battlenet'
D3_RUN='wine'          # or umu-run (with PROTONPATH set), lutris-wine, ...
```

then run `./play.sh`. It asks for sudo once to trust the server's certificate and redirect the login.

Log in with your account, and you're in Sanctuary.

The launcher points the game at your server only while it's running, and puts everything back when you quit. `play.bat -Undo` or `./play.sh --undo` removes the certificate too.

<details>
<summary><b>Doing it by hand</b></summary>

- Trust the server's certificate, `D3Offline-LocalCA.cer`. The server writes it to `%LOCALAPPDATA%\D3Offline` on Windows, `~/.local/share/D3Offline` on Linux, and `data/cert` with Docker. On Windows, import it under Current User > Trusted Root Certification Authorities. On Linux, convert it to PEM (`openssl x509 -inform DER -in D3Offline-LocalCA.cer -out d3offline.crt`) and add it to the system store.
- Add these lines to your hosts file (`C:\Windows\System32\drivers\etc\hosts` or `/etc/hosts`). The Battle.net app can't connect while they're there.
  ```
  127.0.0.1 us.actual.battle.net
  127.0.0.1 eu.actual.battle.net
  ```
- Start `x64\Diablo III64.exe -launch` from the Diablo III folder.

</details>

## Play with friends

Up to four players per game, on your LAN.

1. On the server, in `config.ini`: set `BindIP` under `[Battle-Server]` and `[Game-Server]`, and `IP` under `[REST]`, to `0.0.0.0`. Set `PublicIP` under `[REST]` and `[NAT]` to the server's LAN address, and `Public` under `[REST]` to `true`.
2. Make an account for each friend.
3. Each player points their hosts entries at the server's address instead of `127.0.0.1`, then creates or joins a **public** game.

Party invites, **trading** (right-click a party portrait, then **Trade**), Teleport to Player and party chat all work from the client's own buttons. Monster health scales with the party, like on live.

## Tweak your world

`config.mods.json` holds the game world settings: XP, gold and drop rates, monster and boss strength, potions, unlocking every waypoint and more. Adventure Mode is off until you set `Enabled` under `AdventureMode` there to `true`.

`config.ini` holds the network settings. Any of its values can also come from an environment variable named `DIIIS_<SECTION>_<KEY>`, for example `DIIIS_GAMESERVER_BINDIP=0.0.0.0`.

The server uses TCP ports 1119 (login), 1345 (game) and 8083 (login page and client files).

## For tinkerers

- [Contributing guide](CONTRIBUTING.md) covers local setup, code standards, and running the test suites.
- [HeadlessPlay](tests/HeadlessPlay/README.md) runs the real server with bot players, including the autopilot that plays the campaign.
- [CombatRegression](tests/CombatRegression/README.md) checks combat and item rules.
- [2.8.0 compatibility notes](docs/2.8.0-compatibility.md) explain what changed in the client and its data, and what is still open.
- [Legendary powers and Kanai's Cube](docs/legendary-powers.md) lists which powers have an effect.

Found a bug? Open an [issue](https://github.com/Mateleo/blizzless-extended/issues).

## Credits

Built on [Blizzless DiIiS](https://github.com/blizzless/blizzless-diiis) and the 2.8.0 work in [Noxeramas' fork](https://github.com/Noxeramas/blizzless-diiis). All credit for the original server goes to the DiIiS developers. Game data is read with [CascLib](https://github.com/ladislav-zezula/CascLib).

Not affiliated with or endorsed by Blizzard Entertainment. Diablo is a trademark of Blizzard Entertainment, Inc. Licensed under [AGPL-3.0](LICENSE).
