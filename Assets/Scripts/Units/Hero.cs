using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TDFH
{
    /// <summary>Gunny: retired gunnery sergeant. Passive Old Habits, Q Weapon Swap, W Field Turret, E Frag Out, R Danger Close.</summary>
    public class Hero : Unit
    {
        public static Hero I;
        public HeroDef def;

        public int level = 1;
        public float xp;
        public readonly int[] rank = { 1, 1, 1, 0 };
        public readonly float[] cd = new float[4];
        public readonly float[] cdMax = { 1.5f, 18f, 9f, 60f };
        public static readonly string[] AbilityNames = { "Weapon Swap", "Field Turret", "Frag Out", "Danger Close" };
        public static readonly string[] WeaponNames = { "Shotgun", "Rifle", "LMG" };
        public int weapon = 1;
        public bool ascended;
        public readonly List<ItemDef> items = new List<ItemDef>();

        public bool Dead => hp <= 0;
        public float respawnT;
        public bool attackMovePending;

        // derived stats
        public float AD, AttackSpeed, MoveSpeed, Regen, CdMult, AP, RangeBonus, Pierce;

        Vector3 dest; bool moving, attackMove;
        Enemy forcedTarget;
        float atkCd, retarget;
        Enemy autoTarget;
        Transform body, gun;
        float bob;
        readonly List<(float t, Vector3 p)> strikes = new List<(float, Vector3)>();
        readonly List<Enemy> hits = new List<Enemy>();

        public float XpToNext => def.xpBase + def.xpGrowth * level;
        public float WeaponRange => (weapon == 0 ? 6.5f : weapon == 1 ? 11f : 9f) + RangeBonus;
        float WeaponInterval => (weapon == 0 ? 0.85f : weapon == 1 ? 0.5f : 0.11f) / AttackSpeed;
        float WeaponDmg => AD * (weapon == 0 ? 1.1f : weapon == 1 ? 1f : 0.38f) * (1f + 0.06f * (rank[0] - 1));

        public static Hero Create(HeroDef def, Vector3 pos, Transform parent)
        {
            var go = new GameObject("Gunny");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var h = go.AddComponent<Hero>();
            I = h;
            h.def = def; h.team = Team.Player; h.radius = 0.5f; h.barHeight = 2.4f;
            h.dest = pos;
            h.BuildVisual();
            h.Recalc();
            h.hp = h.maxHp;
            h.RegisterPlayer();
            return h;
        }

        void BuildVisual()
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
            gun = Prim.Make(PrimitiveType.Cube, body, new Vector3(0.3f, 1.3f, 0.55f), new Vector3(0.12f, 0.15f, 1f), new Color(.1f, .1f, .1f)).transform;
            Prim.Make(PrimitiveType.Cylinder, transform, new Vector3(0, 0.03f, 0), new Vector3(1.6f, 0.01f, 1.6f), new Color(.2f, .8f, .9f), true, false);
        }

        public void Recalc()
        {
            float hpFrac = maxHp > 0 ? hp / maxHp : 1;
            float iad = 0, ias = 0, imv = 0, iar = 0, ihp = 0, irg = 0, iha = 0, iap = 0, irn = 0, ipi = 0;
            foreach (var it in items) { iad += it.ad; ias += it.attackSpeed; imv += it.move; iar += it.armor; ihp += it.hp; irg += it.regen; iha += it.haste; iap += it.abilityPower; irn += it.range; ipi += it.pierce; }
            maxHp = def.baseHp + def.hpPerLevel * (level - 1) + ihp;
            AD = (def.baseAd + def.adPerLevel * (level - 1) + iad) * (ascended ? 1.5f : 1f) * GameManager.I.HeroDmgMult;
            AttackSpeed = 1f + ias + level * 0.004f;
            MoveSpeed = (def.moveSpeed + imv) * (weapon == 2 ? 0.8f : 1f);
            armor = Mathf.Min(0.75f, def.armor + iar);
            Regen = def.regen + irg + level * 0.1f;
            CdMult = 100f / (100f + iha) * (ascended ? 0.7f : 1f);
            AP = 1f + iap;
            RangeBonus = irn;
            Pierce = ipi;
            if (hp > 0) hp = maxHp * hpFrac;
        }

        public void AddXp(float amount)
        {
            if (level >= 100) return;
            xp += amount;
            while (xp >= XpToNext && level < 100)
            {
                xp -= XpToNext;
                level++;
                OnLevelUp();
            }
        }

        void OnLevelUp()
        {
            if (level % 5 == 0)
            {
                if (level == 25 || level == 50 || level == 75) rank[3]++;
                else
                {
                    // Rank up the lowest ability, preferring W, then E, then Q.
                    int lo = Mathf.Min(rank[0], Mathf.Min(rank[1], rank[2]));
                    int best = rank[1] == lo ? 1 : rank[2] == lo ? 2 : 0;
                    rank[best] = Mathf.Min(rank[best] + 1, 8);
                }
            }
            if (level == 100) { ascended = true; GameManager.I.Announce("ASCENDED!", 3f); Fx.Ring(Pos, 12f, new Color(1f, .9f, .4f), 1.2f); }
            Recalc();
            Heal(maxHp * 0.1f);
            Fx.Ring(Pos, 3f, new Color(.4f, .9f, 1f), 0.6f);
            Fx.Burst(Pos + Vector3.up * 1.2f, 1.2f, new Color(.5f, .95f, 1f), 0.4f);
            Sfx.Play(Sfx.I.levelUp, 0.6f, 0.15f);
            if (level == 25) GameManager.I.Announce("ULTIMATE UNLOCKED: Danger Close (R)", 3f);
        }

        public bool CanBuy(ItemDef it) => items.Count < 6 && GameManager.I.Gold >= it.cost;
        public void Buy(ItemDef it)
        {
            if (!CanBuy(it)) return;
            GameManager.I.Gold -= it.cost;
            items.Add(it);
            Recalc();
            Sfx.Play(Sfx.I.build, 0.5f);
        }

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null || !gm.InMatch || Time.timeScale == 0) return;
            float dt = Time.deltaTime;
            for (int i = 0; i < 4; i++) if (cd[i] > 0) cd[i] -= dt;
            if (hitFlash > 0) hitFlash -= dt;
            TickStrikes(dt);

            if (Dead)
            {
                respawnT -= dt;
                if (respawnT <= 0) Respawn();
                return;
            }
            Heal(Regen * dt);

            bool uiBlocked = HUD.PointerOverUI();
            HandleInput(uiBlocked);
            TickCombatAndMove(dt);
        }

        void HandleInput(bool uiBlocked)
        {
            bool ground = Inp.MouseGround(out var mp);
            bool mouseOk = !uiBlocked && ground;

            // Mouse + keyboard
            if (Inp.Down(Key.A)) attackMovePending = true;
            if (Inp.Down(Key.S)) { moving = false; attackMove = false; forcedTarget = null; }
            if (mouseOk && Inp.RightClick)
            {
                attackMovePending = false;
                var e = DemonGrid.Nearest(mp, 1.6f);
                if (e != null) { forcedTarget = e; moving = false; attackMove = false; }
                else { dest = mp; moving = true; attackMove = false; forcedTarget = null; Fx.Ring(mp, 0.6f, new Color(.3f, 1f, .4f), 0.25f); }
            }
            else if (mouseOk && Inp.RightHeld && !attackMovePending && forcedTarget == null)
            {
                dest = mp; moving = true;
            }
            if (mouseOk && attackMovePending && Inp.LeftClick)
            {
                attackMovePending = false;
                dest = mp; moving = true; attackMove = true; forcedTarget = null;
                Fx.Ring(mp, 0.6f, new Color(1f, .3f, .2f), 0.25f);
                GameManager.I.ConsumeLeftClick = true;
            }
            if (Inp.Down(Key.Escape)) attackMovePending = false;

            if (Inp.Down(Key.Q)) Cast(0, mp);
            if (Inp.Down(Key.W)) Cast(1, mp);
            if (Inp.Down(Key.E)) Cast(2, mp);
            if (Inp.Down(Key.R)) Cast(3, mp);

            // Gamepad
            var stick = Inp.LStick;
            if (stick.sqrMagnitude > 0.04f)
            {
                var cam = Camera.main.transform;
                var f = Geo.Flat(cam.forward).normalized; var r = Geo.Flat(cam.right).normalized;
                var dir = (f * stick.y + r * stick.x);
                dest = Pos + dir.normalized * 2f; moving = true; attackMove = false; forcedTarget = null;
            }
            else if (padMoved) moving = false; // stick released: stop
            padMoved = stick.sqrMagnitude > 0.04f;

            if (Inp.Pad != null && Inp.Pad.rightTrigger.isPressed)
            {
                var e = DemonGrid.Nearest(Pos, WeaponRange + 3f);
                if (e != null) { forcedTarget = e; moving = false; }
            }
            if (Inp.PadDown(p => p.buttonWest)) Cast(0, PadAim(6));
            if (Inp.PadDown(p => p.buttonNorth)) Cast(1, PadAim(4));
            if (Inp.PadDown(p => p.buttonEast)) Cast(2, PadAim(9));
            if (Inp.PadDown(p => p.rightShoulder)) Cast(3, PadAim(12));
        }
        bool padMoved;

        Vector3 PadAim(float range)
        {
            var e = DemonGrid.Nearest(Pos, range);
            return e != null ? e.Pos : Pos + transform.forward * Mathf.Min(range, 5f);
        }

        void TickCombatAndMove(float dt)
        {
            atkCd -= dt;
            var pos = transform.position;
            Enemy shootAt = null;

            if (forcedTarget != null && !forcedTarget.Alive) forcedTarget = null;
            if (forcedTarget != null)
            {
                float d = Geo.FlatDist(pos, forcedTarget.Pos) - forcedTarget.radius;
                if (d <= WeaponRange) shootAt = forcedTarget;
                else MoveToward(forcedTarget.Pos, dt);
            }
            else
            {
                if (!moving || attackMove)
                {
                    retarget -= dt;
                    if (retarget <= 0 || autoTarget == null || !autoTarget.Alive || Geo.FlatDist(autoTarget.Pos, pos) > WeaponRange + autoTarget.radius)
                    {
                        retarget = 0.15f;
                        autoTarget = DemonGrid.Nearest(pos, WeaponRange);
                    }
                    if (autoTarget != null) shootAt = autoTarget;
                }
                if (moving && shootAt == null)
                {
                    if (Geo.FlatDist(pos, dest) < 0.3f) { moving = false; attackMove = false; }
                    else MoveToward(dest, dt);
                }
            }

            if (shootAt != null)
            {
                Face(shootAt.Pos - pos, dt);
                if (atkCd <= 0) { atkCd = WeaponInterval; Shoot(shootAt); }
            }
            body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(bob)) * 0.08f, 0);
        }

        void MoveToward(Vector3 p, float dt)
        {
            var pos = transform.position;
            var dir = Geo.Flat(p - pos);
            float m = dir.magnitude;
            if (m < 0.01f) return;
            dir /= m;
            pos += dir * Mathf.Min(m, MoveSpeed * dt);
            pos.x = Mathf.Clamp(pos.x, -75, 75); pos.z = Mathf.Clamp(pos.z, -48, 48); pos.y = 0;
            transform.position = pos;
            Face(dir, dt);
            bob += dt * 12f;
        }

        void Face(Vector3 d, float dt)
        {
            d.y = 0;
            if (d.sqrMagnitude > 0.001f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), dt * 16f);
        }

        Vector3 Muzzle => gun.position + gun.forward * 0.55f;

        void Shoot(Enemy t)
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

        void Cast(int a, Vector3 target)
        {
            if (Dead || cd[a] > 0) return;
            if (a == 3 && rank[3] == 0) { GameManager.I.Announce("Danger Close unlocks at level 25", 1.5f); return; }
            var to = Geo.Flat(target - Pos);
            switch (a)
            {
                case 0: // Weapon Swap
                    weapon = (weapon + 1) % 3;
                    Recalc();
                    GameManager.I.Announce(WeaponNames[weapon], 0.8f);
                    Sfx.Play(Sfx.I.build, 0.4f);
                    break;
                case 1: // Field Turret
                {
                    var p = Pos + Vector3.ClampMagnitude(to, 4f);
                    var b = Building.Create(GameManager.I.Cfg.Building("fieldturret"), p, null, GameManager.I.transform);
                    b.temporary = true; b.lifetime = 12f + 3f * rank[1];
                    b.damageMult = (1f + 0.3f * (rank[1] - 1)) * AP;
                    b.maxHp = b.hp = 200 + 60 * rank[1];
                    Fx.Ring(p, 2f, new Color(1f, .8f, .2f), 0.3f);
                    Sfx.Play(Sfx.I.build, 0.6f);
                    break;
                }
                case 2: // Frag Out
                {
                    var p = Pos + Vector3.ClampMagnitude(to, 10f);
                    float dmg = (60f + 35f * rank[2]) * AP + 0.5f * AD;
                    GameManager.I.Proj.Fire(Muzzle, null, p, 18f, 2.5f, dmg, 4f, Team.Player, this, new Color(.4f, .5f, .3f), 0.3f, 0, 3.5f, 0.4f);
                    break;
                }
                case 3: // Danger Close
                {
                    var p = Pos + Vector3.ClampMagnitude(to, 16f);
                    int shells = 8 + 4 * (rank[3] - 1);
                    for (int i = 0; i < shells; i++)
                    {
                        var r = Random.insideUnitCircle * 7f;
                        strikes.Add((0.6f + i * 0.22f, p + new Vector3(r.x, 0, r.y)));
                    }
                    Fx.Ring(p, 7f, new Color(1f, .2f, .1f), 1.5f);
                    GameManager.I.Announce("DANGER CLOSE!", 1.5f);
                    Sfx.Play(Sfx.I.horn, 0.5f);
                    break;
                }
            }
            cd[a] = cdMax[a] * CdMult;
        }

        void TickStrikes(float dt)
        {
            for (int i = strikes.Count - 1; i >= 0; i--)
            {
                var s = strikes[i];
                s.t -= dt;
                if (s.t <= 0)
                {
                    float dmg = (90f + 60f * rank[3]) * AP + 0.6f * AD;
                    GameManager.I.Proj.Fire(s.p + new Vector3(3, 35, 3), null, s.p, 60f, 0, dmg, 3.2f, Team.Player, this, new Color(1f, .6f, .2f), 0.5f, 0.3f, 1.5f, 0.3f);
                    strikes.RemoveAt(i);
                }
                else strikes[i] = s;
            }
        }

        protected override void Die(Unit killer)
        {
            respawnT = def.respawnBase + def.respawnPerLevel * level;
            body.gameObject.SetActive(false);
            moving = false; forcedTarget = null;
            Fx.Burst(Chest, 1.2f, new Color(.6f, .05f, .05f), 0.4f);
            GameManager.I.Announce("Gunny is down!", 2f);
        }

        void Respawn()
        {
            var p = GameManager.I.Cfg.corePos + new Vector3(5, 0, 0);
            transform.position = p; dest = p;
            hp = maxHp;
            body.gameObject.SetActive(true);
            Fx.Ring(p, 3f, new Color(.4f, .9f, 1f), 0.5f);
        }
    }
}
