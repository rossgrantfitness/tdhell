using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TDFH
{
    /// <summary>
    /// The hill: a road spiraling up a terraced mound to the house on the flat top.
    /// Each turn of the spiral is a terrace one cliff higher than the last. The road runs along the outer edge of each
    /// terrace (so the camera always sees it), with a ledge for turrets on the inner side, against the cliff.
    /// Everything is a pure function of (x, z): units ask Height() where the ground is.
    /// </summary>
    public static class Hill
    {
        public const float Turns = 2f;
        public const float Pitch = 8.5f;          // radial width of one terrace (distance between turns)
        public const float Rise = 4f;             // height gained per turn: the cliff between terraces
        public const float PlateauR = 8f;         // the flat top with the house
        public const float RoadOffset = 1.6f;     // road center, outward from the terrace center
        public const float RoadHalf = 2.3f;
        public const float LedgeOffset = -2.6f;   // turret pads, inward from the terrace center
        public const float HeroRangeBonus = 7f;   // the hero shoots down from the top
        public const float HolyR = 17.5f;         // the "Holy Ground" card slows demons this close to the house
        const float TwoPi = Mathf.PI * 2f;
        /// <summary>The road starts (and, after two full turns, ends) on the left side of the hill; the portal sits behind it, in view.</summary>
        public const float StartAngle = Mathf.PI;

        public static float Phi => Turns * TwoPi;
        public static float TopR => PlateauR + Pitch * 0.5f;
        public static float BaseR => TopR + Pitch * Turns;
        public static float OuterR => BaseR + Pitch * 0.5f;
        public static float Top => Rise * Turns;
        public static Vector3 HousePos => new Vector3(0, Top, 0);

        /// <summary>Terrace center radius at spiral angle phi (0 at the foot of the road, Phi at the top).</summary>
        public static float CenterR(float phi) => BaseR - Pitch * phi / TwoPi;
        public static float HeightAt(float phi) => Rise * Mathf.Clamp(phi, 0f, Phi) / TwoPi;

        public static Vector3 Point(float phi, float radial)
        {
            float r = CenterR(phi) + radial, a = StartAngle + phi;
            return new Vector3(Mathf.Cos(a) * r, HeightAt(phi), Mathf.Sin(a) * r);
        }

        /// <summary>Uphill direction of the road at phi.</summary>
        public static Vector3 Tangent(float phi) => Geo.Flat(Point(phi + 0.01f, RoadOffset) - Point(phi - 0.01f, RoadOffset)).normalized;

        /// <summary>The spiral angle of the terrace under (x, z): negative is the plain outside the hill, above Phi is the top.</summary>
        public static float PhiAt(Vector3 p)
        {
            float r = Mathf.Sqrt(p.x * p.x + p.z * p.z);
            float rel = Mathf.Repeat(Mathf.Atan2(p.z, p.x) - StartAngle, TwoPi);
            float star = (BaseR - r) * TwoPi / Pitch;          // where the terrace center passes radius r
            float n = Mathf.Round((star - rel) / TwoPi);        // which turn of the spiral that is at this angle
            return rel + TwoPi * n;
        }

        public static float Height(Vector3 p)
        {
            if (p.x * p.x + p.z * p.z <= PlateauR * PlateauR) return Top;
            float phi = PhiAt(p);
            if (phi < 0f) return 0f;
            return phi >= Phi ? Top : HeightAt(phi);
        }

        /// <summary>The demons' route: from the hell portal on the plain to the foot of the road, then up the spiral to the top.</summary>
        public static Vector3[] BuildPath(out Vector3 portal, out float[] phis)
        {
            var pts = new List<Vector3>(); var ph = new List<float>();
            var start = Point(0, RoadOffset);
            var t0 = Tangent(0);
            portal = start - t0 * 18f;
            pts.Add(portal); ph.Add(-1f);
            pts.Add(start - t0 * 9f); ph.Add(-1f);
            for (float phi = 0; phi < Phi; phi += 3f / (CenterR(phi) + RoadOffset)) { pts.Add(Point(phi, RoadOffset)); ph.Add(phi); }
            pts.Add(Point(Phi, RoadOffset)); ph.Add(Phi);
            phis = ph.ToArray();
            return pts.ToArray();
        }

        /// <summary>Build pads: turret pads on the ledges, and a few road pads for walls and traps.</summary>
        public static void Pads(System.Action<Vector3, bool, float> add)
        {
            for (float phi = 0.45f; phi < Phi - 0.12f; phi += 8.2f / (CenterR(phi) + LedgeOffset)) add(Point(phi, LedgeOffset), false, phi);
            for (float phi = 1.1f; phi < Phi - 0.7f; phi += 30f / (CenterR(phi) + RoadOffset)) add(Point(phi, RoadOffset), true, phi);
        }

        // ---------------- mesh ----------------

        static readonly Color Ledge = new Color(.5f, .62f, .38f);
        static readonly Color Road = new Color(.3f, .29f, .33f);
        static readonly Color Curb = new Color(.8f, .76f, .68f);
        static readonly Color Dash = new Color(1f, .82f, .25f);
        static readonly Color CliffTop = new Color(.66f, .45f, .33f);
        static readonly Color CliffFoot = new Color(.44f, .27f, .22f);
        static readonly Color Yard = new Color(.62f, .7f, .46f);
        static readonly Color Paving = new Color(.74f, .7f, .62f);

        static List<Vector3> V; static List<Color> C; static List<int> T;

        /// <summary>Builds the terraces, cliffs and flat top as one vertex-colored mesh (toon shaded, ink-outlined like everything else).</summary>
        public static GameObject BuildObject(Transform parent)
        {
            V = new List<Vector3>(); C = new List<Color>(); T = new List<int>();
            int segs = Mathf.RoundToInt(Turns * 120);
            float d = Phi / segs;
            float roadIn = RoadOffset - RoadHalf, roadOut = RoadOffset + RoadHalf, half = Pitch * 0.5f;
            for (int i = 0; i < segs; i++)
            {
                float a = i * d, b = (i + 1) * d;
                Strip(a, b, -half, roadIn, Ledge, 0f);
                Strip(a, b, roadIn, roadOut, Road, 0f);
                Strip(a, b, roadOut, half, Curb, 0f);
                if (i % 3 != 2) Strip(a, b, RoadOffset - 0.14f, RoadOffset + 0.14f, Dash, 0.015f);
                // The cliff up to the next turn (or to the top), facing out toward the camera.
                Wall(a, b, -half, HeightAt(a), HeightAt(a + TwoPi), HeightAt(b), HeightAt(b + TwoPi));
                // The outside face of the first turn, down to the plain.
                if (a < TwoPi) Wall(a, b, half, 0f, HeightAt(a), 0f, HeightAt(b));
            }
            // The flat top: a fan out to the inner edge of the last turn, with a paved yard around the house.
            int n = 120;
            var center = new Vector3(0, Top, 0);
            for (int k = 0; k < n; k++)
            {
                float pa = Phi - TwoPi + k * TwoPi / n, pb = Phi - TwoPi + (k + 1) * TwoPi / n;
                Vector3 ea = Point(pa, -half), eb = Point(pb, -half);
                ea.y = eb.y = Top;
                Vector3 ya = new Vector3(Mathf.Cos(StartAngle + pa), 0, Mathf.Sin(StartAngle + pa)) * 5.2f + center;
                Vector3 yb = new Vector3(Mathf.Cos(StartAngle + pb), 0, Mathf.Sin(StartAngle + pb)) * 5.2f + center;
                Tri(center, ya, yb, Paving, Vector3.up);
                Quad(ya, ea, eb, yb, Yard, Vector3.up);
            }

            var mesh = new Mesh { name = "Hill" };
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(V);
            mesh.SetColors(C);
            mesh.SetTriangles(T, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            V = null; C = null; T = null;

            var go = new GameObject("Hill");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Mats.VertexLit;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            return go;
        }

        static void Strip(float a, float b, float r0, float r1, Color c, float lift)
        {
            Vector3 p0 = Point(a, r0), p1 = Point(a, r1), p2 = Point(b, r1), p3 = Point(b, r0);
            var up = Vector3.up * lift;
            Quad(p0 + up, p1 + up, p2 + up, p3 + up, c, Vector3.up);
        }

        static void Wall(float a, float b, float radial, float aLo, float aHi, float bLo, float bHi)
        {
            if (aHi - aLo < 0.01f && bHi - bLo < 0.01f) return;
            Vector3 pa = Point(a, radial), pb = Point(b, radial);
            var out_ = Geo.Flat(pa + pb).normalized;
            Vector3 a0 = new Vector3(pa.x, aLo, pa.z), a1 = new Vector3(pa.x, aHi, pa.z);
            Vector3 b0 = new Vector3(pb.x, bLo, pb.z), b1 = new Vector3(pb.x, bHi, pb.z);
            int s = V.Count;
            V.Add(a0); V.Add(b0); V.Add(b1); V.Add(a1);
            Color lo = CliffFoot.linear, hi = CliffTop.linear;
            C.Add(lo); C.Add(lo); C.Add(hi); C.Add(hi);
            Face(s, s + 1, s + 2, out_);
            Face(s, s + 2, s + 3, out_);
        }

        static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, Vector3 facing)
        {
            int s = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            var lc = col.linear;
            C.Add(lc); C.Add(lc); C.Add(lc); C.Add(lc);
            Face(s, s + 1, s + 2, facing);
            Face(s, s + 2, s + 3, facing);
        }

        static void Tri(Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 facing)
        {
            int s = V.Count;
            V.Add(a); V.Add(b); V.Add(c);
            var lc = col.linear;
            C.Add(lc); C.Add(lc); C.Add(lc);
            Face(s, s + 1, s + 2, facing);
        }

        /// <summary>Adds a triangle wound so it faces the given way (Unity culls back faces).</summary>
        static void Face(int i0, int i1, int i2, Vector3 facing)
        {
            var n = Vector3.Cross(V[i1] - V[i0], V[i2] - V[i0]);
            if (Vector3.Dot(n, facing) >= 0) { T.Add(i0); T.Add(i1); T.Add(i2); }
            else { T.Add(i0); T.Add(i2); T.Add(i1); }
        }
    }
}
