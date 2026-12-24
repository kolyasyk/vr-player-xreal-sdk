using System;
using System.Collections.Generic;
using System.IO;

namespace VrPlayer
{
    /// Suggests a preset from the file name and, failing that, the aspect ratio. A user choice always wins.
    public static class FormatDetector
    {
        static readonly char[] Separators = { '_', '-', '.', ' ', '(', ')', '[', ']' };

        public static FormatPreset Guess(string fileName, int width = 0, int height = 0)
        {
            var tokens = new HashSet<string>(Path.GetFileNameWithoutExtension(fileName ?? "")
                .ToLowerInvariant().Split(Separators, StringSplitOptions.RemoveEmptyEntries));
            float aspect = width > 0 && height > 0 ? (float)width / height : 0;
            bool Has(params string[] names) { foreach (var n in names) if (tokens.Contains(n)) return true; return false; }
            bool Near(float t) => aspect > 0 && Math.Abs(aspect - t) / t < 0.03f;

            int fisheye = 0;
            if (Has("fisheye220", "mkx220")) fisheye = 220;
            else if (Has("fisheye200", "mkx200")) fisheye = 200;
            else if (Has("fisheye190", "f190")) fisheye = 190;
            else if (Has("fisheye180", "f180")) fisheye = 180;
            else if (Has("fisheye")) fisheye = Has("220") ? 220 : Has("200") ? 200 : Has("190") ? 190 : 180;

            bool full = Has("fsbs", "ftb");
            StereoLayout? layout = null;
            if (Has("lr", "sbs", "3dh", "hsbs", "fsbs")) layout = StereoLayout.SBS;
            else if (Has("tb", "ou", "3dv", "htb", "ftb")) layout = StereoLayout.TB;
            else if (Has("mono", "2d")) layout = StereoLayout.Mono;

            string Suffix(StereoLayout l) => l.ToString().ToLowerInvariant();

            string id = null;
            if (fisheye != 0) id = layout == StereoLayout.Mono ? "fish200_mono" : "fish" + fisheye + "_sbs";
            else if (Has("360")) id = "eq360_" + Suffix(layout ?? (Near(1) ? StereoLayout.TB : StereoLayout.Mono));
            else if (Has("180")) id = "eq180_" + Suffix(layout ?? (Near(1) ? StereoLayout.Mono : StereoLayout.SBS));
            else if (layout == StereoLayout.SBS) id = full || Near(32f / 9f) ? "flat_sbs_full" : "flat_sbs_half";
            else if (layout == StereoLayout.TB) id = full ? "flat_tb_full" : "flat_tb_half";
            else if (Near(2)) id = "eq180_sbs";
            else if (Near(1)) id = "eq360_tb";
            else if (Near(32f / 9f)) id = "flat_sbs_full";
            else if (Near(16f / 9f)) id = "flat_2d";
            return FormatPresets.ById(id);
        }
    }
}
