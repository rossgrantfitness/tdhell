# Tower Defense Force: Hell

A Unity 6 (6000.7.0f1, URP) game. Hold the last house on a hilltop while demons climb a spiral road toward it. Your hero fires down the hill on their own, you build turrets on the ledges beside the road, and every level-up deals three upgrade cards to pick from. A run lasts about five minutes and ends with a boss coming up the road.

The previous three-lane version is in the git history (commit `54cdced`).

## Play it

- **Built game:** `Builds/Windows/TowerDefenseForceHell.exe`
- **In a browser:**
  1. Build with **TDFH → Build Web (WebGL)** (output in `Builds/WebGL`).
  2. Run `Tools/prepare-web.ps1`. It adds a plain copy of the engine script so the page also runs where scripts from `blob:` URLs are blocked.
  3. Run `Tools/serve-webgl.ps1` and open http://127.0.0.1:8090/.

  The build is gzip-compressed with in-browser decompression, so `Builds/WebGL` also works uploaded as-is to any static host (GitHub Pages, itch.io). For a host that only serves standard web file types (such as a Claude artifact), `Tools/pack-web-artifact.ps1` writes `Builds/WebGL-artifact`, with the game data as base64 `.txt` files. Progress is saved in the browser. Works with a mouse or a touchscreen, in landscape.
- **In the editor:** open this folder in Unity Hub, open `Assets/Scenes/Main.unity` and press Play.
- **Rebuild:** use the menu **TDFH → Build Windows**.

## How a run plays

- **The hill:** a terraced mound with a road spiraling up it twice. Demons come out of a hell portal on the plain, walk up the road and attack the house on the flat top. Each turn of the road is a terrace one cliff higher than the last: melee demons can't climb a cliff, so they have to walk the whole road.
- **Your hero** stands on the hilltop and fires automatically at the nearest demon in reach, even while moving. Click or tap the hilltop to move. Abilities fire at the cursor (keys) or at the biggest threat (buttons, taps, gamepad).
- **Turrets:** the green pads are ledges between the road and the cliff above it. A turret there covers its own stretch of road and the turn above. The orange pads are on the road and take walls and traps. Scrap comes from kills. Upgrade twice, repair, sell for 70%.
- **Level-up cards:** every hero level pauses the action and deals three cards. There are 19 kinds:
  - hero power (damage, attack speed, range, an extra target per shot, armor piercing, HP, healing on kills, a bigger level-up shockwave)
  - abilities: each card unlocks one or ranks it up. While an ability is still locked, one of the three cards always unlocks one. The ultimate's card appears from level 5.
  - turret damage and fire rate
  - Scrap now, or more Scrap per kill
  - the house: more HP with a full repair, a stronger rooftop gun, or Holy Ground, which slows demons near the top

  One reroll per run, more from the Chapel.
- **Waves:** after a 12-second prep (Space or the button sends the first wave early) a new wave comes out every 20 seconds, whether or not the last one is dead. The HUD shows what the next wave brings. Damned Souls stream past the turrets straight for the house; Siegebreakers wreck turrets; Brutes and Hell Knights are armored; Imps throw fire uphill.
- **The boss:** the Butcher comes up the road at 3:20 (3:00 in 1-2), with a 20-second warning. Kill him to win. His hook drags your hero to the edge of the hilltop, and he calls the horde at 66% and 33%. If the house falls, you lose. Feeling strong? Bring him early for Scrap.
- **Levels:** 1-1 The Hill, and 1-2 Night of the Butcher (thicker horde, tougher boss, less time), which unlocks after your first win.
- **Between runs:** the Enclave screen spends Supplies and Embers on permanent upgrades. They give more starting Scrap, house HP, card rerolls, turret damage and hero damage.

## Controls

Two mouse-and-keyboard schemes. Switch on the briefing screen or in the pause menu (Esc); the choice is saved.

| Action | Click to move | WASD + mouse aim | Touch | Gamepad |
| --- | --- | --- | --- | --- |
| Move | Left-click the hilltop, or right-click | WASD | Tap the hilltop | Left stick |
| Attack | Automatic; click a demon to focus it | Automatic, prefers the demon nearest the cursor | Automatic | Automatic |
| Abilities | Q W E R at the cursor, or click the buttons | Q E F R | Tap the buttons | X Y B RB |
| Pick a card | 1 2 3 or click; X rerolls | same | Tap | X Y B; A rerolls |
| Build | Click a pad, then 1–9; U upgrade; H repair; X sell | same | Tap a pad, tap a turret | D-pad up; LB/RB step through pads; left/right to choose; A to place |
| Camera | Scroll zooms toward the hero, middle-drag turns the hill | same | | Right stick |
| Speed 1x / 2x, pause | T, Esc (or the buttons) | same | Buttons | Start pauses |

## Tuning (no code)

All numbers live in **`Assets/Resources/GameConfig.asset`**: open it in the Inspector to change turrets, enemies, waves, hero stats, levels and the economy. The upgrade cards are in `Assets/Scripts/Core/Cards.cs`; the hill's shape (turns, terrace width, cliff height) is at the top of `Assets/Scripts/Core/Hill.cs`.

To reset the config to the code defaults, delete the asset and run **TDFH → Setup Project**. New buildings or enemies added in code are merged into the asset automatically and never overwrite values you've tuned.

## Code layout

- `Assets/Scripts/Data/GameConfig.cs`: all data definitions and their defaults.
- `Assets/Scripts/Core/`
  - `Hill`: the hill's geometry (ground height at any point, the road, the pads) and its mesh.
  - `GameManager`: phases, waves, the boss, economy, building and the card picks.
  - `Cards`: the upgrade cards.
  - `MapBuilder`: the plain, portal, house, pads and atmosphere.
  - `CameraRig`, `MetaSave`, `Bootstrap` (with the autotest bot), `Util`: input (mouse, touch, gamepad), sound effects and visual effects.
- `Assets/Scripts/Units/`
  - `Unit`: the base class, the demon spatial grid and projectiles.
  - `Enemy` (pooled) and `Butcher` (the boss, which extends `Enemy`).
  - `Hero` (shared hero logic) with the kits in `Gunny` and `Vex`. A new hero is one subclass.
  - `Building` (turrets, walls, traps and the house) and `Hazards` (ground fire).
- `Assets/Scripts/Core/Juice.cs`: hit-stop, camera kicks and floating damage numbers.
- `Assets/Scripts/UI/HUD.cs`: immediate-mode UI that works with clicks and taps.
- `Assets/Shaders/`: `TDFH/Toon` (cel shading), `TDFH/Glow` (unlit, blooms) and `TDFH/InkOutline` (the outline pass).
- `Assets/WebGLTemplates/TDFH/`: the browser page around the WebGL build.
- `Assets/Editor/TDFHSetup.cs`: project setup (materials, post-processing, the outline renderer feature) and builds.

Everything is drawn with primitive shapes and procedural sound, ready to swap for real models, animations and audio.

## Automated playtest

```
Builds/Windows/TowerDefenseForceHell.exe -autotest -hero vex -mission boss -logFile autotest.log
```

`-hero` is `gunny` or `vex`, `-mission` is `hold` (level 1-1) or `boss` (level 1-2), and `-controls wasd` tests the WASD scheme. The bot plays one run at 3× speed and spends only the Scrap it earns. It:

- builds turrets from the top of the hill down, then upgrades and repairs them
- picks cards: abilities first, then damage, then turrets and economy, and house walls when the house is hurting
- keeps the hero on the side of the hilltop facing the biggest threat
- fires every ability at the biggest threat
- logs its state every 5 seconds

Its final `DONE` line is the balance report:

- the result
- the hero's level when the boss arrived and at the end
- the boss's remaining health
- the most demons alive at once
- how many turrets it placed and upgraded
- the house's lowest HP, and hero deaths
- who got the kills: hero, turrets or the house
- how close any demon got to the house
- the run time
- every card it picked

It uses its own save file (`save_autotest.json`), so it never touches your progress. In the browser build, add `?autotest` to the page address to watch the same bot (its log goes to the browser console). Screenshots go to `%USERPROFILE%\AppData\LocalLow\Ashford Enclave\Tower Defense Force_ Hell\autotest`.
