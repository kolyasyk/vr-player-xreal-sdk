using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.XR;

namespace VrPlayer
{
    /// Bootstrap. References are assigned by SceneBuilder.
    public sealed class AppRoot : MonoBehaviour
    {
        public Camera head;
        public Canvas phoneCanvas;
        public VideoScreen screen;

        void Start()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Application.targetFrameRate = 60;
            // With the glasses attached the app has a window on each display, so Unity can think it lost
            // focus while the user is touching the phone. Never drop input for that.
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var store = new MediaStore(Path.Combine(Application.persistentDataPath, "media.json"));
            // Default actions assigned at edit time are not saved with the scene, so assign them here.
            var input = FindAnyObjectByType<InputSystemUIInputModule>();
            if (input)
            {
                input.AssignDefaultActions();
                // Beam Pro fingers arrive as a Pen. In the default "unified pointer" mode the XREAL controller's
                // constant tracking input throws the pen pointer away mid-press, so clicks never fire.
                input.pointerBehavior = UIPointerBehavior.AllPointersAsIs;
                input.trackedDevicePosition = null;
                input.trackedDeviceOrientation = null;
            }

            screen.Init(head.transform);
            VideoScreen.SetFilter(store.Settings.videoFilter);
            var player = gameObject.AddComponent<PlayerController>();
            player.Init(store, screen);
            var thumbs = gameObject.AddComponent<ThumbnailService>();
            thumbs.Init(store);
            var hud = gameObject.AddComponent<Hud>();
            hud.Init(head);
            gameObject.AddComponent<PhoneUI>().Init(phoneCanvas, store, player, screen, thumbs, hud);
            Debug.Log("VrPlayer started, version " + Application.version);
            StartCoroutine(LogEyeSize());
        }

        IEnumerator LogEyeSize()
        {
            yield return new WaitForSeconds(5f);
            Debug.Log($"VrPlayer eye texture {XRSettings.eyeTextureWidth}x{XRSettings.eyeTextureHeight}, " +
                      $"scale {XRSettings.eyeTextureResolutionScale:0.00}");
        }
    }
}
