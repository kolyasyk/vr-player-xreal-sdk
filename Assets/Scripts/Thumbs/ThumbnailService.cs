using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace VrPlayer
{
    /// One thumbnail at a time: grab a frame on a worker thread, de-warp it to the left eye's view.
    public sealed class ThumbnailService : MonoBehaviour
    {
        const long RegenerateAfterMs = 30000;
        MediaStore _store;
        Material _material;
        readonly Queue<(MediaEntry, Action<string>)> _queue = new Queue<(MediaEntry, Action<string>)>();
        readonly HashSet<string> _failed = new HashSet<string>();
        bool _running;

        public void Init(MediaStore store)
        {
            _store = store;
            var shader = Shader.Find("Hidden/VrPlayer/Thumb");
            if (shader) _material = new Material(shader);
        }

        public void Request(MediaEntry entry, Action<string> done)
        {
            long wanted = entry.lastPositionMs > 0 ? entry.lastPositionMs : -1;
            bool fresh = !string.IsNullOrEmpty(entry.thumbPath) && File.Exists(entry.thumbPath) &&
                         (wanted < 0 || Math.Abs(wanted - entry.thumbPositionMs) <= RegenerateAfterMs);
            if (fresh) { done(entry.thumbPath); return; }
            if (entry.sourceType != "local" || _failed.Contains(entry.key) || !_material) return;
            _queue.Enqueue((entry, done));
            if (!_running) StartCoroutine(Run());
        }

        public void CancelPending() => _queue.Clear();

        IEnumerator Run()
        {
            _running = true;
            while (_queue.Count > 0)
            {
                var (entry, done) = _queue.Dequeue();
                var path = entry.key;
                long position = entry.lastPositionMs;
                var grab = Task.Run(() => GrabFrame(path, position));
                while (!grab.IsCompleted) yield return null;
                if (grab.IsFaulted || grab.Result.jpeg == null) { _failed.Add(path); continue; }
                try
                {
                    var file = Render(entry, grab.Result.jpeg);
                    entry.thumbPath = file;
                    entry.thumbPositionMs = grab.Result.positionMs;
                    _store.MarkDirty();
                    done(file);
                }
                catch (Exception e) { Debug.LogWarning("Thumbnail failed: " + e.Message); _failed.Add(path); }
                yield return null;
            }
            _running = false;
        }

        static (byte[] jpeg, long positionMs) GrabFrame(string path, long positionMs)
        {
            if (Application.platform != RuntimePlatform.Android) return (null, 0);
            AndroidJNI.AttachCurrentThread();
            try
            {
                using var retriever = new AndroidJavaObject("android.media.MediaMetadataRetriever");
                retriever.Call("setDataSource", path);
                if (positionMs <= 0)
                {
                    long.TryParse(retriever.Call<string>("extractMetadata", 9), out var duration); // METADATA_KEY_DURATION
                    positionMs = duration / 2;
                }
                int.TryParse(retriever.Call<string>("extractMetadata", 18), out var w);
                int.TryParse(retriever.Call<string>("extractMetadata", 19), out var h);
                int width = 1280, height = w > 0 && h > 0 ? Math.Max(2, 1280 * h / w) : 720;
                // 2 = OPTION_CLOSEST_SYNC
                using var bitmap = retriever.Call<AndroidJavaObject>("getScaledFrameAtTime", positionMs * 1000L, 2, width, height);
                if (bitmap == null) return (null, 0);
                using var stream = new AndroidJavaObject("java.io.ByteArrayOutputStream");
                using var format = new AndroidJavaClass("android.graphics.Bitmap$CompressFormat");
                using var jpegFormat = format.GetStatic<AndroidJavaObject>("JPEG");
                bitmap.Call<bool>("compress", jpegFormat, 90, stream);
                var signed = stream.Call<sbyte[]>("toByteArray");
                var bytes = new byte[signed.Length];
                Buffer.BlockCopy(signed, 0, bytes, 0, signed.Length);
                return (bytes, positionMs);
            }
            finally { AndroidJNI.DetachCurrentThread(); }
        }

        string Render(MediaEntry entry, byte[] jpeg)
        {
            var frame = new Texture2D(2, 2);
            frame.LoadImage(jpeg);
            frame.wrapMode = TextureWrapMode.Clamp;
            var preset = FormatPresets.ById(entry.formatId)
                         ?? FormatDetector.Guess(entry.displayName, frame.width, frame.height)
                         ?? FormatPresets.Default;
            _material.SetInt("_Projection", (int)preset.Projection);
            _material.SetInt("_Layout", (int)preset.Layout);
            _material.SetFloat("_Coverage", preset.CoverageDeg * Mathf.Deg2Rad);
            _material.SetFloat("_Yaw", entry.offsetYawDeg * Mathf.Deg2Rad);
            _material.SetFloat("_Pitch", entry.offsetPitchDeg * Mathf.Deg2Rad);

            var target = RenderTexture.GetTemporary(480, 270, 0);
            Graphics.Blit(frame, target, _material);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var result = new Texture2D(480, 270, TextureFormat.RGB24, false);
            result.ReadPixels(new Rect(0, 0, 480, 270), 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);

            var dir = Path.Combine(Application.temporaryCachePath, "thumbs");
            Directory.CreateDirectory(dir);
            using var sha = SHA1.Create();
            var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(entry.key))).Replace("-", "");
            var file = Path.Combine(dir, hash + "_" + entry.lastPositionMs + ".png");
            File.WriteAllBytes(file, result.EncodeToPNG());
            Destroy(frame);
            Destroy(result);
            return file;
        }
    }
}
