using System;
using System.Collections.Generic;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>只画开启的裂面、缝合的入口和可领用的物件。无碰撞体,不改门位、导航或世界材质。</summary>
    internal sealed class RiftSitesVisuals : IDisposable
    {
        private static readonly Color32 Ink = new Color32(37, 27, 67, 255);
        private static readonly Color32 Mint = new Color32(71, 247, 202, 255);
        private static readonly Color32 Ember = new Color32(255, 71, 66, 255);
        private static readonly Color32 Sun = new Color32(255, 214, 86, 255);
        private static readonly Color32 Light = new Color32(255, 252, 218, 255);
        private readonly Transform _root;
        private readonly bool _overhead;
        private readonly ReadabilityKit _readability;
        private readonly Material _paint;
        private readonly List<Mesh> _meshes = new List<Mesh>();

        public RiftSitesVisuals(Transform parent, bool overhead, ReadabilityKit readability)
        {
            _overhead = overhead;
            _readability = readability;
            _paint = new CelRecipe { ShadowTint = Color.white, ReceiveShadows = false, OutlineWidth = 0f }.CreateMaterial(null);
            _paint.name = "Rift colours";
            _root = new GameObject("Rift Sites").transform;
            _root.SetParent(parent, false);
        }

        public Transform Rift(RoomDoorSocket socket, bool hard, bool sealedEntry)
        {
            var paint = new Facets();
            if (sealedEntry)
            {
                // 留下收窄的暗缝与交错的金色针脚,没有发亮的裂隙核心。
                paint.Tear(0.12f, 0f, Ink, Ink);
                for (var i = 1; i < 6; i++)
                {
                    float y = i * 0.52f;
                    float slope = i % 2 == 0 ? -0.12f : 0.12f;
                    paint.Quad(new Vector3(-0.43f, y - slope, 0.03f), new Vector3(0.43f, y + slope, 0.03f),
                        Vector3.up * 0.07f, new Color32(208, 166, 94, 255));
                }
            }
            else
            {
                var rim = hard ? Ember : Mint;
                var deep = hard ? new Color32(137, 22, 78, 255) : new Color32(68, 71, 163, 255);
                paint.Tear(1f, 0f, Ink, Ink);
                paint.Tear(0.91f, 0.02f, rim, Light);
                paint.Tear(0.75f, 0.04f, deep, Ink);
                paint.Tear(0.22f, 0.06f, rim, Light);
                // 飞散的碎片与麦芒。高难裂面多一对向上的尖棱,不只靠颜色区分。
                foreach (var side in new[] { -1, 1 })
                {
                    paint.Triangle(new Vector3(side * 0.88f, 1.9f), new Vector3(side * 1.12f, 1.72f),
                        new Vector3(side * 1.42f, 2.65f), rim, Light);
                    paint.Triangle(new Vector3(side * 0.65f, 0.62f), new Vector3(side * 0.86f, 0.95f),
                        new Vector3(side * 1.18f, 0.32f), Sun, Light);
                    if (hard) paint.Triangle(new Vector3(side * 0.35f, 2.56f), new Vector3(side * 0.68f, 2.38f),
                        new Vector3(side * 0.99f, 3.25f), Ember, Sun);
                }
            }

            var model = Draw(sealedEntry ? "Sealed seam" : $"Rift {socket.Index}", paint, _root, _paint);
            // 局部 +Z 是裂面正面。俯视镜头垂直向下,改为从墙脚向室内铺开。
            model.position = socket.Position + socket.Inward * 0.32f + Vector3.up * 0.05f;
            model.rotation = _overhead ? Quaternion.LookRotation(Vector3.up, socket.Inward) : Quaternion.LookRotation(socket.Inward);
            return model;
        }

        public Transform Spot(Vector3 point, bool rest)
        {
            var paint = new Facets();
            var accent = rest ? Mint : Sun;
            // 低矮的花萼托台。俯视时也能看到中心的金色晶体或薄荷色十字。
            for (int i = 0; i < 12; i++)
            {
                var a = Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward;
                var b = Quaternion.Euler(0f, (i + 1) * 30f, 0f) * Vector3.forward;
                var tip = (a + b).normalized * 0.74f + Vector3.up * (i % 2 == 0 ? 0.38f : 0.22f);
                paint.Face(b * 0.36f, a * 0.36f, tip, Ink, accent);
                paint.Face(a * 0.36f, b * 0.36f, Vector3.up * 0.18f, Ink, accent);
            }

            var model = Draw(rest ? "Rest bloom" : "Reward bloom", paint, _root, _paint);
            model.position = point;
            var symbol = new Facets();
            if (rest)
            {
                symbol.Crystal(new Vector3(0.17f, 0.55f, 0.17f), Mint, Light);
                symbol.Crystal(new Vector3(0.54f, 0.17f, 0.17f), Mint, Light);
                symbol.Crystal(new Vector3(0.17f, 0.17f, 0.54f), Mint, Light);
            }
            else
            {
                symbol.Crystal(new Vector3(0.39f, 0.59f, 0.39f), Sun, Light);
            }

            var material = rest ? _paint : _readability.Solid(ReadabilityRole.Pickup);
            Draw(rest ? "Healing cross" : "Golden shard", symbol, model, material).localPosition = Vector3.up * 1.05f;
            return model;
        }

        private Transform Draw(string name, Facets paint, Transform parent, Material material)
        {
            var mesh = paint.Build(name);
            _meshes.Add(mesh);
            var item = new GameObject(name);
            item.transform.SetParent(parent, false);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            ReadabilityKit.ConfigureRenderer(renderer);
            return item.transform;
        }

        public void Dispose()
        {
            if (_root != null)
            {
                _root.gameObject.SetActive(false);
                RoomObjects.Destroy(_root.gameObject);
            }
            foreach (var mesh in _meshes) RoomObjects.Destroy(mesh);
            _meshes.Clear();
            RoomObjects.Destroy(_paint);
        }

        // 每个物件一张带顶点色的网格,切面的顶点不共用,保留硬边和独立色块。
        private sealed class Facets
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Color32> _colors = new List<Color32>();

            public void Face(Vector3 a, Vector3 b, Vector3 c, Color32 edge, Color32 tip)
            {
                _vertices.Add(a); _vertices.Add(b); _vertices.Add(c);
                _colors.Add(edge); _colors.Add(edge); _colors.Add(tip);
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color32 edge, Color32 tip)
            {
                if (Vector3.Cross(b - a, c - a).z < 0f) Face(b, a, c, edge, tip);
                else Face(a, b, c, edge, tip);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 rise, Color32 color)
            {
                Face(a, b, a + rise, color, color);
                Face(a + rise, b, b + rise, color, color);
            }

            public void Tear(float width, float z, Color32 edge, Color32 tip)
            {
                // 每一横截面记录左右断口和高度。沿同一条曲折中线收窄,让各层轮廓始终嵌套。
                var left = new Vector3(-0.26f, 0f, z);
                var right = left;
                Slice(-0.33f, 0.56f, 0.94f);
                Slice(-0.86f, 0.4f, 1.23f);
                Slice(-0.59f, 0.93f, 1.68f);
                Slice(-0.78f, 0.53f, 2.18f);
                Slice(-0.15f, 0.61f, 2.47f);
                Slice(0.3f, 0.3f, 3.42f);

                void Slice(float min, float max, float y)
                {
                    float x = (min + max) * 0.5f;
                    float half = (max - min) * width * 0.5f;
                    var l = new Vector3(x - half, y, z);
                    var r = new Vector3(x + half, y, z);
                    if (left != right) Face(left, right, l, edge, tip);
                    if (l != r) Face(l, right, r, edge, tip);
                    left = l;
                    right = r;
                }
            }

            public void Crystal(Vector3 size, Color32 edge, Color32 tip)
            {
                var top = Vector3.up * size.y;
                var x = Vector3.right * size.x;
                var z = Vector3.forward * size.z;
                for (var i = 0; i < 4; i++)
                {
                    Face(z, x, top, edge, tip);
                    Face(x, z, -top, edge, tip);
                    (x, z) = (z, -x);
                }
            }

            public Mesh Build(string name)
            {
                var indices = new int[_vertices.Count];
                for (var i = 0; i < indices.Length; i++) indices[i] = i;
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_vertices);
                mesh.SetColors(_colors);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
                return mesh;
            }
        }
    }
}
