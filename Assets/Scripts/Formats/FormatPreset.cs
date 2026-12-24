using System.Collections.Generic;

namespace VrPlayer
{
    public enum Projection { Flat, Equirect, Fisheye }
    public enum StereoLayout { Mono, SBS, TB }
    public enum Packing { Half, Full }

    public sealed class FormatPreset
    {
        public readonly string Id, Label;   // Id is stored on disk: never rename.
        public readonly Projection Projection;
        public readonly StereoLayout Layout;
        public readonly float CoverageDeg;
        public readonly Packing Packing;

        public FormatPreset(string id, string label, Projection p, StereoLayout l, float coverage = 0, Packing packing = Packing.Full)
        { Id = id; Label = label; Projection = p; Layout = l; CoverageDeg = coverage; Packing = packing; }

        public bool IsFlat => Projection == Projection.Flat;

        /// Width / height of one eye's picture for a flat preset.
        public float FlatAspect(int w, int h)
        {
            if (w <= 0 || h <= 0) return 16f / 9f;
            float frame = (float)w / h;
            if (Packing == Packing.Half || Layout == StereoLayout.Mono) return frame;
            return Layout == StereoLayout.SBS ? frame / 2f : frame * 2f;
        }
    }

    public static class FormatPresets
    {
        static FormatPreset Flat(string id, string label, StereoLayout l, Packing p = Packing.Full) =>
            new FormatPreset(id, label, Projection.Flat, l, 0, p);
        static FormatPreset Eq(string id, string label, StereoLayout l, float c) =>
            new FormatPreset(id, label, Projection.Equirect, l, c);
        static FormatPreset Fish(string id, string label, StereoLayout l, float c) =>
            new FormatPreset(id, label, Projection.Fisheye, l, c);

        public static readonly IReadOnlyList<FormatPreset> All = new[]
        {
            Flat("flat_2d", "2D", StereoLayout.Mono),
            Flat("flat_sbs_half", "3D SBS (half)", StereoLayout.SBS, Packing.Half),
            Flat("flat_sbs_full", "3D SBS (full)", StereoLayout.SBS),
            Flat("flat_tb_half", "3D Top-Bottom (half)", StereoLayout.TB, Packing.Half),
            Flat("flat_tb_full", "3D Top-Bottom (full)", StereoLayout.TB),
            Eq("eq180_mono", "180°", StereoLayout.Mono, 180),
            Eq("eq180_sbs", "180° 3D SBS", StereoLayout.SBS, 180),
            Eq("eq180_tb", "180° 3D TB", StereoLayout.TB, 180),
            Eq("eq360_mono", "360°", StereoLayout.Mono, 360),
            Eq("eq360_sbs", "360° 3D SBS", StereoLayout.SBS, 360),
            Eq("eq360_tb", "360° 3D TB", StereoLayout.TB, 360),
            Fish("fish180_sbs", "Fisheye 180° 3D", StereoLayout.SBS, 180),
            Fish("fish190_sbs", "Fisheye 190° 3D", StereoLayout.SBS, 190),
            Fish("fish200_sbs", "Fisheye 200° 3D", StereoLayout.SBS, 200),
            Fish("fish220_sbs", "Fisheye 220° 3D", StereoLayout.SBS, 220),
            Fish("fish200_mono", "Fisheye 200°", StereoLayout.Mono, 200),
        };

        public static FormatPreset Default => All[0];

        public static FormatPreset ById(string id)
        {
            foreach (var p in All) if (p.Id == id) return p;
            return null;
        }
    }
}
