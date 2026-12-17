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
    /// Runs a level on the hill. A short prep, then waves pour out of the hell portal and climb the spiral road nonstop.
    /// The boss comes up the road at a set time: kill it to win. Lose the house at the top and you lose.
    /// Every hero level-up pauses the action for a pick of three upgrade cards.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager I;
        public GameConfig Cfg;
        public MetaSave Meta;

        public Phase phase = Phase.Briefing;
        public int wave;             // waves released so far
        public float timer, waveTimer;
        public int Scrap;
        float killScrapFrac;
        /// <summary>Spawning pauses while this many demons are alive, to protect the frame rate.</summary>
        public const int MaxAlive = 650;
        public int kills, eliteKills, embersEarned;
        public int heroKills, towerKills, houseKills; // who got the kill (for balance)
        public int mission;
        public MissionDef Mission;
        public Enemy Boss;
        public bool bossSlain, bossCalled, bossWarned, hordeBroken;
        public float bossTimer;
        public int levelAtBoss;
        public float matchTime;
        public RunModifier modifier;
        float victoryT = -1f;

        /// <summary>One lane: the road from the hell portal, up the spiral, to the top.</summary>
        public Vector3[][] Lanes;
        /// <summary>How far up the spiral each road waypoint is (-1 on the plain before the hill).</summary>
        public float[] LanePhi;
        public Vector3 PortalPos;
        public readonly List<Building> Buildings = new List<Building>();
        public readonly List<Building> Walls = new List<Building>();
        public readonly List<Pad> Pads = new List<Pad>();
        /// <summary>The house on the hilltop.</summary>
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

        public bool paused, showHelp, showFps;
        public string announce; public float announceT;
        public int rewardSupplies, rewardEmbers;

        // Upgrade cards: one pick of three per hero level
        public readonly List<CardDef> Offer = new List<CardDef>();
        readonly Dictionary<string, int> taken = new Dictionary<string, int>();
        public readonly List<string> PickLog = new List<string>();
        public int pendingCards, rerolls;
        public bool Choosing => Offer.Count > 0;
        // Run-wide card effects
        public float turretDmgBonus, turretRateBonus, scrapBonus, houseHpBonus, houseGunBonus, novaBonus;
        public int holyGround;

        readonly List<EnemyDef> spawnQueue = new List<EnemyDef>();
        readonly HashSet<string> seenTypes = new HashSet<string>();
        float spawnTimer, spawnInterval = 0.2f;
        /// <summary>What the next wave brings, for the HUD preview.</summary>
        public readonly List<(EnemyDef def, int count)> NextWave = new List<(EnemyDef, int)>();

        public bool InMatch => phase == Phase.Prep || phase == Phase.Defense;
        public float CoreHp => Cfg.coreHp * (1f + 0.15f * Meta.upCore + houseHpBonus);
        public float EnemyHpMult => (modifier != null ? modifier.enemyHp : 1f) * (1f + Mission.hpPerWave * Mathf.Max(0, wave - 1));
        public float EnemySpeedMult => Cfg.enemySpeedMult * (modifier != null ? modifier.enemySpeed : 1f);
        public float EnemyDmgMult => 1f + Mission.dmgPerWave * Mathf.Max(0, wave - 1);
        public float TurretDmgMult => (1f + 0.08f * Meta.upTurret) * (1f + turretDmgBonus);
        public float HeroDmgMult => 1f + 0.06f * Meta.upHero;
        public string MissionName(int m) => Cfg.missions[Mathf.Clamp(m, 0, Cfg.missions.Count - 1)].name;
        public int MissionCount => Cfg.missions.Count;
        public bool MissionUnlocked(int m) => m == 0 || Meta.wins > 0 || Meta.bossKills > 0;
        public string BossName => Cfg.Enemy(Mission.bossId)?.name ?? "The Boss";
        /// <summary>Where the hero (re)spawns: on the hilltop, in front of the house.</summary>
        public Vector3 HeroSpawn => Hill.HousePos + new Vector3(0, 0, -5.2f);
        public int TakenCount(string id) => taken.TryGetValue(id, out var n) ? n : 0;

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
            Geo.Ground = Hill.Height;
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
            rerolls = Cfg.cardRerolls + Meta.upSquad;
            bossTimer = Mission.cocoonTime;
            PlanWave(1);
            phase = Phase.Briefing;
        }

        RunModifier RollModifier()
        {
            var mods = new List<RunModifier>
            {
                new RunModifier { name = "Clear Night", desc = "No modifier. Count your blessings." },
                new RunModifier { name = "Blood Moon", desc = "Demons climb 20% faster.", enemySpeed = 1.2f },
                new RunModifier { name = "Low Scrap", desc = "Start with 35% less Scrap.", startScrap = 0.65f },
                new RunModifier { name = "Elite Surge", desc = "An extra Hell Knight in every wave from wave 6.", extraKnights = 1 },
                new RunModifier { name = "Ash Fog", desc = "Smoke rolls over the hill.", fogMult = 0.6f },
            };
            return Meta.runs == 0 ? mods[0] : mods[Random.Range(0, mods.Count)];
        }

        public void Announce(string text, float dur) { announce = text; announceT = dur; }

        public void Deploy()
        {
            if (phase != Phase.Briefing) return;
            phase = Phase.Prep;
            timer = Cfg.prepTime;
            Announce("BUILD TURRETS ON THE LEDGES: CLICK A GREEN PAD", 3.5f);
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
            // The queue pops from the end: the new wave goes in front of any backlog still waiting at the portal.
            spawnQueue.InsertRange(0, batch);
            spawnInterval = Mathf.Clamp(Cfg.waveInterval * 0.75f / Mathf.Max(1, spawnQueue.Count), 0.03f, 0.5f);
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
            if (Choosing) { CardKeys(); return; }

            if (phase == Phase.Briefing) return;
            if (!InMatch) return;
            matchTime += dt;

            if (phase == Phase.Prep)
            {
                timer -= dt;
                if (timer <= 0 || Inp.Down(Key.Space) || Inp.PadDown(p => p.selectButton)) StartWaves();
            }
            else if (phase == Phase.Defense)
            {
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
                        Enemy.Spawn(e, 0, PortalPos, transform);
                    }
                    TickBoss(dt);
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
            for (int i = Buildings.Count - 1; i >= 0; i--) { if (i < Buildings.Count && phase != Phase.Defeat) Buildings[i].Tick(dt); }
            Proj.Tick(dt);
            Hazards.Tick(dt);
        }

        public void StartWaves()
        {
            if (phase != Phase.Prep) return;
            phase = Phase.Defense;
            waveTimer = 0;
            Announce("HERE THEY COME!", 1.5f);
        }

        // ---------------- Boss ----------------

        void TickBoss(float dt)
        {
            if (bossCalled) return;
            bossTimer -= dt;
            if (!bossWarned && bossTimer <= 20f)
            {
                bossWarned = true;
                Announce($"{BossName.ToUpper()} IS COMING UP THE HILL IN 20 SECONDS", 4f);
                Sfx.Play(Sfx.I.horn, 0.9f, 0);
            }
            if (bossTimer <= 0) CallBoss();
        }

        void CallBoss()
        {
            bossCalled = true;
            bossWarned = true;
            levelAtBoss = Hero != null ? Hero.level : 0;
            var def = Cfg.Enemy(Mission.bossId);
            if (def == null) return;
            var b = Enemy.Spawn(def, 0, PortalPos, transform);
            // The boss has a fixed health pool per level: it does not grow with the wave count like the horde.
            b.maxHp = b.hp = def.hp * Mission.bossHpMult * (modifier != null ? modifier.enemyHp : 1f);
            Boss = b;
            CameraRig.I?.Shake(1f);
            Debug.Log($"[BOSS] arrived at {matchTime:0}s, hero level {levelAtBoss}, boss hp {b.maxHp:0}");
        }

        /// <summary>Calls the boss early in exchange for Scrap (for players who feel ready).</summary>
        public void ProvokeBoss()
        {
            if (phase != Phase.Defense || bossCalled) return;
            int bonus = Mathf.RoundToInt(bossTimer * 2f);
            Scrap += bonus;
            Announce($"PROVOKED! +{bonus} Scrap", 2f);
            CallBoss();
        }

        void LateUpdate()
        {
            if (InMatch && !paused && !Choosing) BuildInput();
            ConsumeLeftClick = false;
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
                // The boss is the objective: with it dead the horde breaks and flees back into the portal.
                hordeBroken = true;
                spawnQueue.Clear();
                victoryT = 3.5f;
                Announce($"{e.def.name.ToUpper()} IS DEAD. THE HORDE BREAKS!", 4f);
            }
            if (killer is Hero) heroKills++;
            else if (killer is Building b) { if (b.isCore) houseKills++; else towerKills++; }
            // Fractional rewards add up, so swarm fodder worth 0.4 Scrap each still pays out.
            killScrapFrac += e.def.scrap * Cfg.killScrapMult * (1f + scrapBonus);
            int s = (int)killScrapFrac; Scrap += s; killScrapFrac -= s;
            if (Hero != null)
            {
                Hero.AddXp(e.def.xp);
                if (killer is Hero && Hero.lifesteal > 0) Hero.Heal(Hero.lifesteal);
            }
        }

        public void OnCoreDestroyed()
        {
            if (!InMatch) return;
            Fx.Burst(Core.Pos + Vector3.up * 3, 8f, new Color(1f, .6f, .2f), 1.2f);
            Fx.Gibs(Core.Pos + Vector3.up * 3, new Color(.9f, .85f, .75f), 20, 12f, 0.6f);
            Sfx.Play(Sfx.I.boom, 1f, 0);
            EndMatch(false);
        }

        void EndMatch(bool won)
        {
            phase = won ? Phase.Victory : Phase.Defeat;
            buildMode = false;
            Offer.Clear(); pendingCards = 0;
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
            Announce(won ? $"{BossName.ToUpper()} IS DEAD" : "THE HOUSE HAS FALLEN", 4f);
        }

        // ---------------- Upgrade cards ----------------

        /// <summary>Called on every hero level-up: queues a pick of three upgrade cards (the action pauses while you choose).</summary>
        public void QueueCard()
        {
            if (!InMatch) return;
            pendingCards++;
            if (!Choosing) DealCards();
        }

        void DealCards()
        {
            Cards.Roll(this, Offer);
            if (Offer.Count == 0) pendingCards = 0;
            else Sfx.Play(Sfx.I.levelUp, 0.5f);
        }

        public void PickCard(int i)
        {
            if (i < 0 || i >= Offer.Count) return;
            var c = Offer[i];
            string title = c.Title(this);
            c.apply(this);
            taken[c.id] = TakenCount(c.id) + 1;
            PickLog.Add(c.id);
            Offer.Clear();
            pendingCards = Mathf.Max(0, pendingCards - 1);
            Announce(title.ToUpper() + "!", 1.2f);
            if (Hero != null) Fx.Ring(Hero.Pos, 3f, Cards.KindColor(c.kind), 0.5f);
            Sfx.Play(Sfx.I.build, 0.7f);
            if (pendingCards > 0) DealCards();
        }

        public void Reroll()
        {
            if (rerolls <= 0 || !Choosing) return;
            rerolls--;
            DealCards();
        }

        void CardKeys()
        {
            if (Inp.Down(Key.Digit1) || Inp.Down(Key.Numpad1) || Inp.PadDown(p => p.buttonWest)) PickCard(0);
            else if (Inp.Down(Key.Digit2) || Inp.Down(Key.Numpad2) || Inp.PadDown(p => p.buttonNorth)) PickCard(1);
            else if (Inp.Down(Key.Digit3) || Inp.Down(Key.Numpad3) || Inp.PadDown(p => p.buttonEast)) PickCard(2);
            else if (Inp.Down(Key.X) || Inp.PadDown(p => p.buttonSouth)) Reroll();
        }

        /// <summary>Briefing-screen choices are saved and the scene reloads so the map, hero and waves match.</summary>
        public void SelectHero(int h) { if (Meta.selectedHero == h) return; Meta.selectedHero = h; Meta.Save(); Restart(); }
        public void SelectMission(int m) { if (Meta.selectedMission == m || !MissionUnlocked(m)) return; Meta.selectedMission = m; Meta.Save(); Restart(); }
        public void ToggleControls() { Meta.controlScheme = Meta.controlScheme == 1 ? 0 : 1; Meta.Save(); if (Hero != null) Hero.attackMovePending = false; }
        public string ControlsName => Meta.controlScheme == 1 ? "WASD + mouse aim" : "Click to move";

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
            if (Inp.Down(Key.Escape) || Inp.PadDown(p => p.startButton))
            {
                if (buildMode && !Choosing) { buildMode = false; selectedPad = null; }
                else SetPaused(!paused);
            }
            if (paused || Choosing) return;
            if (Inp.Down(Key.T)) ToggleSpeed();
            if (Inp.Down(Key.B) || Inp.PadDown(p => p.dpad.up)) { buildMode = !buildMode; if (!buildMode) selectedPad = null; }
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
            bool ground = Inp.MouseGround(out var mp) && !overUI;
            if (ground) hoverPad = NearestPad(mp, 2.2f);

            if (Inp.LeftClick && !overUI && !ConsumeLeftClick && !(Hero != null && Hero.attackMovePending))
            {
                if (hoverPad != null) { selectedPad = hoverPad; buildMode = true; }
                else if (ground && Geo.Flat(mp).magnitude < Hill.PlateauR + 0.5f && Hero != null && Meta.controlScheme == 0)
                {
                    Hero.MoveTo(mp); // click (or tap) the hilltop to move the hero
                    Fx.Ring(Hero.ClampMap(mp), 0.6f, new Color(.3f, 1f, .4f), 0.25f);
                }
                else if (ground) { selectedPad = null; buildMode = false; }
            }

            // Gamepad: shoulder buttons step through the pads along the road.
            if (buildMode && Inp.Pad != null && Pads.Count > 0)
            {
                int idx = selectedPad != null ? Pads.IndexOf(selectedPad) : -1;
                if (Inp.PadDown(p => p.rightShoulder)) selectedPad = Pads[(idx + 1) % Pads.Count];
                if (Inp.PadDown(p => p.leftShoulder)) selectedPad = Pads[(idx - 1 + Pads.Count) % Pads.Count];
            }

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
                if (Inp.Down(Key.H) || Inp.PadDown(p => p.buttonNorth)) TryRepair(selectedPad.building);
                if (Inp.Down(Key.X) || Inp.PadDown(p => p.dpad.down)) TrySell(selectedPad.building);
            }
        }

        public Pad NearestPad(Vector3 p, float maxDist)
        {
            Pad best = null; float bd = maxDist * maxDist;
            foreach (var pad in Pads)
            {
                if (Mathf.Abs(pad.pos.y - p.y) > 2f) continue; // a pad on the terrace above or below
                float d = Geo.FlatSqr(p, pad.pos);
                if (d < bd) { bd = d; best = pad; }
            }
            return best;
        }

        public string CanBuild(Pad pad, TurretDef def)
        {
            if (pad == null) return "No pad";
            if (!pad.Empty) return "Occupied";
            if (def.lanePad != pad.lanePad) return def.lanePad ? "Needs a ROAD pad" : "Needs a LEDGE pad";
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

        public void TryRepair(Building b)
        {
            if (b == null || !b.CanRepair) { Announce("Nothing to repair", 1f); return; }
            int cost = b.RepairCost;
            if (Scrap < cost)
            {
                // Partial repair with whatever Scrap there is.
                if (Scrap <= 0) { Announce("Not enough Scrap", 1f); return; }
                b.hp = Mathf.Min(b.maxHp, b.hp + Scrap / Cfg.repairPerHp);
                Scrap = 0;
            }
            else { Scrap -= cost; b.Repair(); }
            Sfx.Play(Sfx.I.build, 0.6f);
        }

        public void TrySell(Building b)
        {
            if (b == null || b.isCore) { Announce("Can't sell that", 1f); return; }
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

        /// <summary>Uphill direction of the road at p.</summary>
        public Vector3 RoadDirAt(Vector3 p) => Hill.Tangent(Mathf.Clamp(Hill.PhiAt(p), 0f, Hill.Phi));
    }
}
