#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;

namespace ARFps.EditorTools
{
    /// <summary>One-call Android build: creates the (empty) boot scene, enables ARCore, applies Player settings, builds the APK.</summary>
    public static class BuildScript
    {
        [MenuItem("AR Arena/Build Android APK")]
        public static void BuildAndroid()
        {
            Configure();
            string path = Arg("-customBuildPath") ?? "build/Android/ARArenaFPS.apk";
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? "build/Android");
            var opts = new BuildPlayerOptions { scenes = new[] { "Assets/Scenes/Main.unity" }, locationPathName = path, target = BuildTarget.Android, options = BuildOptions.None };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("Build result: " + report.summary.result + ", size " + report.summary.totalSize);
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }

        public static void Configure()
        {
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };

            PlayerSettings.companyName = "ARArena"; PlayerSettings.productName = "AR Arena FPS";
            var t = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(t, "com.ararena.fps");
            PlayerSettings.SetScriptingBackend(t, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.forceInternetPermission = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.SetManagedStrippingLevel(t, ManagedStrippingLevel.Minimal);
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            AlwaysInclude("Unlit/Color"); AlwaysInclude("Sprites/Default"); AlwaysInclude("UI/Default");
            SetupXR();
            AssetDatabase.SaveAssets();
        }

        static void AlwaysInclude(string shaderName)
        {
            var sh = Shader.Find(shaderName); if (sh == null) return;
            var gs = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs); var arr = so.FindProperty("m_AlwaysIncludedShaders");
            for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) return;
            arr.arraySize++; arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh; so.ApplyModifiedProperties();
        }

        static void SetupXR()
        {
            var group = BuildTargetGroup.Android;
            const string key = "com.unity.xr.management.loader_settings";
            if (!EditorBuildSettings.TryGetConfigObject(key, out XRGeneralSettingsPerBuildTarget per) || per == null)
            {
                per = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                Directory.CreateDirectory("Assets/XR");
                AssetDatabase.CreateAsset(per, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(key, per, true);
            }
            if (!per.HasSettingsForBuildTarget(group)) per.CreateDefaultSettingsForBuildTarget(group);
            if (!per.HasManagerSettingsForBuildTarget(group)) per.CreateDefaultManagerSettingsForBuildTarget(group);
            var general = per.SettingsForBuildTarget(group); general.InitManagerOnStart = true;
            var mgr = per.ManagerSettingsForBuildTarget(group);
            if (!XRPackageMetadataStore.AssignLoader(mgr, "UnityEngine.XR.ARCore.ARCoreLoader", group))
                Debug.LogError("Could not assign ARCoreLoader in XR Plug-in Management.");
            EditorUtility.SetDirty(per); EditorUtility.SetDirty(general); EditorUtility.SetDirty(mgr);
        }
    }
}
#endif
