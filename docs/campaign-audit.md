# Campaign checks

Three ways to look for story bugs, from quick to thorough. Scenarios and autoplay are described in the
[HeadlessPlay guide](../tests/HeadlessPlay/README.md).

| Command | What it does |
| --- | --- |
| `tests/HeadlessPlay/campaign-gate.sh NEW_DIR --publish publish --game ../game` | Eight scenarios (escorts and Adria in all acts, party, rejoin, quest resume, markers, reset) and an audit of their combined trace. Not a playthrough |
| `tests/HeadlessPlay/solo-act.sh ACT NEW_DIR --game ../game` | One bot plays a whole act, with the playthrough detectors and the audit. The check for shared changes |
| `tools/campaign-audit/campaign_audit.py` | Audits one HeadlessPlay run, an existing trace, or real clients |

The gate needs a running PostgreSQL. Runs side by side need their own `--db` and `--port`.

## Audit a run

Checker arguments go before `--headless`; everything after it is a HeadlessPlay command. A failing run is still audited.

```bash
dotnet build tests/HeadlessPlay -c Release
hp=tests/HeadlessPlay/bin/Release/net10.0/linux-x64/HeadlessPlay.dll
audit=tools/campaign-audit/campaign_audit.py
python3 "$audit" /tmp/rescue.jsonl --require 72095/28 --require 72095/11 \
  --headless dotnet "$hp" --publish publish --game ../game act1cain act1conv
```

`--require QUEST/STEP` fails the audit when that step was not seen through its transition. To record only, pass
`--campaign-trace PATH` to HeadlessPlay (it overwrites PATH); `python3 "$audit" PATH` audits a recording.

## Record real clients

Run a server of the same revision with `[REST] PilotDebug = true`, and in another terminal, while the heroes play:

```bash
python3 tools/campaign-audit/campaign_audit.py /tmp/native.jsonl \
  --record Taren Neris --seconds 180 --shots /tmp/native-shots
```

List the heroes in client order. `--shots` runs `$D3C <client> shot FILE` (default `d3c` on `PATH`) at each change of game,
world or step. The endpoint is `D3PILOT_HOST` (default 127.0.0.1) and `D3PILOT_PORT` (default 8083). Traces and
screenshots contain hero names: keep them local, and turn PilotDebug off afterwards.

## Reading the result

- Flagged per hero: actors that stay unrevealed, NPCs on one spot, copies of a named actor, missing or distant escorts, large
  jumps, and skeletons that share a destination. World changes and gaps in the samples reset the movement checks.
- `EXPECTED` and `ESCORTS` in the script hold what a completed step must have shown. Quest changes reach the whole party, so
  look at where the hero was before you believe a missing actor.
- There are four samples a second: short events can be missed. An accepted attack doesn't prove damage, and a server reveal
  doesn't prove that the client drew the actor.
- For a confirmed bug, add a failing trace test (`python3 -m unittest discover -s tools/campaign-audit`, run by CI) or a
  scenario.
