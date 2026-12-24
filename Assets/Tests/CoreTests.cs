using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace VrPlayer.Tests
{
    public class CoreTests
    {
        [TestCase("beach_180_LR.mp4", 3840, 1920, "eq180_sbs")]
        [TestCase("tour_360.mp4", 4096, 4096, "eq360_tb")]
        [TestCase("grid_360.mp4", 2048, 1024, "eq360_mono")]
        [TestCase("clip_fisheye190.mp4", 0, 0, "fish190_sbs")]
        [TestCase("grid_fisheye180_sbs.mp4", 2880, 1440, "fish180_sbs")]
        [TestCase("x_mkx200_mono.mp4", 0, 0, "fish200_mono")]
        [TestCase("flat_fsbs.mp4", 3840, 1080, "flat_sbs_full")]
        [TestCase("flat_hsbs.mp4", 1920, 1080, "flat_sbs_half")]
        [TestCase("holiday.mp4", 1920, 1080, "flat_2d")]
        public void Detects(string name, int w, int h, string expected) =>
            Assert.AreEqual(expected, FormatDetector.Guess(name, w, h)?.Id);

        static void AssertUv(Vector2? uv, float u, float v)
        {
            Assert.IsTrue(uv.HasValue);
            Assert.AreEqual(u, uv.Value.x, 1e-3f);
            Assert.AreEqual(v, uv.Value.y, 1e-3f);
        }

        [Test]
        public void Equirect180()
        {
            AssertUv(RayMath.Project(Vector3.forward, Projection.Equirect, 180), 0.5f, 0.5f);
            AssertUv(RayMath.Project(Vector3.right, Projection.Equirect, 180), 1f, 0.5f);
            Assert.IsNull(RayMath.Project(Vector3.back, Projection.Equirect, 180));
        }

        [Test]
        public void FisheyeRim()
        {
            AssertUv(RayMath.Project(Vector3.forward, Projection.Fisheye, 180), 0.5f, 0.5f);
            AssertUv(RayMath.Project(Vector3.up, Projection.Fisheye, 180), 0.5f, 1f);
            Assert.IsNull(RayMath.Project(Vector3.back, Projection.Fisheye, 220));
        }

        [Test]
        public void LeftEyeIsTopHalfAndLeftHalf()
        {
            Assert.AreEqual(0.75f, RayMath.ApplyLayout(new Vector2(0.5f, 0.5f), StereoLayout.TB, 0).y);
            Assert.AreEqual(0.25f, RayMath.ApplyLayout(new Vector2(0.5f, 0.5f), StereoLayout.SBS, 0).x);
        }

        [Test]
        public void ZoomHalvesTheAngle()
        {
            var d = RayMath.Zoom(Quaternion.Euler(0, 40, 0) * Vector3.forward, Vector3.forward, 2);
            Assert.AreEqual(20f, Vector3.Angle(Vector3.forward, d), 0.01f);
        }

        [Test]
        public void PositiveOffsetsLookRightAndUp()
        {
            var yaw = Quaternion.Inverse(RayMath.RigRotation(Quaternion.identity, 30, 0)) * Vector3.forward;
            Assert.Greater(yaw.x, 0);
            var pitch = Quaternion.Inverse(RayMath.RigRotation(Quaternion.identity, 0, 30)) * Vector3.forward;
            Assert.Greater(pitch.y, 0);
        }

        [Test]
        public void ResumeRulesWork()
        {
            Assert.IsTrue(ResumeRules.IsCompleted(96, 100));
            Assert.IsFalse(ResumeRules.IsCompleted(95, 100));
            Assert.AreEqual(7000, ResumeRules.StartPosition(10000, false, true));
            Assert.AreEqual(0, ResumeRules.StartPosition(10000, true, true));
        }

        [Test]
        public void StoreRoundTripAndRekey()
        {
            var path = Path.Combine(Path.GetTempPath(), "vrplayer-test-" + System.Guid.NewGuid() + ".json");
            try
            {
                var store = new MediaStore(path);
                store.GetOrCreate("/gone/a.mp4", "a.mp4", "local", 42).formatId = "eq180_sbs";
                store.Flush();
                var loaded = new MediaStore(path);
                Assert.AreEqual("eq180_sbs", loaded.GetOrCreate("/new/a.mp4", "a.mp4", "local", 42).formatId);
                Assert.IsNull(loaded.Find("/gone/a.mp4"));
            }
            finally { File.Delete(path); }
        }

        // ---------- Touch pad ----------

        static UnityEngine.EventSystems.PointerEventData Pointer(int id, float x, float y) =>
            new UnityEngine.EventSystems.PointerEventData(null) { pointerId = id, position = new Vector2(x, y) };

        static (TouchPad pad, System.Collections.Generic.List<Vector2> drags, System.Collections.Generic.List<float> pinches) NewPad()
        {
            var pad = new GameObject("pad").AddComponent<TouchPad>();
            pad.WidthOverride = 1000;
            var drags = new System.Collections.Generic.List<Vector2>();
            var pinches = new System.Collections.Generic.List<float>();
            pad.Dragged += drags.Add;
            pad.Pinched += pinches.Add;
            return (pad, drags, pinches);
        }

        [Test]
        public void OneFingerReportedAsTwoPointersIsADragNotAPinch()
        {
            var (pad, drags, pinches) = NewPad();
            try
            {
                pad.OnPointerDown(Pointer(1, 500, 500));
                pad.OnPointerDown(Pointer(2, 502, 501));   // the same finger, as a second device
                pad.OnDrag(Pointer(1, 540, 500));
                pad.OnDrag(Pointer(2, 542, 501));
                Assert.AreEqual(0, pinches.Count);
                Assert.AreEqual(1, drags.Count);           // moved once, not twice
                Assert.AreEqual(0.04f, drags[0].x, 1e-4f);
            }
            finally { Object.DestroyImmediate(pad.gameObject); }
        }

        [Test]
        public void TwoSeparateFingersPinch()
        {
            var (pad, drags, pinches) = NewPad();
            try
            {
                pad.OnPointerDown(Pointer(1, 300, 500));
                pad.OnPointerDown(Pointer(2, 600, 500));
                pad.OnDrag(Pointer(2, 800, 500));          // spread: 300 -> 500 apart
                pad.OnDrag(Pointer(2, 900, 500));
                Assert.GreaterOrEqual(pinches.Count, 1);
                Assert.Greater(pinches[pinches.Count - 1], 1f);
                Assert.AreEqual(0, drags.Count);
            }
            finally { Object.DestroyImmediate(pad.gameObject); }
        }
    }
}
