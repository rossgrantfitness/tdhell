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

    /// <summary>
    /// Runs a level: a short prep, then nonstop waves pouring out of the hell gate down all three lanes while the level's boss
    /// grows in a cocoon. When it hatches it marches down one lane (revealed shortly before). Kill it to win; lose the Core and you lose.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager I;
        public static float MapHalf = 56f;
        public GameConfig Cfg;
        public MetaSave Meta;

        public Phase phase = Phase.Briefing;
        public int wave;             // waves released so far
        public float timer, waveTimer;
        public int Scrap, Gold;
        float goldFrac, killGoldFrac, killScrapFrac;
        /// <summary>Spawning pauses while this many demons are alive, to protect the frame rate.</summary>
        public const int MaxAlive = 650;
        public int kills, eliteKills, embersEarned;
        public int heroKills, towerKills, squadKills, champKills; // who got the kill (for balance)
        public int mission;
        public MissionDef Mission;
        public Enemy Boss;
        public bool bossSlain, hordeBroken;
        public float matchTime;
        public RunModifier modifier;

        // Boss cocoon
        public float bossTimer;
        public bool bossHatched, bossRevealed;
        public int bossLane;
        public int levelAtHatch;
        Transform cocoon;
        float victoryT = -1f, burnWarnT;

        // Champions
        public readonly List<Champion> Champions = new List<Champion>();
        public readonly Enemy[] DemonChamps = new Enemy[3];
        readonly float[] demonChampT = new float[3];

        public Vector3[][] Lanes;
        public Pad[][] TowerPads;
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
        readonly HashSet<string> seenTypes = new HashSet<string>();
        float spawnTimer, spawnInterval = 0.2f, squadTimer;
        int spawnLane;
        /// <summary>What the next wave brings, for the HUD preview.</summary>
        public readonly List<(EnemyDef def, int count)> NextWave = new List<(EnemyDef, int)>();

        public bool InMatch => phase == Phase.Prep || phase == Phase.Defense;
        public float CoreHp => Cfg.coreHp * (1f + 0.15f * Meta.upCore);
        float HpPerWave => Mission != null ? Mission.hpPerWave : 0.035f;
        float DmgPerWave => Mission != null ? Mission.dmgPerWave : 0.025f;
        public float EnemyHpMult => (modifier != null ? modifier.enemyHp : 1f) * (1f + HpPerWave * Mathf.Max(0, wave - 1));
        public float EnemySpeedMult => modifier != null ? modifier.enemySpeed : 1f;
        public float EnemyDmgMult => 1f + DmgPerWave * Mathf.Max(0, wave - 1);
        public float TurretDmgMult => 1f + 0.08f * Meta.upTurret;
        public float HeroDmgMult => 1f + 0.06f * Meta.upHero;
        public float SquadHpMult => 1f + 0.1f * Meta.upSquad;
        public float SquadDmgMult => 1f + 0.05f * Meta.upSquad + 0.015f * Mathf.Max(0, wave - 1);
        public string MissionName(int m) => Cfg.missions[Mathf.Clamp(m, 0, Cfg.missions.Count - 1)].name;
        public int MissionCount => Cfg.missions.Count;
        public bool MissionUnlocked(int m) => m == 0 || Meta.wins > 0 || Meta.bossKills > 0;
        public string LaneName(int l) => l >= 0 && l < Cfg.lanes.Count && !string.IsNullOrEmpty(Cfg.lanes[l].name) ? Cfg.lanes[l].name : $"LANE {l + 1}";
        public string BossName => Cfg.Enemy(Mission.bossId)?.name ?? "The Boss";
        /// <summary>Where the hero and champions (re)spawn: just in front of the Core, toward the map.</summary>
        public Vector3 HeroSpawn => Cfg.corePos + Geo.Flat(-Cfg.corePos).normalized * 7f;
        public Vector3 CocoonPos => Cfg.gatePos + Geo.Flat(-Cfg.gatePos).normalized * 6f;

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
            MapHalf = Cfg.mapHalf;
            Buildables = Cfg.buildings.FindAll(b => b.buildable);
            Proj = new Projectiles(transform);
            Hazards = new Hazards(transform);
            // Command-line overrides (used by the autotest): -hero gunny|vex  -mission 1|2 (or hold|boss)
            var heroArg = Arg("-hero"); if (heroArg != null) Meta.selectedHero = heroArg == "vex" ? 1 : 0;
            var missionArg = Arg("-mission"); if (missionArg != null) Meta.selectedMission = missionArg == "boss" || missionArg == "2" ? 1 : 0;
            mission = MissionUnlocked(Meta.selectedMission) || missionArg != null ? Mathf.Clamp(Meta.selectedMission, 0, Cfg.missions.Count - 1) : 0;
            Mission = Cfg.missions[mission];
            var controlsArg = Arg("-controls"); if (controlsArg != null) Meta.controlScheme = controlsArg == "wasd" ? 1 : 0;
            DamageNumbers.Clear();
            if (GetComponent<Juice>() == null) gameObject.AddComponent<Juice>();
            if (FindFirstObjectByType<Sfx>() == null) new GameObject("Sfx").AddComponent<Sfx>();
            if (FindFirstObjectByType<Fx>() == null) new GameObject("Fx").AddComponent<Fx>();
            if (FindFirstObjectByType<HUD>() == null) gameObject.AddComponent<HUD>();
            modifier = RollModifier();
            MapBuilder.Build(this);
            Scrap = Mathf.RoundToInt((Cfg.startScrap + 75 * Meta.upScrap) * modifier.startScrap);
            Hero = Hero.Create(Meta.selectedHero, Cfg, HeroSpawn, transform);
            for (int l = 0; l < Lanes.Length && l < Cfg.champions.Count; l++)
            {
                var ch = Champion.Create(Cfg.champions[l], l, HeroSpawn + Geo.Flat(Random.insideUnitSphere) * 3f, transform);
                ch.transform.position = ch.HoldPoint;
                Champions.Add(ch);
            }
            BuildCocoon();
            bossTimer = Mission.cocoonTime;
            bossLane = Random.Range(0, Lanes.Length);
            PlanWave(1);
            phase = Phase.Briefing;
        }

        RunModifier RollModifier()
        {
            var mods = new List<RunModifier>
            {
                new RunModifier { name = "Clear Night", desc = "No modifier. Count your blessings." },
                new RunModifier { name = "Blood Moon", desc = "Demons move 20% faster.", enemySpeed = 1.2f },
                new RunModifier { name = "Low Scrap", desc = "Start with 35% less Scrap.", startScrap = 0.65f },
                new RunModifier { name = "Elite Surge", desc = "Extra Hell Knights from wave 6.", extraKnights = 1 },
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
            Announce("PREP: build your defenses (B). The horde is coming.", 3f);
        }

        // ---------------- Waves ----------------

        /// <summary>Works out what wave n will bring (shown on the HUD before it arrives).</summary>
        void PlanWave(int n)
        {
            NextWave.Clear();
            foreach (var g in Cfg.waveGen)
            {
                var e = Cfg.Enemy(g.enemyId);
                int c = Mathf.RoundToInt(g.CountFor(n) * Mission.countMult);
                if (e != null && c > 0) NextWave.Add((e, c));
            }
            if (modifier != null && modifier.extraKnights > 0 && n >= 6) { var k = Cfg.Enemy("knight"); if (k != null) NextWave.Add((k, modifier.extraKnights)); }
        }

        void ReleaseWave()
        {
            wave++;
            var batch = new List<EnemyDef>();
            string fresh = null;
            foreach (var (def, count) in NextWave)
            {
                for (int i = 0; i < count; i++) batch.Add(def);
                if (seenTypes.Add(def.id) && wave > 1) fresh = def.name;
            }
            for (int i = batch.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (batch[i], batch[j]) = (batch[j], batch[i]); }
            // The queue pops from the end: the new wave goes in front of any backlog still waiting at the gate.
            spawnQueue.InsertRange(0, batch);
            spawnInterval = Mathf.Clamp(Cfg.waveInterval * 0.8f / Mathf.Max(1, spawnQueue.Count), 0.012f, 0.4f);
            PlanWave(wave + 1);
            if (fresh != null) Announce($"NEW THREAT: {fresh.ToUpper()}", 2.5f);
            else if (wave % 5 == 0) Announce($"WAVE {wave}", 1.5f);
            Sfx.Play(Sfx.I.horn, wave % 5 == 0 ? 0.8f : 0.35f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (announceT > 0) announceT -= Time.unscaledDeltaTime;
            HandleGlobalKeys();
            if (paused) return;

            if (cocoon != null)
            {
                float pulse = 1f + 0.06f * Mathf.Sin(Time.time * (bossTimer < 20 ? 9f : 3f));
                float grow = 0.7f + 0.5f * (1f - Mathf.Clamp01(bossTimer / Mathf.Max(1, Mission.cocoonTime)));
                cocoon.localScale = Vector3.one * pulse * grow;
            }

            if (phase == Phase.Briefing) return;
            if (!InMatch) return;
            matchTime += dt;

            if (phase == Phase.Prep)
            {
                timer -= dt;
                if (timer <= 0 || Inp.Down(Key.Space) || Inp.PadDown(p => p.selectButton))
                {
                    if (timer > 0) { int bonus = Mathf.RoundToInt(timer * 4); Gold += bonus; if (bonus > 0) Announce($"Early start: +{bonus} Gold", 1.5f); }
                    phase = Phase.Defense;
                    waveTimer = 0;
                    squadTimer = 4f;
                    for (int l = 0; l < DemonChamps.Length; l++) demonChampT[l] = 8f + 4f * l;
                }
            }
            else if (phase == Phase.Defense)
            {
                goldFrac += Cfg.passiveGoldPerSec * dt;
                if (goldFrac >= 1) { int g = (int)goldFrac; Gold += g; goldFrac -= g; }
                if (Hero != null) Hero.AddXp(Cfg.passiveXpPerSec * dt);

                if (!hordeBroken)
                {
                    waveTimer -= dt;
                    if (waveTimer <= 0) { waveTimer += Cfg.waveInterval; ReleaseWave(); }

                    spawnTimer = Mathf.Max(spawnTimer - dt, -0.3f); // no burst-spawning after a cap stall
                    while (spawnTimer <= 0 && spawnQueue.Count > 0 && Enemy.All.Count < MaxAlive)
                    {
                        spawnTimer += spawnInterval;
                        var e = spawnQueue[spawnQueue.Count - 1];
                        spawnQueue.RemoveAt(spawnQueue.Count - 1);
                        spawnLane = (spawnLane + 1) % Lanes.Length;
                        Enemy.Spawn(e, spawnLane, Lanes[spawnLane][0], transform);
                    }

                    // Demon lane champions (re)spawn at the gate.
                    for (int l = 0; l < DemonChamps.Length && l < Cfg.demonChampions.Count && l < Lanes.Length; l++)
                    {
                        if (DemonChamps[l] != null && DemonChamps[l].Alive) continue;
                        demonChampT[l] -= dt;
                        if (demonChampT[l] > 0) continue;
                        var def = Cfg.Enemy(Cfg.demonChampions[l]);
                        if (def == null) continue;
                        DemonChamps[l] = Enemy.Spawn(def, l, Lanes[l][0], transform);
                        demonChampT[l] = Cfg.demonChampionRespawn;
                    }

                    TickCocoon(dt);
                }

                squadTimer -= dt;
                if (squadTimer <= 0)
                {
                    squadTimer = Cfg.squadInterval;
                    SpawnSquads();
                }

                // The air at the gate burns: going deep is a gamble.
                if (Hero != null && !Hero.Dead && Geo.FlatDist(Hero.Pos, Cfg.gatePos) < Cfg.gateBurnRadius)
                {
                    Hero.TakeDamage(Hero.maxHp * Cfg.gateBurnPerSec * dt, null, 1f);
                    burnWarnT -= dt;
                    if (burnWarnT <= 0) { burnWarnT = 4f; Announce("THE GATE BURNS: GET BACK!", 1.5f); }
                }

                if (hordeBroken && Enemy.All.Count > 0)
                {
                    foreach (var fleeing in Enemy.All) Fx.Burst(fleeing.Pos + Vector3.up, 1.2f, new Color(.9f, .25f, .05f), 0.4f);
                    Enemy.ClearAll();
                    spawnQueue.Clear();
                }
                if (victoryT > 0) { victoryT -= dt; if (victoryT <= 0) EndMatch(true); }
            }

            DemonGrid.Rebuild();
            var all = Enemy.All;
            for (int i = all.Count - 1; i >= 0; i--) { if (i < all.Count) all[i].Frame(dt); }
            for (int i = Squads.Count - 1; i >= 0; i--) { if (i < Squads.Count) Squads[i].Tick(dt); }
            for (int i = 0; i < Champions.Count; i++) Champions[i].Tick(dt);
            for (int i = Buildings.Count - 1; i >= 0; i--) { if (i < Buildings.Count && phase != Phase.Defeat) Buildings[i].Tick(dt); }
            Proj.Tick(dt);
            Hazards.Tick(dt);
        }

        // ---------------- Boss cocoon ----------------

        void BuildCocoon()
        {
            cocoon = new GameObject("Boss Cocoon").transform;
            cocoon.SetParent(transform, false);
            cocoon.position = CocoonPos;
            var flesh = new Color(.62f, .2f, .18f);
            Prim.Make(PrimitiveType.Sphere, cocoon, new Vector3(0, 3.2f, 0), new Vector3(5f, 6.5f, 5f), flesh, false, false);
            Prim.Make(PrimitiveType.Sphere, cocoon, new Vector3(0, 3.2f, 0), new Vector3(3.4f, 5f, 3.4f), new Color(1f, .35f, .1f), true, false);
            for (int i = 0; i < 6; i++)
            {
                var v = Prim.Make(PrimitiveType.Cube, cocoon, Quaternion.Euler(0, i * 60f, 0) * new Vector3(0, 3.2f, 2.45f), new Vector3(0.25f, 6f, 0.25f), new Color(.35f, .06f, .05f), false, false);
                v.transform.localRotation = Quaternion.Euler(0, i * 60f, 8f);
            }
            Prim.Make(PrimitiveType.Cylinder, cocoon, new Vector3(0, 0.05f, 0), new Vector3(9f, 0.02f, 9f), new Color(.5f, .05f, .02f), true, false);
        }

        void TickCocoon(float dt)
        {
            if (bossHatched) return;
            bossTimer -= dt;
            if (!bossRevealed && bossTimer <= 30f)
            {
                bossRevealed = true;
                Announce($"THE COCOON STIRS... {BossName.ToUpper()} WILL TAKE THE {LaneName(bossLane)}", 4f);
                Sfx.Play(Sfx.I.horn, 0.9f, 0);
            }
            if (bossTimer <= 0) Hatch();
        }

        void Hatch()
        {
            bossHatched = true;
            levelAtHatch = Hero != null ? Hero.level : 0;
            var def = Cfg.Enemy(Mission.bossId);
            var pos = CocoonPos;
            if (cocoon != null)
            {
                Fx.Burst(cocoon.position + Vector3.up * 3f, 7f, new Color(.8f, .1f, .05f), 0.8f);
                Fx.Gibs(cocoon.position + Vector3.up * 3f, new Color(.62f, .2f, .18f), 24, 14f, 0.6f);
                Fx.Splat(cocoon.position, 7f, new Color(.42f, .04f, .05f));
                Destroy(cocoon.gameObject);
                cocoon = null;
            }
            if (def == null) return;
            var b = Enemy.Spawn(def, bossLane, pos, transform);
            b.maxHp = b.hp = b.maxHp * Mission.bossHpMult;
            Boss = b;
            CameraRig.I?.Shake(1f);
            Sfx.Play(Sfx.I.horn, 1f, 0);
            Announce($"{def.name.ToUpper()} HAS HATCHED: {LaneName(bossLane)}!", 4.5f);
            Debug.Log($"[BOSS] hatched at {matchTime:0}s on lane {bossLane}, hero level {levelAtHatch}, boss hp {b.maxHp:0}");
        }

        /// <summary>Wakes the boss early in exchange for a Gold and Scrap bonus (for players who feel ready).</summary>
        public void ProvokeBoss()
        {
            if (!InMatch || bossHatched || phase != Phase.Defense) return;
            int bonus = Mathf.RoundToInt(bossTimer * 4f);
            Gold += bonus; Scrap += bonus / 2;
            Announce($"PROVOKED! +{bonus} Gold, +{bonus / 2} Scrap", 2f);
            if (!bossRevealed) { bossRevealed = true; }
            Hatch();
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
                Debug.Log($"[BOSS] slain at {matchTime:0}s");
                // The boss is the objective: with it dead the horde breaks and scatters back into the gate.
                hordeBroken = true;
                spawnQueue.Clear();
                victoryT = 3.5f;
                Announce($"{e.def.name.ToUpper()} IS DEAD. THE HORDE BREAKS!", 4f);
            }
            if (e.def.champion)
            {
                Announce($"{e.def.name.ToUpper()} SLAIN!", 2.5f);
                Sfx.Play(Sfx.I.levelUp, 0.6f);
                if (e.lane >= 0 && e.lane < demonChampT.Length) demonChampT[e.lane] = Cfg.demonChampionRespawn;
            }
            // Fractional rewards add up, so swarm fodder worth 0.4 Scrap each still pays out.
            if (killer is Hero) heroKills++; else if (killer is Building) towerKills++; else if (killer is Squad) squadKills++; else if (killer is Champion) champKills++;
            killScrapFrac += e.def.scrap * Cfg.killScrapMult;
            int s = (int)killScrapFrac; Scrap += s; killScrapFrac -= s;
            killGoldFrac += e.def.gold * (killer is Hero ? 1.5f : 1f);
            int g = (int)killGoldFrac; Gold += g; killGoldFrac -= g;
            // XP: full for kills near the hero (or by the hero), a trickle for the rest of the map. You level by being in the fight.
            if (Hero != null)
            {
                bool near = killer is Hero || (!Hero.Dead && Geo.FlatDist(Hero.Pos, e.Pos) <= Cfg.xpShareRadius);
                Hero.AddXp(e.def.xp * (near ? 1f : Cfg.xpFarMult));
            }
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
            float sup = 30 * wave + 20 + (won ? 300 + 200 * mission : 0);
            if (!won) sup *= 0.5f;
            rewardSupplies = Mathf.RoundToInt(sup);
            rewardEmbers = embersEarned + wave / 4 + (won ? 5 + 3 * mission : 0);
            Meta.supplies += rewardSupplies;
            Meta.embers += rewardEmbers;
            Meta.runs++;
            if (won) { Meta.wins++; if (mission == 1) Meta.bossWins++; }
            Meta.bestWave = Mathf.Max(Meta.bestWave, wave);
            Meta.bestLevel = Mathf.Max(Meta.bestLevel, Hero.level);
            Meta.Save();
            Announce(won ? $"{BossName.ToUpper()} IS DEAD" : "THE ENCLAVE HAS FALLEN", 4f);
        }

        /// <summary>Briefing-screen choices are saved and the scene reloads so the map, hero and waves match.</summary>
        public void SelectHero(int h) { if (Meta.selectedHero == h) return; Meta.selectedHero = h; Meta.Save(); Restart(); }
        public void SelectMission(int m) { if (Meta.selectedMission == m || !MissionUnlocked(m)) return; Meta.selectedMission = m; Meta.Save(); Restart(); }
        public void ToggleControls() { Meta.controlScheme = Meta.controlScheme == 1 ? 0 : 1; Meta.Save(); if (Hero != null) Hero.attackMovePending = false; }
        public string ControlsName => Meta.controlScheme == 1 ? "WASD + mouse aim" : "Right-click (MOBA)";

        /// <summary>Player game speed (1x or 2x). The autotest sets its own.</summary>
        public static bool FastForward;
        public void ToggleSpeed()
        {
            FastForward = !FastForward;
            Juice.BaseScale = FastForward ? 2f : 1f;
            Announce(FastForward ? "SPEED 2x" : "SPEED 1x", 1f);
        }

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
            if (Inp.Down(Key.T)) ToggleSpeed();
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
            if (!overUI && Inp.MouseGround(out var mp)) hoverPad = NearestPad(mp, 2.4f);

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

            if (selectedPad.Empty && selectedPad.fixedPad)
            {
                if (Inp.Down(Key.U) || Inp.Down(Key.Digit1) || Inp.PadDown(p => p.buttonSouth)) TryRebuild(selectedPad);
            }
            else if (selectedPad.Empty)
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
                if (Inp.Down(Key.H) || Inp.PadDown(p => p.buttonNorth)) TryRepair(selectedPad.building);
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

        /// <summary>Rebuilds a destroyed checkpoint tower on its old foundation.</summary>
        public void TryRebuild(Pad pad)
        {
            if (pad == null || !pad.fixedPad || !pad.Empty) return;
            if (Scrap < Cfg.laneTowerRebuild) { Announce("Not enough Scrap", 1f); return; }
            Scrap -= Cfg.laneTowerRebuild;
            Building.Create(Cfg.Building("lanetower"), pad.pos, pad, transform);
            Fx.Ring(pad.pos, 3.5f, new Color(.4f, .8f, 1f), 0.5f);
            Sfx.Play(Sfx.I.build, 0.8f);
            Announce($"{LaneName(pad.lane)} TOWER REBUILT", 1.5f);
        }

        public void TryUpgrade(Building b)
        {
            if (b == null || !b.CanUpgrade) { Announce("Max tier", 1f); return; }
            if (Scrap < b.UpgradeCost) { Announce("Not enough Scrap", 1f); return; }
            Scrap -= b.UpgradeCost;
            b.Upgrade();
            Sfx.Play(Sfx.I.build, 0.6f);
        }

        public void TryRepair(Building b)
        {
            if (b == null || !b.CanRepair) { Announce(b != null && b.def.kind == BuildKind.LaneTower ? "Already at full health" : "Only checkpoint towers can be repaired", 1f); return; }
            int cost = b.RepairCost;
            if (Scrap < cost)
            {
                // Partial repair with whatever Scrap there is.
                if (Scrap <= 0) { Announce("Not enough Scrap", 1f); return; }
                b.hp = Mathf.Min(b.maxHp, b.hp + Scrap / Cfg.laneTowerRepairPerHp);
                Scrap = 0;
            }
            else { Scrap -= cost; b.Repair(); }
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
