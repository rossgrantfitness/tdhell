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
        public bool champion; // named demon lane champion: respawns, has a special ability
        public string ability = "";          // champion ability: slam | fireball | summon
        public float abilityCd = 8, abilityDmg = 100, abilityRadius = 4;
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
        public float baseHp = 620, hpPerLevel = 92;
        public float baseAd = 22, adPerLevel = 4.2f;
        public float moveSpeed = 7.5f, armor = 0.15f, regen = 4f;
        [Tooltip("XP for level 2; each later level needs xpGrowth more.")] public float xpBase = 200, xpGrowth = 100;
        public float respawnBase = 8, respawnPerLevel = 1.1f;
        public float passiveRadius = 10f, passiveFireRate = 0.15f;
    }

    [Serializable]
    public class LaneDef { public string name; public Vector3[] points; }

    /// <summary>One line of the nonstop wave generator: wave n brings round(base + perWave * (n - fromWave)) of this demon, up to max.</summary>
    [Serializable]
    public class WaveGenEntry
    {
        public string enemyId;
        public int fromWave = 1;
        public float baseCount, perWave;
        public int maxCount = 999;
        public int CountFor(int wave) => wave < fromWave ? 0 : Mathf.Min(maxCount, Mathf.RoundToInt(baseCount + perWave * (wave - fromWave)));
    }

    /// <summary>A level: a boss cocoons at the hell gate, hatches, and marches down a lane. Killing it wins the level.</summary>
    [Serializable]
    public class MissionDef
    {
        public string name = "1-1  ASHFORD CROSSROADS";
        public string bossId = "butcher";
        [Tooltip("Seconds of nonstop waves before the boss hatches.")] public float cocoonTime = 150;
        [Tooltip("Scales every wave's size.")] public float countMult = 1f;
        public float hpPerWave = 0.025f, dmgPerWave = 0.02f;
        public float bossHpMult = 1f;
        [TextArea] public string brief = "";
    }

    /// <summary>An allied AI lane champion (the Enclave's other heroes).</summary>
    [Serializable]
    public class ChampionDef
    {
        public string id = "bigdee", name = "Big Dee", title = "Bruiser";
        public float hp = 1100, hpPerLevel = 110, damage = 30, dmgPerLevel = 5, range = 2f, attackInterval = 1f, speed = 4.2f, armor = 0.25f;
        public string ability = "slam";
        public float abilityCd = 9, abilityDmg = 120, abilityRadius = 4.5f;
        public float respawnBase = 14, respawnPerLevel = 1.5f;
        public Color color = Color.blue;
    }

    [CreateAssetMenu(menuName = "TDFH/Game Config")]
    public class GameConfig : ScriptableObject
    {
        [Tooltip("Bumped when a code update replaces content in this asset (see MergeDefaults).")]
        public int dataVersion;
        public const int CurrentDataVersion = 5;

        [Header("Match")]
        public int startScrap = 400;
        public float coreHp = 6000;
        public float prepTime = 25;
        public float breakTime = 18; // unused since v5 (waves no longer wait for each other)
        [Tooltip("A new wave pours out of the gate this often, whether or not the last one is dead.")] public float waveInterval = 26;
        public float squadInterval = 30;
        public float passiveGoldPerSec = 3;
        public float passiveXpPerSec = 2;
        [Tooltip("Kills within this distance of the hero give full XP; others give xpFarMult.")] public float xpShareRadius = 22, xpFarMult = 0.2f;
        [Tooltip("Multiplies the Scrap every demon drops.")] public float killScrapMult = 0.75f;
        public float sellRefund = 0.7f;
        public float waveClearScrapBase = 100, waveClearScrapPerWave = 20; // unused since v5
        public float waveClearXpPerWave = 90;                              // unused since v5
        [Tooltip("Scrap per HP to repair a lane tower; rebuilding a destroyed one costs laneTowerRebuild.")] public float laneTowerRepairPerHp = 0.1f;
        public int laneTowerRebuild = 500;
        [Tooltip("Seconds a demon lane champion stays dead.")] public float demonChampionRespawn = 35;
        [Tooltip("Inside this radius of the hell gate the air itself burns the hero (% max HP per second).")] public float gateBurnRadius = 24, gateBurnPerSec = 0.03f;
        public float mapHalf = 56;
        public Vector3 corePos = new Vector3(47, 0, -47);
        public Vector3 gatePos = new Vector3(-50, 0, 50);

        [Header("Data")]
        public HeroDef hero = new HeroDef();
        public HeroDef vex = new HeroDef { name = "Vex", baseHp = 520, hpPerLevel = 78, baseAd = 25, adPerLevel = 4.6f, moveSpeed = 8.6f, armor = 0.08f, regen = 3.5f };
        public List<TurretDef> buildings = new List<TurretDef>();
        public List<EnemyDef> enemies = new List<EnemyDef>();
        public List<MissionDef> missions = new List<MissionDef>();
        [Tooltip("Nonstop waves: what each wave brings (shared by all levels, scaled by the level's countMult).")] public List<WaveGenEntry> waveGen = new List<WaveGenEntry>();
        [Tooltip("Allied champions, one per lane (L, mid, 7).")] public List<ChampionDef> champions = new List<ChampionDef>();
        [Tooltip("Demon champion enemy ids, one per lane (L, mid, 7).")] public List<string> demonChampions = new List<string>();
        [Tooltip("Pre-v5 fixed waves, kept for old assets.")] public List<WaveDef> waves = new List<WaveDef>();
        [Tooltip("Pre-v5 fixed waves, kept for old assets.")] public List<WaveDef> bossWaves = new List<WaveDef>();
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
            if (dataVersion < 5)
            {
                // Redesign: square map with three lanes, nonstop waves, boss-cocoon levels, lane champions, LoL-style 1-18 leveling.
                lanes = d.lanes; missions = d.missions; waveGen = d.waveGen; champions = d.champions; demonChampions = d.demonChampions;
                coreHp = d.coreHp; prepTime = d.prepTime; corePos = d.corePos; gatePos = d.gatePos; mapHalf = d.mapHalf;
                waveInterval = d.waveInterval; passiveGoldPerSec = d.passiveGoldPerSec; passiveXpPerSec = d.passiveXpPerSec;
                xpShareRadius = d.xpShareRadius; xpFarMult = d.xpFarMult; laneTowerRepairPerHp = d.laneTowerRepairPerHp; laneTowerRebuild = d.laneTowerRebuild;
                demonChampionRespawn = d.demonChampionRespawn; gateBurnRadius = d.gateBurnRadius; gateBurnPerSec = d.gateBurnPerSec;
                hero = d.hero; vex = d.vex;
                foreach (var id in new[] { "lanetower", "core" }) { int i = buildings.FindIndex(b => b.id == id); if (i >= 0) buildings[i] = d.Building(id); }
                { int i = enemies.FindIndex(e => e.id == "butcher"); if (i >= 0) enemies[i] = d.Enemy("butcher"); }
                changed = true;
            }
            if (missions.Count == 0) { missions = d.missions; changed = true; }
            if (waveGen.Count == 0) { waveGen = d.waveGen; changed = true; }
            if (champions.Count == 0) { champions = d.champions; changed = true; }
            if (demonChampions.Count == 0) { demonChampions = d.demonChampions; changed = true; }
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
                // Checkpoint towers: three per lane. Upgrade (U, 3 times), repair (H) and rebuild them with Scrap.
                new TurretDef { id="lanetower", name="Checkpoint Tower", desc="Heavy piercing gun. Upgrade, repair, rebuild.", kind=BuildKind.LaneTower, buildable=false, cost=250, hp=4000, damage=60, range=14, fireInterval=0.55f, pierce=0.4f, upgradeMult=1.35f, color=C(.3f,.35f,.45f), size=new Vector3(2.4f,5.5f,2.4f) },
                new TurretDef { id="core", name="Enclave Core", kind=BuildKind.Core, buildable=false, cost=0, hp=6000, damage=100, range=14, fireInterval=0.35f, color=C(.6f,.7f,.85f), size=new Vector3(6f,3f,6f) },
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
                new EnemyDef { id="butcher", name="The Butcher", hp=16000, speed=1.7f, damage=90, attackInterval=1.6f, range=2.2f, aggro=10, armor=.3f, boss=true, xp=1500, gold=400, scrap=300, embers=10, color=C(.9f,.55f,.48f), size=new Vector3(3.4f,5f,3f) },
                // Demon lane champions: one per lane, they respawn at the gate and lead the push.
                new EnemyDef { id="gorehorn", name="Gorehorn", hp=2400, speed=2.6f, damage=55, attackInterval=1.2f, range=1.8f, aggro=10, armor=.3f, champion=true, ability="slam", abilityCd=7, abilityDmg=140, abilityRadius=4.5f, xp=260, gold=120, scrap=60, embers=1, color=C(.75f,.18f,.12f), size=new Vector3(1.6f,3.2f,1.6f) },
                new EnemyDef { id="cinderwitch", name="The Cinder Witch", hp=1600, speed=2.4f, damage=38, attackInterval=1.3f, range=9, aggro=13, ranged=true, armor=.15f, champion=true, ability="fireball", abilityCd=6, abilityDmg=120, abilityRadius=3.5f, xp=260, gold=120, scrap=60, embers=1, color=C(1f,.45f,.1f), size=new Vector3(1.1f,2.8f,1.1f) },
                new EnemyDef { id="bloatlord", name="The Bloat Lord", hp=3200, speed=2.0f, damage=45, attackInterval=1.5f, range=1.8f, aggro=9, armor=.2f, champion=true, ability="summon", abilityCd=10, abilityDmg=0, abilityRadius=3, xp=260, gold=120, scrap=60, embers=1, color=C(.5f,.62f,.3f), size=new Vector3(2.2f,2.6f,2.2f) },
            };

            // Levels: every one ends with a boss. It cocoons at the gate, hatches, and marches down a lane.
            missions = new List<MissionDef>
            {
                new MissionDef { name="1-1  ASHFORD CROSSROADS", bossId="butcher", cocoonTime=210, countMult=1f, bossHpMult=1f,
                    brief="The thing with the meat hook is growing inside a cocoon at the hell gate. When it hatches it will walk one of the three roads to the Enclave." },
                new MissionDef { name="1-2  THE MEAT MARKET", bossId="butcher", cocoonTime=180, countMult=1.2f, hpPerWave=0.03f, bossHpMult=1.3f,
                    brief="He came back. Bigger, hungrier, and the horde is thicker than ever. Less time to get strong." },
            };

            // Nonstop waves (every waveInterval seconds, split across the three lanes). Wave 1 is ~40 demons;
            // by wave 10 (about 4.5 minutes in) it's ~105 every 26 seconds, by wave 20 ~170, by wave 27 ~220.
            waveGen = new List<WaveGenEntry>
            {
                new WaveGenEntry { enemyId="damned",    fromWave=1,  baseCount=30, perWave=3.5f, maxCount=140 },
                new WaveGenEntry { enemyId="possessed", fromWave=1,  baseCount=6,  perWave=1.3f, maxCount=45 },
                new WaveGenEntry { enemyId="imp",       fromWave=2,  baseCount=3,  perWave=0.8f, maxCount=28 },
                new WaveGenEntry { enemyId="hound",     fromWave=5,  baseCount=3,  perWave=0.6f, maxCount=20 },
                new WaveGenEntry { enemyId="brute",     fromWave=7,  baseCount=1,  perWave=0.25f, maxCount=8 },
                new WaveGenEntry { enemyId="siege",     fromWave=10, baseCount=1,  perWave=0.2f, maxCount=6 },
                new WaveGenEntry { enemyId="knight",    fromWave=9,  baseCount=0.6f, perWave=0.1f, maxCount=4 },
            };

            // Allied champions hold the lanes (L, mid, 7); demon champions push them.
            champions = new List<ChampionDef>
            {
                new ChampionDef { id="father", name="Father Ash", title="Exorcist", hp=850, hpPerLevel=85, damage=17, dmgPerLevel=2.6f, range=8, attackInterval=1.1f, speed=4f, armor=.15f, ability="smite", abilityCd=8, abilityDmg=90, abilityRadius=4.5f, color=C(.85f,.85f,.8f) },
                new ChampionDef { id="bigdee", name="Big Dee", title="Bruiser", hp=1300, hpPerLevel=125, damage=23, dmgPerLevel=3.4f, range=2f, attackInterval=1f, speed=4.2f, armor=.3f, ability="slam", abilityCd=8, abilityDmg=95, abilityRadius=4.5f, color=C(.3f,.45f,.85f) },
                new ChampionDef { id="unitzero", name="Unit Zero", title="Railgunner", hp=800, hpPerLevel=80, damage=26, dmgPerLevel=3.8f, range=13, attackInterval=1.4f, speed=4f, armor=.2f, ability="rail", abilityCd=7, abilityDmg=130, abilityRadius=1.2f, color=C(.5f,.8f,.75f) },
            };
            demonChampions = new List<string> { "gorehorn", "bloatlord", "cinderwitch" };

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
                new ItemDef { id="slug", name="Hellforged Slug", cost=2200, ad=60, attackSpeed=.2f, desc="+60 AD, +20% atk speed. Boss killer." },
                new ItemDef { id="censer", name="Exorcist's Censer", cost=2000, abilityPower=.5f, haste=25, hp=250, desc="+50% ability dmg, -20% cooldowns, +250 HP" },
            };

            // Square map seen from above: the hell gate is the top-left corner, the Enclave Core the bottom-right.
            // The L lane runs down the left edge and along the bottom; the 7 lane along the top and down the right edge;
            // the mid lane cuts the diagonal.
            lanes = new List<LaneDef>
            {
                new LaneDef { name="L LANE", points = new[] { new Vector3(-47,0,41), new Vector3(-48,0,12), new Vector3(-47,0,-18), new Vector3(-46,0,-46), new Vector3(-18,0,-47), new Vector3(12,0,-48), new Vector3(41,0,-47) } },
                new LaneDef { name="MID LANE", points = new[] { new Vector3(-42,0,42), new Vector3(-26,0,24), new Vector3(-8,0,8), new Vector3(8,0,-8), new Vector3(24,0,-26), new Vector3(41,0,-41) } },
                new LaneDef { name="7 LANE", points = new[] { new Vector3(-41,0,47), new Vector3(-12,0,48), new Vector3(18,0,47), new Vector3(46,0,46), new Vector3(47,0,18), new Vector3(48,0,-12), new Vector3(47,0,-41) } },
            };
        }
    }
}
