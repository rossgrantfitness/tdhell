using UnityEngine;

namespace TDFH
{
    /// <summary>
    /// World 1 boss. A huge demon with a meat hook that drags heroes into the horde.
    /// - Meat Hook: telegraphed line skillshot at the hero (dodge it!). On hit: reels the target in, damage + stun.
    /// - Cleaver Slam: telegraphed ring, heavy damage to everything nearby, knocks the hero back.
    /// - Calls the horde at 66% and 33% health; enrages below 40% (faster, shorter cooldowns).
    /// </summary>
    public class Butcher : Enemy
    {
        enum S { Walk, HookWindup, HookOut, Reel, SlamWindup }
        S state;
        float stateT, hookCd, slamCd;
        Vector3 hookAim, hookTip, hookDir;
        Unit hooked;
        bool called66, called33, enraged;

        static readonly Color Blood = new Color(.85f, .08f, .04f);
        static readonly Color Chain = new Color(.35f, .33f, .32f);

        Vector3 HookOrigin => transform.position + Vector3.up * 3f + transform.right * 2.1f;
        public string BossState => enraged ? "ENRAGED" : state == S.Walk ? "" : state.ToString();

        protected override void OnSpawn()
        {
            state = S.Walk;
            hookCd = 5f; slamCd = 3f;
            called66 = called33 = enraged = false;
            hooked = null;
            GameManager.I.Boss = this;
            GameManager.I.Announce("THE BUTCHER HAS COME", 3.5f);
            Sfx.Play(Sfx.I.horn, 1f, 0);
            CameraRig.I?.Shake(0.8f);
        }

        protected override void BuildVisual()
        {
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            var flesh = def.color;
            var dark = new Color(.2f, .1f, .09f);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(-0.8f, 0.9f, 0), new Vector3(1f, 1.8f, 1.1f), dark, false, false);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0.8f, 0.9f, 0), new Vector3(1f, 1.8f, 1.1f), dark, false, false);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 3.1f, 0), new Vector3(3.2f, 2.6f, 2.3f), flesh);
            Prim.Make(PrimitiveType.Sphere, body, new Vector3(0, 2.5f, 0.5f), new Vector3(2.9f, 2.4f, 2.2f), flesh * 1.1f);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0, 2.3f, 1.55f), new Vector3(2.3f, 2.6f, 0.1f), new Color(.38f, .33f, .27f), false, false); // apron
            Prim.Make(PrimitiveType.Cube, body, new Vector3(0.4f, 2.0f, 1.62f), new Vector3(1.1f, 1.3f, 0.05f), new Color(.45f, .04f, .03f), false, false); // stain
            Prim.Make(PrimitiveType.Sphere, body, new Vector3(0, 4.75f, 0.3f), Vector3.one * 1.15f, flesh * 0.9f);
            Prim.Make(PrimitiveType.Sphere, body, new Vector3(0.25f, 4.85f, 0.8f), Vector3.one * 0.18f, new Color(1f, .7f, .1f), true, false);
            Prim.Make(PrimitiveType.Sphere, body, new Vector3(-0.25f, 4.85f, 0.8f), Vector3.one * 0.18f, new Color(1f, .7f, .1f), true, false);
            // left arm + cleaver
            Prim.Make(PrimitiveType.Cube, body, new Vector3(-2.1f, 3.1f, 0.2f), new Vector3(0.9f, 2.2f, 0.9f), flesh * 0.9f);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(-2.15f, 1.7f, 0.9f), new Vector3(0.15f, 1.3f, 1.8f), new Color(.6f, .62f, .65f));
            // right arm + hook
            Prim.Make(PrimitiveType.Cube, body, new Vector3(2.1f, 3.1f, 0.2f), new Vector3(0.9f, 2.2f, 0.9f), flesh * 0.9f);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(2.1f, 1.7f, 0.5f), new Vector3(0.18f, 0.9f, 0.18f), Chain);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(2.1f, 1.25f, 0.8f), new Vector3(0.18f, 0.18f, 0.7f), Chain);
            Prim.Make(PrimitiveType.Cube, body, new Vector3(2.1f, 1.5f, 1.1f), new Vector3(0.18f, 0.6f, 0.18f), Chain);
            // hanging meat hooks on the back
            for (int i = 0; i < 3; i++)
                Prim.Make(PrimitiveType.Cube, body, new Vector3(-0.8f + i * 0.8f, 3.6f, -1.25f), new Vector3(0.1f, 0.8f, 0.1f), Chain, false, false);
        }

        public override void Tick(float dt)
        {
            float f = hp / maxHp;
            if (!called66 && f < 0.66f) { called66 = true; Summon(8); }
            if (!called33 && f < 0.33f) { called33 = true; Summon(12); }
            if (!enraged && f < 0.4f)
            {
                enraged = true;
                speedMult = 1.35f;
                GameManager.I.Announce("THE BUTCHER IS ENRAGED", 2.5f);
                Fx.Ring(Pos, 8f, Blood, 0.8f);
                Sfx.Play(Sfx.I.horn, 0.9f, 0);
            }
            float cdRate = enraged ? 1.5f : 1f;
            hookCd -= dt * cdRate;
            slamCd -= dt * cdRate;
            if (stunT > 0 && state == S.Walk) { base.Tick(dt); return; }

            switch (state)
            {
                case S.Walk:
                    base.Tick(dt);
                    var hero = Hero.I;
                    if (hookCd <= 0 && hero != null && hero.Alive && !hero.Stunned)
                    {
                        float d = Geo.FlatDist(Pos, hero.Pos);
                        if (d > 5f && d < 17f) { state = S.HookWindup; stateT = enraged ? 0.55f : 0.75f; hookAim = hero.Pos; break; }
                    }
                    if (slamCd <= 0 && AnyPlayerNear(radius + 3.5f))
                    {
                        state = S.SlamWindup;
                        stateT = 0.8f;
                        Fx.Ring(Pos, radius + 4f, Blood, 0.8f);
                    }
                    break;

                case S.HookWindup:
                    Face(hookAim - Pos, dt * 3f);
                    stateT -= dt;
                    Fx.Tracer(HookOrigin, hookAim + Vector3.up, Blood, 0.2f, 0.03f);
                    if (stateT <= 0)
                    {
                        state = S.HookOut;
                        hookTip = HookOrigin;
                        hookDir = Geo.Flat(hookAim - Pos).normalized;
                        Sfx.Play(Sfx.I.snipe, 0.6f);
                        Debug.Log("[BUTCHER] hook thrown");
                    }
                    break;

                case S.HookOut:
                    hookTip += hookDir * 45f * dt;
                    hookTip.y = Mathf.Lerp(hookTip.y, Geo.Ground(hookTip) + 1.2f, dt * 6f);
                    Fx.Tracer(HookOrigin, hookTip, Chain, 0.12f, 0.03f);
                    Fx.Burst(hookTip, 0.35f, new Color(.7f, .7f, .75f), 0.05f);
                    var pl = Players;
                    for (int i = 0; i < pl.Count; i++)
                    {
                        var u = pl[i];
                        if (!u.Alive || u is Building) continue;
                        if (Geo.FlatDist(u.Pos, hookTip) < u.radius + 1.0f) { hooked = u; state = S.Reel; Sfx.Play(Sfx.I.thump, 0.9f, 0); Debug.Log($"[BUTCHER] hook caught {u.GetType().Name}"); break; }
                    }
                    if (state == S.HookOut && Geo.FlatDist(hookTip, Pos) > 19f) { state = S.Walk; hookCd = 9f; }
                    break;

                case S.Reel:
                    if (hooked == null || !hooked.Alive) { hooked = null; state = S.Walk; hookCd = 9f; break; }
                    var dest = Pos + transform.forward * (radius + 1.2f);
                    var p = Vector3.MoveTowards(Geo.Flat(hooked.Pos), Geo.Flat(dest), 30f * dt);
                    bool stuck = false; // the hero can't be dragged off the hilltop: the reel ends at its edge
                    if (hooked is Hero h) { h.SetPosition(p); h.Stun(0.3f); stuck = Geo.FlatDist(h.Pos, p) > 0.3f; }
                    else hooked.transform.position = p;
                    Fx.Tracer(HookOrigin, hooked.Chest, Chain, 0.12f, 0.03f);
                    if (Geo.FlatDist(p, dest) < 0.5f || stuck)
                    {
                        hooked.TakeDamage(140f * GameManager.I.EnemyDmgMult, this);
                        if (hooked is Hero hh && hh.Alive) { hh.Stun(0.9f); GameManager.I.Announce("HOOKED!", 1.2f); Debug.Log("[BUTCHER] hooked the hero"); }
                        Fx.Burst(hooked.Chest, 1f, Blood, 0.3f);
                        hooked = null;
                        state = S.Walk;
                        hookCd = 9f;
                    }
                    break;

                case S.SlamWindup:
                    stateT -= dt;
                    body.localPosition = new Vector3(0, Mathf.Lerp(0.6f, 0f, stateT / 0.8f), 0);
                    if (stateT <= 0) { Slam(); state = S.Walk; slamCd = 6f; }
                    break;
            }
        }

        bool AnyPlayerNear(float r)
        {
            foreach (var u in Players) if (u.Alive && (u is Hero || (u is Building b && b.Targetable)) && Mathf.Abs(u.Pos.y - Pos.y) < 2.5f && Geo.FlatDist(u.Pos, Pos) < r + u.radius) return true;
            return false;
        }

        void Slam()
        {
            float r = radius + 4f;
            float dmg = 160f * GameManager.I.EnemyDmgMult;
            var pl = Players;
            for (int i = pl.Count - 1; i >= 0; i--)
            {
                if (i >= pl.Count) continue;
                var u = pl[i];
                if (!u.Alive || Mathf.Abs(u.Pos.y - Pos.y) > 2.5f || Geo.FlatDist(u.Pos, Pos) > r + u.radius) continue;
                var b = u as Building;
                if (b != null && !b.Targetable) continue;
                if (u is Hero h)
                {
                    var away = Geo.Flat(h.Pos - Pos).normalized;
                    h.SetPosition(h.Pos + away * 3.5f);
                    h.Stun(0.4f);
                }
                u.TakeDamage(b != null && !b.isCore ? dmg * 2f : dmg, this);
            }
            body.localPosition = Vector3.zero;
            Fx.Burst(Pos + Vector3.up * 0.5f, r * 0.6f, new Color(1f, .45f, .1f), 0.35f);
            Fx.Ring(Pos, r, Blood, 0.4f);
            Sfx.Play(Sfx.I.boom, 1f, 0);
            CameraRig.I?.Shake(0.5f);
        }

        void Summon(int n)
        {
            var def = GameManager.I.Cfg.Enemy("possessed");
            if (def == null) return;
            for (int i = 0; i < n; i++)
            {
                // Behind the boss, two abreast along the road.
                var tan = Hill.Tangent(Mathf.Clamp(Hill.PhiAt(Pos), 0f, Hill.Phi));
                var o = -tan * (radius + 1.5f + (i / 2) * 1.3f) + Vector3.Cross(Vector3.up, tan) * ((i % 2) - 0.5f) * 2.2f;
                var e = Spawn(def, lane, Pos + o, transform.parent);
                e.FollowLaneOf(this);
                Fx.Burst(e.Pos + Vector3.up * 0.5f, 1f, Blood, 0.3f);
            }
            GameManager.I.Announce("THE BUTCHER CALLS THE HORDE", 2f);
            Sfx.Play(Sfx.I.horn, 0.7f);
            Debug.Log($"[BUTCHER] summoned {n}");
        }

        protected override void Attack(Unit t)
        {
            base.Attack(t);
            Fx.Burst(t.Chest, 0.8f, Blood, 0.2f);
            Sfx.Play(Sfx.I.thump, 0.7f);
        }

        protected override void Die(Unit killer)
        {
            Fx.Burst(Pos + Vector3.up * 2.5f, 7f, new Color(1f, .5f, .15f), 1f);
            Fx.Ring(Pos, 14f, Blood, 1.2f);
            Juice.HitStop(0.35f);
            CameraRig.I?.Shake(1.2f);
            Fx.Gibs(Chest, def.color, 24, 14f, 0.6f);
            DamageNumbers.Word(Chest + Vector3.up * 3f, new Color(1f, .85f, .2f), 64, "BUTCHERED!");
            if (GameManager.I.Boss == this) GameManager.I.Boss = null;
            base.Die(killer);
        }
    }
}
