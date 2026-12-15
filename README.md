# Tower Defense Force: Hell

Unity 6 (6000.7.0f1, URP) prototype of the game in the manifest. It covers milestones 1–5, plus a first pass at milestone 7's meta layer.

## Play it

- **Built game:** `Builds/Windows/TowerDefenseForceHell.exe`
- **In the editor:** open this folder in Unity Hub, open `Assets/Scenes/Main.unity` and press Play.
- **Rebuild:** use the menu **TDFH → Build Windows**.

## What's in

| Milestone | Status |
| --- | --- |
| 1 Setup | Unity 6 + URP + new Input System + Git |
| 2 Hero prototype | Gunny: click-to-move or gamepad, passive Old Habits, Q Weapon Swap (shotgun / rifle / LMG), W Field Turret, E Frag Out, R Danger Close |
| 3 Lanes and towers | Downtown map, 2 lanes from hell gates, 4 lane towers, core, survivor squads every 30 s |
| 4 Build phase | Prep timer, side pads (turrets) and road pads (walls/traps): MG Nest, Sniper Perch, Mortar, Flamethrower, Radio Tower, Sandbags, Car Barricade, Spike Strip, Propane Mine; 2 upgrade tiers; sell for 70% |
| 5 Match systems | Levels 1–100 (rank-ups every 5, ult at 25/50/75, Ascended at 100), Gold, 11-item shop with 6 slots, 10 waves ending in the Hellstorm |
| 6 Vertical slice (partial) | Possessed, Imp, Hellhound, Brute, Siegebreaker + Hell Knight elite (aura). Not done: Vex, the Butcher, procedural layouts |
| 7 Hub and meta (partial) | Enclave screen with 5 permanent upgrades (Supplies / Embers), JSON save, radio-log story unlocks, run modifiers (Blood Moon, Low Scrap, Elite Surge, Ash Fog) |

## Tuning (no code)

All numbers live in **`Assets/Resources/GameConfig.asset`**: open it in the Inspector to change turrets, enemies, waves, items, hero stats, lanes and the economy.

To reset it to the code defaults, delete the asset and run **TDFH → Setup Project**.

## Controls

| Action | Mouse and keyboard | Gamepad |
| --- | --- | --- |
| Move / attack | Right-click (on a demon to attack); A + left-click to attack-move; S to stop | Left stick, RT |
| Abilities | Q W E R | X Y B RB |
| Build | B, click a pad, 1–9; U upgrade; X sell | D-pad up; left/right to choose; A to place; D-pad down to sell |
| Shop | P | Start |
| Camera | Scroll to zoom, middle-drag to rotate, hold Tab for the map | Right stick; click left stick for the map |
| Start wave early | Space | Select |
| Pause / help | Esc / F1 | |

## Code layout

- `Assets/Scripts/Data/GameConfig.cs`: all data definitions and their defaults.
- `Assets/Scripts/Core/`
  - `GameManager`: phases, waves, economy, building.
  - `MapBuilder`: the map, pads and atmosphere.
  - `CameraRig`, `MetaSave`, `Bootstrap`, `Util`: input, sound effects and visual effects.
- `Assets/Scripts/Units/`: `Unit` (base class, demon spatial grid, projectiles), `Enemy` (pooled), `Building`, `Squad`, `Hero`.
- `Assets/Scripts/UI/HUD.cs`: placeholder immediate-mode UI.
- `Assets/Editor/TDFHSetup.cs`: project setup and build.

Everything is drawn with primitive shapes and procedural sound, ready to swap for your Blender models, Mixamo animations and audio.

## Automated playtest

```
Builds/Windows/TowerDefenseForceHell.exe -autotest -logFile autotest.log
```

It deploys, builds a defense, plays at 3× speed, then logs state every 5 seconds. Screenshots go to `%USERPROFILE%\AppData\LocalLow\Ashford Enclave\Tower Defense Force_ Hell\autotest`.
