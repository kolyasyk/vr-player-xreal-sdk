using System;
using System.Collections.Generic;
using UnityEngine;

namespace VrPlayer
{
    /// Small white icons drawn in code from distance functions (so there are no image files), tinted by the UI.
    public static class Icons
    {
        const int N = 96;
        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        public static Sprite Get(string name)
        {
            if (Cache.TryGetValue(name, out var sprite) && sprite) return sprite;
            return Cache[name] = Make(Shape(name));
        }

        // Distance functions work in 0..1 coordinates with y pointing up; negative is inside.
        static Func<Vector2, float> Shape(string name)
        {
            switch (name)
            {
                case "play": return p => Tri(p, new Vector2(0.36f, 0.26f), new Vector2(0.36f, 0.74f), new Vector2(0.74f, 0.5f)) - 0.05f;
                case "pause": return p => Mathf.Min(Box(p, new Vector2(0.37f, 0.5f), new Vector2(0.07f, 0.26f), 0.03f),
                                                    Box(p, new Vector2(0.63f, 0.5f), new Vector2(0.07f, 0.26f), 0.03f));
                case "prev": return p => Mathf.Min(Box(p, new Vector2(0.27f, 0.5f), new Vector2(0.05f, 0.25f), 0.025f),
                                                   Tri(p, new Vector2(0.78f, 0.27f), new Vector2(0.78f, 0.73f), new Vector2(0.44f, 0.5f)) - 0.04f);
                case "next": return p => Mathf.Min(Box(p, new Vector2(0.73f, 0.5f), new Vector2(0.05f, 0.25f), 0.025f),
                                                   Tri(p, new Vector2(0.22f, 0.27f), new Vector2(0.22f, 0.73f), new Vector2(0.56f, 0.5f)) - 0.04f);
                case "back": return p => Poly(p, new[] { new Vector2(0.62f, 0.2f), new Vector2(0.38f, 0.5f), new Vector2(0.62f, 0.8f) }) - 0.06f;
                case "radio-off": return p => Mathf.Abs((p - new Vector2(0.5f, 0.5f)).magnitude - 0.3f) - 0.045f;
                case "radio-on": return p => Mathf.Min(Mathf.Abs((p - new Vector2(0.5f, 0.5f)).magnitude - 0.3f) - 0.045f,
                                                       (p - new Vector2(0.5f, 0.5f)).magnitude - 0.16f);
                case "star-on": return p => PolyClosed(p, Star) - 0.03f;
                case "star-off": return p => Mathf.Abs(PolyClosed(p, Star)) - 0.028f;
                case "check-on": return p => Mathf.Max((p - new Vector2(0.5f, 0.5f)).magnitude - 0.42f,
                                                       -(Poly(p, new[] { new Vector2(0.3f, 0.52f), new Vector2(0.44f, 0.36f), new Vector2(0.7f, 0.65f) }) - 0.05f));
                case "bang": return p => Mathf.Min(Box(p, new Vector2(0.5f, 0.6f), new Vector2(0.065f, 0.2f), 0.06f),
                                                   (p - new Vector2(0.5f, 0.2f)).magnitude - 0.08f);
                case "chevron": return p => Poly(p, new[] { new Vector2(0.38f, 0.2f), new Vector2(0.62f, 0.5f), new Vector2(0.38f, 0.8f) }) - 0.06f;
                // Edge profiles: what one sharp edge of the picture looks like after each filter.
                case "filter-bilinear": return Curve(x => Edge(x, 0.34f, 0.66f));
                case "filter-smooth": return Curve(x => Smooth(Edge(x, 0.18f, 0.82f)));
                case "filter-sharp": return Curve(x => Edge(x, 0.45f, 0.55f) + 0.2f * (Bump(x, 0.64f) - Bump(x, 0.36f)));
                default: return p => 1f;
            }
        }

        static readonly Vector2[] Star = MakeStar();

        static Vector2[] MakeStar()
        {
            var points = new Vector2[10];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = Mathf.PI / 2 + i * Mathf.PI / 5, radius = i % 2 == 0 ? 0.38f : 0.16f;
                points[i] = new Vector2(0.5f + Mathf.Cos(angle) * radius, 0.47f + Mathf.Sin(angle) * radius);
            }
            return points;
        }

        /// Signed distance to a closed polygon: negative inside.
        static float PolyClosed(Vector2 p, Vector2[] pts)
        {
            float best = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                best = Mathf.Min(best, Seg(p, pts[j], pts[i]));
                if ((pts[i].y > p.y) != (pts[j].y > p.y) &&
                    p.x < (pts[j].x - pts[i].x) * (p.y - pts[i].y) / (pts[j].y - pts[i].y) + pts[i].x) inside = !inside;
            }
            return inside ? -best : best;
        }

        static float Edge(float x, float from, float to) => Mathf.Clamp01((x - from) / (to - from));
        static float Smooth(float t) => t * t * (3 - 2 * t);
        static float Bump(float x, float centre) { float d = (x - centre) / 0.06f; return Mathf.Exp(-d * d); }

        /// An edge-response curve drawn as a line, with a faint baseline under it.
        static Func<Vector2, float> Curve(Func<float, float> edge)
        {
            var points = new Vector2[48];
            for (int i = 0; i < points.Length; i++)
            {
                float x = 0.1f + 0.8f * i / (points.Length - 1);
                points[i] = new Vector2(x, 0.3f + 0.4f * edge(x));
            }
            return p => Poly(p, points) - 0.04f;
        }

        static float Seg(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        static float Poly(Vector2 p, Vector2[] points)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < points.Length; i++) best = Mathf.Min(best, Seg(p, points[i], points[i + 1]));
            return best;
        }

        static float Box(Vector2 p, Vector2 centre, Vector2 half, float radius)
        {
            var d = new Vector2(Mathf.Abs(p.x - centre.x) - half.x + radius, Mathf.Abs(p.y - centre.y) - half.y + radius);
            return Vector2.Max(d, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0) - radius;
        }

        static float Tri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float edge = Mathf.Min(Seg(p, a, b), Mathf.Min(Seg(p, b, c), Seg(p, c, a)));
            float s1 = Cross(b - a, p - a), s2 = Cross(c - b, p - b), s3 = Cross(a - c, p - c);
            bool inside = (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
            return inside ? -edge : edge;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static Sprite Make(Func<Vector2, float> distance)
        {
            var texture = new Texture2D(N, N, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float d = distance(new Vector2((x + 0.5f) / N, (y + 0.5f) / N));
                pixels[y * N + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - d * N) * 255));
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100);
        }
    }
}
