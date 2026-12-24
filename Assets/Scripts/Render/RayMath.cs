using UnityEngine;

namespace VrPlayer
{
    /// C# copy of the shader math (Assets/Shaders/VrMapping.hlsl) so it can be unit tested. Keep in sync.
    /// +z forward, +x right, +y up, v = 1 is the top of the frame.
    public static class RayMath
    {
        /// Coordinate within one eye's picture, or null when the ray misses the video.
        public static Vector2? Project(Vector3 dir, Projection projection, float coverageDeg)
        {
            var d = dir.normalized;
            if (projection == Projection.Equirect)
            {
                float u = 0.5f + Mathf.Atan2(d.x, d.z) / (coverageDeg * Mathf.Deg2Rad);
                float v = 0.5f + Mathf.Asin(Mathf.Clamp(d.y, -1, 1)) / Mathf.PI;
                return u < 0 || u > 1 ? (Vector2?)null : new Vector2(u, v);
            }
            if (projection == Projection.Fisheye)
            {
                float r = Mathf.Acos(Mathf.Clamp(d.z, -1, 1)) / (coverageDeg * Mathf.Deg2Rad);
                float phi = Mathf.Atan2(d.y, d.x);
                return r > 0.5f ? (Vector2?)null : new Vector2(0.5f + r * Mathf.Cos(phi), 0.5f + r * Mathf.Sin(phi));
            }
            return null; // Flat is a quad with plain UVs.
        }

        /// Picks the part of the frame for an eye (0 = left, 1 = right).
        public static Vector2 ApplyLayout(Vector2 uv, StereoLayout layout, int eye)
        {
            if (layout == StereoLayout.SBS) uv.x = eye * 0.5f + uv.x * 0.5f;
            if (layout == StereoLayout.TB) uv.y = (1 - eye) * 0.5f + uv.y * 0.5f;
            return uv;
        }

        /// Angular magnification around the head-forward axis.
        public static Vector3 Zoom(Vector3 dir, Vector3 forward, float zoom)
        {
            var d = dir.normalized; var f = forward.normalized;
            float c = Mathf.Clamp(Vector3.Dot(d, f), -1, 1);
            var side = d - f * c;
            if (side.sqrMagnitude < 1e-10f) return d;
            float a = Mathf.Min(Mathf.Acos(c) / zoom, Mathf.PI);
            return f * Mathf.Cos(a) + side.normalized * Mathf.Sin(a);
        }

        /// Rotation of the video rig. Positive yaw looks right, positive pitch looks up.
        public static Quaternion RigRotation(Quaternion anchor, float yawDeg, float pitchDeg) =>
            anchor * Quaternion.AngleAxis(pitchDeg, Vector3.right) * Quaternion.AngleAxis(-yawDeg, Vector3.up);
    }
}
