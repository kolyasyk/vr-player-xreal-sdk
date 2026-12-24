using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace VrPlayer
{
    public struct BrowseItem { public string Path, Name; public bool IsFolder; public long Size; }

    public static class FileBrowser
    {
        static readonly string[] Extensions = { ".mp4", ".mkv", ".mov", ".webm", ".ts", ".m4v" };

        public static bool IsVideo(string name) =>
            Extensions.Contains(System.IO.Path.GetExtension(name).ToLowerInvariant());

        /// Videos in a folder and everything below it. Slow on big drives: call it off the main thread.
        public static (int count, long bytes) CountVideos(string folder)
        {
            int count = 0;
            long bytes = 0;
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*", options))
                {
                    var name = System.IO.Path.GetFileName(file);
                    if (!name.StartsWith(".") && IsVideo(name))
                    {
                        count++;
                        try { bytes += new FileInfo(file).Length; } catch (Exception) { }
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("Cannot count " + folder + ": " + e.Message); }
            return (count, bytes);
        }

        static BrowseItem Folder(string path, string name) => new BrowseItem { Path = path, Name = name, IsFolder = true };

        /// Folders first, then videos.
        /// A path in the folder that does not exist yet: "clip.mp4" becomes "clip (1).mp4" if taken.
        public static string UniquePath(string folder, string name)
        {
            var candidate = System.IO.Path.Combine(folder, name);
            for (int i = 1; File.Exists(candidate); i++)
                candidate = System.IO.Path.Combine(folder, System.IO.Path.GetFileNameWithoutExtension(name) + " (" + i + ")" + System.IO.Path.GetExtension(name));
            return candidate;
        }

        public static List<BrowseItem> List(string folder)
        {
            var items = new List<BrowseItem>();
            var info = new DirectoryInfo(folder);
            foreach (var d in info.GetDirectories())
                if (!d.Name.StartsWith(".")) items.Add(Folder(d.FullName, d.Name));
            foreach (var f in info.GetFiles())
                if (!f.Name.StartsWith(".") && IsVideo(f.Name))
                    items.Add(new BrowseItem { Path = f.FullName, Name = f.Name, Size = f.Length });
            return items.OrderBy(i => !i.IsFolder).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    /// "All files access" so plain file paths work.
    public static class StorageAccess
    {
        public static bool Granted
        {
            get
            {
                if (Application.platform != RuntimePlatform.Android) return true;
                using var env = new AndroidJavaClass("android.os.Environment");
                return env.CallStatic<bool>("isExternalStorageManager");
            }
        }

        public static void Request()
        {
            if (Application.platform != RuntimePlatform.Android) return;
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var uriClass = new AndroidJavaClass("android.net.Uri");
            using var uri = uriClass.CallStatic<AndroidJavaObject>("parse", "package:" + Application.identifier);
            using var intent = new AndroidJavaObject("android.content.Intent",
                "android.settings.MANAGE_APP_ALL_FILES_ACCESS_PERMISSION", uri);
            activity.Call("startActivity", intent);
        }
    }
}
