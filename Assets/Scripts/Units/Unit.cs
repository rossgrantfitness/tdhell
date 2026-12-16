using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    public enum Team { Player, Demon }

    public abstract class Unit : MonoBehaviour
    {
        public Team team;
        public float maxHp = 100, hp = 100;
        [Range(0, 0.9f)] public float armor;
        public float radius = 0.5f;
        public float barHeight = 2f;
        public float hitFlash;

        /// <summary>Everything on humanity's side: hero, squads, buildings. Small list, linear scans are fine.</summary>
        public static readonly List<Unit> Players = new List<Unit>();

        public bool Alive => hp > 0f && this != null && gameObject.activeInHierarchy;
        public Vector3 Pos => transform.position;
        public Vector3 Chest => transform.position + Vector3.up * barHeight * 0.5f;

        protected void RegisterPlayer() { if (!Players.Contains(this)) Players.Add(this); }
        protected void UnregisterPlayer() { Players.Remove(this); }

        public virtual void TakeDamage(float dmg, Unit source, float pierce = 0f)
        {
            if (hp <= 0f) return;
            float a = armor * (1f - Mathf.Clamp01(pierce));
            hp -= dmg * (1f - a);
            hitFlash = 0.1f;
            if (hp <= 0f) { hp = 0f; Die(source); }
        }

        public void Heal(float amount) { if (hp > 0) hp = Mathf.Min(maxHp, hp + amount); }

        protected abstract void Die(Unit killer);
    }

    /// <summary>Uniform grid over demons, rebuilt every frame, so hundreds of enemies stay cheap to query.</summary>
    public static class DemonGrid
    {
        const float Cell = 4f;
        static readonly Dictionary<int, List<Enemy>> cells = new Dictionary<int, List<Enemy>>();
        static readonly Stack<List<Enemy>> pool = new Stack<List<Enemy>>();

        static int Key(int x, int z) => (x + 2000) * 4096 + (z + 2000);
        static int C(float v) => Mathf.FloorToInt(v / Cell);

        public static void Rebuild()
        {
            foreach (var l in cells.Values) { l.Clear(); pool.Push(l); }
            cells.Clear();
            var all = Enemy.All;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                var p = e.transform.position;
                int k = Key(C(p.x), C(p.z));
                if (!cells.TryGetValue(k, out var l)) { l = pool.Count > 0 ? pool.Pop() : new List<Enemy>(); cells[k] = l; }
                l.Add(e);
            }
        }

        public static void Query(Vector3 p, float r, List<Enemy> results)
        {
            results.Clear();
            int x0 = C(p.x - r), x1 = C(p.x + r), z0 = C(p.z - r), z1 = C(p.z + r);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!cells.TryGetValue(Key(x, z), out var l)) continue;
                    for (int i = 0; i < l.Count; i++)
                    {
                        var e = l[i];
                        if (e.hp <= 0) continue;
                        float rr = r + e.radius;
                        if (Geo.FlatSqr(p, e.transform.position) <= rr * rr) results.Add(e);
                    }
                }
        }

        static readonly List<Enemy> tmp = new List<Enemy>();
        public static Enemy Nearest(Vector3 p, float r, float minRange = 0f)
        {
            Query(p, r, tmp);
            Enemy best = null; float bd = float.MaxValue; float min2 = minRange * minRange;
            for (int i = 0; i < tmp.Count; i++)
            {
                float d = Geo.FlatSqr(p, tmp[i].transform.position);
                if (d < min2) continue;
                if (d < bd) { bd = d; best = tmp[i]; }
            }
            return best;
        }
    }

    /// <summary>Simple pooled projectiles: homing bolts and lobbed shells.</summary>
    public class Projectiles
    {
        class P
        {
            public Transform t; public Vector3 from, to; public float time, dur, arc, dmg, aoe, pierce, knock;
            public Team team; public Unit target, source; public Color c; public float stun;
            public System.Action<Vector3, Unit> onLand;
            public bool quiet;
        }
        readonly List<P> live = new List<P>();
        readonly Stack<P> pool = new Stack<P>();
        readonly Transform root;
        readonly List<Enemy> hits = new List<Enemy>();

        public Projectiles(Transform root) { this.root = root; }

        /// <param name="onLand">Called on arrival with the landing point and the target hit (null for ground shots).</param>
        public void Fire(Vector3 from, Unit target, Vector3 to, float speed, float arc, float dmg, float aoe, Team team, Unit source, Color c, float size = 0.35f, float pierce = 0, float knock = 0, float stun = 0, System.Action<Vector3, Unit> onLand = null, bool quiet = false)
        {
            var p = pool.Count > 0 ? pool.Pop() : new P { t = Prim.Make(PrimitiveType.Sphere, root, Vector3.zero, Vector3.one, c, true, false).transform };
            p.t.gameObject.SetActive(true);
            p.t.GetComponent<Renderer>().sharedMaterial = Mats.Get(c, true);
            p.t.localScale = Vector3.one * size;
            p.from = from; p.to = to; p.target = target; p.time = 0;
            p.dur = Mathf.Max(0.08f, Vector3.Distance(from, to) / Mathf.Max(speed, 0.1f));
            p.arc = arc; p.dmg = dmg; p.aoe = aoe; p.team = team; p.source = source; p.c = c; p.pierce = pierce; p.knock = knock; p.stun = stun;
            p.onLand = onLand; p.quiet = quiet;
            p.t.position = from;
            live.Add(p);
        }

        public void Tick(float dt)
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var p = live[i];
                p.time += dt;
                if (p.target != null && p.target.Alive && p.aoe <= 0) p.to = p.target.Chest;
                float k = Mathf.Clamp01(p.time / p.dur);
                p.t.position = Vector3.Lerp(p.from, p.to, k) + Vector3.up * p.arc * 4f * k * (1 - k);
                if (k < 1f) continue;

                Land(p);
                p.t.gameObject.SetActive(false);
                pool.Push(p);
                live[i] = live[live.Count - 1];
                live.RemoveAt(live.Count - 1);
            }
        }

        void Land(P p)
        {
            var hitTarget = p.target != null && p.target.Alive && p.aoe <= 0 ? p.target : null;
            LandDamage(p);
            p.onLand?.Invoke(p.to, hitTarget);
            p.onLand = null;
        }

        void LandDamage(P p)
        {
            if (p.aoe > 0)
            {
                Fx.Burst(p.to, p.aoe * 0.6f, p.c, 0.3f);
                if (!p.quiet) Sfx.Play(Sfx.I ? Sfx.I.boom : null, 0.5f, 0.08f);
                if (p.aoe >= 2.5f) { Fx.Splat(p.to, p.aoe * 0.8f, new Color(.13f, .1f, .1f)); if (p.team == Team.Player) Juice.Kick(Mathf.Min(0.3f, p.aoe * 0.06f)); } // scorch + kick
                if (p.team == Team.Player)
                {
                    DemonGrid.Query(p.to, p.aoe, hits);
                    for (int j = 0; j < hits.Count; j++)
                    {
                        var e = hits[j];
                        if (p.knock > 0) e.Knock((Geo.Flat(e.Pos - p.to)).normalized * p.knock);
                        if (p.stun > 0) e.Stun(p.stun);
                        e.TakeDamage(p.dmg, p.source, p.pierce);
                    }
                }
                else
                {
                    var pl = Unit.Players;
                    for (int j = pl.Count - 1; j >= 0; j--)
                    {
                        if (j >= pl.Count) continue;
                        var u = pl[j];
                        if (u.Alive && Geo.FlatDist(u.Pos, p.to) <= p.aoe + u.radius) u.TakeDamage(p.dmg, p.source, p.pierce);
                    }
                }
            }
            else if (p.target != null && p.target.Alive)
            {
                p.target.TakeDamage(p.dmg, p.source, p.pierce);
                Fx.Burst(p.to, 0.3f, p.c, 0.12f);
            }
        }
    }
}
