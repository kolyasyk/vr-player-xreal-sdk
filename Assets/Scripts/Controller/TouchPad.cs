using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace VrPlayer
{
    /// Drag = aim, pinch = zoom, double-tap = recenter, long-press = formats.
    ///
    /// The Beam Pro reports one finger as two pointers at once (a pen and a touch). Two pointers only count as
    /// a pinch once they are well apart; until then they are treated as the same finger.
    public sealed class TouchPad : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        const float LongPressSeconds = 0.6f, DoubleTapSeconds = 0.35f;

        public event Action<Vector2> Dragged;   // in fractions of the screen width
        public event Action<float> Pinched;     // scale factor
        public event Action DoubleTapped, LongPressed;

        /// Screen width in pixels. Set by tests; zero means the real screen.
        public float WidthOverride;

        readonly Dictionary<int, Vector2> _pointers = new Dictionary<int, Vector2>();
        float _downTime, _lastTapTime = -1;
        float _moved;
        bool _gesture;      // moved, pinched or long-pressed: not a tap
        bool _pinching;
        int _dragFrame = -1, _dragPointer;

        float Width => WidthOverride > 0 ? WidthOverride : Screen.width;
        float Slop => Width * 0.02f;
        float PinchSeparation => Width * 0.12f;

        public void OnPointerDown(PointerEventData e)
        {
            bool first = _pointers.Count == 0;
            _pointers[e.pointerId] = e.position;
            if (first) { _downTime = Time.unscaledTime; _moved = 0; _gesture = false; _pinching = false; }
        }

        public void OnDrag(PointerEventData e)
        {
            if (!_pointers.TryGetValue(e.pointerId, out var previous)) return;
            if (!_pinching && _pointers.Count >= 2)
            {
                var near = _pointers.Where(p => p.Key != e.pointerId).Select(p => p.Value).First();
                if (Vector2.Distance(e.position, near) > PinchSeparation) { _pinching = true; _gesture = true; }
            }
            if (_pinching && _pointers.Count >= 2)
            {
                var other = _pointers.First(p => p.Key != e.pointerId).Value;
                float before = Vector2.Distance(previous, other), after = Vector2.Distance(e.position, other);
                if (before > 1f && after > 1f) Pinched?.Invoke(after / before);
            }
            else if (_dragFrame != Time.frameCount || _dragPointer == e.pointerId)
            {
                // One finger reported twice moves by the same amount twice: use only one report per frame.
                _dragFrame = Time.frameCount;
                _dragPointer = e.pointerId;
                var delta = e.position - previous;
                Dragged?.Invoke(delta / Width);
                _moved += delta.magnitude;
                if (_moved > Slop) _gesture = true;
            }
            _pointers[e.pointerId] = e.position;
        }

        public void OnPointerUp(PointerEventData e)
        {
            _pointers.Remove(e.pointerId);
            if (_pointers.Count == 0) _pinching = false;
            if (_pointers.Count > 0 || _gesture) return;
            if (Time.unscaledTime - _lastTapTime < DoubleTapSeconds) { _lastTapTime = -1; DoubleTapped?.Invoke(); }
            else _lastTapTime = Time.unscaledTime;
        }

        void Update()
        {
            if (_pointers.Count >= 1 && !_pinching && !_gesture && Time.unscaledTime - _downTime > LongPressSeconds)
            {
                _gesture = true;
                LongPressed?.Invoke();
            }
        }

        void OnDisable() { _pointers.Clear(); _pinching = false; }
    }
}
