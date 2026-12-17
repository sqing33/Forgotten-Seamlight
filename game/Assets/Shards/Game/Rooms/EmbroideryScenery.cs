using System;
using System.Collections.Generic;
using Shards.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 刺绣织锦世界的场景美术：丝线针脚与织物纹理、饱和的丝线色块、锁边收口。
    /// 先接管房间几何材质(地面/围墙/掩体/平台/坡道)：贴图按房间实际尺寸平铺，放大后线格密度不变；
    /// 再按场地面积与周长撒布装饰(绣架、染缸、织机经线帘、晾架、线轴与锁边布幅)，不写固定数量与坐标表。
    /// 装饰只作观赏，不带碰撞体、不参与导航；种子取自模板 id，同图必同画。
    /// </summary>
    internal sealed class EmbroideryScenery : IDisposable
    {
        // ---- 丝线色表 ----
        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private static readonly Color GroundLinen = Rgb(150, 112, 86);
        private static readonly Color WallLacquer = Rgb(176, 68, 54);
        private static readonly Color PlatformGold = Rgb(206, 164, 92);
        private static readonly Color RampLinen = Rgb(170, 128, 86);
        private static readonly Color ThreadDark = Rgb(62, 42, 50);
        private static readonly Color ThreadCream = Rgb(244, 226, 190);
        private static readonly Color WoodDark = Rgb(92, 60, 44);
        private static readonly Color VatClay = Rgb(120, 74, 58);

        // 饱和的丝线色块：掩体顶面、布幅与线轴轮换取用。
        private static readonly Color[] SilkBlocks =
        {
            Rgb(204, 52, 72),
            Rgb(56, 92, 172),
            Rgb(40, 146, 108),
            Rgb(232, 160, 48),
            Rgb(124, 70, 166),
            Rgb(220, 96, 52),
        };

        // 天空与环境(走与黏土世界同一条水彩天空着色器路径)。
        private static readonly Color Zenith = Rgb(250, 230, 208);
        private static readonly Color Horizon = Rgb(238, 190, 154);
        private static readonly Color GroundSky = Rgb(200, 152, 122);
        private static readonly Color Cloud = Rgb(255, 246, 232);
        private static readonly Color CloudShade = Rgb(234, 198, 174);
        private static readonly Color SunTint = Rgb(255, 240, 218);
        private const float SunIntensity = 1.12f;
        private static readonly Vector3 SunEuler = new Vector3(46f, -38f, 0f);
        private static readonly Color AmbientSky = Rgb(228, 212, 194);
        private static readonly Color AmbientEquator = Rgb(208, 182, 152);
        private static readonly Color AmbientGround = Rgb(160, 128, 100);

        /// <summary>正交镜头(无天空盒)的清屏底色。</summary>
        public static readonly Color Background = Rgb(212, 182, 148);

        /// <summary>一张贴图在世界里覆盖多少米：按这个密度平铺，放大后线格不会被拉粗。</summary>
        private const float ThreadTileMeters = 4f;

        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly Dictionary<string, Material> _decoCache = new Dictionary<string, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly List<GameObject> _decoObjects = new List<GameObject>();
        private readonly List<Vector3> _interiorLocal = new List<Vector3>();
        private readonly Material _oldSky = RenderSettings.skybox;
        private Material _sky;
        private readonly Texture2D _weave;
        private readonly Texture2D _stitch;
        private readonly Texture2D _brocade;
        private Material _groundTemplate;
        private Light _oldSun;
        private GameObject _sunObject;
        private AmbientMode _oldAmbientMode;
        private Color _oldAmbientSky;
        private Color _oldAmbientEquator;
        private Color _oldAmbientGround;
        private bool _oldFog;
        private GameObject _root;
        private System.Random _random;
        private string _kind = string.Empty;
        private bool _disposed;
        private readonly RoomLayout _layout;

        /// <summary>已撒出的装饰件数(测试用来核对按面积/周长增长)。</summary>
        public int DecorationCount { get; private set; }

        /// <summary>已盖过锁边布幅的掩体数。</summary>
        public int CoverDressed { get; private set; }

        /// <summary>墙边长条装饰(绣架/线轴架/晾架)的数量。</summary>
        public int WallBandCount { get; private set; }

        /// <summary>中场布景件数(按面积铺开,不截断)。</summary>
        public int InteriorPieceCount { get; private set; }

        /// <summary>复用核心层中场簇摆出的装饰件数。</summary>
        public int ClusterDressingCount { get; private set; }

        /// <summary>地面散布线轴的数量(按面积铺开,不截断)。</summary>
        public int SpoolCount { get; private set; }

        /// <summary>中场布景在房间局部坐标里的落点(原点为房间中心),供测试核对近景覆盖。</summary>
        public IReadOnlyList<Vector3> InteriorPositions => _interiorLocal;

        /// <summary>地面织纹的平铺次数(横向, 进深)。</summary>
        public Vector2 GroundTiling { get; private set; }

        /// <summary>每张织纹贴图覆盖的米数。</summary>
        public static float ThreadTileSize => ThreadTileMeters;

        public EmbroideryScenery(Room room, RoomLayout layout = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _layout = layout;
            var seed = StableSeed(room.TemplateId);
            _random = new System.Random(seed);
            _kind = room.TemplateId ?? string.Empty;

            _weave = EmbroideryTextures.Weave(seed);
            _stitch = EmbroideryTextures.Stitch(seed + 1);
            _brocade = EmbroideryTextures.Brocade(seed + 2);
            _owned.Add(_weave);
            _owned.Add(_stitch);
            _owned.Add(_brocade);

            var ground = room.Root.Find(RoomBuilder.GroundName);
            if (ground != null)
            {
                var renderer = ground.GetComponent<MeshRenderer>();
                if (renderer != null) _groundTemplate = renderer.sharedMaterial;
            }

            _root = new GameObject("Embroidery Dressing");
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;

            var size = room.Bounds.size;
            DressGeometry(room, size);
            InstallEnvironment();
            BuildDecorations(room, size);
        }

        /// <summary>透视镜头画天空盒，正交镜头退回清屏底色。</summary>
        public static void ConfigureCamera(Camera camera)
        {
            if (camera == null) return;
            camera.clearFlags = camera.orthographic ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
            camera.backgroundColor = Background;
        }

        // ---- 几何材质接管 ----

        private static float ScaleOf(Room room) => room != null && room.ScaleFactor > 1f ? room.ScaleFactor : 1f;

        private void DressGeometry(Room room, Vector3 size)
        {
            // 地面：基础织纹张数按房间水平比例放大(核心层换算口径)，×5 后仍是同一线格密度。
            var scale = ScaleOf(room);
            var baseTilesX = Mathf.Max(1f, Mathf.Round(size.x / (ThreadTileMeters * scale)));
            var baseTilesZ = Mathf.Max(1f, Mathf.Round(size.z / (ThreadTileMeters * scale)));
            var tilesX = RoomScaleDensity.TextureTiles(baseTilesX, scale);
            var tilesZ = RoomScaleDensity.TextureTiles(baseTilesZ, scale);
            GroundTiling = new Vector2(tilesX, tilesZ);
            DressGroup(room, RoomBuilder.GroundName, (i, r) => Cloth("Embroidery Ground", GroundLinen, _weave, tilesX, tilesZ, 0.28f));
            DressGroup(room, RoomBuilder.PerimeterName, (i, r) =>
            {
                var b = r.bounds.size;
                var tiles = Mathf.Max(1f, Mathf.Round(Mathf.Max(b.x, b.z) / ThreadTileMeters));
                return Cloth("Embroidery Perimeter " + i, WallLacquer, _weave, tiles, tiles, 0.3f);
            });
            DressGroup(room, RoomBuilder.WallsName, (i, r) =>
            {
                var tiles = TilesFor(r);
                return Cloth("Embroidery Wall " + i, WoodDark, _weave, tiles, tiles, 0.25f);
            });
            DressGroup(room, RoomBuilder.CoverName, (i, r) =>
            {
                var tiles = TilesFor(r);
                return Cloth("Embroidery Cover " + i, SilkBlocks[i % SilkBlocks.Length], _stitch, tiles, tiles, 0.42f);
            });
            DressGroup(room, RoomBuilder.PlatformsName, (i, r) =>
            {
                var tiles = TilesFor(r);
                return Cloth("Embroidery Platform " + i, PlatformGold, _brocade, tiles, tiles, 0.36f);
            });
            DressGroup(room, RoomBuilder.RampsName, (i, r) =>
            {
                var tiles = TilesFor(r);
                return Cloth("Embroidery Ramp " + i, RampLinen, _weave, tiles, tiles, 0.3f);
            });
        }

        private static float TilesFor(Renderer renderer)
        {
            var b = renderer != null ? renderer.bounds.size : Vector3.one;
            return Mathf.Max(1f, Mathf.Round(Mathf.Max(b.x, Mathf.Max(b.z, b.y)) / ThreadTileMeters));
        }

        private void DressGroup(Room room, string group, Func<int, MeshRenderer, Material> make)
        {
            var node = room.Root.Find(group);
            if (node == null) return;
            var renderers = node.GetComponentsInChildren<MeshRenderer>();
            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (renderer == null) continue;
                if (_groundTemplate == null && renderer.sharedMaterial != null) _groundTemplate = renderer.sharedMaterial;
                if (!_originals.ContainsKey(renderer)) _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = make(i, renderer);
            }
        }

        private Material Cloth(string name, Color color, Texture texture, float tilesX, float tilesY, float smoothness)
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
                    throw new InvalidOperationException("刺绣布景无法创建材质:找不到 URP Lit 着色器,房间也没有模板材质。");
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
                }
                else
                {
                    material.mainTexture = texture;
                }
                material.mainTextureScale = new Vector2(tilesX, tilesY);
            }
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 0f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            _owned.Add(material);
            return material;
        }

        private Material Deco(string name, Color color, Texture texture = null, float tiles = 1f)
        {
            var key = name + "|" + ColorUtility.ToHtmlStringRGB(color) + "|" + tiles;
            if (_decoCache.TryGetValue(key, out var cached)) return cached;
            var material = Cloth("Embroidery Deco " + name, color, texture, tiles, tiles, 0.3f);
            _decoCache.Add(key, material);
            return material;
        }

        private Material SilkMaterial(int index, bool stitch) =>
            Deco((stitch ? "SilkStitch" : "Silk") + (index % SilkBlocks.Length), SilkBlocks[index % SilkBlocks.Length], stitch ? _stitch : null);

        private void InstallEnvironment()
        {
            _oldSun = RenderSettings.sun;
            _oldAmbientMode = RenderSettings.ambientMode;
            _oldAmbientSky = RenderSettings.ambientSkyColor;
            _oldAmbientEquator = RenderSettings.ambientEquatorColor;
            _oldAmbientGround = RenderSettings.ambientGroundColor;
            _oldFog = RenderSettings.fog;

            _sunObject = new GameObject("Embroidery Sun");
            var sun = _sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.color = SunTint;
            sun.intensity = SunIntensity;
            _sunObject.transform.rotation = Quaternion.Euler(SunEuler);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = AmbientSky;
            RenderSettings.ambientEquatorColor = AmbientEquator;
            RenderSettings.ambientGroundColor = AmbientGround;
            RenderSettings.fog = false;

            _sky = new Material(ShardsShaders.WatercolorSky) { name = "Embroidery Sky" };
            _owned.Add(_sky);
            _sky.SetTexture("_PaperNoise", _weave);
            _sky.SetColor("_ZenithColor", Zenith);
            _sky.SetColor("_HorizonColor", Horizon);
            _sky.SetColor("_GroundColor", GroundSky);
            _sky.SetColor("_CloudColor", Cloud);
            _sky.SetColor("_CloudShadeColor", CloudShade);
            RenderSettings.skybox = _sky;
        }

        // ---- 装饰：数量只来自面积与周长 ----

        private void BuildDecorations(Room room, Vector3 size)
        {
            DressWallBand(room, size);
            DressCorners(size);
            DressCoverCaps(room);
            DressLoomBodies(room);
            DressPlatformTops(room);
            DressMidfieldClusters(room, size);
            ScatterInteriorDressing(room, size);
            ScatterThreadSpools(room, size);
        }

        private void DressWallBand(Room room, Vector3 size)
        {
            var halfX = size.x * 0.5f;
            var halfZ = size.z * 0.5f;
            const float inset = 1.6f;
            // 每边基础 2 件，按周长比例随房间放大(×5 每边 10 件)，线密度不因放大而下降。
            var perSide = Mathf.Max(2, RoomScaleDensity.PerimeterCount(2, ScaleOf(room)));
            var sides = new[]
            {
                new { Start = new Vector3(0f, 0f, -halfZ + inset), Along = Vector3.right, Length = size.x, Yaw = 0f },
                new { Start = new Vector3(0f, 0f, halfZ - inset), Along = Vector3.right, Length = size.x, Yaw = 180f },
                new { Start = new Vector3(-halfX + inset, 0f, 0f), Along = Vector3.forward, Length = size.z, Yaw = 90f },
                new { Start = new Vector3(halfX - inset, 0f, 0f), Along = Vector3.forward, Length = size.z, Yaw = -90f },
            };
            foreach (var side in sides)
            {
                var count = perSide;
                var margin = Mathf.Min(9f, side.Length * 0.12f);
                var span = Mathf.Max(0f, side.Length - margin * 2f);
                for (var i = 0; i < count; i++)
                {
                    var t = count == 1 ? 0.5f : (i + 0.5f) / count;
                    var pos = side.Start + side.Along * ((t - 0.5f) * span);
                    if (NearDoor(room, pos, 6f)) continue;
                    var group = Group("Wall Decor", _root.transform, pos, side.Yaw);
                    if (_kind.Contains("loom-workshop")) BuildSpoolRack(group, i);
                    else if (_kind.Contains("drying-yard")) BuildDryingRack(group, i);
                    else BuildEmbroideryFrame(group, i);
                    WallBandCount++;
                }
            }
        }

        private void DressCorners(Vector3 size)
        {
            var halfX = size.x * 0.5f;
            var halfZ = size.z * 0.5f;
            var inset = Mathf.Max(4f, Mathf.Min(6f, Mathf.Min(size.x, size.z) * 0.05f));
            var corners = new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(-1f, 1f), new Vector2(1f, 1f) };
            for (var i = 0; i < corners.Length; i++)
            {
                var pos = new Vector3(corners[i].x * (halfX - inset), 0f, corners[i].y * (halfZ - inset));
                var group = Group("Corner Decor", _root.transform, pos, 0f);
                if (_kind.Contains("loom-workshop")) BuildSpoolTower(group, i);
                else if (_kind.Contains("drying-yard")) BuildClothPile(group, i);
                else BuildDyeVat(group, i);
            }
        }

        private void DressCoverCaps(Room room)
        {
            var node = room.Root.Find(RoomBuilder.CoverName);
            if (node == null) return;
            var index = 0;
            foreach (Transform block in node)
            {
                if (block.GetComponent<MeshRenderer>() == null) continue;
                var s = block.localScale;
                var c = block.localPosition;
                var top = c.y + s.y * 0.5f;
                var group = Group("Cover Cap", _root.transform, new Vector3(c.x, 0f, c.z), block.localEulerAngles.y);
                var cloth = SilkMaterial(index, true);
                var strip = Deco("ThreadDark", ThreadDark);
                var line = Deco("ThreadCream", ThreadCream);
                Part(group, "Cap Cloth", PrimitiveType.Cube, new Vector3(0f, top + 0.05f, 0f), new Vector3(s.x * 0.9f, 0.08f, s.z * 0.9f), cloth);
                Part(group, "Cap Hem N", PrimitiveType.Cube, new Vector3(0f, top + 0.07f, s.z * 0.5f - 0.06f), new Vector3(s.x * 0.96f, 0.14f, 0.2f), strip);
                Part(group, "Cap Hem S", PrimitiveType.Cube, new Vector3(0f, top + 0.07f, -(s.z * 0.5f - 0.06f)), new Vector3(s.x * 0.96f, 0.14f, 0.2f), strip);
                Part(group, "Cap Hem W", PrimitiveType.Cube, new Vector3(-(s.x * 0.5f - 0.06f), top + 0.07f, 0f), new Vector3(0.2f, 0.14f, s.z * 0.96f), strip);
                Part(group, "Cap Hem E", PrimitiveType.Cube, new Vector3(s.x * 0.5f - 0.06f, top + 0.07f, 0f), new Vector3(0.2f, 0.14f, s.z * 0.96f), strip);
                Part(group, "Cap Stitch A", PrimitiveType.Cube, new Vector3(0f, top + 0.1f, s.z * 0.2f), new Vector3(s.x * 0.78f, 0.03f, 0.12f), line);
                Part(group, "Cap Stitch B", PrimitiveType.Cube, new Vector3(0f, top + 0.1f, -s.z * 0.2f), new Vector3(s.x * 0.78f, 0.03f, 0.12f), line);
                CoverDressed++;
                index++;
            }
        }

        private void DressLoomBodies(Room room)
        {
            if (!_kind.Contains("loom-workshop")) return;
            var node = room.Root.Find(RoomBuilder.WallsName);
            if (node == null) return;
            var index = 0;
            foreach (Transform block in node)
            {
                if (block.GetComponent<MeshRenderer>() == null) continue;
                var s = block.localScale;
                var c = block.localPosition;
                var top = c.y + s.y * 0.5f;
                var group = Group("Loom Dressing", _root.transform, new Vector3(c.x, 0f, c.z), block.localEulerAngles.y);
                var timber = Deco("Wood", WoodDark);
                var strip = Deco("ThreadDark", ThreadDark);
                var cloth = SilkMaterial(index, true);
                Part(group, "Loom Beam", PrimitiveType.Cube, new Vector3(0f, top + 0.12f, 0f), new Vector3(s.x + 0.3f, 0.24f, s.z + 0.3f), timber);
                var height = s.y * 0.55f;
                if (s.x >= s.z)
                {
                    AddLoomCurtain(group, cloth, strip, new Vector3(0f, 0f, s.z * 0.5f + 0.05f), s.x * 0.82f, height, top, alongX: true);
                    AddLoomCurtain(group, cloth, strip, new Vector3(0f, 0f, -(s.z * 0.5f + 0.05f)), s.x * 0.82f, height, top, alongX: true);
                }
                else
                {
                    AddLoomCurtain(group, cloth, strip, new Vector3(s.x * 0.5f + 0.05f, 0f, 0f), s.z * 0.82f, height, top, alongX: false);
                    AddLoomCurtain(group, cloth, strip, new Vector3(-(s.x * 0.5f + 0.05f), 0f, 0f), s.z * 0.82f, height, top, alongX: false);
                }
                index++;
            }
        }

        private void AddLoomCurtain(Transform parent, Material cloth, Material strip, Vector3 offset, float width, float height, float top, bool alongX)
        {
            var panel = Group("Loom Curtain", parent, offset);
            var centerY = top - height * 0.5f - 0.1f;
            if (alongX)
            {
                Part(panel, "Warp Cloth", PrimitiveType.Cube, new Vector3(0f, centerY, 0f), new Vector3(width, height, 0.07f), cloth);
                Part(panel, "Warp Hem T", PrimitiveType.Cube, new Vector3(0f, top - 0.12f, 0f), new Vector3(width + 0.1f, 0.14f, 0.11f), strip);
                Part(panel, "Warp Hem B", PrimitiveType.Cube, new Vector3(0f, top - height - 0.08f, 0f), new Vector3(width + 0.1f, 0.14f, 0.11f), strip);
            }
            else
            {
                Part(panel, "Warp Cloth", PrimitiveType.Cube, new Vector3(0f, centerY, 0f), new Vector3(0.07f, height, width), cloth);
                Part(panel, "Warp Hem T", PrimitiveType.Cube, new Vector3(0f, top - 0.12f, 0f), new Vector3(0.11f, 0.14f, width + 0.1f), strip);
                Part(panel, "Warp Hem B", PrimitiveType.Cube, new Vector3(0f, top - height - 0.08f, 0f), new Vector3(0.11f, 0.14f, width + 0.1f), strip);
            }
        }

        private void DressPlatformTops(Room room)
        {
            var node = room.Root.Find(RoomBuilder.PlatformsName);
            if (node == null) return;
            var index = 0;
            foreach (Transform block in node)
            {
                if (block.GetComponent<MeshRenderer>() == null) continue;
                var s = block.localScale;
                var c = block.localPosition;
                var top = c.y + s.y * 0.5f;
                var group = Group("Platform Top", _root.transform, new Vector3(c.x, 0f, c.z), block.localEulerAngles.y);
                var tiles = Mathf.Max(1f, Mathf.Round(Mathf.Max(s.x, s.z) / (ThreadTileMeters * 1.5f)));
                var woven = Cloth("Embroidery Woven " + index, PlatformGold, _brocade, tiles, tiles, 0.36f);
                var strip = Deco("ThreadDark", ThreadDark);
                var medallion = SilkMaterial(index + 1, false);
                var side = Mathf.Min(s.x, s.z);
                Part(group, "Woven Top", PrimitiveType.Cube, new Vector3(0f, top + 0.04f, 0f), new Vector3(s.x * 0.92f, 0.07f, s.z * 0.92f), woven);
                Part(group, "Woven Hem N", PrimitiveType.Cube, new Vector3(0f, top + 0.06f, s.z * 0.46f - 0.08f), new Vector3(s.x * 0.94f, 0.12f, 0.22f), strip);
                Part(group, "Woven Hem S", PrimitiveType.Cube, new Vector3(0f, top + 0.06f, -(s.z * 0.46f - 0.08f)), new Vector3(s.x * 0.94f, 0.12f, 0.22f), strip);
                Part(group, "Woven Hem W", PrimitiveType.Cube, new Vector3(-(s.x * 0.46f - 0.08f), top + 0.06f, 0f), new Vector3(0.22f, 0.12f, s.z * 0.94f), strip);
                Part(group, "Woven Hem E", PrimitiveType.Cube, new Vector3(s.x * 0.46f - 0.08f, top + 0.06f, 0f), new Vector3(0.22f, 0.12f, s.z * 0.94f), strip);
                Part(group, "Woven Medallion", PrimitiveType.Cube, new Vector3(0f, top + 0.085f, 0f), new Vector3(side * 0.34f, 0.05f, side * 0.34f), medallion, 45f);
                index++;
            }
        }

        /// <summary>
        /// 复用核心层按面积生成的中场簇(<see cref="RoomLayout.MidfieldClusters"/>)：每簇在簇心或四周空地上摆一件本模板的大件，
        /// 让放大后的中场装饰与掩体簇落在同一批点位。簇只在场心区域，近场覆盖仍由网格铺开补足。
        /// </summary>
        private void DressMidfieldClusters(Room room, Vector3 size)
        {
            if (_layout == null || _layout.MidfieldClusters == null || _layout.MidfieldClusters.Count == 0) return;
            var halfX = size.x * 0.5f;
            var halfZ = size.z * 0.5f;
            var offsets = new[]
            {
                Vector2.zero,
                new Vector2(3.2f, 0f), new Vector2(-3.2f, 0f),
                new Vector2(0f, 3.2f), new Vector2(0f, -3.2f),
            };
            foreach (var cluster in _layout.MidfieldClusters)
            {
                var placed = false;
                var at = Vector3.zero;
                foreach (var offset in offsets)
                {
                    var point = cluster + offset;
                    if (Mathf.Abs(point.x) > halfX - 4f || Mathf.Abs(point.y) > halfZ - 4f) continue;
                    var pos = new Vector3(point.x, 0f, point.y);
                    if (!ClearForDressing(room, pos, 2.4f, 5f, 4f)) continue;
                    if (NearInterior(pos, 4.5f)) continue;
                    at = pos;
                    placed = true;
                    break;
                }
                if (!placed) continue;
                var yaw = (float)_random.NextDouble() * 360f;
                var group = Group("Midfield Cluster Dressing", _root.transform, at, yaw);
                if (_kind.Contains("loom-workshop")) BuildSpoolTower(group, ClusterDressingCount);
                else if (_kind.Contains("drying-yard")) BuildDryingRack(group, ClusterDressingCount);
                else BuildEmbroideryFrame(group, ClusterDressingCount);
                _interiorLocal.Add(at);
                InteriorPieceCount++;
                ClusterDressingCount++;
            }
        }

        /// <summary>
        /// 中场布景：按场地面积把绣架/线轴塔/晾架铺满整间房(含中场与出生点附近)。
        /// 用分层抖动网格落点，数量走 RoomScaleDensity.FromArea(每 1000 平方米一件)，不设会截断 ×5 需求的上限。
        /// </summary>
        private void ScatterInteriorDressing(Room room, Vector3 size)
        {
            var desired = Mathf.Max(2, RoomScaleDensity.FromArea(1f / 1000f, new Vector2(size.x, size.z)));
            var aspect = size.x / Mathf.Max(1f, size.z);
            var cols = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(desired * aspect)));
            var rows = Mathf.Max(1, Mathf.CeilToInt((float)desired / cols));
            var cellX = size.x / cols;
            var cellZ = size.z / rows;
            for (var r = 0; r < rows; r++)
            {
                for (var c = 0; c < cols; c++)
                {
                    var pos = Vector3.zero;
                    var ok = false;
                    for (var attempt = 0; attempt < 6 && !ok; attempt++)
                    {
                        var jitterX = ((float)_random.NextDouble() - 0.5f) * cellX * 0.5f;
                        var jitterZ = ((float)_random.NextDouble() - 0.5f) * cellZ * 0.5f;
                        pos = new Vector3(
                            -size.x * 0.5f + (c + 0.5f) * cellX + jitterX,
                            0f,
                            -size.z * 0.5f + (r + 0.5f) * cellZ + jitterZ);
                        ok = ClearForDressing(room, pos, 4f, 5f, 4f) && !NearInterior(pos, 6f);
                    }
                    if (!ok) continue;
                    var yaw = (float)_random.NextDouble() * 360f;
                    var group = Group("Interior Dressing", _root.transform, pos, yaw);
                    if (_kind.Contains("loom-workshop")) BuildSpoolTower(group, InteriorPieceCount);
                    else if (_kind.Contains("drying-yard")) BuildDryingRack(group, InteriorPieceCount);
                    else BuildEmbroideryFrame(group, InteriorPieceCount);
                    _interiorLocal.Add(pos);
                    InteriorPieceCount++;
                }
            }
        }

        private bool NearInterior(Vector3 local, float distance)
        {
            for (var i = 0; i < _interiorLocal.Count; i++)
            {
                if (Planar(_interiorLocal[i], local) < distance) return true;
            }
            return false;
        }

        private void ScatterThreadSpools(Room room, Vector3 size)
        {
            // 密度恒定：每 600 平方米一件(核心层面积密度口径)；×5 时庭院/晾晒场 53 件、织机工坊 59 件，不设低上限截断。
            var count = Mathf.Max(2, RoomScaleDensity.FromArea(1f / 600f, new Vector2(size.x, size.z)));
            var placed = 0;
            var attempts = 0;
            while (placed < count && attempts++ < count * 40)
            {
                var x = ((float)_random.NextDouble() - 0.5f) * Mathf.Max(1f, size.x - 12f);
                var z = ((float)_random.NextDouble() - 0.5f) * Mathf.Max(1f, size.z - 12f);
                var pos = new Vector3(x, 0f, z);
                if (!ClearForDressing(room, pos, 3f, 6f, 3f)) continue;
                if (NearInterior(pos, 4.5f)) continue;
                var group = Group("Thread Spool", _root.transform, pos, _random.Next(0, 360));
                var wood = Deco("Wood", WoodDark);
                Part(group, "Spool Core", PrimitiveType.Cylinder, new Vector3(0f, 0.6f, 0f), new Vector3(0.95f, 0.58f, 0.95f), SilkMaterial(placed, false));
                Part(group, "Spool Cap Top", PrimitiveType.Cylinder, new Vector3(0f, 1.2f, 0f), new Vector3(1.1f, 0.05f, 1.1f), wood);
                Part(group, "Spool Cap Base", PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f), new Vector3(1.1f, 0.05f, 1.1f), wood);
                placed++;
            }
            SpoolCount = placed;
        }

        private static bool ClearForDressing(Room room, Vector3 local, float bodyMargin, float spawnDistance, float enemyMargin)
        {
            if (NearDoor(room, local, 8f)) return false;
            if (Planar(room.PlayerSpawn - room.Origin, local) < spawnDistance) return false;
            foreach (var spawn in room.EnemySpawns)
            {
                if (Planar(spawn.Position - room.Origin, local) < enemyMargin) return false;
            }
            if (NearGroup(room, RoomBuilder.CoverName, local, bodyMargin)) return false;
            if (NearGroup(room, RoomBuilder.PlatformsName, local, bodyMargin)) return false;
            if (NearGroup(room, RoomBuilder.RampsName, local, bodyMargin)) return false;
            if (NearGroup(room, RoomBuilder.WallsName, local, bodyMargin)) return false;
            return true;
        }

        private static float Planar(Vector3 world, Vector3 local)
        {
            var dx = world.x - local.x;
            var dz = world.z - local.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static bool NearDoor(Room room, Vector3 local, float guard)
        {
            foreach (var door in room.Doors)
            {
                var world = door.Position;
                var dx = world.x - room.Origin.x - local.x;
                var dz = world.z - room.Origin.z - local.z;
                if (Mathf.Sqrt(dx * dx + dz * dz) < guard) return true;
            }
            return false;
        }

        private static bool NearGroup(Room room, string group, Vector3 local, float margin)
        {
            var node = room.Root.Find(group);
            if (node == null) return false;
            foreach (Transform block in node)
            {
                var c = block.localPosition;
                var s = block.localScale;
                var dx = Mathf.Max(Mathf.Abs(local.x - c.x) - s.x * 0.5f, 0f);
                var dz = Mathf.Max(Mathf.Abs(local.z - c.z) - s.z * 0.5f, 0f);
                if (Mathf.Sqrt(dx * dx + dz * dz) < margin) return true;
            }
            return false;
        }

        // ---- 单件装饰 ----

        private void BuildEmbroideryFrame(Transform parent, int index)
        {
            var wood = Deco("Wood", WoodDark);
            var silk = SilkMaterial(index, true);
            var strip = Deco("ThreadDark", ThreadDark);
            const float clothWidth = 2.8f;
            const float clothHeight = 1.7f;
            Part(parent, "Frame Post L", PrimitiveType.Cube, new Vector3(-1.5f, 1.35f, 0f), new Vector3(0.22f, 2.7f, 0.22f), wood);
            Part(parent, "Frame Post R", PrimitiveType.Cube, new Vector3(1.5f, 1.35f, 0f), new Vector3(0.22f, 2.7f, 0.22f), wood);
            Part(parent, "Frame Bar", PrimitiveType.Cube, new Vector3(0f, 2.76f, 0f), new Vector3(3.6f, 0.22f, 0.22f), wood);
            Part(parent, "Frame Cloth", PrimitiveType.Cube, new Vector3(0f, 1.7f, 0f), new Vector3(clothWidth, clothHeight, 0.06f), silk);
            Part(parent, "Frame Hem T", PrimitiveType.Cube, new Vector3(0f, 1.7f + clothHeight * 0.5f, 0.02f), new Vector3(clothWidth + 0.12f, 0.14f, 0.1f), strip);
            Part(parent, "Frame Hem B", PrimitiveType.Cube, new Vector3(0f, 1.7f - clothHeight * 0.5f, 0.02f), new Vector3(clothWidth + 0.12f, 0.14f, 0.1f), strip);
            Part(parent, "Frame Hem L", PrimitiveType.Cube, new Vector3(-clothWidth * 0.5f, 1.7f, 0.02f), new Vector3(0.14f, clothHeight + 0.12f, 0.1f), strip);
            Part(parent, "Frame Hem R", PrimitiveType.Cube, new Vector3(clothWidth * 0.5f, 1.7f, 0.02f), new Vector3(0.14f, clothHeight + 0.12f, 0.1f), strip);
            Part(parent, "Frame Patch", PrimitiveType.Cube, new Vector3(0f, 1.7f, -0.06f), new Vector3(0.9f, 0.9f, 0.06f), SilkMaterial(index + 2, false), 45f);
        }

        private void BuildSpoolRack(Transform parent, int index)
        {
            var wood = Deco("Wood", WoodDark);
            Part(parent, "Rack Shelf", PrimitiveType.Cube, new Vector3(0f, 1.0f, 0f), new Vector3(3.2f, 0.16f, 0.8f), wood);
            Part(parent, "Rack Leg L", PrimitiveType.Cube, new Vector3(-1.4f, 0.5f, 0f), new Vector3(0.16f, 1.0f, 0.7f), wood);
            Part(parent, "Rack Leg R", PrimitiveType.Cube, new Vector3(1.4f, 0.5f, 0f), new Vector3(0.16f, 1.0f, 0.7f), wood);
            for (var k = 0; k < 3; k++)
            {
                var x = -1.0f + k * 1.0f;
                Part(parent, "Spool", PrimitiveType.Cylinder, new Vector3(x, 1.52f, 0f), new Vector3(0.52f, 0.36f, 0.52f), SilkMaterial(index + k, false));
                Part(parent, "Spool Top", PrimitiveType.Cylinder, new Vector3(x, 1.9f, 0f), new Vector3(0.62f, 0.04f, 0.62f), wood);
            }
        }

        private void BuildDryingRack(Transform parent, int index)
        {
            var wood = Deco("Wood", WoodDark);
            var silk = SilkMaterial(index, true);
            var strip = Deco("ThreadDark", ThreadDark);
            const float clothWidth = 2.6f;
            const float clothHeight = 1.5f;
            Part(parent, "Drying Post L", PrimitiveType.Cube, new Vector3(-1.6f, 1.25f, 0f), new Vector3(0.18f, 2.5f, 0.18f), wood);
            Part(parent, "Drying Post R", PrimitiveType.Cube, new Vector3(1.6f, 1.25f, 0f), new Vector3(0.18f, 2.5f, 0.18f), wood);
            Part(parent, "Drying Bar", PrimitiveType.Cube, new Vector3(0f, 2.5f, 0f), new Vector3(3.8f, 0.16f, 0.16f), wood);
            Part(parent, "Drying Rail", PrimitiveType.Cube, new Vector3(0f, 2.0f, 0f), new Vector3(3.4f, 0.12f, 0.12f), wood);
            Part(parent, "Drying Cloth", PrimitiveType.Cube, new Vector3(0f, 1.6f, 0f), new Vector3(clothWidth, clothHeight, 0.06f), silk);
            Part(parent, "Drying Hem T", PrimitiveType.Cube, new Vector3(0f, 1.6f + clothHeight * 0.5f, 0.02f), new Vector3(clothWidth + 0.12f, 0.14f, 0.1f), strip);
            Part(parent, "Drying Hem B", PrimitiveType.Cube, new Vector3(0f, 1.6f - clothHeight * 0.5f, 0.02f), new Vector3(clothWidth + 0.12f, 0.14f, 0.1f), strip);
            Part(parent, "Drying Hem L", PrimitiveType.Cube, new Vector3(-clothWidth * 0.5f, 1.6f, 0.02f), new Vector3(0.14f, clothHeight + 0.12f, 0.1f), strip);
            Part(parent, "Drying Hem R", PrimitiveType.Cube, new Vector3(clothWidth * 0.5f, 1.6f, 0.02f), new Vector3(0.14f, clothHeight + 0.12f, 0.1f), strip);
            Part(parent, "Drying Patch", PrimitiveType.Cube, new Vector3(0f, 1.6f, -0.05f), new Vector3(0.8f, 0.8f, 0.06f), SilkMaterial(index + 3, false), 45f);
        }

        private void BuildDyeVat(Transform parent, int index)
        {
            var body = Deco("Vat Body", VatClay);
            var rim = Deco("ThreadDark", ThreadDark);
            Part(parent, "Vat Body", PrimitiveType.Cylinder, new Vector3(0f, 0.75f, 0f), new Vector3(3.0f, 0.75f, 3.0f), body);
            Part(parent, "Vat Rim", PrimitiveType.Cylinder, new Vector3(0f, 1.52f, 0f), new Vector3(3.3f, 0.1f, 3.3f), rim);
            Part(parent, "Vat Dye", PrimitiveType.Cylinder, new Vector3(0f, 1.6f, 0f), new Vector3(2.6f, 0.04f, 2.6f), SilkMaterial(index, false));
        }

        private void BuildSpoolTower(Transform parent, int index)
        {
            var wood = Deco("Wood", WoodDark);
            for (var k = 0; k < 3; k++)
            {
                var radius = 1.7f - k * 0.34f;
                Part(parent, "Tower Spool", PrimitiveType.Cylinder, new Vector3(0f, 0.6f + k * 1.2f, 0f), new Vector3(radius, 0.6f, radius), SilkMaterial(index + k, false));
                Part(parent, "Tower Cap", PrimitiveType.Cylinder, new Vector3(0f, 1.22f + k * 1.2f, 0f), new Vector3(radius + 0.12f, 0.04f, radius + 0.12f), wood);
            }
        }

        private void BuildClothPile(Transform parent, int index)
        {
            for (var k = 0; k < 3; k++)
            {
                var w = 3.4f - k * 0.4f;
                var yaw = ((index * 17 + k * 13) % 31) - 15f;
                Part(parent, "Folded Cloth", PrimitiveType.Cube, new Vector3(0f, 0.28f + k * 0.56f, 0f), new Vector3(w, 0.5f, 2.4f - k * 0.2f), SilkMaterial(index + k, true), yaw);
            }
        }

        // ---- 原语与工具 ----

        private static Transform Group(string name, Transform parent, Vector3 localPosition, float yaw = 0f)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = localPosition;
            node.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return node;
        }

        private GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 localPosition, Vector3 localScale, Material material, float yaw = 0f)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPosition;
            t.localRotation = Quaternion.Euler(0f, yaw, 0f);
            t.localScale = localScale;
            _decoObjects.Add(go);
            DecorationCount++;
            return go;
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

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (RenderSettings.skybox == _sky) RenderSettings.skybox = _oldSky;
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
            foreach (var go in _decoObjects)
            {
                if (go != null) RoomObjects.Destroy(go);
            }
            _decoObjects.Clear();
            if (_root != null)
            {
                _root.SetActive(false);
                RoomObjects.Destroy(_root);
                _root = null;
            }
            foreach (var asset in _owned)
            {
                RoomObjects.Destroy(asset);
            }
            _owned.Clear();
            _decoCache.Clear();
        }
    }
}
