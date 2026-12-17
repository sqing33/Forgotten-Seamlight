using System;
using System.Collections.Generic;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 像素世界的场景美术:有限调色板(深靛地面 + 青/品红/琥珀点缀)接管房间几何,
    /// 再铺"大像素"棋盘地格、网格线、行动边界饰条、出入口发光垫、入口到奖励点的电路走线
    /// 和四角的像素块堆。只接管房间几何与装饰,战斗提示、门和角色不参与染色。
    /// 离房时 Dispose 恢复原材质并销毁全部装饰与自有资产,不残留场景状态。
    /// </summary>
    internal sealed class PixelScenery : IDisposable
    {
        // 有限调色板:地面压深,让敌我可读性色(敌红橙、己方白蓝)永远能和背景分离。
        // 俯视下场景光照很暗:结构面靠自发光兜底亮度,墙最亮、掩体次之、地面再次之,
        // 网格线压到墙以下,保证「墙/掩体/地面」三层可辨而装饰线不抢主体。
        private static readonly Color FloorBase = Rgb(44, 46, 78);
        private static readonly Color Tile = Rgb(58, 60, 96);
        private static readonly Color GridLine = Rgb(86, 90, 136);
        private static readonly Color WallBody = Rgb(96, 102, 156);
        private static readonly Color WallTrim = Rgb(140, 146, 204);
        private static readonly Color CoverBody = Rgb(40, 116, 108);
        private static readonly Color AccentCyan = Rgb(53, 224, 214);
        private static readonly Color AccentMagenta = Rgb(224, 71, 158);
        private static readonly Color EntryAmber = Rgb(242, 163, 60);
        private static readonly Color Outline = Rgb(8, 9, 18);

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private readonly Room _room;
        private readonly float _grid;
        private readonly float _scale;
        private readonly float _halfX;
        private readonly float _halfZ;
        private readonly int _cellsX;
        private readonly int _cellsZ;
        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly GameObject _root = new GameObject("Pixel Scenery");
        private Transform _pastoral;
        private bool _disposed;

        public PixelScenery(Room room, float grid)
        {
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _grid = grid > 0f ? grid : PixelWorld.GridSize;
            _scale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            var extents = room.Bounds.extents;
            _halfX = extents.x;
            _halfZ = extents.z;
            _cellsX = 2 * Mathf.FloorToInt(_halfX / _grid);
            _cellsZ = 2 * Mathf.FloorToInt(_halfZ / _grid);
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;

            // 房间自带的田园装饰先藏起来,避免两套美术叠在一起。
            var scenery = room.Root.Find(RoomBuilder.SceneryName);
            if (scenery != null && scenery.gameObject.activeSelf)
            {
                _pastoral = scenery;
                scenery.gameObject.SetActive(false);
            }

            Replace(room, RoomBuilder.GroundName, Cel("Pixel Floor", FloorBase, Scale(FloorBase, 0.5f), 0f));
            Replace(room, RoomBuilder.PerimeterName, Cel("Pixel Perimeter", WallBody, Scale(WallBody, 0.65f), 2.4f));
            Replace(room, RoomBuilder.WallsName, Cel("Pixel Wall", WallBody, Scale(WallBody, 0.65f), 2.4f));
            Replace(room, RoomBuilder.CoverName, Cel("Pixel Cover", CoverBody, Scale(CoverBody, 0.65f), 2.4f));
            Replace(room, RoomBuilder.PlatformsName, Cel("Pixel Platform", CoverBody, Scale(CoverBody, 0.65f), 2.4f));
            Replace(room, RoomBuilder.RampsName, Cel("Pixel Ramp", CoverBody, Scale(CoverBody, 0.65f), 2.4f));

            BuildFloor();
            BuildFloorBits();
            BuildBoundary();
            BuildDoorPads();
            BuildTraces();
            BuildCornerStacks();
        }

        private void BuildFloor()
        {
            var tiles = new Batch();
            var lines = new Batch();
            var spanX = _cellsX * _grid;
            var spanZ = _cellsZ * _grid;
            var startX = -spanX * 0.5f;
            var startZ = -spanZ * 0.5f;
            for (var i = 0; i < _cellsX; i++)
            {
                for (var j = 0; j < _cellsZ; j++)
                {
                    if ((i + j) % 2 != 0) continue;
                    tiles.Quad(startX + (i + 0.5f) * _grid, startZ + (j + 0.5f) * _grid, _grid, _grid, 0.012f);
                }
            }

            // 网格线:每格边界一条细线,"格距"作为场地尺度直接读得出来。
            const float lineWidth = 0.06f;
            for (var i = 0; i <= _cellsX; i++)
            {
                lines.Quad(startX + i * _grid, 0f, lineWidth, spanZ, 0.02f);
            }

            for (var j = 0; j <= _cellsZ; j++)
            {
                lines.Quad(0f, startZ + j * _grid, spanX, lineWidth, 0.02f);
            }

            AddMesh("Pixel Tiles", tiles, Cel("Pixel Tile", Tile, Scale(Tile, 0.5f), 0f));
            AddMesh("Pixel Grid Lines", lines, Cel("Pixel Grid Line", GridLine, Scale(GridLine, 0.45f), 0f));
        }

        // 地砖碎块:按面积密度散在场内（基准 8 块 ×scale²，不设上限），用低饱和结构色不抢敌我可读性色。
        private void BuildFloorBits()
        {
            var count = RoomScaleDensity.AreaCount(8, _scale);
            if (count <= 0) return;
            var rng = new System.Random(SeedOf(_room.TemplateId));
            var batches = new[] { new Batch(), new Batch(), new Batch() };
            const float margin = 2.5f;
            var spanX = Mathf.Max(0.1f, _halfX - margin);
            var spanZ = Mathf.Max(0.1f, _halfZ - margin);
            for (var i = 0; i < count; i++)
            {
                var x = Mathf.Lerp(-spanX, spanX, (float)rng.NextDouble());
                var z = Mathf.Lerp(-spanZ, spanZ, (float)rng.NextDouble());
                var size = 0.3f + (float)rng.NextDouble() * 0.45f;
                batches[i % batches.Length].Quad(x, z, size, size, 0.026f);
            }

            var paints = new[]
            {
                Cel("Pixel Flat Bit", Tile, Scale(Tile, 0.4f), 0f),
                Cel("Pixel Grid Bit", GridLine, Scale(GridLine, 0.4f), 0f),
                Cel("Pixel Trim Bit", WallTrim, Scale(WallTrim, 0.35f), 0f),
            };
            for (var i = 0; i < batches.Length; i++)
            {
                if (batches[i].Count > 0)
                {
                    AddMesh("Pixel Floor Bits " + i, batches[i], paints[i]);
                }
            }
        }

        private static int SeedOf(string text)
        {
            unchecked
            {
                var hash = 2166136261;
                if (text != null)
                {
                    for (var i = 0; i < text.Length; i++) hash = (hash ^ text[i]) * 16777619;
                }

                return unchecked((int)hash);
            }
        }

        private void BuildBoundary()
        {
            // 围墙内沿一圈亮色饰条:行动边界在任何档位都一眼可读。
            const float inset = 0.35f;
            const float width = 0.22f;
            var batch = new Batch();
            batch.Quad(0f, _halfZ - inset, _halfX * 2f - inset * 2f, width, 0.03f);
            batch.Quad(0f, -_halfZ + inset, _halfX * 2f - inset * 2f, width, 0.03f);
            batch.Quad(_halfX - inset, 0f, width, _halfZ * 2f - inset * 2f, 0.03f);
            batch.Quad(-_halfX + inset, 0f, width, _halfZ * 2f - inset * 2f, 0.03f);
            AddMesh("Pixel Boundary", batch, Cel("Pixel Trim", WallTrim, Scale(WallTrim, 0.4f), 0f));
        }

        private void BuildDoorPads()
        {
            var entries = new Batch();
            var exits = new Batch();
            foreach (var door in _room.Doors)
            {
                var local = door.Position + door.Inward * 1.2f - _root.transform.position;
                var inner = door.Position + door.Inward * 2.6f - _root.transform.position;
                var batch = door.Role == RoomDoorRole.Entry ? entries : exits;
                batch.Quad(local.x, local.z, 2.2f, 2.2f, 0.05f);
                batch.Quad(inner.x, inner.z, 0.7f, 0.7f, 0.05f);
            }

            if (entries.Count > 0)
            {
                AddMesh("Pixel Entry Pads", entries, Cel("Pixel Entry", EntryAmber, Scale(EntryAmber, 0.6f), 0f));
            }

            if (exits.Count > 0)
            {
                AddMesh("Pixel Exit Pads", exits, Cel("Pixel Exit", AccentCyan, Scale(AccentCyan, 0.6f), 0f));
            }
        }

        private void BuildTraces()
        {
            RoomDoorSocket entry = null;
            foreach (var door in _room.Doors)
            {
                if (door.Role == RoomDoorRole.Entry)
                {
                    entry = door;
                    break;
                }
            }

            if (entry == null) return;
            var origin = _root.transform.position;
            var start = entry.Position + entry.Inward * 1.8f - origin;
            var end = _room.RewardSpot - origin;
            var targetX = SnapToLine(end.x, _cellsX);
            var targetZ = SnapToLine(end.z, _cellsZ);
            var batch = new Batch();
            const float width = 0.09f;
            Segment(batch, start.x, start.z, targetX, start.z, width);
            Segment(batch, targetX, start.z, targetX, targetZ, width);
            if (batch.Count > 0)
            {
                AddMesh("Pixel Trace", batch, Cel("Pixel Trace", AccentMagenta, Scale(AccentMagenta, 0.55f), 0f));
            }
        }

        // 网格线位于 -span/2 + i*grid;把端点吸附到最近的线上,走线永远沿格线。
        private float SnapToLine(float value, int cells)
        {
            var start = -cells * _grid * 0.5f;
            return start + Mathf.Round((value - start) / _grid) * _grid;
        }

        private static void Segment(Batch batch, float x0, float z0, float x1, float z1, float width)
        {
            if (Math.Abs(x1 - x0) < 0.05f && Math.Abs(z1 - z0) < 0.05f) return;
            if (Math.Abs(z1 - z0) < 0.05f)
            {
                batch.Quad((x0 + x1) * 0.5f, z0, Math.Abs(x1 - x0), width, 0.017f);
            }
            else if (Math.Abs(x1 - x0) < 0.05f)
            {
                batch.Quad(x0, (z0 + z1) * 0.5f, width, Math.Abs(z1 - z0), 0.017f);
            }
            else
            {
                batch.Quad((x0 + x1) * 0.5f, (z0 + z1) * 0.5f, Math.Abs(x1 - x0), Math.Abs(z1 - z0), 0.017f);
            }
        }

        private void BuildCornerStacks()
        {
            var paint = new[]
            {
                Cel("Pixel Bit Cyan", AccentCyan, Scale(AccentCyan, 0.5f), 0f),
                Cel("Pixel Bit Magenta", AccentMagenta, Scale(AccentMagenta, 0.5f), 0f),
                Cel("Pixel Bit Amber", EntryAmber, Scale(EntryAmber, 0.5f), 0f),
            };
            var sizes = new[] { 0.52f, 0.37f, 0.22f };
            var heights = new[] { 0.26f, 0.705f, 1.0f };
            for (var sx = -1; sx <= 1; sx += 2)
            {
                for (var sz = -1; sz <= 1; sz += 2)
                {
                    for (var level = 0; level < sizes.Length; level++)
                    {
                        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        cube.name = "Pixel Bit " + sx + " " + sz + " " + level;
                        RemoveCollider(cube);
                        cube.transform.SetParent(_root.transform, false);
                        cube.transform.localPosition = new Vector3(sx * (_halfX - 1.1f), heights[level], sz * (_halfZ - 1.1f));
                        cube.transform.localScale = Vector3.one * sizes[level];
                        cube.GetComponent<MeshRenderer>().sharedMaterial = paint[(level + (sx > 0 ? 0 : 1) + (sz > 0 ? 0 : 2)) % paint.Length];
                    }
                }
            }
        }

        private static void RemoveCollider(GameObject target)
        {
            var collider = target.GetComponent<Collider>();
            if (collider == null) return;
            if (Application.isPlaying) Object.Destroy(collider);
            else Object.DestroyImmediate(collider);
        }

        private Material Cel(string name, Color baseColor, Color emission, float outline)
        {
            var recipe = new CelRecipe
            {
                BaseColor = baseColor,
                VertexColorAmount = 0f,
                ShadowTint = new Color(baseColor.r * 0.6f + 0.03f, baseColor.g * 0.6f + 0.03f, baseColor.b * 0.65f + 0.07f),
                ToneSteps = 2,
                Emission = emission,
                OutlineColor = Outline,
                OutlineWidth = outline,
                OutlineMaxWorld = 0.05f,
                PaperGrain = 0f,
            };
            var material = recipe.CreateMaterial(null);
            material.name = name;
            _owned.Add(material);
            return material;
        }

        private static Color Scale(Color color, float factor) => new Color(color.r * factor, color.g * factor, color.b * factor, color.a);

        private void Replace(Room room, string group, Material material)
        {
            var node = room.Root.Find(group);
            if (node == null) return;
            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                if (_originals.ContainsKey(renderer)) continue;
                _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = material;
            }
        }

        private MeshRenderer AddMesh(string name, Batch batch, Material paint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            var mesh = new Mesh { name = name };
            _owned.Add(mesh);
            mesh.SetVertices(batch.Vertices);
            mesh.SetNormals(batch.Normals);
            mesh.SetUVs(0, batch.Uvs);
            mesh.SetIndices(batch.Indices.ToArray(), MeshTopology.Triangles, 0);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = paint;
            return renderer;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var pair in _originals)
            {
                if (pair.Key != null) pair.Key.sharedMaterial = pair.Value;
            }

            _originals.Clear();
            if (_pastoral != null) _pastoral.gameObject.SetActive(true);
            if (_root != null) _root.SetActive(false);
            RoomObjects.Destroy(_root);
            foreach (var asset in _owned) RoomObjects.Destroy(asset);
            _owned.Clear();
        }

        /// <summary>
        /// XZ 平面上的水平四边形。两种绕序都发(双面兜底),法线一律朝上:
        /// 主通道 Cull Back 只画其中一面,描边通道 Cull Front 画另一面,互不打架。
        /// </summary>
        private sealed class Batch
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<int> _indices = new List<int>();

            public List<Vector3> Vertices => _vertices;
            public List<Vector3> Normals => _normals;
            public List<Vector2> Uvs => _uvs;
            public List<int> Indices => _indices;
            public int Count => _indices.Count;

            public void Quad(float cx, float cz, float width, float depth, float y)
            {
                var x0 = cx - width * 0.5f;
                var x1 = cx + width * 0.5f;
                var z0 = cz - depth * 0.5f;
                var z1 = cz + depth * 0.5f;
                var start = _vertices.Count;
                _vertices.Add(new Vector3(x0, y, z0));
                _vertices.Add(new Vector3(x1, y, z0));
                _vertices.Add(new Vector3(x1, y, z1));
                _vertices.Add(new Vector3(x0, y, z1));
                for (var i = 0; i < 4; i++)
                {
                    _normals.Add(Vector3.up);
                }

                _uvs.Add(new Vector2(0f, 0f));
                _uvs.Add(new Vector2(1f, 0f));
                _uvs.Add(new Vector2(1f, 1f));
                _uvs.Add(new Vector2(0f, 1f));
                _indices.Add(start);
                _indices.Add(start + 3);
                _indices.Add(start + 2);
                _indices.Add(start);
                _indices.Add(start + 2);
                _indices.Add(start + 1);
                _indices.Add(start);
                _indices.Add(start + 2);
                _indices.Add(start + 3);
                _indices.Add(start);
                _indices.Add(start + 1);
                _indices.Add(start + 2);
            }
        }
    }
}
