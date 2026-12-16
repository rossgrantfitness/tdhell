using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TDFH
{
    public enum Phase { Briefing, Prep, Defense, Victory, Defeat }

    public class RunModifier
    {
        public string name, desc;
        public float enemySpeed = 1, startScrap = 1, enemyHp = 1, fogMult = 1; public int extraKnights;
    }

    public class GameManager : MonoBehaviour
    {
        public static GameManager I;
        public GameConfig Cfg;
        public MetaSave Meta;

        public Phase phase = Phase.Briefing;
        public int wave;             // waves started (1-based for display)
        public float timer;
        public int Scrap, Gold;
        float goldFrac, killGoldFrac, killScrapFrac;
        /// <summary>Spawning pauses while this many demons are alive, to protect the frame rate.</summary>
        public const int MaxAlive = 420;
        public int kills, eliteKills, embersEarned;
        public int heroKills, towerKills, squadKills; // who got the kill (for balance: the hero/tower split should be about even)
        public int mission;          // 0 = 1-1 Hold the Line, 1 = 1-B The Butcher
        public Enemy Boss;
        public bool bossSlain, hordeBroken;
        public static readonly string[] MissionNames = { "1-1  DOWNTOWN: HOLD THE LINE", "1-B  BOSS: THE BUTCHER" };
        public float matchTime;
        public RunModifier modifier;

        public Vector3[][] Lanes;
        public readonly List<Building> Buildings = new List<Building>();
        public readonly List<Building> Walls = new List<Building>();
        public readonly List<Squad> Squads = new List<Squad>();
        public readonly List<Pad> Pads = new List<Pad>();
        public Building Core;
        public Hero Hero;
        public Projectiles Proj;
        public Hazards Hazards;
        public bool ConsumeLeftClick;

        // Build controller state
        public bool buildMode;
        public Pad selectedPad, hoverPad;
        public int padChoice;   // gamepad cycling index into Buildables
        public List<TurretDef> Buildables;

        // Shop / pause
        public bool shopOpen, paused, showHelp, showFps;
        public int shopIndex;

        // Announcements
        public string announce; public float announceT;

        // Rewards (set at end)
        public int rewardSupplies, rewardEmbers;

        readonly List<EnemyDef> spawnQueue = new List<EnemyDef>();
        float spawnTimer, spawnInterval, squadTimer;

        public bool InMatch => phase == Phase.Prep || phase == Phase.Defense;
        public float CoreHp => Cfg.coreHp * (1f + 0.15f * Meta.upCore);
        // Demons get 7% tougher and 5% harder-hitting each wave (wave 10: x1.63 HP, x1.45 damage).
        public float EnemyHpMult => (modifier != null ? modifier.enemyHp : 1f) * (1f + 0.07f * Mathf.Max(0, wave - 1));
        public float EnemySpeedMult => modifier != null ? modifier.enemySpeed : 1f;
        public float EnemyDmgMult => 1f + 0.05f * Mathf.Max(0, wave - 1);
        public float TurretDmgMult => 1f + 0.08f * Meta.upTurret;
        public float HeroDmgMult => 1f + 0.06f * Meta.upHero;
        public float SquadHpMult => 1f + 0.1f * Meta.upSquad;
        public float SquadDmgMult => 1f + 0.05f * Meta.upSquad + 0.03f * Mathf.Max(0, wave - 1);
        public List<WaveDef> CurrentWaves => mission == 1 ? Cfg.bossWaves : Cfg.waves;
        public int TotalWaves => CurrentWaves.Count;
        public const int BossUnlockWave = 5;
        public bool MissionUnlocked(int m) => m == 0 || Meta.bestWave >= BossUnlockWave || Meta.bossKills > 0;

        static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        void Awake()
        {
            I = this;
            Unit.Players.Clear();
            Enemy.ResetStatics();
            Cfg = GameConfig.Load();
            Meta = MetaSave.Load();
            Buildables = Cfg.buildings.FindAll(b => b.buildable);
            Proj = new Projectiles(transform);
            Hazards = new Hazards(transform);
            // Command-line overrides (used by the autotest): -hero gunny|vex  -mission hold|boss
            var heroArg = Arg("-hero"); if (heroArg != null) Meta.selectedHero = heroArg == "vex" ? 1 : 0;
            var missionArg = Arg("-mission"); if (missionArg != null) Meta.selectedMission = missionArg == "boss" ? 1 : 0;
            mission = MissionUnlocked(Meta.selectedMission) || missionArg != null ? Meta.selectedMission : 0;
            var controlsArg = Arg("-controls"); if (controlsArg != null) Meta.controlScheme = controlsArg == "wasd" ? 1 : 0;
            DamageNumbers.Clear();
            if (GetComponent<Juice>() == null) gameObject.AddComponent<Juice>();
            if (FindFirstObjectByType<Sfx>() == null) new GameObject("Sfx").AddComponent<Sfx>();
            if (FindFirstObjectByType<Fx>() == null) new GameObject("Fx").AddComponent<Fx>();
            if (FindFirstObjectByType<HUD>() == null) gameObject.AddComponent<HUD>();
            modifier = RollModifier();
            MapBuilder.Build(this);
            Scrap = Mathf.RoundToInt((Cfg.startScrap + 75 * Meta.upScrap) * modifier.startScrap);
            Hero = Hero.Create(Meta.selectedHero, Cfg, Cfg.corePos + new Vector3(6, 0, 0), transform);
            phase = Phase.Briefing;
        }

        RunModifier RollModifier()
        {
            var mods = new List<RunModifier>
            {
                new RunModifier { name = "Clear Night", desc = "No modifier. Count your blessings." },
                new RunModifier { name = "Blood Moon", desc = "Demons move 20% faster.", enemySpeed = 1.2f },
                new RunModifier { name = "Low Scrap", desc = "Start with 35% less Scrap.", startScrap = 0.65f },
                new RunModifier { name = "Elite Surge", desc = "Extra Hell Knights from wave 3.", extraKnights = 1 },
                new RunModifier { name = "Ash Fog", desc = "Visibility is terrible.", fogMult = 0.55f },
            };
            return Meta.runs == 0 ? mods[0] : mods[Random.Range(0, mods.Count)];
        }

        public void Announce(string text, float dur) { announce = text; announceT = dur; }

        public void Deploy()
        {
            if (phase != Phase.Briefing) return;
            phase = Phase.Prep;
            timer = Cfg.prepTime;
            Announce("PREP PHASE: build your defenses (B)", 3f);
        }

        void StartWave()
        {
            wave++;
            var def = CurrentWaves[Mathf.Clamp(wave - 1, 0, CurrentWaves.Count - 1)];
            spawnQueue.Clear();
            foreach (var g in def.groups)
            {
                var e = Cfg.Enemy(g.enemyId);
                if (e == null) continue;
                for (int i = 0; i < g.count; i++) spawnQueue.Add(e);
            }
            if (modifier.extraKnights > 0 && wave >= 3) { var k = Cfg.Enemy("knight"); for (int i = 0; i < modifier.extraKnights; i++) spawnQueue.Add(k); }
            // Shuffle, but keep elites toward the back so they lead the final push.
            for (int i = spawnQueue.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (spawnQueue[i], spawnQueue[j]) = (spawnQueue[j], spawnQueue[i]); }
            spawnQueue.Sort((a, b) => (a.elite ? 1 : 0).CompareTo(b.elite ? 1 : 0));
            // Bosses make their entrance once about a quarter of the wave is already on the road (queue pops from the end).
            var bosses = spawnQueue.FindAll(e => e.boss);
            spawnQueue.RemoveAll(e => e.boss);
            foreach (var b in bosses) spawnQueue.Insert(Mathf.Clamp(spawnQueue.Count * 3 / 4, 0, spawnQueue.Count), b);
            spawnInterval = def.spawnInterval;
            spawnTimer = 0;
            squadTimer = 0;
            phase = Phase.Defense;
            Announce(def.hellstorm ? "THE HELLSTORM IS HERE" : $"WAVE {wave}", 2.5f);
            Sfx.Play(Sfx.I.horn, 0.8f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (announceT > 0) announceT -= Time.unscaledDeltaTime;
            HandleGlobalKeys();
            if (paused) return;

            if (phase == Phase.Briefing) return;
            if (!InMatch) return;
            matchTime += dt;

            if (phase == Phase.Prep)
            {
                timer -= dt;
                if (timer <= 0 || Inp.Down(Key.Space) || Inp.PadDown(p => p.selectButton))
                {
                    if (timer > 0) { int bonus = Mathf.RoundToInt(timer * 2); Gold += bonus; if (bonus > 0) Announce($"Early start: +{bonus} Gold", 1.5f); }
                    StartWave();
                }
            }
            else if (phase == Phase.Defense)
            {
                goldFrac += Cfg.passiveGoldPerSec * dt;
                if (goldFrac >= 1) { int g = (int)goldFrac; Gold += g; goldFrac -= g; }

                spawnTimer = Mathf.Max(spawnTimer - dt, -0.5f); // no burst-spawning after a cap stall
                while (spawnTimer <= 0 && spawnQueue.Count > 0 && Enemy.All.Count < MaxAlive)
                {
                    spawnTimer += spawnInterval;
                    var e = spawnQueue[spawnQueue.Count - 1];
                    spawnQueue.RemoveAt(spawnQueue.Count - 1);
                    int lane = Random.Range(0, Lanes.Length);
                    Enemy.Spawn(e, lane, Lanes[lane][0], transform);
                }

                squadTimer -= dt;
                if (squadTimer <= 0)
                {
                    squadTimer = Cfg.squadInterval;
                    SpawnSquads();
                }

                if (hordeBroken && Enemy.All.Count > 0)
                {
                    foreach (var fleeing in Enemy.All) Fx.Burst(fleeing.Pos + Vector3.up, 1.2f, new Color(.9f, .25f, .05f), 0.4f);
                    Enemy.ClearAll();
                }
                if (spawnQueue.Count == 0 && Enemy.All.Count == 0) WaveCleared();
            }

            DemonGrid.Rebuild();
            var all = Enemy.All;
            for (int i = all.Count - 1; i >= 0; i--) { if (i < all.Count) all[i].Frame(dt); }
            for (int i = Squads.Count - 1; i >= 0; i--) { if (i < Squads.Count) Squads[i].Tick(dt); }
            for (int i = Buildings.Count - 1; i >= 0; i--) { if (i < Buildings.Count && phase != Phase.Defeat) Buildings[i].Tick(dt); }
            Proj.Tick(dt);
            Hazards.Tick(dt);
        }

        void LateUpdate()
        {
            if (InMatch && !paused) BuildInput();
            ConsumeLeftClick = false;
        }

        void SpawnSquads()
        {
            int riflemen = 3 + Meta.upSquad;
            for (int l = 0; l < Lanes.Length; l++)
            {
                var start = Lanes[l][Lanes[l].Length - 1];
                for (int i = 0; i < riflemen; i++) Squad.Create(Cfg.rifleman, l, start, transform);
                Squad.Create(Cfg.shotgunner, l, start, transform);
            }
        }

        void WaveCleared()
        {
            int scrap = Mathf.RoundToInt(Cfg.waveClearScrapBase + Cfg.waveClearScrapPerWave * wave);
            Scrap += scrap;
            Hero.AddXp(Cfg.waveClearXpPerWave * wave);
            if (wave >= TotalWaves) { EndMatch(true); return; }
            phase = Phase.Prep;
            timer = Cfg.breakTime;
            Announce($"Wave {wave} held! +{scrap} Scrap", 2.5f);
            Sfx.Play(Sfx.I.levelUp, 0.4f);
        }

        public void OnEnemyKilled(Enemy e, Unit killer)
        {
            kills++;
            if (e.def.elite) eliteKills++;
            embersEarned += e.def.embers;
            if (e.def.boss)
            {
                bossSlain = true;
                Meta.bossKills++;
                Meta.Save();
                Sfx.Play(Sfx.I.levelUp, 1f, 0);
                Debug.Log("[BUTCHER] slain");
                if (mission == 1 && wave >= TotalWaves)
                {
                    // The boss is the objective: with him dead the horde breaks and scatters back into the gates.
                    hordeBroken = true;
                    spawnQueue.Clear();
                    Announce($"{e.def.name.ToUpper()} IS DEAD. THE HORDE BREAKS!", 4f);
                }
                else Announce($"{e.def.name.ToUpper()} IS DEAD", 4f);
            }
            // Fractional rewards add up, so swarm fodder worth 0.4 Scrap each still pays out.
            if (killer is Hero) heroKills++; else if (killer is Building) towerKills++; else if (killer is Squad) squadKills++;
            killScrapFrac += e.def.scrap * Cfg.killScrapMult;
            int s = (int)killScrapFrac; Scrap += s; killScrapFrac -= s;
            killGoldFrac += e.def.gold * (killer is Hero ? 1.5f : 1f);
            int g = (int)killGoldFrac; Gold += g; killGoldFrac -= g;
            if (Hero != null) Hero.AddXp(e.def.xp);
        }

        public void OnCoreDestroyed()
        {
            if (!InMatch) return;
            Fx.Burst(Core.Pos + Vector3.up * 3, 8f, new Color(1f, .6f, .2f), 1.2f);
            Sfx.Play(Sfx.I.boom, 1f, 0);
            EndMatch(false);
        }

        void EndMatch(bool won)
        {
            phase = won ? Phase.Victory : Phase.Defeat;
            buildMode = false; shopOpen = false;
            int wavesCleared = won ? wave : Mathf.Max(0, wave - 1);
            float sup = (mission == 1 ? 60 : 40) * wavesCleared + 20 + (won ? (mission == 1 ? 300 : 200) : 0);
            if (!won) sup *= 0.5f;
            rewardSupplies = Mathf.RoundToInt(sup);
            rewardEmbers = embersEarned + wavesCleared / 3 + (won ? 5 : 0);
            Meta.supplies += rewardSupplies;
            Meta.embers += rewardEmbers;
            Meta.runs++;
            if (won) { Meta.wins++; if (mission == 1) Meta.bossWins++; }
            if (mission == 0) Meta.bestWave = Mathf.Max(Meta.bestWave, wavesCleared);
            Meta.bestLevel = Mathf.Max(Meta.bestLevel, Hero.level);
            Meta.Save();
            Announce(won ? "THE LINE HOLDS" : "THE ENCLAVE HAS FALLEN", 4f);
        }

        /// <summary>Briefing-screen choices are saved and the scene reloads so the map, hero and waves match.</summary>
        public void SelectHero(int h) { if (Meta.selectedHero == h) return; Meta.selectedHero = h; Meta.Save(); Restart(); }
        public void SelectMission(int m) { if (Meta.selectedMission == m || !MissionUnlocked(m)) return; Meta.selectedMission = m; Meta.Save(); Restart(); }
        public void ToggleControls() { Meta.controlScheme = Meta.controlScheme == 1 ? 0 : 1; Meta.Save(); if (Hero != null) Hero.attackMovePending = false; }
        public string ControlsName => Meta.controlScheme == 1 ? "WASD + mouse aim" : "Right-click (MOBA)";

        public void Restart()
        {
            Time.timeScale = Juice.BaseScale;
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }

        void HandleGlobalKeys()
        {
            if (Inp.Down(Key.F1)) showHelp = !showHelp;
            if (Inp.Down(Key.F3)) showFps = !showFps;
            if (phase == Phase.Briefing)
            {
                if (Inp.Down(Key.Enter) || Inp.PadDown(p => p.startButton) || Inp.PadDown(p => p.buttonSouth)) Deploy();
                return;
            }
            if (!InMatch)
            {
                if (Inp.Down(Key.Enter) || Inp.PadDown(p => p.startButton) || Inp.PadDown(p => p.buttonSouth)) Restart();
                return;
            }
            if (Inp.Down(Key.Escape))
            {
                if (shopOpen) shopOpen = false;
                else if (buildMode) { buildMode = false; selectedPad = null; }
                else SetPaused(!paused);
            }
            if (paused) return;
            if (Inp.Down(Key.P) || Inp.PadDown(p => p.startButton)) { shopOpen = !shopOpen; shopIndex = 0; }
            if (Inp.Down(Key.B) || (!shopOpen && Inp.PadDown(p => p.dpad.up))) { buildMode = !buildMode; if (!buildMode) selectedPad = null; }
            if (shopOpen && Inp.Pad != null)
            {
                if (Inp.PadDown(p => p.dpad.down)) shopIndex = (shopIndex + 1) % Cfg.items.Count;
                if (Inp.PadDown(p => p.dpad.up)) shopIndex = (shopIndex + Cfg.items.Count - 1) % Cfg.items.Count;
                if (Inp.PadDown(p => p.buttonSouth)) Hero.Buy(Cfg.items[shopIndex]);
            }
        }

        public void SetPaused(bool p)
        {
            paused = p;
            Time.timeScale = p ? 0 : Juice.BaseScale;
        }

        // ---------------- Building ----------------

        void BuildInput()
        {
            hoverPad = null;
            bool overUI = HUD.PointerOverUI();
            if (!overUI && Inp.MouseGround(out var mp)) hoverPad = NearestPad(mp, 2.2f);

            if (Inp.LeftClick && !overUI && !ConsumeLeftClick && !(Hero != null && Hero.attackMovePending))
            {
                selectedPad = hoverPad;
                if (selectedPad != null) buildMode = true;
            }

            // Gamepad: in build mode, select the pad nearest the hero.
            if (buildMode && Inp.Pad != null && Hero != null && Inp.LStick.sqrMagnitude > 0.04f)
                selectedPad = NearestPad(Hero.Pos, 9f);
            if (buildMode && Inp.Pad != null && selectedPad == null && Hero != null)
                selectedPad = NearestPad(Hero.Pos, 9f);

            if (!buildMode || selectedPad == null) return;

            if (selectedPad.Empty)
            {
                for (int i = 0; i < Buildables.Count && i < 9; i++)
                    if (Inp.Down(Key.Digit1 + i) || Inp.Down(Key.Numpad1 + i)) TryBuild(selectedPad, Buildables[i]);
                if (Inp.PadDown(p => p.dpad.right)) padChoice = (padChoice + 1) % Buildables.Count;
                if (Inp.PadDown(p => p.dpad.left)) padChoice = (padChoice + Buildables.Count - 1) % Buildables.Count;
                if (Inp.PadDown(p => p.buttonSouth)) TryBuild(selectedPad, Buildables[padChoice]);
            }
            else
            {
                if (Inp.Down(Key.U) || Inp.PadDown(p => p.buttonSouth)) TryUpgrade(selectedPad.building);
                if (Inp.Down(Key.X) || Inp.PadDown(p => p.dpad.down)) TrySell(selectedPad.building);
            }
        }

        public Pad NearestPad(Vector3 p, float maxDist)
        {
            Pad best = null; float bd = maxDist * maxDist;
            foreach (var pad in Pads)
            {
                float d = Geo.FlatSqr(p, pad.pos);
                if (d < bd) { bd = d; best = pad; }
            }
            return best;
        }

        public string CanBuild(Pad pad, TurretDef def)
        {
            if (pad == null) return "No pad";
            if (!pad.Empty) return "Occupied";
            if (pad.fixedPad) return "Fixed";
            if (def.lanePad != pad.lanePad) return def.lanePad ? "Needs a ROAD pad" : "Needs a SIDE pad";
            if (Scrap < def.cost) return "Not enough Scrap";
            return null;
        }

        public void TryBuild(Pad pad, TurretDef def)
        {
            var why = CanBuild(pad, def);
            if (why != null) { Announce(why, 1.2f); return; }
            Scrap -= def.cost;
            Building.Create(def, pad.pos, pad, transform);
            Fx.Ring(pad.pos, 2.5f, new Color(1f, .8f, .3f), 0.35f);
            Sfx.Play(Sfx.I.build, 0.6f);
        }

        public void TryUpgrade(Building b)
        {
            if (b == null || !b.CanUpgrade) { Announce("Max tier", 1f); return; }
            if (Scrap < b.UpgradeCost) { Announce("Not enough Scrap", 1f); return; }
            Scrap -= b.UpgradeCost;
            b.Upgrade();
            Sfx.Play(Sfx.I.build, 0.6f);
        }

        public void TrySell(Building b)
        {
            if (b == null || b.isCore || (b.pad != null && b.pad.fixedPad)) { Announce("Can't sell that", 1f); return; }
            Scrap += b.SellValue;
            b.Remove();
            Sfx.Play(Sfx.I.build, 0.4f);
        }

        public bool RadioBuff(Vector3 p)
        {
            foreach (var b in Buildings)
                if (b.def.kind == BuildKind.Support && b.Alive && Geo.FlatDist(b.Pos, p) <= b.Range) return true;
            return false;
        }

        public Vector3 LaneDirAt(int lane, Vector3 p)
        {
            var pts = Lanes[lane];
            float best = float.MaxValue; Vector3 dir = Vector3.forward;
            for (int i = 0; i < pts.Length - 1; i++)
            {
                float d = Geo.DistToSegment(p, pts[i], pts[i + 1]);
                if (d < best) { best = d; dir = Geo.Flat(pts[i + 1] - pts[i]).normalized; }
            }
            return dir;
        }
    }
}
