using System;
using System.Collections.Generic;
using Shards.Game.Rendering;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>水墨布景对掩体尺寸的分类规则（按角色尺度判断，房间缩放时阈值同比换算）。</summary>
    public static class InkSceneryRules
    {
        /// <summary>原尺寸模板里“大方砚”掩体的最小水平边长（米，角色尺度）。</summary>
        public const float InkwellMinWidth = 4f;

        /// <summary>这块掩体是否走大方砚/墨池装饰分支；缩放后的掩体要用同一角色尺度阈值判断。</summary>
        public static bool UsesInkwell(float width, float roomScale)
        {
            var factor = roomScale > 0f ? roomScale : 1f;
            return width >= InkwellMinWidth * factor;
        }
    }

    /// <summary>样房的宣纸、层峦和朱印。仅接管房间几何,战斗提示、门和角色不参与染色。</summary>
    internal sealed class InkScenery : IDisposable
    {
        private static readonly Color Paper = new Color32(244, 236, 212, 255);
        private static readonly Color Mist = new Color32(177, 188, 179, 255);
        private static readonly Color Ink = new Color32(26, 35, 42, 255);
        private static readonly Color Seal = new Color32(157, 49, 40, 255);

        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly Material _oldSky = RenderSettings.skybox;
        private readonly Material _sky;
        private readonly GameObject _root = new GameObject("Ink Landscape");
        private readonly Transform _pastoral;
        private readonly Material _near;
        private readonly MeshRenderer[] _strokes;

        public InkScenery(Room room, Texture grain, int limit)
        {
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;
            _strokes = new MeshRenderer[limit];
            var scenery = room.Root.Find(RoomBuilder.SceneryName);
            if (scenery != null && scenery.gameObject.activeSelf)
            {
                _pastoral = scenery;
                _pastoral.gameObject.SetActive(false);
            }

            try
            {
                Material Wash(string name, Color pigment, Color wash)
                {
                    var recipe = new WatercolorRecipe
                    {
                        BaseColor = pigment, WashColor = wash, PaperColor = Paper, PaperGrain = 0.17f,
                        PaperShow = 0.06f, ShadowTint = new Color(0.76f, 0.79f, 0.8f), DistanceWash = 0f,
                    };
                    var material = recipe.CreateMaterial(grain);
                    material.name = name;
                    _owned.Add(material);
                    return material;
                }

                var paper = Wash("Rice Paper", Paper, Color.Lerp(Paper, Mist, 0.55f));
                var slate = Wash("Ink Stone", Color.Lerp(Mist, Ink, 0.58f), Ink);
                var path = Wash("Pale Ink", Mist, Color.Lerp(Mist, Ink, 0.25f));
                Replace(room, RoomBuilder.GroundName, paper);
                Replace(room, RoomBuilder.PerimeterName, paper);
                Replace(room, RoomBuilder.WallsName, slate);
                Replace(room, RoomBuilder.CoverName, slate);
                Replace(room, RoomBuilder.PlatformsName, path);
                Replace(room, RoomBuilder.RampsName, path);

                _near = Wash("Near Ink", Mist, Ink);
                var brush = Wash("Brush Tip", Ink, Ink);
                var stamp = Wash("Cinnabar", Seal, Seal);
                var mural = new Mural(room.Bounds.extents, room.ScaleFactor > 0f ? room.ScaleFactor : 1f);
                DressCrossing(room, mural, path, paper, brush, stamp);
                DressInkKit(room, RoomKit.Wash(_root.transform, _owned));
                mural.Ridges(0.65f, 0.02f, 7f);
                AddMesh("Mist Peaks", mural, path);
                mural.Ridges(0.39f, 0.04f, 31f);
                AddMesh("Ink Peaks", mural, _near);
                mural.Marks(-1);
                AddMesh("Seal", mural, stamp);
                for (var i = 0; i < limit; i++)
                {
                    mural.Marks(i);
                    _strokes[i] = AddMesh("Ink Stroke " + (i + 1), mural, brush);
                }
                Show(0);

                _sky = new Material(ShardsShaders.WatercolorSky) { name = "Ink Sky" };
                _owned.Add(_sky);
                _sky.SetTexture("_PaperNoise", grain);
                _sky.SetColor("_ZenithColor", Mist);
                _sky.SetColor("_HorizonColor", Paper);
                _sky.SetColor("_GroundColor", Mist);
                _sky.SetColor("_CloudColor", Paper);
                _sky.SetColor("_CloudShadeColor", Mist);
                RenderSettings.skybox = _sky;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void DressCrossing(Room room, Mural mural, Material path, Material paper, Material brush, Material stamp)
        {
            // 各取一段平岸，避开坡脚和门口。滩面是纸上的薄染，不向水面投射贴花。
            var bank = BankPosition(room.TemplateId, room.ScaleFactor);
            if (bank == Vector3.zero) return;
            mural.Shallows(bank);
            AddMesh("Shallows", mural, path);

            var bridge = room.TemplateId == "ink.ots.combat.bridge";
            var scale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            var toLocal = _root.transform.worldToLocalMatrix;
            foreach (Transform block in room.Root.Find(RoomBuilder.CoverName))
            {
                var surface = toLocal * block.localToWorldMatrix;
                if (InkSceneryRules.UsesInkwell(block.localScale.x, scale)) mural.Inkwell(surface);
                else mural.Bands(surface, bridge);
            }
            AddMesh("Stone Carving", mural, brush);
            if (!bridge)
            {
                foreach (Transform block in room.Root.Find(RoomBuilder.CoverName))
                    if (!InkSceneryRules.UsesInkwell(block.localScale.x, scale)) mural.SealStone(toLocal * block.localToWorldMatrix);
                AddMesh("Stone Seals", mural, stamp);
            }
            foreach (Transform ramp in room.Root.Find(RoomBuilder.RampsName))
                mural.Slope(toLocal * ramp.localToWorldMatrix);
            mural.Ripples(bank);
            AddMesh("Dry Brush", mural, paper);
        }

        private static void DressInkKit(Room room, RoomKit kit)
        {
            // 保留模板原有遮挡轮廓。把印石做成贴在实心方柱上的浅浮雕，避免旗尾横穿通道。
            var roomScale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            foreach (Transform block in room.Root.Find(RoomBuilder.CoverName))
            {
                var size = block.localScale;
                var center = block.localPosition;
                if (InkSceneryRules.UsesInkwell(size.x, roomScale))
                {
                    var rim = center + Vector3.up * (size.y * 0.5f);
                    var scale = new Vector3(1.44f, 0.68f, 1.48f);
                    kit.Place("SL_Inkstone", rim, 0, scale);
                    kit.Place("SL_InkPool", rim, 0, scale);
                    foreach (int side in new[] { -1, 1 })
                        kit.Place("SL_SealMonolith", rim + new Vector3(0.42f * side, -size.y, side * (size.z / 2 + 0.042f)),
                            side == 1 ? 0 : 180, new Vector3(1, size.y / 3.93f, 0.1f));
                    continue;
                }
                if (size.y < 2f)
                {
                    kit.Place("SL_BridgePier", center + Vector3.up * (size.y * 0.5f), 0, new Vector3(1, 0.15f, 0.64f));
                    continue;
                }
                for (int face = 0; face < 4; face++)
                {
                    float yaw = face * 90;
                    var front = Quaternion.Euler(0, yaw, 0);
                    var offset = new Vector3(0.31f, -size.y / 2, size.x / 2 + 0.042f);
                    kit.Place("SL_SealMonolith", center + front * offset, yaw, new Vector3(0.72f, size.y / 3.93f, 0.1f));
                }
            }

            // 地面仍是一整块。只在原有滩纹上铺浅浮雕，最高点低于贴地预警的 3 cm。
            var bank = BankPosition(room.TemplateId, room.ScaleFactor);
            if (bank != Vector3.zero)
            {
                bank += new Vector3(0, 0.007f, 1.6f);
                var scale = new Vector3(1.6f, 0.028f, 0.8f);
                kit.Place("SL_ShoalBed", bank, 0, scale, taperShore: true);
                kit.Place("SL_ShoalInk", bank, 0, scale, taperShore: true);
            }

            // 墙外两端的断桥框住远景，不在平坦的战斗路线制造假缺口。
            float angle = room.PlayerSpawnYaw;
            var rotation = Quaternion.Euler(0, angle, 0);
            var half = room.Bounds.extents;
            float distance = Mathf.Abs((rotation * Vector3.forward).x) > 0.5f ? half.x : half.z;
            var origin = rotation * new Vector3(0, room.Bounds.size.y + 0.85f, distance + 4.5f);
            foreach (int side in new[] { -1, 1 })
            {
                float yaw = angle + side * 90;
                var edge = origin + rotation * Vector3.right * (side * 4);
                kit.Place("SL_BrokenSpan", edge, yaw);
                kit.Place("SL_Landing", edge, yaw + 180);
                kit.Place("SL_SealMonolith", edge + rotation * Vector3.right * (side * 2), angle + 180);
                foreach (int foot in new[] { -1, 1 })
                    kit.Place("SL_BridgePier", edge + rotation * new Vector3(-side * 1.4f, -2, foot * 1.1f));
            }
        }

        private static Vector3 BankPosition(string id, float scale)
        {
            var factor = scale > 0f ? scale : 1f;
            var raw = id switch
            {
                "ink.ots.combat.bay" => new Vector3(-3, 0, -8),
                "ink.ots.combat.bridge" => new Vector3(0, 0, -5),
                "ink.fp.combat.gallery" => new Vector3(0, 0, -11),
                "ink.fp.combat.ferry" => new Vector3(0, 0, -6),
                _ => Vector3.zero,
            };
            return new Vector3(raw.x * factor, raw.y, raw.z * factor);
        }

        private void Replace(Room room, string group, Material material)
        {
            var node = room.Root.Find(group);
            if (node == null) return;
            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = material;
            }
        }

        private MeshRenderer AddMesh(string name, Mural mural, Material paint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            var mesh = new Mesh { name = name };
            _owned.Add(mesh);
            mural.Flush(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterial = paint;
            return renderer;
        }

        public void Show(int stacks)
        {
            var pigment = Color.Lerp(Mist, Ink, 0.29f + 0.63f * stacks / _strokes.Length);
            _near.SetColor("_BaseColor", pigment);
            _near.SetColor("_WashColor", Color.Lerp(pigment, Ink, 0.45f));
            for (var i = 0; i < _strokes.Length; i++)
                if (_strokes[i] != null) _strokes[i].enabled = i < stacks;
        }

        public void Dispose()
        {
            if (RenderSettings.skybox == _sky) RenderSettings.skybox = _oldSky;
            foreach (var pair in _originals)
                if (pair.Key != null) pair.Key.sharedMaterial = pair.Value;
            if (_pastoral != null) _pastoral.gameObject.SetActive(true);
            if (_root != null) _root.SetActive(false);
            RoomObjects.Destroy(_root);
            foreach (var asset in _owned) RoomObjects.Destroy(asset);
        }

        // 同色笔触合成无碰撞网格，坐标相对房间地面中心。
        private sealed class Mural
        {
            private readonly Vector3 _half;
            private readonly float _scale;
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<int> _indices = new List<int>();

            public Mural(Vector3 half, float scale = 1f)
            {
                _half = half;
                _scale = scale > 0f ? scale : 1f;
            }

            // 滩面与留白均低于足印和危险线。两端收尖，横向断纹区别于进攻方向。
            public void Shallows(Vector3 bank)
            {
                for (var i = 0; i <= 64; i++)
                {
                    var t = i / 64f;
                    var p = bank + new Vector3((16f * t - 8f) * _scale, 0.003f, 0.34f * Mathf.Sin(12f * t) * _scale);
                    var spread = Vector3.forward * (Mathf.Sin(Mathf.PI * t) * (0.96f + 0.2f * Mathf.Sin(31f * t)) * _scale);
                    Pair(p + spread, p - spread, i == 0);
                }
            }

            public void Ripples(Vector3 bank)
            {
                for (var i = 0; i < 9; i++)
                {
                    var x = (i - 4) * 1.32f * _scale;
                    var p = bank + new Vector3(x, 0.005f, (0.34f * Mathf.Sin(6f + 0.75f * x) + (i % 3 - 1) * 0.27f) * _scale);
                    Pair(p - Vector3.right * (0.54f * _scale), p - Vector3.right * (0.54f * _scale), true);
                    Pair(p + Vector3.forward * (0.06f * _scale), p - Vector3.forward * (0.035f * _scale), false);
                    Pair(p + Vector3.right * (0.98f * _scale), p + Vector3.right * (0.98f * _scale), false);
                }
            }

            // 方砚顶面偏北的椭圆墨池。所有雕饰都在原掩体的单位立方体表面绘制。
            public void Inkwell(Matrix4x4 surface)
            {
                for (var i = 0; i <= 24; i++)
                {
                    var angle = i * Mathf.PI / 24f;
                    var x = -0.4f * Mathf.Cos(angle);
                    var z = 0.25f * Mathf.Sin(angle);
                    Pair(surface.MultiplyPoint3x4(new Vector3(x, 0.502f, 0.13f + z)),
                        surface.MultiplyPoint3x4(new Vector3(x, 0.502f, 0.13f - z)), i == 0);
                }
                Bands(surface, false);
            }

            public void Bands(Matrix4x4 surface, bool pier)
            {
                for (var i = 0; i < 4; i++)
                {
                    var face = surface * Matrix4x4.Rotate(Quaternion.Euler(0, 90f * i, 0));
                    Panel(face, -0.5f, 0.5f, 0.37f, 0.42f);
                    Panel(face, -0.5f, 0.5f, -0.45f, -0.33f);
                    if (pier)
                    {
                        Panel(face, -0.5f, 0.5f, 0.26f, 0.31f);
                        Panel(face, -0.39f, -0.32f, -0.33f, 0.26f);
                        Panel(face, 0.32f, 0.39f, -0.33f, 0.26f);
                    }
                }
            }

            public void SealStone(Matrix4x4 surface)
            {
                for (var i = 0; i < 4; i++)
                {
                    var face = surface * Matrix4x4.Rotate(Quaternion.Euler(0, 90f * i, 0));
                    Panel(face, -0.19f, 0.19f, 0.17f, 0.21f);
                    Panel(face, -0.19f, 0.19f, -0.09f, -0.05f);
                    Panel(face, -0.19f, -0.14f, -0.05f, 0.17f);
                    Panel(face, 0.14f, 0.19f, -0.05f, 0.17f);
                    Panel(face, -0.065f, -0.02f, -0.05f, 0.11f);
                    Panel(face, 0.02f, 0.065f, 0.01f, 0.17f);
                }
            }

            private void Panel(Matrix4x4 face, float left, float right, float bottom, float top)
            {
                Vector3 Point(float x, float y) => face.MultiplyPoint3x4(new Vector3(x, y, -0.502f));
                Pair(Point(left, top), Point(left, bottom), true);
                Pair(Point(right, top), Point(right, bottom), false);
            }

            public void Slope(Matrix4x4 ramp)
            {
                // RoomBuilder 的单位楔体沿局部 +Z 升高，坡中留给预警。
                Vector3 Point(float x, float z) => ramp.MultiplyPoint3x4(new Vector3(x, z + 0.504f, z));
                for (var i = 0; i < 6; i++)
                {
                    var x = i % 2 == 0 ? -0.4f : 0.4f;
                    var z = i * 0.16f - 0.4f;
                    Pair(Point(x - 0.07f, z + 0.04f), Point(x - 0.07f, z), true);
                    Pair(Point(x + 0.07f, z + 0.03f), Point(x + 0.07f, z + 0.02f), false);
                }
            }

            public void Ridges(float height, float inset, float seed)
            {
                for (var side = 0; side < 4; side++)
                {
                    var width = side % 2 == 0 ? _half.x : _half.z;
                    var steps = Mathf.CeilToInt(width * 12f);
                    for (var i = 0; i <= steps; i++)
                    {
                        var x = Mathf.Lerp(-width, width, (float)i / steps);
                        var t = seed + side * 10f;
                        var rise = 0.12f + 0.68f * Mathf.PerlinNoise(x * 0.21f, t)
                            + 0.2f * Mathf.PerlinNoise(x * 1.3f, t);
                        Edge(side, x, 0f, _half.y * 2f * height * rise, inset, i == 0);
                    }
                }
            }

            // 朱印旁的四道笔锋随墨势出现，数形状即可读层数。每面重复，转身仍看得到。
            public void Marks(int stroke)
            {
                for (var side = 0; side < 4; side++)
                {
                    var width = side % 2 == 0 ? _half.x : _half.z;
                    var count = Mathf.Max(1, Mathf.RoundToInt(width / 4f));
                    for (var i = 0; i < count; i++)
                    {
                        var x = Mathf.Lerp(-width, width, (i + 0.5f) / count) - 1.1f;
                        var y = _half.y * 1.43f;
                        if (stroke < 0)
                        {
                            Edge(side, x, y, y + 0.46f, 0.06f, true);
                            Edge(side, x + 0.46f, y, y + 0.46f, 0.06f, false);
                            continue;
                        }
                        x += 0.72f + stroke * 0.39f;
                        Edge(side, x, y - 0.16f, y + 0.03f, 0.06f, true);
                        Edge(side, x + 0.08f, y - 0.1f, y + 0.38f, 0.06f, false);
                        Edge(side, x + 0.23f, y + 0.22f, y + 0.64f, 0.06f, false);
                        Edge(side, x + 0.32f, y + 0.73f, y + 0.75f, 0.06f, false);
                    }
                }
            }

            private void Edge(int side, float x, float low, float high, float inset, bool first)
            {
                var depth = side % 2 == 0 ? _half.z : _half.x;
                var p = Quaternion.Euler(0f, side * 90f, 0f) * new Vector3(x, 0f, inset - depth);
                Pair(p + Vector3.up * low, p + Vector3.up * high, first);
            }

            private void Pair(Vector3 a, Vector3 b, bool first)
            {
                var n = _vertices.Count;
                _vertices.Add(a);
                _vertices.Add(b);
                if (first) return;
                _indices.Add(n - 2); _indices.Add(n); _indices.Add(n - 1);
                _indices.Add(n - 1); _indices.Add(n); _indices.Add(n + 1);
            }

            public void Flush(Mesh mesh)
            {
                mesh.SetVertices(_vertices);
                mesh.SetTriangles(_indices, 0);
                mesh.RecalculateNormals();
                _vertices.Clear();
                _indices.Clear();
            }
        }
    }
}
