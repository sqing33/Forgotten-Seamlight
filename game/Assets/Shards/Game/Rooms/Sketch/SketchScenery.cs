using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 铅笔素描世界的场景美术:石墨线条、排线阴影与素描纸底,几乎没有饱和色,只靠明暗区分。
    /// 地面与墙面的排线由着色器按世界坐标(米)平铺,放大后笔触粗细与密度不变;每个盒体下方铺一片排线阴影片。
    /// 掩体簇(带碰撞)与地面涂鸦、纸团、铅笔头按场地面积与周长生成;掩体簇放完后重烘焙一次导航网格。
    /// 种子取自模板 id,同一张图每次搭出来一样。只接管房间几何与装饰,角色与战斗提示不参与染色。
    /// </summary>
    internal sealed class SketchScenery : IDisposable
    {
        public const string RootName = "Sketch Scenery";

        /// <summary>按面积生成的掩体簇:每多少平方米一处;经 <see cref="RoomScaleDensity"/> 换算,不设上限。</summary>
        public const float ClusterCellArea = 520f;

        /// <summary>周长方向掩体簇基准数:每 1 倍房间比例 4 处,经 RoomScaleDensity.PerimeterCount 换算(×5 时 20 处),不设上限。</summary>
        public const int BasePerimeterClusters = 4;

        /// <summary>按面积生成的地面涂鸦:每多少平方米一处;经 <see cref="RoomScaleDensity"/> 换算,不设上限。</summary>
        public const float DecalAreaStep = 130f;

        /// <summary>按面积生成的点缀物(纸团、铅笔头):每多少平方米一个;经 <see cref="RoomScaleDensity"/> 换算,不设上限。</summary>
        public const float DecorAreaStep = 210f;

        public const int MinAreaClusters = 4;
        public const int MinPerimeterClusters = 4;
        public const int MinScribbles = 8;
        public const int MinDecorations = 6;

        private static readonly Color Paper = new Color(0.945f, 0.925f, 0.875f, 1f);
        private static readonly Color GraphiteInk = new Color(0.13f, 0.13f, 0.145f, 1f);
        private static readonly Color TraceInk = new Color(0.16f, 0.16f, 0.175f, 0.5f);
        private static readonly Color TraceShadow = new Color(0.15f, 0.15f, 0.165f, 0.42f);

        private readonly Room _room;
        private readonly RoomLayout _layout;
        private readonly Texture _grain;
        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly Transform _root;
        private readonly System.Random _rng;
        private Material _ground;
        private Material _wall;
        private Material _cover;
        private Material _platform;
        private Material _paperDecor;
        private Material _traceLine;
        private Material _traceHatch;
        private Material _traceScribbleA;
        private Material _traceScribbleB;
        private Material _traceShadow;
        private Material _traceRing;
        private bool _disposed;

        public SketchScenery(Room room, RoomLayout layout, Texture grain)
        {
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _layout = layout;
            _grain = grain;
            _rng = new System.Random(SeedOf(room.TemplateId ?? "sketch"));
            _root = new GameObject(RootName).transform;
            _root.SetParent(room.PropRoot, false);
            var floor = room.Bounds.center - Vector3.up * room.Bounds.extents.y;
            _root.position = new Vector3(room.Bounds.center.x, floor.y, room.Bounds.center.z);
            try
            {
                Build();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>按面积该生成多少处掩体簇:走 RoomScaleDensity.FromArea,只有下限、不截断。</summary>
        public static int ExpectedAreaClusters(float arenaWidth, float arenaDepth) =>
            Mathf.Max(MinAreaClusters, RoomScaleDensity.FromArea(1f / ClusterCellArea, new Vector2(arenaWidth, arenaDepth)));

        /// <summary>按周长该生成多少处掩体簇:走 RoomScaleDensity.PerimeterCount,只有下限、不截断。</summary>
        public static int ExpectedPerimeterClusters(float roomScale) =>
            Mathf.Max(MinPerimeterClusters, RoomScaleDensity.PerimeterCount(BasePerimeterClusters, roomScale));

        /// <summary>按面积该生成多少处随机地面涂鸦(不含模板点缀与中场簇记号):走 RoomScaleDensity.FromArea,不截断。</summary>
        public static int ExpectedScribbles(float arenaWidth, float arenaDepth) =>
            Mathf.Max(MinScribbles, RoomScaleDensity.FromArea(1f / DecalAreaStep, new Vector2(arenaWidth, arenaDepth)));

        /// <summary>按面积该生成多少个点缀物(纸团、铅笔头):走 RoomScaleDensity.FromArea,只有下限、不截断。</summary>
        public static int ExpectedDecorations(float arenaWidth, float arenaDepth) =>
            Mathf.Max(MinDecorations, RoomScaleDensity.FromArea(1f / DecorAreaStep, new Vector2(arenaWidth, arenaDepth)));

        public int CoverClusterCount { get; private set; }

        /// <summary>复用的核心层中场簇数量(layout.MidfieldClusters),这些簇中心都已铺上素描点缀。</summary>
        public int MidfieldClusterCount { get; private set; }

        /// <summary>围绕核心层中场簇摆放的装饰物数量(纸团、铅笔头)。</summary>
        public int MidfieldDressingCount { get; private set; }

        /// <summary>随机散的涂鸦数量(不含教室门口垫、看台分道线这类模板固定点缀与中场簇记号)。</summary>
        public int ScribbleCount { get; private set; }

        public int GroundDecalCount { get; private set; }

        public int DecorationCount { get; private set; }

        public int HatchedBoxCount { get; private set; }

        private readonly List<Vector2> _clusterPoints = new List<Vector2>();
        private readonly List<Vector2> _sceneryPoints = new List<Vector2>();

        /// <summary>离给定世界坐标最近的掩体簇水平距离(米);没有掩体簇时为无穷大。</summary>
        public float NearestCoverDistance(Vector3 worldPosition) => Nearest(_clusterPoints, worldPosition);

        public int CoverClustersWithin(Vector3 worldPosition, float radius) => Within(_clusterPoints, worldPosition, radius);

        /// <summary>离给定世界坐标最近的布景(掩体簇、涂鸦、点缀物)水平距离(米)。</summary>
        public float NearestSceneryDistance(Vector3 worldPosition) => Nearest(_sceneryPoints, worldPosition);

        public int SceneryWithin(Vector3 worldPosition, float radius) => Within(_sceneryPoints, worldPosition, radius);

        private float Nearest(List<Vector2> points, Vector3 worldPosition)
        {
            if (points.Count == 0) return float.PositiveInfinity;
            var local = _root != null ? _root.InverseTransformPoint(worldPosition) : worldPosition;
            var best = float.MaxValue;
            for (var i = 0; i < points.Count; i++)
            {
                var dx = points[i].x - local.x;
                var dz = points[i].y - local.z;
                var sq = dx * dx + dz * dz;
                if (sq < best) best = sq;
            }

            return Mathf.Sqrt(best);
        }

        private int Within(List<Vector2> points, Vector3 worldPosition, float radius)
        {
            if (!(radius > 0f)) return 0;
            var local = _root != null ? _root.InverseTransformPoint(worldPosition) : worldPosition;
            var r2 = radius * radius;
            var count = 0;
            for (var i = 0; i < points.Count; i++)
            {
                var dx = points[i].x - local.x;
                var dz = points[i].y - local.z;
                if (dx * dx + dz * dz <= r2) count++;
            }

            return count;
        }

        private void Build()
        {
            foreach (Transform child in _room.Root)
            {
                if (child.name == RoomBuilder.SceneryName && child.gameObject.activeSelf)
                {
                    child.gameObject.SetActive(false);
                }
            }

            _ground = Graphite("Ground", 0.10f, 0.95f, 0.22f, 0f);
            _wall = Graphite("Wall", 0.24f, 0.34f, 0.62f, 0.55f);
            _cover = Graphite("Cover", 0.36f, 0.30f, 0.66f, 0.22f);
            _platform = Graphite("Platform", 0.20f, 0.40f, 0.42f, 0.32f);
            _paperDecor = Graphite("PaperDecor", 0.07f, 0.24f, 0.30f, 0.10f);

            Replace(RoomBuilder.GroundName, _ground);
            Replace(RoomBuilder.PerimeterName, _wall);
            Replace(RoomBuilder.WallsName, _wall);
            Replace(RoomBuilder.CoverName, _cover);
            Replace(RoomBuilder.PlatformsName, _platform);
            Replace(RoomBuilder.RampsName, _platform);

            _traceLine = Trace("Line", SketchTextures.Solid(), TraceInk);
            _traceHatch = Trace("Hatch", SketchTextures.Hatch(17), TraceInk);
            _traceScribbleA = Trace("ScribbleA", SketchTextures.Scribble(23), TraceInk);
            _traceScribbleB = Trace("ScribbleB", SketchTextures.Scribble(41), TraceInk);
            _traceShadow = Trace("HatchShadow", SketchTextures.Hatch(31), TraceShadow);
            _traceRing = Trace("Ring", SketchTextures.Ring(7), TraceInk);

            if (_layout != null)
            {
                DressBoxes();
                DressTemplateAccents();
                ScatterClusters();
                DressMidfieldClusters();
                ScatterScribbles(_layout.Arena.Size.x, _layout.Arena.Size.y);
                ScatterProps(_layout.Arena.Size.x, _layout.Arena.Size.y);
                BakeNavigation();
            }
            else
            {
                ScatterProps(_room.Bounds.size.x * 0.5f, _room.Bounds.size.z * 0.5f);
            }
        }

        // ---- 材质 ----

        private Material Graphite(string name, float shade, float hatchMeters, float hatchStrength, float wallDarken)
        {
            var shader = Shader.Find("Shards/SketchGraphite");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            var material = new Material(shader) { name = "Sketch " + name };
            material.SetColor("_PaperColor", Paper);
            material.SetColor("_GraphiteColor", GraphiteInk);
            material.SetFloat("_Shade", shade);
            material.SetFloat("_HatchMeters", hatchMeters);
            material.SetFloat("_HatchStrength", hatchStrength);
            material.SetFloat("_WallDarken", wallDarken);
            material.SetFloat("_PaperGrain", 0.13f);
            if (_grain != null) material.SetTexture("_PaperNoise", _grain);
            _owned.Add(material);
            return material;
        }

        private Material Trace(string name, Texture2D mask, Color tint)
        {
            var shader = Shader.Find("Shards/SketchTrace");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            var material = new Material(shader) { name = "Sketch Trace " + name };
            material.SetTexture("_MainTex", mask);
            material.SetColor("_Color", tint);
            _owned.Add(mask);
            _owned.Add(material);
            return material;
        }

        private void Replace(string groupName, Material material)
        {
            if (_room.Root == null) return;
            var group = _room.Root.Find(groupName);
            if (group == null) return;
            foreach (var renderer in group.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer == null || _originals.ContainsKey(renderer)) continue;
                _originals[renderer] = renderer.sharedMaterial;
                renderer.sharedMaterial = material;
            }
        }

        // ---- 布景与装饰 ----

        private IEnumerable<RoomBox> AllBoxes()
        {
            if (_layout == null) yield break;
            foreach (var box in _layout.Walls) yield return box;
            foreach (var box in _layout.Cover) yield return box;
            foreach (var box in _layout.Platforms) yield return box;
        }

        private void DressBoxes()
        {
            if (_layout == null) return;
            var castX = 0.42f;
            var castZ = -0.30f;
            foreach (var box in AllBoxes())
            {
                if (box.Height <= 0.05f) continue;
                var reach = Mathf.Min(1.6f, box.Height);
                var center = new Vector3(box.Center.x + castX * reach, 0.011f + HatchedBoxCount % 3 * 0.001f, box.Center.y + castZ * reach);
                AddQuad("Sketch Hatch Shadow", center, box.Yaw, box.Size.x + 0.8f, box.Size.y + 0.8f, _traceShadow, 1.9f);
                HatchedBoxCount++;
            }
        }

        private void DressTemplateAccents()
        {
            var id = _room.TemplateId ?? string.Empty;
            var k = _layout != null && _layout.ScaleFactor > 0f ? _layout.ScaleFactor : 1f;
            if (id.Contains("bleachers"))
            {
                // 跑道分道线:六条东西向长线与一条起跑线。
                for (var i = 0; i < 6; i++)
                {
                    AddQuad("Sketch Track Lane", new Vector3(0f, 0.013f, (-12.5f + i * 2.6f) * k), 0f, 40f * k, 0.13f * k, _traceLine, 0f);
                    GroundDecalCount++;
                }

                AddQuad("Sketch Track Start", new Vector3(-15f * k, 0.013f, -5.4f * k), 0f, 0.14f * k, 15f * k, _traceLine, 0f);
                GroundDecalCount++;
            }
            else if (id.Contains("rooftop"))
            {
                AddQuad("Sketch Helipad Ring", new Vector3(0f, 0.013f, 0f), 0f, 7.2f * k, 7.2f * k, _traceRing, 0f);
                AddQuad("Sketch Helipad Ring Inner", new Vector3(0f, 0.014f, 0f), 0f, 2.6f * k, 2.6f * k, _traceRing, 0f);
                GroundDecalCount += 2;
            }
            else if (id.Contains("classroom"))
            {
                AddQuad("Sketch Corridor Line", new Vector3(-6.6f * k, 0.013f, 0f), 0f, 29.6f * k, 0.16f * k, _traceLine, 0f);
                GroundDecalCount++;
                var mats = new[]
                {
                    new Vector2(-12.25f, 7.1f), new Vector2(-0.25f, 7.1f), new Vector2(11.75f, 7.1f),
                    new Vector2(-12.75f, -7.1f), new Vector2(-0.75f, -7.1f), new Vector2(11.25f, -7.1f),
                };
                foreach (var mat in mats)
                {
                    AddQuad("Sketch Door Mat", new Vector3(mat.x * k, 0.012f, mat.y * k), 0f, 2.3f * k, 1.5f * k, _traceHatch, 1.6f * k);
                    GroundDecalCount++;
                }
            }
        }

        private void ScatterClusters()
        {
            var placed = new List<Vector2>();
            var width = _layout.Arena.Size.x;
            var depth = _layout.Arena.Size.y;
            var scale = _layout.ScaleFactor > 0f ? _layout.ScaleFactor : 1f;
            var areaClusters = ExpectedAreaClusters(width, depth);
            var perimeterClusters = ExpectedPerimeterClusters(scale);
            var total = areaClusters + perimeterClusters;

            // 面积簇铺在抖动网格上(每格一处),保证中场与玩家出生点附近也有掩体,而不是纯随机撒点留下大片空场;
            // 周长簇沿四边等距分布。被几何挡住的格子最后用随机撒点补齐,保证算出的处数一处不少。
            PlaceGridClusters(placed, areaClusters);
            PlacePerimeterClusters(placed, perimeterClusters);
            for (var i = 0; i < 2000 && _clusterPoints.Count < total; i++)
            {
                TryPlaceRandomCluster(placed, i % 2 == 1);
            }
        }

        private void PlaceGridClusters(List<Vector2> placed, int count)
        {
            if (count <= 0) return;
            var half = _layout.Arena.Size * 0.5f;
            const float margin = 2.6f;
            var usableWidth = Mathf.Max(0.01f, _layout.Arena.Size.x - margin * 2f);
            var usableDepth = Mathf.Max(0.01f, _layout.Arena.Size.y - margin * 2f);
            var cols = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(count * usableWidth / usableDepth)), 1, count);
            var rows = Mathf.CeilToInt((float)count / cols);
            var cellX = usableWidth / cols;
            var cellZ = usableDepth / rows;
            var index = 0;
            for (var r = 0; r < rows && index < count; r++)
            {
                for (var c = 0; c < cols && index < count; c++, index++)
                {
                    var centerX = -half.x + margin + (c + 0.5f) * cellX;
                    var centerZ = -half.y + margin + (r + 0.5f) * cellZ;
                    for (var attempt = 0; attempt < 8; attempt++)
                    {
                        var fx = attempt == 0 ? 0f : (float)_rng.NextDouble() * 2f - 1f;
                        var fz = attempt == 0 ? 0f : (float)_rng.NextDouble() * 2f - 1f;
                        var point = new Vector2(centerX + fx * cellX * 0.36f, centerZ + fz * cellZ * 0.36f);
                        if (!ClearForCluster(point, placed)) continue;
                        SpawnCluster(point, placed);
                        break;
                    }
                }
            }
        }

        private void PlacePerimeterClusters(List<Vector2> placed, int count)
        {
            if (count <= 0) return;
            var half = _layout.Arena.Size * 0.5f;
            const float margin = 2.6f;
            var width = Mathf.Max(0.01f, _layout.Arena.Size.x - margin * 2f);
            var depth = Mathf.Max(0.01f, _layout.Arena.Size.y - margin * 2f);
            var perimeter = 2f * (width + depth);
            var step = perimeter / count;
            for (var i = 0; i < count; i++)
            {
                for (var attempt = 0; attempt < 12; attempt++)
                {
                    var along = Mathf.Repeat((i + 0.5f + ((float)_rng.NextDouble() - 0.5f) * 0.3f) * step, perimeter);
                    var inset = 2.75f + (float)_rng.NextDouble() * 0.55f;
                    Vector2 point;
                    if (along < width)
                        point = new Vector2(-half.x + margin + along, half.y - inset);
                    else if (along < width + depth)
                        point = new Vector2(half.x - inset, half.y - margin - (along - width));
                    else if (along < width * 2f + depth)
                        point = new Vector2(half.x - margin - (along - width - depth), -half.y + inset);
                    else
                        point = new Vector2(-half.x + inset, -half.y + margin + (along - width * 2f - depth));
                    if (!ClearForCluster(point, placed)) continue;
                    SpawnCluster(point, placed);
                    break;
                }
            }
        }

        private bool TryPlaceRandomCluster(List<Vector2> placed, bool alongPerimeter)
        {
            var half = _layout.Arena.Size * 0.5f;
            for (var attempt = 0; attempt < 80; attempt++)
            {
                Vector2 point;
                if (alongPerimeter)
                {
                    var side = _rng.Next(4);
                    var along = (float)(_rng.NextDouble() * 2.0 - 1.0);
                    var inset = 2.7f + (float)_rng.NextDouble() * 0.7f;
                    if (side < 2)
                        point = new Vector2(along * (half.x - 2.6f), (side == 0 ? 1f : -1f) * (half.y - inset));
                    else
                        point = new Vector2((side == 2 ? 1f : -1f) * (half.x - inset), along * (half.y - 2.6f));
                }
                else
                {
                    point = new Vector2(
                        ((float)_rng.NextDouble() * 2f - 1f) * (half.x - 2.6f),
                        ((float)_rng.NextDouble() * 2f - 1f) * (half.y - 2.6f));
                }

                if (!ClearForCluster(point, placed)) continue;
                SpawnCluster(point, placed);
                return true;
            }

            return false;
        }

        private bool ClearForCluster(Vector2 point, List<Vector2> placed)
        {
            var half = _layout.Arena.Size * 0.5f;
            if (Mathf.Abs(point.x) > half.x - 2.6f || Mathf.Abs(point.y) > half.y - 2.6f) return false;
            const float keyClear = 3.2f;
            if (FlatDistance(point, _layout.PlayerSpawn.Position) < keyClear) return false;
            if (FlatDistance(point, _layout.RewardSpot) < keyClear) return false;
            foreach (var spawn in _layout.EnemySpawns)
                if (FlatDistance(point, spawn.Position) < keyClear) return false;
            foreach (var door in _layout.Doors)
                if (Vector2.Distance(point, door.Position) < keyClear) return false;
            foreach (var box in AllBoxes())
                if (DistanceToFootprint(point, box.Center, box.Size, box.Yaw) < 2.3f) return false;
            foreach (var ramp in _layout.Ramps)
                if (DistanceToFootprint(point, ramp.Center, ramp.Size, ramp.Yaw) < 2.3f) return false;
            // 核心层按面积补的中场簇已有自己的掩体环,本世界的掩体簇与它错开,避免叠在一起。
            foreach (var cluster in _layout.MidfieldClusters)
                if (Vector2.Distance(point, cluster) < 6f) return false;
            foreach (var other in placed)
                if (Vector2.Distance(point, other) < 3.1f) return false;
            return true;
        }

        private void SpawnCluster(Vector2 point, List<Vector2> placed)
        {
            placed.Add(point);
            _clusterPoints.Add(point);
            _sceneryPoints.Add(point);
            var width = 1.1f + (float)_rng.NextDouble() * 1.5f;
            var depth = 1.0f + (float)_rng.NextDouble() * 1.2f;
            var height = 0.9f + (float)_rng.NextDouble() * 0.6f;
            var yaw = _rng.Next(2) == 0 ? 0f : 90f;
            var cluster = new GameObject("Sketch Cover Cluster");
            cluster.transform.SetParent(_root, false);
            cluster.transform.localPosition = new Vector3(point.x, 0f, point.y);
            cluster.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            AddCube(cluster.transform, "Sketch Crate", new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, depth), _cover, true);
            if (_rng.NextDouble() < 0.7)
            {
                var shrink = 0.35f + (float)_rng.NextDouble() * 0.3f;
                var topHeight = 0.28f + (float)_rng.NextDouble() * 0.3f;
                var ox = ((float)_rng.NextDouble() - 0.5f) * width * 0.4f;
                var oz = ((float)_rng.NextDouble() - 0.5f) * depth * 0.4f;
                AddCube(cluster.transform, "Sketch Crate Top",
                    new Vector3(ox, height + topHeight * 0.5f, oz),
                    new Vector3(width * shrink * 2f, topHeight, depth * shrink * 2f),
                    _cover, false);
            }

            CoverClusterCount++;
        }

        /// <summary>
        /// 复用核心层按面积生成的中场簇中心(<see cref="RoomLayout.MidfieldClusters"/>):簇中心铺排线记号,
        /// 簇旁摆纸团与铅笔头,放大后中场不再只有掩体而没有本画风的布景。
        /// </summary>
        private void DressMidfieldClusters()
        {
            if (_layout == null) return;
            var half = _layout.Arena.Size * 0.5f;
            var offsets = new[]
            {
                new Vector2(2.2f, 0f), new Vector2(-2.2f, 0f), new Vector2(0f, 2.2f), new Vector2(0f, -2.2f),
                new Vector2(1.7f, 1.7f), new Vector2(-1.7f, -1.7f), new Vector2(1.7f, -1.7f), new Vector2(-1.7f, 1.7f),
            };
            var index = 0;
            foreach (var cluster in _layout.MidfieldClusters)
            {
                var size = 2.0f + (float)_rng.NextDouble() * 0.8f;
                AddQuad("Sketch Midfield Mark", new Vector3(cluster.x, 0.011f + GroundDecalCount % 4 * 0.001f, cluster.y),
                    (float)_rng.NextDouble() * 360f, size, size, _traceHatch, 1.8f);
                GroundDecalCount++;
                MidfieldClusterCount++;

                var placedHere = 0;
                var start = _rng.Next(offsets.Length);
                for (var i = 0; i < offsets.Length && placedHere < 2; i++)
                {
                    var point = cluster + offsets[(start + i) % offsets.Length];
                    if (Mathf.Abs(point.x) > half.x - 1.8f || Mathf.Abs(point.y) > half.y - 1.8f) continue;
                    if (!ClearForDecor(point)) continue;
                    SpawnDecorProp(point, placedHere % 2 == 0);
                    _sceneryPoints.Add(point);
                    MidfieldDressingCount++;
                    placedHere++;
                }

                index++;
            }
        }

        private void ScatterScribbles(float arenaWidth, float arenaDepth)
        {
            var count = ExpectedScribbles(arenaWidth, arenaDepth);
            var half = new Vector2(arenaWidth, arenaDepth) * 0.5f;
            for (var i = 0; i < count; i++)
            {
                if (half.x <= 1.6f || half.y <= 1.6f) continue;
                for (var attempt = 0; attempt < 8; attempt++)
                {
                    var point = new Vector2(
                        ((float)_rng.NextDouble() * 2f - 1f) * (half.x - 1.6f),
                        ((float)_rng.NextDouble() * 2f - 1f) * (half.y - 1.6f));
                    if (!ClearForDecor(point)) continue;
                    var size = 1.1f + (float)_rng.NextDouble() * 1.4f;
                    var yaw = (float)_rng.NextDouble() * 360f;
                    AddQuad("Sketch Scribble", new Vector3(point.x, 0.012f + i % 4 * 0.0015f, point.y), yaw, size, size,
                        i % 2 == 0 ? _traceScribbleA : _traceScribbleB, 0f);
                    ScribbleCount++;
                    GroundDecalCount++;
                    _sceneryPoints.Add(point);
                    break;
                }
            }
        }

        private void ScatterProps(float arenaWidth, float arenaDepth)
        {
            var count = ExpectedDecorations(arenaWidth, arenaDepth);
            var half = _layout != null ? _layout.Arena.Size * 0.5f : new Vector2(0f, 0f);
            var margin = 1.8f;
            for (var i = 0; i < count; i++)
            {
                for (var attempt = 0; attempt < 8; attempt++)
                {
                    float x, z;
                    if (_layout != null)
                    {
                        if (half.x <= margin || half.y <= margin) break;
                        x = ((float)_rng.NextDouble() * 2f - 1f) * (half.x - margin);
                        z = ((float)_rng.NextDouble() * 2f - 1f) * (half.y - margin);
                        if (!ClearForDecor(new Vector2(x, z))) continue;
                    }
                    else
                    {
                        x = ((float)_rng.NextDouble() * 2f - 1f) * (_room.Bounds.extents.x - 1f);
                        z = ((float)_rng.NextDouble() * 2f - 1f) * (_room.Bounds.extents.z - 1f);
                    }

                    SpawnDecorProp(new Vector2(x, z), i % 2 == 0);
                    DecorationCount++;
                    if (_layout != null) _sceneryPoints.Add(new Vector2(x, z));
                    break;
                }
            }
        }

        private void SpawnDecorProp(Vector2 point, bool paperWad)
        {
            if (paperWad)
            {
                var size = 0.3f + (float)_rng.NextDouble() * 0.22f;
                var wad = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                wad.name = "Sketch Paper Wad";
                wad.transform.SetParent(_root, false);
                wad.transform.localPosition = new Vector3(point.x, size * 0.5f, point.y);
                wad.transform.localRotation = Quaternion.Euler((float)_rng.NextDouble() * 40f - 20f, (float)_rng.NextDouble() * 360f, 0f);
                wad.transform.localScale = Vector3.one * size;
                wad.GetComponent<MeshRenderer>().sharedMaterial = _paperDecor;
                StripCollider(wad);
            }
            else
            {
                var length = 1.2f + (float)_rng.NextDouble() * 0.8f;
                var stub = GameObject.CreatePrimitive(PrimitiveType.Cube);
                stub.name = "Sketch Pencil Stub";
                stub.transform.SetParent(_root, false);
                stub.transform.localPosition = new Vector3(point.x, 0.07f, point.y);
                stub.transform.localRotation = Quaternion.Euler(0f, (float)_rng.NextDouble() * 360f, 0f);
                stub.transform.localScale = new Vector3(length, 0.13f, 0.13f);
                stub.GetComponent<MeshRenderer>().sharedMaterial = _cover;
                StripCollider(stub);
            }
        }

        /// <summary>装饰物不压在墙、掩体、平台或坡道上,也不压进新放的掩体簇里。</summary>
        private bool ClearForDecor(Vector2 point)
        {
            if (_layout == null) return true;
            foreach (var box in AllBoxes())
                if (DistanceToFootprint(point, box.Center, box.Size, box.Yaw) < 0.55f) return false;
            foreach (var ramp in _layout.Ramps)
                if (DistanceToFootprint(point, ramp.Center, ramp.Size, ramp.Yaw) < 0.55f) return false;
            foreach (var cluster in _clusterPoints)
                if (Vector2.Distance(point, cluster) < 1.7f) return false;
            return true;
        }

        private void BakeNavigation()
        {
            if (CoverClusterCount == 0 || _room.Root == null) return;
            var surface = _room.Root.GetComponent<NavMeshSurface>();
            if (surface == null) surface = _room.Root.GetComponentInChildren<NavMeshSurface>(true);
            if (surface != null) surface.BuildNavMesh();
        }

        private GameObject AddQuad(string name, Vector3 localPosition, float yawDegrees, float sizeX, float sizeZ, Material material, float tileMeters)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            var mesh = SketchTextures.Quad(sizeX, sizeZ, tileMeters);
            _owned.Add(mesh);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }

        private static GameObject AddCube(Transform parent, string name, Vector3 localPosition, Vector3 scale, Material material, bool collider)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = localPosition;
            cube.transform.localScale = scale;
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
            var box = cube.GetComponent<Collider>();
            if (box != null && !collider)
            {
                box.enabled = false;
                Object.Destroy(box);
            }

            return cube;
        }

        private static void StripCollider(GameObject go)
        {
            var collider = go.GetComponent<Collider>();
            if (collider == null) return;
            collider.enabled = false;
            Object.Destroy(collider);
        }

        private static float FlatDistance(Vector2 point, Vector3 position)
        {
            var dx = point.x - position.x;
            var dz = point.y - position.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float DistanceToFootprint(Vector2 point, Vector2 center, Vector2 size, float yawDegrees)
        {
            var radians = yawDegrees * Mathf.Deg2Rad;
            var cos = Mathf.Cos(radians);
            var sin = Mathf.Sin(radians);
            var dx = point.x - center.x;
            var dz = point.y - center.y;
            var lx = dx * cos - dz * sin;
            var lz = dx * sin + dz * cos;
            var ex = Mathf.Max(Mathf.Abs(lx) - size.x * 0.5f, 0f);
            var ez = Mathf.Max(Mathf.Abs(lz) - size.y * 0.5f, 0f);
            return Mathf.Sqrt(ex * ex + ez * ez);
        }

        private static int SeedOf(string text)
        {
            unchecked
            {
                var hash = 17;
                for (var i = 0; i < text.Length; i++) hash = hash * 31 + text[i];
                return hash & 0x7fffffff;
            }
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
            if (_root != null) Object.Destroy(_root.gameObject);
            foreach (var owned in _owned)
            {
                if (owned != null) Object.Destroy(owned);
            }

            _owned.Clear();
        }
    }
}
