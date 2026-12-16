using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TDFH
{
    /// <summary>
    /// Shared hero logic: movement, auto-attack targeting, leveling 1-18 with skill points, items, input (mouse + gamepad), death/respawn,
    /// and crowd control from bosses. Each hero subclass supplies its visuals, basic attack and Q/W/E/R kit.
    /// </summary>
    public abstract class Hero : Unit
    {
        public static Hero I;
        public HeroDef def;

        public const int MaxLevel = 18;
        public int level = 1;
        public float xp;
        /// <summary>Unspent skill points: one per level, spent on an ability rank (Ctrl + ability key, or the + on the HUD).</summary>
        public int skillPoints = 1;
        public readonly int[] rank = { 0, 0, 0, 0 };
        public readonly float[] cd = new float[4];
        public bool ascended;
        public readonly List<ItemDef> items = new List<ItemDef>();

        public bool Dead => hp <= 0;
        public float respawnT;
        public bool attackMovePending;

        // derived stats
        public float AD, AttackSpeed, MoveSpeed, Regen, CdMult, AP, RangeBonus, Pierce;

        protected Vector3 dest; protected bool moving, attackMove;
        protected Enemy forcedTarget;
        protected float atkCd, retarget;
        protected Enemy autoTarget;
        protected Transform body, hand;
        protected float bob;
        protected float stunT;
        protected readonly List<Enemy> hits = new List<Enemy>();
        bool padMoved;
        Transform marker;

        // Twin-stick (WASD + mouse aim) state
        Vector3 strafeDir, aim;
        bool hasAim;
        static bool TwinStick => GameManager.I != null && GameManager.I.Meta.controlScheme == 1;
        static readonly string[] MobaKeys = { "Q", "W", "E", "R" }, TwinKeys = { "Q", "E", "F", "R" };
        /// <summary>Ability key labels for the current control scheme.</summary>
        public static string[] KeyNames => TwinStick ? TwinKeys : MobaKeys;

        // ---- per-hero kit ----
        public abstract string DisplayName { get; }
        public abstract string Tagline { get; }
        public abstract float[] CdMax { get; }
        public abstract string AbilityName(int i);
        public abstract float WeaponRange { get; }
        protected abstract float WeaponInterval { get; }
        protected virtual float MoveMult => 1f;
        public virtual string StatusLine => $"AD {AD:0} · Armor {armor * 100:0}% · Rng {WeaponRange:0}";
        /// <summary>Extra fire rate this hero gives a turret (Gunny's Old Habits).</summary>
        public virtual float TurretRateBonus(Building b) => 0f;
        protected abstract void BuildVisual();
        protected abstract void Shoot(Enemy t);
        protected abstract bool Cast(int a, Vector3 target);
        /// <summary>Ability timers that run every frame, even while stunned or dead.</summary>
        protected virtual void KitTick(float dt) { }
        /// <summary>True while the kit owns movement (dashes).</summary>
        protected virtual bool KitBusy => false;

        public float XpToNext => def.xpBase + def.xpGrowth * (level - 1);
        public static int MaxRank(int a) => a == 3 ? 3 : 5;
        /// <summary>Hero level needed for rank r (1-based) of ability a: basics at 1/3/5/7/9, the ultimate at 6/11/16.</summary>
        public static int LevelFor(int a, int r) => a == 3 ? (r == 1 ? 6 : r == 2 ? 11 : 16) : 2 * r - 1;
        public bool CanRankUp(int a) => skillPoints > 0 && rank[a] < MaxRank(a) && level >= LevelFor(a, rank[a] + 1);
        /// <summary>Cooldown at the current rank: each basic rank past the first takes 6% off, each ultimate rank 15%.</summary>
        public float CdTotal(int a) => CdMax[a] * CdMult * (1f - (a == 3 ? 0.15f : 0.06f) * Mathf.Max(0, rank[a] - 1));

        public static Vector3 ClampMap(Vector3 p)
        {
            float h = GameManager.MapHalf;
            p.x = Mathf.Clamp(p.x, -h, h); p.z = Mathf.Clamp(p.z, -h, h); p.y = 0;
            return p;
        }
        public bool Stunned => stunT > 0;

        public static Hero Create(int kind, GameConfig cfg, Vector3 pos, Transform parent)
        {
            var go = new GameObject("Hero");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Hero h = kind == 1 ? go.AddComponent<Vex>() : (Hero)go.AddComponent<Gunny>();
            go.name = h.DisplayName;
            I = h;
            h.def = kind == 1 ? cfg.vex : cfg.hero;
            h.team = Team.Player; h.radius = 0.5f; h.barHeight = 2.4f;
            h.dest = pos;
            h.BuildVisual();
            // Dashed glowing ring under the hero so you can always find them in the horde.
            h.marker = new GameObject("Marker").transform;
            h.marker.SetParent(go.transform, false);
            for (int k = 0; k < 10; k++)
            {
                float a = k * 36f;
                var seg = Prim.Make(PrimitiveType.Cube, h.marker, Quaternion.Euler(0, a, 0) * new Vector3(0, 0.06f, 1.15f), new Vector3(0.42f, 0.05f, 0.12f), new Color(.25f, .95f, 1f), true, false);
                seg.transform.localRotation = Quaternion.Euler(0, a, 0);
            }
            h.Recalc();
            h.hp = h.maxHp;
            h.RegisterPlayer();
            return h;
        }

        public void Recalc()
        {
            float hpFrac = maxHp > 0 ? hp / maxHp : 1;
            float iad = 0, ias = 0, imv = 0, iar = 0, ihp = 0, irg = 0, iha = 0, iap = 0, irn = 0, ipi = 0;
            foreach (var it in items) { iad += it.ad; ias += it.attackSpeed; imv += it.move; iar += it.armor; ihp += it.hp; irg += it.regen; iha += it.haste; iap += it.abilityPower; irn += it.range; ipi += it.pierce; }
            // Every level is a real jump: big HP and damage gains, faster attacks, tougher skin, stronger abilities.
            float L = level - 1;
            maxHp = def.baseHp + def.hpPerLevel * L + ihp;
            AD = (def.baseAd + def.adPerLevel * L + iad) * (ascended ? 1.3f : 1f) * GameManager.I.HeroDmgMult;
            AttackSpeed = 1f + ias + 0.03f * L;
            MoveSpeed = (def.moveSpeed + imv + 0.05f * L) * MoveMult;
            armor = Mathf.Min(0.75f, def.armor + iar + 0.012f * L);
            Regen = def.regen + irg + 0.6f * L;
            CdMult = 100f / (100f + iha) * (ascended ? 0.8f : 1f);
            AP = 1f + iap + 0.04f * L;
            // The hero visibly grows with level (about +40% at 18).
            if (body != null) body.localScale = Vector3.one * (1f + 0.024f * L);
            RangeBonus = irn;
            Pierce = ipi;
            if (hp > 0) hp = maxHp * hpFrac;
        }

        public void AddXp(float amount)
        {
            if (level >= MaxLevel) return;
            xp += amount;
            while (xp >= XpToNext && level < MaxLevel)
            {
                xp -= XpToNext;
                level++;
                OnLevelUp();
            }
        }

        readonly List<Enemy> waveHits = new List<Enemy>();

        void OnLevelUp()
        {
            skillPoints++;
            float oldHp = maxHp, oldAd = AD;
            if (level == MaxLevel) ascended = true;
            Recalc();
            Heal(maxHp * 0.3f);
            // Level-up shockwave: blasts back and hurts everything nearby, so every level lands as a power spike.
            if (!Dead)
            {
                float r = 6.5f + 0.15f * level;
                DemonGrid.Query(Pos, r, waveHits);
                for (int i = 0; i < waveHits.Count; i++)
                {
                    var e = waveHits[i];
                    e.Knock(Geo.Flat(e.Pos - Pos).normalized * 3f);
                    e.TakeDamage(80f + 30f * level, this);
                }
                Fx.Ring(Pos, r, new Color(.45f, .95f, 1f), 0.7f);
                Fx.Ring(Pos, r * 0.6f, new Color(1f, .9f, .4f), 0.5f);
                Fx.Burst(Pos + Vector3.up * 1.2f, 2.5f, new Color(.5f, .95f, 1f), 0.5f);
                Juice.Kick(0.3f, 0.06f);
                CameraRig.I?.Shake(0.35f);
                DamageNumbers.Word(Pos + Vector3.up * 3.6f, new Color(.45f, .95f, 1f), 46, $"LEVEL {level}!");
                DamageNumbers.Word(Pos + Vector3.up * 2.4f, new Color(.7f, 1f, .7f), 24, $"+{maxHp - oldHp:0} HP  +{AD - oldAd:0} DMG");
            }
            Sfx.Play(Sfx.I.levelUp, 1f, 0.05f);
            if (level == MaxLevel) { GameManager.I.Announce("LEVEL 18: ASCENDED!", 3f); Fx.Ring(Pos, 12f, new Color(1f, .9f, .4f), 1.2f); }
            else if (level == 6 || level == 11 || level == 16) GameManager.I.Announce($"LEVEL {level}: ULTIMATE RANK READY (Ctrl + {KeyNames[3]})", 3f);
            else GameManager.I.Announce($"LEVEL {level}: SKILL POINT (Ctrl + ability, or click +)", 2f);
        }

        /// <summary>Spends a skill point on ability a. Public so the HUD and the autotest bot can use it.</summary>
        public bool RankUp(int a)
        {
            if (!CanRankUp(a)) return false;
            rank[a]++;
            skillPoints--;
            Recalc();
            Fx.Ring(Pos, 2.5f, new Color(1f, .8f, .3f), 0.4f);
            DamageNumbers.Word(Pos + Vector3.up * 3f, new Color(1f, .8f, .3f), 30, $"{AbilityName(a).ToUpper()} {rank[a]}");
            Sfx.Play(Sfx.I.build, 0.6f);
            return true;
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

        // ---- crowd control (bosses) ----
        public void Stun(float t) { if (Dead) return; stunT = Mathf.Max(stunT, t); moving = false; forcedTarget = null; }
        /// <summary>Attack-move order, as a player would give with A + click (used by the autotest bot).</summary>
        public void Order(Vector3 p)
        {
            if (Dead || Stunned) return;
            dest = ClampMap(p);
            moving = true; attackMove = true; forcedTarget = null;
        }

        public void SetPosition(Vector3 p)
        {
            p = ClampMap(p);
            transform.position = p; dest = p;
        }

        public override void TakeDamage(float dmg, Unit source, float pierce = 0f)
        {
            if (hp <= 0f) return;
            float before = hp;
            base.TakeDamage(dmg, source, pierce);
            float dealt = before - Mathf.Max(hp, 0f);
            if (dealt >= maxHp * 0.08f)
            {
                Juice.Kick(0.18f, 0.04f);
                DamageNumbers.Add(this, dealt, DamageNumbers.Hurt, 26);
                Sfx.Play(Sfx.I.hit, 0.6f, 0.1f);
            }
        }

        void Update()
        {
            var gm = GameManager.I;
            if (marker != null) marker.Rotate(0, 50f * Time.deltaTime, 0, Space.World);
            if (gm == null || !gm.InMatch || Time.timeScale == 0) return;
            float dt = Time.deltaTime;
            for (int i = 0; i < 4; i++) if (cd[i] > 0) cd[i] -= dt;
            if (hitFlash > 0) hitFlash -= dt;
            KitTick(dt);

            if (Dead)
            {
                respawnT -= dt;
                if (respawnT <= 0) Respawn();
                return;
            }
            Heal(Regen * dt);

            if (stunT > 0)
            {
                stunT -= dt;
                body.localRotation = Quaternion.Euler(0, Time.time * 720f, 0);
                return;
            }
            body.localRotation = Quaternion.identity;

            HandleInput(HUD.PointerOverUI());
            if (!KitBusy) TickCombatAndMove(dt);
        }

        void HandleInput(bool uiBlocked)
        {
            bool ground = Inp.MouseGround(out var mp);
            bool mouseOk = !uiBlocked && ground;
            strafeDir = Vector3.zero;
            hasAim = ground; aim = mp;

            if (TwinStick)
            {
                // WASD moves relative to the camera; the hero fires on the move at the demon nearest the cursor.
                Vector2 k = Vector2.zero;
                if (Inp.Held(Key.W)) k.y += 1;
                if (Inp.Held(Key.S)) k.y -= 1;
                if (Inp.Held(Key.D)) k.x += 1;
                if (Inp.Held(Key.A)) k.x -= 1;
                var ls = Inp.LStick;
                if (ls.sqrMagnitude > 0.04f) k = ls;
                if (k.sqrMagnitude > 0.01f)
                {
                    var cam = Camera.main.transform;
                    var f = Geo.Flat(cam.forward).normalized; var r = Geo.Flat(cam.right).normalized;
                    strafeDir = (f * k.y + r * k.x).normalized;
                    moving = false;
                }
                if (mouseOk && Inp.LeftClick && !GameManager.I.buildMode)
                {
                    var e = DemonGrid.Nearest(mp, 1.6f);
                    if (e != null) { forcedTarget = e; GameManager.I.ConsumeLeftClick = true; }
                }
                if (Inp.Down(Key.Q)) KeyAbility(0, mp);
                if (Inp.Down(Key.E)) KeyAbility(1, mp);
                if (Inp.Down(Key.F)) KeyAbility(2, mp);
                if (Inp.Down(Key.R)) KeyAbility(3, mp);
                if (Inp.Pad != null && Inp.Pad.rightTrigger.isPressed)
                {
                    var e = DemonGrid.Nearest(Pos, WeaponRange + 3f);
                    if (e != null) forcedTarget = e;
                }
                PadAbilities();
                return;
            }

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

            if (Inp.Down(Key.Q)) KeyAbility(0, mp);
            if (Inp.Down(Key.W)) KeyAbility(1, mp);
            if (Inp.Down(Key.E)) KeyAbility(2, mp);
            if (Inp.Down(Key.R)) KeyAbility(3, mp);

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
            PadAbilities();
        }

        /// <summary>Ability key: casts it, or with Ctrl held spends a skill point on it.</summary>
        void KeyAbility(int a, Vector3 mp)
        {
            if (Inp.Held(Key.LeftCtrl) || Inp.Held(Key.RightCtrl)) RankUp(a);
            else TryCast(a, mp);
        }

        /// <summary>Gamepad X/Y/B/RB cast; with LB held they spend a skill point instead.</summary>
        void PadAbilities()
        {
            var pad = Inp.Pad;
            if (pad == null) return;
            bool lb = pad.leftShoulder.isPressed;
            if (Inp.PadDown(p => p.buttonWest)) { if (lb) RankUp(0); else TryCast(0, PadAim(8)); }
            if (Inp.PadDown(p => p.buttonNorth)) { if (lb) RankUp(1); else TryCast(1, PadAim(8)); }
            if (Inp.PadDown(p => p.buttonEast)) { if (lb) RankUp(2); else TryCast(2, PadAim(9)); }
            if (Inp.PadDown(p => p.rightShoulder)) { if (lb) RankUp(3); else TryCast(3, PadAim(12)); }
        }

        protected Vector3 PadAim(float range)
        {
            var e = DemonGrid.Nearest(Pos, range);
            return e != null ? e.Pos : Pos + transform.forward * Mathf.Min(range, 5f);
        }

        /// <summary>Casts an ability if it is ready. Public so the autotest bot can drive it.</summary>
        public bool TryCast(int a, Vector3 target)
        {
            if (Dead || Stunned || cd[a] > 0) return false;
            if (rank[a] == 0)
            {
                GameManager.I.Announce(CanRankUp(a) ? $"{AbilityName(a)} is locked: spend a skill point (Ctrl + {KeyNames[a]})"
                                                    : $"{AbilityName(a)} unlocks at level {LevelFor(a, 1)}", 1.5f);
                return false;
            }
            if (!Cast(a, target)) return false;
            cd[a] = CdTotal(a);
            return true;
        }

        void TickCombatAndMove(float dt)
        {
            atkCd -= dt;
            if (TwinStick) { TickTwinStick(dt); return; }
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

        /// <summary>WASD + mouse aim: move freely and keep firing at the demon nearest the cursor (or the nearest one).</summary>
        void TickTwinStick(float dt)
        {
            var pos = transform.position;
            if (forcedTarget != null && (!forcedTarget.Alive || Geo.FlatDist(pos, forcedTarget.Pos) - forcedTarget.radius > WeaponRange)) forcedTarget = null;
            Enemy shootAt = forcedTarget;
            if (shootAt == null)
            {
                retarget -= dt;
                if (retarget <= 0 || autoTarget == null || !autoTarget.Alive || Geo.FlatDist(autoTarget.Pos, pos) > WeaponRange + autoTarget.radius)
                {
                    retarget = 0.12f;
                    autoTarget = null;
                    if (hasAim)
                    {
                        var e = DemonGrid.Nearest(aim, 3.5f);
                        if (e != null && Geo.FlatDist(e.Pos, pos) <= WeaponRange + e.radius) autoTarget = e;
                    }
                    if (autoTarget == null) autoTarget = DemonGrid.Nearest(pos, WeaponRange);
                }
                shootAt = autoTarget;
            }
            if (strafeDir != Vector3.zero)
            {
                pos += strafeDir * MoveSpeed * (shootAt != null ? 0.85f : 1f) * dt;
                pos = ClampMap(pos);
                transform.position = pos;
                dest = pos;
                bob += dt * 12f;
                if (shootAt == null) Face(strafeDir, dt);
            }
            else if (moving && shootAt == null)
            {
                MoveToward(dest, dt);
                if (Geo.FlatDist(transform.position, dest) < 0.3f) moving = false;
            }
            if (shootAt != null)
            {
                Face(shootAt.Pos - pos, dt);
                if (atkCd <= 0) { atkCd = WeaponInterval; Shoot(shootAt); }
            }
            body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(bob)) * 0.08f, 0);
        }

        protected void MoveToward(Vector3 p, float dt)
        {
            var pos = transform.position;
            var dir = Geo.Flat(p - pos);
            float m = dir.magnitude;
            if (m < 0.01f) return;
            dir /= m;
            pos += dir * Mathf.Min(m, MoveSpeed * dt);
            pos = ClampMap(pos);
            transform.position = pos;
            Face(dir, dt);
            bob += dt * 12f;
        }

        protected void Face(Vector3 d, float dt)
        {
            d.y = 0;
            if (d.sqrMagnitude > 0.001f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), dt * 16f);
        }

        protected Vector3 Muzzle => hand != null ? hand.position + hand.forward * 0.55f : Chest;

        protected override void Die(Unit killer)
        {
            respawnT = def.respawnBase + def.respawnPerLevel * level;
            body.gameObject.SetActive(false);
            moving = false; forcedTarget = null; stunT = 0;
            Fx.Burst(Chest, 1.2f, new Color(.6f, .05f, .05f), 0.4f);
            GameManager.I.Announce($"{DisplayName} is down!", 2f);
        }

        void Respawn()
        {
            var p = GameManager.I.HeroSpawn;
            transform.position = p; dest = p;
            hp = maxHp;
            body.gameObject.SetActive(true);
            Fx.Ring(p, 3f, new Color(.4f, .9f, 1f), 0.5f);
        }
    }
}
