using System.IO;
using TDFH;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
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

        MakeMat("Assets/Resources/TDFH_Lit.mat", "Universal Render Pipeline/Lit");
        MakeMat("Assets/Resources/TDFH_Unlit.mat", "Universal Render Pipeline/Unlit");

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
        RenderSettings.fogStartDistance = 30;
        RenderSettings.fogEndDistance = 120;
        RenderSettings.fogColor = new Color(.19f, .11f, .08f);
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

    static void MakeMat(string path, string shaderName)
    {
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        var sh = Shader.Find(shaderName);
        if (sh == null) { Debug.LogError("[TDFH] Missing shader " + shaderName); return; }
        AssetDatabase.CreateAsset(new Material(sh), path);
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
}
