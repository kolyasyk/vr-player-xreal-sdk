using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace VrPlayer.EditorTools
{
    /// Generates Main.unity and its materials from code. Safe to re-run.
    public static class SceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("VR Player/Build Scene")]
        public static void BuildAll()
        {
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory("Assets/Materials");
            var material = Material("Assets/Materials/VrVideo.mat", "VrPlayer/Video");
            AlwaysInclude("Hidden/VrPlayer/Thumb");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var origin = new GameObject("XR Origin");
            var head = new GameObject("Head Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            head.transform.SetParent(origin.transform, false);
            var camera = head.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 200f;
            camera.fieldOfView = 25f;

            var driver = head.AddComponent<TrackedPoseDriver>();
            var position = new InputAction("HeadPosition", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
            var rotation = new InputAction("HeadRotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
            driver.positionInput = new InputActionProperty(position);
            driver.rotationInput = new InputActionProperty(rotation);

            var screen = new GameObject("Video").AddComponent<VideoScreen>();
            screen.material = material;

            var canvasObject = new GameObject("Phone Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            // The Beam Pro screen: its own camera that never renders to the glasses and never sees the video.
            const int uiLayer = 5;
            camera.cullingMask = ~(1 << uiLayer);
            var uiCamera = new GameObject("Phone Camera", typeof(Camera)).GetComponent<Camera>();
            uiCamera.clearFlags = CameraClearFlags.SolidColor;
            uiCamera.backgroundColor = Color.black;
            uiCamera.cullingMask = 1 << uiLayer;
            uiCamera.depth = 10;
            uiCamera.GetUniversalAdditionalCameraData().allowXRRendering = false;

            canvasObject.layer = uiLayer;
            var canvas = canvasObject.GetComponent<Canvas>();
            // Overlay, not ScreenSpaceCamera: with XR running, a camera canvas takes the glasses' 1920x1080
            // shape and gets stretched over the phone. The phone camera only clears the screen.
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0;

            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var app = new GameObject("AppRoot").AddComponent<AppRoot>();
            app.head = camera;
            app.phoneCanvas = canvas;
            app.screen = screen;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
        }

        static Material Material(string path, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (!shader) throw new System.Exception("Missing shader " + shaderName);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) AssetDatabase.CreateAsset(material = new Material(shader), path);
            material.shader = shader;
            return material;
        }

        /// Shaders found only by name at runtime must be listed or the build strips them.
        static void AlwaysInclude(string shaderName)
        {
            var shader = Shader.Find(shaderName);
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var list = settings.FindProperty("m_AlwaysIncludedShaders");
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) return;
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
