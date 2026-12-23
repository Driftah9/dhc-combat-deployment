# DHC Combat Deployment

**Launches your combat drones when your base or carrier detects an enemy, and calls them home when the threat is gone.** Part of the DHC (Drone Host Controller) family of Space Engineers Programmable Block scripts.

Your drones' own AI does the hunting. This script runs on the base/carrier and decides *when* to send them out and *when* to recall them, over Action Relay channels.

Based on [Combat Drone Deployment Script v0.4](https://steamcommunity.com/sharedfiles/filedetails/?id=3255835980) by Come and See. All credit for the original concept goes to them.

- **Script:** [`scripts/DHC_Combat_Deployment.cs`](scripts/DHC_Combat_Deployment.cs) (v0.13)
- **Works with:** [DHC Home](https://github.com/Driftah9/dhc-home) (base PB `ATTACK` / `RECALL`), or any drone set up to act on the relay channels

## How it works

- Watches an **AI Defensive** or **AI Offensive** block on the base/carrier. The AI block scans about every 3 seconds and reports enemy / clear.
- Enemy found → Action Relay sends the **attack** signal (channel 35).
- No enemy for `RecallDelay` seconds (10) → Action Relay sends the **return** signal (channel 36).
- A signal is only sent when the state changes, never repeated every update.
- AI block off, damaged, unpowered or AI Behavior unticked → **holds** (sends nothing) and says why on screen.

## Required on the base / carrier

| Block | Why |
|---|---|
| Programmable Block | runs this script |
| AI Defensive **or** AI Offensive | decides when there is an enemy (Defensive recommended on a base, so base weapons still fire; only one active) |
| Action Relay | sends channels 35 / 36 |
| Antenna | broadcasts the signal to the drones |

Only blocks on **this ship** are used: rotor/piston subgrids count, grids docked by connector (your drones) are ignored, even if their blocks have the same names.

## Custom Data

Written with defaults on first run. Edit any time, no recompile.

```
DHC AIBlock=Auto          Auto | Offensive | Defensive | exact block name
DHC Detection=Target      Target (AI block's found-enemy target) | Status (status text, v0.4 method)
DHC ActionRelay=          blank = first Action Relay on this ship
DHC Antenna=              blank = first antenna on this ship
DHC AttackChannel=35
DHC ReturnChannel=36
DHC RecallDelay=10
DHC AttackRange=0         0 = AI block's own range; >0 needs an Event Controller or turrets
DHC AttackTimer=          optional timer on launch (hangar doors, alarms)
DHC ReturnTimer=          optional timer on return
DHC LCD=                  optional extra screen
DHC EventController=      optional, for AttackRange
```

A v0.11/v0.12 `[DroneDeploy]` section is converted to this format automatically.

## Range limit (optional)

Set `DHC AttackRange` and add an Event Controller: *Distance to Locked Target*, block = your AI block, threshold = your range, *Below*. Slot 1 → this PB Run `inrange`, Slot 2 → Run `outrange`. Base turrets also work as a range source, out to their weapon range.

## Repo layout

| Path | What |
|---|---|
| `scripts/` | Current source |
| `docs/` | Workshop description drafts (Steam BBCode) |
| `archive/` | Last tested build (v0.12, "Combat Drone Deployment System") |
