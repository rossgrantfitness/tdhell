using System.IO;
using TDFH;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>One-click project setup and Windows build. Also callable from the command line (-executeMethod).</summary>
public static class TDFHSetup
{
    const string ScenePath = "Assets/Scenes/Main.unity";
    const string ConfigPath = "Assets/Resources/GameConfig.asset";

    [MenuItem("TDFH/Setup Project")]
    public static void Setup()
    {
        Directory.CreateDirectory("Assets/Resources");
        Directory.CreateDirectory("Assets/Scenes");
        AssetDatabase.Refresh();

        // Comic look: cel-shaded bodies, unlit glows, and a full-screen ink outline.
        MakeMat("Assets/Resources/TDFH_Lit.mat", "TDFH/Toon");
        MakeMat("Assets/Resources/TDFH_Unlit.mat", "TDFH/Glow");
        var ink = MakeMat("Assets/Resources/TDFH_Ink.mat", "TDFH/InkOutline");
        MakeVolumeProfile();
        SetupRenderer(ink);

        var existing = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
        if (existing == null)
        {
            var c = ScriptableObject.CreateInstance<GameConfig>();
            c.FillDefaults();
            AssetDatabase.CreateAsset(c, ConfigPath);
        }
        else if (existing.MergeDefaults())
        {
            // New content added in code (e.g. the Butcher, boss waves) is written into the tunable asset.
            EditorUtility.SetDirty(existing);
            Debug.Log("[TDFH] GameConfig: merged new defaults");
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cam = new GameObject("Main Camera");
        cam.tag = "MainCamera";
        cam.AddComponent<Camera>();
        cam.AddComponent<AudioListener>();
        cam.transform.position = new Vector3(-40, 30, 0);
        cam.transform.rotation = Quaternion.Euler(52, 70, 0);
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.transform.rotation = Quaternion.Euler(48, -35, 0);
        new GameObject("Game").AddComponent<GameManager>();
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 70;
        RenderSettings.fogEndDistance = 230;
        RenderSettings.fogColor = new Color(.62f, .3f, .22f);
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        PlayerSettings.productName = "Tower Defense Force: Hell";
        PlayerSettings.companyName = "Ashford Enclave";
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.defaultScreenWidth = 1920;
        PlayerSettings.defaultScreenHeight = 1080;
        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets();
        Debug.Log("[TDFH] Setup complete");
    }

    static Material MakeMat(string path, string shaderName)
    {
        var sh = Shader.Find(shaderName);
        if (sh == null) { Debug.LogError("[TDFH] Missing shader " + shaderName); return null; }
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        else if (m.shader != sh) { m.shader = sh; EditorUtility.SetDirty(m); }
        return m;
    }

    /// <summary>Bloom for glows plus a punchier grade. Saved as an asset so URP keeps the post-processing variants in builds.</summary>
    static void MakeVolumeProfile()
    {
        const string path = "Assets/Resources/TDFH_Volume.asset";
        var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (p == null) { p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, path); }
        T Get<T>() where T : VolumeComponent
        {
            if (!p.TryGet<T>(out var c)) { c = p.Add<T>(true); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, p); }
            c.active = true;
            return c;
        }
        var bloom = Get<Bloom>();
        bloom.threshold.Override(1.05f); bloom.intensity.Override(0.85f); bloom.scatter.Override(0.6f);
        var grade = Get<ColorAdjustments>();
        grade.postExposure.Override(0.1f); grade.contrast.Override(14f); grade.saturation.Override(20f);
        var vig = Get<Vignette>();
        vig.intensity.Override(0.2f); vig.smoothness.Override(0.45f);
        EditorUtility.SetDirty(p);
    }

    /// <summary>PC renderer: plain Forward (the toon shader lights per object), no SSAO murk, plus the ink outline pass.</summary>
    static void SetupRenderer(Material ink)
    {
        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
        if (rd == null || ink == null) { Debug.LogError("[TDFH] PC_Renderer or ink material missing"); return; }
        rd.renderingMode = RenderingMode.Forward;
        foreach (var f in rd.rendererFeatures)
            if (f != null && f.GetType().Name == "ScreenSpaceAmbientOcclusion") f.SetActive(false);
        var feat = rd.rendererFeatures.Find(f => f != null && f.name == "InkOutline") as FullScreenPassRendererFeature;
        if (feat == null)
        {
            feat = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
            feat.name = "InkOutline";
            AssetDatabase.AddObjectToAsset(feat, rd);
            rd.rendererFeatures.Add(feat);
        }
        feat.passMaterial = ink;
        feat.passIndex = 0;
        feat.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingTransparents;
        feat.fetchColorBuffer = true;
        feat.requirements = ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal;
        feat.SetActive(true);

        // Keep the renderer's feature map (local file ids) in step with the feature list.
        var so = new SerializedObject(rd);
        so.Update();
        var list = so.FindProperty("m_RendererFeatures");
        var map = so.FindProperty("m_RendererFeatureMap");
        map.arraySize = list.arraySize;
        for (int i = 0; i < list.arraySize; i++)
        {
            var obj = list.GetArrayElementAtIndex(i).objectReferenceValue;
            if (obj != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out string _, out long id))
                map.GetArrayElementAtIndex(i).longValue = id;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(feat);
        EditorUtility.SetDirty(rd);
    }

    [MenuItem("TDFH/Build Windows")]
    public static void Build()
    {
        Setup();
        var opts = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Builds/Windows/TowerDefenseForceHell.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log($"[TDFH] Build {report.summary.result}: {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors");
        if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    /// <summary>Browser build: Builds/WebGL/index.html plus Build/ files. Gzip with in-browser decompression, so any static host works.</summary>
    [MenuItem("TDFH/Build Web (WebGL)")]
    public static void BuildWebGL()
    {
        Setup();
        PlayerSettings.WebGL.template = "PROJECT:TDFH";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = false;
        PlayerSettings.WebGL.nameFilesAsHashes = false;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        // The Input System and JsonUtility rely on reflection; keep code stripping gentle.
        PlayerSettings.SetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.WebGL, ManagedStrippingLevel.Minimal);
        var opts = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Builds/WebGL",
            target = BuildTarget.WebGL,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log($"[TDFH] WebGL Build {report.summary.result}: {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors");
        if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
