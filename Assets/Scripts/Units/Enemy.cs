using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    public class Enemy : Unit
    {
        public static readonly List<Enemy> All = new List<Enemy>();
        static readonly Dictionary<string, Stack<Enemy>> pools = new Dictionary<string, Stack<Enemy>>();
        static readonly List<Enemy> near = new List<Enemy>();

        public EnemyDef def;
        public int lane;
        int wp, index = -1;
        Vector3 offset;
        protected Unit target;
        protected float retarget, atkCd, slowT, slowAmt, buffT, stunT, sepTimer;
        protected float speedMult = 1f;
        Vector3 knockVel;
        protected Transform body;
        float bob;
        MeshRenderer litR;   // baked body mesh, swapped to the flash material on hit
        bool flashing;
        static readonly Color Blood = new Color(.6f, .04f, .04f);
        static readonly Color SplatColor = new Color(.42f, .04f, .05f);

        /// <summary>Bosses ignore knockback and most stun.</summary>
        public bool Unstoppable => def.elite || def.boss;

        public static Enemy Spawn(EnemyDef def, int lane, Vector3 pos, Transform parent)
        {
            if (!pools.TryGetValue(def.id, out var st)) { st = new Stack<Enemy>(); pools[def.id] = st; }
            Enemy e;
            if (st.Count > 0) e = st.Pop();
            else
            {
                var go = new GameObject(def.name);
                go.transform.SetParent(parent, false);
                e = def.id == "butcher" ? go.AddComponent<Butcher>() : go.AddComponent<Enemy>();
                e.def = def;
                e.BuildVisual();
                e.litR = Baker.Bake(e.body, def.id);
            }
            e.hitFlash = 0;
            e.speedMult = 1f;
            e.team = Team.Demon;
            e.maxHp = e.hp = def.hp * GameManager.I.EnemyHpMult;
            e.armor = def.armor;
            e.radius = Mathf.Max(def.size.x, def.size.z) * 0.45f;
            e.barHeight = def.size.y + 0.4f;
            e.lane = lane;
            e.wp = 1;
            var rnd = Random.insideUnitCircle * 2.2f;
            e.offset = new Vector3(rnd.x, 0, rnd.y);
            e.target = null; e.retarget = Random.value * 0.3f; e.atkCd = Random.value * def.attackInterval;
            e.slowT = e.buffT = e.stunT = 0; e.knockVel = Vector3.zero;
            e.transform.position = pos + e.offset;
            e.gameObject.SetActive(true);
            e.index = All.Count;
            All.Add(e);
            e.OnSpawn();
            return e;
        }

        protected virtual void OnSpawn() { }

        /// <summary>Summoned adds continue down the lane from their summoner instead of walking back to the gate.</summary>
        public void FollowLaneOf(Enemy src) { lane = src.lane; wp = src.wp; }

        protected virtual void BuildVisual()
        {
            var s = def.size;
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            if (def.id == "hound")
            {
                Prim.Make(PrimitiveType.Cube, body, new Vector3(0, s.y * 0.5f, 0), s, def.color, false, false);
                Prim.Make(PrimitiveType.Cube, body, new Vector3(0, s.y * 0.85f, s.z * 0.55f), new Vector3(s.x * 0.8f, s.y * 0.6f, s.x * 0.8f), def.color * 1.3f, false, false);
                Prim.Make(PrimitiveType.Sphere, body, new Vector3(0, s.y * 0.95f, s.z * 0.8f), Vector3.one * 0.18f, new Color(1f, .6f, .1f), true, false);
            }
            else if (def.id == "brute" || def.id == "siege")
            {
                Prim.Make(PrimitiveType.Cube, body, new Vector3(0, s.y * 0.5f, 0), s, def.color, false, false);
                Prim.Make(PrimitiveType.Cube, body, new Vector3(s.x * 0.6f, s.y * 0.55f, s.z * 0.1f), new Vector3(s.x * 0.35f, s.y * 0.7f, s.x * 0.35f), def.color * 0.8f, false, false);
                Prim.Make(PrimitiveType.Cube, body, new Vector3(-s.x * 0.6f, s.y * 0.55f, s.z * 0.1f), new Vector3(s.x * 0.35f, s.y * 0.7f, s.x * 0.35f), def.color * 0.8f, false, false);
                Prim.Make(PrimitiveType.Sphere, body, new Vector3(0, s.y * 0.85f, s.z * 0.5f), Vector3.one * 0.3f, new Color(1f, .5f, .05f), true, false);
                if (def.id == "siege") Prim.Make(PrimitiveType.Cylinder, body, new Vector3(0, s.y * 0.6f, s.z * 0.65f), new Vector3(1.2f, 0.4f, 1.2f), new Color(.2f, .2f, .2f), false, false).transform.localRotation = Quaternion.Euler(90, 0, 0);
            }
            else
            {
                Prim.Make(PrimitiveType.Capsule, body, new Vector3(0, s.y * 0.5f, 0), new Vector3(s.x, s.y * 0.5f, s.z), def.color, false, false);
                Prim.Make(PrimitiveType.Sphere, body, new Vector3(s.x * 0.18f, s.y * 0.82f, s.z * 0.4f), Vector3.one * 0.13f, new Color(1f, .7f, .1f), true, false);
                Prim.Make(PrimitiveType.Sphere, body, new Vector3(-s.x * 0.18f, s.y * 0.82f, s.z * 0.4f), Vector3.one * 0.13f, new Color(1f, .7f, .1f), true, false);
                if (def.id == "damned" || def.id == "possessed")
                {
                    // zombie arms reaching forward + a gaping mouth
                    var arm = new Vector3(.13f, .13f, s.z * 0.85f);
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(s.x * 0.45f, s.y * 0.62f, s.z * 0.45f), arm, def.color * 0.8f, false, false);
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(-s.x * 0.45f, s.y * 0.6f, s.z * 0.45f), arm, def.color * 0.8f, false, false);
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(0, s.y * 0.7f, s.z * 0.47f), new Vector3(s.x * 0.3f, s.y * 0.07f, 0.05f), new Color(.15f, .02f, .03f), false, false);
                }
                if (def.id == "imp")
                {
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(s.x * 0.3f, s.y * 1.05f, 0), new Vector3(.1f, .35f, .1f), new Color(.2f, .05f, .05f), false, false).transform.localRotation = Quaternion.Euler(0, 0, -20);
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(-s.x * 0.3f, s.y * 1.05f, 0), new Vector3(.1f, .35f, .1f), new Color(.2f, .05f, .05f), false, false).transform.localRotation = Quaternion.Euler(0, 0, 20);
                }
                if (def.elite)
                {
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(0, s.y * 0.65f, 0), new Vector3(s.x * 1.8f, s.y * 0.12f, s.z * 0.9f), new Color(.25f, .05f, .02f), false, false);
                    Prim.Make(PrimitiveType.Cube, body, new Vector3(s.x * 0.7f, s.y * 0.6f, s.z * 0.3f), new Vector3(.15f, s.y * 0.9f, .15f), new Color(1f, .4f, .05f), true, false);
                    Prim.Make(PrimitiveType.Cylinder, body, new Vector3(0, 0.05f, 0), new Vector3(3.4f, 0.02f, 3.4f), new Color(.5f, .12f, .05f), false, false);
                }
            }
        }

        public void Knock(Vector3 v) { if (!Unstoppable) knockVel += v * (def.armor > 0.4f ? 2f : 5f); }
        public void Stun(float t) { stunT = Mathf.Max(stunT, def.boss ? t * 0.15f : def.elite ? t * 0.3f : t); }
        public void Slow(float amt, float t) { if (def.boss) amt *= 0.4f; slowAmt = Mathf.Max(slowAmt, amt); slowT = Mathf.Max(slowT, t); }
        public void Buff(float t) { buffT = Mathf.Max(buffT, t); }

        protected float Speed => def.speed * speedMult * (slowT > 0 ? 1 - slowAmt : 1) * (buffT > 0 ? 1.25f : 1) * GameManager.I.EnemySpeedMult * HolySlow;

        /// <summary>The "Holy Ground" card: demons near the house wade through it.</summary>
        float HolySlow
        {
            get
            {
                int h = GameManager.I.holyGround;
                if (h <= 0) return 1f;
                var p = transform.position;
                return p.x * p.x + p.z * p.z < Hill.HolyR * Hill.HolyR ? 1f - 0.25f * h * (def.boss ? 0.5f : 1f) : 1f;
            }
        }
        protected float Dmg => def.damage * (buffT > 0 ? 1.25f : 1) * GameManager.I.EnemyDmgMult;

        /// <summary>Per-frame entry point: hit reaction (white flash + squash), then behaviour.</summary>
        public void Frame(float dt)
        {
            if (hitFlash > 0) hitFlash -= dt;
            bool want = hitFlash > 0;
            if (want != flashing && litR != null) { litR.sharedMaterial = want ? Mats.VertexFlash : Mats.VertexLit; flashing = want; }
            if (body != null)
            {
                float k = Mathf.Clamp01(hitFlash / 0.1f);
                body.localScale = new Vector3(1 + 0.2f * k, 1 - 0.16f * k, 1 + 0.2f * k);
            }
            Tick(dt);
        }

        public override void TakeDamage(float dmg, Unit source, float pierce = 0f)
        {
            if (hp <= 0f) return;
            float before = hp;
            base.TakeDamage(dmg, source, pierce);
            float dealt = before - Mathf.Max(hp, 0f);
            if (dealt <= 0.5f) return;
            if (source is Hero) DamageNumbers.Add(this, dealt, dealt >= 150 ? DamageNumbers.HeroBig : DamageNumbers.HeroHit, dealt >= 150 ? 30 : 22);
            else if (dealt >= 40) DamageNumbers.Add(this, dealt, DamageNumbers.TowerHit, 18);
        }

        public virtual void Tick(float dt)
        {
            if (slowT > 0) { slowT -= dt; if (slowT <= 0) slowAmt = 0; }
            if (buffT > 0) buffT -= dt;
            atkCd -= dt;

            var pos = transform.position;
            if (knockVel.sqrMagnitude > 0.01f)
            {
                pos += knockVel * dt;
                knockVel = Vector3.Lerp(knockVel, Vector3.zero, dt * 8f);
                pos.y = Geo.Ground(pos);
                transform.position = pos;
            }
            if (stunT > 0) { stunT -= dt; return; }

            if (def.elite)
            {
                DemonGrid.Query(pos, 6f, near);
                for (int i = 0; i < near.Count; i++) if (near[i] != this) near[i].Buff(0.5f);
            }

            retarget -= dt;
            if (retarget <= 0 || (target != null && !target.Alive))
            {
                retarget = 0.25f + Random.value * 0.15f;
                target = FindTarget(pos);
            }

            Vector3 moveTo;
            bool attacking = false;
            if (target != null)
            {
                float d = Geo.FlatDist(pos, target.Pos) - target.radius - radius;
                if (d <= def.range)
                {
                    attacking = true;
                    Face(target.Pos - pos, dt);
                    if (atkCd <= 0) { atkCd = def.attackInterval; Attack(target); }
                    moveTo = pos;
                }
                else moveTo = target.Pos;
            }
            else
            {
                var pts = GameManager.I.Lanes[lane];
                if (wp >= pts.Length) moveTo = GameManager.I.Core ? GameManager.I.Core.Pos : pos;
                else
                {
                    moveTo = pts[wp] + offset;
                    if (Geo.FlatDist(pos, moveTo) < 1.5f) wp++;
                }
            }

            if (!attacking)
            {
                var dir = Geo.Flat(moveTo - pos);
                float m = dir.magnitude;
                if (m > 0.05f)
                {
                    dir /= m;
                    pos += dir * Mathf.Min(m, Speed * dt);
                    Face(dir, dt);
                }
                bob += dt * Speed * 3f;
            }

            // Walls physically hold the line.
            var walls = GameManager.I.Walls;
            for (int i = 0; i < walls.Count; i++)
            {
                var w = walls[i];
                if (w == null || !w.Alive) continue;
                float min = w.radius + radius;
                var off = Geo.Flat(pos - w.Pos);
                float dd = off.magnitude;
                if (dd < min && dd > 0.001f) pos = w.Pos + off / dd * min + Vector3.up * pos.y;
            }

            // Cheap separation so the horde spreads out.
            sepTimer -= dt;
            if (sepTimer <= 0)
            {
                sepTimer = 0.1f;
                DemonGrid.Query(pos, radius + 0.6f, near);
                Vector3 push = Vector3.zero;
                for (int i = 0; i < near.Count; i++)
                {
                    var o = near[i];
                    if (o == this) continue;
                    var off = Geo.Flat(pos - o.transform.position);
                    float dd = off.magnitude;
                    float min = radius + o.radius;
                    if (dd < min) push += (dd < 0.01f ? new Vector3(Random.value - .5f, 0, Random.value - .5f) : off / dd) * (min - dd);
                }
                pos += Vector3.ClampMagnitude(push, 0.5f);
            }

            // Shoves (separation, knockback) can't push a demon off its terrace, up a cliff or over the edge.
            var phis = GameManager.I.LanePhi;
            // (Only while walking the road: a demon going for something on its own level may step onto the next terrace.)
            if (target == null && phis != null && wp < phis.Length && phis[Mathf.Max(0, wp - 1)] >= 0f)
            {
                float c = Hill.CenterR(phis[wp]);
                var f = Geo.Flat(pos); float r = f.magnitude;
                float rr = Mathf.Clamp(r, c - Hill.Pitch * 0.5f + 0.5f, c + Hill.Pitch * 0.5f - 0.4f);
                if (r > 0.01f && rr != r) pos = f * (rr / r);
            }
            pos.y = Geo.Ground(pos);
            transform.position = pos;
            if (body) body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(bob)) * 0.12f, 0);
        }

        protected void Face(Vector3 dir, float dt)
        {
            dir.y = 0;
            if (dir.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), dt * 10f);
        }

        Unit FindTarget(Vector3 pos)
        {
            Unit best = null; float bd = float.MaxValue;
            var pl = Players;
            for (int i = 0; i < pl.Count; i++)
            {
                var u = pl[i];
                if (!u.Alive) continue;
                var b = u as Building;
                if (b != null && !b.Targetable) continue;
                // Melee demons can't reach up (or down) a cliff to the terrace above or below.
                if (!def.ranged && Mathf.Abs(u.Pos.y - pos.y) > 1.6f) continue;
                // Swarm fodder streams past the turrets: it only goes for the hero, walls and the house.
                if (def.ignoreTurrets && b != null && !b.isCore && !b.Blocks) continue;
                float d = Geo.FlatDist(pos, u.Pos) - u.radius;
                // Ranged demons shoot up or down a cliff only at what they can already reach: they can't climb to chase it.
                if (def.ranged && Mathf.Abs(u.Pos.y - pos.y) > 1.6f && d > def.range) continue;
                float lim = def.aggro;
                if (def.siege) { if (b == null) { if (d > 2.5f) continue; } else lim += 4; }
                if (def.runner)
                {
                    if (b != null && !(b.Blocks || b.isCore)) continue;
                    if (b == null) lim = 2.5f;
                }
                if (b != null && b.isCore) lim = Mathf.Max(lim, 9f);
                if (b != null && b.Blocks) lim = Mathf.Max(lim, 3f);
                if (d < lim && d < bd) { bd = d; best = u; }
            }
            return best;
        }

        protected virtual void Attack(Unit t)
        {
            float dmg = Dmg;
            if (def.siege && t is Building tb && !tb.isCore) dmg *= 3f; // wrecks defenses; no bonus against the Core
            if (def.boss && t is Building bb) dmg *= bb.isCore ? 2f : 3f; // the boss wrecks your shit
            if (def.ranged)
            {
                GameManager.I.Proj.Fire(Chest, t, t.Chest, 16f, 0.6f, dmg, 0, Team.Demon, this, new Color(1f, .45f, .05f), 0.35f);
            }
            else
            {
                t.TakeDamage(dmg, this);
                if (def.elite || def.siege) { Fx.Burst(t.Chest, 0.6f, new Color(.9f, .2f, .05f), 0.15f); Sfx.Play(Sfx.I.thump, 0.5f); }
            }
        }

        protected override void Die(Unit killer)
        {
            GameManager.I.OnEnemyKilled(this, killer);
            bool heavy = def.elite || def.boss || def.hp >= 500;
            bool fodder = def.hp < 40;
            Fx.Burst(Chest, radius * 1.5f, heavy ? new Color(1f, .5f, .12f) : new Color(.8f, .06f, .03f), heavy ? 0.3f : 0.16f);
            Fx.Gibs(Chest, def.color, heavy ? 10 : fodder ? 3 : 5, heavy ? 10f : 6.5f, Mathf.Clamp(radius * 0.45f, 0.14f, 0.55f));
            Fx.Gibs(Chest, Blood, heavy ? 6 : 2, 7f, 0.15f);
            // Kept small and dark so piled-up kills read as a stain on the road, not a red floor that hides the next wave.
            Fx.Splat(Pos, Mathf.Min(radius * 1.7f + 0.4f, 3.2f), SplatColor);
            if (heavy)
            {
                Juice.Kick(0.35f, 0.07f);
                Sfx.Play(Sfx.I.splat, 1f, 0.03f);
                DamageNumbers.Word(Chest + Vector3.up * 1.5f, new Color(1f, .8f, .2f), 40);
            }
            else Sfx.Play(fodder ? Sfx.I.pop : Sfx.I.splat, fodder ? 0.4f : 0.5f, 0.04f);
            Despawn();
        }

        public void Despawn()
        {
            if (index >= 0 && index < All.Count && All[index] == this)
            {
                var last = All[All.Count - 1];
                All[index] = last; last.index = index;
                All.RemoveAt(All.Count - 1);
            }
            index = -1;
            gameObject.SetActive(false);
            pools[def.id].Push(this);
        }

        /// <summary>Called on scene (re)load: pooled objects from the old scene are gone.</summary>
        public static void ResetStatics()
        {
            All.Clear();
            pools.Clear();
        }

        public static void ClearAll()
        {
            for (int i = All.Count - 1; i >= 0; i--) All[i].Despawn();
        }
    }
}
