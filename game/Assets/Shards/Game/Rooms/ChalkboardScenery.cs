using System;
using System.Collections.Generic;
using Shards.Game.Boot;
using Shards.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 黑板粉笔世界的布景:程序化板面贴图接管地面、围墙、内部墙、掩体、平台与坡道,
    /// 换上粉笔灰天空与低饱和三向环境光;再按面积/周长用核心层 RoomScaleDensity(无硬上限)铺地面涂鸦与板擦擦痕、画墙面粉笔线,
    /// 并复用核心层按面积生成的 MidfieldClusters 给中场簇补粉笔布景。
    /// 装饰全部由场地尺寸与几何推出(不写固定坐标表),种子取自模板 id,同图必同画。
    /// 只接管房间几何与天空,战斗提示、门和角色本体不参与染色;离房时全部还原并销毁。
    /// </summary>
    public sealed class ChalkboardScenery : IDisposable
    {
        /// <summary>地面板面贴图每张覆盖的米数(长宽按此平铺,放大后贴图密度不变)。</summary>
        public const float GroundTileMeters = 10f;

        /// <summary>围墙板面贴图每张覆盖的米数。</summary>
        public const float WallTileMeters = 11f;

        /// <summary>平台板面贴图每张覆盖的米数。</summary>
        public const float PlatformTileMeters = 6f;

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private static readonly Color GroundTint = new Color(0.96f, 1f, 0.98f, 1f);
        private static readonly Color WallTint = new Color(0.94f, 0.98f, 0.96f, 1f);
        private static readonly Color CoverTint = new Color(0.97f, 1f, 0.98f, 1f);

        private static readonly Color Zenith = Rgb(56, 76, 70);
        private static readonly Color Horizon = Rgb(190, 202, 192);
        private static readonly Color GroundSky = Rgb(62, 82, 76);
        private static readonly Color Cloud = Rgb(238, 243, 236);
        private static readonly Color CloudShade = Rgb(186, 198, 190);

        private static readonly Color SunColor = Rgb(248, 250, 240);
        private const float SunIntensity = 1.1f;
        private static readonly Vector3 SunEuler = new Vector3(48f, -36f, 0f);
        private static readonly Color AmbientSky = Rgb(196, 210, 202);
        private static readonly Color AmbientEquator = Rgb(160, 176, 168);
        private static readonly Color AmbientGround = Rgb(88, 108, 98);

        /// <summary>透视镜头画天空盒;这条清屏色只在没有天空盒的镜头(正交)上才看得见。</summary>
        public static readonly Color Background = Rgb(34, 50, 46);

        /// <summary>粉笔四色:白为主,黄、粉、蓝各占少量。</summary>
        private static readonly Color[] ChalkColors =
        {
            new Color(0.93f, 0.96f, 0.93f, 0.93f),
            new Color(0.96f, 0.89f, 0.52f, 0.93f),
            new Color(0.95f, 0.69f, 0.76f, 0.93f),
            new Color(0.64f, 0.83f, 0.96f, 0.93f),
        };

        private struct Aabb
        {
            public Vector2 Min;
            public Vector2 Max;
        }

        private struct Circle
        {
            public Vector2 Center;
            public float Radius;
        }

        private sealed class RibbonBatch
        {
            public string Name;
            public Material Material;
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<int> Triangles = new List<int>();
        }

        private sealed class QuadBatch
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();
        }

        private readonly Room _room;
        private readonly Transform _root;
        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly List<Aabb> _boxes = new List<Aabb>();
        private readonly List<Circle> _circles = new List<Circle>();
        private readonly List<RibbonBatch> _chalkBatches = new List<RibbonBatch>();
        private readonly QuadBatch _eraserBatch = new QuadBatch();
        private Material _groundTemplate;
        private Material _oldSky;
        private Material _sky;
        private GameObject _sunObject;
        private Light _oldSun;
        private AmbientMode _oldAmbientMode;
        private Color _oldAmbientSky;
        private Color _oldAmbientEquator;
        private Color _oldAmbientGround;
        private bool _oldFog;
        private bool _disposed;

        /// <summary>地面粉笔涂鸦条数(按场地面积)。</summary>
        public int GroundDoodles { get; private set; }

        /// <summary>板擦擦痕贴片数(按场地面积)。</summary>
        public int EraserMarks { get; private set; }

        /// <summary>墙面粉笔线数(按场地周长)。</summary>
        public int WallMarks { get; private set; }

        /// <summary>读取自核心层布局的中场簇数量(按面积生成,供布景复用)。</summary>
        public int MidfieldClusters { get; private set; }

        /// <summary>复用中场簇补画的粉笔涂鸦与擦痕数。</summary>
        public int MidfieldMarks { get; private set; }

        /// <summary>全部粉笔痕迹条数:地面涂鸦 + 墙面线 + 板擦擦痕 + 中场簇布景。</summary>
        public int TotalMarks => GroundDoodles + WallMarks + EraserMarks + MidfieldMarks;

        /// <summary>地面板面贴图在 x 方向的平铺数。</summary>
        public int GroundTilesX { get; private set; }

        /// <summary>地面板面贴图在 z 方向的平铺数。</summary>
        public int GroundTilesZ { get; private set; }

        /// <summary>地面板面贴图的总平铺格数。</summary>
        public int GroundTiles => GroundTilesX * GroundTilesZ;

        /// <summary>地面板面贴图的平铺倍数(供测试核对放大前后贴图密度一致)。</summary>
        public Vector2 GroundTileScale => new Vector2(GroundTilesX, GroundTilesZ);

        /// <summary>场地水平长宽(已含缩放)。</summary>
        public float ArenaWidth { get; private set; }

        public float ArenaDepth { get; private set; }

        public ChalkboardScenery(GameBootstrap boot, Room room)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));
            _room = room;

            try
            {
                _root = new GameObject("Chalkboard Dressing").transform;
                _root.SetParent(room.PropRoot, false);
                _root.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;

                var bounds = room.Bounds;
                ArenaWidth = bounds.size.x;
                ArenaDepth = bounds.size.z;
                var halfX = ArenaWidth * 0.5f;
                var halfZ = ArenaDepth * 0.5f;
                var wallHeight = bounds.size.y;

                var groundNode = room.Root.Find(RoomBuilder.GroundName);
                if (groundNode != null)
                {
                    var groundRenderer = groundNode.GetComponent<MeshRenderer>();
                    if (groundRenderer != null) _groundTemplate = groundRenderer.sharedMaterial;
                }

                var seed = StableSeed(room.TemplateId);
                var board = ChalkboardTextures.Board(seed);
                _owned.Add(board);
                var wallTexture = ChalkboardTextures.Wall(seed + 1);
                _owned.Add(wallTexture);
                var coverTexture = ChalkboardTextures.Cover(seed + 2);
                _owned.Add(coverTexture);
                var smudgeTexture = ChalkboardTextures.Smudge(seed + 3);
                _owned.Add(smudgeTexture);

                GroundTilesX = Mathf.Max(1, Mathf.RoundToInt(ArenaWidth / GroundTileMeters));
                GroundTilesZ = Mathf.Max(1, Mathf.RoundToInt(ArenaDepth / GroundTileMeters));
                var ground = Lit("Chalkboard Ground", GroundTint, board, new Vector2(GroundTilesX, GroundTilesZ));
                var perimeter = Lit("Chalkboard Perimeter", WallTint, wallTexture,
                    new Vector2(Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(ArenaWidth, ArenaDepth) / WallTileMeters)), 1f));
                var innerWall = Lit("Chalkboard Wall", WallTint, wallTexture, Vector2.one);
                var cover = Lit("Chalkboard Cover", CoverTint, coverTexture, Vector2.one);
                var ramp = Lit("Chalkboard Ramp", CoverTint, coverTexture, Vector2.one);

                ReplaceGroup(RoomBuilder.GroundName, _ => ground);
                ReplaceGroup(RoomBuilder.PerimeterName, _ => perimeter);
                ReplaceGroup(RoomBuilder.WallsName, _ => innerWall);
                ReplaceGroup(RoomBuilder.CoverName, _ => cover);
                ReplaceGroup(RoomBuilder.RampsName, _ => ramp);
                ReplacePlatforms(coverTexture);

                CollectBlockers(room);
                CollectClearances(room);

                for (var i = 0; i < ChalkColors.Length; i++)
                {
                    var material = Unlit("Chalkboard Chalk " + i, ChalkColors[i], null);
                    _chalkBatches.Add(new RibbonBatch { Name = "Chalk " + i, Material = material });
                }
                var eraserMaterial = Unlit("Chalkboard Eraser", Color.white, smudgeTexture);

                var random = new System.Random(unchecked(seed * 9973 + 17));
                var arenaSize = new Vector2(ArenaWidth, ArenaDepth);
                var clusters = new List<Vector2>();
                if (room.ScaleFactor > 1.01f && boot.RoomTemplates != null)
                {
                    var layoutTemplate = boot.RoomTemplates.Find(room.TemplateId) as LayoutRoomTemplate;
                    if (layoutTemplate != null) clusters = layoutTemplate.Layout.MidfieldClusters;
                }
                MidfieldClusters = clusters.Count;
                var unit = Mathf.Min(ArenaWidth, ArenaDepth) / 40f;
                var lineWidth = Mathf.Max(0.06f, unit * 0.10f);
                var margin = Mathf.Max(2.5f, unit * 1.4f + 1f);

                // 地面涂鸦:按面积密度投放(RoomScaleDensity 换算,不设硬上限),尺寸随场地比例放大。
                var groundCount = Mathf.Max(3, RoomScaleDensity.FromArea(1f / 800f, arenaSize));
                var groundPad = Mathf.Max(1.2f, unit * 1.15f);
                for (var i = 0; i < groundCount; i++)
                {
                    if (!TryFindSpot(random, halfX, halfZ, margin, groundPad, out var point)) continue;
                    var kind = random.Next(10);
                    var size = unit * (0.78f + 0.5f * (float)random.NextDouble());
                    var yaw = (float)random.NextDouble() * 360f;
                    var color = PickChalkColor(random);
                    var y = 0.025f + (i % 4) * 0.004f;
                    foreach (var polyline in Shape(kind, random))
                    {
                        AddRibbon(_chalkBatches[color], TransformGround(polyline, point, yaw, size, y), Vector3.up, lineWidth);
                    }
                    GroundDoodles++;
                }

                // 板擦擦痕:软边半透明贴片,略高于板面;同样按面积密度换算,不设硬上限。
                var eraserCount = Mathf.Max(2, RoomScaleDensity.FromArea(1f / 1600f, arenaSize));
                var eraserPad = Mathf.Max(1f, unit * 0.8f);
                for (var i = 0; i < eraserCount; i++)
                {
                    if (!TryFindSpot(random, halfX, halfZ, margin * 0.7f, eraserPad, out var point)) continue;
                    var size = unit * (1.8f + 1.0f * (float)random.NextDouble());
                    var yaw = (float)random.NextDouble() * 360f;
                    AddQuad(_eraserBatch, point, size, yaw, 0.015f + i * 0.001f);
                    EraserMarks++;
                }

                // 围墙上按周长画粉笔线:四边轮流排布、均分到各边槽位,避开门口。
                var perimeterLength = 2f * (ArenaWidth + ArenaDepth);
                // 每 16 米一条墙面粉笔线;周长随缩放增长,数量按密度换算,不设硬上限。
                var wallCount = Mathf.Max(4, RoomScaleDensity.FromArea(1f / 16f, new Vector2(perimeterLength, 1f)));
                var glyph = Mathf.Min(unit * 1.15f, wallHeight * 0.34f);
                glyph = Mathf.Max(glyph, 0.8f);
                var wallLine = Mathf.Max(0.07f, unit * 0.085f);
                var doorClear = 5f;
                for (var i = 0; i < wallCount; i++)
                {
                    var side = i % 4;
                    var slot = i / 4;
                    var slotsOnSide = (wallCount - 1 - side) / 4 + 1;
                    var halfLen = side < 2 ? halfX : halfZ;
                    var usable = Mathf.Max(1f, halfLen - 3.5f);
                    var slotCenter = slotsOnSide > 1
                        ? -usable + (slot + 0.5f) / slotsOnSide * 2f * usable
                        : 0f;
                    var jitterSpan = slotsOnSide > 1 ? usable / slotsOnSide * 0.28f : usable * 0.3f;
                    var u = slotCenter;
                    for (var attempt = 0; attempt < 8; attempt++)
                    {
                        u = slotCenter + ((float)random.NextDouble() * 2f - 1f) * jitterSpan;
                        if (!DoorBlocks(side, u, halfX, halfZ, doorClear)) break;
                    }

                    var kind = random.Next(10);
                    var markSize = glyph * 0.62f;
                    var minY = markSize * 0.95f + 0.45f;
                    var maxY = wallHeight - markSize * 0.95f - 0.35f;
                    var cy = maxY > minY
                        ? Mathf.Lerp(minY, maxY, (float)random.NextDouble())
                        : wallHeight * 0.5f;
                    var color = PickChalkColor(random);
                    var tangent = side < 2 ? Vector3.right : Vector3.forward;
                    var normal = side == 0 ? Vector3.forward : side == 1 ? Vector3.back : side == 2 ? Vector3.right : Vector3.left;
                    var center = side == 0 ? new Vector3(u, cy, -halfZ + 0.04f)
                        : side == 1 ? new Vector3(u, cy, halfZ - 0.04f)
                        : side == 2 ? new Vector3(-halfX + 0.04f, cy, u)
                        : new Vector3(halfX - 0.04f, cy, u);
                    foreach (var polyline in Shape(kind, random))
                    {
                        var points = new Vector3[polyline.Length];
                        for (var p = 0; p < polyline.Length; p++)
                        {
                            points[p] = center + tangent * (polyline[p].x * markSize) + Vector3.up * (polyline[p].y * markSize);
                        }
                        AddRibbon(_chalkBatches[color], points, normal, wallLine);
                    }
                    WallMarks++;
                }

                // 复用核心层按面积生成的中场簇:在簇旁空地补粉笔涂鸦与擦痕,×5 中场不只剩掩体和空地面。
                var clusterPad = Mathf.Max(0.8f, unit * 0.55f);
                var clusterMark = 0;
                var clusterRadii = new[] { 2.8f, 4.0f, 5.2f, 6.4f };
                foreach (var cluster in clusters)
                {
                    var placed = false;
                    for (var ring = 0; ring < clusterRadii.Length && !placed; ring++)
                    {
                        for (var dir = 0; dir < 8 && !placed; dir++)
                        {
                            var angle = (dir * 45f + ring * 22.5f) * Mathf.Deg2Rad;
                            var point = cluster + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * clusterRadii[ring];
                            if (Mathf.Abs(point.x) > halfX - margin || Mathf.Abs(point.y) > halfZ - margin) continue;
                            if (Blocked(point, clusterPad)) continue;
                            var kind = random.Next(10);
                            var size = unit * (1.0f + 0.35f * (float)random.NextDouble());
                            var yaw = (float)random.NextDouble() * 360f;
                            var color = PickChalkColor(random);
                            var y = 0.025f + (clusterMark % 4) * 0.004f;
                            foreach (var polyline in Shape(kind, random))
                            {
                                AddRibbon(_chalkBatches[color], TransformGround(polyline, point, yaw, size, y), Vector3.up, lineWidth);
                            }
                            MidfieldMarks++;
                            clusterMark++;
                            var smear = point + new Vector2(unit * 1.5f, -unit * 1.1f);
                            if (Mathf.Abs(smear.x) <= halfX - margin * 0.7f && Mathf.Abs(smear.y) <= halfZ - margin * 0.7f
                                && !Blocked(smear, eraserPad))
                            {
                                AddQuad(_eraserBatch, smear, unit * (2.0f + 0.6f * (float)random.NextDouble()), yaw + 25f, 0.016f + clusterMark * 0.0005f);
                                MidfieldMarks++;
                            }
                            placed = true;
                        }
                    }
                }

                BuildMarks();
                BuildEraserMarks(eraserMaterial);

                _sky = new Material(ShardsShaders.WatercolorSky) { name = "Chalkboard Sky" };
                _owned.Add(_sky);
                _sky.SetTexture("_PaperNoise", boot.Rendering.PaperNoise);
                _sky.SetColor("_ZenithColor", Zenith);
                _sky.SetColor("_HorizonColor", Horizon);
                _sky.SetColor("_GroundColor", GroundSky);
                _sky.SetColor("_CloudColor", Cloud);
                _sky.SetColor("_CloudShadeColor", CloudShade);
                if (_sky.HasProperty("_CloudCoverage")) _sky.SetFloat("_CloudCoverage", 0.34f);
                _oldSky = RenderSettings.skybox;
                RenderSettings.skybox = _sky;

                _oldSun = RenderSettings.sun;
                _oldAmbientMode = RenderSettings.ambientMode;
                _oldAmbientSky = RenderSettings.ambientSkyColor;
                _oldAmbientEquator = RenderSettings.ambientEquatorColor;
                _oldAmbientGround = RenderSettings.ambientGroundColor;
                _oldFog = RenderSettings.fog;
                _sunObject = new GameObject("Chalkboard Light");
                var sun = _sunObject.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.shadows = LightShadows.Soft;
                sun.color = SunColor;
                sun.intensity = SunIntensity;
                _sunObject.transform.rotation = Quaternion.Euler(SunEuler);
                RenderSettings.sun = sun;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = AmbientSky;
                RenderSettings.ambientEquatorColor = AmbientEquator;
                RenderSettings.ambientGroundColor = AmbientGround;
                RenderSettings.fog = false;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>黑板镜头的清屏方式:透视画天空盒,背景色兜底。</summary>
        public static void ConfigureCamera(Camera camera)
        {
            if (camera == null) return;
            camera.clearFlags = camera.orthographic ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
            camera.backgroundColor = Background;
        }

        private static int StableSeed(string id)
        {
            unchecked
            {
                var hash = 2166136261;
                foreach (var c in id ?? string.Empty)
                {
                    hash = (hash ^ c) * 16777619;
                }
                return (int)(hash & 0x7fffffff);
            }
        }

        private static int PickChalkColor(System.Random random)
        {
            var roll = random.NextDouble();
            if (roll < 0.80) return 0;
            if (roll < 0.88) return 1;
            if (roll < 0.94) return 2;
            return 3;
        }

        // ---- 材质接管 ----

        private Material Lit(string name, Color color, Texture texture, Vector2 tiles)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Material material;
            if (shader != null)
            {
                material = new Material(shader);
            }
            else
            {
                var fallback = _groundTemplate;
                if (fallback == null)
                {
                    throw new InvalidOperationException("黑板布景无法创建材质:找不到 URP Lit 着色器,房间也没有模板材质。");
                }
                material = new Material(fallback);
            }
            material.name = name;
            material.color = color;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (texture != null)
            {
                if (material.HasProperty("_BaseMap"))
                {
                    material.EnableKeyword("_BASEMAP");
                    material.SetTexture("_BaseMap", texture);
                    material.SetTextureScale("_BaseMap", tiles);
                }
                else
                {
                    material.mainTexture = texture;
                }
                material.mainTextureScale = tiles;
            }
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 0f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.16f);
            _owned.Add(material);
            return material;
        }

        private Material Unlit(string name, Color color, Texture texture)
        {
            // 专用透明叠加着色器放在 Resources 里,不依赖 Shader.Find 的 URP Unlit(批处理与独立包里取不到会退色)。
            var shader = Resources.Load<Shader>("ShardsShaders/ChalkboardOverlay");
            if (shader == null) shader = Shader.Find("Shards/ChalkboardOverlay");
            if (shader == null)
            {
                throw new InvalidOperationException("黑板布景无法创建标记材质:找不到 Shards/ChalkboardOverlay 着色器。");
            }
            var material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture != null ? texture : Texture2D.whiteTexture);
            material.SetTextureScale("_BaseMap", Vector2.one);
            // 擦痕贴片(带贴图)先于粉笔线绘制,粉笔线盖在擦痕上。
            material.renderQueue = texture != null ? (int)RenderQueue.Transparent - 10 : (int)RenderQueue.Transparent;
            _owned.Add(material);
            return material;
        }

        private void ReplaceGroup(string group, Func<MeshRenderer, Material> pick)
        {
            var node = _room.Root.Find(group);
            if (node == null) return;
            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer == null) continue;
                if (!_originals.ContainsKey(renderer)) _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = pick(renderer);
            }
        }

        private void ReplacePlatforms(Texture coverTexture)
        {
            var node = _room.Root.Find(RoomBuilder.PlatformsName);
            if (node == null) return;
            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer == null) continue;
                var size = renderer.bounds.size;
                var tiles = new Vector2(
                    Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(size.x, size.z) / PlatformTileMeters)),
                    Mathf.Max(1, Mathf.RoundToInt(Mathf.Min(size.x, size.z) / PlatformTileMeters)));
                var material = Lit("Chalkboard Platform", CoverTint, coverTexture, tiles);
                if (!_originals.ContainsKey(renderer)) _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = material;
            }
        }

        // ---- 避让区 ----

        private void CollectBlockers(Room room)
        {
            foreach (var group in new[] { RoomBuilder.CoverName, RoomBuilder.PlatformsName, RoomBuilder.RampsName, RoomBuilder.WallsName })
            {
                var node = room.Root.Find(group);
                if (node == null) continue;
                foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
                {
                    if (renderer == null) continue;
                    var bounds = renderer.bounds;
                    var a = LocalXZ(new Vector3(bounds.min.x, bounds.min.y, bounds.min.z));
                    var b = LocalXZ(new Vector3(bounds.max.x, bounds.max.y, bounds.max.z));
                    _boxes.Add(new Aabb
                    {
                        Min = new Vector2(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y)),
                        Max = new Vector2(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)),
                    });
                }
            }
        }

        private void CollectClearances(Room room)
        {
            foreach (var door in room.Doors) AddCircle(LocalXZ(door.Position), 3.5f);
            AddCircle(LocalXZ(room.PlayerSpawn), 3.2f);
            AddCircle(LocalXZ(room.RewardSpot), 2.8f);
            foreach (var spawn in room.EnemySpawns) AddCircle(LocalXZ(spawn.Position), 2.6f);
        }

        private void AddCircle(Vector2 center, float radius)
        {
            _circles.Add(new Circle { Center = center, Radius = radius });
        }

        private Vector2 LocalXZ(Vector3 world)
        {
            var local = _root.InverseTransformPoint(world);
            return new Vector2(local.x, local.z);
        }

        private bool TryFindSpot(System.Random random, float halfX, float halfZ, float margin, float pad, out Vector2 point)
        {
            var spanX = Mathf.Max(0.5f, halfX - margin);
            var spanZ = Mathf.Max(0.5f, halfZ - margin);
            for (var attempt = 0; attempt < 300; attempt++)
            {
                var x = ((float)random.NextDouble() * 2f - 1f) * spanX;
                var z = ((float)random.NextDouble() * 2f - 1f) * spanZ;
                var candidate = new Vector2(x, z);
                if (!Blocked(candidate, pad))
                {
                    point = candidate;
                    return true;
                }
            }
            point = default;
            return false;
        }

        private bool Blocked(Vector2 point, float pad)
        {
            foreach (var box in _boxes)
            {
                var dx = Mathf.Max(Mathf.Max(box.Min.x - point.x, point.x - box.Max.x), 0f);
                var dz = Mathf.Max(Mathf.Max(box.Min.y - point.y, point.y - box.Max.y), 0f);
                if (dx * dx + dz * dz < pad * pad) return true;
            }
            foreach (var circle in _circles)
            {
                var dx = point.x - circle.Center.x;
                var dz = point.y - circle.Center.y;
                var radius = circle.Radius + pad;
                if (dx * dx + dz * dz < radius * radius) return true;
            }
            return false;
        }

        private bool DoorBlocks(int side, float u, float halfX, float halfZ, float clear)
        {
            foreach (var door in _room.Doors)
            {
                var local = LocalXZ(door.Position);
                if (side == 0 && Mathf.Abs(local.y + halfZ) < 0.5f && Mathf.Abs(u - local.x) < clear) return true;
                if (side == 1 && Mathf.Abs(local.y - halfZ) < 0.5f && Mathf.Abs(u - local.x) < clear) return true;
                if (side == 2 && Mathf.Abs(local.x + halfX) < 0.5f && Mathf.Abs(u - local.y) < clear) return true;
                if (side == 3 && Mathf.Abs(local.x - halfX) < 0.5f && Mathf.Abs(u - local.y) < clear) return true;
            }
            return false;
        }

        // ---- 涂鸦几何 ----

        private static Vector3[] TransformGround(Vector2[] polyline, Vector2 center, float yawDegrees, float size, float y)
        {
            var radians = yawDegrees * Mathf.Deg2Rad;
            var cos = Mathf.Cos(radians);
            var sin = Mathf.Sin(radians);
            var points = new Vector3[polyline.Length];
            for (var i = 0; i < polyline.Length; i++)
            {
                var lx = polyline[i].x * size;
                var lz = polyline[i].y * size;
                points[i] = new Vector3(center.x + lx * cos + lz * sin, y, center.y - lx * sin + lz * cos);
            }
            return points;
        }

        private static void AddRibbon(RibbonBatch batch, Vector3[] points, Vector3 normal, float width)
        {
            var count = points.Length;
            if (count < 2) return;
            var half = width * 0.5f;
            var sides = new Vector3[count];
            for (var i = 0; i < count; i++)
            {
                Vector3 direction;
                if (i == 0) direction = points[1] - points[0];
                else if (i == count - 1) direction = points[count - 1] - points[count - 2];
                else direction = (points[i + 1] - points[i]).normalized + (points[i] - points[i - 1]).normalized;
                if (direction.sqrMagnitude < 1e-8f)
                {
                    direction = i + 1 < count ? points[i + 1] - points[i] : points[i] - points[i - 1];
                }
                direction.Normalize();
                sides[i] = Vector3.Cross(normal, direction).normalized * half;
            }
            var baseIndex = batch.Vertices.Count;
            for (var i = 0; i < count; i++)
            {
                batch.Vertices.Add(points[i] - sides[i]);
                batch.Vertices.Add(points[i] + sides[i]);
            }
            for (var i = 0; i < count - 1; i++)
            {
                var a = baseIndex + i * 2;
                var b = a + 1;
                var c = a + 2;
                var d = a + 3;
                batch.Triangles.Add(a); batch.Triangles.Add(c); batch.Triangles.Add(b);
                batch.Triangles.Add(b); batch.Triangles.Add(c); batch.Triangles.Add(d);
            }
        }

        private static void AddQuad(QuadBatch batch, Vector2 center, float size, float yawDegrees, float y)
        {
            var radians = yawDegrees * Mathf.Deg2Rad;
            var cos = Mathf.Cos(radians) * size * 0.5f;
            var sin = Mathf.Sin(radians) * size * 0.5f;
            var baseIndex = batch.Vertices.Count;
            batch.Vertices.Add(new Vector3(center.x - cos + sin, y, center.y - sin - cos));
            batch.Vertices.Add(new Vector3(center.x + cos + sin, y, center.y + sin - cos));
            batch.Vertices.Add(new Vector3(center.x + cos - sin, y, center.y + sin + cos));
            batch.Vertices.Add(new Vector3(center.x - cos - sin, y, center.y - sin + cos));
            batch.Uvs.Add(new Vector2(0f, 0f));
            batch.Uvs.Add(new Vector2(1f, 0f));
            batch.Uvs.Add(new Vector2(1f, 1f));
            batch.Uvs.Add(new Vector2(0f, 1f));
            batch.Triangles.Add(baseIndex); batch.Triangles.Add(baseIndex + 1); batch.Triangles.Add(baseIndex + 2);
            batch.Triangles.Add(baseIndex); batch.Triangles.Add(baseIndex + 2); batch.Triangles.Add(baseIndex + 3);
        }

        private void BuildMarks()
        {
            foreach (var batch in _chalkBatches)
            {
                if (batch.Vertices.Count == 0) continue;
                var mesh = new Mesh { name = "Chalkboard " + batch.Name };
                mesh.SetVertices(batch.Vertices);
                mesh.SetTriangles(batch.Triangles, 0);
                mesh.RecalculateBounds();
                _owned.Add(mesh);
                var item = new GameObject(batch.Name);
                item.transform.SetParent(_root, false);
                item.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = item.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = batch.Material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private void BuildEraserMarks(Material material)
        {
            if (_eraserBatch.Vertices.Count == 0) return;
            var mesh = new Mesh { name = "Chalkboard Eraser Marks" };
            mesh.SetVertices(_eraserBatch.Vertices);
            mesh.SetUVs(0, _eraserBatch.Uvs);
            mesh.SetTriangles(_eraserBatch.Triangles, 0);
            mesh.RecalculateBounds();
            _owned.Add(mesh);
            var item = new GameObject("Eraser Marks");
            item.transform.SetParent(_root, false);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>十种板面涂鸦,坐标归一到 [-1, 1] 的若干条折线;闭合图形首尾点相同。</summary>
        private static List<Vector2[]> Shape(int kind, System.Random random)
        {
            var lines = new List<Vector2[]>();
            switch (kind)
            {
                case 0:
                {
                    var points = new Vector2[11];
                    for (var i = 0; i <= 10; i++)
                    {
                        var angle = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                        var radius = i % 2 == 0 ? 1f : 0.42f;
                        points[i] = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                    }
                    lines.Add(points);
                    break;
                }
                case 1:
                {
                    var points = new Vector2[29];
                    var wobble = 0.92f + 0.08f * (float)random.NextDouble();
                    for (var i = 0; i <= 28; i++)
                    {
                        var angle = i / 28f * Mathf.PI * 2f;
                        points[i] = new Vector2(Mathf.Cos(angle) * wobble, Mathf.Sin(angle) * wobble);
                    }
                    lines.Add(points);
                    break;
                }
                case 2:
                    lines.Add(Poly(0f, 1f, -0.9f, -0.75f, 0.9f, -0.75f, 0f, 1f));
                    break;
                case 3:
                    lines.Add(Poly(-0.75f, -0.8f, -0.75f, 0.8f));
                    lines.Add(Poly(-0.25f, -0.8f, -0.25f, 0.8f));
                    lines.Add(Poly(0.25f, -0.8f, 0.25f, 0.8f));
                    lines.Add(Poly(0.75f, -0.8f, 0.75f, 0.8f));
                    lines.Add(Poly(-0.85f, -0.55f, 0.85f, 0.55f));
                    break;
                case 4:
                    lines.Add(Poly(-0.9f, 0f, 0.85f, 0f));
                    lines.Add(Poly(0.85f, 0f, 0.35f, 0.45f));
                    lines.Add(Poly(0.85f, 0f, 0.35f, -0.45f));
                    break;
                case 5:
                    lines.Add(Poly(-0.75f, -0.75f, 0.75f, 0.75f));
                    lines.Add(Poly(-0.75f, 0.75f, 0.75f, -0.75f));
                    break;
                case 6:
                {
                    var points = new Vector2[25];
                    for (var i = 0; i < 25; i++)
                    {
                        var x = -1f + i / 24f * 2f;
                        points[i] = new Vector2(x, Mathf.Sin(x * Mathf.PI * 2f) * 0.38f);
                    }
                    lines.Add(points);
                    break;
                }
                case 7:
                {
                    var points = new Vector2[41];
                    for (var i = 0; i <= 40; i++)
                    {
                        var angle = i / 40f * Mathf.PI * 5f;
                        var radius = 0.08f + 0.88f * (i / 40f);
                        points[i] = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                    }
                    lines.Add(points);
                    break;
                }
                case 8:
                    lines.Add(Poly(-0.85f, -0.55f, -0.85f, 0.55f));
                    lines.Add(Poly(-0.58f, 0f, -0.18f, 0f));
                    lines.Add(Poly(-0.38f, -0.2f, -0.38f, 0.2f));
                    lines.Add(Poly(0.03f, -0.55f, 0.03f, 0.55f));
                    lines.Add(Poly(0.28f, 0.14f, 0.68f, 0.14f));
                    lines.Add(Poly(0.28f, -0.14f, 0.68f, -0.14f));
                    lines.Add(Poly(0.76f, 0.35f, 0.98f, 0.35f, 0.76f, -0.35f, 0.98f, -0.35f));
                    break;
                default:
                    lines.Add(Poly(-0.35f, -0.9f, -0.35f, 0.9f));
                    lines.Add(Poly(0.35f, -0.9f, 0.35f, 0.9f));
                    lines.Add(Poly(-0.9f, -0.35f, 0.9f, -0.35f));
                    lines.Add(Poly(-0.9f, 0.35f, 0.9f, 0.35f));
                    lines.Add(Poly(-0.82f, -0.82f, -0.43f, -0.43f));
                    lines.Add(Poly(-0.82f, -0.43f, -0.43f, -0.82f));
                    lines.Add(Ring(0.62f, 0.62f, 0.17f, 12));
                    break;
            }
            return lines;
        }

        private static Vector2[] Poly(params float[] xy)
        {
            var points = new Vector2[xy.Length / 2];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
            }
            return points;
        }

        private static Vector2[] Ring(float cx, float cy, float radius, int segments)
        {
            var points = new Vector2[segments + 1];
            for (var i = 0; i <= segments; i++)
            {
                var angle = i / (float)segments * Mathf.PI * 2f;
                points[i] = new Vector2(cx + Mathf.Cos(angle) * radius, cy + Mathf.Sin(angle) * radius);
            }
            return points;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_sky != null && RenderSettings.skybox == _sky) RenderSettings.skybox = _oldSky;
            if (RenderSettings.sun != null && _sunObject != null && RenderSettings.sun == _sunObject.GetComponent<Light>())
            {
                RenderSettings.sun = _oldSun;
            }
            if (_sunObject != null)
            {
                RoomObjects.Destroy(_sunObject);
                _sunObject = null;
            }
            RenderSettings.ambientMode = _oldAmbientMode;
            RenderSettings.ambientSkyColor = _oldAmbientSky;
            RenderSettings.ambientEquatorColor = _oldAmbientEquator;
            RenderSettings.ambientGroundColor = _oldAmbientGround;
            RenderSettings.fog = _oldFog;
            foreach (var pair in _originals)
            {
                if (pair.Key != null) pair.Key.sharedMaterial = pair.Value;
            }
            _originals.Clear();
            if (_root != null)
            {
                _root.gameObject.SetActive(false);
                RoomObjects.Destroy(_root.gameObject);
            }
            foreach (var asset in _owned)
            {
                RoomObjects.Destroy(asset);
            }
            _owned.Clear();
            _chalkBatches.Clear();
            _eraserBatch.Vertices.Clear();
            _eraserBatch.Uvs.Clear();
            _eraserBatch.Triangles.Clear();
            _boxes.Clear();
            _circles.Clear();
        }
    }
}
