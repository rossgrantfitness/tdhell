using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    public class Pad
    {
        public Vector3 pos;
        public bool lanePad;          // on the road (walls and traps) rather than a ledge beside it (turrets)
        public float phi;             // how far up the spiral (0 at the foot of the road)
        public Building building;
        public Renderer visual;
        public bool Empty => building == null || !building.Alive;
    }

    public class Building : Unit
    {
        public TurretDef def;
        public int tier;
        public int spent;
        public Pad pad;
        public bool isCore, temporary;
        public float lifetime;
        public float damageMult = 1f;

        float cd, retarget;
        Enemy target;
        Transform head;
        readonly List<Enemy> hits = new List<Enemy>();

        public bool Blocks => def.kind == BuildKind.Wall;
        public bool Targetable => def.kind != BuildKind.Trap;
        public bool Shoots => def.kind == BuildKind.Turret || def.kind == BuildKind.LaneTower || def.kind == BuildKind.Core;
        float CardMult => isCore ? 1f + GameManager.I.houseGunBonus : 1f;
        public float Damage => def.damage * Mathf.Pow(def.upgradeMult, tier) * damageMult * GameManager.I.TurretDmgMult * CardMult;
        public float Range => def.range * (1f + 0.1f * tier);
        public int UpgradeCost => Mathf.RoundToInt(Mathf.Max(def.cost, 80) * 0.8f * (tier + 1));
        public int MaxTier => 2;
        public bool CanUpgrade => def.kind != BuildKind.Core && !temporary && tier < MaxTier;
        public int RepairCost => Mathf.CeilToInt((maxHp - hp) * GameManager.I.Cfg.repairPerHp);
        public bool CanRepair => !isCore && !temporary && hp < maxHp - 1f;

        public static Building Create(TurretDef def, Vector3 pos, Pad pad, Transform parent)
        {
            var go = new GameObject(def.name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var b = go.AddComponent<Building>();
            b.def = def;
            b.team = Team.Player;
            b.pad = pad;
            b.isCore = def.kind == BuildKind.Core;
            b.spent = def.cost;
            b.maxHp = b.hp = def.hp > 0 ? def.hp : 100;
            if (b.isCore) b.maxHp = b.hp = GameManager.I.CoreHp;
            b.radius = b.Blocks ? 3.0f : Mathf.Max(def.size.x, def.size.z) * 0.5f;
            b.barHeight = def.size.y + 1f;
            b.armor = def.kind == BuildKind.Wall ? 0.2f : 0f;
            b.cd = Random.value * def.fireInterval;
            if (pad != null)
            {
                pad.building = b;
                // Walls and traps lie across the road; turrets start out facing down the hill.
                go.transform.rotation = Quaternion.LookRotation(pad.lanePad ? GameManager.I.RoadDirAt(pos) : -GameManager.I.RoadDirAt(pos));
            }
            b.BuildVisual();
            if (b.Blocks) GameManager.I.Walls.Add(b);
            b.RegisterPlayer();
            GameManager.I.Buildings.Add(b);
            return b;
        }

        void BuildVisual()
        {
            foreach (Transform c in transform) Destroy(c.gameObject);
            var s = def.size * (1f + 0.08f * tier);
            var c0 = def.color;
            var dark = c0 * 0.6f; dark.a = 1;
            switch (def.kind)
            {
                case BuildKind.Core:
                {
                    // The last house on the hill: white walls, a red roof, warm windows, and a gun on the roof.
                    var wall = new Color(.93f, .9f, .82f);
                    var roof = new Color(.82f, .22f, .16f);
                    var trim = new Color(.4f, .27f, .2f);
                    var window = new Color(1f, .82f, .4f);
                    Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, 0.25f, 0), new Vector3(6.4f, 0.5f, 5.4f), new Color(.5f, .48f, .45f));
                    Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, 2.0f, 0), new Vector3(5.6f, 3f, 4.6f), wall);
                    var r1 = Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, 4.15f, -1.2f), new Vector3(6.2f, 0.35f, 3.2f), roof);
                    r1.transform.localRotation = Quaternion.Euler(-35f, 0, 0);
                    var r2 = Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, 4.15f, 1.2f), new Vector3(6.2f, 0.35f, 3.2f), roof);
                    r2.transform.localRotation = Quaternion.Euler(35f, 0, 0);
                    Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, 4.0f, 0), new Vector3(5.5f, 1.6f, 1.2f), wall); // gable fill
                    Prim.Make(PrimitiveType.Cube, transform, new Vector3(1.8f, 5.2f, 0.9f), new Vector3(0.7f, 1.6f, 0.7f), new Color(.55f, .3f, .25f)); // chimney
                    Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, 1.3f, -2.33f), new Vector3(1.1f, 2f, 0.08f), trim); // door
                    foreach (float x in new[] { -1.8f, 1.8f })
                    {
                        Prim.Make(PrimitiveType.Cube, transform, new Vector3(x, 2.3f, -2.33f), new Vector3(1f, 0.9f, 0.06f), window, true, false);
                        Prim.Make(PrimitiveType.Cube, transform, new Vector3(x, 2.3f, 2.33f), new Vector3(1f, 0.9f, 0.06f), window, true, false);
                    }
                    Prim.Make(PrimitiveType.Cube, transform, new Vector3(-2.83f, 2.3f, 0), new Vector3(0.06f, 0.9f, 1f), window, true, false);
                    Prim.Make(PrimitiveType.Cube, transform, new Vector3(2.83f, 2.3f, 0), new Vector3(0.06f, 0.9f, 1f), window, true, false);
                    // Rooftop gun nest
                    Prim.Make(PrimitiveType.Cylinder, transform, new Vector3(-1.4f, 5.0f, 0), new Vector3(1.3f, 0.3f, 1.3f), trim);
                    head = new GameObject("Head").transform; head.SetParent(transform, false); head.localPosition = new Vector3(-1.4f, 5.55f, 0);
                    Prim.Make(PrimitiveType.Cube, head, Vector3.zero, new Vector3(0.7f, 0.45f, 0.8f), new Color(.3f, .32f, .35f));
                    Prim.Make(PrimitiveType.Cube, head, new Vector3(0, 0, 0.75f), new Vector3(0.16f, 0.16f, 1.1f), new Color(.15f, .15f, .15f));
                    radius = 3.4f; barHeight = 7f;
                    break;
                }
                case BuildKind.LaneTower:
                    Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, s.y * 0.5f, 0), s, c0);
                    Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, s.y + 0.2f, 0), new Vector3(s.x * 1.3f, 0.4f, s.z * 1.3f), dark);
                    head = Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, s.y + 0.8f, 0), new Vector3(0.6f, 0.6f, 2f), new Color(.2f, .2f, .22f)).transform;
                    Prim.Make(PrimitiveType.Sphere, transform, new Vector3(0, s.y + 1.4f, 0), Vector3.one * 0.4f, new Color(.6f, .85f, 1f), true);
                    break;
                case BuildKind.Wall:
                    if (def.id == "barricade")
                    {
                        Prim.Make(PrimitiveType.Cube, transform, new Vector3(-1.5f, 0.6f, 0), new Vector3(2.6f, 1.2f, 2.2f), c0).transform.localRotation = Quaternion.Euler(0, 20, 0);
                        Prim.Make(PrimitiveType.Cube, transform, new Vector3(1.5f, 0.6f, 0), new Vector3(2.6f, 1.2f, 2.2f), new Color(.2f, .25f, .3f)).transform.localRotation = Quaternion.Euler(0, -15, 8);
                        Prim.Make(PrimitiveType.Cube, transform, new Vector3(-1.5f, 1.4f, 0), new Vector3(1.6f, 0.6f, 1.8f), dark);
                    }
                    else
                    {
                        for (int i = 0; i < 5; i++)
                            Prim.Make(PrimitiveType.Capsule, transform, new Vector3(-2.2f + i * 1.1f, 0.35f + (i % 2) * 0.05f, 0), new Vector3(0.6f, 0.55f, 0.6f), c0).transform.localRotation = Quaternion.Euler(0, 0, 90);
                        for (int i = 0; i < 4; i++)
                            Prim.Make(PrimitiveType.Capsule, transform, new Vector3(-1.65f + i * 1.1f, 0.85f, 0), new Vector3(0.55f, 0.5f, 0.55f), c0 * 0.9f).transform.localRotation = Quaternion.Euler(0, 0, 90);
                    }
                    break;
                case BuildKind.Trap:
                    if (def.oneShot)
                    {
                        Prim.Make(PrimitiveType.Cylinder, transform, new Vector3(0, 0.45f, 0), new Vector3(0.7f, 0.45f, 0.7f), c0);
                        Prim.Make(PrimitiveType.Sphere, transform, new Vector3(0, 1f, 0), Vector3.one * 0.25f, new Color(1, .3f, .1f), true);
                    }
                    else
                    {
                        Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, 0.05f, 0), new Vector3(s.x, 0.1f, s.z), new Color(.15f, .15f, .15f));
                        for (int i = 0; i < 7; i++)
                            Prim.Make(PrimitiveType.Cube, transform, new Vector3(-s.x * 0.42f + i * s.x * 0.14f, 0.2f, 0), new Vector3(0.12f, 0.35f, s.z * 0.8f), new Color(.55f, .55f, .6f)).transform.localRotation = Quaternion.Euler(0, 0, 45);
                    }
                    break;
                case BuildKind.Support:
                    Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, 0.3f, 0), new Vector3(1.6f, 0.6f, 1.6f), dark);
                    Prim.Make(PrimitiveType.Cylinder, transform, new Vector3(0, s.y * 0.5f, 0), new Vector3(s.x, s.y * 0.5f, s.z), c0);
                    Prim.Make(PrimitiveType.Sphere, transform, new Vector3(0, s.y, 0), Vector3.one * 0.5f, new Color(.3f, 1f, .4f), true);
                    head = Prim.Make(PrimitiveType.Cylinder, transform, new Vector3(0, 0.08f, 0), new Vector3(Range * 2, 0.01f, Range * 2), new Color(.1f, .25f, .12f), true).transform;
                    break;
                default: // turrets
                    if (def.id == "sniper")
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            float x = (i % 2 == 0 ? -0.5f : 0.5f), z = (i < 2 ? -0.5f : 0.5f);
                            Prim.Make(PrimitiveType.Cube, transform, new Vector3(x, s.y * 0.5f, z), new Vector3(0.15f, s.y, 0.15f), dark);
                        }
                        Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, s.y, 0), new Vector3(1.6f, 0.2f, 1.6f), c0);
                        head = Prim.Make(PrimitiveType.Cube, transform, new Vector3(0, s.y + 0.4f, 0), new Vector3(0.2f, 0.2f, 2.2f), new Color(.15f, .15f, .15f)).transform;
                    }
                    else if (def.id == "mortar")
                    {
                        Prim.Make(PrimitiveType.Cylinder, transform, new Vector3(0, 0.3f, 0), new Vector3(s.x, 0.3f, s.z), dark);
                        head = new GameObject("Head").transform; head.SetParent(transform, false); head.localPosition = new Vector3(0, 0.7f, 0);
                        Prim.Make(PrimitiveType.Cylinder, head, new Vector3(0, 0.4f, 0.2f), new Vector3(0.5f, 0.6f, 0.5f), c0).transform.localRotation = Quaternion.Euler(30, 0, 0);
                    }
                    else
                    {
                        Prim.Make(PrimitiveType.Cylinder, transform, new Vector3(0, s.y * 0.35f, 0), new Vector3(s.x, s.y * 0.35f, s.z), dark);
                        head = new GameObject("Head").transform; head.SetParent(transform, false); head.localPosition = new Vector3(0, s.y * 0.8f, 0);
                        Prim.Make(PrimitiveType.Cube, head, Vector3.zero, new Vector3(0.8f, 0.5f, 0.9f), c0);
                        var barrelColor = def.id == "flamer" ? new Color(.4f, .15f, .05f) : new Color(.15f, .15f, .15f);
                        Prim.Make(PrimitiveType.Cube, head, new Vector3(0, 0, 0.8f), new Vector3(0.18f, 0.18f, 1.2f), barrelColor);
                        if (def.id == "fieldturret") Prim.Make(PrimitiveType.Sphere, head, new Vector3(0, 0.4f, 0), Vector3.one * 0.25f, new Color(1f, .8f, .2f), true);
                    }
                    break;
            }
            for (int i = 0; i < tier; i++)
                Prim.Make(PrimitiveType.Cube, transform, new Vector3(0.6f * (i == 0 ? -1 : 1), 0.15f, -Mathf.Max(def.size.z, 1f) * 0.5f - 0.2f), new Vector3(0.35f, 0.3f, 0.2f), new Color(1f, .75f, .2f), true);
        }

        public void Upgrade()
        {
            spent += UpgradeCost;
            tier++;
            float frac = hp / maxHp;
            maxHp = def.hp * Mathf.Pow(def.upgradeMult, tier);
            if (isCore) maxHp = GameManager.I.CoreHp;
            hp = maxHp * Mathf.Max(frac, 0.5f);
            BuildVisual();
            Fx.Ring(Pos, 3f, new Color(1f, .8f, .3f), 0.4f);
        }

        /// <summary>Stats after the next upgrade, for the HUD's before/after numbers.</summary>
        public float NextDamage => def.damage * Mathf.Pow(def.upgradeMult, tier + 1) * damageMult * GameManager.I.TurretDmgMult;
        public float NextRange => def.range * (1f + 0.1f * (tier + 1));
        public float NextMaxHp => def.hp * Mathf.Pow(def.upgradeMult, tier + 1);

        public void Repair()
        {
            hp = maxHp;
            Fx.Ring(Pos, 3f, new Color(.4f, 1f, .5f), 0.4f);
            Fx.Burst(Pos + Vector3.up * 2f, 1.5f, new Color(.5f, 1f, .6f), 0.3f);
        }

        public void Tick(float dt)
        {
            if (hitFlash > 0) hitFlash -= dt;
            if (temporary)
            {
                lifetime -= dt;
                if (lifetime <= 0) { Remove(); return; }
            }
            switch (def.kind)
            {
                case BuildKind.Wall: return;
                case BuildKind.Support: return;
                case BuildKind.Trap: TickTrap(dt); return;
            }

            float rate = 1f;
            var hero = Hero.I;
            if (hero != null && hero.Alive) rate += hero.TurretRateBonus(this);
            if (GameManager.I.RadioBuff(Pos)) rate += 0.2f;
            if (!isCore) rate += GameManager.I.turretRateBonus;
            cd -= dt * rate;

            retarget -= dt;
            if (retarget <= 0 || target == null || !target.Alive || Geo.FlatDist(target.Pos, Pos) > Range + target.radius)
            {
                retarget = 0.2f;
                target = DemonGrid.Nearest(Pos, Range, def.minRange);
            }
            if (target == null) return;

            if (head != null && def.kind != BuildKind.Support)
            {
                var d = Geo.Flat(target.Pos - head.position);
                if (d.sqrMagnitude > 0.01f) head.rotation = Quaternion.Slerp(head.rotation, Quaternion.LookRotation(d), dt * 12f);
            }
            if (cd > 0) return;
            cd = def.fireInterval;
            Fire();
        }

        Vector3 Muzzle => head != null ? head.position + head.forward * 1.0f : Pos + Vector3.up * def.size.y;

        void Fire()
        {
            var col = def.kind == BuildKind.LaneTower || isCore ? new Color(.5f, .8f, 1f) : new Color(1f, .85f, .4f);
            switch (def.shot)
            {
                case ShotKind.Hitscan:
                    Fx.Tracer(Muzzle, target.Chest, col, def.id == "sniper" ? 0.12f : 0.07f);
                    target.TakeDamage(Damage, this, def.pierce);
                    if (def.id == "sniper") Sfx.Play(Sfx.I.snipe, 0.5f);
                    else Sfx.Play(Sfx.I.shot, 0.18f, 0.06f);
                    break;
                case ShotKind.Lob:
                    var lead = target.Pos;
                    GameManager.I.Proj.Fire(Muzzle, null, lead, 14f, 5f, Damage, def.aoe, Team.Player, this, new Color(1f, .55f, .15f), 0.45f, def.pierce);
                    Sfx.Play(Sfx.I.thump, 0.4f);
                    break;
                case ShotKind.Flame:
                    var dir = Geo.Flat(target.Pos - Pos).normalized;
                    DemonGrid.Query(Pos, Range, hits);
                    for (int i = 0; i < hits.Count; i++)
                    {
                        var to = Geo.Flat(hits[i].Pos - Pos);
                        if (to.sqrMagnitude < 0.01f || Vector3.Angle(dir, to) < 30f) hits[i].TakeDamage(Damage, this);
                    }
                    float r = Random.Range(0.3f, 1f);
                    Fx.Burst(Pos + Vector3.up + dir * Range * r, 0.4f + r, new Color(1f, Random.Range(.3f, .6f), .05f), 0.2f);
                    break;
            }
        }

        void TickTrap(float dt)
        {
            cd -= dt;
            if (cd > 0) return;
            cd = def.fireInterval;
            DemonGrid.Query(Pos, def.range, hits);
            if (hits.Count == 0) return;
            if (def.oneShot)
            {
                DemonGrid.Query(Pos, def.aoe, hits);
                for (int i = 0; i < hits.Count; i++) { hits[i].Knock(Geo.Flat(hits[i].Pos - Pos).normalized * 2f); hits[i].TakeDamage(Damage, this); }
                Fx.Burst(Pos + Vector3.up, def.aoe, new Color(1f, .5f, .1f), 0.4f);
                Juice.Kick(0.45f, 0.06f);
                Fx.Splat(Pos, def.aoe, new Color(.13f, .1f, .1f));
                DamageNumbers.Word(Pos + Vector3.up * 2.5f, new Color(1f, .6f, .15f), 48, "KA-BOOM!");
                Sfx.Play(Sfx.I.boom, 0.8f);
                Remove();
                return;
            }
            for (int i = 0; i < hits.Count; i++)
            {
                hits[i].Slow(def.slow, 0.7f);
                hits[i].TakeDamage(Damage, this);
            }
        }

        public int SellValue => Mathf.RoundToInt(spent * GameManager.I.Cfg.sellRefund);

        public void Remove()
        {
            if (pad != null && pad.building == this) pad.building = null;
            UnregisterPlayer();
            GameManager.I.Walls.Remove(this);
            GameManager.I.Buildings.Remove(this);
            Destroy(gameObject);
        }

        protected override void Die(Unit killer)
        {
            if (isCore) { GameManager.I.OnCoreDestroyed(); return; }
            if (Shoots && !temporary) GameManager.I.Announce($"{def.name.ToUpper()} DESTROYED", 1.5f);
            Fx.Burst(Pos + Vector3.up, 2.5f, new Color(1f, .45f, .1f), 0.5f);
            Juice.Kick(0.3f);
            Fx.Gibs(Pos + Vector3.up, def.color, 8, 9f, 0.4f);
            Sfx.Play(Sfx.I.boom, 0.8f);
            Remove();
        }
    }
}
