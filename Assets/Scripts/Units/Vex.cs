using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    /// <summary>
    /// Vex: street kid who never misses. Fast and fragile.
    /// Passive Ricochet (every third knife bounces to two more targets), Q Fan of Knives, W Molotov, E Tumble, R Thousand Cuts.
    /// </summary>
    public class Vex : Hero
    {
        static readonly float[] cdMax = { 6f, 12f, 7f, 50f };
        static readonly string[] abilityNames = { "Fan of Knives", "Molotov", "Tumble", "Thousand Cuts" };
        static readonly Color Steel = new Color(.85f, .9f, 1f);

        int knives;
        bool empowered;
        float dashT; Vector3 dashDir;
        float cutsT, cutsTick, spin;
        readonly List<Enemy> ricHits = new List<Enemy>();
        readonly List<Enemy> cutHits = new List<Enemy>();

        public override string DisplayName => "Vex";
        public override string Tagline => "Street kid who never misses. Fast and fragile. Every third knife ricochets to two more demons.";
        public override float[] CdMax => cdMax;
        public override string AbilityName(int i) => abilityNames[i];
        static readonly string[] blurbs =
        {
            "Throw seven knives in a fan down the hill.",
            "Lob a firebomb that leaves a pool of fire on the road.",
            "Dash across the hilltop; your next knife is empowered and ricochets.",
            "A storm of spinning blades shreds every demon near you.",
        };
        public override string AbilityBlurb(int i) => blurbs[i];
        public override float CastRange(int i) => i == 0 ? 14f : i == 1 ? 16f : i == 3 ? CutsR : 8f;
        const float CutsR = 10f;
        public override float WeaponRange => 10f + RangeBonus;
        protected override float WeaponInterval => 0.5f / AttackSpeed;
        protected override bool KitBusy => dashT > 0;
        public override string StatusLine => (empowered ? "<color=#a0e0ff>EMPOWERED</color>" : $"Ricochet in {3 - knives % 3}") + " · " + base.StatusLine;

        protected override void BuildVisual()
        {
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            var hoodie = new Color(.32f, .14f, .38f);
            Prim.Make(PrimitiveType.Capsule, body, new Vector3(0, 0.55f, 0), new Vector3(0.42f, 0.55f, 0.42f), new Color(.18f, .22f, .38f)); // jeans
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 1.3f, 0), new Vector3(0.6f, 0.7f, 0.4f), hoodie);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 1.55f, -0.22f), new Vector3(0.45f, 0.35f, 0.12f), hoodie * 0.8f); // hood
            Prim.Make(PrimitiveType.Sphere, body, new Vector3(0, 1.9f, 0), Vector3.one * 0.42f, new Color(.78f, .58f, .45f));
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 2.02f, 0), new Vector3(0.45f, 0.1f, 0.45f), new Color(.8f, .1f, .1f)); // bandana
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 1.85f, -0.3f), new Vector3(0.12f, 0.4f, 0.12f), new Color(.1f, .05f, .05f)); // ponytail
            Prim.Make(PrimitiveType.Cube, body, new Vector3(-0.38f, 1.2f, 0.1f), new Vector3(0.04f, 0.04f, 0.45f), Steel, true, false).transform.localRotation = Quaternion.Euler(0, 20, 0);
            hand = Prim.Make(PrimitiveType.Cube, body, new Vector3(0.38f, 1.25f, 0.35f), new Vector3(0.05f, 0.05f, 0.5f), Steel, true, false).transform;
        }

        protected override void Shoot(Enemy t)
        {
            knives++;
            bool ricochet = empowered || knives % 3 == 0;
            float dmg = AD * (empowered ? 1.4f + 0.15f * rank[2] : 1f); // Tumble ranks power up the empowered knife
            empowered = false;
            System.Action<Vector3, Unit> onLand = null;
            if (ricochet) onLand = (p, hit) => Ricochet(p, hit, dmg * 0.7f);
            GameManager.I.Proj.Fire(Muzzle, t, t.Chest, 34f, 0.25f, dmg, 0, Team.Player, this, Steel, ricochet ? 0.3f : 0.2f, Pierce, 0, 0, onLand, true);
            Sfx.Play(Sfx.I.whoosh, 0.3f, 0.04f);
        }

        void Ricochet(Vector3 p, Unit from, float dmg)
        {
            DemonGrid.Query(p, 7f, ricHits);
            ricHits.Sort((a, b) => Geo.FlatSqr(a.Pos, p).CompareTo(Geo.FlatSqr(b.Pos, p)));
            int n = 0;
            foreach (var e in ricHits)
            {
                if (e == from) continue;
                GameManager.I.Proj.Fire(p, e, e.Chest, 30f, 0.2f, dmg, 0, Team.Player, this, new Color(.6f, .85f, 1f), 0.22f, Pierce, 0, 0, null, true);
                if (++n >= 2) break;
            }
        }

        protected override bool Cast(int a, Vector3 target)
        {
            var to = Geo.Flat(target - Pos);
            var dir = to.sqrMagnitude > 0.1f ? to.normalized : Geo.Flat(transform.forward).normalized;
            switch (a)
            {
                case 0: // Fan of Knives
                {
                    transform.rotation = Quaternion.LookRotation(dir);
                    float dmg = (25f + 38f * rank[0]) * AP + 0.45f * AD;
                    DemonGrid.Query(Pos, 15f, hits);
                    var done = new HashSet<Enemy>();
                    for (int k = 0; k < 7; k++)
                    {
                        var d = Quaternion.Euler(0, -24f + k * 8f, 0) * dir;
                        var end = Pos + d * 14f;
                        Fx.Tracer(Chest, end + Vector3.up, Steel, 0.09f, 0.12f);
                        int n = 0;
                        foreach (var e in hits)
                        {
                            if (done.Contains(e) || !e.Alive) continue;
                            if (Geo.DistToSegment(e.Pos, Pos, end) > e.radius + 0.6f) continue;
                            done.Add(e);
                            e.TakeDamage(dmg, this, Pierce);
                            if (++n >= 2) break;
                        }
                    }
                    Sfx.Play(Sfx.I.whoosh, 0.8f, 0, 0.12f);
                    return true;
                }
                case 1: // Molotov
                {
                    var p = Reach(target, 16f);
                    float r = 3f + 0.3f * rank[1];
                    float dps = (18f + 24f * rank[1]) * AP + 0.2f * AD;
                    GameManager.I.Proj.Fire(Muzzle, null, p, 16f, 3f, 20f * AP, 2.5f, Team.Player, this, new Color(1f, .5f, .1f), 0.35f, 0, 0, 0,
                        (pt, _) => GameManager.I.Hazards.Add(pt, r, dps, 4f, this));
                    return true;
                }
                case 2: // Tumble: dash, refund a knife (next throw is empowered and instant)
                    dashDir = dir;
                    dashT = 0.22f;
                    atkCd = 0;
                    empowered = true;
                    transform.rotation = Quaternion.LookRotation(dir);
                    Fx.Ring(Pos, 1.5f, new Color(.7f, .5f, 1f), 0.25f);
                    Sfx.Play(Sfx.I.thump, 0.4f);
                    return true;
                default: // Thousand Cuts
                    cutsT = 4f;
                    cutsTick = 0;
                    GameManager.I.Announce("THOUSAND CUTS!", 1.5f);
                    Sfx.Play(Sfx.I.horn, 0.4f);
                    return true;
            }
        }

        protected override void KitTick(float dt)
        {
            if (Dead || Stunned) { dashT = 0; if (Dead) cutsT = 0; }
            if (dashT > 0)
            {
                dashT -= dt;
                SetPosition(Pos + dashDir * 28f * dt);
                Fx.Burst(Chest, 0.35f, new Color(.6f, .4f, .9f), 0.15f);
            }
            if (cutsT > 0)
            {
                cutsT -= dt;
                spin += dt * 900f;
                for (int k = 0; k < 6; k++)
                {
                    var rot = Quaternion.Euler(0, spin + k * 60f, 0);
                    var f = rot * Vector3.forward;
                    Fx.Tracer(Chest + f * 1.2f, Chest + f * CutsR + Vector3.down * 3f, Steel, 0.1f, 0.04f);
                }
                cutsTick -= dt;
                if (cutsTick <= 0)
                {
                    cutsTick = 0.2f;
                    float dmg = (15f + 30f * rank[3]) * AP + 0.25f * AD;
                    DemonGrid.Query(Pos, CutsR, cutHits);
                    foreach (var e in cutHits) e.TakeDamage(dmg, this, Pierce);
                    if (cutHits.Count > 0) Sfx.Play(Sfx.I.hit, 0.4f);
                }
            }
        }
    }
}
