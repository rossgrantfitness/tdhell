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
| Lanes, bosses and champions redesign | Square map with three lanes (L, 7 and a diagonal mid), three checkpoint towers per lane (upgrade, repair, rebuild), nonstop waves every 26 s, a boss that cocoons at the gate and then marches down an announced lane (killing it wins the level), allied and demon lane champions, LoL-style levels 1–18 with skill points, a minimap, a lanes panel with a next-wave preview, 1x/2x speed, and "provoke the boss early". Shaped partly by research into what tower defense players like and dislike. In bot tests (data v5) the bot won 4 of 6; levels last about 7.5–8 minutes; the hero is level 5–6 when the boss hatches and 10–13 at the end |

## Tuning (no code)

All numbers live in **`Assets/Resources/GameConfig.asset`**: open it in the Inspector to change turrets, enemies, waves, items, hero stats, lanes and the economy.

To reset it to the code defaults, delete the asset and run **TDFH → Setup Project**. New content added in code (new enemies, items or wave lists) is merged into the asset automatically and never overwrites values you've tuned.

## How a level plays

- **Hub to level:** the Enclave screen is the hub. Spend Supplies and Embers there, pick a hero and a level, then deploy.
- **The map:** a square seen from above. The hell gate is the top-left corner, the Enclave Core the bottom-right. The **L lane** runs down the left edge and along the bottom, the **7 lane** along the top and down the right edge, and the **mid lane** cuts the diagonal.
- **Checkpoint towers:** three per lane (outer, inner, base). Click one: U upgrades it (3 times), H repairs it with Scrap, and a destroyed one can be rebuilt on its foundation. Past the outer tower you're on your own, and near the gate the air burns the hero.
- **The horde:** after a 25-second prep, a new wave pours out every 22 seconds whether or not the last one is dead. Wave 1 is about 45 demons; by wave 10 it's about 150, and by wave 20 about 260. Demons get 3.5% tougher each wave. The HUD shows what the next wave brings.
- **The boss:** it grows in a cocoon at the gate (2:30 in 1-1). Thirty seconds before it hatches, you're told which lane it will take. Then it marches down that lane, wrecking towers. **Killing it wins the level**; losing the Core loses it. Feeling strong? Provoke it early for a Gold and Scrap bonus.
- **Champions:** each lane has an allied AI champion (Father Ash, Big Dee, Unit Zero) holding in front of the furthest tower, and a named demon champion (Gorehorn, the Bloat Lord, the Cinder Witch) pushing it. Demon champions come back from the gate after 35 seconds and pay big XP, Gold and Scrap.
- **Leveling (1-18, League of Legends style):** each level is a big jump in HP, damage, attack speed, armor and size, with a shockwave that blasts nearby demons. Each level also gives a skill point: Ctrl + ability key (or the + on the HUD) ranks an ability up. Basic abilities have ranks 1-5 (at levels 1/3/5/7/9 at the earliest), the ultimate ranks at 6, 11 and 16. You get full XP for kills near you and a trickle for the rest, so you level by being in the fight.
- **Levels:** 1-1 Ashford Crossroads, and 1-2 The Meat Market (thicker horde, tougher boss, shorter cocoon), which unlocks after your first win.
- **Heroes:** Gunny and Vex. Your choice is saved.

## Controls

Two mouse-and-keyboard schemes. Switch on the briefing screen or in the pause menu (Esc); the choice is saved.

| Action | Right-click (MOBA) | WASD + mouse aim | Gamepad |
| --- | --- | --- | --- |
| Move / attack | Right-click (on a demon to attack); A + left-click to attack-move; S to stop | WASD to move; fires on the move at the demon nearest the cursor; left-click a demon to focus it | Left stick, RT |
| Abilities | Q W E R | Q E F R (aimed at the cursor) | X Y B RB |
| Spend a skill point | Ctrl + Q W E R, or the + on the HUD | Ctrl + Q E F R | Hold LB + X Y B RB |
| Build | B, click a pad, 1–9; U upgrade; H repair a checkpoint tower; X sell | same | D-pad up; left/right to choose; A to place or upgrade; Y repair; D-pad down to sell |
| Shop | P | same | Start |
| Camera | Scroll to zoom, middle-drag to rotate, hold Tab for the map | same | Right stick; click left stick for the map |
| Game speed 1x / 2x | T | same | |
| Start the first wave early | Space | same | Select |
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
  - `Champion`: allied AI lane champions, and `DemonChampion` (extends `Enemy`).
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

`-hero` is `gunny` or `vex`, `-mission` is `hold` (level 1-1) or `boss` (level 1-2), and `-controls wasd` tests the WASD scheme. The bot plays honestly at 3× speed. It spends only the Scrap and Gold it earns and builds, upgrades, repairs and rebuilds towers. It spends skill points with the ultimate first, then the main damage ability. It farms the lanes in front of the towers, defends the Core when something gets close, takes on the boss at level 10 (or when the boss nears the Core), uses every ability, and logs state every 5 seconds. Its final `DONE` line is the balance report:

- the result, and the hero's level when the boss hatched and at the end
- the boss's remaining health, and how many checkpoint towers are still standing
- the most demons alive at once
- the Core's lowest HP, and hero deaths
- who got the kills: hero, towers, survivor squads or champions
- how close any demon got to the Core
- the match time and the run modifier

It uses its own save file (`save_autotest.json`), so it never touches your progress. In the browser build, add `?autotest` to the page address to watch the same bot (its log goes to the browser console). Screenshots go to `%USERPROFILE%\AppData\LocalLow\Ashford Enclave\Tower Defense Force_ Hell\autotest`.
