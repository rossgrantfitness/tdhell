using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    /// <summary>Ground hazards that damage demons over time (Vex's Molotov). Kept generic for future fire/gas traps.</summary>
    public class Hazards
    {
        class Zone { public Vector3 p; public float r, dps, t, tick; public Unit src; public Transform vis; }
        readonly List<Zone> zones = new List<Zone>();
        readonly List<Enemy> hits = new List<Enemy>();
        readonly Transform root;

        public Hazards(Transform root) { this.root = root; }

        public void Add(Vector3 p, float radius, float dps, float duration, Unit source)
        {
            p.y = Geo.Ground(p);
            var vis = Prim.Make(PrimitiveType.Cylinder, root, p + Vector3.up * 0.06f, new Vector3(radius * 2, 0.02f, radius * 2), new Color(1f, .38f, .05f), true, false).transform;
            zones.Add(new Zone { p = p, r = radius, dps = dps, t = duration, src = source, vis = vis });
            Sfx.Play(Sfx.I.boom, 0.5f);
        }

        public void Tick(float dt)
        {
            for (int i = zones.Count - 1; i >= 0; i--)
            {
                var z = zones[i];
                z.t -= dt;
                z.tick -= dt;
                if (z.tick <= 0)
                {
                    z.tick = 0.25f;
                    DemonGrid.Query(z.p, z.r, hits);
                    foreach (var e in hits) { e.Slow(0.2f, 0.5f); e.TakeDamage(z.dps * 0.25f, z.src); }
                }
                if (Random.value < dt * 12f)
                {
                    var o = Random.insideUnitCircle * z.r;
                    Fx.Burst(z.p + new Vector3(o.x, 0.4f, o.y), Random.Range(0.4f, 0.9f), new Color(1f, Random.Range(.3f, .7f), .05f), 0.3f);
                }
                if (z.t <= 0)
                {
                    Object.Destroy(z.vis.gameObject);
                    zones.RemoveAt(i);
                }
            }
        }
    }
}
