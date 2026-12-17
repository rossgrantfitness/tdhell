using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TDFH
{
    /// <summary>Builds the level: a scorched plain, the spiral hill with the house on top, the hell portal at its foot, build pads and scenery.</summary>
    public static class MapBuilder
    {
        // Comic palette: a dark scorched plain so the bright hill, road and demons pop against it.
        static readonly Color Plain = new Color(.33f, .2f, .17f);
        static readonly Color PadLedge = new Color(.42f, .62f, .4f);
        static readonly Color PadRoad = new Color(.78f, .48f, .2f);
        static readonly Color Lava = new Color(1f, .4f, .08f);

        static Transform lights;

        public static void Build(GameManager gm)
        {
            var map = new GameObject("Map").transform;
            map.SetParent(gm.transform, false);
            lights = new GameObject("Lights").transform;
            lights.SetParent(map, false);
            // Static scenery goes under "Static" and gets merged into two meshes at the end (cheap to draw).
            var root = new GameObject("Static").transform;
            root.SetParent(map, false);

            gm.Lanes = new[] { Hill.BuildPath(out var portal, out gm.LanePhi) };
            gm.PortalPos = portal;

            Environment(gm);

            // The plain (kept separate from the merged statics so it never shadows itself). Its top sits just below y = 0
            // so it never z-fights the foot of the road.
            Prim.Make(PrimitiveType.Cube, map, new Vector3(0, -0.52f, 0), new Vector3(260, 1, 260), Plain, false, false).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Hill.BuildObject(map);

            var rng = new System.Random(7);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            // Scorch patches and glowing lava cracks on the plain.
            Color[] patch = { new Color(.27f, .16f, .14f), new Color(.4f, .26f, .2f), new Color(.22f, .12f, .12f) };
            for (int i = 0; i < 70; i++)
            {
                var p = RandomPlain(R, 6f, 75f);
                float s = R(4, 13);
                var g = Prim.Make(PrimitiveType.Cylinder, root, p + Vector3.up * (0.001f + (i % 8) * 0.0015f - 0.02f), new Vector3(s, 0.00001f, s * R(.5f, 1f)), patch[rng.Next(patch.Length)], false, false);
                g.transform.rotation = Quaternion.Euler(0, R(0, 180), 0);
            }
            for (int i = 0; i < 26; i++)
            {
                var p = RandomPlain(R, 8f, 70f);
                if (Geo.DistToPolyline(p, gm.Lanes[0]) < 5f) continue;
                float yaw = R(0, 180);
                for (int k = 0; k < 3; k++)
                {
                    var seg = Prim.Make(PrimitiveType.Cube, root, p + Quaternion.Euler(0, yaw, 0) * new Vector3(0, -0.01f, k * 2.2f), new Vector3(R(.15f, .35f), 0.02f, R(2f, 3f)), Lava, true, false);
                    seg.transform.rotation = Quaternion.Euler(0, yaw + R(-30, 30), 0);
                }
            }

            // The hell portal on the plain, facing the foot of the road.
            HellGate(root, portal, gm.Lanes[0][2] - portal, 1.3f);

            // Rocks and dead trees around the foot of the hill.
            for (int i = 0; i < 46; i++)
            {
                var p = RandomPlain(R, 2.5f, 26f);
                if (Geo.DistToPolyline(p, gm.Lanes[0]) < 6f || Geo.FlatDist(p, portal) < 9f) continue;
                if (rng.NextDouble() < 0.6)
                {
                    float s = R(1f, 3.2f);
                    var rock = Prim.Make(PrimitiveType.Cube, root, p + Vector3.up * s * 0.3f, new Vector3(s, s * R(.5f, .9f), s * R(.7f, 1.2f)), new Color(.45f, .32f, .28f) * R(.85f, 1.1f));
                    rock.transform.rotation = Quaternion.Euler(R(-12, 12), R(0, 90), R(-12, 12));
                }
                else DeadTree(root, p, R(2.5f, 4.5f), R);
            }

            // The house on the hilltop.
            gm.Core = Building.Create(gm.Cfg.Building("core"), Hill.HousePos, null, gm.transform);

            // Torches around the edge of the hilltop.
            for (int k = 0; k < 8; k++)
            {
                float a = Hill.StartAngle + 0.35f + k * Mathf.PI * 2f / 8f;
                var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (Hill.PlateauR - 0.8f) + Vector3.up * Hill.Top;
                Prim.Make(PrimitiveType.Cylinder, root, p + Vector3.up * 0.8f, new Vector3(0.18f, 0.8f, 0.18f), new Color(.3f, .2f, .15f));
                Prim.Make(PrimitiveType.Sphere, root, p + Vector3.up * 1.75f, Vector3.one * 0.45f, new Color(1f, .6f, .15f), true, false);
            }
            var hl = new GameObject("House Light").AddComponent<Light>();
            hl.transform.SetParent(lights, false);
            hl.transform.position = Hill.HousePos + Vector3.up * 6f;
            hl.type = LightType.Point; hl.color = new Color(1f, .8f, .55f); hl.range = 22; hl.intensity = 2.5f;

            // Build pads: turret pads on the ledges, wall/trap pads on the road.
            Hill.Pads((p, road, phi) => AddPad(gm, map, p, road, phi));

            Baker.Bake(root, "map_static", true);
        }

        static Vector3 RandomPlain(System.Func<float, float, float> R, float minOut, float maxOut)
        {
            float a = R(0, Mathf.PI * 2f), d = Hill.OuterR + R(minOut, maxOut);
            return new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
        }

        static void DeadTree(Transform root, Vector3 p, float h, System.Func<float, float, float> R)
        {
            var bark = new Color(.24f, .17f, .14f);
            var t = new GameObject("Tree").transform;
            t.SetParent(root, false);
            t.position = p;
            t.rotation = Quaternion.Euler(0, R(0, 360), R(-6, 6));
            Prim.Make(PrimitiveType.Cylinder, t, new Vector3(0, h * 0.5f, 0), new Vector3(0.35f, h * 0.5f, 0.35f), bark);
            for (int k = 0; k < 3; k++)
            {
                var b = Prim.Make(PrimitiveType.Cube, t, new Vector3(0, h * (0.55f + 0.15f * k), 0), new Vector3(0.14f, 0.14f, h * 0.45f), bark);
                b.transform.localRotation = Quaternion.Euler(-35f + 15f * k, k * 120f, 0);
                b.transform.localPosition += b.transform.localRotation * new Vector3(0, 0, h * 0.2f);
            }
        }

        static void AddPad(GameManager gm, Transform parent, Vector3 p, bool road, float phi)
        {
            var pad = new Pad { pos = p, lanePad = road, phi = phi };
            var size = road ? new Vector3(4.4f, 0.05f, 2.2f) : new Vector3(2.7f, 0.1f, 2.7f);
            var go = Prim.Make(PrimitiveType.Cube, parent, p + Vector3.up * 0.04f, size, road ? PadRoad : PadLedge, false, false); // pads stay separate: they recolor
            go.transform.rotation = Quaternion.LookRotation(Hill.Tangent(phi));
            pad.visual = go.GetComponent<Renderer>();
            gm.Pads.Add(pad);
        }

        public static void PaintPads(GameManager gm)
        {
            foreach (var pad in gm.Pads)
            {
                Color c = pad.lanePad ? PadRoad : PadLedge;
                bool glow = false;
                // Empty ledges light up when you can afford a turret (fixed colors only: every color is a cached material).
                if (pad.Empty && !pad.lanePad && gm.InMatch && gm.Scrap >= 100) { c = new Color(.5f, .95f, .5f); glow = gm.buildMode; }
                if (pad == gm.hoverPad) { c = new Color(.95f, .9f, .5f); glow = true; }
                if (pad == gm.selectedPad) { c = new Color(1f, .8f, .3f); glow = true; }
                var m = Mats.Get(c, glow);
                if (pad.visual.sharedMaterial != m) pad.visual.sharedMaterial = m;
            }
        }

        static void HellGate(Transform root, Vector3 p, Vector3 dir, float scale = 1f)
        {
            var g = new GameObject("Hell Portal").transform;
            g.SetParent(root, false);
            g.position = p;
            g.rotation = Quaternion.LookRotation(Geo.Flat(dir));
            g.localScale = Vector3.one * scale;
            var stone = new Color(.36f, .14f, .13f);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(-4f, 4f, -1), new Vector3(1.6f, 8f, 1.6f), stone);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(4f, 4f, -1), new Vector3(1.6f, 8f, 1.6f), stone);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(0, 8.4f, -1), new Vector3(10f, 1.4f, 1.8f), stone);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(-4.6f, 9.6f, -1), new Vector3(.5f, 2f, .5f), stone).transform.localRotation = Quaternion.Euler(0, 0, 20);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(4.6f, 9.6f, -1), new Vector3(.5f, 2f, .5f), stone).transform.localRotation = Quaternion.Euler(0, 0, -20);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(0, 3.9f, -1.2f), new Vector3(6.4f, 7.6f, 0.3f), new Color(.9f, .2f, .03f), true);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(0, 3.9f, -1.0f), new Vector3(4.4f, 5.8f, 0.3f), new Color(1f, .6f, .15f), true);
            Prim.Make(PrimitiveType.Cylinder, g, new Vector3(0, 0.02f, -2.5f), new Vector3(7, 0.01f, 5), new Color(.3f, .04f, .02f), false, false);
            var light = new GameObject("Portal Light").AddComponent<Light>();
            light.transform.SetParent(lights, false);
            light.transform.position = g.TransformPoint(new Vector3(0, 4, 2));
            light.type = LightType.Point; light.color = new Color(1f, .35f, .1f); light.range = 22; light.intensity = 6;
        }

        static void Environment(GameManager gm)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            // Warm smoky haze far away only; the hill itself stays clear and bright.
            RenderSettings.fogColor = new Color(.55f, .28f, .22f);
            float fm = gm.modifier != null ? gm.modifier.fogMult : 1f;
            RenderSettings.fogStartDistance = 110f * fm;
            RenderSettings.fogEndDistance = 260f * fm;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.62f, .56f, .6f);
            // Toon shader globals (raw multipliers, so vectors rather than colors): cool violet shadows, soft rim light.
            Shader.SetGlobalVector("_TDFH_ShadeColor", new Vector4(.6f, .52f, .72f, 1f));
            Shader.SetGlobalFloat("_TDFH_Rim", 0.3f);

            var cam = Camera.main;
            if (cam == null)
            {
                var cgo = new GameObject("Main Camera");
                cgo.tag = "MainCamera";
                cam = cgo.AddComponent<Camera>();
                cgo.AddComponent<AudioListener>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
            cam.fieldOfView = 40;
            cam.farClipPlane = 450;
            if (cam.GetComponent<CameraRig>() == null) cam.gameObject.AddComponent<CameraRig>();
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                // The camera sits ~95 m from the hill: shadows have to reach that far.
                urp.shadowDistance = Mathf.Max(urp.shadowDistance, 170f);
#if UNITY_WEBGL && !UNITY_EDITOR
                // Browsers have less GPU headroom: two shadow cascades instead of four.
                urp.shadowCascadeCount = 2;
#endif
            }
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            // Bloom (so glows pop), punchier contrast/saturation and a light vignette.
            var profile = Resources.Load<VolumeProfile>("TDFH_Volume");
            if (profile != null)
            {
                var vol = new GameObject("Post").AddComponent<Volume>();
                vol.transform.SetParent(gm.transform, false);
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }

            Light sun = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) sun = l;
            if (sun == null) { sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; }
            sun.color = new Color(1f, .9f, .78f);
            sun.intensity = 1.35f;
            sun.shadowStrength = 0.6f;
            sun.shadows = LightShadows.Soft;
            // Light from behind the camera's left shoulder, so the cliffs facing the camera are lit.
            sun.transform.rotation = Quaternion.Euler(50, 30, 0);

            // Drifting embers over the whole valley
            var ps = new GameObject("Embers").AddComponent<ParticleSystem>();
            ps.transform.SetParent(gm.transform, false);
            ps.transform.position = new Vector3(0, 0.5f, 0);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.duration = 5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.25f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .5f, .1f), new Color(1f, .8f, .3f));
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 70;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(130, 1, 130);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.5f, 1.5f); vel.y = new ParticleSystem.MinMaxCurve(1f, 2.5f); vel.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Mats.Get(new Color(1f, .55f, .15f), true);
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }
    }
}
