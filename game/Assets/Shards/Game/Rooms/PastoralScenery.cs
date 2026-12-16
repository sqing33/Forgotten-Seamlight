using System;
using System.Collections.Generic;
using Shards.Core.Randomness;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Rooms
{
    /// <summary>只使用风格档案的水彩材质。装饰在导航烘焙后创建,不参与碰撞、瞄准或镜头避让。</summary>
    internal sealed class PastoralScenery : IDisposable
    {
        private readonly Transform _root;
        private readonly WorldStyleService _style;
        private readonly List<Transform> _indicators = new List<Transform>();
        private readonly List<Mesh> _meshes = new List<Mesh>();

        public PastoralScenery(Room room, WorldStyleService style, ulong seed)
        {
            _style = style;
            _root = new GameObject("Pastoral Wind").transform;
            _root.SetParent(room.PropRoot, false);
            var random = new Rng(seed, 0x4752415353UL);
            var pennant = Pennant();
            _meshes.Add(pennant);
            foreach (var foot in room.WindFlags)
            {
                Primitive(PrimitiveType.Cylinder, "Flagstaff", foot + Vector3.up * 1.3f,
                    new Vector3(0.08f, 1.3f, 0.08f), StyleSlot.Wood);
                Primitive(PrimitiveType.Sphere, "Finial", foot + Vector3.up * 2.6f,
                    Vector3.one * 0.17f, StyleSlot.Prop);
                var flag = Indicator("Wind Flag", foot + Vector3.up * 2.1f, pennant, StyleSlot.Cloth);
                // 角落的旗杆有时离墙只有一米,避免旗尖伸进墙里。
                var margin = Vector3.Min(foot - room.Bounds.min, room.Bounds.max - foot);
                flag.localScale = new Vector3(1f, 1f, Mathf.Min(1f, Mathf.Min(margin.x, margin.z) / 1.65f));
            }

            foreach (var patch in room.GrassPatches)
            {
                var blades = Grass(patch.Radius, random);
                _meshes.Add(blades);
                var grass = Indicator("Wind Grass", patch.Position, blades, StyleSlot.Grass);
                // 俯视下保留叶片平面轮廓和风向，把最高叶尖留在预警层下方。
                if (room.ViewMode == Views.ViewModeId.TopDown2D)
                {
                    float height = Rendering.Readability.ReadabilityKit.GroundLift * 0.8f;
                    grass.localScale = new Vector3(1, height / blades.bounds.max.y, 1);
                }
            }
        }

        public void Point(Vector3 direction)
        {
            var rotation = Quaternion.LookRotation(direction);
            foreach (var indicator in _indicators)
            {
                indicator.rotation = rotation;
            }
        }

        public void Dispose()
        {
            if (_root != null)
            {
                _root.gameObject.SetActive(false);
                RoomObjects.Destroy(_root.gameObject);
            }

            foreach (var mesh in _meshes)
            {
                RoomObjects.Destroy(mesh);
            }
        }

        private Transform Indicator(string name, Vector3 position, Mesh mesh, StyleSlot slot)
        {
            var item = new GameObject(name);
            item.transform.SetParent(_root, false);
            item.transform.position = position;
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _style.GetMaterial(slot);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            _indicators.Add(item.transform);
            return item.transform;
        }

        // 有折面的双面三角旗。沿 +Z 收尖,从俯视看也有宽度,不会只剩下一条线。
        private static Mesh Pennant()
        {
            var mesh = new Mesh { name = "Folded Pennant" };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0.38f, 0f), new Vector3(0f, -0.38f, 0f),
                new Vector3(-0.28f, 0.25f, 0.55f), new Vector3(0.28f, -0.26f, 0.55f),
                new Vector3(0.08f, 0.15f, 1.02f), new Vector3(0.22f, -0.14f, 1.02f),
                new Vector3(0f, 0.04f, 1.6f),
            };
            mesh.triangles = new[]
            {
                0, 1, 2, 2, 1, 3, 2, 3, 4, 4, 3, 5, 4, 5, 6,
                2, 1, 0, 3, 1, 2, 4, 3, 2, 5, 3, 4, 6, 5, 4,
            };
            // 正反面共用顶点,不能用 RecalculateNormals 让两面法线相消。
            var normal = new Vector3(0.65f, 0.76f, 0f).normalized;
            mesh.normals = new[] { normal, normal, normal, normal, normal, normal, normal };
            return mesh;
        }

        // 每片草丛一个网格。根部按四重旋转对称散布,风向转过整象限时根部原地不动,草尖顺风伏倒。
        private static Mesh Grass(float radius, Rng random)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var indices = new List<int>();
            var clusters = Mathf.CeilToInt(radius * radius * 2f);
            for (var i = 0; i < clusters; i++)
            {
                var angle = random.NextFloat(0f, Mathf.PI * 0.5f);
                var center = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (Mathf.Sqrt(random.NextFloat()) * radius * 0.8f);
                for (var blade = -2; blade <= 2; blade++)
                {
                    var foot = center + new Vector3(0.07f * blade, 0f, random.NextFloat(-0.12f, 0.12f));
                    var tip = new Vector3(blade * 0.09f, random.NextFloat(0.23f, 0.46f), random.NextFloat(0.32f, 0.56f));
                    for (var side = 0; side < 4; side++)
                    {
                        var first = vertices.Count;
                        vertices.Add(foot - Vector3.right * 0.06f);
                        vertices.Add(foot + Vector3.right * 0.06f);
                        vertices.Add(foot + tip);
                        normals.Add(Vector3.up);
                        normals.Add(Vector3.up);
                        normals.Add((Vector3.up + tip).normalized);
                        indices.Add(first);
                        indices.Add(first + 2);
                        indices.Add(first + 1);
                        indices.Add(first);
                        indices.Add(first + 1);
                        indices.Add(first + 2);
                        foot = new Vector3(foot.z, 0f, -foot.x);
                    }
                }
            }

            var mesh = new Mesh { name = "Leaning Grass" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(indices, 0);
            return mesh;
        }

        private void Primitive(PrimitiveType shape, string name, Vector3 position, Vector3 scale, StyleSlot slot)
        {
            var item = GameObject.CreatePrimitive(shape);
            UnityEngine.Object.DestroyImmediate(item.GetComponent<Collider>());
            item.name = name;
            item.transform.SetParent(_root, false);
            item.transform.position = position;
            item.transform.localScale = scale;
            var renderer = item.GetComponent<Renderer>();
            renderer.sharedMaterial = _style.GetMaterial(slot);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
