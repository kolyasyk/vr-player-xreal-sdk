using System;
using UnityEngine;
using UnityEngine.UI;

namespace VrPlayer
{
    /// A button that ignores a second click right after the first. One finger on the Beam Pro arrives as two
    /// pointers (a pen and a touch), so every tap would otherwise click twice and toggles would cancel themselves.
    public sealed class GuardedButton : Button
    {
        float _lastClick = -10;

        public override void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (Time.unscaledTime - _lastClick < 0.3f) return;
            _lastClick = Time.unscaledTime;
            base.OnPointerClick(eventData);
        }
    }

    /// A row of mutually exclusive choices (iOS-style segmented control).
    public sealed class Segmented
    {
        readonly Image[] _backgrounds;
        readonly Graphic[][] _content;
        public int Selected { get; private set; } = -1;

        internal Segmented(Image[] backgrounds, Graphic[][] content) { _backgrounds = backgrounds; _content = content; Set(-1); }

        /// Highlights one segment (-1 for none). Does not raise the selection callback.
        public void Set(int index)
        {
            Selected = index;
            for (int i = 0; i < _backgrounds.Length; i++)
            {
                bool on = i == index;
                Theme.Use(_backgrounds[i], on ? Role.Accent : Role.Clear);
                foreach (var g in _content[i]) Theme.Use(g, on ? Role.OnAccent : Role.Secondary);
            }
        }
    }

    /// A settings row with a label and an on/off switch.
    public sealed class SwitchRow
    {
        internal Image Track;
        internal RectTransform Knob;

        public void Set(bool on)
        {
            Theme.Use(Track, on ? Role.Good : Role.Separator);
            Knob.anchorMin = Knob.anchorMax = new Vector2(on ? 1 : 0, 0.5f);
            Knob.pivot = new Vector2(on ? 1 : 0, 0.5f);
            Knob.anchoredPosition = new Vector2(on ? -4 : 4, 0);
        }
    }

    /// Small uGUI helpers: the whole Beam Pro screen is built from code.
    public static class UiFactory
    {
        static Font _font;
        public static Font Font => _font ? _font : _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;   // the phone camera only renders the UI layer
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Stretch(this RectTransform r, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(left, bottom); r.offsetMax = new Vector2(-right, -top);
            return r;
        }

        public static LayoutElement Size(this Component c, float width = -1, float height = -1, float flexWidth = -1, float flexHeight = -1)
        {
            var e = c.GetComponent<LayoutElement>();
            if (!e) e = c.gameObject.AddComponent<LayoutElement>();
            if (width >= 0) { e.preferredWidth = width; e.minWidth = width; }
            if (height >= 0) { e.preferredHeight = height; e.minHeight = height; }
            if (flexWidth >= 0) e.flexibleWidth = flexWidth;
            if (flexHeight >= 0) e.flexibleHeight = flexHeight;
            return e;
        }

        /// A themed box. With a sprite it is 9-sliced, which is how corners get rounded.
        public static Image Box(string name, Transform parent, Role role, Sprite sprite = null)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            if (sprite) { image.sprite = sprite; image.type = Image.Type.Sliced; }
            Theme.Use(image, role);
            return image;
        }

        public static Text Label(Transform parent, string text, int size = 36, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            var label = Rect("Label", parent).gameObject.AddComponent<Text>();
            label.font = Font; label.fontSize = size; label.alignment = anchor;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            label.text = text; label.raycastTarget = false; label.supportRichText = false;
            Theme.Use(label, Role.Text);
            return label;
        }

        /// Makes a Pill-sprite image round its corners to half of `height` (at most 40), however small it is;
        /// otherwise 9-slicing squashes the corners into ovals on small shapes.
        public static Image Pillify(this Image image, float height)
        {
            image.pixelsPerUnitMultiplier = 50f / Mathf.Clamp(height / 2f, 1f, 40f);
            return image;
        }

        public static Text Secondary(this Text label) { Theme.Use(label, Role.Secondary); return label; }
        public static Text Bold(this Text label) { label.fontStyle = FontStyle.Bold; return label; }

        static void StyleButton(Button button)
        {
            var colors = button.colors;
            colors.normalColor = colors.highlightedColor = colors.selectedColor = colors.disabledColor = Color.white;
            colors.pressedColor = new Color(0.78f, 0.78f, 0.78f);
            colors.fadeDuration = 0.06f;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        static Button Plain(Transform parent, Role fill, Sprite sprite)
        {
            var image = Box("Button", parent, fill, sprite);
            var button = image.gameObject.AddComponent<GuardedButton>();
            button.targetGraphic = image;
            StyleButton(button);
            return button;
        }

        public static Button Button(Transform parent, string text, Action onClick, int size = 34,
            TextAnchor anchor = TextAnchor.MiddleCenter, Role fill = Role.Fill)
        {
            var button = Plain(parent, fill, Sprites.Round);
            button.onClick.AddListener(() => onClick());
            Label(button.transform, text, size, anchor).rectTransform.Stretch(24, 4, 24, 4);
            return button;
        }

        /// A button showing only an icon.
        public static Button IconButton(Transform parent, Sprite icon, Action onClick, Role fill = Role.Fill,
            Role foreground = Role.Text, float iconSize = 56)
        {
            var button = Plain(parent, fill, Sprites.Round);
            if (onClick != null) button.onClick.AddListener(() => onClick());
            var image = Icon(button.transform, icon, foreground);
            image.name = "Icon";
            var r = image.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(iconSize, iconSize);
            return button;
        }

        public static Image Icon(Transform parent, Sprite sprite, Role role = Role.Text)
        {
            var image = Rect("Icon", parent).gameObject.AddComponent<Image>();
            image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false;
            Theme.Use(image, role);
            return image;
        }

        public static void SetIcon(this Button button, Sprite sprite) => button.transform.Find("Icon").GetComponent<Image>().sprite = sprite;
        public static void SetText(this Button b, string text) => b.GetComponentInChildren<Text>().text = text;

        public static Button Rich(this Button b) { b.GetComponentInChildren<Text>().supportRichText = true; return b; }

        /// The strong, accent-coloured button.
        public static Button Primary(this Button b) => b.Colored(Role.Accent, Role.OnAccent);

        /// A text-only button (like "Done").
        public static Button Flat(this Button b) => b.Colored(Role.Clear, Role.Accent);

        public static Button Colored(this Button b, Role background, Role foreground)
        {
            Theme.Use(b.image, background);
            foreach (var g in b.GetComponentsInChildren<Graphic>()) if (g != b.image) Theme.Use(g, foreground);
            return b;
        }

        public static void SetEnabled(this Button b, bool enabled)
        {
            b.interactable = enabled;
            var group = b.GetComponent<CanvasGroup>();
            if (!group) group = b.gameObject.AddComponent<CanvasGroup>();
            group.alpha = enabled ? 1f : 0.35f;
        }

        public static HorizontalLayoutGroup Row(Transform parent, float height, float spacing = 12)
        {
            var row = Rect("Row", parent).gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = spacing;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false; row.childForceExpandHeight = true;
            row.Size(height: height, flexHeight: 0);
            return row;
        }

        public static VerticalLayoutGroup Column(RectTransform r, float spacing = 12, int padding = 16)
        {
            var column = r.gameObject.AddComponent<VerticalLayoutGroup>();
            column.spacing = spacing;
            column.padding = new RectOffset(padding, padding, padding, padding);
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandWidth = true; column.childForceExpandHeight = false;
            return column;
        }

        /// A rounded card holding rows one under another.
        public static RectTransform Group(Transform parent)
        {
            var card = Box("Group", parent, Role.Card, Sprites.Round);
            card.Size(flexHeight: 0);
            var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 0;
            layout.padding = new RectOffset(0, 0, 6, 6);
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            return card.rectTransform;
        }

        public static void Separator(Transform parent)
        {
            var line = Box("Separator", parent, Role.Separator);
            line.raycastTarget = false;
            line.Size(height: 2);
        }

        /// Small grey heading above a group.
        public static Text SectionLabel(Transform parent, string text)
        {
            var label = Label(parent, text, 24, TextAnchor.LowerLeft).Secondary();
            label.rectTransform.Stretch();
            label.Size(height: 60);
            return label;
        }

        /// A padded block of explanatory text inside a group.
        public static Text InfoRow(Transform parent, string text)
        {
            var row = Rect("Info", parent).gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(24, 24, 16, 16);
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = true; row.childForceExpandHeight = false;
            var label = Label(row.transform, text, 28).Secondary();
            label.verticalOverflow = VerticalWrapMode.Overflow;
            return label;
        }

        /// A card row: caption on the left, the control(s) added to the returned transform on the right.
        public static Transform FormRow(Transform parent, string caption, float height)
        {
            var row = Rect("FormRow", parent).gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(24, 20, 12, 12);
            row.spacing = 16;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false; row.childForceExpandHeight = false;
            row.Size(height: height, flexHeight: 0);
            Label(row.transform, caption, 30).Size(width: 190);
            return row.transform;
        }

        /// Three or so choices side by side; icons are optional. Selection is shown by the caller via Set.
        public static Segmented Segmented(Transform parent, string[] labels, Sprite[] icons, Action<int> onSelect, float height)
        {
            var track = Box("Segmented", parent, Role.Fill, Sprites.Pill);
            track.Pillify(height);
            track.Size(height: height, flexWidth: 1, flexHeight: 0);   // flexHeight 0: do not soak up spare height
            var layout = track.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 6, 6);
            layout.spacing = 6;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;

            var backgrounds = new Image[labels.Length];
            var content = new Graphic[labels.Length][];
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                var segment = Box("Segment", track.transform, Role.Clear, Sprites.Pill);
                var button = segment.gameObject.AddComponent<GuardedButton>();
                button.targetGraphic = segment;
                StyleButton(button);
                button.onClick.AddListener(() => onSelect(index));
                segment.Pillify(height - 12);
                segment.Size(flexWidth: 1);
                backgrounds[i] = segment;

                var text = Label(segment.transform, labels[i], icons != null ? 22 : 30, TextAnchor.MiddleCenter);
                if (icons == null) { text.rectTransform.Stretch(); content[i] = new Graphic[] { text }; continue; }
                var t = text.rectTransform;
                t.anchorMin = new Vector2(0, 0); t.anchorMax = new Vector2(1, 0); t.pivot = new Vector2(0.5f, 0);
                t.anchoredPosition = new Vector2(0, 12); t.sizeDelta = new Vector2(0, 32);
                var icon = Icon(segment.transform, icons[i]);
                var r = icon.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 1);
                r.anchoredPosition = new Vector2(0, -10); r.sizeDelta = new Vector2(68, 68);
                content[i] = new Graphic[] { text, icon };
            }
            return new Segmented(backgrounds, content);
        }

        /// A tappable card row with a label and a switch.
        public static SwitchRow ToggleRow(Transform parent, string label, bool initial, Action<bool> onChange, float height = 110)
        {
            var card = Plain(parent, Role.Card, Sprites.Round);
            card.Size(height: height, flexWidth: 1);
            var layout = card.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 0, 0);
            layout.spacing = 12;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false; layout.childForceExpandHeight = false;
            Label(card.transform, label, 32).Size(flexWidth: 1);

            var track = Box("Track", card.transform, Role.Separator, Sprites.Pill);
            track.raycastTarget = false;
            track.Pillify(62);
            track.Size(width: 104, height: 62);
            var knob = Box("Knob", track.transform, Role.Knob, Sprites.Pill).Pillify(54);
            knob.raycastTarget = false;
            knob.rectTransform.sizeDelta = new Vector2(54, 54);

            var row = new SwitchRow { Track = track, Knob = knob.rectTransform };
            bool on = initial;
            row.Set(on);
            card.onClick.AddListener(() => { on = !on; row.Set(on); onChange(on); });
            return row;
        }

        /// A full-width tappable row for a group of actions.
        public static Button ActionRow(Transform parent, string text, Action onClick, float height = 110)
        {
            var button = Button(parent, text, onClick, 32, TextAnchor.MiddleLeft, Role.Card);
            button.Size(height: height);
            Theme.Use(button.GetComponentInChildren<Text>(), Role.Accent);
            return button;
        }

        /// A vertical scrolling list; returns the content to add rows to.
        public static RectTransform ScrollList(Transform parent)
        {
            var view = Box("Scroll", parent, Color.clear);
            view.Size(flexHeight: 1);
            view.gameObject.AddComponent<RectMask2D>();
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            var content = Rect("Content", view.transform);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            Column(content, 10, 0);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content; scroll.viewport = (RectTransform)view.transform;
            scroll.horizontal = false; scroll.scrollSensitivity = 40;
            return content;
        }

        public static Image Box(string name, Transform parent, Color color)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        /// A thin progress bar; returns the fill, which SetProgress resizes.
        public static Image ProgressBar(Transform parent, float height = 20)
        {
            var track = Box("Progress", parent, Role.Fill, Sprites.Pill).Pillify(height);
            track.Size(height: height);
            var fill = Box("Fill", track.transform, Role.Accent, Sprites.Pill).Pillify(height);
            var r = fill.rectTransform;
            r.anchorMin = Vector2.zero; r.anchorMax = new Vector2(0, 1);
            r.offsetMin = r.offsetMax = Vector2.zero;
            return fill;
        }

        public static void SetProgress(this Image fill, float fraction) =>
            fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1);

        public static Slider Slider(Transform parent)
        {
            var root = Rect("Slider", parent);
            var slider = root.gameObject.AddComponent<Slider>();
            var hit = root.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            var back = Box("Track", root, Role.Fill, Sprites.Pill).Pillify(14).rectTransform;
            back.anchorMin = new Vector2(0, 0.5f); back.anchorMax = new Vector2(1, 0.5f);
            back.offsetMin = new Vector2(0, -7); back.offsetMax = new Vector2(0, 7);
            var fillArea = Rect("FillArea", root);
            fillArea.anchorMin = back.anchorMin; fillArea.anchorMax = back.anchorMax;
            fillArea.offsetMin = back.offsetMin; fillArea.offsetMax = back.offsetMax;
            var fill = Box("Fill", fillArea, Role.Accent, Sprites.Pill).Pillify(14).rectTransform.Stretch();
            // The slider stretches its handle vertically, so give it a strip exactly as tall as the handle.
            var handleArea = Rect("HandleArea", root);
            handleArea.anchorMin = new Vector2(0, 0.5f); handleArea.anchorMax = new Vector2(1, 0.5f);
            handleArea.offsetMin = new Vector2(26, -26); handleArea.offsetMax = new Vector2(-26, 26);
            var outline = Box("Handle", handleArea, Role.Separator, Sprites.Pill).Pillify(52);
            var inner = Box("Inner", outline.transform, Role.Knob, Sprites.Pill).Pillify(46);
            inner.raycastTarget = false;
            inner.rectTransform.Stretch(3, 3, 3, 3);
            var h = outline.rectTransform;
            h.sizeDelta = new Vector2(52, 0);
            slider.fillRect = fill; slider.handleRect = h; slider.targetGraphic = outline;
            return slider;
        }

        public static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(parent.GetChild(i).gameObject);
        }
    }
}
