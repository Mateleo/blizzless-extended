# Campaign regression checks for 1.8

## Quick check across Acts I–V

From the repository root, with the same game install, published configuration and running
PostgreSQL used by HeadlessPlay, run the following command. Pick a new results directory.

```bash
tests/HeadlessPlay/campaign-gate.sh /tmp/campaign-01 --publish publish --game ../game
```

This runs eight scenarios and audits their combined trace. The two-player escort scenario
loads the opening world of every act, replaces a shared NPC with an escort, simulates losing
a melee target and checks that each client receives catch-up legs of at most 12 units,
followed by dismissal and removal. Trace sampling for this scenario starts after the
deliberate displacement that sets up the chase. It uses a test NPC when no
interactive NPC is visible to both players, as at the Act IV entrance. It checks the source
and escort IDs against both TCP clients and the pilot snapshot. The Adria scenario uses the
actual Act III armory variants at 93595/8 and 101758/10, moving both bots there to check
their actor messages. The other scenarios exercise login, party changes, reconnects, quest
resume, map markers and campaign resets.

The script runs a temporary build and keeps the trace, server log and results together.
For concurrent runs, supply distinct `--db` and `--port` values. A nonzero exit indicates a
scenario failure, a finding, an unreadable trace or missing act coverage. `--all-acts`
requires samples from five acts. It does not imply completion of five campaigns.

## Audit a playthrough

Use the same checker around a normal HeadlessPlay command. Put checker arguments before
`--headless`. A failing playthrough still gets analyzed. Build the Release binary first as shown below.

```bash
~/.dotnet/dotnet build tests/HeadlessPlay -c Release
hp=tests/HeadlessPlay/bin/Release/net10.0/linux-x64/HeadlessPlay.dll
audit=tools/campaign-audit/campaign_audit.py
python3 "$audit" /tmp/rescue.jsonl --require 72095/28 --require 72095/43 \
  --require 72095/11 --require 72095/15 --require 72095/19 \
  --headless ~/.dotnet/dotnet "$hp" --publish publish --game ../game \
  act1cain act1conv

python3 "$audit" /tmp/solo-walk.jsonl --require 72095/28 --require 72095/43 \
  --require 72095/11 --require 72095/15 --require 72095/19 \
  --headless ~/.dotnet/dotnet "$hp" --publish publish --game ../game \
  --bots 1 --act1-quest 72095 --act1-step 7 act1

python3 "$audit" /tmp/act-iv.jsonl --require 112498/15 \
  --headless ~/.dotnet/dotnet "$hp" --publish publish --game ../game \
  --act 300 --autoplay-bots 2 --autoplay-until 113910 autoplay
```

The first example runs the 1.7 two-player Rescue Cain and conversation scenarios.
The gate uses town Leah and the fight uses cellar Leah. Step 11 covers the ledge
cinematic, step 15 the guard, and step 19 both the passage and garden walks. A skip
or party departure cannot satisfy the full cinematic requirement. HeadlessPlay
also checks the interruption and resume paths using decoded messages.

Run the solo walk too. It takes the road out of town where the two-player scenario
uses the waypoint. This exposes escorts that can reach a stationary hero but lose
ground during a sustained run.

Act arguments are 0, 100, 200, 300 and 400. Run each starting act independently so a stall
in one cannot hide a later act. Autoplay uses assistance by default. See the
[HeadlessPlay guide](../tests/HeadlessPlay/README.md) for unassisted play and checkpoint limits.
To record only, add `--campaign-trace PATH` directly to HeadlessPlay. This overwrites PATH.
To audit an existing recording, run `python3 "$audit" PATH`. Use a separate file per process.

## Record real clients

Run a server built from the same revision with the existing local `[REST] PilotDebug = true`
setting. While both heroes play manually or via a pilot script, record in another terminal.

```bash
python3 tools/campaign-audit/campaign_audit.py /tmp/native.jsonl \
  --record Taren Neris --seconds 180 --shots /tmp/native-shots
```

List the heroes in client order. `--shots` runs `$D3C <client> shot FILE` (default `d3c` on `PATH`), the
screenshot command of a real-client harness; omit it without one. The recorder reads the pilot endpoint at
`D3PILOT_HOST` (default 127.0.0.1) and `D3PILOT_PORT` (default 8083). Screenshots are taken
on the first sample and each change of game, world or step. Keep traces and screenshots
local as they include hero names and gameplay. Disable PilotDebug after testing.

## Interpreting results

Each sample includes quest, step, world, player, monotonic time, game tick, actor IDs,
per-player reveal state, quest range, positions, movement destinations, AI action and the
last accepted escort attack tick. A power can start and finish between samples. A selected
target alone cannot prove an attack ran. An accepted attack still does not prove damage.

* The checker tracks each hero separately and flags persistent stale reveals, same-position
  NPCs, nearby copies of named actors, missing or distant escorts, large jumps and skeletons
  sharing a destination. World changes and sampling gaps reset movement comparisons.
* Completed steps have additional expectations in `EXPECTED` and `ESCORTS`. These include
  the cellar wave, Leah's combat, Cain and Leoric, the Enchantress, Tyrael, Ghom, Iskatu,
  Lorath and the Mystic. An observer away from the Old Ruins gate cannot satisfy its check.
* A recording ending mid-step cannot prove the whole step. Repeat `--require QUEST/STEP`
  for transitions that must be observed. Global quest changes can also reach remote party
  members. Check the observer's location when reviewing missing actors.
* Treat movement thresholds and cast counts as review findings. Four samples per second can
  miss brief events. A server reveal cannot prove a client rendered a model, animation or
  effect. Review native captures for those details. For each confirmed defect, add a focused
  failing trace test and, where possible, a game-data scenario checking both clients.

CI runs the offline trace tests with `python3 -m unittest discover -s tools/campaign-audit`.
Game-data scenarios require the local installation.
