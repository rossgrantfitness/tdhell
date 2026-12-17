using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TDFH
{
    /// <summary>
    /// Shared hero logic. The hero holds the hilltop around the house and auto-fires down the road at the climbing horde,
    /// moving and shooting at once. Every level-up deals a pick of three upgrade cards; abilities are unlocked and ranked
    /// by cards too. Input: click or tap the hilltop to move (or WASD), Q/W/E/R or the HUD buttons to cast, gamepad too.
    /// </summary>
    public abstract class Hero : Unit
    {
        public static Hero I;
        public HeroDef def;

        public const int MaxLevel = 30;
        /// <summary>The ultimate's card only shows up from this level.</summary>
        public const int UltLevel = 5;
        public int level = 1;
        public float xp;
        public readonly int[] rank = { 0, 0, 0, 0 };
        public readonly float[] cd = new float[4];
        public bool ascended;

        public bool Dead => hp <= 0;
        public float respawnT;
        public bool attackMovePending;

        // Card upgrades (see Cards.cs)
        public float cardDmg, cardAtkSpd, cardRange, cardPierce, cardHp, cardArmor, lifesteal;
        public int multishot;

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
        readonly List<Enemy> extra = new List<Enemy>();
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
        /// <summary>One line on what an ability does, for its unlock card.</summary>
        public abstract string AbilityBlurb(int i);
        /// <summary>How far away an ability can be aimed (used by smart-cast).</summary>
        public virtual float CastRange(int i) => 14f;
        public abstract float WeaponRange { get; }
        protected abstract float WeaponInterval { get; }
        protected virtual float MoveMult => 1f;
        public virtual string StatusLine => $"DMG {AD:0} · Armor {armor * 100:0}% · Range {WeaponRange:0}";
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
        /// <summary>Cooldown at the current rank: each basic rank past the first takes 8% off, each ultimate rank 15%.</summary>
        public float CdTotal(int a) => CdMax[a] * CdMult * (1f - (a == 3 ? 0.15f : 0.08f) * Mathf.Max(0, rank[a] - 1));

        /// <summary>Keeps a point on the hilltop and out of the house.</summary>
        public static Vector3 ClampMap(Vector3 p)
        {
            var f = Vector3.ClampMagnitude(Geo.Flat(p), Hill.PlateauR - 0.9f);
            const float hx = 3.6f, hz = 3.1f;
            if (Mathf.Abs(f.x) < hx && Mathf.Abs(f.z) < hz)
            {
                if (hx - Mathf.Abs(f.x) < hz - Mathf.Abs(f.z)) f.x = Mathf.Sign(f.x == 0 ? 1 : f.x) * hx;
                else f.z = Mathf.Sign(f.z == 0 ? -1 : f.z) * hz;
            }
            f.y = Hill.Top;
            return f;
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
            // Dashed glowing ring under the hero so you can always find them.
            h.marker = new GameObject("Marker").transform;
            h.marker.SetParent(go.transform, false);
            for (int k = 0; k < 10; k++)
            {
                float a = k * 36f;
                var seg = Prim.Make(PrimitiveType.Cube, h.marker, Quaternion.Euler(0, a, 0) * new Vector3(0, 0.06f, 1.15f), new Vector3(0.42f, 0.05f, 0.12f), new Color(.25f, .95f, 1f), true, false);
                seg.transform.localRotation = Quaternion.Euler(0, a, 0);
            }
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            h.Recalc();
            h.hp = h.maxHp;
            h.RegisterPlayer();
            return h;
        }

        public void Recalc()
        {
            float hpFrac = maxHp > 0 ? hp / maxHp : 1;
            float L = level - 1;
            maxHp = def.baseHp + def.hpPerLevel * L + cardHp;
            AD = (def.baseAd + def.adPerLevel * L) * (1f + cardDmg) * (ascended ? 1.3f : 1f) * GameManager.I.HeroDmgMult;
            AttackSpeed = 1f + cardAtkSpd + 0.02f * L;
            MoveSpeed = def.moveSpeed * MoveMult;
            armor = Mathf.Min(0.75f, def.armor + cardArmor + 0.01f * L);
            Regen = def.regen + 0.5f * L;
            CdMult = ascended ? 0.8f : 1f;
            AP = 1f + 0.05f * L;
            // The hero visibly grows with level.
            if (body != null) body.localScale = Vector3.one * (1f + 0.015f * Mathf.Min(L, 25));
            RangeBonus = Hill.HeroRangeBonus + cardRange;
            Pierce = cardPierce;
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
            var gm = GameManager.I;
            if (level == MaxLevel) ascended = true;
            Recalc();
            Heal(maxHp * 0.3f);
            // Level-up shockwave: blasts back and hurts everything nearby, so every level lands as a power spike.
            if (!Dead)
            {
                float nova = 1f + gm.novaBonus;
                float r = (9f + 0.2f * level) * nova;
                DemonGrid.Query(Pos, r, waveHits);
                for (int i = 0; i < waveHits.Count; i++)
                {
                    var e = waveHits[i];
                    e.Knock(Geo.Flat(e.Pos - Pos).normalized * 3f);
                    e.TakeDamage((80f + 30f * level) * nova, this);
                }
                Fx.Ring(Pos, r, new Color(.45f, .95f, 1f), 0.7f);
                Fx.Ring(Pos, r * 0.6f, new Color(1f, .9f, .4f), 0.5f);
                Fx.Burst(Pos + Vector3.up * 1.2f, 2.5f, new Color(.5f, .95f, 1f), 0.5f);
                Juice.Kick(0.3f, 0.06f);
                CameraRig.I?.Shake(0.35f);
                DamageNumbers.Word(Pos + Vector3.up * 3.6f, new Color(.45f, .95f, 1f), 46, $"LEVEL {level}!");
            }
            Sfx.Play(Sfx.I.levelUp, 1f, 0.05f);
            if (level == MaxLevel) gm.Announce($"LEVEL {MaxLevel}: ASCENDED!", 3f);
            gm.QueueCard();
        }

        /// <summary>An ability card: unlocks the ability, or ranks it up.</summary>
        public void GainRank(int a)
        {
            if (rank[a] >= MaxRank(a)) return;
            rank[a]++;
            if (rank[a] == 1) cd[a] = 0;
            Recalc();
            Fx.Ring(Pos, 2.5f, new Color(1f, .8f, .3f), 0.4f);
            DamageNumbers.Word(Pos + Vector3.up * 3f, new Color(1f, .8f, .3f), 30, rank[a] == 1 ? $"{AbilityName(a).ToUpper()} UNLOCKED" : $"{AbilityName(a).ToUpper()} {rank[a]}");
        }

        // ---- crowd control (bosses) ----
        public void Stun(float t) { if (Dead) return; stunT = Mathf.Max(stunT, t); moving = false; forcedTarget = null; }

        /// <summary>Move order (click or tap the hilltop). The hero keeps shooting on the move.</summary>
        public void MoveTo(Vector3 p)
        {
            if (Dead) return;
            dest = ClampMap(p);
            moving = true; attackMove = true; forcedTarget = null;
        }
        /// <summary>Same as MoveTo; used by the autotest bot.</summary>
        public void Order(Vector3 p) => MoveTo(p);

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
            if (gm == null || !gm.InMatch || Time.timeScale == 0 || gm.Choosing) return;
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
            if (GameManager.I.buildMode && GameManager.I.selectedPad != null) return; // number keys and clicks belong to the build menu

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
                if (mouseOk && Inp.LeftClick)
                {
                    var e = DemonGrid.Nearest(mp, 1.6f);
                    if (e != null) { forcedTarget = e; GameManager.I.ConsumeLeftClick = true; }
                }
                if (Inp.Down(Key.Q)) TryCast(0, mp);
                if (Inp.Down(Key.E)) TryCast(1, mp);
                if (Inp.Down(Key.F)) TryCast(2, mp);
                if (Inp.Down(Key.R)) TryCast(3, mp);
                PadAbilities();
                return;
            }

            if (Inp.Down(Key.S)) { moving = false; forcedTarget = null; }
            if (mouseOk && Inp.RightClick)
            {
                var e = DemonGrid.Nearest(mp, 1.6f);
                if (e != null) forcedTarget = e;
                else { MoveTo(mp); Fx.Ring(ClampMap(mp), 0.6f, new Color(.3f, 1f, .4f), 0.25f); }
            }
            else if (mouseOk && Inp.RightHeld && forcedTarget == null) MoveTo(mp);
            if (mouseOk && Inp.LeftClick)
            {
                // Clicking a demon focuses fire on it.
                var e = DemonGrid.Nearest(mp, 1.4f);
                if (e != null && Geo.FlatDist(e.Pos, Pos) <= WeaponRange + 2f) { forcedTarget = e; GameManager.I.ConsumeLeftClick = true; }
            }

            if (Inp.Down(Key.Q)) TryCast(0, mp);
            if (Inp.Down(Key.W)) TryCast(1, mp);
            if (Inp.Down(Key.E)) TryCast(2, mp);
            if (Inp.Down(Key.R)) TryCast(3, mp);

            // Gamepad
            var stick = Inp.LStick;
            if (stick.sqrMagnitude > 0.04f)
            {
                var cam = Camera.main.transform;
                var f = Geo.Flat(cam.forward).normalized; var r = Geo.Flat(cam.right).normalized;
                var dir = (f * stick.y + r * stick.x);
                MoveTo(Pos + dir.normalized * 2f);
            }
            else if (padMoved) moving = false; // stick released: stop
            padMoved = stick.sqrMagnitude > 0.04f;
            PadAbilities();
        }

        /// <summary>Gamepad X/Y/B/RB cast at the most dangerous demon in reach.</summary>
        void PadAbilities()
        {
            if (Inp.Pad == null) return;
            if (Inp.PadDown(p => p.buttonWest)) SmartCast(0);
            if (Inp.PadDown(p => p.buttonNorth)) SmartCast(1);
            if (Inp.PadDown(p => p.buttonEast)) SmartCast(2);
            if (Inp.PadDown(p => p.rightShoulder)) SmartCast(3);
        }

        /// <summary>The demon closest to the house within range: where an auto-aimed ability should go.</summary>
        public Enemy Threat(float range)
        {
            DemonGrid.Query(Pos, range, extra);
            Enemy best = null; float bd = float.MaxValue;
            foreach (var e in extra)
            {
                float d = Geo.FlatSqr(e.Pos, Hill.HousePos) - (e.def.boss ? 60f : 0f);
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        /// <summary>Casts an ability at the biggest threat in reach (HUD buttons, touch and gamepad).</summary>
        public bool SmartCast(int a)
        {
            var e = Threat(CastRange(a));
            var t = e != null ? e.Pos : Pos + Geo.Flat(transform.forward).normalized * 4f;
            return TryCast(a, t);
        }

        /// <summary>Casts an ability if it is ready. Public so the HUD and the autotest bot can drive it.</summary>
        public bool TryCast(int a, Vector3 target)
        {
            if (Dead || Stunned || cd[a] > 0) return false;
            if (rank[a] == 0)
            {
                GameManager.I.Announce($"{AbilityName(a)} is locked: pick its card when you level up", 1.5f);
                return false;
            }
            if (!Cast(a, target)) return false;
            cd[a] = CdTotal(a);
            return true;
        }

        Enemy PickTarget(float dt, Vector3 pos)
        {
            retarget -= dt;
            if (retarget <= 0 || autoTarget == null || !autoTarget.Alive || Geo.FlatDist(autoTarget.Pos, pos) > WeaponRange + autoTarget.radius)
            {
                retarget = 0.12f;
                autoTarget = null;
                if (TwinStick && hasAim)
                {
                    var e = DemonGrid.Nearest(aim, 3.5f);
                    if (e != null && Geo.FlatDist(e.Pos, pos) <= WeaponRange + e.radius) autoTarget = e;
                }
                if (autoTarget == null) autoTarget = DemonGrid.Nearest(pos, WeaponRange);
            }
            return autoTarget;
        }

        /// <summary>Shoots, plus one extra shot at another demon in range per Double Tap card.</summary>
        void Attack(Enemy t)
        {
            Shoot(t);
            if (multishot <= 0) return;
            DemonGrid.Query(Pos, WeaponRange, extra);
            var p = Pos;
            extra.Sort((a, b) => Geo.FlatSqr(a.Pos, p).CompareTo(Geo.FlatSqr(b.Pos, p)));
            int n = 0;
            foreach (var e in extra)
            {
                if (e == t || !e.Alive) continue;
                Shoot(e);
                if (++n >= multishot) break;
            }
        }

        /// <summary>Move and shoot at the same time: the hilltop is small and the horde never stops.</summary>
        void TickCombatAndMove(float dt)
        {
            atkCd -= dt;
            var pos = transform.position;
            if (forcedTarget != null && (!forcedTarget.Alive || Geo.FlatDist(pos, forcedTarget.Pos) - forcedTarget.radius > WeaponRange + 6f)) forcedTarget = null;
            Enemy shootAt = forcedTarget != null && Geo.FlatDist(pos, forcedTarget.Pos) - forcedTarget.radius <= WeaponRange ? forcedTarget : null;
            if (shootAt == null) shootAt = PickTarget(dt, pos);

            if (strafeDir != Vector3.zero)
            {
                pos = ClampMap(pos + strafeDir * MoveSpeed * dt);
                transform.position = pos;
                dest = pos;
                bob += dt * 12f;
                if (shootAt == null) Face(strafeDir, dt);
            }
            else if (forcedTarget != null && shootAt == null) MoveToward(forcedTarget.Pos, dt);
            else if (moving)
            {
                MoveToward(dest, dt);
                if (Geo.FlatDist(transform.position, dest) < 0.3f) moving = false;
            }

            if (shootAt != null)
            {
                Face(shootAt.Pos - transform.position, dt);
                if (atkCd <= 0) { atkCd = WeaponInterval; Attack(shootAt); }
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
            var next = ClampMap(pos + dir * Mathf.Min(m, MoveSpeed * dt));
            if (Geo.FlatSqr(next, pos) < 0.000001f) { moving = false; return; }
            transform.position = next;
            Face(dir, dt);
            bob += dt * 12f;
        }

        protected void Face(Vector3 d, float dt)
        {
            d.y = 0;
            if (d.sqrMagnitude > 0.001f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), dt * 16f);
        }

        protected Vector3 Muzzle => hand != null ? hand.position + hand.forward * 0.55f : Chest;

        /// <summary>A ground point at most `range` from the hero toward `target`, sitting on the terrain there.</summary>
        protected Vector3 Reach(Vector3 target, float range)
        {
            var p = Pos + Vector3.ClampMagnitude(Geo.Flat(target - Pos), range);
            p.y = Geo.Ground(p);
            return p;
        }

        protected override void Die(Unit killer)
        {
            respawnT = def.respawnBase + def.respawnPerLevel * level;
            body.gameObject.SetActive(false);
            moving = false; forcedTarget = null; stunT = 0;
            Fx.Burst(Chest, 1.2f, new Color(.6f, .05f, .05f), 0.4f);
            GameManager.I.Announce($"{DisplayName} is down! Back in {respawnT:0}s", 2f);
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
