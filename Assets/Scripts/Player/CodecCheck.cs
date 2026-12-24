using System;
using UnityEngine;

namespace VrPlayer
{
    /// Asks Android before playback whether this phone has a decoder for a local file's video track,
    /// so the user gets a clear reason instead of a player that never starts.
    public static class CodecCheck
    {
        public struct Result
        {
            public string Summary;   // "AV1 4320x2160 at 60 fps", null if the file could not be read
            public string Problem;   // set when no decoder can play it
        }

        public static string CodecName(string mime)
        {
            switch (mime)
            {
                case "video/av01": return "AV1";
                case "video/hevc": return "H.265 (HEVC)";
                case "video/avc": return "H.264";
                case "video/x-vnd.on2.vp9": return "VP9";
                case "video/x-vnd.on2.vp8": return "VP8";
                case "video/mp4v-es": return "MPEG-4";
                default: return mime.Replace("video/", "");
            }
        }

        public static string Describe(string mime, int width, int height, int fps) =>
            CodecName(mime) + " " + width + "x" + height + (fps > 0 ? " at " + fps + " fps" : "");

        public static Result Probe(string path)
        {
            var result = new Result();
            if (Application.platform != RuntimePlatform.Android) return result;
            try
            {
                using var extractor = new AndroidJavaObject("android.media.MediaExtractor");
                extractor.Call("setDataSource", path);
                int tracks = extractor.Call<int>("getTrackCount");
                for (int i = 0; i < tracks; i++)
                {
                    using var format = extractor.Call<AndroidJavaObject>("getTrackFormat", i);
                    var mime = format.Call<string>("getString", "mime");
                    if (mime == null || !mime.StartsWith("video/")) continue;

                    int width = format.Call<int>("getInteger", "width");
                    int height = format.Call<int>("getInteger", "height");
                    int fps = 0;
                    try { if (format.Call<bool>("containsKey", "frame-rate")) fps = Mathf.RoundToInt(format.Call<float>("getFloat", "frame-rate")); }
                    catch (Exception) { try { fps = format.Call<int>("getInteger", "frame-rate"); } catch (Exception) { } }

                    result.Summary = Describe(mime, width, height, fps);
                    using var mediaFormat = new AndroidJavaClass("android.media.MediaFormat")
                        .CallStatic<AndroidJavaObject>("createVideoFormat", mime, width, height);
                    if (fps > 0) mediaFormat.Call("setInteger", "frame-rate", fps);
                    using var codecs = new AndroidJavaObject("android.media.MediaCodecList", 0);
                    var decoder = codecs.Call<string>("findDecoderForFormat", mediaFormat);
                    Debug.Log($"VrPlayer codec check: {result.Summary}, decoder {decoder ?? "none"}");
                    if (decoder == null)
                        result.Problem = "This phone cannot decode " + result.Summary + ".\n" + Advice(mime);
                    return result;
                }
            }
            catch (Exception e) { Debug.LogWarning("Codec check failed: " + e.Message); }
            return result;
        }

        static string Advice(string mime) =>
            mime == "video/av01"
                ? "The Beam Pro has no hardware AV1 decoder, and its software decoder only manages about 1080p at 30 fps."
                  + "\nConvert the file to H.265 (HEVC) on a PC to play it."
                : "Convert the file to H.265 (HEVC) or H.264 on a PC to play it.";
    }
}
