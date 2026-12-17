using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    /// <summary>Gunny: retired gunnery sergeant. Passive Old Habits, Q Weapon Swap, W Field Turret, E Frag Out, R Danger Close.</summary>
    public class Gunny : Hero
    {
        static readonly float[] cdMax = { 1.5f, 18f, 9f, 60f };
        static readonly string[] abilityNames = { "Weapon Swap", "Field Turret", "Frag Out", "Danger Close" };
        public static readonly string[] WeaponNames = { "Shotgun", "Rifle", "LMG" };
        public int weapon = 1;
        readonly List<(float t, Vector3 p)> strikes = new List<(float, Vector3)>();

        public override string DisplayName => "Gunny";
        public override string Tagline => "Retired gunnery sergeant. Turrets near him fire 15% faster. Easiest for learning to build.";
        public override float[] CdMax => cdMax;
        public override string AbilityName(int i) => abilityNames[i];
        static readonly string[] blurbs =
        {
            "Cycle Shotgun (wide cone), Rifle (long reach) and LMG (bullet hose).",
            "Drop a temporary auto-turret next to you on the hilltop.",
            "Lob a frag grenade down the hill: big blast, knocks demons back.",
            "Call in an artillery barrage on a stretch of road.",
        };
        public override string AbilityBlurb(int i) => blurbs[i];
        public override float CastRange(int i) => i == 2 ? 16f : i == 3 ? 24f : 12f;
        public override float WeaponRange => (weapon == 0 ? 6.5f : weapon == 1 ? 11f : 9f) + RangeBonus;
        protected override float WeaponInterval => (weapon == 0 ? 0.85f : weapon == 1 ? 0.5f : 0.11f) / AttackSpeed;
        protected override float MoveMult => weapon == 2 ? 0.8f : 1f;
        float WeaponDmg => AD * (weapon == 0 ? 1.1f : weapon == 1 ? 1f : 0.38f) * (1f + 0.1f * rank[0]); // +10% per Weapon Swap rank
        public override string StatusLine => $"{WeaponNames[weapon]} · " + base.StatusLine;

        public override float TurretRateBonus(Building b) =>
            Geo.FlatDist(Pos, b.Pos) < def.passiveRadius ? def.passiveFireRate : 0f;

        protected override void BuildVisual()
        {
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            Prim.Make(PrimitiveType.Capsule, body, new Vector3(0, 0.55f, 0), new Vector3(0.55f, 0.55f, 0.55f), new Color(.25f, .3f, .2f)); // khaki pants
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 1.35f, 0), new Vector3(0.8f, 0.75f, 0.5f), new Color(.1f, .65f, .7f)); // hawaiian shirt
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0.15f, 1.45f, 0.26f), new Vector3(0.18f, 0.18f, 0.02f), new Color(1f, .45f, .6f)); // flower
            Prim.Make(PrimitiveType.Cube, body, new Vector3(-0.2f, 1.2f, 0.26f), new Vector3(0.16f, 0.16f, 0.02f), new Color(1f, .85f, .2f));
            Prim.Make(PrimitiveType.Sphere, body, new Vector3(0, 2.0f, 0), Vector3.one * 0.5f, new Color(.85f, .65f, .5f));
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 1.92f, 0.24f), new Vector3(0.3f, 0.07f, 0.06f), new Color(.85f, .85f, .85f)); // moustache
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 2.2f, 0), new Vector3(0.55f, 0.12f, 0.55f), new Color(.2f, .25f, .15f)); // cap
            hand = Prim.Make(PrimitiveType.Cube, body, new Vector3(0.3f, 1.3f, 0.55f), new Vector3(0.12f, 0.15f, 1f), new Color(.1f, .1f, .1f)).transform;
        }

        protected override void Shoot(Enemy t)
        {
            var col = new Color(1f, .9f, .5f);
            if (weapon == 0)
            {
                var dir = Geo.Flat(t.Pos - Pos).normalized;
                DemonGrid.Query(Pos, WeaponRange, hits);
                int n = 0;
                for (int i = 0; i < hits.Count && n < 6; i++)
                {
                    var to = Geo.Flat(hits[i].Pos - Pos);
                    if (to.sqrMagnitude > 0.01f && Vector3.Angle(dir, to) > 28f) continue;
                    hits[i].Knock(to.normalized * 0.4f);
                    hits[i].TakeDamage(WeaponDmg, this, Pierce);
                    Fx.Tracer(Muzzle, hits[i].Chest, col, 0.06f);
                    n++;
                }
                Sfx.Play(Sfx.I.boom, 0.25f, 0.1f);
            }
            else
            {
                Fx.Tracer(Muzzle, t.Chest, col, weapon == 1 ? 0.1f : 0.06f);
                t.TakeDamage(WeaponDmg, this, Pierce);
                Sfx.Play(weapon == 1 ? Sfx.I.snipe : Sfx.I.shot, weapon == 1 ? 0.3f : 0.2f, 0.05f);
            }
        }

        protected override bool Cast(int a, Vector3 target)
        {
            var to = Geo.Flat(target - Pos);
            switch (a)
            {
                case 0: // Weapon Swap
                    weapon = (weapon + 1) % 3;
                    Recalc();
                    GameManager.I.Announce(WeaponNames[weapon], 0.8f);
                    Sfx.Play(Sfx.I.build, 0.4f);
                    return true;
                case 1: // Field Turret
                {
                    var p = ClampMap(Pos + Vector3.ClampMagnitude(to, 4f));
                    var b = Building.Create(GameManager.I.Cfg.Building("fieldturret"), p, null, GameManager.I.transform);
                    b.temporary = true; b.lifetime = 10f + 3f * rank[1];
                    b.damageMult = (0.75f + 0.35f * rank[1]) * AP;
                    b.maxHp = b.hp = 150 + 110 * rank[1];
                    Fx.Ring(p, 2f, new Color(1f, .8f, .2f), 0.3f);
                    Sfx.Play(Sfx.I.build, 0.6f);
                    return true;
                }
                case 2: // Frag Out
                {
                    var p = Reach(target, 16f);
                    float dmg = (40f + 55f * rank[2]) * AP + 0.6f * AD;
                    GameManager.I.Proj.Fire(Muzzle, null, p, 18f, 2.5f, dmg, 4f, Team.Player, this, new Color(.4f, .5f, .3f), 0.3f, 0, 3.5f, 0.4f);
                    return true;
                }
                default: // Danger Close
                {
                    var p = Reach(target, 24f);
                    int shells = 8 + 5 * (rank[3] - 1);
                    for (int i = 0; i < shells; i++)
                    {
                        var r = Random.insideUnitCircle * 7f;
                        var sp = p + new Vector3(r.x, 0, r.y); sp.y = Geo.Ground(sp);
                        strikes.Add((0.6f + i * 0.22f, sp));
                    }
                    Fx.Ring(p, 7f, new Color(1f, .2f, .1f), 1.5f);
                    GameManager.I.Announce("DANGER CLOSE!", 1.5f);
                    Sfx.Play(Sfx.I.horn, 0.5f);
                    return true;
                }
            }
        }

        protected override void KitTick(float dt)
        {
            for (int i = strikes.Count - 1; i >= 0; i--)
            {
                var s = strikes[i];
                s.t -= dt;
                if (s.t <= 0)
                {
                    float dmg = (80f + 100f * rank[3]) * AP + 0.6f * AD;
                    GameManager.I.Proj.Fire(s.p + new Vector3(3, 35, 3), null, s.p, 60f, 0, dmg, 3.2f, Team.Player, this, new Color(1f, .6f, .2f), 0.5f, 0.3f, 1.5f, 0.3f);
                    strikes.RemoveAt(i);
                }
                else strikes[i] = s;
            }
        }
    }
}
