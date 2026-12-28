# Combat meter

A Windows overlay that shows every hit the local server calculates. It reads the server's own `HitPayload` trace; it
doesn't patch the client or read its memory.

```powershell
dotnet build tools/CombatMeter/CombatMeter.csproj -c Release
./combat-meter.bat
```

`play.bat` starts it too once it is built.

- Run Diablo III in **Windowed (Fullscreen)** or windowed mode. The overlay can't cover exclusive fullscreen.
- **F8** shows or hides the window. Drag its header to move it, close it with × to release F8.
- **Inspect hit** shows the calculation, the buckets and a slider through past hits. Turn off **Follow latest hit** to hold
  one. **Reset encounter** clears the meter's totals only.
- Choose outgoing or incoming damage and, in a party, the player.
- Start the server, `play.bat` and `combat-meter.bat` normally, without **Run as administrator**: the named pipe
  `D3Offline.CombatMeter.v1` only connects the same user at the same elevation. It opens no network port, takes one
  viewer, and tracing is off without one.

## What the numbers mean

- **Damage and DPS** are the health actually removed, after shields, mitigation, critical hits and overkill. They include
  item procs, minions and pets, but not destructible scenery or damage that bypasses `HitPayload`.
- **Rolling DPS** covers the last three seconds. The encounter average includes idle time.
- **Buffs** are a live snapshot. A buff in the list is not proof that it raised the damage: the selected hit's factors show
  what was used. "Observed" marks a server object the meter can't classify. The shield readout covers Deflection only.
- **Recorded bonus factors** is the product of the outgoing factors after the weapon roll. Critical damage, primary stat and
  mitigation have their own steps.
- **Legacy of Dreams** shows its rank, item counts and applied totals ([how it works](legendary-powers.md#legendary-gems)).
- The server keeps 2,048 hits and the viewer 1,000. If hits are lost, the totals say so.

The **bucket reference** compares the server's arithmetic with published groupings (the
[2.7.1 damage guide](https://us.forums.blizzard.com/en/d3/t/comprehensive-damage-guide-a-modern-dhs-perspective/25426)
and the [D3Planner Wizard definitions](https://github.com/d07RiV/d3planner/blob/master/scripts/data/skill_wizard.js)).
It never changes combat, and it is **not a verified 2.8.0 retail model**: factors it can't classify are left out.

## Checks

`tests/CombatRegression` covers the trace, pipe and totals. On Windows,
`powershell -NoProfile -File tests/LauncherRegression.ps1` covers the launcher's permissions, hosts cleanup and Undo with
stubbed processes, and the meter's `--smoke-test <absolute-png-path>` checks the hotkey and rendering.
