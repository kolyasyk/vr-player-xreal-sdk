using System.Collections.Generic;
using UnityEngine;

namespace VrPlayer
{
    /// The head-tracked video: an inward sphere for VR projections, a quad for flat ones.
    public sealed class VideoScreen : MonoBehaviour
    {
        const float Radius = 50f;
        const float FlatDistance = 10f;
        const float FlatAngleDeg = 50f;

        public static readonly string[] FilterNames = { "Bilinear", "Smooth", "Sharp" };

        public static void SetFilter(int filter) => Shader.SetGlobalInt("_VideoFilter", filter);

        public Material material;   // assigned by SceneBuilder so the shader is included in the build

        Transform _head, _rig;
        MeshRenderer _sphere, _quad;
        FormatPreset _preset = FormatPresets.Default;
        float _aspect = 16f / 9f, _zoom = 1f;

        public float Yaw, Pitch;
        public float Zoom { get => _zoom; set { _zoom = Mathf.Clamp(value, 0.5f, 2.5f); } }
        public bool HeadTracking = true;
        Quaternion _anchor = Quaternion.identity;

        public void Init(Transform head)
        {
            _head = head;
            _rig = new GameObject("ViewRig").transform;
            _rig.SetParent(transform, false);
            material = new Material(material);
            _sphere = MakeRenderer("VideoSphere", SphereMesh(64, 32, Radius));
            _quad = MakeRenderer("FlatScreen", QuadMesh());
            Show(false);
        }

        MeshRenderer MakeRenderer(string name, Mesh mesh)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(_rig, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        public void SetVideo(Texture texture, FormatPreset preset, int width, int height)
        {
            _preset = preset;
            _aspect = preset.FlatAspect(width, height);
            material.mainTexture = texture;
            material.SetInt("_Projection", (int)preset.Projection);
            material.SetInt("_Layout", (int)preset.Layout);
            material.SetFloat("_Coverage", preset.CoverageDeg * Mathf.Deg2Rad);
            Show(texture != null);
            Debug.Log($"VrPlayer video {width}x{height}, {preset.Label}");
        }

        public void Show(bool visible)
        {
            _sphere.enabled = visible && !_preset.IsFlat;
            _quad.enabled = visible && _preset.IsFlat;
        }

        /// Puts the video's center in front of the head (yaw only, horizon stays level).
        public void Recenter()
        {
            _anchor = Quaternion.Euler(0, _head.eulerAngles.y, 0);
            Yaw = 0;
            Pitch = 0;
        }

        void LateUpdate()
        {
            if (!_head) return;
            float limit = HeadTracking ? 60f : 89f;
            Pitch = Mathf.Clamp(Pitch, -limit, limit);
            _rig.position = _head.position;  // position only: the video is effectively at infinity
            _rig.rotation = RayMath.RigRotation(HeadTracking ? _anchor : _head.rotation, Yaw, Pitch);
            material.SetFloat("_Zoom", _zoom);
            material.SetVector("_HeadForward", _rig.InverseTransformDirection(_head.forward));

            // Flat video: zoom changes the size of the virtual screen.
            float width = 2f * FlatDistance * Mathf.Tan(Mathf.Min(FlatAngleDeg * _zoom, 130f) * 0.5f * Mathf.Deg2Rad);
            _quad.transform.localPosition = new Vector3(0, 0, FlatDistance);
            _quad.transform.localScale = new Vector3(width, width / _aspect, 1);
        }

        static Mesh SphereMesh(int slices, int stacks, float radius)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int y = 0; y <= stacks; y++)
            {
                float lat = Mathf.PI * ((float)y / stacks - 0.5f);
                for (int x = 0; x <= slices; x++)
                {
                    float lon = 2 * Mathf.PI * x / slices;
                    vertices.Add(radius * new Vector3(Mathf.Cos(lat) * Mathf.Sin(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Cos(lon)));
                }
            }
            for (int y = 0; y < stacks; y++)
                for (int x = 0; x < slices; x++)
                {
                    int a = y * (slices + 1) + x, b = a + slices + 1;
                    triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            var mesh = new Mesh { name = "Sphere" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        static Mesh QuadMesh()
        {
            var mesh = new Mesh { name = "Quad" };
            mesh.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            return mesh;
        }
    }
}
