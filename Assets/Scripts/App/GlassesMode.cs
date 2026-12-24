using UnityEngine;

namespace VrPlayer
{
    /// Works out what the glasses are showing from the size of their display: full 3D (side by side) is
    /// 3840x1080, plain 2D is 1920x1080. The XREAL SDK cannot change this on the One Pro (the calls are
    /// rejected as unsupported), so the app only detects it.
    public static class GlassesMode
    {
        public enum State { NoGlasses, TwoD, Full3D }

        public static State Current { get; private set; } = State.NoGlasses;
        public static Vector2Int Size { get; private set; }

        public static void Poll()
        {
            var size = Vector2Int.zero;
            if (Application.platform == RuntimePlatform.Android)
            {
                try
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    using var manager = activity.Call<AndroidJavaObject>("getSystemService", "display");
                    var displays = manager.Call<AndroidJavaObject[]>("getDisplays");
                    foreach (var d in displays)
                    {
                        using (d)
                        {
                            if (d.Call<int>("getDisplayId") == 0) continue;
                            using var mode = d.Call<AndroidJavaObject>("getMode");
                            int w = mode.Call<int>("getPhysicalWidth"), h = mode.Call<int>("getPhysicalHeight");
                            if (w > size.x) size = new Vector2Int(w, h);
                        }
                    }
                }
                catch (System.Exception e) { Debug.LogWarning("Glasses display check failed: " + e.Message); }
            }
            Size = size;
            var now = size.x == 0 ? State.NoGlasses : size.x >= size.y * 3 ? State.Full3D : State.TwoD;
            if (now != Current) Debug.Log($"VrPlayer glasses display {size.x}x{size.y} -> {now}");
            Current = now;
        }

        public static string Describe() => Current switch
        {
            State.Full3D => "Glasses: full 3D mode",
            State.TwoD => "Glasses are in 2D mode. Switch them to full 3D (Nebula or the glasses button), or the picture will be wrong.",
            _ => "No glasses connected",
        };
    }
}
