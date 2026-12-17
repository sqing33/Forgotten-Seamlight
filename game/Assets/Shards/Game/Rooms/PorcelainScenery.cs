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
    /// 青花瓷世界的场景美术:钴蓝纹样画在白釉上,缠枝莲、云纹与回纹边饰,釉面有柔和高光。
    /// 只接管房间几何与装饰,战斗提示、门和角色不参与染色。
    /// 装饰全部从房间几何推导(围墙内侧面、内部墙面、掩体、平台、门位):
    /// 回纹按墙面/边长分格,缠枝莲与云纹按宽度间距铺,地面团花按面积计数;
    /// 不依赖模板专属坐标,种子取自模板 id,同图必同画。
    /// 地面釉面贴图按世界尺寸平铺(每 <see cref="GroundTileMeters"/> 米一块),放大到 ×5 后密度不变,不会变粗变糊。
    /// 数量按 <see cref="RoomScaleDensity"/> 的面积口径换算、不设固定上限;中场瓷景复用核心层
    /// <see cref="RoomLayout.MidfieldClusters"/> 的簇中心,与按面积补的掩体簇同区分布。
    /// </summary>
    internal sealed class PorcelainScenery : IDisposable
    {
        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private static readonly Color GlazeWhite = Rgb(247, 249, 252);
        private static readonly Color GlazeShade = Rgb(214, 224, 242);
        private static readonly Color GlazeShadow = Rgb(150, 170, 204);
        private static readonly Color CobaltDeep = Rgb(24, 52, 132);
        private static readonly Color CobaltMid = Rgb(52, 90, 170);
        private static readonly Color CobaltLight = Rgb(110, 144, 202);
        private static readonly Color CobaltPale = Rgb(172, 196, 228);
        private static readonly Color GlazeGlow = Rgb(238, 246, 255);

        private static readonly Color SkyZenith = Rgb(176, 204, 236);
        private static readonly Color SkyHorizon = Rgb(240, 246, 252);
        private static readonly Color SkyGround = Rgb(224, 234, 246);
        private static readonly Color SkyCloud = Rgb(255, 255, 255);
        private static readonly Color SkyCloudShade = Rgb(212, 224, 242);

        private static readonly Color SunColor = Rgb(255, 250, 242);
        private const float SunIntensity = 0.92f;
        private static readonly Vector3 SunEuler = new Vector3(48f, -32f, 0f);
        private static readonly Color AmbientSky = Rgb(220, 232, 248);
        private static readonly Color AmbientEquator = Rgb(202, 218, 240);
        private static readonly Color AmbientGround = Rgb(184, 202, 228);

        /// <summary>地面釉面贴图每块对应的世界尺寸(米):平铺次数 = 场地边长 / 这个值。</summary>
        public const float GroundTileMeters = 4f;

        /// <summary>墙面回纹分格的世界宽度(米)。</summary>
        private const float FretCellMeters = 2.2f;

        /// <summary>缠枝莲团花沿墙的间距(米)。</summary>
        private const float LotusSpacingMeters = 5f;

        /// <summary>云纹沿墙的间距(米)。</summary>
        private const float CloudSpacingMeters = 7f;

        /// <summary>地面团花每多少平方米一朵(按面积计数)。</summary>
        private const float MedallionAreaMeters = 900f;

        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly Dictionary<string, Material> _decoCache = new Dictionary<string, Material>();
        private readonly Texture2D _glazeTexture;
        private readonly Material _sky;
        private readonly Material _oldSky;
        private GameObject _sunObject;
        private Light _oldSun;
        private AmbientMode _oldAmbientMode;
        private Color _oldAmbientSky;
        private Color _oldAmbientEquator;
        private Color _oldAmbientGround;
        private bool _oldFog;
        private GameObject _root;
        private Transform _pastoral;
        private readonly Mural _mural = new Mural();
        private readonly Mural _props = new Mural();
        private readonly IReadOnlyList<Vector2> _midfieldClusters;
        private float _scale = 1f;
        private float _propHeight = 1f;
        private int _seed;
        private bool _disposed;

        /// <summary>布景生成的四边形总数(墙面纹样、地面回纹与团花、平台与掩体高光);随场地尺寸增长。</summary>
        public int QuadCount => _mural.QuadCount;

        /// <summary>地面按面积算出的团花朵数与被实际落下的朵数(避开几何体与门位后)。</summary>
        public int MedallionTarget { get; private set; }

        public int MedallionCount { get; private set; }

        /// <summary>按面积生成的中场布景件数与四边形数。</summary>
        public int PropCount { get; private set; }

        public int PropQuads => _props.QuadCount;

        /// <summary>复用核心层中场簇摆下的瓷景件数与用到的簇数;未放大房间没有中场簇,为 0。</summary>
        public int MidfieldClusterProps { get; private set; }

        public int MidfieldClustersUsed { get; private set; }

        /// <summary>出生点前方近景位实际落下的件数(不挡正前瞄准线)。</summary>
        public int NearPropCount { get; private set; }

        /// <summary>房间水平比例因子与由此得到的布景尺寸倍率(供定向用例核对装饰随比例放大)。</summary>
        public float VisualScale => _scale;

        public float PropHeightScale => _propHeight;

        public float CoverDecoScale { get; private set; }

        public float PlatformDecoScale { get; private set; }

        public float WallDecoScale { get; private set; }

        public float MedallionRadius { get; private set; }

        /// <summary>实际落下的布景最大高度/最大宽度(世界米,由生成参数记录)。</summary>
        public float PropMaxHeight { get; private set; }

        public float PropMaxWidth { get; private set; }

        public PorcelainScenery(Room room, IReadOnlyList<Vector2> midfieldClusters = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _midfieldClusters = midfieldClusters;
            SetSeed(room.TemplateId ?? "");
            // 装饰尺寸随房间水平比例一起放大:×5 房间的纹样、布景与掩体装饰保持与 ×1 相近的画面占比,不会缩成小点。
            _scale = Mathf.Max(1f, room.ScaleFactor);
            _propHeight = Mathf.Min(_scale, 2.4f);
            _glazeTexture = GlazeTile(_seed);
            _owned.Add(_glazeTexture);

            _root = new GameObject("Porcelain Scenery");
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;

            var scenery = room.Root.Find(RoomBuilder.SceneryName);
            if (scenery != null && scenery.gameObject.activeSelf)
            {
                _pastoral = scenery;
                _pastoral.gameObject.SetActive(false);
            }

            try
            {
                var ground = GlazeGround("Porcelain Ground", room.Bounds.size);
                var wall = Glaze("Wall", GlazeWhite, GlazeShade, GlazeShadow);
                var cover = Glaze("Cover", Rgb(204, 220, 244), GlazeWhite, GlazeShadow);
                var platform = Glaze("Platform", Rgb(219, 231, 248), GlazeWhite, GlazeShadow);
                var ramp = Glaze("Ramp", GlazeShade, GlazeWhite, GlazeShadow);

                Replace(room, RoomBuilder.GroundName, ground);
                Replace(room, RoomBuilder.PerimeterName, wall);
                Replace(room, RoomBuilder.WallsName, wall);
                Replace(room, RoomBuilder.CoverName, cover);
                Replace(room, RoomBuilder.PlatformsName, platform);
                Replace(room, RoomBuilder.RampsName, ramp);

                DressPerimeter(room);
                DressWalls(room);
                DressCovers(room);
                DressPlatforms(room);
                DressGround(room);
                DressProps(room);
                _mural.FlushAll(_root.transform, _owned, shadows: false);
                _props.FlushAll(_root.transform, _owned, shadows: true);

                _sky = new Material(ShardsShaders.WatercolorSky) { name = "Porcelain Sky" };
                _owned.Add(_sky);
                _oldSky = RenderSettings.skybox;
                _sky.SetTexture("_PaperNoise", _glazeTexture);
                _sky.SetColor("_ZenithColor", SkyZenith);
                _sky.SetColor("_HorizonColor", SkyHorizon);
                _sky.SetColor("_GroundColor", SkyGround);
                _sky.SetColor("_CloudColor", SkyCloud);
                _sky.SetColor("_CloudShadeColor", SkyCloudShade);
                _sky.SetFloat("_CloudCoverage", 0.34f);
                RenderSettings.skybox = _sky;

                SetupEnvironment();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // ---- 材质 ----

        private Material Glaze(string name, Color pigment, Color wash, Color shadow)
        {
            var recipe = new WatercolorRecipe
            {
                BaseColor = pigment,
                WashColor = wash,
                ColorVariation = 0.45f,
                WashScale = 6f,
                WashStrength = 0.12f,
                ShadowTint = shadow,
                PaperColor = GlazeWhite,
                PaperShow = 0.2f,
                PaperGrain = 0.06f,
                DistanceWash = 0f,
            };
            var material = recipe.CreateMaterial(_glazeTexture);
            material.name = "Porcelain " + name;
            _owned.Add(material);
            return material;
        }

        /// <summary>地面釉面:URP Lit + 程序化无缝釉纹贴图,平铺次数随场地边长增长,保持每米的贴图密度不变。</summary>
        private Material GlazeGround(string name, Vector3 size)
        {
            var tiles = new Vector2(
                Mathf.Max(1f, size.x / GroundTileMeters),
                Mathf.Max(1f, size.z / GroundTileMeters));
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
            {
                var material = new Material(shader) { name = "Porcelain " + name };
                var color = Rgb(236, 242, 251);
                material.color = color;
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
                if (material.HasProperty("_BaseMap"))
                {
                    material.EnableKeyword("_BASEMAP");
                    material.SetTexture("_BaseMap", _glazeTexture);
                }
                material.mainTextureScale = tiles;
                if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 0f);
                if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
                if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
                if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.38f);
                _owned.Add(material);
                return material;
            }
            return Glaze(name, GlazeWhite, GlazeShade, GlazeShadow);
        }

        private Material Deco(string name, Color color)
        {
            var key = name + "|" + color.r + "," + color.g + "," + color.b;
            if (_decoCache.TryGetValue(key, out var cached)) return cached;
            var recipe = new WatercolorRecipe
            {
                BaseColor = color,
                WashColor = Color.Lerp(color, GlazeShade, 0.22f),
                ColorVariation = 0.22f,
                WashScale = 3f,
                WashStrength = 0.06f,
                ShadowTint = GlazeShadow,
                PaperColor = GlazeWhite,
                PaperShow = 0.14f,
                PaperGrain = 0.04f,
                DistanceWash = 0f,
            };
            var material = recipe.CreateMaterial(_glazeTexture);
            material.name = "Porcelain Deco " + name;
            _owned.Add(material);
            _decoCache.Add(key, material);
            return material;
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

        /// <summary>程序化白釉贴图:近白底 + 淡钴蓝流釉纹,全部用整数频率的正弦,四边无缝可平铺。</summary>
        private static Texture2D GlazeTile(int seed, int size = 256)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = "Porcelain Glaze Tile",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color[size * size];
            var phase = (seed % 7) * 0.31f;
            var veinR = 126f / 255f;
            var veinG = 164f / 255f;
            var veinB = 222f / 255f;
            var baseR = GlazeWhite.r;
            var baseG = GlazeWhite.g;
            var baseB = GlazeWhite.b;
            for (var y = 0; y < size; y++)
            {
                var v = y / (float)size;
                for (var x = 0; x < size; x++)
                {
                    var u = x / (float)size;
                    var flow1 = Mathf.Sin(2f * Mathf.PI * (u * 2f + 0.32f * Mathf.Sin(2f * Mathf.PI * v) + phase));
                    var flow2 = Mathf.Sin(2f * Mathf.PI * (u * 3f - v * 2f + phase * 0.6f));
                    var flow3 = Mathf.Sin(2f * Mathf.PI * (u * 1f + v * 3f));
                    var vein = Mathf.Pow(Mathf.Abs(flow1), 12f) * 0.5f
                        + Mathf.Pow(Mathf.Abs(flow2), 18f) * 0.3f
                        + Mathf.Pow(Mathf.Abs(flow3), 16f) * 0.2f;
                    var sparkle = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (u * 5f + v * 4f + phase));
                    var shade = 0.92f + 0.06f * sparkle;
                    var mix = vein * 0.9f;
                    pixels[y * size + x] = new Color(
                        Mathf.Lerp(baseR, veinR, mix) * shade,
                        Mathf.Lerp(baseG, veinG, mix) * shade,
                        Mathf.Lerp(baseB, veinB, mix) * shade,
                        1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        // ---- 环境 ----

        private void SetupEnvironment()
        {
            _oldSun = RenderSettings.sun;
            _oldAmbientMode = RenderSettings.ambientMode;
            _oldAmbientSky = RenderSettings.ambientSkyColor;
            _oldAmbientEquator = RenderSettings.ambientEquatorColor;
            _oldAmbientGround = RenderSettings.ambientGroundColor;
            _oldFog = RenderSettings.fog;

            _sunObject = new GameObject("Porcelain Sun");
            _sunObject.transform.SetParent(_root.transform, false);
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

        // ---- 围墙:回纹底带、缠枝莲、云纹、顶部釉光 ----

        private void DressPerimeter(Room room)
        {
            var perimeter = room.Root.Find(RoomBuilder.PerimeterName);
            if (perimeter == null) return;
            foreach (var name in RoomBuilder.PerimeterWallNames)
            {
                var node = perimeter.Find(name);
                var renderer = node != null ? node.GetComponent<MeshRenderer>() : null;
                if (renderer == null) continue;
                var face = WallFace(renderer, inward: true);
                if (face == null) continue;
                PaintFretBand(face, 0.34f, 0.62f);
                PaintLotusBand(face);
                PaintCloudBand(face);
                PaintGlazeHighlight(face);
            }
        }

        private void DressWalls(Room room)
        {
            var walls = room.Root.Find(RoomBuilder.WallsName);
            if (walls == null) return;
            foreach (Transform block in walls)
            {
                var renderer = block.GetComponent<MeshRenderer>();
                if (renderer == null) continue;
                foreach (var face in FacesOf(renderer))
                {
                    PaintFretBand(face, 0.3f, 0.5f);
                    PaintLotusBand(face);
                    PaintGlazeHighlight(face);
                }
            }
        }

        private void PaintFretBand(Face face, float lowOffset, float bandHeight)
        {
            var vs = Mathf.Min(_scale, Mathf.Max(1f, face.Height / 3.1f));
            WallDecoScale = Mathf.Max(WallDecoScale, vs);
            var low = face.Bottom + lowOffset * vs;
            var height = Mathf.Min(bandHeight * vs, face.Height * 0.36f);
            var high = Mathf.Min(low + height, face.Bottom + face.Height - 0.15f);
            if (high - low < 0.28f) return;
            var count = Mathf.Max(1, Mathf.FloorToInt(face.Width / FretCellMeters));
            var step = face.Width / count;
            var white = Deco("FretBand", GlazeGlow);
            var cobalt = Deco("FretCobalt", CobaltDeep);
            var pale = Deco("FretLine", CobaltLight);
            // 白釉底带 + 上下钴蓝边线
            _mural.Quad(face.Point(-face.Width * 0.5f, low), face.Point(face.Width * 0.5f, low),
                face.Point(face.Width * 0.5f, high), face.Point(-face.Width * 0.5f, high), white);
            var edge = Mathf.Max(0.06f, 0.075f * vs);
            var edgeGap = Mathf.Max(0.015f, 0.015f * vs);
            _mural.Quad(face.Point(-face.Width * 0.5f, low + edgeGap, 0.012f), face.Point(face.Width * 0.5f, low + edgeGap, 0.012f),
                face.Point(face.Width * 0.5f, low + edgeGap + edge, 0.012f), face.Point(-face.Width * 0.5f, low + edgeGap + edge, 0.012f), cobalt);
            _mural.Quad(face.Point(-face.Width * 0.5f, high - edgeGap - edge, 0.012f), face.Point(face.Width * 0.5f, high - edgeGap - edge, 0.012f),
                face.Point(face.Width * 0.5f, high - edgeGap, 0.012f), face.Point(-face.Width * 0.5f, high - edgeGap, 0.012f), cobalt);
            // 每格一个回纹:外方框 + 内方块(回字)
            var size = Mathf.Min(0.62f * vs, (high - low) * 0.68f);
            var bar = Mathf.Max(0.05f * vs, size * 0.14f);
            var cy = (low + high) * 0.5f;
            for (var i = 0; i < count; i++)
            {
                var cx = -face.Width * 0.5f + (i + 0.5f) * step;
                if (Mathf.Abs(cx) > face.Width * 0.5f - size * 0.5f - 0.05f) continue;
                Glyph(face.Point(cx, cy, 0.016f), face.Tangent, Vector3.up, size, bar, i % 2 == 0 ? cobalt : pale);
            }
        }

        /// <summary>回字纹:外方框 + 内实块,画在 (u, v) 平面上。</summary>
        private void Glyph(Vector3 center, Vector3 u, Vector3 v, float size, float bar, Material material)
        {
            var h = size * 0.5f;
            Rect(center, u, v, -h, -h, h, -h + bar, material);
            Rect(center, u, v, -h, h - bar, h, h, material);
            Rect(center, u, v, -h, -h + bar, -h + bar, h - bar, material);
            Rect(center, u, v, h - bar, -h + bar, h, h - bar, material);
            var inner = h - bar * 2.1f;
            if (inner > 0.03f) Rect(center, u, v, -inner, -inner, inner, inner, material);
        }

        private void PaintLotusBand(Face face)
        {
            if (face.Height < 2.4f) return;
            var vs = Mathf.Min(_scale, Mathf.Max(1f, face.Height / 3.1f));
            WallDecoScale = Mathf.Max(WallDecoScale, vs);
            var y = face.Bottom + Mathf.Clamp(face.Height * 0.5f, 1.7f, 2.8f);
            var count = Mathf.Max(1, Mathf.FloorToInt(face.Width / LotusSpacingMeters));
            var step = face.Width / count;
            var cobalt = Deco("LotusCobalt", CobaltDeep);
            var mid = Deco("LotusMid", CobaltMid);
            var pale = Deco("LotusPale", CobaltPale);
            // 缠枝:一条起伏的藤蔓横贯整面墙(正弦,步数随墙宽)
            var amplitude = Mathf.Min(0.36f * vs, step * 0.12f);
            var ribbon = Mathf.Max(0.05f, 0.05f * vs);
            var segments = Mathf.Max(8, Mathf.CeilToInt(face.Width / 1.1f));
            Vector3? prevTop = null;
            Vector3? prevBottom = null;
            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var x = -face.Width * 0.5f + t * face.Width;
                var yy = y + Mathf.Sin(t * count * Mathf.PI * 2f) * amplitude;
                var top = face.Point(x, yy + ribbon, 0.008f);
                var bottom = face.Point(x, yy - ribbon, 0.008f);
                if (prevTop.HasValue) _mural.Quad(prevBottom.Value, prevTop.Value, top, bottom, mid);
                prevTop = top;
                prevBottom = bottom;
            }
            // 团花:藤蔓每半周一个
            var rosetteRadius = 0.46f * vs;
            var leafLength = 0.34f * vs;
            var leafWidth = 0.13f * vs;
            for (var i = 0; i < count * 2; i++)
            {
                var cx = -face.Width * 0.5f + (i + 0.5f) * step * 0.5f;
                if (Mathf.Abs(cx) > face.Width * 0.5f - rosetteRadius * 1.2f) continue;
                var t = (cx + face.Width * 0.5f) / face.Width;
                var yy = y + Mathf.Sin(t * count * Mathf.PI * 2f) * amplitude;
                if (i % 2 == 0)
                {
                    Rosette(face.Point(cx, yy, 0.014f), face.Tangent, Vector3.up, rosetteRadius, cobalt, pale, 6);
                }
                else
                {
                    // 叶片:两片斜出的淡钴椭圆(用菱形四边形)
                    Leaf(face.Point(cx, yy, 0.014f), face.Tangent, Vector3.up, leafLength, leafWidth, pale);
                }
            }
        }

        private void PaintCloudBand(Face face)
        {
            if (face.Height < 4.6f) return;
            var vs = Mathf.Min(_scale, Mathf.Max(1f, face.Height / 3.1f));
            WallDecoScale = Mathf.Max(WallDecoScale, vs);
            var y = face.Bottom + face.Height * 0.74f;
            // 云纹尺寸受墙高约束,不能越过墙顶;水平方向仍按比例排开。
            var headroom = face.Bottom + face.Height - y;
            var large = Mathf.Min(0.62f * vs, headroom * 0.85f);
            var small = Mathf.Min(0.46f * vs, large * 0.75f);
            var count = Mathf.Max(1, Mathf.FloorToInt(face.Width / CloudSpacingMeters));
            var step = face.Width / count;
            var light = Deco("CloudCobalt", CobaltLight);
            var pale = Deco("CloudPale", CobaltPale);
            for (var i = 0; i < count; i++)
            {
                var cx = -face.Width * 0.5f + (i + 0.5f) * step;
                if (Mathf.Abs(cx) > face.Width * 0.5f - large - 0.1f) continue;
                if (i % 2 == 0) _mural.ScrollCloud(face.Point(cx, y, 0.014f), face.Tangent, Vector3.up, large, light);
                else _mural.ScrollCloud(face.Point(cx, y, 0.014f), face.Tangent, Vector3.up, small, pale);
            }
            // 卷云下沿一条细线
            var lineY = Mathf.Max(face.Bottom + 0.2f, y - large * 1.25f);
            var lineW = Mathf.Max(0.04f, 0.07f * vs);
            _mural.Quad(face.Point(-face.Width * 0.5f, lineY, 0.008f), face.Point(face.Width * 0.5f, lineY, 0.008f),
                face.Point(face.Width * 0.5f, lineY + lineW, 0.008f), face.Point(-face.Width * 0.5f, lineY + lineW, 0.008f), pale);
        }

        private void PaintGlazeHighlight(Face face)
        {
            // 顶部柔和高光带 + 底部踢脚线
            var vs = Mathf.Min(_scale, Mathf.Max(1f, face.Height / 3.1f));
            WallDecoScale = Mathf.Max(WallDecoScale, vs);
            var top = face.Bottom + face.Height;
            var band = Mathf.Min(0.42f * vs, face.Height * 0.14f);
            var low = Mathf.Max(top - band - 0.08f * vs, face.Bottom + 0.2f);
            var high = top - 0.04f * vs;
            if (high - low > 0.12f)
            {
                var glow = Deco("GlazeHighlight", GlazeGlow);
                _mural.Quad(face.Point(-face.Width * 0.5f, low), face.Point(face.Width * 0.5f, low),
                    face.Point(face.Width * 0.5f, high), face.Point(-face.Width * 0.5f, high), glow);
            }
            var plinth = Deco("PlinthLine", CobaltMid);
            var p0 = face.Bottom + 0.12f * vs;
            var p1 = p0 + Mathf.Max(0.08f, 0.08f * vs);
            _mural.Quad(face.Point(-face.Width * 0.5f, p0, 0.008f), face.Point(face.Width * 0.5f, p0, 0.008f),
                face.Point(face.Width * 0.5f, p1, 0.008f), face.Point(-face.Width * 0.5f, p1, 0.008f), plinth);
        }

        // ---- 掩体:钴蓝箍带、团花与顶面釉光 ----

        private void DressCovers(Room room)
        {
            var covers = room.Root.Find(RoomBuilder.CoverName);
            if (covers == null) return;
            var cobalt = Deco("CoverCobalt", CobaltDeep);
            var pale = Deco("CoverPale", CobaltPale);
            var glow = Deco("GlazeHighlight", GlazeGlow);
            var cs = Mathf.Min(_scale, 2.4f);
            CoverDecoScale = cs;
            foreach (Transform block in covers)
            {
                var renderer = block.GetComponent<MeshRenderer>();
                if (renderer == null) continue;
                foreach (var face in FacesOf(renderer))
                {
                    if (face.Width < 0.35f) continue;
                    var bandH = Mathf.Min(0.18f * cs, face.Height * 0.16f);
                    var gap = Mathf.Min(0.12f * cs, face.Height * 0.1f);
                    var bandLow = face.Bottom + face.Height - bandH - gap;
                    var bandHigh = face.Bottom + face.Height - gap;
                    if (bandHigh - bandLow > 0.05f)
                    {
                        _mural.Quad(face.Point(-face.Width * 0.5f, bandLow), face.Point(face.Width * 0.5f, bandLow),
                            face.Point(face.Width * 0.5f, bandHigh), face.Point(-face.Width * 0.5f, bandHigh), cobalt);
                    }
                    if (face.Width >= 1.1f && face.Height >= 1.1f)
                    {
                        var radius = Mathf.Min(0.34f * cs, face.Height * 0.32f);
                        var n = Mathf.Max(1, Mathf.RoundToInt(face.Width / 2.4f));
                        for (var k = 0; k < n; k++)
                        {
                            var cx = -face.Width * 0.5f + (k + 0.5f) * face.Width / n;
                            Rosette(face.Point(cx, face.Bottom + face.Height * 0.42f, 0.018f), face.Tangent, Vector3.up, radius, cobalt, pale, 6);
                        }
                    }
                }
                var center = ToLocal(renderer.bounds.center);
                var size = renderer.bounds.size;
                var top = center.y + size.y * 0.5f + 0.012f;
                var hx = size.x * 0.5f - 0.14f * cs;
                var hz = size.z * 0.5f - 0.14f * cs;
                if (hx > 0.05f && hz > 0.05f)
                {
                    _mural.DoubleQuad(
                        new Vector3(center.x - hx, top, center.z - hz),
                        new Vector3(center.x + hx, top, center.z - hz),
                        new Vector3(center.x + hx, top, center.z + hz),
                        new Vector3(center.x - hx, top, center.z + hz), glow);
                }
            }
        }

        // ---- 平台:台面釉光、钴蓝线圈与立面箍带 ----

        private void DressPlatforms(Room room)
        {
            var platforms = room.Root.Find(RoomBuilder.PlatformsName);
            if (platforms == null) return;
            var glow = Deco("GlazeHighlight", GlazeGlow);
            var line = Deco("PlatformLine", CobaltMid);
            var pale = Deco("PlatformPale", CobaltPale);
            var ps = Mathf.Min(_scale, 2.4f);
            PlatformDecoScale = ps;
            foreach (Transform block in platforms)
            {
                var renderer = block.GetComponent<MeshRenderer>();
                if (renderer == null) continue;
                var center = ToLocal(renderer.bounds.center);
                var size = renderer.bounds.size;
                var top = center.y + size.y * 0.5f;
                var hx = size.x * 0.5f;
                var hz = size.z * 0.5f;
                var inset = Mathf.Min(0.4f * ps, Mathf.Min(hx, hz) * 0.22f);
                _mural.DoubleQuad(
                    new Vector3(center.x - hx + inset, top + 0.012f, center.z - hz + inset),
                    new Vector3(center.x + hx - inset, top + 0.012f, center.z - hz + inset),
                    new Vector3(center.x + hx - inset, top + 0.012f, center.z + hz - inset),
                    new Vector3(center.x - hx + inset, top + 0.012f, center.z + hz - inset), glow);
                var frame = inset * 0.5f;
                Frame(new Vector3(center.x - hx + frame, top + 0.022f, center.z - hz + frame),
                    new Vector3(center.x + hx - frame, top + 0.022f, center.z - hz + frame),
                    new Vector3(center.x + hx - frame, top + 0.022f, center.z + hz - frame),
                    new Vector3(center.x - hx + frame, top + 0.022f, center.z + hz - frame), Mathf.Max(0.1f, 0.11f * ps), line);
                // 台面中心团花:×5 后平台很大,只画一圈釉光会显得空。
                var plate = Mathf.Min(hx, hz) * 0.42f;
                if (plate > 1.2f)
                {
                    var centerPoint = new Vector3(center.x, top + 0.03f, center.z);
                    _mural.DoubleRing(centerPoint, Vector3.right, Vector3.forward, plate, plate * 0.86f, line);
                    Rosette(centerPoint, Vector3.right, Vector3.forward, plate * 0.72f, line, pale, 8);
                }
                foreach (var face in FacesOf(renderer))
                {
                    var bandH = Mathf.Min(0.16f * ps, face.Height * 0.16f);
                    var gap = Mathf.Min(0.1f * ps, face.Height * 0.1f);
                    var bandLow = face.Bottom + face.Height - bandH - gap;
                    var bandHigh = face.Bottom + face.Height - gap;
                    if (face.Width > 0.5f && bandHigh > bandLow)
                    {
                        _mural.Quad(face.Point(-face.Width * 0.5f, bandLow), face.Point(face.Width * 0.5f, bandLow),
                            face.Point(face.Width * 0.5f, bandHigh), face.Point(-face.Width * 0.5f, bandHigh), line);
                        var radius = Mathf.Min(0.3f * ps, face.Height * 0.3f);
                        if (radius > 0.12f)
                        {
                            var n = Mathf.Max(1, Mathf.RoundToInt(face.Width / 4f));
                            for (var k = 0; k < n; k++)
                            {
                                var cx = -face.Width * 0.5f + (k + 0.5f) * face.Width / n;
                                Rosette(face.Point(cx, face.Bottom + face.Height * 0.4f, 0.016f), face.Tangent, Vector3.up, radius, pale, line, 6);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>水平面上的细框:沿四边形四边各铺一条细带。</summary>
        private void Frame(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float width, Material material)
        {
            Edge(a, b, width, material);
            Edge(b, c, width, material);
            Edge(c, d, width, material);
            Edge(d, a, width, material);
        }

        private void Edge(Vector3 p, Vector3 q, float width, Material material)
        {
            var dir = q - p;
            if (dir.sqrMagnitude < 1e-4f) return;
            dir.Normalize();
            var side = Vector3.Cross(Vector3.up, dir) * (width * 0.5f);
            _mural.DoubleQuad(p - side, q - side, q + side, p + side, material);
        }

        // ---- 地面:沿岸回纹边带(按周长)、团花(按面积)、门位团花 ----

        private void DressGround(Room room)
        {
            var half = room.Bounds.extents;
            var hx = half.x;
            var hz = half.z;
            var white = Deco("FretBand", GlazeGlow);
            var cobalt = Deco("FretCobalt", CobaltDeep);
            var pale = Deco("FretLine", CobaltLight);
            var mid = Deco("LotusMid", CobaltMid);
            var lotus = Deco("LotusCobalt", CobaltDeep);
            var pale2 = Deco("LotusPale", CobaltPale);

            var inset = 0.1f * _scale;
            var border = 0.9f * _scale;
            var width = hx * 2f;
            var depth = hz * 2f;
            // 四条边内侧的釉面回纹带:格子数 = 边长 / FretCellMeters,随周长增长
            FloorFretEdge(new Vector3(-hx + inset, 0.014f, -hz + inset + border * 0.5f), Vector3.right, Vector3.forward, width - inset * 2f, border * 0.5f, white, cobalt, pale);
            FloorFretEdge(new Vector3(-hx + inset, 0.014f, hz - inset - border * 0.5f), Vector3.right, Vector3.back, width - inset * 2f, border * 0.5f, white, cobalt, pale);
            FloorFretEdge(new Vector3(-hx + inset + border * 0.5f, 0.014f, -hz + inset + border * 0.5f), Vector3.forward, Vector3.right, depth - inset * 2f - border * 0.5f, border * 0.5f, white, cobalt, pale);
            FloorFretEdge(new Vector3(hx - inset - border * 0.5f, 0.014f, -hz + inset + border * 0.5f), Vector3.forward, Vector3.left, depth - inset * 2f - border * 0.5f, border * 0.5f, white, cobalt, pale);

            // 地面团花:数量 = 面积 / MedallionAreaMeters,落在抖动网格上,避开几何体与门位
            var area = width * depth;
            // 只设下限、不设上限:放大后按面积算出的朵数不被截断,单位面积密度保持不变。
            var count = Mathf.Max(2, RoomScaleDensity.FromArea(1f / MedallionAreaMeters, new Vector2(width, depth)));
            MedallionTarget = count;
            MedallionRadius = 1.2f * _scale;
            var obstacles = Obstacles(room);
            var doors = new List<Vector3>();
            foreach (var door in room.Doors) doors.Add(ToLocal(door.Position));
            var placed = 0;
            var cols = Mathf.Max(2, Mathf.RoundToInt(Mathf.Sqrt(count * width / Mathf.Max(1f, depth))));
            var rows = Mathf.Max(1, Mathf.CeilToInt(count / (float)cols));
            var cellW = width / cols;
            var cellD = depth / rows;
            // 每格先试抖动位置,被挡时再按固定偏移在格内换点,尽量把按面积算出的朵数落满(尤其 ×1 的保底朵数)。
            float[] dx = { 0f, 0.3f, -0.3f, 0.3f, -0.3f };
            float[] dz = { 0f, 0.3f, 0.3f, -0.3f, -0.3f };
            for (var r = 0; r < rows && placed < count; r++)
            {
                for (var c = 0; c < cols && placed < count; c++)
                {
                    var seed = _seed + placed * 131 + r * 977 + c * 53;
                    var baseX = -hx + (c + 0.5f) * cellW + (Frac(Mathf.Sin(seed * 12.9898f) * 43758.5453f) - 0.5f) * cellW * 0.4f;
                    var baseZ = -hz + (r + 0.5f) * cellD + (Frac(Mathf.Sin(seed * 78.233f) * 12543.123f) - 0.5f) * cellD * 0.4f;
                    var radius = MedallionRadius;
                    var margin = 2.2f * _scale;
                    var doorClear = Mathf.Max(5f, radius * 2.2f);
                    var spawnClear = radius * 3f;
                    var spawnLocal = ToLocal(room.PlayerSpawn);
                    var done = false;
                    for (var attempt = 0; attempt < dx.Length && !done; attempt++)
                    {
                        var gx = Mathf.Clamp(baseX + dx[attempt] * cellW, -hx + margin, hx - margin);
                        var gz = Mathf.Clamp(baseZ + dz[attempt] * cellD, -hz + margin, hz - margin);
                        if (Blocked(gx, gz, radius * 0.7f, obstacles)) continue;
                        if (new Vector2(gx - spawnLocal.x, gz - spawnLocal.z).sqrMagnitude < spawnClear * spawnClear) continue;
                        var skip = false;
                        for (var d = 0; d < doors.Count; d++)
                        {
                            if (new Vector2(gx - doors[d].x, gz - doors[d].z).sqrMagnitude < doorClear * doorClear) { skip = true; break; }
                        }
                        if (skip) continue;
                        Rosette(new Vector3(gx, 0.02f + (placed % 3) * 0.002f, gz), Vector3.right, Vector3.forward, radius, mid, pale2, 8);
                        _mural.DoubleRing(new Vector3(gx, 0.02f + (placed % 3) * 0.002f, gz), Vector3.right, Vector3.forward, radius * 1.34f, radius * 1.22f, mid);
                        placed++;
                        done = true;
                    }
                }
            }
            MedallionCount = placed;
        }

        private void FloorFretEdge(Vector3 start, Vector3 dir, Vector3 inward, float length, float width, Material white, Material cobalt, Material pale)
        {
            if (length < 1f || width < 0.2f) return;
            var cells = Mathf.Max(1, Mathf.FloorToInt(length / FretCellMeters));
            var step = length / cells;
            var end = start + dir * length;
            var w = inward * width;
            var y = start.y;
            _mural.DoubleQuad(new Vector3(start.x, y, start.z), new Vector3(end.x, y, end.z),
                new Vector3(end.x + w.x, y, end.z + w.z), new Vector3(start.x + w.x, y, start.z + w.z), white);
            var size = Mathf.Min(0.56f * _scale, width * 0.62f);
            var bar = Mathf.Max(0.045f * _scale, size * 0.14f);
            for (var i = 0; i < cells; i++)
            {
                var center = start + dir * ((i + 0.5f) * step) + inward * (width * 0.5f);
                center.y = y + 0.008f;
                Glyph(center, dir, inward, size, bar, i % 2 == 0 ? cobalt : pale);
            }
            // 内沿一条钴蓝细线
            var lineStart = start + inward * (width + 0.04f);
            var lineEnd = end + inward * (width + 0.04f);
            _mural.DoubleQuad(new Vector3(lineStart.x, y + 0.004f, lineStart.z), new Vector3(lineEnd.x, y + 0.004f, lineEnd.z),
                new Vector3(lineEnd.x + w.x * 0.07f, y + 0.004f, lineEnd.z + w.z * 0.07f),
                new Vector3(lineStart.x + w.x * 0.07f, y + 0.004f, lineStart.z + w.z * 0.07f), cobalt);
        }

        private struct Obstacle
        {
            public float X0, X1, Z0, Z1;
        }

        private List<Obstacle> Obstacles(Room room)
        {
            var list = new List<Obstacle>();
            foreach (var group in new[] { RoomBuilder.WallsName, RoomBuilder.CoverName, RoomBuilder.PlatformsName, RoomBuilder.RampsName })
            {
                var node = room.Root.Find(group);
                if (node == null) continue;
                foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
                {
                    var center = ToLocal(renderer.bounds.center);
                    var size = renderer.bounds.size;
                    list.Add(new Obstacle
                    {
                        X0 = center.x - size.x * 0.5f - 0.3f,
                        X1 = center.x + size.x * 0.5f + 0.3f,
                        Z0 = center.z - size.z * 0.5f - 0.3f,
                        Z1 = center.z + size.z * 0.5f + 0.3f,
                    });
                }
            }
            return list;
        }

        private static bool Blocked(float x, float z, float radius, List<Obstacle> obstacles)
        {
            for (var i = 0; i < obstacles.Count; i++)
            {
                var o = obstacles[i];
                var dx = Mathf.Max(Mathf.Max(o.X0 - x, 0f), x - o.X1);
                var dz = Mathf.Max(Mathf.Max(o.Z0 - z, 0f), z - o.Z1);
                if (dx * dx + dz * dz < radius * radius) return true;
            }
            return false;
        }

        // ---- 中场布景:按面积生成的釉缸、坯垛、瓷墩 ----

        private void DressProps(Room room)
        {
            var s = _scale;
            var h = _propHeight;
            var area = room.Bounds.size.x * room.Bounds.size.z;
            var count = Mathf.Max(4, RoomScaleDensity.FromArea(1f / 450f, new Vector2(room.Bounds.size.x, room.Bounds.size.z)));
            var half = room.Bounds.extents;
            var obstacles = Obstacles(room);
            var doors = new List<Vector3>();
            foreach (var door in room.Doors) doors.Add(ToLocal(door.Position));
            var spawn = ToLocal(room.PlayerSpawn);
            var yaw = room.PlayerSpawnYaw * Mathf.Deg2Rad;
            var forward = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            var right = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
            var enemies = new List<Vector3>();
            foreach (var enemy in room.EnemySpawns) enemies.Add(ToLocal(enemy.Position));
            var reward = ToLocal(room.RewardSpot);
            var taken = new List<Vector3>();
            var placed = 0;

            // 出生点前方的近景布景(世界米 × 比例,×5 时约 15–18 米):偏在视线两侧,不挡正前方瞄准线,
            // 只放松与出生点的间距(1.8 × 比例,常规口径为 3.4 × 比例),其余避让口径不变,保证越肩实拍近处有东西可看。
            var nearOffsets = new[]
            {
                (F: 2.5f, R: -1.7f, K: 0),
                (F: 2.9f, R: 2.1f, K: 1),
                (F: 2.3f, R: -1.5f, K: 2),
                (F: 2.0f, R: 1.4f, K: 0),
                (F: 1.9f, R: -1.2f, K: 1),
            };
            var near = 0;
            foreach (var spot in nearOffsets)
            {
                if (near >= 2) break;
                var pos = spawn + forward * (spot.F * s) + right * (spot.R * s);
                // 核心层放大后也会在近场补地面落点;近景瓷景只要求不与落点重叠(0.9×比例,约等于布景自身占地),
                // 仍保持与障碍/门位/奖励点的原避让口径。
                if (!PropSpotFree(pos, s, half, obstacles, doors, spawn, reward, enemies, taken, 1.8f, 0.9f)) continue;
                Prop(pos, spot.K, s, h);
                taken.Add(pos);
                placed++;
                near++;
                NearPropCount++;
            }

            // 出生点前方的手位布景(世界米 × 比例,×5 时约 23–38 米),在近景之外继续铺开。
            var heroOffsets = new[]
            {
                (F: 6.8f, R: 2.2f, K: 0),
                (F: 7.6f, R: -2.8f, K: 1),
                (F: 4.6f, R: 4.4f, K: 2),
                (F: 5.2f, R: -4.0f, K: 0),
            };
            var heroes = 0;
            foreach (var spot in heroOffsets)
            {
                if (heroes >= 3) break;
                var pos = spawn + forward * (spot.F * s) + right * (spot.R * s);
                if (!PropSpotFree(pos, s, half, obstacles, doors, spawn, reward, enemies, taken)) continue;
                Prop(pos, spot.K, s, h);
                taken.Add(pos);
                placed++;
                heroes++;
            }

            // 复用核心层按面积生成的中场簇中心(仅放大后的战斗房才有):在簇旁找空位摆本世界的瓷景,
            // 与核心补的中场掩体簇同区分布,避免放大后只有贴墙和出生点附近才有东西。
            if (_scale > 1.01f && _midfieldClusters != null && _midfieldClusters.Count > 0)
            {
                var ring = new[]
                {
                    new Vector2(10f, 0f), new Vector2(-10f, 0f), new Vector2(0f, 10f), new Vector2(0f, -10f),
                    new Vector2(12f, 8f), new Vector2(-12f, 8f), new Vector2(12f, -8f), new Vector2(-12f, -8f),
                    new Vector2(15f, 0f), new Vector2(-15f, 0f), new Vector2(0f, 15f), new Vector2(0f, -15f),
                };
                for (var ci = 0; ci < _midfieldClusters.Count && placed < count; ci++)
                {
                    var anchor = _midfieldClusters[ci];
                    for (var i = 0; i < ring.Length; i++)
                    {
                        var pos = new Vector3(anchor.x + ring[i].x, 0f, anchor.y + ring[i].y);
                        if (!PropSpotFree(pos, s, half, obstacles, doors, spawn, reward, enemies, taken)) continue;
                        Prop(pos, (ci + i) % 3, s, h);
                        taken.Add(pos);
                        placed++;
                        MidfieldClusterProps++;
                        MidfieldClustersUsed++;
                        break;
                    }
                }
            }

            var cols = Mathf.Max(2, Mathf.RoundToInt(Mathf.Sqrt(count * half.x / Mathf.Max(1f, half.z))));
            var rows = Mathf.Max(1, Mathf.CeilToInt(count / (float)cols));
            var cellW = half.x * 2f / cols;
            var cellD = half.z * 2f / rows;
            float[] dx = { 0f, 0.3f, -0.3f, 0.3f, -0.3f };
            float[] dz = { 0f, 0.3f, 0.3f, -0.3f, -0.3f };
            for (var r = 0; r < rows && placed < count; r++)
            {
                for (var c = 0; c < cols && placed < count; c++)
                {
                    var seed = _seed + 7919 + placed * 131 + r * 977 + c * 53;
                    var baseX = -half.x + (c + 0.5f) * cellW + (Frac(Mathf.Sin(seed * 12.9898f) * 43758.5453f) - 0.5f) * cellW * 0.36f;
                    var baseZ = -half.z + (r + 0.5f) * cellD + (Frac(Mathf.Sin(seed * 78.233f) * 12543.123f) - 0.5f) * cellD * 0.36f;
                    for (var attempt = 0; attempt < dx.Length; attempt++)
                    {
                        var pos = new Vector3(
                            Mathf.Clamp(baseX + dx[attempt] * cellW, -half.x + 2.2f * s, half.x - 2.2f * s),
                            0f,
                            Mathf.Clamp(baseZ + dz[attempt] * cellD, -half.z + 2.2f * s, half.z - 2.2f * s));
                        if (!PropSpotFree(pos, s, half, obstacles, doors, spawn, reward, enemies, taken)) continue;
                        Prop(pos, ((r * cols + c) * 2 + r) % 3, s, h);
                        taken.Add(pos);
                        placed++;
                        break;
                    }
                }
            }
            PropCount = placed;
        }

        private bool PropSpotFree(Vector3 pos, float s, Vector3 half, List<Obstacle> obstacles,
            List<Vector3> doors, Vector3 spawn, Vector3 reward, List<Vector3> enemies, List<Vector3> taken,
            float spawnClear = 3.4f, float enemyClearScale = 1.2f)
        {
            var radius = 1.0f * s;
            if (Mathf.Abs(pos.x) > half.x - 2.2f * s || Mathf.Abs(pos.z) > half.z - 2.2f * s) return false;
            if (Blocked(pos.x, pos.z, radius, obstacles)) return false;
            var doorClear = 3f * s + radius;
            for (var i = 0; i < doors.Count; i++)
            {
                if (new Vector2(pos.x - doors[i].x, pos.z - doors[i].z).sqrMagnitude < doorClear * doorClear) return false;
            }
            if (new Vector2(pos.x - spawn.x, pos.z - spawn.z).magnitude < spawnClear * s) return false;
            if (new Vector2(pos.x - reward.x, pos.z - reward.z).magnitude < 1.8f * s + radius) return false;
            var enemyClear = enemyClearScale > 0f ? enemyClearScale * s : 1.2f * s + radius;
            for (var i = 0; i < enemies.Count; i++)
            {
                if (new Vector2(pos.x - enemies[i].x, pos.z - enemies[i].z).magnitude < enemyClear) return false;
            }
            for (var i = 0; i < taken.Count; i++)
            {
                if (new Vector2(pos.x - taken[i].x, pos.z - taken[i].z).magnitude < 1.8f * s) return false;
            }
            return true;
        }

        private void Prop(Vector3 pos, int kind, float s, float h)
        {
            var white = Deco("PropGlaze", GlazeWhite);
            var shade = Deco("PropShade", GlazeShade);
            var cobalt = Deco("PropCobalt", CobaltDeep);
            var mid = Deco("PropCobaltMid", CobaltMid);
            float height;
            float width;
            switch (kind)
            {
                case 0:
                    Vat(pos, 0.55f * s, 1.05f * h, white, shade, cobalt);
                    height = 1.05f * h;
                    width = 2f * 0.55f * s * 1.05f;
                    break;
                case 1:
                    Stack(pos, s, h, white, shade, cobalt);
                    height = 4f * 0.2f * h + 3f * 0.09f * h;
                    width = 1.5f * s;
                    break;
                default:
                    Pedestal(pos, s, h, white, shade, cobalt, mid);
                    height = 1.1f * h;
                    width = 0.9f * s;
                    break;
            }
            if (height > PropMaxHeight) PropMaxHeight = height;
            if (width > PropMaxWidth) PropMaxWidth = width;
        }

        /// <summary>青花釉缸:收底鼓腹,近口沿与肩部各一圈钴蓝箍带,口沿釉光。</summary>
        private void Vat(Vector3 pos, float radius, float height, Material body, Material shade, Material cobalt)
        {
            const int sides = 12;
            var r0 = radius * 0.72f;
            var r1 = radius;
            var belly = radius * 1.05f;
            var yMid = height * 0.42f;
            for (var i = 0; i < sides; i++)
            {
                var a0 = i * 2f * Mathf.PI / sides;
                var a1 = (i + 1) * 2f * Mathf.PI / sides;
                var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                _props.DoubleQuad(pos + d0 * r0, pos + d1 * r0,
                    pos + d1 * belly + Vector3.up * yMid, pos + d0 * belly + Vector3.up * yMid, body);
                _props.DoubleQuad(pos + d0 * belly + Vector3.up * yMid, pos + d1 * belly + Vector3.up * yMid,
                    pos + d1 * r1 + Vector3.up * height, pos + d0 * r1 + Vector3.up * height, body);
                var by0 = height * 0.74f;
                var by1 = height * 0.86f;
                var b0 = Mathf.Lerp(belly, r1, 0.66f) + radius * 0.03f;
                var b1 = Mathf.Lerp(belly, r1, 0.96f) + radius * 0.03f;
                _props.DoubleQuad(pos + d0 * b0 + Vector3.up * by0, pos + d1 * b0 + Vector3.up * by0,
                    pos + d1 * b1 + Vector3.up * by1, pos + d0 * b1 + Vector3.up * by1, cobalt);
                var sy = height * 0.16f;
                var sr = Mathf.Lerp(r0, belly, 0.4f) + radius * 0.02f;
                _props.DoubleQuad(pos + d0 * sr + Vector3.up * sy, pos + d1 * sr + Vector3.up * sy,
                    pos + d1 * sr + Vector3.up * (sy + height * 0.05f), pos + d0 * sr + Vector3.up * (sy + height * 0.05f), cobalt);
            }
            _props.DoubleRing(pos + Vector3.up * height, Vector3.right, Vector3.forward, r1, r1 * 0.82f, cobalt);
            _props.DoubleDisc(pos + Vector3.up * (height - 0.01f), Vector3.right, Vector3.forward, r1 * 0.82f, shade);
            _props.DoubleRing(pos + Vector3.up * 0.01f, Vector3.right, Vector3.forward, r0 * 1.02f, r0 * 0.8f, cobalt);
        }

        /// <summary>坯垛:四层叠放的白釉坯板,层间夹钴蓝隔条。</summary>
        private void Stack(Vector3 pos, float s, float h, Material body, Material shade, Material cobalt)
        {
            var width = 1.5f * s;
            var y = 0f;
            for (var layer = 0; layer < 4; layer++)
            {
                var slab = 0.2f * h;
                var shrink = 1f - layer * 0.07f;
                Box(pos + Vector3.up * (y + slab * 0.5f), width * shrink * 0.5f, slab * 0.5f, width * shrink * 0.5f, shade, body);
                y += slab;
                if (layer < 3)
                {
                    var gap = 0.09f * h;
                    Box(pos + Vector3.up * (y + gap * 0.5f), width * shrink * 0.515f, gap * 0.5f, width * shrink * 0.515f, cobalt, cobalt);
                    y += gap;
                }
            }
        }

        /// <summary>瓷墩:白釉方墩 + 顶部钴蓝箍带与团花线圈。</summary>
        private void Pedestal(Vector3 pos, float s, float h, Material body, Material shade, Material cobalt, Material mid)
        {
            var w = 0.9f * s;
            var height = 1.1f * h;
            Box(pos + Vector3.up * (height * 0.5f), w * 0.5f, height * 0.5f, w * 0.5f, shade, body);
            Box(pos + Vector3.up * (height * 0.86f), w * 0.52f, height * 0.07f, w * 0.52f, cobalt, cobalt);
            _props.DoubleRing(pos + Vector3.up * (height + 0.02f), Vector3.right, Vector3.forward, w * 0.38f, w * 0.3f, cobalt);
            _props.DoubleDisc(pos + Vector3.up * (height + 0.015f), Vector3.right, Vector3.forward, w * 0.3f, shade);
            _props.DoubleRing(pos + Vector3.up * (height + 0.03f), Vector3.right, Vector3.forward, w * 0.2f, w * 0.14f, mid);
        }

        private void Box(Vector3 center, float hx, float hy, float hz, Material top, Material side)
        {
            _props.DoubleQuad(center + new Vector3(-hx, hy, -hz), center + new Vector3(hx, hy, -hz),
                center + new Vector3(hx, hy, hz), center + new Vector3(-hx, hy, hz), top);
            _props.DoubleQuad(center + new Vector3(-hx, -hy, -hz), center + new Vector3(hx, -hy, -hz),
                center + new Vector3(hx, -hy, hz), center + new Vector3(-hx, -hy, hz), top);
            _props.DoubleQuad(center + new Vector3(-hx, -hy, -hz), center + new Vector3(hx, -hy, -hz),
                center + new Vector3(hx, hy, -hz), center + new Vector3(-hx, hy, -hz), side);
            _props.DoubleQuad(center + new Vector3(-hx, -hy, hz), center + new Vector3(hx, -hy, hz),
                center + new Vector3(hx, hy, hz), center + new Vector3(-hx, hy, hz), side);
            _props.DoubleQuad(center + new Vector3(-hx, -hy, -hz), center + new Vector3(-hx, -hy, hz),
                center + new Vector3(-hx, hy, hz), center + new Vector3(-hx, hy, -hz), side);
            _props.DoubleQuad(center + new Vector3(hx, -hy, -hz), center + new Vector3(hx, -hy, hz),
                center + new Vector3(hx, hy, hz), center + new Vector3(hx, hy, -hz), side);
        }

        // ---- 纹样构件 ----

        private void Rosette(Vector3 center, Vector3 u, Vector3 v, float radius, Material cobalt, Material pale, int petals)
        {
            _mural.DoubleRing(center, u, v, radius, radius * 0.72f, cobalt);
            for (var i = 0; i < petals; i++)
            {
                var a = i * Mathf.PI * 2f / petals;
                var radial = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                var tangent = -u * Mathf.Sin(a) + v * Mathf.Cos(a);
                var petalCenter = center + radial * (radius * 0.56f);
                // 菱形花瓣:四个点沿径向与切向展开
                var tip = petalCenter + radial * (radius * 0.3f);
                var tail = petalCenter - radial * (radius * 0.3f);
                var side = tangent * (radius * 0.17f);
                _mural.DoubleQuad(tip, side + petalCenter, tail, petalCenter - side, pale);
            }
            _mural.DoubleDisc(center + (u * 0f), u, v, radius * 0.34f, cobalt);
        }

        private void Leaf(Vector3 center, Vector3 u, Vector3 v, float length, float width, Material material)
        {
            _mural.DoubleQuad(
                center + u * length, center + v * width, center - u * length, center - v * width, material);
        }

        // ---- 几何映射 ----

        private sealed class Face
        {
            public Vector3 Center;
            public Vector3 Normal;
            public Vector3 Tangent;
            public float Width;
            public float Bottom;
            public float Height;
            public float Offset;

            public Vector3 Point(float along, float y) => Point(along, y, 0f);

            public Vector3 Point(float along, float y, float extra) =>
                Center + Tangent * along + Vector3.up * (y - Center.y) + Normal * (Offset + extra);
        }

        private Face WallFace(MeshRenderer renderer, bool inward)
        {
            var center = ToLocal(renderer.bounds.center);
            var size = renderer.bounds.size;
            Vector3 normal;
            if (Mathf.Abs(center.x) >= Mathf.Abs(center.z))
            {
                normal = center.x > 0f ? Vector3.left : Vector3.right;
                if (!inward) normal = -normal;
            }
            else
            {
                normal = center.z > 0f ? Vector3.back : Vector3.forward;
                if (!inward) normal = -normal;
            }
            var thickness = Mathf.Abs(normal.x) > 0.5f ? size.x : size.z;
            var width = Mathf.Abs(normal.x) > 0.5f ? size.z : size.x;
            return new Face
            {
                Center = center + normal * (thickness * 0.5f),
                Normal = normal,
                Tangent = Vector3.Cross(Vector3.up, normal).normalized,
                Width = width,
                Bottom = center.y - size.y * 0.5f,
                Height = size.y,
                Offset = 0.03f,
            };
        }

        private List<Face> FacesOf(MeshRenderer renderer)
        {
            var center = ToLocal(renderer.bounds.center);
            var size = renderer.bounds.size;
            var faces = new List<Face>();
            var hx = size.x * 0.5f;
            var hz = size.z * 0.5f;
            if (size.x >= size.z)
            {
                faces.Add(SideFace(center, size, Vector3.forward, hz, size.x));
                faces.Add(SideFace(center, size, Vector3.back, hz, size.x));
            }
            else
            {
                faces.Add(SideFace(center, size, Vector3.right, hx, size.z));
                faces.Add(SideFace(center, size, Vector3.left, hx, size.z));
            }
            return faces;
        }

        private static Face SideFace(Vector3 center, Vector3 size, Vector3 normal, float depth, float width) => new Face
        {
            Center = center + normal * depth,
            Normal = normal,
            Tangent = Vector3.Cross(Vector3.up, normal).normalized,
            Width = width,
            Bottom = center.y - size.y * 0.5f,
            Height = size.y,
            Offset = 0.03f,
        };

        /// <summary>把 (u, v) 平面上的矩形铺成双面四边形。</summary>
        private void Rect(Vector3 origin, Vector3 u, Vector3 v, float u0, float v0, float u1, float v1, Material material)
        {
            var p0 = origin + u * u0 + v * v0;
            var p1 = origin + u * u1 + v * v0;
            var p2 = origin + u * u1 + v * v1;
            var p3 = origin + u * u0 + v * v1;
            _mural.DoubleQuad(p0, p1, p2, p3, material);
        }

        private static float Frac(float value) => value - Mathf.Floor(value);

        private void SetSeed(string templateId)
        {
            unchecked
            {
                var hash = 2166136261;
                foreach (var c in templateId) hash = (hash ^ c) * 16777619;
                _seed = unchecked((int)(hash & 0x7fffffffu));
            }
        }

        private Vector3 ToLocal(Vector3 world) => _root.transform.InverseTransformPoint(world);

        // ---- 几何批处理 ----

        private sealed class Mural
        {
            private const int RingSegments = 12;
            private const int SpiralSteps = 14;
            private readonly Dictionary<Material, List<Vector3>> _vertices = new Dictionary<Material, List<Vector3>>();
            private readonly Dictionary<Material, List<int>> _indices = new Dictionary<Material, List<int>>();

            public int QuadCount { get; private set; }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material material)
            {
                var n = Vertices(material).Count;
                Add(material, a); Add(material, b); Add(material, c); Add(material, d);
                Indices(material).Add(n); Indices(material).Add(n + 1); Indices(material).Add(n + 2);
                Indices(material).Add(n); Indices(material).Add(n + 2); Indices(material).Add(n + 3);
                QuadCount++;
            }

            public void DoubleQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material material)
            {
                Quad(a, b, c, d, material);
                Quad(d, c, b, a, material);
            }

            public void Ring(Vector3 center, Vector3 u, Vector3 v, float outer, float inner, Material material)
            {
                for (var i = 0; i < RingSegments; i++)
                {
                    var a0 = i * 2f * Mathf.PI / RingSegments;
                    var a1 = (i + 1) * 2f * Mathf.PI / RingSegments;
                    var p0 = center + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * outer;
                    var p1 = center + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * outer;
                    if (inner <= 0f)
                    {
                        DoubleQuad(center, p0, p1, center, material);
                        continue;
                    }
                    var p2 = center + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * inner;
                    var p3 = center + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * inner;
                    DoubleQuad(p0, p1, p2, p3, material);
                }
            }

            public void DoubleRing(Vector3 center, Vector3 u, Vector3 v, float outer, float inner, Material material) =>
                Ring(center, u, v, outer, inner, material);

            public void DoubleDisc(Vector3 center, Vector3 u, Vector3 v, float radius, Material material) =>
                Ring(center, u, v, radius, 0f, material);

            public void Spiral(Vector3 center, Vector3 u, Vector3 v, float r0, float r1, float turns, float width, Material material)
            {
                Vector3? previousLeft = null;
                Vector3? previousRight = null;
                for (var i = 0; i <= SpiralSteps; i++)
                {
                    var t = i / (float)SpiralSteps;
                    var angle = t * turns * 2f * Mathf.PI;
                    var radius = Mathf.Lerp(r0, r1, t);
                    var p = center + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius;
                    var taper = width * (1f - 0.55f * t);
                    var dir = (u * -Mathf.Sin(angle) + v * Mathf.Cos(angle)).normalized;
                    var left = p + dir * taper * 0.5f;
                    var right = p - dir * taper * 0.5f;
                    if (previousLeft.HasValue) DoubleQuad(previousLeft.Value, previousRight.Value, right, left, material);
                    previousLeft = left;
                    previousRight = right;
                }
            }

            public void ScrollCloud(Vector3 center, Vector3 u, Vector3 v, float radius, Material material) =>
                Spiral(center, u, v, radius * 0.22f, radius, 1.5f, radius * 0.32f, material);

            private List<Vector3> Vertices(Material material)
            {
                if (!_vertices.TryGetValue(material, out var list))
                {
                    list = new List<Vector3>();
                    _vertices.Add(material, list);
                    _indices.Add(material, new List<int>());
                }
                return list;
            }

            private List<int> Indices(Material material)
            {
                Vertices(material);
                return _indices[material];
            }

            private void Add(Material material, Vector3 vertex) => Vertices(material).Add(vertex);

            public void FlushAll(Transform root, List<Object> owned, bool shadows)
            {
                var index = 0;
                foreach (var pair in _vertices)
                {
                    if (pair.Value.Count == 0) continue;
                    var mesh = new Mesh { name = "Porcelain Decor " + index };
                    owned.Add(mesh);
                    mesh.SetVertices(pair.Value);
                    mesh.SetTriangles(_indices[pair.Key].ToArray(), 0);
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    var go = new GameObject("Porcelain Decor " + index);
                    go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = pair.Key;
                    renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    renderer.receiveShadows = shadows;
                    index++;
                }
            }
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
            if (_pastoral != null) _pastoral.gameObject.SetActive(true);
            if (_root != null)
            {
                _root.SetActive(false);
                RoomObjects.Destroy(_root);
                _root = null;
            }
            foreach (var asset in _owned) RoomObjects.Destroy(asset);
            _owned.Clear();
            _decoCache.Clear();
        }
    }
}
