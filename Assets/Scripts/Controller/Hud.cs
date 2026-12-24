using UnityEngine;
using UnityEngine.UI;

namespace VrPlayer
{
    /// The only UI on the glasses: a short fading line (format, zoom, seek position).
    /// A world-space canvas, because the UI shader draws in both eyes under instanced stereo.
    public sealed class Hud : MonoBehaviour
    {
        Text _text;
        float _until;

        public void Init(Camera head)
        {
            var canvas = new GameObject("Hud", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = head;
            var rect = (RectTransform)canvas.transform;
            rect.SetParent(head.transform, false);
            rect.localPosition = new Vector3(0, -0.4f, 2f);
            rect.localScale = Vector3.one * 0.002f;
            rect.sizeDelta = new Vector2(900, 100);
            _text = UiFactory.Label(rect, "", 48, TextAnchor.MiddleCenter);
            _text.rectTransform.Stretch();
            Theme.Pin(_text, Color.white);
        }

        public void Show(string message)
        {
            _text.text = message;
            _until = Time.unscaledTime + 1.5f;
        }

        void Update()
        {
            if (_text) _text.color = new Color(1, 1, 1, Mathf.Clamp01((_until - Time.unscaledTime) / 0.4f));
        }
    }
}
