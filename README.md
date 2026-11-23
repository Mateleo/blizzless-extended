![](pictures/logo.png)

# DiIiS for Diablo III 2.8.0

DiIiS is an open-source local server for [Diablo III: Reaper of Souls](https://eu.diablo3.blizzard.com). This fork runs it with the current Battle.net client, **2.8.0.99920**, reads game data from your own Diablo III install, and runs natively on Linux and Windows or in Docker. It's a work in progress; the [changelog](CHANGELOG.md) lists what has changed. For the 2.7.4 client, use [upstream DiIiS](https://github.com/blizzless/blizzless-diiis).

[Disclaimer and project philosophy](disclaimer.md)

## What you need

- **Diablo III 2.8.0.99920**, installed and updated through the Battle.net app. On Linux, install Battle.net with Wine, Proton, Lutris or Steam (as a non-Steam game). The server reads the game's data from that folder, so server and client always match.
- **One of:**
  - Docker, with Compose (Docker Desktop on Windows and macOS)
  - the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and PostgreSQL. On Linux you also need git, cmake, make and a C/C++ compiler: `sudo apt install git cmake build-essential` on Debian and Ubuntu, `sudo pacman -S git cmake base-devel` on Arch, `sudo dnf install git cmake gcc-c++ make` on Fedora.

Your **Diablo III folder** is the one that contains `.build.info` and `x64/Diablo III64.exe`, for example `C:\Program Files (x86)\Diablo III`. On Linux it's inside the Wine prefix, like `~/Games/battlenet/drive_c/Program Files (x86)/Diablo III`.

Get the code with its CascLib submodule:

```sh
git clone --recursive https://github.com/Mateleo/blizzless-diiis-linux.git
cd blizzless-diiis-linux
```

## 1. Start the server

Pick one of the three ways below.

### Docker

1. Put your Diablo III folder in a `.env` file next to `docker-compose.yml`:
   ```sh
   D3_GAME_DIR='/home/you/Games/battlenet/drive_c/Program Files (x86)/Diablo III'
   ```
   On Windows: `D3_GAME_DIR='C:\Program Files (x86)\Diablo III'`. Keep the single quotes.
2. Build and start the server and its database:
   ```sh
   docker compose up -d --build
   ```
   The first start creates the databases and takes a minute to load the game data. `docker compose logs -f server` shows progress.
3. The server console is where you create accounts. Open it with `docker attach diiis-server`. Leave it with Ctrl+P, then Ctrl+Q; Ctrl+C stops the server.

The server's login certificate is written to `data/cert/`. The launchers below find it there.

### Linux

1. Start PostgreSQL. With Docker, `docker compose up -d db` starts only the database, already set up.

   To use your distribution's PostgreSQL instead, set the `postgres` password to `postgres` and create the databases:
   ```sh
   sudo -u postgres psql -c "ALTER USER postgres PASSWORD 'postgres'"
   sudo -u postgres psql -f db/initdb/dump.sql
   ```
2. Build. The first build also compiles CascLib, the library that reads the game data.
   ```sh
   dotnet publish src/DiIiS-NA/Blizzless.csproj -c Release -o publish
   ```
3. In `publish/config.ini`, set your Diablo III folder under `[Storage]`:
   ```ini
   GameDataPath = /home/you/Games/battlenet/drive_c/Program Files (x86)/Diablo III
   ```
4. Run it from that folder:
   ```sh
   cd publish && ./Blizzless
   ```

### Windows

1. Start PostgreSQL. With Docker Desktop, `docker compose up -d db` starts only the database, already set up.

   Or install [PostgreSQL](https://www.enterprisedb.com/downloads/postgres-postgresql-downloads), give the `postgres` user the password `postgres`, and create the databases from PostgreSQL's `bin` folder (for example `C:\Program Files\PostgreSQL\17\bin`):
   ```bat
   psql -U postgres -f db\initdb\dump.sql
   ```
2. Build:
   ```bat
   dotnet publish src\DiIiS-NA\Blizzless.csproj -c Release -o publish
   ```
3. Run `publish\Blizzless.exe`. It finds the Battle.net install of Diablo III by itself. If it doesn't, set `GameDataPath` under `[Storage]` in `publish\config.ini`.

If your `postgres` password isn't `postgres`, change it in `publish/database.Account.config` and `publish/database.Worlds.config`. If the server stops with `Failed to connect to 127.0.0.1:5432`, the database isn't running.

## 2. Create an account

In the server console:

```
!account add you@ YourPassword YourTag
```

This creates the login `you@` with a password of 8 to 16 characters and the BattleTag `YourTag`. Add `owner` at the end for an account that can use [GM commands](docs/commands-list.md).

## 3. Play

The launchers point the Battle.net login hosts at your server while the game runs and switch them back when it closes. They also send Blizzard's telemetry and crash-report hosts nowhere. The first time, they trust your server's certificate, which the server creates on its first start.

**Windows:** run `play.bat` and click Yes on the Windows prompts. `play.bat -Undo` removes the redirect and the certificate.

**Linux:** tell `play.sh` where the game is and how to run it, in the environment or in `.env`:

```sh
D3_GAME_DIR='/home/you/Games/battlenet/drive_c/Program Files (x86)/Diablo III'
WINEPREFIX='/home/you/Games/battlenet'
D3_RUN='wine'          # or umu-run (with PROTONPATH set), lutris-wine, ...
```

Then run `./play.sh`. It asks for sudo to edit `/etc/hosts` and to add the certificate to the system store, which Wine and Proton read. `./play.sh --undo` removes both.

Log in with the account from step 2.

<details>
<summary>Doing it by hand</summary>

- Trust the server's CA certificate, `D3Offline-LocalCA.cer`. The native server writes it to `%LOCALAPPDATA%\D3Offline` on Windows and `~/.local/share/D3Offline` on Linux; the Docker one writes it to `data/cert`. On Windows, import it under Current User > Trusted Root Certification Authorities. On Linux, convert it to PEM (`openssl x509 -inform DER -in D3Offline-LocalCA.cer -out d3offline.crt`) and add it to the system store.
- Add these lines to the hosts file (`C:\Windows\System32\drivers\etc\hosts` or `/etc/hosts`). The Battle.net app can't connect while they're there.
  ```
  127.0.0.1 us.actual.battle.net
  127.0.0.1 eu.actual.battle.net
  ```
- Start `x64\Diablo III64.exe -launch` from the Diablo III folder.

</details>

### Playing on a LAN

On the server, set `BindIP` under `[Battle-Server]` and `[Game-Server]`, and `IP` under `[REST]`, to `0.0.0.0`. Set `PublicIP` under `[REST]` and `[NAT]` to the server's LAN address. Each player points the hosts entries at that address instead of 127.0.0.1, and creates or joins a public game.

## Configuration

`config.ini` holds the network settings and the [game world settings](docs/game-world-settings.md) (rates, multipliers, waypoints). Any value can also come from an environment variable named `DIIIS_<SECTION>_<KEY>`, like `DIIIS_GAMESERVER_BINDIP=0.0.0.0` for `BindIP` under `[Game-Server]`; `DIIIS_DB_HOST` sets the database host. The Docker image uses these.

The server listens on 1119 (login), 1345 (game), 8083 (REST) and 9800.

## Development

- [tests/HeadlessPlay](tests/HeadlessPlay/README.md) runs the real game server with bot players, including an autopilot that plays the campaign.
- [tests/CombatRegression](tests/CombatRegression/README.md) checks combat and item rules.
- [docs/2.8.0-compatibility.md](docs/2.8.0-compatibility.md) describes what changed for the 2.8.0 client.

Report bugs on the [issue tracker](https://github.com/Mateleo/blizzless-diiis-linux/issues) using the [report form](docs/report-form.md).
