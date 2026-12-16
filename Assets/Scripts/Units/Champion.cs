using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    /// <summary>
    /// Allied AI lane champion (the Enclave's other heroes). Holds its lane just in front of the furthest checkpoint tower
    /// still standing, fights whatever comes, falls back to the Core to heal when badly hurt, levels with the match,
    /// and respawns at the Core when killed.
    /// </summary>
    public class Champion : Unit
    {
        public ChampionDef def;
        public int lane, level = 1;
        public float respawnT;
        public bool Dead => hp <= 0;
        public bool Retreating => retreating;

        bool retreating;
        float atkCd, abilityT, retarget, bob;
        Enemy target;
        Transform body;
        readonly List<Enemy> hits = new List<Enemy>();

        public float Damage => (def.damage + def.dmgPerLevel * (level - 1)) * (1f + 0.04f * GameManager.I.Meta.upSquad);
        float AbilityDmg => def.abilityDmg * (1f + 0.12f * (level - 1));
        bool Ranged => def.range > 4f;

        public static Champion Create(ChampionDef def, int lane, Vector3 pos, Transform parent)
        {
            var go = new GameObject(def.name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var c = go.AddComponent<Champion>();
            c.def = def; c.lane = lane; c.team = Team.Player;
            c.radius = 0.6f; c.barHeight = 2.9f;
            c.armor = def.armor;
            c.BuildVisual();
            c.Recalc(true);
            c.abilityT = def.abilityCd * 0.5f;
            c.RegisterPlayer();
            return c;
        }

        void Recalc(bool full)
        {
            float frac = maxHp > 0 ? hp / maxHp : 1f;
            maxHp = def.hp + def.hpPerLevel * (level - 1);
            hp = full ? maxHp : maxHp * frac;
        }

        void BuildVisual()
        {
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            var c = def.color;
            var dark = c * 0.55f; dark.a = 1;
            float w = def.id == "bigdee" ? 1.3f : 0.95f;
            Prim.Make(PrimitiveType.Capsule, body, new Vector3(0, 1.1f, 0), new Vector3(w, 1.1f, w * 0.85f), c, false, false);
            Prim.Make(PrimitiveType.Sphere, body, new Vector3(0, 2.4f, 0), Vector3.one * 0.6f, new Color(.85f, .68f, .52f), false, false);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 1.3f, 0), new Vector3(w * 1.05f, 0.25f, w * 0.9f), dark, false, false); // belt
            switch (def.id)
            {
                case "bigdee": // sledgehammer
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(0.85f, 1.4f, 0.4f), new Vector3(0.15f, 1.8f, 0.15f), new Color(.4f, .3f, .2f), false, false);
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(0.85f, 2.3f, 0.4f), new Vector3(0.6f, 0.45f, 0.45f), new Color(.45f, .45f, .5f), false, false);
                    break;
                case "unitzero": // railgun + visor
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(0.45f, 1.5f, 0.7f), new Vector3(0.22f, 0.22f, 1.8f), new Color(.2f, .22f, .25f), false, false);
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 2.45f, 0.28f), new Vector3(0.5f, 0.12f, 0.1f), new Color(.3f, 1f, .9f), true, false);
                    break;
                default: // Father Ash: robe collar and censer
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 1.95f, 0.36f), new Vector3(0.3f, 0.12f, 0.05f), Color.white, false, false);
                    Prim.Make(PrimitiveType.Sphere, body, new Vector3(0.6f, 1.0f, 0.4f), Vector3.one * 0.35f, new Color(1f, .85f, .35f), true, false);
                    break;
            }
            // A blue ring underfoot marks allied champions in the crowd.
            Prim.Make(PrimitiveType.Cylinder, transform, new Vector3(0, 0.05f, 0), new Vector3(2.2f, 0.01f, 2.2f), new Color(.25f, .55f, 1f), true, false);
        }

        /// <summary>Where this champion stands guard: just in front of its lane's furthest checkpoint tower that's still up.</summary>
        public Vector3 HoldPoint
        {
            get
            {
                var gm = GameManager.I;
                var pts = gm.Lanes[lane];
                if (gm.TowerPads != null)
                    foreach (var pad in gm.TowerPads[lane])
                        if (!pad.Empty) return MapBuilder.PointAt(pts, Mathf.Max(0, pad.laneS - 5f), out _);
                return pts[pts.Length - 1];
            }
        }

        public void Tick(float dt)
        {
            var gm = GameManager.I;
            if (hitFlash > 0) hitFlash -= dt;
            if (Dead)
            {
                respawnT -= dt;
                if (respawnT <= 0) Respawn();
                return;
            }
            // Levels with the match: about one level every 40 seconds, up to 18.
            int want = Mathf.Clamp(1 + Mathf.FloorToInt(gm.matchTime / 40f), 1, 18);
            if (want != level) { level = want; Recalc(false); }

            var pos = transform.position;
            bool atBase = Geo.FlatDist(pos, gm.HeroSpawn) < 10f;
            Heal(maxHp * (atBase ? 0.1f : 0.006f) * dt);
            if (!retreating && hp < maxHp * 0.28f) { retreating = true; target = null; }
            if (retreating && hp >= maxHp * 0.95f) retreating = false;

            atkCd -= dt; abilityT -= dt;
            Vector3 moveTo;
            var hold = HoldPoint;
            if (retreating) moveTo = gm.HeroSpawn;
            else
            {
                retarget -= dt;
                if (retarget <= 0 || target == null || !target.Alive)
                {
                    retarget = 0.3f;
                    target = DemonGrid.Nearest(pos, def.range + 7f);
                    // Leash: don't chase deep past the hold point.
                    if (target != null && Geo.FlatDist(target.Pos, hold) > 18f) target = null;
                }
                moveTo = hold;
                if (target != null)
                {
                    float d = Geo.FlatDist(pos, target.Pos) - target.radius - radius;
                    if (d <= def.range)
                    {
                        moveTo = pos;
                        Face(target.Pos - pos, dt);
                        if (atkCd <= 0) { atkCd = def.attackInterval; Attack(); }
                        if (abilityT <= 0) { abilityT = def.abilityCd; Ability(); }
                    }
                    else moveTo = target.Pos;
                }
            }

            var dir = Geo.Flat(moveTo - pos);
            float m = dir.magnitude;
            if (m > 0.4f)
            {
                dir /= m;
                pos += dir * Mathf.Min(m, def.speed * (retreating ? 1.25f : 1f) * dt);
                Face(dir, dt);
                bob += dt * 10f;
            }
            pos.y = 0;
            transform.position = pos;
            body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(bob)) * 0.1f, 0);
        }

        void Face(Vector3 d, float dt)
        {
            d.y = 0;
            if (d.sqrMagnitude > 0.001f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), dt * 10f);
        }

        void Attack()
        {
            if (Ranged)
            {
                var col = def.id == "unitzero" ? new Color(.4f, 1f, .9f) : new Color(1f, .9f, .5f);
                Fx.Tracer(Chest + transform.forward * 0.8f, target.Chest, col, def.id == "unitzero" ? 0.14f : 0.09f);
                target.TakeDamage(Damage, this, def.id == "unitzero" ? 0.4f : 0f);
                Sfx.Play(def.id == "unitzero" ? Sfx.I.snipe : Sfx.I.shot, 0.2f, 0.08f);
            }
            else
            {
                // Big Dee's hammer cleaves a little.
                DemonGrid.Query(target.Pos, 1.6f, hits);
                for (int i = 0; i < hits.Count && i < 4; i++) hits[i].TakeDamage(Damage, this);
                Fx.Burst(target.Chest, 0.5f, new Color(.8f, .8f, .9f), 0.12f);
                Sfx.Play(Sfx.I.thump, 0.3f, 0.08f);
            }
        }

        void Ability()
        {
            float dmg = AbilityDmg;
            switch (def.ability)
            {
                case "slam":
                    DemonGrid.Query(Pos, def.abilityRadius, hits);
                    foreach (var e in hits) { e.Knock(Geo.Flat(e.Pos - Pos).normalized * 2.5f); e.Stun(0.6f); e.TakeDamage(dmg, this); }
                    Fx.Ring(Pos, def.abilityRadius, new Color(.4f, .6f, 1f), 0.4f);
                    Fx.Burst(Pos + Vector3.up * 0.3f, def.abilityRadius * 0.6f, new Color(.7f, .7f, .8f), 0.25f);
                    Sfx.Play(Sfx.I.boom, 0.5f);
                    break;
                case "rail":
                {
                    var dir = Geo.Flat(target.Pos - Pos).normalized;
                    var end = Pos + dir * 20f;
                    DemonGrid.Query(Pos + dir * 10f, 11f, hits);
                    foreach (var e in hits) if (Geo.DistToSegment(e.Pos, Pos, end) <= e.radius + def.abilityRadius) e.TakeDamage(dmg, this, 0.6f);
                    Fx.Tracer(Chest, end + Vector3.up * 1.4f, new Color(.4f, 1f, .95f), 0.45f, 0.2f);
                    Sfx.Play(Sfx.I.snipe, 0.7f);
                    break;
                }
                default: // smite: holy fire on the crowd, and heals allies around Father Ash
                {
                    var p = target.Pos;
                    DemonGrid.Query(p, def.abilityRadius, hits);
                    foreach (var e in hits) e.TakeDamage(dmg, this);
                    Fx.Burst(p + Vector3.up, def.abilityRadius * 0.7f, new Color(1f, .95f, .6f), 0.35f);
                    Fx.Ring(p, def.abilityRadius, new Color(1f, .9f, .4f), 0.4f);
                    for (int i = Players.Count - 1; i >= 0; i--)
                    {
                        var u = Players[i];
                        if (u.Alive && !(u is Building) && Geo.FlatDist(u.Pos, Pos) < 9f) u.Heal(u.maxHp * 0.12f);
                    }
                    Fx.Ring(Pos, 9f, new Color(.5f, 1f, .6f), 0.4f);
                    Sfx.Play(Sfx.I.levelUp, 0.3f);
                    break;
                }
            }
        }

        protected override void Die(Unit killer)
        {
            respawnT = def.respawnBase + def.respawnPerLevel * level;
            body.gameObject.SetActive(false);
            target = null; retreating = false;
            Fx.Burst(Chest, 1.2f, new Color(.5f, .1f, .1f), 0.4f);
            GameManager.I.Announce($"{def.name.ToUpper()} IS DOWN ({GameManager.I.LaneName(lane)})", 2f);
        }

        void Respawn()
        {
            Recalc(true);
            transform.position = GameManager.I.HeroSpawn + Geo.Flat(Random.insideUnitSphere) * 2f;
            body.gameObject.SetActive(true);
            Fx.Ring(Pos, 2.5f, new Color(.4f, .7f, 1f), 0.4f);
        }
    }

    /// <summary>
    /// Named demon lane champion. Walks its lane with the horde and uses a special ability:
    /// slam (ground pound around itself), fireball (lobbed area blast) or summon (calls a pack of demons).
    /// Killing one pays big XP, Gold and Scrap; it comes back from the gate later.
    /// </summary>
    public class DemonChampion : Enemy
    {
        float abilityT;
        static readonly Color Horn = new Color(.15f, .08f, .06f);

        protected override void OnSpawn()
        {
            abilityT = def.abilityCd * 0.6f;
            // Champions get tougher as the match goes on, on top of the normal per-wave scaling.
            maxHp = hp = maxHp * (1f + 0.03f * GameManager.I.wave);
        }

        protected override void BuildVisual()
        {
            base.BuildVisual();
            var s = def.size;
            Prim.Make(PrimitiveType.Cube, body, new Vector3(s.x * 0.35f, s.y * 1.02f, 0), new Vector3(.14f, .6f, .14f), Horn, false, false).transform.localRotation = Quaternion.Euler(0, 0, -25);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(-s.x * 0.35f, s.y * 1.02f, 0), new Vector3(.14f, .6f, .14f), Horn, false, false).transform.localRotation = Quaternion.Euler(0, 0, 25);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, s.y * 0.6f, 0), new Vector3(s.x * 1.3f, s.y * 0.15f, s.z * 1.05f), new Color(.2f, .05f, .03f), false, false);
            Prim.Make(PrimitiveType.Sphere, body, new Vector3(0, s.y * 1.1f, 0), Vector3.one * 0.35f, new Color(1f, .3f, .05f), true, false);
            // A red ring underfoot marks demon champions in the crowd.
            Prim.Make(PrimitiveType.Cylinder, body, new Vector3(0, 0.05f, 0), new Vector3(s.x * 2.2f, 0.01f, s.x * 2.2f), new Color(1f, .15f, .05f), true, false);
        }

        public override void Tick(float dt)
        {
            base.Tick(dt);
            abilityT -= dt;
            if (abilityT > 0 || target == null || !target.Alive) return;
            float d = Geo.FlatDist(Pos, target.Pos);
            if (d > (def.ability == "fireball" ? 13f : def.ability == "summon" ? 14f : def.abilityRadius + 1f)) return;
            abilityT = def.abilityCd;
            float dmg = def.abilityDmg * GameManager.I.EnemyDmgMult;
            switch (def.ability)
            {
                case "slam":
                    // Backwards by index: a building killed here unregisters itself from Players.
                    for (int i = Players.Count - 1; i >= 0; i--)
                    {
                        if (i >= Players.Count) continue;
                        var u = Players[i];
                        if (u.Alive && Geo.FlatDist(u.Pos, Pos) <= def.abilityRadius + u.radius)
                            u.TakeDamage(u is Building b && !b.isCore ? dmg * 1.5f : dmg, this);
                    }
                    Fx.Ring(Pos, def.abilityRadius, new Color(1f, .25f, .05f), 0.5f);
                    Fx.Burst(Pos + Vector3.up * 0.3f, def.abilityRadius * 0.6f, new Color(.6f, .2f, .1f), 0.3f);
                    Sfx.Play(Sfx.I.boom, 0.6f);
                    if (Hero.I != null && Geo.FlatDist(Hero.I.Pos, Pos) < 12f) CameraRig.I?.Shake(0.3f);
                    break;
                case "fireball":
                    GameManager.I.Proj.Fire(Chest, null, target.Pos, 14f, 4f, dmg, def.abilityRadius, Team.Demon, this, new Color(1f, .4f, .05f), 0.7f);
                    Fx.Ring(target.Pos, def.abilityRadius, new Color(1f, .3f, .05f), 0.9f); // telegraph: step out of the ring
                    break;
                default: // summon
                {
                    var pd = GameManager.I.Cfg.Enemy("possessed");
                    var dd = GameManager.I.Cfg.Enemy("damned");
                    for (int i = 0; i < 10; i++)
                    {
                        var o = Quaternion.Euler(0, i * 36f, 0) * Vector3.forward * (radius + 2.5f);
                        var e = Spawn(i % 3 == 0 ? pd : dd, lane, Pos + o, transform.parent);
                        e.FollowLaneOf(this);
                    }
                    Fx.Burst(Pos + Vector3.up, 3f, new Color(.5f, .7f, .2f), 0.4f);
                    Sfx.Play(Sfx.I.horn, 0.5f);
                    break;
                }
            }
        }
    }
}
