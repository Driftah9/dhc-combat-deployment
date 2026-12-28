# DHC Combat Deployment

> ⚠️ **Development phase.** This project is still in active development and changes often. It is not a complete product. Expect rough edges, untested features, and behaviour that shifts between versions. Test on a copy of your save before relying on it.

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

## How the AI block detects an enemy

Read from the game code (SE 1.210). AI Offensive and AI Defensive use the same search component:

- **Radius:** a 2,500 m sphere around the AI block (vanilla). That is the launch range.
- **Who counts:** other grids and, if enabled, characters. Its own grid is excluded. By default only **Enemy** relations count; Neutral and Friend are off unless you tick them in the block.
- **Scan:** the block rescans on its own interval (about every 3 s) and locks the nearest valid enemy (AI Defensive is always "closest"; AI Offensive uses its Target Priority).
- **Clear:** the lock drops **immediately** when the locked enemy moves beyond 2,500 m, its targeted block is destroyed, or the character dies. It does not wait for the next scan.
- This script reads that lock (`Detection=Target`). Enemy locked → attack signal; no lock for `RecallDelay` seconds → return signal.

## The full loop with DHC Home

1. An enemy enters 2,500 m of the **base's** AI block → channel **35**.
2. Each drone launches (DHC Home `LAUNCH`), switches on AI Flight + AI Offensive, and fights with its **own** AI block.
3. The enemy is destroyed or leaves 2,500 m of the **base** → after `RecallDelay` → channel **36**.
4. Drones get `HOME` **even mid-fight**, switch combat AI off and fly home to dock. The base repeats the order until each drone confirms.
5. **Leash** (`DHC Leash=` in DHC Home's drone defaults): a drone farther than this from home goes home on its own.

Things that follow from this:
- **The base decides when the fight is over.** An enemy that flees past 2,500 m of the base ends the sortie `RecallDelay` seconds later, even if a drone is still chasing it. Raise `RecallDelay` for longer pursuit.
- **Antenna range is the real limit.** Beyond the base antenna's range a drone can't hear the return signal, and DHC Home's leash goes quiet too (it needs the base beacon heard in the last 5 s). Keep the leash shorter than the base antenna range.
- Line of sight: the search also raycasts its candidates, so an enemy hidden behind an asteroid may not count (seen in the code, not yet confirmed in game).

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
