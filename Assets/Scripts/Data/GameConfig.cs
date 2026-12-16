using System;
using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    public enum BuildKind { Turret, Wall, Trap, Support, LaneTower, Core }
    public enum ShotKind { Hitscan, Lob, Flame }

    [Serializable]
    public class TurretDef
    {
        public string id = "mg";
        public string name = "MG Nest";
        [TextArea] public string desc = "";
        public BuildKind kind = BuildKind.Turret;
        public bool buildable = true;
        public bool lanePad;          // true = goes on the road (walls/traps), false = beside the road
        public int cost = 100;
        public float hp = 300;
        public float damage = 10;
        public float range = 10;
        public float minRange;
        public float fireInterval = 0.5f;
        public ShotKind shot = ShotKind.Hitscan;
        public float aoe;
        public float slow;
        public float pierce;          // 0..1 armor ignored
        public bool oneShot;          // propane mine
        public float upgradeMult = 1.45f;
        public Color color = Color.gray;
        public Vector3 size = Vector3.one;
    }

    [Serializable]
    public class EnemyDef
    {
        public string id = "imp";
        public string name = "Imp";
        public float hp = 50;
        public float speed = 3;
        public float damage = 10;
        public float attackInterval = 1;
        public float range = 1;
        public float aggro = 6;
        [Range(0, 0.9f)] public float armor;
        public bool ranged;
        public bool runner;   // hellhound: ignores most things, sprints for the core
        public bool siege;    // goes for buildings, triple damage to them
        public bool elite;    // hell knight: buffs nearby demons
        public bool boss;     // world boss: health bar, CC-resistant
        public float xp = 5, gold = 2, scrap = 2;
        public int embers;
        public Color color = Color.red;
        public Vector3 size = Vector3.one;
    }

    [Serializable]
    public class SpawnGroup { public string enemyId; public int count; }

    [Serializable]
    public class WaveDef
    {
        public List<SpawnGroup> groups = new List<SpawnGroup>();
        public float spawnInterval = 0.3f;
        public bool hellstorm;
    }

    [Serializable]
    public class ItemDef
    {
        public string id, name;
        public int cost;
        public float ad, attackSpeed, move, armor, hp, regen, haste, abilityPower, range, pierce;
        public string desc;
    }

    [Serializable]
    public class SquadDef
    {
        public string name = "Rifleman";
        public float hp = 140, damage = 11, range = 9, interval = 0.9f, speed = 3.2f;
        public Color color = new Color(0.3f, 0.45f, 0.75f);
    }

    [Serializable]
    public class HeroDef
    {
        public string name = "Gunny";
        public float baseHp = 650, hpPerLevel = 38;
        public float baseAd = 20, adPerLevel = 2.0f;
        public float moveSpeed = 7.5f, armor = 0.15f, regen = 4f;
        public float xpBase = 8, xpGrowth = 3.4f;
        public float respawnBase = 6, respawnPerLevel = 0.15f;
        public float passiveRadius = 10f, passiveFireRate = 0.15f;
    }

    [Serializable]
    public class LaneDef { public Vector3[] points; }

    [CreateAssetMenu(menuName = "TDFH/Game Config")]
    public class GameConfig : ScriptableObject
    {
        [Tooltip("Bumped when a code update replaces content in this asset (see MergeDefaults).")]
        public int dataVersion;
        public const int CurrentDataVersion = 4;

        [Header("Match")]
        public int startScrap = 400;
        public float coreHp = 4000;
        public float prepTime = 60;
        public float breakTime = 18;
        public float squadInterval = 30;
        public float passiveGoldPerSec = 2;
        [Tooltip("Multiplies the Scrap every demon drops.")] public float killScrapMult = 0.75f;
        public float sellRefund = 0.7f;
        public float waveClearScrapBase = 100, waveClearScrapPerWave = 20;
        public float waveClearXpPerWave = 90;
        public Vector3 corePos = new Vector3(-56, 0, 0);

        [Header("Data")]
        public HeroDef hero = new HeroDef();
        public HeroDef vex = new HeroDef { name = "Vex", baseHp = 520, hpPerLevel = 30, baseAd = 24, adPerLevel = 2.4f, moveSpeed = 8.6f, armor = 0.08f, regen = 3.5f };
        public List<TurretDef> buildings = new List<TurretDef>();
        public List<EnemyDef> enemies = new List<EnemyDef>();
        [Tooltip("Mission 1-1: Hold the Line")] public List<WaveDef> waves = new List<WaveDef>();
        [Tooltip("Mission 1-B: The Butcher. The wave containing a boss enemy is the boss wave.")] public List<WaveDef> bossWaves = new List<WaveDef>();
        public List<ItemDef> items = new List<ItemDef>();
        public SquadDef rifleman = new SquadDef();
        public SquadDef shotgunner = new SquadDef { name = "Shotgunner", hp = 200, damage = 24, range = 5, interval = 1.2f, speed = 3.2f, color = new Color(0.25f, 0.35f, 0.6f) };
        public List<LaneDef> lanes = new List<LaneDef>();

        public TurretDef Building(string id) => buildings.Find(b => b.id == id);
        public EnemyDef Enemy(string id) => enemies.Find(e => e.id == id);

        public static GameConfig Load()
        {
            var c = Resources.Load<GameConfig>("GameConfig");
            if (c == null || c.buildings.Count == 0) { c = CreateInstance<GameConfig>(); c.FillDefaults(); }
            else c.MergeDefaults();
            return c;
        }

        /// <summary>Adds any buildings, enemies, items or wave lists introduced in code since the asset was created. Never overwrites tuned values.</summary>
        public bool MergeDefaults()
        {
            var d = CreateInstance<GameConfig>();
            d.FillDefaults();
            bool changed = false;
            foreach (var b in d.buildings) if (Building(b.id) == null) { buildings.Add(b); changed = true; }
            foreach (var e in d.enemies) if (Enemy(e.id) == null) { enemies.Add(e); changed = true; }
            foreach (var it in d.items) if (items.Find(x => x.id == it.id) == null) { items.Add(it); changed = true; }
            if (waves.Count == 0) { waves = d.waves; changed = true; }
            if (bossWaves.Count == 0) { bossWaves = d.bossWaves; changed = true; }
            if (lanes.Count == 0) { lanes = d.lanes; changed = true; }
            if (dataVersion < 2)
            {
                // Feel pass: comic palette for demons, swarm-sized waves, shorter prep/breaks for 10-15 minute missions.
                foreach (var de in d.enemies) { var e = Enemy(de.id); if (e != null) e.color = de.color; }
                waves = d.waves;
                bossWaves = d.bossWaves;
                prepTime = d.prepTime;
                breakTime = d.breakTime;
                changed = true;
            }
            if (dataVersion < 3)
            {
                // The Core's own gun was too weak to finish off the stragglers that reach it.
                var core = Building("core"); var dc = d.Building("core");
                if (core != null && dc != null) { core.damage = dc.damage; core.range = dc.range; core.fireInterval = dc.fireInterval; }
                changed = true;
            }
            if (dataVersion < 4)
            {
                // Toughness pass: bigger, heavier late waves and a slower hero snowball (wave-clear XP was most of it).
                waves = d.waves;
                bossWaves = d.bossWaves;
                waveClearXpPerWave = d.waveClearXpPerWave;
                waveClearScrapPerWave = d.waveClearScrapPerWave;
                killScrapMult = d.killScrapMult;
                hero.xpGrowth = d.hero.xpGrowth;
                vex.xpGrowth = d.vex.xpGrowth;
                var bu = Enemy("butcher"); var dbu = d.Enemy("butcher");
                if (bu != null && dbu != null) bu.hp = dbu.hp;
                changed = true;
            }
            if (dataVersion != CurrentDataVersion) { dataVersion = CurrentDataVersion; changed = true; }
            DestroyImmediate(d);
            return changed;
        }

        static Color C(float r, float g, float b) => new Color(r, g, b);

        public void FillDefaults()
        {
            dataVersion = CurrentDataVersion;
            buildings = new List<TurretDef>
            {
                new TurretDef { id="mg", name="MG Nest", desc="Fast, steady fire.", cost=100, hp=300, damage=9, range=11, fireInterval=0.18f, color=C(.55f,.5f,.35f), size=new Vector3(1.6f,1.2f,1.6f) },
                new TurretDef { id="sniper", name="Sniper Perch", desc="Long range, armor-piercing. Kills Brutes.", cost=175, hp=250, damage=75, range=20, fireInterval=1.6f, pierce=0.75f, color=C(.35f,.42f,.3f), size=new Vector3(1.2f,3.2f,1.2f) },
                new TurretDef { id="mortar", name="Mortar", desc="Area damage. Can't hit close.", cost=225, hp=300, damage=55, range=18, minRange=5, fireInterval=2.4f, shot=ShotKind.Lob, aoe=3.2f, color=C(.4f,.4f,.45f), size=new Vector3(1.8f,1f,1.8f) },
                new TurretDef { id="flamer", name="Flamethrower", desc="Short range cone that melts fodder.", cost=150, hp=350, damage=7, range=6.5f, fireInterval=0.12f, shot=ShotKind.Flame, color=C(.6f,.25f,.1f), size=new Vector3(1.4f,1.4f,1.4f) },
                new TurretDef { id="radio", name="Radio Tower", desc="Nearby turrets fire 20% faster.", kind=BuildKind.Support, cost=200, hp=250, range=9, color=C(.5f,.5f,.55f), size=new Vector3(.6f,5f,.6f) },
                new TurretDef { id="sandbags", name="Sandbag Line", desc="Blocks the road. Cheap.", kind=BuildKind.Wall, lanePad=true, cost=50, hp=700, color=C(.5f,.45f,.3f), size=new Vector3(5.5f,1.2f,1.4f) },
                new TurretDef { id="barricade", name="Car Barricade", desc="Blocks the road. Tough.", kind=BuildKind.Wall, lanePad=true, cost=120, hp=1600, color=C(.35f,.15f,.12f), size=new Vector3(5.8f,1.6f,2.4f) },
                new TurretDef { id="spikes", name="Spike Strip", desc="Damages and slows demons on top.", kind=BuildKind.Trap, lanePad=true, cost=75, damage=14, range=2.8f, fireInterval=0.5f, slow=0.35f, color=C(.3f,.3f,.3f), size=new Vector3(5f,.12f,2.4f) },
                new TurretDef { id="propane", name="Propane Mine", desc="One big explosion.", kind=BuildKind.Trap, lanePad=true, oneShot=true, cost=60, damage=240, range=1.8f, aoe=4.5f, fireInterval=0.1f, color=C(.8f,.15f,.1f), size=new Vector3(.8f,.9f,.8f) },
                // not buildable
                new TurretDef { id="lanetower", name="Lane Tower", kind=BuildKind.LaneTower, buildable=false, cost=250, hp=2200, damage=40, range=13, fireInterval=0.75f, pierce=0.3f, color=C(.3f,.35f,.45f), size=new Vector3(2.2f,5f,2.2f) },
                new TurretDef { id="core", name="Enclave Core", kind=BuildKind.Core, buildable=false, cost=0, hp=4000, damage=80, range=13, fireInterval=0.4f, color=C(.6f,.7f,.85f), size=new Vector3(6f,3f,6f) },
                new TurretDef { id="fieldturret", name="Field Turret", buildable=false, cost=0, hp=200, damage=10, range=10, fireInterval=0.2f, color=C(.7f,.55f,.2f), size=new Vector3(1f,1f,1f) },
            };

            enemies = new List<EnemyDef>
            {
                // Each demon type gets its own clear hue so threats read at a glance in a swarm.
                new EnemyDef { id="damned", name="Damned Soul", hp=22, speed=3.3f, damage=4, attackInterval=.9f, range=.9f, aggro=4, xp=1.5f, gold=.4f, scrap=.4f, color=C(.98f,.66f,.55f), size=new Vector3(.55f,.95f,.55f) },
                new EnemyDef { id="possessed", name="Possessed", hp=90, speed=2.4f, damage=12, attackInterval=1.1f, range=1f, aggro=6, xp=6, gold=2, scrap=2, color=C(.52f,.8f,.38f), size=new Vector3(.8f,1.6f,.8f) },
                new EnemyDef { id="imp", name="Imp", hp=45, speed=3.6f, damage=9, attackInterval=1.4f, range=8, aggro=10, ranged=true, xp=8, gold=3, scrap=2, color=C(.98f,.2f,.14f), size=new Vector3(.7f,1f,.7f) },
                new EnemyDef { id="hound", name="Hellhound", hp=70, speed=7.5f, damage=14, attackInterval=.8f, range=1, aggro=3, runner=true, xp=10, gold=4, scrap=3, color=C(1f,.5f,.08f), size=new Vector3(.6f,.7f,1.5f) },
                new EnemyDef { id="brute", name="Brute", hp=700, speed=1.9f, damage=45, attackInterval=1.6f, range=1.4f, aggro=7, armor=.5f, xp=40, gold=15, scrap=10, color=C(.58f,.32f,.78f), size=new Vector3(1.8f,2.6f,1.8f) },
                new EnemyDef { id="siege", name="Siegebreaker", hp=1100, speed=1.6f, damage=60, attackInterval=2.2f, range=1.8f, aggro=14, siege=true, armor=.3f, xp=60, gold=20, scrap=15, color=C(.45f,.55f,.7f), size=new Vector3(2.4f,2.2f,2.8f) },
                new EnemyDef { id="knight", name="Hell Knight", hp=2600, speed=2.2f, damage=70, attackInterval=1.3f, range=1.6f, aggro=9, armor=.35f, elite=true, xp=200, gold=60, scrap=40, embers=1, color=C(.2f,.16f,.22f), size=new Vector3(1.3f,3.4f,1.3f) },
                new EnemyDef { id="butcher", name="The Butcher", hp=18000, speed=2.0f, damage=90, attackInterval=1.6f, range=2.2f, aggro=10, armor=.3f, boss=true, xp=1500, gold=400, scrap=300, embers=10, color=C(.9f,.55f,.48f), size=new Vector3(3.4f,5f,3f) },
            };

            // Mission 1-B: The Butcher. Shorter; the boss arrives in the last wave with an escort.
            bossWaves = new List<WaveDef>();
            int[][] bw =
            {
                //     damned possessed imp hound brute siege knight butcher
                new[] { 60,    20,     10,  0,    0,    0,    0,     0 },
                new[] { 85,    25,     13,  8,    1,    0,    0,     0 },
                new[] { 110,   30,     15, 10,    3,    1,    1,     0 },
                new[] { 130,   34,     17, 14,    5,    3,    2,     0 },
                new[] { 165,   38,     18, 14,    5,    3,    2,     1 },
            };
            string[] ids = { "damned", "possessed", "imp", "hound", "brute", "siege", "knight", "butcher" };
            for (int n = 0; n < bw.Length; n++)
            {
                var w = new WaveDef { spawnInterval = Mathf.Lerp(0.13f, 0.08f, n / 4f), hellstorm = n == bw.Length - 1 };
                for (int k = 0; k < ids.Length; k++) if (bw[n][k] > 0) w.groups.Add(new SpawnGroup { enemyId = ids[k], count = bw[n][k] });
                bossWaves.Add(w);
            }

            waves = new List<WaveDef>();
            for (int n = 1; n <= 10; n++)
            {
                // Swarm-sized: ~75 demons in wave 1 up to ~570 in the Hellstorm, mostly cheap Damned Souls (AoE towers shine),
                // with heavies ramping up from wave 4 so the late waves break through somewhere.
                var w = new WaveDef { spawnInterval = Mathf.Lerp(0.14f, 0.06f, (n - 1) / 9f), hellstorm = n == 10 };
                float m = n == 10 ? 1.5f : 1f;
                void Add(string id, int count) { count = Mathf.RoundToInt(count * m); if (count > 0) w.groups.Add(new SpawnGroup { enemyId = id, count = count }); }
                Add("damned", 36 + 20 * n);
                Add("possessed", 8 + 5 * n);
                Add("imp", 4 + 3 * n);
                Add("hound", n >= 3 ? 4 * (n - 2) : 0);
                Add("brute", n >= 4 ? Mathf.CeilToInt(1.5f * (n - 3)) : 0);
                Add("siege", n >= 6 ? Mathf.CeilToInt(1.5f * (n - 5)) : 0);
                // Hell Knights (and their aura) are what break a defense, so they set the late-game pace.
                int[] knights = { 0, 0, 0, 1, 1, 1, 2, 2, 3, 5 };
                if (knights[n - 1] > 0) w.groups.Add(new SpawnGroup { enemyId = "knight", count = knights[n - 1] });
                waves.Add(w);
            }

            items = new List<ItemDef>
            {
                new ItemDef { id="boots", name="Combat Boots", cost=300, move=1.5f, desc="+1.5 move speed" },
                new ItemDef { id="hollow", name="Hollow Points", cost=450, ad=15, desc="+15 attack damage" },
                new ItemDef { id="kevlar", name="Kevlar", cost=400, armor=.12f, desc="+12% armor" },
                new ItemDef { id="medkit", name="Field Medkit", cost=350, regen=6, desc="+6 HP/s regen" },
                new ItemDef { id="rosary", name="Rosary", cost=500, abilityPower=.25f, desc="+25% ability damage" },
                new ItemDef { id="mag", name="Extended Mag", cost=550, attackSpeed=.25f, desc="+25% attack speed" },
                new ItemDef { id="scope", name="Scope", cost=650, range=2, ad=10, desc="+2 range, +10 AD" },
                new ItemDef { id="stims", name="Combat Stims", cost=750, attackSpeed=.15f, move=1, desc="+15% atk speed, +1 move" },
                new ItemDef { id="jerry", name="Jerry Can Armor", cost=800, hp=350, desc="+350 max HP" },
                new ItemDef { id="belt", name="Grenadier's Belt", cost=900, haste=25, abilityPower=.2f, desc="-20% cooldowns, +20% ability dmg" },
                new ItemDef { id="saint", name="Saint's Bullet", cost=1400, ad=35, pierce=.4f, desc="+35 AD, ignore 40% armor" },
            };

            lanes = new List<LaneDef>
            {
                new LaneDef { points = new[] { new Vector3(58,0,26), new Vector3(40,0,26), new Vector3(24,0,14), new Vector3(6,0,20), new Vector3(-14,0,22), new Vector3(-32,0,10), new Vector3(-50,0,2) } },
                new LaneDef { points = new[] { new Vector3(58,0,-26), new Vector3(40,0,-26), new Vector3(24,0,-14), new Vector3(6,0,-20), new Vector3(-14,0,-22), new Vector3(-32,0,-10), new Vector3(-50,0,-2) } },
            };
        }
    }
}
