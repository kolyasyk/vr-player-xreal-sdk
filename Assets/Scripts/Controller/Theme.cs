using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace VrPlayer
{
    public enum ThemeMode { System = 0, Light = 1, Dark = 2 }

    /// What a colour is for. Every themed graphic is registered with a role, so switching between light and
    /// dark just re-tints them.
    public enum Role { Background, Card, Fill, Text, Secondary, Accent, OnAccent, Separator, Good, Warn, Clear, Knob }

    public static class Theme
    {
        public static bool Dark { get; private set; } = true;
        public static ThemeMode Mode { get; private set; } = ThemeMode.System;

        static readonly Dictionary<Graphic, Role> Roles = new Dictionary<Graphic, Role>();
        static bool _applied;
        static bool _systemDark = true;

        public static Color Get(Role role)
        {
            bool d = Dark;
            switch (role)
            {
                case Role.Background: return d ? new Color(0.055f, 0.055f, 0.07f) : new Color(0.945f, 0.945f, 0.965f);
                case Role.Card:       return d ? new Color(0.115f, 0.115f, 0.14f) : Color.white;
                case Role.Fill:       return d ? new Color(0.19f, 0.19f, 0.23f) : new Color(0.89f, 0.89f, 0.925f);
                case Role.Text:       return d ? new Color(0.96f, 0.96f, 0.98f) : new Color(0.07f, 0.07f, 0.09f);
                case Role.Secondary:  return d ? new Color(0.6f, 0.62f, 0.69f) : new Color(0.42f, 0.42f, 0.48f);
                case Role.Accent:     return d ? new Color(0.27f, 0.58f, 1f) : new Color(0f, 0.48f, 1f);
                case Role.OnAccent:   return Color.white;
                case Role.Separator:  return d ? new Color(0.27f, 0.27f, 0.32f) : new Color(0.8f, 0.8f, 0.85f);
                case Role.Good:       return d ? new Color(0.3f, 0.82f, 0.46f) : new Color(0.16f, 0.62f, 0.3f);
                case Role.Warn:       return d ? new Color(1f, 0.62f, 0.35f) : new Color(0.85f, 0.4f, 0.05f);
                case Role.Knob:       return Color.white;
                default:              return new Color(1, 1, 1, 0);
            }
        }

        public static string Hex(Role role) => ColorUtility.ToHtmlStringRGB(Get(role));

        /// Colours the graphic for its role now and whenever the theme changes.
        public static void Use(Graphic graphic, Role role)
        {
            Roles[graphic] = role;
            graphic.color = Get(role);
        }

        /// A fixed colour that ignores the theme (the glasses overlay).
        public static void Pin(Graphic graphic, Color color)
        {
            Roles.Remove(graphic);
            graphic.color = color;
        }

        public static void SetMode(ThemeMode mode)
        {
            Mode = mode;
            Refresh();
        }

        /// Re-reads the system setting. True when the look changed and the screens need redrawing.
        public static bool Refresh()
        {
            if (Mode == ThemeMode.System) _systemDark = ReadSystemDark();
            bool dark = Mode == ThemeMode.Dark || (Mode == ThemeMode.System && _systemDark);
            if (_applied && dark == Dark) return false;
            _applied = true;
            Dark = dark;
            foreach (var dead in Roles.Keys.Where(g => !g).ToList()) Roles.Remove(dead);
            foreach (var pair in Roles) pair.Key.color = Get(pair.Value);
            return true;
        }

        static bool ReadSystemDark()
        {
            if (Application.platform != RuntimePlatform.Android) return true;
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var resources = activity.Call<AndroidJavaObject>("getResources");
                using var configuration = resources.Call<AndroidJavaObject>("getConfiguration");
                return (configuration.Get<int>("uiMode") & 0x30) == 0x20;   // UI_MODE_NIGHT_YES
            }
            catch (System.Exception) { return _systemDark; }
        }
    }

    /// Rounded-rectangle sprites drawn in code, used 9-sliced so any size keeps its corners.
    public static class Sprites
    {
        static Sprite _round, _pill;

        /// Corner radius 30.
        public static Sprite Round => _round ? _round : _round = Make(72, 30);
        /// Corner radius 50: a capsule up to 100 tall, a circle at 100x100.
        public static Sprite Pill => _pill ? _pill : _pill = Make(100, 50);

        static Sprite Make(int size, float radius)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var d = new Vector2(Mathf.Abs(x + 0.5f - half) - (half - radius), Mathf.Abs(y + 0.5f - half) - (half - radius));
                float distance = Vector2.Max(d, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0) - radius;
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - distance) * 255));
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            int border = Mathf.CeilToInt(radius);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }
    }
}
