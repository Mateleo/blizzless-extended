# Client harness

Scripts that drive two real 2.8.0 clients on a Linux host (wine/umu under headless sway) for native-flow
playtests. Copy them to `<d3offline>/tools/` and run them from `<d3offline>`. They expect the layout of the
mimas checkout: `game/` + `prefix/` for client 1 and `party-client/` for client 2. Logins come from
`.secrets/agents/*.env` (`D3OFF_LOGIN`, `D3OFF_PASSWORD`); those files are never committed.

| Script | What it does |
| --- | --- |
| `d3c <1\|2> up\|down\|shot\|click X Y [right]\|key K\|login ENV` | start a client and send it input; screenshots are 1280x720 |
| `d3pilot <1\|2> HERO state\|goto\|to\|portal\|use\|click\|auto\|follow` | reads `/debug/pilot` (`[REST] PilotDebug = true`) and plays with clicks only |
| `d3auto [SECS] [STALL]` | `d3pilot 1 Taren auto` as the systemd user unit `d3auto` (log `logs/d3auto.log`) |
| `d3follow` | `d3pilot 2 Neris follow Taren` as the unit `d3follow` |
| `d3redeploy [--no-build]` | rebuild and restart the server, log both clients back in, re-party, Resume Game |
| `hop.py` | hop a hero toward a point the server navmesh can't route to |

`auto` handles one quest trigger at a time (talk, interact, kill, enter area, enter trigger). It still needs
a hand for: dungeons whose world isn't generated yet (it can't see their targets), modal dialogs it can't
detect, and objects another hero stands on. See `docs/native-ui-audit.md` for what was played with it.

[Campaign audit](../../docs/campaign-audit.md) records per-player actor state alongside manual
play or d3pilot, optionally taking d3c screenshots on transitions. The same checker reads
HeadlessPlay traces and reports actor problems even when the quest advances.
