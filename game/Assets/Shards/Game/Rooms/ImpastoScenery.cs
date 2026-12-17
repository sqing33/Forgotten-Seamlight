using System;
using System.Collections.Generic;
using Shards.Game.Rendering;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 油画厚涂世界(world.impasto)的场景美术:浓郁的厚涂颜料、画布纹理与刮刀痕。
    /// 接管地面、围墙、掩体、平台、坡道的材质与天空盒;
    /// 装饰全部按场地面积/周长生成:刮刀棱脊沿墙一圈布、颜料色块按面积撒、笔触带沿墙面长度铺,
    /// 不写死数量或坐标表。只有视觉网格,不带碰撞体,不影响导航与战斗。
    /// 种子取自模板 id,同图必同画;调色板按模板 id 里的场景名(麦田/码头/花园)切换。
    /// </summary>
    internal sealed class ImpastoScenery : IDisposable
    {
        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private static readonly Color ShadowTint = Rgb(148, 128, 150);
        private static readonly Color CanvasCream = Rgb(245, 232, 198);

        private sealed class Palette
        {
            public Color Ground, GroundWash, GroundPatch;
            public float GroundPatchCoverage;
            public Color Wall, WallWash, WallTop;
            public Color Cover, CoverWash;
            public Color Platform, PlatformWash, PlatformTop;
            public Color Ramp, RampWash;
            public Color[] Dabs;
            public Color[] Strokes;
            public Color SkyZenith, SkyHorizon, SkyGround, Cloud, CloudShade;
        }

        // 麦田坡地:金黄麦浪、赭石土与暖色晒场
        private static readonly Palette Wheat = new Palette
        {
            Ground = Rgb(212, 156, 52), GroundWash = Rgb(168, 108, 32), GroundPatch = Rgb(122, 78, 32), GroundPatchCoverage = 0.22f,
            Wall = Rgb(236, 214, 150), WallWash = Rgb(204, 176, 110), WallTop = Rgb(248, 234, 186),
            Cover = Rgb(232, 188, 78), CoverWash = Rgb(188, 138, 50),
            Platform = Rgb(196, 162, 72), PlatformWash = Rgb(156, 122, 50), PlatformTop = Rgb(228, 200, 106),
            Ramp = Rgb(214, 180, 92), RampWash = Rgb(176, 144, 68),
            Dabs = new[] { Rgb(250, 206, 78), Rgb(232, 120, 44), Rgb(188, 62, 48), Rgb(246, 238, 210), Rgb(66, 110, 92), Rgb(86, 122, 168) },
            Strokes = new[] { Rgb(252, 226, 130), Rgb(224, 104, 40), Rgb(244, 240, 220), Rgb(74, 122, 150) },
            SkyZenith = Rgb(64, 116, 172), SkyHorizon = Rgb(246, 206, 128), SkyGround = Rgb(186, 140, 60),
            Cloud = Rgb(252, 240, 214), CloudShade = Rgb(216, 190, 150),
        };

        // 港口码头:石板岸、木栈桥、朱红与群青的集装箱
        private static readonly Palette Harbor = new Palette
        {
            Ground = Rgb(112, 132, 148), GroundWash = Rgb(72, 96, 120), GroundPatch = Rgb(154, 122, 86), GroundPatchCoverage = 0.2f,
            Wall = Rgb(188, 200, 206), WallWash = Rgb(140, 160, 176), WallTop = Rgb(224, 230, 228),
            Cover = Rgb(196, 78, 58), CoverWash = Rgb(140, 58, 54),
            Platform = Rgb(168, 118, 68), PlatformWash = Rgb(128, 84, 50), PlatformTop = Rgb(200, 154, 96),
            Ramp = Rgb(178, 132, 82), RampWash = Rgb(134, 96, 60),
            Dabs = new[] { Rgb(240, 168, 60), Rgb(46, 132, 170), Rgb(226, 226, 214), Rgb(204, 68, 52), Rgb(62, 148, 118), Rgb(250, 214, 92) },
            Strokes = new[] { Rgb(250, 214, 120), Rgb(206, 70, 52), Rgb(228, 232, 224), Rgb(46, 110, 150) },
            SkyZenith = Rgb(40, 92, 148), SkyHorizon = Rgb(250, 188, 108), SkyGround = Rgb(66, 102, 128),
            Cloud = Rgb(250, 236, 208), CloudShade = Rgb(196, 176, 168),
        };

        // 庭院花园:浓绿草坪、暖白石材、玫瑰与紫罗兰
        private static readonly Palette Garden = new Palette
        {
            Ground = Rgb(108, 162, 76), GroundWash = Rgb(70, 126, 66), GroundPatch = Rgb(206, 186, 132), GroundPatchCoverage = 0.26f,
            Wall = Rgb(236, 226, 202), WallWash = Rgb(204, 188, 162), WallTop = Rgb(248, 240, 220),
            Cover = Rgb(72, 128, 72), CoverWash = Rgb(46, 96, 68),
            Platform = Rgb(212, 198, 168), PlatformWash = Rgb(168, 156, 138), PlatformTop = Rgb(236, 226, 198),
            Ramp = Rgb(220, 206, 178), RampWash = Rgb(178, 164, 142),
            Dabs = new[] { Rgb(224, 66, 92), Rgb(248, 196, 68), Rgb(98, 92, 176), Rgb(250, 244, 226), Rgb(70, 150, 172), Rgb(240, 124, 58) },
            Strokes = new[] { Rgb(250, 196, 76), Rgb(220, 70, 96), Rgb(250, 244, 226), Rgb(98, 92, 176) },
            SkyZenith = Rgb(82, 130, 190), SkyHorizon = Rgb(252, 224, 156), SkyGround = Rgb(120, 152, 92),
            Cloud = Rgb(254, 246, 226), CloudShade = Rgb(212, 204, 190),
        };

        private static Palette Pick(string templateId)
        {
            var id = templateId ?? string.Empty;
            if (id.IndexOf("harbor", StringComparison.Ordinal) >= 0) return Harbor;
            if (id.IndexOf("garden", StringComparison.Ordinal) >= 0) return Garden;
            return Wheat;
        }

        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly Dictionary<Color, Material> _accents = new Dictionary<Color, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly Palette _palette;
        private readonly Texture _grain;
        private readonly Material _oldSky;
        private Material _sky;
        private Transform _pastoral;
        private GameObject _root;
        private readonly IReadOnlyList<Vector2> _clusters;
        private bool _disposed;

        /// <summary>刮刀棱脊数量(按周长生成)。</summary>
        public int RidgeCount { get; private set; }

        /// <summary>地面颜料色块数量(按面积生成)。</summary>
        public int DabCount { get; private set; }

        /// <summary>墙面笔触带数量(按周长生成)。</summary>
        public int BandCount { get; private set; }

        /// <summary>装饰水平尺寸随房间放大比例(基础房 1,×5 房 5),与地面贴图的米制平铺对应。</summary>
        public float DecorationScale { get; private set; } = 1f;

        /// <summary>复用的核心层中场掩体簇数量(基础房为 0,×5 房为核心层按面积生成的簇数)。</summary>
        public int MidfieldClusterCount => _clusters != null ? _clusters.Count : 0;

        /// <summary>摆放中场掩体簇附近的装饰件数(色块 + 棱脊),按核心层 MidfieldClusters 复用。</summary>
        public int ClusterDecorationCount { get; private set; }

        public int DecorationCount => RidgeCount + DabCount + BandCount;

        public ImpastoScenery(Room room, Texture grain, IReadOnlyList<Vector2> midfieldClusters = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _grain = grain;
            _clusters = midfieldClusters != null ? new List<Vector2>(midfieldClusters) : (IReadOnlyList<Vector2>)Array.Empty<Vector2>();
            _palette = Pick(room.TemplateId);
            _oldSky = RenderSettings.skybox;
            _root = new GameObject("Impasto Scenery");
            _root.transform.SetParent(room.PropRoot, false);
            var bounds = room.Bounds;
            _root.transform.position = bounds.center - Vector3.up * bounds.extents.y;

            var scenery = room.Root.Find(RoomBuilder.SceneryName);
            if (scenery != null && scenery.gameObject.activeSelf)
            {
                _pastoral = scenery;
                _pastoral.gameObject.SetActive(false);
            }

            try
            {
                // 画布纹理:纸纹噪声 PaperShow/PaperGrain 拉高作画布经纬;WashScale 以米为单位,放大后的房间纹理密度不变。
                var ground = Paint("Ground", _palette.Ground, _palette.GroundWash, null, 0f, _palette.GroundPatch, _palette.GroundPatchCoverage, 0.34f, 7f);
                var wall = Paint("Wall", _palette.Wall, _palette.WallWash, _palette.WallTop, 0.32f, null, 0f, 0.3f, 5f);
                var cover = Paint("Cover", _palette.Cover, _palette.CoverWash, null, 0f, null, 0f, 0.28f, 4f);
                var platform = Paint("Platform", _palette.Platform, _palette.PlatformWash, _palette.PlatformTop, 0.36f, null, 0f, 0.28f, 5f);
                var ramp = Paint("Ramp", _palette.Ramp, _palette.RampWash, null, 0f, null, 0f, 0.26f, 5f);

                Replace(room, RoomBuilder.GroundName, ground);
                Replace(room, RoomBuilder.PerimeterName, wall);
                Replace(room, RoomBuilder.WallsName, wall);
                Replace(room, RoomBuilder.CoverName, cover);
                Replace(room, RoomBuilder.PlatformsName, platform);
                Replace(room, RoomBuilder.RampsName, ramp);

                BuildDecorations(bounds.size.x, bounds.size.z, room.ScaleFactor);
                BuildSky();
                BuildLight();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // ---- 材质 ----

        private Material Paint(string name, Color pigment, Color wash, Color? top, float topBlend,
            Color? patch, float patchCoverage, float grain, float washScale)
        {
            var recipe = new WatercolorRecipe
            {
                BaseColor = pigment,
                WashColor = wash,
                ColorVariation = 0.95f,
                WashScale = washScale,
                WashStrength = 0.26f,
                ShadowTint = ShadowTint,
                PaperColor = CanvasCream,
                PaperShow = 0.3f,
                PaperGrain = grain,
                DistanceWash = 0f,
                EdgeDarken = 0.26f,
                BloomStrength = 0.28f,
                RimDarken = 0.14f,
            };
            if (top.HasValue)
            {
                recipe.TopColor = top.Value;
                recipe.TopBlend = topBlend;
            }

            if (patch.HasValue)
            {
                recipe.PatchColor = patch.Value;
                recipe.PatchCoverage = patchCoverage;
            }

            var material = recipe.CreateMaterial(_grain);
            material.name = "Impasto " + name;
            _owned.Add(material);
            return material;
        }

        private Material Accent(Color color)
        {
            if (_accents.TryGetValue(color, out var cached)) return cached;
            var material = Paint("Accent " + ColorUtility.ToHtmlStringRGB(color), color,
                Color.Lerp(color, Rgb(96, 84, 86), 0.22f), null, 0f, null, 0f, 0.18f, 4f);
            material.SetFloat("_ColorVariation", 0.5f);
            material.SetFloat("_WashStrength", 0.12f);
            material.SetFloat("_PaperShow", 0.2f);
            _accents.Add(color, material);
            return material;
        }

        private void Replace(Room room, string group, Material material)
        {
            var node = room.Root.Find(group);
            if (node == null) return;
            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer == null) continue;
                if (!_originals.ContainsKey(renderer)) _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = material;
            }
        }

        // ---- 按面积 / 周长生成的装饰 ----

        private static uint SeedOf(string text)
        {
            unchecked
            {
                uint hash = 2166136261u;
                if (text != null)
                {
                    foreach (var ch in text)
                    {
                        hash ^= ch;
                        hash *= 16777619u;
                    }
                }

                return hash == 0u ? 0x9E3779B9u : hash;
            }
        }

        private uint _state;
        private float NextFloat()
        {
            var x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return (x & 0xFFFFFFu) / 16777216f;
        }

        private void BuildDecorations(float width, float depth, float scale)
        {
            _state = SeedOf(_palette == Wheat ? "wheat" : _palette == Harbor ? "harbor" : "garden");
            var halfX = width * 0.5f;
            var halfZ = depth * 0.5f;
            var perimeter = 2f * (width + depth);
            var area = width * depth;
            var safeScale = scale > 0f ? scale : 1f;
            DecorationScale = safeScale;
            ClusterDecorationCount = 0;

            var clusters = _clusters ?? Array.Empty<Vector2>();
            var baseWidth = width / safeScale;
            var baseDepth = depth / safeScale;
            var basePerimeter = 2f * (baseWidth + baseDepth);
            var clusterRing = 3.0f * Mathf.Min(safeScale, 2f);

            var ridges = new Batch();
            var dabs = new Batch();
            var bands = new Batch();

            // 1) 刮刀棱脊:基础数量 = 周长 / 5 米(至少 8 条),按核心层 RoomScaleDensity.PerimeterCount 换算,不设上限;
            //    一半沿四面墙内侧铺(墙脚向内的距离按放大比例算),其中一部分复用核心层中场掩体簇中心摆在簇外沿,
            //    其余撒到场地内场。
            var baseRidgeCount = Mathf.Max(8, Mathf.RoundToInt(basePerimeter / 5f));
            RidgeCount = Mathf.Max(8, RoomScaleDensity.PerimeterCount(baseRidgeCount, safeScale));
            var wallRidges = Mathf.RoundToInt(RidgeCount * 0.5f);
            var clusterRidges = Mathf.Min(RidgeCount - wallRidges, clusters.Count * 2);
            for (var i = 0; i < RidgeCount; i++)
            {
                float x, z;
                bool alongX;
                if (i >= wallRidges && i < wallRidges + clusterRidges)
                {
                    var cluster = clusters[(i - wallRidges) % clusters.Count];
                    var angle = (i - wallRidges) * 2.399963f + 0.7f;
                    var margin = 0.6f * safeScale;
                    x = Mathf.Clamp(cluster.x + Mathf.Cos(angle) * clusterRing, -halfX + margin, halfX - margin);
                    z = Mathf.Clamp(cluster.y + Mathf.Sin(angle) * clusterRing, -halfZ + margin, halfZ - margin);
                    alongX = (i & 1) == 0;
                    ClusterDecorationCount++;
                }
                else if (i < wallRidges)
                {
                    var side = NextFloat() * perimeter;
                    var inset = (0.7f + NextFloat() * 1.8f) * safeScale;
                    if (side < width)
                    {   // 北墙
                        alongX = true;
                        x = (NextFloat() * 2f - 1f) * Mathf.Max(halfX - inset, 0f);
                        z = halfZ - inset;
                    }
                    else if (side < width + depth)
                    {   // 东墙
                        alongX = false;
                        z = (NextFloat() * 2f - 1f) * Mathf.Max(halfZ - inset, 0f);
                        x = halfX - inset;
                    }
                    else if (side < 2f * width + depth)
                    {   // 南墙
                        alongX = true;
                        x = (NextFloat() * 2f - 1f) * Mathf.Max(halfX - inset, 0f);
                        z = -halfZ + inset;
                    }
                    else
                    {   // 西墙
                        alongX = false;
                        z = (NextFloat() * 2f - 1f) * Mathf.Max(halfZ - inset, 0f);
                        x = -halfX + inset;
                    }
                }
                else
                {
                    // 内场棱脊:离墙至少 20% 半宽 + 一倍比例,铺在前场到中场。
                    var marginX = Mathf.Max(halfX * 0.2f + safeScale, 1f);
                    var marginZ = Mathf.Max(halfZ * 0.2f + safeScale, 1f);
                    x = (NextFloat() * 2f - 1f) * Mathf.Max(halfX - marginX, 0.5f);
                    z = (NextFloat() * 2f - 1f) * Mathf.Max(halfZ - marginZ, 0.5f);
                    alongX = NextFloat() < 0.5f;
                }

                var length = (1.6f + NextFloat() * 2.0f) * safeScale;
                var thick = (0.28f + NextFloat() * 0.27f) * safeScale;
                var height = (0.12f + NextFloat() * 0.12f) * Mathf.Sqrt(safeScale);
                var yaw = (alongX ? 0f : 90f) + (NextFloat() - 0.5f) * 36f;
                var color = _palette.Strokes[(int)(NextFloat() * _palette.Strokes.Length) % _palette.Strokes.Length];
                ridges.Box(Accent(color), new Vector3(x, height * 0.5f, z), new Vector3(length, height, thick), yaw);
            }

            // 2) 地面颜料色块:按核心层 RoomScaleDensity.FromArea 的面积密度(每 70 平方米 1 块,至少 12 块),不设上限;
            //    至多一半复用中场掩体簇中心摆在簇外沿,其余按种子撒满场地;尺寸按比例放大。
            DabCount = Mathf.Max(12, RoomScaleDensity.FromArea(1f / 70f, new Vector2(width, depth)));
            var clusterDabs = clusters.Count > 0 ? Mathf.Min(DabCount / 2, clusters.Count * 4) : 0;
            for (var i = 0; i < DabCount; i++)
            {
                float x, z;
                if (i < clusterDabs)
                {
                    var cluster = clusters[(i / 4) % clusters.Count];
                    var slot = i % 4;
                    var angle = slot * Mathf.PI * 0.5f + (i / 4) * 0.61f;
                    var radius = clusterRing * (1.15f + 0.35f * ((i + slot) % 3));
                    var margin = 1.2f * safeScale;
                    x = Mathf.Clamp(cluster.x + Mathf.Cos(angle) * radius, -halfX + margin, halfX - margin);
                    z = Mathf.Clamp(cluster.y + Mathf.Sin(angle) * radius, -halfZ + margin, halfZ - margin);
                    ClusterDecorationCount++;
                }
                else
                {
                    var inset = 1.2f * safeScale;
                    x = (NextFloat() * 2f - 1f) * Mathf.Max(halfX - inset, 0.5f);
                    z = (NextFloat() * 2f - 1f) * Mathf.Max(halfZ - inset, 0.5f);
                }

                var sizeX = (0.9f + NextFloat() * 1.7f) * safeScale;
                var sizeZ = (0.5f + NextFloat() * 0.9f) * safeScale;
                var yaw = NextFloat() * 360f;
                var y = 0.03f + (i % 7) * 0.002f;
                dabs.Flat(Accent(_palette.Dabs[i % _palette.Dabs.Length]), new Vector3(x, y, z), sizeX, sizeZ, yaw);
            }

            // 3) 墙面笔触带:每面墙按基础墙长每 4 米一条,按 RoomScaleDensity.PerimeterCount 换算,不设上限;
            //    带宽随比例放大,带高最多放大到 2 倍。
            var bandIndex = 0;
            void WallBands(float scaledLength, float baseLength, Vector3 origin, Vector3 along, Vector3 inward)
            {
                var baseCount = Mathf.Max(1, Mathf.RoundToInt(baseLength / 4f));
                var count = Mathf.Max(1, RoomScaleDensity.PerimeterCount(baseCount, safeScale));
                for (var i = 0; i < count; i++)
                {
                    var slot = scaledLength / count;
                    var t = (i + 0.5f) * slot + (NextFloat() - 0.5f) * slot * 0.45f;
                    var w = (2.0f + NextFloat() * 1.6f) * safeScale;
                    var h = (0.5f + NextFloat() * 0.5f) * Mathf.Min(safeScale, 2f);
                    var y = 1.5f + NextFloat() * 1.9f;
                    var color = _palette.Strokes[bandIndex % _palette.Strokes.Length];
                    var center = origin + along * t + inward * 0.06f + Vector3.up * y;
                    bands.Facing(Accent(color), center, w, h, inward);
                    bandIndex++;
                }
            }

            WallBands(width, baseWidth, new Vector3(-halfX, 0f, halfZ), Vector3.right, Vector3.back);
            WallBands(width, baseWidth, new Vector3(-halfX, 0f, -halfZ), Vector3.right, Vector3.forward);
            WallBands(depth, baseDepth, new Vector3(halfX, 0f, -halfZ), Vector3.forward, Vector3.left);
            WallBands(depth, baseDepth, new Vector3(-halfX, 0f, -halfZ), Vector3.forward, Vector3.right);
            BandCount = bandIndex;

            ridges.Flush(_root.transform, _owned, "Impasto Ridge", shadows: true);
            dabs.Flush(_root.transform, _owned, "Impasto Dab", shadows: false);
            bands.Flush(_root.transform, _owned, "Impasto Stroke", shadows: false);
        }

        private void BuildSky()
        {
            _sky = new Material(ShardsShaders.WatercolorSky) { name = "Impasto Sky" };
            _owned.Add(_sky);
            _sky.SetTexture("_PaperNoise", _grain);
            _sky.SetColor("_ZenithColor", _palette.SkyZenith);
            _sky.SetColor("_HorizonColor", _palette.SkyHorizon);
            _sky.SetColor("_GroundColor", _palette.SkyGround);
            _sky.SetColor("_CloudColor", _palette.Cloud);
            _sky.SetColor("_CloudShadeColor", _palette.CloudShade);
            _sky.SetFloat("_CloudCoverage", 0.34f);
            RenderSettings.skybox = _sky;
        }

        private void BuildLight()
        {
            var go = new GameObject("Impasto Light");
            go.transform.SetParent(_root.transform, false);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.95f, 0.84f);
            light.intensity = 0.6f;
            light.shadows = LightShadows.Soft;
            go.transform.rotation = Quaternion.Euler(50f, -32f, 0f);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_sky != null && RenderSettings.skybox == _sky) RenderSettings.skybox = _oldSky;
            foreach (var pair in _originals)
            {
                if (pair.Key != null) pair.Key.sharedMaterial = pair.Value;
            }

            _originals.Clear();
            if (_pastoral != null)
            {
                _pastoral.gameObject.SetActive(true);
                _pastoral = null;
            }

            if (_root != null)
            {
                _root.SetActive(false);
                RoomObjects.Destroy(_root);
                _root = null;
            }

            foreach (var asset in _owned)
            {
                if (asset != null) RoomObjects.Destroy(asset);
            }

            _owned.Clear();
            _accents.Clear();
        }

        /// <summary>把同一材质的装饰合进一个网格(顶点在房间局部空间,不带碰撞体)。</summary>
        private sealed class Batch
        {
            private readonly Dictionary<Material, List<Vector3>> _vertices = new Dictionary<Material, List<Vector3>>();
            private readonly Dictionary<Material, List<int>> _indices = new Dictionary<Material, List<int>>();

            private void Face(Material material, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
            {
                if (!_vertices.TryGetValue(material, out var vertices))
                {
                    vertices = new List<Vector3>();
                    _vertices.Add(material, vertices);
                    _indices.Add(material, new List<int>());
                }

                var indices = _indices[material];
                var i = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                indices.Add(i);
                indices.Add(i + 1);
                indices.Add(i + 2);
                if (!d.HasValue) return;
                vertices.Add(d.Value);
                indices.Add(i);
                indices.Add(i + 2);
                indices.Add(i + 3);
            }

            /// <summary>轴对齐 + 水平转角的盒体(只发可见的顶面与四个侧面)。</summary>
            public void Box(Material material, Vector3 center, Vector3 size, float yaw)
            {
                var rotation = Quaternion.Euler(0f, yaw, 0f);
                var x = rotation * Vector3.right * (size.x * 0.5f);
                var y = rotation * Vector3.up * (size.y * 0.5f);
                var z = rotation * Vector3.forward * (size.z * 0.5f);
                void Side(Vector3 p, Vector3 u, Vector3 v) => Face(material, p - u - v, p + u - v, p + u + v, p - u + v);
                Side(center + x, y, z);
                Side(center - x, z, y);
                Side(center + y, z, x);
                Side(center + z, x, y);
                Side(center - z, y, x);
            }

            /// <summary>贴地的扁平颜料块(法线朝上,双三角)。</summary>
            public void Flat(Material material, Vector3 center, float sizeX, float sizeZ, float yaw)
            {
                var rotation = Quaternion.Euler(0f, yaw, 0f);
                var x = rotation * Vector3.right * (sizeX * 0.5f);
                var z = rotation * Vector3.forward * (sizeZ * 0.5f);
                Face(material, center - x + z, center + x + z, center + x - z, center - x - z);
            }

            /// <summary>竖直的笔触带:法线指向 <paramref name="normal"/>(房间内侧)。</summary>
            public void Facing(Material material, Vector3 center, float width, float height, Vector3 normal)
            {
                var n = normal.normalized;
                var tangent = Vector3.Cross(Vector3.up, n).normalized;
                var bottom = center - Vector3.up * (height * 0.5f);
                var a = bottom - tangent * (width * 0.5f);
                var b = bottom + tangent * (width * 0.5f);
                Face(material, a, b, b + Vector3.up * height, a + Vector3.up * height);
            }

            public void Flush(Transform root, List<Object> owned, string name, bool shadows)
            {
                var index = 0;
                foreach (var pair in _vertices)
                {
                    if (pair.Value.Count == 0) continue;
                    var mesh = new Mesh { name = name + " " + index };
                    owned.Add(mesh);
                    mesh.SetVertices(pair.Value);
                    mesh.SetTriangles(_indices[pair.Key].ToArray(), 0);
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    var go = new GameObject(name + " " + index);
                    go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = pair.Key;
                    renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    renderer.receiveShadows = shadows;
                    index++;
                }

                _vertices.Clear();
                _indices.Clear();
            }
        }
    }
}
