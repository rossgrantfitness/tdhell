# Tower Defense Force: Hell

Unity 6 (6000.7.0f1, URP) prototype of the game in the manifest. It covers milestones 1–5, plus a first pass at milestone 7's meta layer.

## Play it

- **Built game:** `Builds/Windows/TowerDefenseForceHell.exe`
- **In a browser:**
  1. Build with **TDFH → Build Web (WebGL)** (output in `Builds/WebGL`).
  2. Run `Tools/prepare-web.ps1`. It adds a plain copy of the engine script so the page also runs where scripts from `blob:` URLs are blocked.
  3. Run `Tools/serve-webgl.ps1` and open http://127.0.0.1:8090/.

  The build is gzip-compressed with in-browser decompression, so `Builds/WebGL` also works uploaded as-is to any static host (GitHub Pages, itch.io). For a host that only serves standard web file types (such as a Claude artifact), `Tools/pack-web-artifact.ps1` writes `Builds/WebGL-artifact`, with the game data as base64 `.txt` files. Progress is saved in the browser. Desktop browsers only.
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
| 6 Vertical slice (mostly) | **Vex** (Ricochet passive, Q Fan of Knives, W Molotov, E Tumble, R Thousand Cuts). **Mission 1-B: The Butcher** (meat hook that drags heroes into the horde, cleaver slam, calls the horde at 66% and 33%, enrages below 40%). Possessed, Imp, Hellhound, Brute, Siegebreaker + Hell Knight elite (aura). Not done: procedural layouts |
| 7 Hub and meta (partial) | Enclave screen with 5 permanent upgrades (Supplies / Embers), JSON save, radio-log story unlocks, run modifiers (Blood Moon, Low Scrap, Elite Surge, Ash Fog) |
| Feel + readability pass | Comic look: cel shading, ink outlines (full-screen pass), bright palette, bloom. Hit flash and squash, hit-stop and screen shake on big kills, floating damage numbers and comic words, gibs and blood splats, layered procedural sound with variations. Swarms of hundreds (new Damned Soul fodder; demons merged into one mesh each). WASD + mouse-aim control scheme. Browser (WebGL) build |
| Toughness pass | Tuned with the bot for "tough but winnable". Waves of about 75 demons at first, rising to about 570 in the Hellstorm. Hell Knights from wave 4. Demons get 7% more HP and 5% more damage each wave. Slower hero XP, so level 100 comes in the Hellstorm. 25% less Scrap per kill. Tougher Butcher escort. In test runs the bot won 5 of 6 games, mostly with the Core badly damaged. Hero and tower kills split about evenly |

## Tuning (no code)

All numbers live in **`Assets/Resources/GameConfig.asset`**: open it in the Inspector to change turrets, enemies, waves, items, hero stats, lanes and the economy.

To reset it to the code defaults, delete the asset and run **TDFH → Setup Project**. New content added in code (new enemies, items or wave lists) is merged into the asset automatically and never overwrites values you've tuned.

## Missions and heroes

Pick both on the briefing screen:

- **Missions:** 1-1 Hold the Line (10 waves), and 1-B The Butcher (5 waves, the boss arrives in the last). 1-B unlocks once you reach wave 5 of 1-1.
- **Heroes:** Gunny and Vex. Your choice is saved.

## Controls

Two mouse-and-keyboard schemes. Switch on the briefing screen or in the pause menu (Esc); the choice is saved.

| Action | Right-click (MOBA) | WASD + mouse aim | Gamepad |
| --- | --- | --- | --- |
| Move / attack | Right-click (on a demon to attack); A + left-click to attack-move; S to stop | WASD to move; fires on the move at the demon nearest the cursor; left-click a demon to focus it | Left stick, RT |
| Abilities | Q W E R | Q E F R (aimed at the cursor) | X Y B RB |
| Build | B, click a pad, 1–9; U upgrade; X sell | same | D-pad up; left/right to choose; A to place; D-pad down to sell |
| Shop | P | same | Start |
| Camera | Scroll to zoom, middle-drag to rotate, hold Tab for the map | same | Right stick; click left stick for the map |
| Start wave early | Space | same | Select |
| Pause / help | Esc / F1 | same | |
| FPS and demon count | F3 | same | |

## Code layout

- `Assets/Scripts/Data/GameConfig.cs`: all data definitions and their defaults.
- `Assets/Scripts/Core/`
  - `GameManager`: phases, waves, economy, building.
  - `MapBuilder`: the map, pads and atmosphere.
  - `CameraRig`, `MetaSave`, `Bootstrap`, `Util`: input, sound effects and visual effects.
- `Assets/Scripts/Units/`
  - `Unit`: the base class, the demon spatial grid and projectiles.
  - `Enemy` (pooled) and `Butcher` (the boss, which extends `Enemy`).
  - `Hero` (shared hero logic) with the kits in `Gunny` and `Vex`. A new hero is one subclass.
  - `Building`, `Squad` and `Hazards` (ground fire).
- `Assets/Scripts/Core/Juice.cs`: hit-stop, camera kicks and floating damage numbers.
- `Assets/Scripts/UI/HUD.cs`: placeholder immediate-mode UI.
- `Assets/Shaders/`: `TDFH/Toon` (cel shading), `TDFH/Glow` (unlit, blooms) and `TDFH/InkOutline` (the outline pass).
- `Assets/WebGLTemplates/TDFH/`: the browser page around the WebGL build.
- `Assets/Editor/TDFHSetup.cs`: project setup (materials, post-processing, the outline renderer feature) and builds.

Everything is drawn with primitive shapes and procedural sound, ready to swap for your Blender models, Mixamo animations and audio.

## Automated playtest

```
Builds/Windows/TowerDefenseForceHell.exe -autotest -hero vex -mission boss -logFile autotest.log
```

`-hero` is `gunny` or `vex`, `-mission` is `hold` or `boss`, and `-controls wasd` tests the WASD scheme. The bot plays honestly at 3× speed: it spends only the Scrap and Gold it earns, builds and upgrades between and during waves, sends the hero after the demon closest to the Core, uses every ability, and logs state every 5 seconds. Its final `DONE` line is the balance report: the result, the Core's lowest HP, hero deaths, who got the kills (hero / towers / survivor squads), how close any demon got to the Core, the match time and the run modifier. It uses its own save file (`save_autotest.json`), so it never touches your progress. In the browser build, add `?autotest` to the page address to watch the same bot (its log goes to the browser console). Screenshots go to `%USERPROFILE%\AppData\LocalLow\Ashford Enclave\Tower Defense Force_ Hell\autotest`.
