using System;
using UnityEngine;

namespace VrPlayer
{
    /// Opens Android's own folder picker. The answer arrives from FolderPickerActivity.java as a message
    /// to this object, with the chosen folder's file path (empty when cancelled or unsupported).
    public sealed class FolderPicker : MonoBehaviour
    {
        public const string ObjectName = "FolderPicker";

        public event Action<string> Picked;

        public static FolderPicker Create() => new GameObject(ObjectName).AddComponent<FolderPicker>();

        public bool Open()
        {
            if (Application.platform != RuntimePlatform.Android) return false;
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var intent = new AndroidJavaObject("android.content.Intent");
            intent.Call<AndroidJavaObject>("setClassName", Application.identifier, "com.vrviewer.advanced.FolderPickerActivity").Dispose();
            intent.Call<AndroidJavaObject>("putExtra", "receiver", ObjectName).Dispose();
            activity.Call("startActivity", intent);
            return true;
        }

        // Called by UnitySendMessage.
        void OnFolderPicked(string path) => Picked?.Invoke(path);
    }
}
