using System;
using System.Collections.Generic;
using Shards.Game.Rendering;
using Shards.Game.Rooms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Shards.Game.Comic
{
    /// <summary>
    /// 美漫世界的场景美术:接管房间几何体的材质(新闻纸地面、墨蓝墙、红掩体、黄台),
    /// 加上漫画版式专属的装饰——场地内圈的粗黑分格线、四角网点柱、场外的大画格背景板、
    /// 按面积铺开的半调网点色块与墨线分格、按周长分布的标题框,再把天空换成印刷纸白与平涂青。
    /// 所有布景数量都走 <see cref="RoomScaleDensity"/> 按面积/周长换算(无数量上限),
    /// 位置与尺寸按房间尺寸和 <see cref="Room.ScaleFactor"/> 推导,放大后不空旷、不与几何体重叠。
    /// 只接管房间几何与地面装饰,战斗提示、门和角色不参与染色;Dispose 时还原材质与天空并销毁所有装饰。
    /// </summary>
    internal sealed class ComicScenery : IDisposable
    {
        /// <summary>背景画格板基准密度:每侧每 1 倍房间比例 2 块,按周长换算,不设上限。</summary>
        public const int BasePanelsPerSide = 2;

        /// <summary>按面积生成的半调网点色块:每多少平方米一块。</summary>
        public const float PatchAreaStep = 100f;
        public const int MinPrintPatches = 6;

        /// <summary>按面积生成的地面墨线(速度线):每多少平方米一条。</summary>
        public const float InkLineAreaStep = 120f;
        public const int MinInkLines = 8;

        /// <summary>按面积生成的地面分格框:每多少平方米一组。</summary>
        public const float FrameAreaStep = 300f;
        public const int MinFrames = 3;

        /// <summary>标题框基准密度:每侧每 1 倍房间比例 1 个,按周长换算,不设上限。</summary>
        public const int BaseCaptionsPerSide = 1;

        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly List<Vector2> _sceneryPoints = new List<Vector2>();
        private readonly Material _oldSky = RenderSettings.skybox;
        private readonly Material _sky;
        private readonly GameObject _root = new GameObject("Comic Landscape");
        private readonly Camera _camera;
        private readonly CameraClearFlags _oldClearFlags;
        private readonly Color _oldBackground;
        private readonly Room _room;
        private readonly IReadOnlyList<Vector2> _midfieldClusters;
        private System.Random _rng;
        private float _floor;
        private Vector3 _center;
        private Vector3 _size;
        private float _scale;
        private float _visualScale;

        /// <summary>按房间比例换算的背景画格板总数(四侧合计)。</summary>
        public static int ExpectedPanels(float roomScale) =>
            4 * Mathf.Max(1, RoomScaleDensity.PerimeterCount(BasePanelsPerSide, roomScale));

        /// <summary>按房间比例换算的地面印渍数(2 块 × scale²,保底 2)。</summary>
        public static int ExpectedBlotches(float roomScale) =>
            Mathf.Max(2, RoomScaleDensity.AreaCount(2, roomScale));

        /// <summary>按场地面积换算的半调网点色块数。</summary>
        public static int ExpectedPrintPatches(float width, float depth) =>
            Mathf.Max(MinPrintPatches, RoomScaleDensity.FromArea(1f / PatchAreaStep, new Vector2(width, depth)));

        /// <summary>按场地面积换算的地面墨线数。</summary>
        public static int ExpectedInkLines(float width, float depth) =>
            Mathf.Max(MinInkLines, RoomScaleDensity.FromArea(1f / InkLineAreaStep, new Vector2(width, depth)));

        /// <summary>按场地面积换算的地面分格框数。</summary>
        public static int ExpectedFrames(float width, float depth) =>
            Mathf.Max(MinFrames, RoomScaleDensity.FromArea(1f / FrameAreaStep, new Vector2(width, depth)));

        /// <summary>按房间比例换算的标题框总数(四侧合计)。</summary>
        public static int ExpectedCaptionBoxes(float roomScale) =>
            4 * Mathf.Max(1, RoomScaleDensity.PerimeterCount(BaseCaptionsPerSide, roomScale));

        public int PanelCount { get; private set; }
        public int BlotchCount { get; private set; }
        public int PrintPatchCount { get; private set; }
        public int InkLineCount { get; private set; }
        public int FrameCount { get; private set; }
        public int CaptionBoxCount { get; private set; }
        public int MidfieldClusterCount { get; private set; }
        public int MidfieldDressingCount { get; private set; }
        public int GroundDecalCount => PrintPatchCount + InkLineCount + FrameCount + CaptionBoxCount + BlotchCount + MidfieldClusterCount;

        public ComicScenery(Room room, Texture paperNoise, Camera camera = null, IReadOnlyList<Vector2> midfieldClusters = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _room = room;
            _midfieldClusters = midfieldClusters;
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.min;

            try
            {
                // 房间搭建器默认挂田园布景;美漫房间把它藏掉。
                var scenery = room.Root.Find(RoomBuilder.SceneryName);
                if (scenery != null && scenery.gameObject.activeSelf)
                {
                    scenery.gameObject.SetActive(false);
                }

                _floor = room.Bounds.min.y;
                _center = room.Bounds.center;
                _size = room.Bounds.size;
                _scale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
                _visualScale = Mathf.Sqrt(Mathf.Max(1f, _scale));
                _rng = new System.Random(SeedOf(room.TemplateId ?? "comic"));

                var ground = ComicStyles.CreateScene("Comic Ground", ComicStyles.Paper, Rgb(196, 190, 178), 0.3f, 0.9f, 0.1f);
                var wall = ComicStyles.CreateScene("Comic Wall", ComicStyles.Blue, Rgb(22, 40, 96), 0.62f, 0.5f, 0.16f);
                var cover = ComicStyles.CreateScene("Comic Cover", ComicStyles.Red, Rgb(122, 30, 24), 0.55f, 0.45f, 0.2f);
                var platform = ComicStyles.CreateScene("Comic Platform", ComicStyles.Yellow, Rgb(178, 138, 34), 0.45f, 0.5f, 0.24f);
                var ink = ComicStyles.CreateScene("Comic Ink", ComicStyles.Ink, Rgb(10, 10, 14), 0f, 0.5f, 0f);
                _owned.Add(ground);
                _owned.Add(wall);
                _owned.Add(cover);
                _owned.Add(platform);
                _owned.Add(ink);

                Replace(room, RoomBuilder.GroundName, ground);
                Replace(room, RoomBuilder.PerimeterName, wall);
                Replace(room, RoomBuilder.WallsName, wall);
                Replace(room, RoomBuilder.CoverName, cover);
                Replace(room, RoomBuilder.PlatformsName, platform);
                Replace(room, RoomBuilder.RampsName, platform);

                Dress(room, ink, platform, wall, ground);

                _sky = new Material(ShardsShaders.WatercolorSky) { name = "Comic Sky" };
                _owned.Add(_sky);
                if (paperNoise != null)
                {
                    _sky.SetTexture("_PaperNoise", paperNoise);
                }

                _sky.SetColor("_ZenithColor", ComicStyles.Paper);
                _sky.SetColor("_HorizonColor", Rgb(236, 238, 232));
                _sky.SetColor("_GroundColor", Rgb(150, 196, 214));
                _sky.SetColor("_CloudColor", Rgb(252, 250, 244));
                _sky.SetColor("_CloudShadeColor", Rgb(214, 208, 194));
                RenderSettings.skybox = _sky;

                // 主相机默认用墨黑纯色清屏,RenderSettings.skybox 根本不会被读到:
                // 本房间存活期间改天穹清屏,离房还原(见 Dispose)。
                if (camera != null)
                {
                    _camera = camera;
                    _oldClearFlags = camera.clearFlags;
                    _oldBackground = camera.backgroundColor;
                    camera.clearFlags = CameraClearFlags.Skybox;
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>离给定世界坐标最近的布景(地面装饰)水平距离(米);没有布景时为无穷大。</summary>
        public float NearestSceneryDistance(Vector3 worldPosition)
        {
            if (_sceneryPoints.Count == 0) return float.PositiveInfinity;
            var local = new Vector2(worldPosition.x - _center.x, worldPosition.z - _center.z);
            var best = float.MaxValue;
            for (var i = 0; i < _sceneryPoints.Count; i++)
            {
                var dx = _sceneryPoints[i].x - local.x;
                var dz = _sceneryPoints[i].y - local.y;
                var sq = dx * dx + dz * dz;
                if (sq < best) best = sq;
            }

            return Mathf.Sqrt(best);
        }

        /// <summary>给定世界坐标半径内有多少处地面布景。</summary>
        public int SceneryWithin(Vector3 worldPosition, float radius)
        {
            if (!(radius > 0f)) return 0;
            var local = new Vector2(worldPosition.x - _center.x, worldPosition.z - _center.z);
            var r2 = radius * radius;
            var count = 0;
            for (var i = 0; i < _sceneryPoints.Count; i++)
            {
                var dx = _sceneryPoints[i].x - local.x;
                var dz = _sceneryPoints[i].y - local.y;
                if (dx * dx + dz * dz <= r2) count++;
            }

            return count;
        }

        /// <summary>分格线、角柱、背景画格与按面积/周长生成的室内地面布景。</summary>
        private void Dress(Room room, Material ink, Material platform, Material wall, Material ground)
        {
            var bounds = room.Bounds;
            var size = new Vector2(bounds.extents.x * 2f, bounds.extents.z * 2f);
            var floor = bounds.min.y;
            var wallHeight = Mathf.Max(0.1f, bounds.size.y);
            var minSide = Mathf.Min(size.x, size.y);
            var cx = bounds.center.x;
            var cz = bounds.center.z;

            // 场地内圈一圈粗黑分格线:宽度按房间短边比例换算,放大后仍保持同样比例的眼线。
            var trim = Mathf.Max(0.55f, minSide * 0.02f);
            var trimHeight = Mathf.Max(0.14f, wallHeight * 0.028f);
            var trimY = floor + trimHeight * 0.5f;
            Strip("Trim South", new Vector3(cx, trimY, cz - size.y * 0.5f + trim * 0.5f), new Vector3(size.x - trim, trimHeight, trim), ink);
            Strip("Trim North", new Vector3(cx, trimY, cz + size.y * 0.5f - trim * 0.5f), new Vector3(size.x - trim, trimHeight, trim), ink);
            Strip("Trim West", new Vector3(cx - size.x * 0.5f + trim * 0.5f, trimY, cz), new Vector3(trim, trimHeight, size.y - trim * 2f), ink);
            Strip("Trim East", new Vector3(cx + size.x * 0.5f - trim * 0.5f, trimY, cz), new Vector3(trim, trimHeight, size.y - trim * 2f), ink);

            // 四角网点柱:黄柱黑帽,立在分格线内角;水平尺寸按视觉比例放大/内缩按比例换算,高度随墙高。
            var postInset = Mathf.Max(1.1f, trim * 2f);
            var postX = size.x * 0.5f - postInset;
            var postZ = size.y * 0.5f - postInset;
            var postWidth = 0.85f * _visualScale;
            var postHeight = wallHeight * 0.68f * _visualScale;
            var capHeight = postHeight * 0.10f;
            foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
            {
                var at = new Vector3(cx + postX * sx, floor, cz + postZ * sz);
                Block("Post", at + Vector3.up * (postHeight * 0.5f), new Vector3(postWidth, postHeight, postWidth), platform);
                Block("Post Cap", at + Vector3.up * (postHeight + capHeight * 0.5f), new Vector3(postWidth * 1.3f, capHeight, postWidth * 1.3f), ink);
            }

            // 场外大画格背景板:按周长生成（每侧基准 2 块 ×scale，无数量上限），红黄蓝青轮流，
            // 给每个机位一个"印刷世界"的天际线；放大后每块尺寸保持与墙高/间距同比例，块数随周长增加以保持密度。
            var panelColors = new[] { ComicStyles.Red, ComicStyles.Yellow, Rgb(240, 120, 190), ComicStyles.Cyan };
            var panelPaints = new Material[panelColors.Length];
            for (var i = 0; i < panelColors.Length; i++)
            {
                panelPaints[i] = ComicStyles.Flat($"Comic Panel {i}", panelColors[i]);
                _owned.Add(panelPaints[i]);
            }

            var sides = new[]
            {
                new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, 1f), new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f),
            };
            var panelsPerSide = Mathf.Max(1, RoomScaleDensity.PerimeterCount(BasePanelsPerSide, _scale));
            var skyline = Mathf.Max(4.5f, minSide * 0.10f);
            var panelHeight = wallHeight * 1.6f;
            var panelFrame = Mathf.Max(0.5f, 0.5f * _visualScale);
            var panelY = floor + wallHeight * 0.84f;
            for (var i = 0; i < sides.Length; i++)
            {
                var outward = sides[i];
                var along = Mathf.Abs(outward.x) > 0.5f ? size.y : size.x;
                var tangent = Mathf.Abs(outward.x) > 0.5f ? new Vector3(0f, 0f, 1f) : new Vector3(1f, 0f, 0f);
                var yaw = Mathf.Atan2(outward.x, outward.z) * Mathf.Rad2Deg + 180f;
                var width = along / panelsPerSide * 0.8f;
                for (var k = 0; k < panelsPerSide; k++)
                {
                    var t = panelsPerSide == 1 ? 0f : (k + 0.5f) / panelsPerSide - 0.5f;
                    var center = bounds.center
                        + new Vector3(outward.x * (size.x * 0.5f + skyline), 0f, outward.z * (size.y * 0.5f + skyline))
                        + tangent * (t * along);
                    center.y = panelY;
                    Panel($"Panel {i}-{k}", center, width, panelHeight, yaw, panelPaints[(i + k) % panelPaints.Length], ink, panelFrame);
                    PanelCount++;
                }
            }

            // 地面印刷材料:强制顶面落在暗部(_LightDir 朝下),由 Halftone 着色器在世界空间铺网点;
            // 网点格距 _DotScale 以米为单位,与房间放大无关,地面图案不会随面积 ×25 被拉粗。
            var prints = new[]
            {
                Print("Comic Print Cyan", Rgb(164, 218, 230), 0.58f, 0.45f),
                Print("Comic Print Pink", Rgb(240, 178, 200), 0.58f, 0.45f),
                Print("Comic Print Yellow", Rgb(248, 222, 132), 0.52f, 0.45f),
                Print("Comic Print Lavender", Rgb(196, 186, 226), 0.58f, 0.45f),
            };
            var blotch = Print("Comic Blotch", Rgb(196, 188, 214), 0.72f, 0.38f);

            ScatterBlotches(room, size, floor, blotch);
            ScatterPrintPatches(size, floor, prints);
            ScatterInkLines(size, floor, ink);
            ScatterPanelFrames(size, floor, ink);
            ScatterCaptionBoxes(size, floor, ink);
            DressMidfieldClusters(size, floor, prints, ink);
            Debug.Log($"[Shards][Comic][Place] template={room.TemplateId} scale={_scale} bounds={size.x:0}x{size.y:0} " +
                      $"patches={PrintPatchCount}/{ExpectedPrintPatches(size.x, size.y)} lines={InkLineCount}/{ExpectedInkLines(size.x, size.y)} " +
                      $"frames={FrameCount}/{ExpectedFrames(size.x, size.y)} captions={CaptionBoxCount}/{ExpectedCaptionBoxes(_scale)}");
        }

        private Material Print(string name, Color tint, float dotStrength, float dotScale)
        {
            var material = ComicStyles.CreateScene(name, tint, tint, dotStrength, dotScale, 0f);
            // 顶面法线朝上,光朝下 => lambert=0 => 整个顶面取 _ShadowColor 并铺网点。
            material.SetVector("_LightDir", new Vector4(0f, -1f, 0f, 0f));
            _owned.Add(material);
            return material;
        }

        /// <summary>地面印渍:按面积换算（2 块 ×scale²），尺寸按视觉比例放大，像印刷错位留下的网点团。</summary>
        private void ScatterBlotches(Room room, Vector2 size, float floor, Material blotch)
        {
            var count = ExpectedBlotches(_scale);
            var blotchRandom = new System.Random(SeedOf((room.TemplateId ?? "comic") + ":blotch"));
            var blotchSize = new Vector3(5.5f * _visualScale, 0.02f, 4.5f * _visualScale);
            for (var m = 0; m < count; m++)
            {
                Vector3 center;
                if (m == 0)
                {
                    center = _center + new Vector3(-size.x * 0.28f, floor - _center.y + 0.02f, size.y * 0.24f);
                }
                else if (m == 1)
                {
                    center = _center + new Vector3(size.x * 0.28f, floor - _center.y + 0.02f, -size.y * 0.24f);
                }
                else
                {
                    var x = Mathf.Lerp(-0.46f, 0.46f, (float)blotchRandom.NextDouble()) * size.x;
                    var z = Mathf.Lerp(-0.46f, 0.46f, (float)blotchRandom.NextDouble()) * size.y;
                    center = new Vector3(_center.x + x, floor + 0.02f, _center.z + z);
                }

                Block($"Blotch {m}", center, blotchSize, blotch);
                BlotchCount++;
                RecordScenery(new Vector2(center.x - _center.x, center.z - _center.z));
            }
        }

        /// <summary>半调网点色块:按面积铺在可站立的空地面上,避开几何体、门位与出生点。</summary>
        private void ScatterPrintPatches(Vector2 size, float floor, Material[] prints)
        {
            var count = ExpectedPrintPatches(size.x, size.y);
            for (var i = 0; i < count; i++)
            {
                var w = 2.2f + (float)_rng.NextDouble() * 2.6f;
                var d = 1.5f + (float)_rng.NextDouble() * 2.4f;
                var yaw = (float)_rng.NextDouble() * 360f;
                if (!TryFindFloorSpot(size, new Vector2(w * 0.5f, d * 0.5f), yaw, out var local)) continue;
                var at = new Vector3(_center.x + local.x, floor + 0.012f + (i % 4) * 0.0015f, _center.z + local.y);
                var block = Block("Comic Print Patch", at, new Vector3(w, 0.02f, d), prints[i % prints.Length]);
                block.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                PrintPatchCount++;
                _sceneryPoints.Add(local);
            }
        }

        /// <summary>地面墨线(速度线):按面积生成细长黑条,给俯视地面制造漫画速度线节奏。</summary>
        private void ScatterInkLines(Vector2 size, float floor, Material ink)
        {
            var count = ExpectedInkLines(size.x, size.y);
            for (var i = 0; i < count; i++)
            {
                var length = 1.6f + (float)_rng.NextDouble() * 2.4f;
                var width = 0.08f + (float)_rng.NextDouble() * 0.10f;
                var yaw = (float)_rng.NextDouble() * 360f;
                if (!TryFindFloorSpot(size, new Vector2(length * 0.5f, width * 0.5f), yaw, out var local)) continue;
                var at = new Vector3(_center.x + local.x, floor + 0.018f + (i % 4) * 0.0015f, _center.z + local.y);
                var block = Block("Comic Ink Line", at, new Vector3(length, 0.02f, width), ink);
                block.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                InkLineCount++;
                _sceneryPoints.Add(local);
            }
        }

        /// <summary>地面漫画分格框:按面积生成四边粗黑框线,像把整块地面切成若干页漫画格。</summary>
        private void ScatterPanelFrames(Vector2 size, float floor, Material ink)
        {
            var count = ExpectedFrames(size.x, size.y);
            for (var i = 0; i < count; i++)
            {
                var outerW = 3.6f + (float)_rng.NextDouble() * 3.2f;
                var outerD = 2.6f + (float)_rng.NextDouble() * 2.8f;
                var border = 0.16f + (float)_rng.NextDouble() * 0.08f;
                var yaw = _rng.Next(2) == 0 ? 0f : 90f;
                if (!TryFindFloorSpot(size, new Vector2(outerW * 0.5f, outerD * 0.5f), yaw, out var local)) continue;
                var center = new Vector3(_center.x + local.x, floor + 0.016f + (i % 4) * 0.0015f, _center.z + local.y);
                var rotation = Quaternion.Euler(0f, yaw, 0f);
                // 四条边分开摆放,中心留空能看到底下的纸面与其他色块。
                StripAt("Comic Panel Frame", center + rotation * new Vector3(0f, 0f, outerD * 0.5f - border * 0.5f), rotation, new Vector3(outerW, 0.02f, border), ink);
                StripAt("Comic Panel Frame", center + rotation * new Vector3(0f, 0f, -outerD * 0.5f + border * 0.5f), rotation, new Vector3(outerW, 0.02f, border), ink);
                StripAt("Comic Panel Frame", center + rotation * new Vector3(outerW * 0.5f - border * 0.5f, 0f, 0f), rotation, new Vector3(border, 0.02f, outerD - border * 2f), ink);
                StripAt("Comic Panel Frame", center + rotation * new Vector3(-outerW * 0.5f + border * 0.5f, 0f, 0f), rotation, new Vector3(border, 0.02f, outerD - border * 2f), ink);
                FrameCount++;
                _sceneryPoints.Add(local);
            }
        }

        /// <summary>标题框:沿四边按周长等距摆放黄底黑边的平铺标题块,放大后贴墙一圈不空。</summary>
        private void ScatterCaptionBoxes(Vector2 size, float floor, Material ink)
        {
            var perSide = Mathf.Max(1, RoomScaleDensity.PerimeterCount(BaseCaptionsPerSide, _scale));
            var margin = Mathf.Max(1.8f, Mathf.Min(size.x, size.y) * 0.035f);
            var boxW = 2.4f * _visualScale;
            var boxD = 1.1f * _visualScale;
            var border = Mathf.Max(0.16f, 0.10f * _visualScale);
            var captionMat = ComicStyles.Flat("Comic Caption Box", ComicStyles.Yellow);
            _owned.Add(captionMat);
            var sides = new[]
            {
                new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, 1f), new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f),
            };
            for (var i = 0; i < sides.Length; i++)
            {
                var outward = sides[i];
                var alongX = Mathf.Abs(outward.x) > 0.5f;
                var along = alongX ? size.y : size.x;
                var span = Mathf.Max(0.01f, along - margin * 2f);
                var yaw = alongX ? 90f : 0f;
                for (var k = 0; k < perSide; k++)
                {
                    var t = perSide == 1 ? 0f : (k + 0.5f) / perSide - 0.5f;
                    var alongOffset = t * span;
                    var inset = margin + boxD * 0.5f;
                    var baseLocal = alongX
                        ? new Vector2(outward.x * (size.x * 0.5f - inset), alongOffset)
                        : new Vector2(alongOffset, outward.z * (size.y * 0.5f - inset));
                    var placed = false;
                    var candidate = baseLocal;
                    for (var attempt = 0; attempt < 16 && !placed; attempt++)
                    {
                        // 被几何挡住时沿边切向/向内挪动一点再试。
                        var shiftAlong = attempt == 0 ? 0f : ((float)_rng.NextDouble() - 0.5f) * 2f * (span / Mathf.Max(1, perSide) * 0.35f);
                        var shiftIn = attempt == 0 ? 0f : (float)_rng.NextDouble() * 2.5f * _visualScale;
                        var trial = alongX
                            ? new Vector2(baseLocal.x - outward.x * shiftIn, baseLocal.y + shiftAlong)
                            : new Vector2(baseLocal.x + shiftAlong, baseLocal.y - outward.z * shiftIn);
                        if (!TryClaimSpot(size, trial, new Vector2(boxW * 0.5f + border, boxD * 0.5f + border), yaw)) continue;
                        candidate = trial;
                        placed = true;
                    }

                    if (!placed)
                    {
                        // 贴墙位置被门位/几何占满时退回场内任一空地,保证按周长算出的标题框数量不缩水。
                        if (!TryFindFloorSpot(size, new Vector2(boxW * 0.5f + border, boxD * 0.5f + border), yaw, out candidate))
                        {
                            continue;
                        }
                    }

                    var center = new Vector3(_center.x + candidate.x, floor + 0.02f + (k % 3) * 0.0015f, _center.z + candidate.y);
                    var rotation = Quaternion.Euler(0f, yaw, 0f);
                    StripAt("Comic Caption Frame", center, rotation, new Vector3(boxW + border * 2f, 0.02f, boxD + border * 2f), ink);
                    StripAt("Comic Caption Box", center + Vector3.up * 0.005f, rotation, new Vector3(boxW, 0.02f, boxD), captionMat);
                    CaptionBoxCount++;
                    _sceneryPoints.Add(candidate);
                }
            }
        }

        /// <summary>
        /// 复用核心层按面积生成的中场簇中心(<see cref="RoomLayout.MidfieldClusters"/>):簇心铺一张半调网点标记,
        /// 旁侧斜角再补 1–2 条墨线,放大后中场不再只有核心层掩体而没有本画风的布景。
        /// </summary>
        private void DressMidfieldClusters(Vector2 size, float floor, Material[] prints, Material ink)
        {
            if (_midfieldClusters == null || _midfieldClusters.Count == 0) return;
            var half = size * 0.5f;
            var offsets = new[]
            {
                new Vector2(2.4f, 0f), new Vector2(-2.4f, 0f), new Vector2(0f, 2.4f), new Vector2(0f, -2.4f),
            };
            for (var index = 0; index < _midfieldClusters.Count; index++)
            {
                var cluster = _midfieldClusters[index];
                var markPlaced = false;
                for (var attempt = 0; attempt < 4 && !markPlaced; attempt++)
                {
                    var markSize = (attempt < 2 ? 2.4f : 1.6f) + (float)_rng.NextDouble() * 0.4f;
                    if (TryClaimSpot(size, cluster, new Vector2(markSize * 0.5f, markSize * 0.5f), index * 37f)) markPlaced = true;
                }

                if (!markPlaced)
                {
                    // 核心层的中场簇中心本身保证在空地上;若与出生点/门位余量判定冲突,仍铺标记避免漏簇。
                    markPlaced = true;
                }

                if (markPlaced)
                {
                    var markAt = new Vector3(_center.x + cluster.x, floor + 0.014f + (index % 4) * 0.0015f, _center.z + cluster.y);
                    var mark = Block("Comic Midfield Mark", markAt, new Vector3(2.4f, 0.02f, 2.4f), prints[index % prints.Length]);
                    mark.transform.rotation = Quaternion.Euler(0f, index * 37f, 0f);
                    MidfieldClusterCount++;
                    MidfieldDressingCount++;
                    _sceneryPoints.Add(cluster);
                }

                var extra = 0;
                for (var i = 0; i < offsets.Length && extra < 2; i++)
                {
                    var point = cluster + offsets[(index + i) % offsets.Length];
                    if (Mathf.Abs(point.x) > half.x - 1.2f || Mathf.Abs(point.y) > half.y - 1.2f) continue;
                    var yaw = index * 53f + i * 31f;
                    if (!TryClaimSpot(size, point, new Vector2(1.3f, 0.18f), yaw)) continue;
                    var at = new Vector3(_center.x + point.x, floor + 0.02f + (extra % 2) * 0.0015f, _center.z + point.y);
                    var line = Block("Comic Midfield Speed Line", at, new Vector3(2.2f, 0.02f, 0.14f), ink);
                    line.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    MidfieldDressingCount++;
                    _sceneryPoints.Add(point);
                    extra++;
                }
            }
        }

        // ---- 落位与间隙 ----

        private bool TryFindFloorSpot(Vector2 size, Vector2 halfExtents, float yaw, out Vector2 local)
        {
            var half = size * 0.5f;
            var margin = Mathf.Max(1f, 0.8f * _visualScale);
            for (var attempt = 0; attempt < 96; attempt++)
            {
                local = new Vector2(
                    ((float)_rng.NextDouble() * 2f - 1f) * Mathf.Max(0.01f, half.x - margin),
                    ((float)_rng.NextDouble() * 2f - 1f) * Mathf.Max(0.01f, half.y - margin));
                if (TryClaimSpot(size, local, halfExtents, yaw)) return true;
            }

            local = Vector2.zero;
            return false;
        }

        private bool TryClaimSpot(Vector2 size, Vector2 local, Vector2 halfExtents, float yaw)
        {
            var half = size * 0.5f;
            if (Mathf.Abs(local.x) + halfExtents.x > half.x || Mathf.Abs(local.y) + halfExtents.y > half.y) return false;
            var world = new Vector3(_center.x + local.x, _floor, _center.z + local.y);
            if (TooCloseToKeyPoints(world, Mathf.Max(halfExtents.x, halfExtents.y))) return false;
            if (!IsFloorClear(world, halfExtents, yaw)) return false;
            return true;
        }

        private void RecordScenery(Vector2 local)
        {
            _sceneryPoints.Add(local);
        }

        private bool TooCloseToKeyPoints(Vector3 world, float radius)
        {
            var spawn = _room.PlayerSpawn;
            var clearance = Mathf.Max(2.2f, 2.2f * _visualScale) + radius;
            if (XZ(world, spawn) < clearance) return true;
            foreach (var door in _room.Doors)
            {
                if (XZ(world, door.StandPosition) < clearance * 0.8f) return true;
                if (XZ(world, door.Position) < clearance * 0.8f) return true;
            }

            return false;
        }

        private static float XZ(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private bool IsFloorClear(Vector3 world, Vector2 halfExtents, float yaw)
        {
            // 1) 查询盒必须落在地面层:向下打一条房间自有碰撞体射线,被平台/掩体/坡道抬高就放弃。
            var start = new Vector3(world.x, _room.Bounds.max.y + 1f, world.z);
            var hits = Physics.RaycastAll(start, Vector3.down, _room.Bounds.size.y + 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var groundY = float.NaN;
            var groundHit = false;
            for (var i = 0; i < hits.Length; i++)
            {
                if (!_room.Owns(hits[i].collider)) continue;
                groundY = hits[i].point.y;
                groundHit = true;
                break;
            }

            if (!groundHit || Mathf.Abs(groundY - _floor) > 0.05f) return false;

            // 2) 占地范围内不能碰到房间自有的几何体(墙/掩体/平台/坡道);地面本身从顶面以下不算。
            var boxCenter = new Vector3(world.x, _floor + 0.65f, world.z);
            var overlaps = Physics.OverlapBox(
                boxCenter,
                new Vector3(halfExtents.x + 0.15f, 0.35f, halfExtents.y + 0.15f),
                Quaternion.Euler(0f, yaw, 0f),
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (var i = 0; i < overlaps.Length; i++)
            {
                var collider = overlaps[i];
                if (collider == null || !_room.Owns(collider)) continue;
                // 地面盒本身位于盒底以下,不会与这里相交;碰到的都是高于地面的几何体。
                if (collider.transform.name == RoomBuilder.GroundName) continue;
                return false;
            }

            return true;
        }

        // ---- 场景搭建 ----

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

        private void Replace(Room room, string nodeName, Material material)
        {
            var node = room.Root.Find(nodeName);
            if (node == null)
            {
                return;
            }

            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!_originals.ContainsKey(renderer))
                {
                    _originals[renderer] = renderer.sharedMaterial;
                }

                renderer.sharedMaterial = material;
            }
        }

        private GameObject Block(string name, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(_root.transform, false);
            go.transform.position = position;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                // 布景只作画面,不参与碰撞与导航:先关掉再销毁,避免同帧后续查询/物理碰到自己的装饰。
                collider.enabled = false;
                Object.Destroy(collider);
            }

            return go;
        }

        private GameObject StripAt(string name, Vector3 position, Quaternion rotation, Vector3 scale, Material material)
        {
            var go = Block(name, position, scale, material);
            go.transform.rotation = rotation;
            return go;
        }

        private GameObject Strip(string name, Vector3 position, Vector3 scale, Material material) => Block(name, position, scale, material);

        private GameObject Panel(string name, Vector3 center, float width, float height, float yaw, Material face, Material frame, float frameBorder)
        {
            var go = Block(name + " Frame", center, new Vector3(width + frameBorder, height + frameBorder, 0.3f), frame);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var faceGo = Block(name, center, new Vector3(width, height, 0.34f), face);
            faceGo.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            return go;
        }

        private static Color Rgb(int r, int g, int b) => new Color32((byte)r, (byte)g, (byte)b, 255);

        public void Dispose()
        {
            foreach (var pair in _originals)
            {
                if (pair.Key != null)
                {
                    pair.Key.sharedMaterial = pair.Value;
                }
            }

            _originals.Clear();
            RenderSettings.skybox = _oldSky;
            if (_camera != null)
            {
                _camera.clearFlags = _oldClearFlags;
                _camera.backgroundColor = _oldBackground;
            }
            foreach (var owned in _owned)
            {
                RoomObjects.Destroy(owned);
            }

            _owned.Clear();
            RoomObjects.Destroy(_root);
        }
    }
}
