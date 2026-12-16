using UnityEngine;

namespace TDFH
{
    /// <summary>Survivor squad member: marches out along a lane like a League minion and fights demons.</summary>
    public class Squad : Unit
    {
        public SquadDef def;
        public int lane;
        int wp;
        Enemy target;
        float atkCd, retarget;
        Vector3 offset;
        Transform body;
        float bob;

        public static Squad Create(SquadDef def, int lane, Vector3 pos, Transform parent)
        {
            var go = new GameObject(def.name);
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<Squad>();
            s.def = def; s.lane = lane; s.team = Team.Player;
            s.maxHp = s.hp = def.hp * GameManager.I.SquadHpMult;
            s.radius = 0.4f; s.barHeight = 2f;
            var pts = GameManager.I.Lanes[lane];
            s.wp = pts.Length - 1;
            var r = Random.insideUnitCircle * 1.6f;
            s.offset = new Vector3(r.x, 0, r.y);
            go.transform.position = pos + s.offset;
            s.body = new GameObject("Body").transform;
            s.body.SetParent(go.transform, false);
            Prim.Make(PrimitiveType.Capsule, s.body, new Vector3(0, 0.85f, 0), new Vector3(0.6f, 0.85f, 0.6f), def.color, false, false);
            Prim.Make(PrimitiveType.Sphere, s.body, new Vector3(0, 1.85f, 0), Vector3.one * 0.42f, new Color(.85f, .7f, .55f), false, false);
            Prim.Make(PrimitiveType.Cube, s.body, new Vector3(0.25f, 1.1f, 0.45f), new Vector3(0.1f, 0.12f, 0.9f), new Color(.12f, .12f, .12f), false, false);
            Prim.Make(PrimitiveType.Sphere, s.body, new Vector3(0, 2.0f, 0), new Vector3(0.5f, 0.25f, 0.5f), new Color(.35f, .5f, .3f), false, false); // helmet
            Baker.Bake(s.body, "squad_" + def.name);
            s.RegisterPlayer();
            GameManager.I.Squads.Add(s);
            return s;
        }

        public void Tick(float dt)
        {
            if (hitFlash > 0) hitFlash -= dt;
            atkCd -= dt;
            var pos = transform.position;
            retarget -= dt;
            if (retarget <= 0 || target == null || !target.Alive)
            {
                retarget = 0.3f;
                target = DemonGrid.Nearest(pos, def.range + 4f);
            }

            Vector3 moveTo = pos;
            if (target != null)
            {
                float d = Geo.FlatDist(pos, target.Pos) - target.radius;
                Face(target.Pos - pos, dt);
                if (d <= def.range)
                {
                    if (atkCd <= 0)
                    {
                        atkCd = def.interval;
                        Fx.Tracer(pos + Vector3.up * 1.2f + transform.forward * 0.8f, target.Chest, new Color(1f, .9f, .5f), def.damage > 20 ? 0.12f : 0.06f);
                        target.TakeDamage(def.damage * GameManager.I.SquadDmgMult, this);
                        Sfx.Play(Sfx.I.shot, 0.12f, 0.08f);
                    }
                }
                else moveTo = target.Pos;
            }
            else
            {
                var pts = GameManager.I.Lanes[lane];
                if (wp >= 0)
                {
                    moveTo = pts[wp] + offset;
                    if (Geo.FlatDist(pos, moveTo) < 1.2f) wp--;
                }
            }

            var dir = Geo.Flat(moveTo - pos);
            float m = dir.magnitude;
            if (m > 0.1f)
            {
                dir /= m;
                pos += dir * Mathf.Min(m, def.speed * dt);
                if (target == null) Face(dir, dt);
                bob += dt * 10f;
            }
            pos.y = 0;
            transform.position = pos;
            body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(bob)) * 0.08f, 0);
        }

        void Face(Vector3 d, float dt)
        {
            d.y = 0;
            if (d.sqrMagnitude > 0.001f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), dt * 10f);
        }

        protected override void Die(Unit killer)
        {
            Fx.Burst(Chest, 0.6f, new Color(.5f, .05f, .05f), 0.2f);
            Remove();
        }

        public void Remove()
        {
            UnregisterPlayer();
            GameManager.I.Squads.Remove(this);
            Destroy(gameObject);
        }
    }
}
