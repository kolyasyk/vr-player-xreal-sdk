using System;
using System.IO;
using System.Xml;
using Unity.XR.XREAL;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;

namespace VrPlayer.EditorTools
{
    /// Unity.exe -batchmode -quit -executeMethod VrPlayer.EditorTools.BuildScript.BuildAndroid -appVersion 0.1
    public static class BuildScript
    {
        const string PackageName = "com.vrviewer.advanced";
        static readonly string XrLoader = typeof(XREALXRLoader).FullName;

        public static void ConfigureProject()
        {
            PlayerSettings.companyName = "vrviewer";
            PlayerSettings.productName = "VR Player Adv";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageName);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel31;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
            PlayerSettings.Android.forceSDCardPermission = true;
            PlayerSettings.Android.forceInternetPermission = true;
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed; // home-network servers
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.colorSpace = ColorSpace.Gamma;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.SetMobileMTRendering(NamedBuildTarget.Android, false);
            QualitySettings.vSyncCount = 0;
            EnableInputSystem();
            ConfigureIcons();
            ConfigureUrp();
            ConfigureXr();
            AssetDatabase.SaveAssets();
        }

        static void EnableInputSystem()
        {
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            settings.FindProperty("activeInputHandler").intValue = 1; // Input System only
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        // The pictures are drawn by tools/make_icon.py.
        static void ConfigureIcons()
        {
            var full = IconTexture("icon");
            var layers = new[] { IconTexture("background"), IconTexture("foreground") };
            var target = NamedBuildTarget.Android;
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(target))
            {
                var icons = PlayerSettings.GetPlatformIcons(target, kind);
                foreach (var icon in icons) icon.SetTextures(icon.maxLayerCount > 1 ? layers : new[] { full });
                PlayerSettings.SetPlatformIcons(target, kind, icons);
            }
        }

        static Texture2D IconTexture(string name)
        {
            var path = "Assets/Icon/" + name + ".png";
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void ConfigureUrp()
        {
            const string path = "Assets/Settings/Urp.asset";
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (!asset)
            {
                Directory.CreateDirectory("Assets/Settings");
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, "Assets/Settings/UrpRenderer.asset");
                ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
                asset = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(asset, path);
            }
            asset.msaaSampleCount = 1;
            asset.supportsHDR = false;
            EditorUtility.SetDirty(asset);
            GraphicsSettings.defaultRenderPipeline = asset;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
                QualitySettings.vSyncCount = 0;
            }
        }

        static void ConfigureXr()
        {
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
            if (!perTarget)
            {
                Directory.CreateDirectory("Assets/XR");
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettings.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }
            if (!perTarget.HasSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            var general = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            general.InitManagerOnStart = true;
            var manager = perTarget.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            if (!XRPackageMetadataStore.AssignLoader(manager, XrLoader, BuildTargetGroup.Android))
                throw new Exception("Could not assign XR loader " + XrLoader);
            EditorUtility.SetDirty(perTarget);
            ConfigureXreal();
        }

        static void ConfigureXreal()
        {
            if (!EditorBuildSettings.TryGetConfigObject(XREALSettings.k_SettingsKey, out XREALSettings settings) || !settings)
            {
                settings = ScriptableObject.CreateInstance<XREALSettings>();
                AssetDatabase.CreateAsset(settings, "Assets/XR/XREALSettings.asset");
                EditorBuildSettings.AddConfigObject(XREALSettings.k_SettingsKey, settings, true);
            }
            settings.InitialTrackingType = TrackingType.MODE_3DOF;   // the One Pro without XREAL Eye
            settings.StereoRendering = StereoRenderingMode.SinglePassInstanced;
            settings.VirtualController = null;                        // PhoneUI is the Beam Pro screen
            EditorUtility.SetDirty(settings);
        }

        public static void BuildAndroid()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-appVersion");
            if (i < 0 || i + 1 >= args.Length) throw new Exception("Pass -appVersion x.y");
            var version = args[i + 1];
            int code = (int)Math.Round(double.Parse(version, System.Globalization.CultureInfo.InvariantCulture) * 10);

            ConfigureProject();
            PlayerSettings.bundleVersion = version;
            PlayerSettings.Android.bundleVersionCode = code;
            SceneBuilder.BuildAll();

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { SceneBuilder.ScenePath },
                locationPathName = "Builds/VrPlayer-" + version + ".apk",
                target = BuildTarget.Android,
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("Build failed: " + report.summary.result);
            Debug.Log("BUILD OK " + report.summary.outputPath);
        }
    }

    /// All files access (folder browsing) and plain-http URLs.
    public sealed class ManifestPatch : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 100;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            const string ns = "http://schemas.android.com/apk/res/android";
            var file = Path.Combine(path, "src/main/AndroidManifest.xml");
            var doc = new XmlDocument();
            doc.Load(file);
            var root = doc.DocumentElement;
            var permission = doc.CreateElement("uses-permission");
            permission.SetAttribute("name", ns, "android.permission.MANAGE_EXTERNAL_STORAGE");
            root.AppendChild(permission);
            var application = (XmlElement)root.SelectSingleNode("application");
            application.SetAttribute("usesCleartextTraffic", ns, "true");
            // The folder picker (Assets/Plugins/Android/FolderPickerActivity.java).
            var picker = doc.CreateElement("activity");
            picker.SetAttribute("name", ns, "com.vrviewer.advanced.FolderPickerActivity");
            picker.SetAttribute("exported", ns, "false");
            picker.SetAttribute("theme", ns, "@android:style/Theme.Translucent.NoTitleBar");
            application.AppendChild(picker);
            doc.Save(file);
            // XREAL's nr_loader and nr_common AARs declare the same namespace, which AGP rejects by default.
            File.AppendAllText(Path.Combine(path, "../gradle.properties"), "\nandroid.uniquePackageNames=false\n");
        }
    }
}
