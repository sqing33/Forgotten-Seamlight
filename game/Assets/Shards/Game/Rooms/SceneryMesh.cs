using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Rooms
{
    /// <summary>静态布景按颜料合批。所有顶点在房间局部空间中,不产生任何碰撞体或单件物体。</summary>
    internal sealed class SceneryMesh
    {
        internal enum Paint { Bark, Cedar, Tile, Reed, Straw, Cream, Slate, Fern, Leaf, Bud, Clay, Sage, Earth }

        // 只给本房间的材质副本染色,保留原水彩纸纹、明暗和远景洗色。
        private static (Color32 main, Color32 wash) Pigment(Paint paint) => paint switch
        {
            Paint.Bark => (Rgb(91, 65, 54), Rgb(65, 54, 59)),
            Paint.Cedar => (Rgb(165, 105, 65), Rgb(125, 76, 54)),
            Paint.Tile => (Rgb(50, 117, 117), Rgb(32, 74, 87)),
            Paint.Reed => (Rgb(215, 154, 68), Rgb(179, 115, 56)),
            Paint.Straw => (Rgb(247, 204, 104), Rgb(225, 168, 65)),
            Paint.Cream => (Rgb(245, 228, 183), Rgb(218, 197, 148)),
            Paint.Slate => (Rgb(130, 136, 123), Rgb(102, 112, 108)),
            Paint.Fern => (Rgb(66, 115, 69), Rgb(45, 94, 76)),
            Paint.Leaf => (Rgb(117, 161, 69), Rgb(77, 141, 65)),
            Paint.Bud => (Rgb(179, 201, 78), Rgb(135, 181, 69)),
            Paint.Clay => (Rgb(194, 87, 53), Rgb(152, 68, 48)),
            Paint.Sage => (Rgb(110, 154, 128), Rgb(80, 134, 123)),
            _ => (Rgb(209, 174, 121), Rgb(185, 149, 102)),
        };

        private static Color32 Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly Dictionary<Paint, List<int>> _indices = new Dictionary<Paint, List<int>>();
        private readonly Dictionary<Paint, Material> _materials = new Dictionary<Paint, Material>();
        private readonly Material _source;
        private readonly List<Object> _owned;
        private Matrix4x4 _frame = Matrix4x4.identity;

        public SceneryMesh(Material source, List<Object> owned)
        {
            _source = source;
            _owned = owned;
        }

        public void Frame(Vector3 at, float yaw = 0f) =>
            _frame = Matrix4x4.TRS(at, Quaternion.Euler(0f, yaw, 0f), Vector3.one);

        private void Face(Paint paint, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
        {
            if (!_indices.TryGetValue(paint, out var indices))
            {
                indices = new List<int>();
                _indices.Add(paint, indices);
            }
            int i = _vertices.Count;
            _vertices.Add(_frame.MultiplyPoint3x4(a));
            _vertices.Add(_frame.MultiplyPoint3x4(b));
            _vertices.Add(_frame.MultiplyPoint3x4(c));
            indices.Add(i);
            indices.Add(i + 1);
            indices.Add(i + 2);
            if (!d.HasValue) return;
            _vertices.Add(_frame.MultiplyPoint3x4(d.Value));
            indices.Add(i);
            indices.Add(i + 2);
            indices.Add(i + 3);
        }

        public void Box(Paint paint, Vector3 center, Vector3 size, Quaternion rotation = default)
        {
            if (rotation == default) rotation = Quaternion.identity;
            var x = rotation * Vector3.right * (size.x * 0.5f);
            var y = rotation * Vector3.up * (size.y * 0.5f);
            var z = rotation * Vector3.forward * (size.z * 0.5f);
            void Side(Vector3 p, Vector3 u, Vector3 v) => Face(paint, p-u-v, p+u-v, p+u+v, p-u+v);
            Side(center+x, y, z);
            Side(center-x, z, y);
            Side(center+y, z, x);
            Side(center-y, x, z);
            Side(center+z, x, y);
            Side(center-z, y, x);
        }

        // 两圈错层的棱面构成果树冠、矮灌木及远山。半径由各轴单独给定。
        public void Crown(Paint paint, Vector3 center, Vector3 radius, int sides = 7)
        {
            var top = center + Vector3.up * radius.y;
            var bottom = center - Vector3.up * radius.y;
            Vector3 Ring(int i, float scale, float h)
            {
                float angle = i * (2f * Mathf.PI / sides);
                return center + Vector3.Scale(radius, new Vector3(Mathf.Sin(angle)*scale, h, Mathf.Cos(angle)*scale));
            }
            var a = Ring(0, 1f, -0.26f);
            var b = Ring(0, 0.78f, 0.55f);
            for (int i = 1; i <= sides; i++)
            {
                var c = Ring(i, 1f, -0.26f);
                var d = Ring(i, 0.78f, 0.55f);
                Face(paint, bottom, c, a);
                Face(paint, a, c, d, b);
                Face(paint, b, d, top);
                a = c;
                b = d;
            }
        }

        public void Paving(Paint paint, Vector3 center, float width, float length, float yaw = 0f)
        {
            var turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float z) => center + turn * new Vector3(width*x, 0f, length*z);
            var a = P(-0.5f, 0.27f);
            var b = P(0.36f, 0.5f);
            var c = P(0.47f, -0.3f);
            var d = P(-0.32f, -0.47f);
            Face(paint, a, P(-0.3f, 0.5f), b, P(0.5f, 0.22f));
            Face(paint, a, P(0.5f, 0.22f), c, d);
            Face(paint, c, P(0.24f, -0.5f), d);
            Face(paint, d, P(-0.49f, -0.28f), a);
        }

        private Material Tint(Paint paint)
        {
            if (_materials.TryGetValue(paint, out var cached)) return cached;
            var copy = new Material(_source) { name = $"Pastoral {paint}" };
            _owned.Add(copy);
            var colors = Pigment(paint);
            copy.color = colors.main;
            if (copy.HasProperty("_WashColor")) copy.SetColor("_WashColor", colors.wash);
            if (copy.HasProperty("_PaperShow")) copy.SetFloat("_PaperShow", 0.055f);
            if (copy.HasProperty("_TopBlend")) copy.SetFloat("_TopBlend", 0f);
            if (copy.HasProperty("_PatchCoverage")) copy.SetFloat("_PatchCoverage", 0f);
            _materials.Add(paint, copy);
            return copy;
        }

        public void Flush(Transform root, bool shadows = true)
        {
            var mesh = new Mesh { name = root.name };
            _owned.Add(mesh);
            if (_vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_vertices);
            mesh.subMeshCount = _indices.Count;
            var paints = new List<Material>();
            foreach (var pair in _indices)
            {
                mesh.SetTriangles(pair.Value, paints.Count, false);
                paints.Add(Tint(pair.Key));
            }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = paints.ToArray();
            if (!shadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
            _vertices.Clear();
            _indices.Clear();
        }
    }
}
