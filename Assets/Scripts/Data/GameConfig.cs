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
        public bool lanePad;          // true = goes on the road (walls/traps), false = on a ledge beside it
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
        public bool runner;          // hellhound: ignores most things, sprints for the house
        public bool siege;           // goes for buildings, triple damage to them
        public bool elite;           // hell knight: buffs nearby demons
        public bool boss;            // health bar, CC-resistant
        public bool ignoreTurrets;   // swarm fodder: streams past the turrets toward the house
        public float xp = 5, scrap = 2;
        public int embers;
        public Color color = Color.red;
        public Vector3 size = Vector3.one;
    }

    [Serializable]
    public class HeroDef
    {
        public string name = "Gunny";
        public float baseHp = 650, hpPerLevel = 55;
        public float baseAd = 24, adPerLevel = 3.2f;
        public float moveSpeed = 7f, armor = 0.15f, regen = 4f;
        [Tooltip("XP for level 2; each later level needs xpGrowth more.")] public float xpBase = 35, xpGrowth = 28;
        public float respawnBase = 6, respawnPerLevel = 0.3f;
        public float passiveRadius = 12f, passiveFireRate = 0.15f;
    }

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

    /// <summary>A level on the hill: hold off nonstop waves until the boss climbs the road, then kill it.</summary>
    [Serializable]
    public class MissionDef
    {
        public string name = "1-1  THE HILL";
        public string bossId = "butcher";
        [Tooltip("Seconds of waves before the boss comes out of the portal.")] public float cocoonTime = 200;
        [Tooltip("Scales every wave's size.")] public float countMult = 1f;
        public float hpPerWave = 0.06f, dmgPerWave = 0.03f;
        public float bossHpMult = 1f;
        [TextArea] public string brief = "";
    }

    [CreateAssetMenu(menuName = "TDFH/Game Config")]
    public class GameConfig : ScriptableObject
    {
        [Tooltip("Bumped when a code update replaces content in this asset (see MergeDefaults).")]
        public int dataVersion;
        public const int CurrentDataVersion = 6;

        [Header("Match")]
        public int startScrap = 300;
        [Tooltip("The house on the hilltop.")] public float coreHp = 2500;
        public float prepTime = 12;
        [Tooltip("A new wave pours out of the portal this often, whether or not the last one is dead.")] public float waveInterval = 20;
        [Tooltip("Multiplies the Scrap every demon drops.")] public float killScrapMult = 1.9f;
        public float sellRefund = 0.7f;
        [Tooltip("Scrap per HP to repair a building.")] public float repairPerHp = 0.12f;
        [Tooltip("Rerolls per run in the level-up card pick (more from the Chapel upgrade).")] public int cardRerolls = 1;
        [Tooltip("Every demon's speed is multiplied by this.")] public float enemySpeedMult = 1.35f;

        [Header("Data")]
        public HeroDef hero = new HeroDef();
        public HeroDef vex = new HeroDef { name = "Vex", baseHp = 560, hpPerLevel = 48, baseAd = 31, adPerLevel = 4.2f, moveSpeed = 8f, armor = 0.08f, regen = 3.5f };
        public List<TurretDef> buildings = new List<TurretDef>();
        public List<EnemyDef> enemies = new List<EnemyDef>();
        public List<MissionDef> missions = new List<MissionDef>();
        [Tooltip("Nonstop waves: what each wave brings (shared by all levels, scaled by the level's countMult).")] public List<WaveGenEntry> waveGen = new List<WaveGenEntry>();

        public TurretDef Building(string id) => buildings.Find(b => b.id == id);
        public EnemyDef Enemy(string id) => enemies.Find(e => e.id == id);

        public static GameConfig Load()
        {
            var c = Resources.Load<GameConfig>("GameConfig");
            if (c == null || c.buildings.Count == 0) { c = CreateInstance<GameConfig>(); c.FillDefaults(); }
            else c.MergeDefaults();
            return c;
        }

        /// <summary>
        /// Brings an older asset up to date. Version 6 (the hill) replaced the whole game, so an older asset is overwritten
        /// with the code defaults; after that, only buildings or enemies added in code are merged in, never overwriting tuning.
        /// </summary>
        public bool MergeDefaults()
        {
            var d = CreateInstance<GameConfig>();
            d.FillDefaults();
            bool changed = false;
            if (dataVersion < 6)
            {
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(d), this);
                changed = true;
            }
            foreach (var b in d.buildings) if (Building(b.id) == null) { buildings.Add(b); changed = true; }
            foreach (var e in d.enemies) if (Enemy(e.id) == null) { enemies.Add(e); changed = true; }
            if (missions.Count == 0) { missions = d.missions; changed = true; }
            if (waveGen.Count == 0) { waveGen = d.waveGen; changed = true; }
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
                // Turrets go on the green ledges beside the road; walls and traps on the orange road pads.
                new TurretDef { id="mg", name="MG Nest", desc="Fast, steady fire. Covers its own road and the turn above.", cost=100, hp=300, damage=9, range=11, fireInterval=0.18f, color=C(.55f,.5f,.35f), size=new Vector3(1.6f,1.2f,1.6f) },
                new TurretDef { id="flamer", name="Flamethrower", desc="Short range cone that melts the swarm on its road.", cost=150, hp=350, damage=7, range=7f, fireInterval=0.12f, shot=ShotKind.Flame, color=C(.6f,.25f,.1f), size=new Vector3(1.4f,1.4f,1.4f) },
                new TurretDef { id="sniper", name="Sniper Perch", desc="Long range, armor-piercing. Kills Brutes and Knights.", cost=175, hp=250, damage=75, range=20, fireInterval=1.6f, pierce=0.75f, color=C(.35f,.42f,.3f), size=new Vector3(1.2f,3.2f,1.2f) },
                new TurretDef { id="mortar", name="Mortar", desc="Big area damage. Can't hit close.", cost=225, hp=300, damage=55, range=18, minRange=5, fireInterval=2.4f, shot=ShotKind.Lob, aoe=3.2f, color=C(.4f,.4f,.45f), size=new Vector3(1.8f,1f,1.8f) },
                new TurretDef { id="radio", name="Radio Tower", desc="Nearby turrets fire 20% faster.", kind=BuildKind.Support, cost=200, hp=250, range=9, color=C(.5f,.5f,.55f), size=new Vector3(.6f,5f,.6f) },
                new TurretDef { id="sandbags", name="Sandbag Line", desc="Blocks the road. Cheap.", kind=BuildKind.Wall, lanePad=true, cost=50, hp=700, color=C(.5f,.45f,.3f), size=new Vector3(5.2f,1.2f,1.4f) },
                new TurretDef { id="barricade", name="Car Barricade", desc="Blocks the road. Tough.", kind=BuildKind.Wall, lanePad=true, cost=120, hp=1600, color=C(.35f,.15f,.12f), size=new Vector3(5.4f,1.6f,2.4f) },
                new TurretDef { id="spikes", name="Spike Strip", desc="Damages and slows demons on top.", kind=BuildKind.Trap, lanePad=true, cost=75, damage=14, range=2.8f, fireInterval=0.5f, slow=0.35f, color=C(.3f,.3f,.3f), size=new Vector3(4.8f,.12f,2.4f) },
                new TurretDef { id="propane", name="Propane Mine", desc="One big explosion.", kind=BuildKind.Trap, lanePad=true, oneShot=true, cost=60, damage=240, range=1.8f, aoe=4.5f, fireInterval=0.1f, color=C(.8f,.15f,.1f), size=new Vector3(.8f,.9f,.8f) },
                // not buildable
                new TurretDef { id="core", name="The House", kind=BuildKind.Core, buildable=false, cost=0, hp=2500, damage=30, range=16, fireInterval=0.4f, color=C(.6f,.7f,.85f), size=new Vector3(6f,3f,6f) },
                new TurretDef { id="fieldturret", name="Field Turret", buildable=false, cost=0, hp=200, damage=10, range=12, fireInterval=0.2f, color=C(.7f,.55f,.2f), size=new Vector3(1f,1f,1f) },
            };

            enemies = new List<EnemyDef>
            {
                // Each demon type gets its own clear hue so threats read at a glance in a swarm.
                new EnemyDef { id="damned", name="Damned Soul", hp=22, speed=3.3f, damage=5, attackInterval=.9f, range=.9f, aggro=4, ignoreTurrets=true, xp=1.5f, scrap=.4f, color=C(.98f,.66f,.55f), size=new Vector3(.55f,.95f,.55f) },
                new EnemyDef { id="possessed", name="Possessed", hp=90, speed=2.4f, damage=12, attackInterval=1.1f, range=1f, aggro=6, xp=6, scrap=2, color=C(.52f,.8f,.38f), size=new Vector3(.8f,1.6f,.8f) },
                new EnemyDef { id="imp", name="Imp", hp=45, speed=3.6f, damage=9, attackInterval=1.4f, range=8, aggro=10, ranged=true, xp=8, scrap=2, color=C(.98f,.2f,.14f), size=new Vector3(.7f,1f,.7f) },
                new EnemyDef { id="hound", name="Hellhound", hp=70, speed=7f, damage=14, attackInterval=.8f, range=1, aggro=3, runner=true, xp=10, scrap=3, color=C(1f,.5f,.08f), size=new Vector3(.6f,.7f,1.5f) },
                new EnemyDef { id="brute", name="Brute", hp=700, speed=1.9f, damage=45, attackInterval=1.6f, range=1.4f, aggro=7, armor=.5f, xp=40, scrap=10, color=C(.58f,.32f,.78f), size=new Vector3(1.8f,2.6f,1.8f) },
                new EnemyDef { id="siege", name="Siegebreaker", hp=1100, speed=1.6f, damage=60, attackInterval=2.2f, range=1.8f, aggro=10, siege=true, armor=.3f, xp=60, scrap=15, color=C(.45f,.55f,.7f), size=new Vector3(2.4f,2.2f,2.8f) },
                new EnemyDef { id="knight", name="Hell Knight", hp=2600, speed=2.2f, damage=70, attackInterval=1.3f, range=1.6f, aggro=9, armor=.35f, elite=true, xp=200, scrap=40, embers=1, color=C(.2f,.16f,.22f), size=new Vector3(1.3f,3.4f,1.3f) },
                new EnemyDef { id="butcher", name="The Butcher", hp=15000, speed=2.6f, damage=90, attackInterval=1.6f, range=2.2f, aggro=10, armor=.3f, boss=true, xp=1500, scrap=300, embers=10, color=C(.9f,.55f,.48f), size=new Vector3(3.4f,5f,3f) },
            };

            missions = new List<MissionDef>
            {
                new MissionDef { name="1-1  THE HILL", bossId="butcher", cocoonTime=200, countMult=1f, hpPerWave=0.065f, bossHpMult=1f,
                    brief="The last house on the hill. Demons pour out of a hell portal at the foot of the road and climb to the top. Hold them off until the Butcher comes up the road, then put him down." },
                new MissionDef { name="1-2  NIGHT OF THE BUTCHER", bossId="butcher", cocoonTime=180, countMult=1.15f, hpPerWave=0.08f, bossHpMult=1.2f,
                    brief="He came back. Bigger, hungrier, and the horde is thicker than ever. Less time to get strong." },
            };

            // Nonstop waves, one every waveInterval seconds: ~26 demons in wave 1, ~110 by wave 10 (the boss arrives around then).
            waveGen = new List<WaveGenEntry>
            {
                new WaveGenEntry { enemyId="damned",    fromWave=1, baseCount=24, perWave=4.2f, maxCount=95 },
                new WaveGenEntry { enemyId="possessed", fromWave=1, baseCount=4.5f, perWave=1.3f, maxCount=33 },
                new WaveGenEntry { enemyId="imp",       fromWave=2, baseCount=2.5f, perWave=0.9f, maxCount=18 },
                new WaveGenEntry { enemyId="hound",     fromWave=4, baseCount=3.5f, perWave=0.85f, maxCount=16 },
                new WaveGenEntry { enemyId="brute",     fromWave=5, baseCount=1,  perWave=0.38f, maxCount=7 },
                new WaveGenEntry { enemyId="siege",     fromWave=7, baseCount=1,  perWave=0.27f, maxCount=4 },
                new WaveGenEntry { enemyId="knight",    fromWave=8, baseCount=0.7f, perWave=0.17f, maxCount=3 },
            };
        }
    }
}
