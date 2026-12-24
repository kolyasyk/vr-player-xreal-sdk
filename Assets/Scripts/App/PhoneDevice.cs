using UnityEngine;

namespace VrPlayer
{
    /// Beam Pro specifics that need Android calls.
    public static class PhoneDevice
    {
        static AndroidJavaObject Activity
        {
            get
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                return player.GetStatic<AndroidJavaObject>("currentActivity");
            }
        }

        /// Asks the launcher to pin an icon; Android shows its own confirmation. False if unsupported.
        public static bool AddHomeShortcut()
        {
            if (Application.platform != RuntimePlatform.Android) return false;
            using var activity = Activity;
            using var shortcutClass = new AndroidJavaClass("android.content.pm.ShortcutManager");
            using var manager = activity.Call<AndroidJavaObject>("getSystemService", "shortcut");
            if (!manager.Call<bool>("isRequestPinShortcutSupported")) return false;

            using var packages = activity.Call<AndroidJavaObject>("getPackageManager");
            using var intent = packages.Call<AndroidJavaObject>("getLaunchIntentForPackage", Application.identifier);
            using var info = activity.Call<AndroidJavaObject>("getApplicationInfo");
            using var iconClass = new AndroidJavaClass("android.graphics.drawable.Icon");
            using var icon = iconClass.CallStatic<AndroidJavaObject>("createWithResource", activity, info.Get<int>("icon"));
            using var builder = new AndroidJavaObject("android.content.pm.ShortcutInfo$Builder", activity, "vrplayer");
            builder.Call<AndroidJavaObject>("setShortLabel", Application.productName).Dispose();
            builder.Call<AndroidJavaObject>("setIcon", icon).Dispose();
            builder.Call<AndroidJavaObject>("setIntent", intent).Dispose();
            using var shortcut = builder.Call<AndroidJavaObject>("build");
            return manager.Call<bool>("requestPinShortcut", shortcut, null);
        }

        /// Starts the app again in a fresh process shortly after this one is killed, so the XR session is rebuilt.
        public static void Restart()
        {
            if (Application.platform != RuntimePlatform.Android) return;
            using var activity = Activity;
            using var packages = activity.Call<AndroidJavaObject>("getPackageManager");
            using var intent = packages.Call<AndroidJavaObject>("getLaunchIntentForPackage", Application.identifier);
            intent.Call<AndroidJavaObject>("addFlags", 0x10000000 | 0x00008000).Dispose();   // NEW_TASK | CLEAR_TASK
            using var pending = new AndroidJavaClass("android.app.PendingIntent")
                .CallStatic<AndroidJavaObject>("getActivity", activity, 0, intent, 0x08000000 | 0x04000000);   // UPDATE_CURRENT | IMMUTABLE
            using var alarms = activity.Call<AndroidJavaObject>("getSystemService", "alarm");
            using var clock = new AndroidJavaClass("java.lang.System");
            alarms.Call("set", 0, clock.CallStatic<long>("currentTimeMillis") + 800, pending);   // RTC
            using var process = new AndroidJavaClass("android.os.Process");
            process.CallStatic("killProcess", process.CallStatic<int>("myPid"));
        }
    }
}
