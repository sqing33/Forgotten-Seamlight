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
    /// 敦煌壁画世界的场景美术:矿物颜料(石青、石绿、朱砂、赭石、铅白)、层叠台座、飞天飘带、卷云、佛龛与风化墙面。
    /// 只接管房间几何与装饰,战斗提示、门和角色不参与染色。
    /// 装饰全部从房间几何推导(墙的内侧面、平台顶边、门位),不依赖模板专属数据;种子取自模板 id,同图必同画。
    /// </summary>
    internal sealed class DunhuangScenery : IDisposable
    {
        // ---- 矿物颜料色表 ----
        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private static readonly Color Plaster = Rgb(247, 241, 224);
        private static readonly Color ShadowIndigo = Rgb(120, 128, 178);

        // 核验实测旧色表偏暗(场景最亮像素仅 126-128/255):整表上调,阴影色由靛蓝改暖灰,
        // 只动敦煌自己的色表与配方,不碰共享着色器。
        private static readonly Color ShadowWarm = Rgb(206, 197, 176);
        private static readonly Color GroundPigment = Rgb(214, 182, 134);
        private static readonly Color GroundWash = Rgb(188, 154, 110);
        private static readonly Color GroundWear = Rgb(170, 134, 98);
        private static readonly Color WallPigment = Rgb(235, 221, 188);
        private static readonly Color WallWash = Rgb(208, 190, 150);
        private static readonly Color WallTop = Rgb(247, 239, 216);
        private static readonly Color BrickUnder = Rgb(174, 134, 102);
        private static readonly Color StelePigment = Rgb(110, 140, 174);
        private static readonly Color SteleWash = Rgb(86, 114, 150);
        private static readonly Color TerracePigment = Rgb(140, 172, 112);
        private static readonly Color TerraceWash = Rgb(114, 146, 90);
        private static readonly Color TerraceTop = Rgb(192, 216, 154);
        private static readonly Color PathPigment = Rgb(227, 211, 176);
        private static readonly Color PathWash = Rgb(200, 180, 144);
        private static readonly Color RibbonAzurite = Rgb(86, 124, 174);
        private static readonly Color RibbonCinnabar = Rgb(198, 88, 66);
        private static readonly Color RibbonMalachite = Rgb(120, 158, 104);
        private static readonly Color RibbonGold = Rgb(230, 186, 102);
        private static readonly Color CloudWhite = Rgb(249, 245, 233);
        private static readonly Color BandAzurite = Rgb(74, 112, 158);
        private static readonly Color BandMalachite = Rgb(112, 150, 96);
        private static readonly Color BandCinnabar = Rgb(188, 78, 60);
        private static readonly Color BandOchre = Rgb(222, 174, 88);
        private static readonly Color BandWhite = Rgb(247, 241, 223);
        private static readonly Color HaloGold = Rgb(240, 196, 110);
        private static readonly Color NicheRed = Rgb(180, 72, 56);

        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly Dictionary<string, Material> _decoCache = new Dictionary<string, Material>();
        private readonly Material _oldSky = RenderSettings.skybox;
        private readonly Material _sky;
        private Light _light;
        private GameObject _root = new GameObject("Dunhuang Scenery");
        private readonly Transform _pastoral;
        private readonly Mural _mural = new Mural();
        private readonly Texture _grain;
        private readonly RoomLayout _layout;
        private readonly float _scale;
        private int _seed = 12345;

        /// <summary>按面积生成的地面莲座环数量。</summary>
        public int GroundRingCount { get; private set; }

        /// <summary>墙面彩带条板数量。</summary>
        public int WallRegisterPanelCount { get; private set; }

        /// <summary>墙面佛光数量。</summary>
        public int WallHaloCount { get; private set; }

        /// <summary>墙面壁龛数量（按墙面宽度生成）。</summary>
        public int WallNicheCount { get; private set; }

        /// <summary>墙面风化斑块数量。</summary>
        public int WallWeatherBlobCount { get; private set; }

        /// <summary>平台之间的飘带数量。</summary>
        public int PadRibbonCount { get; private set; }

        /// <summary>复用的中场掩体簇数量（仅战斗房有）。</summary>
        public int MidfieldClustersUsed { get; private set; }

        /// <summary>中场簇旁补的莲座环与卷云件数。</summary>
        public int MidfieldDecorCount { get; private set; }

        /// <summary>全部壁画装饰三角形的总数，用来核对布景密度随房间比例增长。</summary>
        public int DecorTriangleCount => _mural.TriangleCount;

        public DunhuangScenery(Room room, Texture grain, RoomLayout layout = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _grain = grain;
            _layout = layout;
            _scale = room.ScaleFactor > 1f ? room.ScaleFactor : 1f;
            SetSeed(room.TemplateId ?? "");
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
                var ground = Pigment("Ground", GroundPigment, GroundWash, null, 0f, GroundWear, 0.24f, 0.2f);
                var wall = Pigment("Wall", WallPigment, WallWash, WallTop, 0.3f, BrickUnder, 0.16f, 0.17f);
                var stele = Pigment("Stele", StelePigment, SteleWash, null, 0f, null, 0f, 0.12f);
                var terrace = Pigment("Terrace", TerracePigment, TerraceWash, TerraceTop, 0.35f, null, 0f, 0.14f);
                var path = Pigment("Path", PathPigment, PathWash, null, 0f, null, 0f, 0.15f);

                Replace(room, RoomBuilder.GroundName, ground);
                Replace(room, RoomBuilder.PerimeterName, wall);
                Replace(room, RoomBuilder.WallsName, wall);
                Replace(room, RoomBuilder.CoverName, stele);
                Replace(room, RoomBuilder.PlatformsName, terrace);
                Replace(room, RoomBuilder.RampsName, path);

                DressWalls(room);
                DressPlatforms(room);
                DressGround(room);
                _mural.FlushAll(_root.transform, _owned);

                _sky = new Material(ShardsShaders.WatercolorSky) { name = "Dunhuang Sky" };
                _owned.Add(_sky);
                _sky.SetTexture("_PaperNoise", _grain);
                _sky.SetColor("_ZenithColor", Rgb(64, 102, 152));
                _sky.SetColor("_HorizonColor", Rgb(238, 216, 172));
                _sky.SetColor("_GroundColor", Rgb(188, 154, 110));
                _sky.SetColor("_CloudColor", Rgb(248, 242, 226));
                _sky.SetColor("_CloudShadeColor", Rgb(208, 198, 178));
                _sky.SetFloat("_CloudCoverage", 0.3f);
                RenderSettings.skybox = _sky;

                // 敦煌自己的补光:暖向光提亮矿物色,随布景一起销毁,不留场景状态。
                _light = new GameObject("Dunhuang Light").AddComponent<Light>();
                _light.transform.SetParent(_root.transform, false);
                _light.type = LightType.Directional;
                _light.color = new Color(1f, 0.96f, 0.88f);
                _light.intensity = 0.55f;
                _light.shadows = LightShadows.Soft;
                _light.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // ---- 材质 ----

        private Material Pigment(string name, Color pigment, Color wash, Color? top, float topBlend,
            Color? patch, float patchCoverage, float grain)
        {
            var recipe = new WatercolorRecipe
            {
                BaseColor = pigment,
                WashColor = wash,
                ColorVariation = 0.8f,
                WashScale = 5f,
                WashStrength = 0.16f,
                ShadowTint = ShadowWarm,
                PaperColor = Plaster,
                PaperShow = 0.22f,
                PaperGrain = grain,
                DistanceWash = 0f,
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
            material.name = "Dunhuang " + name;
            _owned.Add(material);
            return material;
        }

        private Material Deco(string name, Color color, float grain = 0.08f)
        {
            var key = name + "|" + color.r + "," + color.g + "," + color.b + "," + color.a;
            if (_decoCache.TryGetValue(key, out var cached)) return cached;
            var recipe = new WatercolorRecipe
            {
                BaseColor = color,
                WashColor = Color.Lerp(color, Rgb(122, 112, 96), 0.18f),
                ColorVariation = 0.25f,
                WashScale = 3f,
                WashStrength = 0.06f,
                ShadowTint = ShadowWarm,
                PaperColor = Plaster,
                PaperShow = 0.16f,
                PaperGrain = grain,
                DistanceWash = 0f,
            };
            var material = recipe.CreateMaterial(_grain);
            material.name = "Dunhuang Deco " + name;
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

        // ---- 墙面:栏架彩带、佛光、龛、风化 ----

        private void DressWalls(Room room)
        {
            var perimeter = room.Root.Find(RoomBuilder.PerimeterName);
            if (perimeter != null)
            {
                foreach (var name in RoomBuilder.PerimeterWallNames)
                {
                    var node = perimeter.Find(name);
                    var renderer = node != null ? node.GetComponent<MeshRenderer>() : null;
                    if (renderer == null) continue;
                    var face = WallFace(renderer, inward: true);
                    if (face == null) continue;
                    PaintRegister(face, 0.42f, 1.0f);
                    PaintHalos(face, 8.5f, 0.72f, 0.95f);
                    PaintWeather(face, 3.2f, 0.9f);
                }
            }

            var walls = room.Root.Find(RoomBuilder.WallsName);
            if (walls == null) return;
            foreach (Transform block in walls)
            {
                var renderer = block.GetComponent<MeshRenderer>();
                if (renderer == null) continue;
                foreach (var face in FacesOf(renderer))
                {
                    PaintRegister(face, 0.3f, 0.8f);
                    PaintNiche(face);
                    PaintWeather(face, 2.4f, 0.7f);
                }
            }
        }

        /// <summary>一面墙的一个侧面(局部坐标)。inward 为真时取朝向场地中心的一面。</summary>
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

        /// <summary>内部墙的两个大面。</summary>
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

        private void PaintRegister(Face face, float heightFraction, float bandHeight)
        {
            var low = face.Bottom + face.Height * heightFraction;
            var high = Mathf.Min(low + bandHeight, face.Bottom + face.Height - 0.25f);
            if (high - low < 0.3f) return;
            var colors = new[] { Deco("BandAzurite", BandAzurite, 0.05f), Deco("BandMalachite", BandMalachite, 0.05f), Deco("BandCinnabar", BandCinnabar, 0.05f), Deco("BandOchre", BandOchre, 0.05f) };
            const float panel = 1.5f;
            const float gap = 0.3f;
            var count = Mathf.Max(1, Mathf.FloorToInt(face.Width / (panel + gap)));
            WallRegisterPanelCount += count;
            var start = -count * (panel + gap) * 0.5f + gap * 0.5f;
            for (var i = 0; i < count; i++)
            {
                var x0 = start + i * (panel + gap);
                _mural.Quad(face.Point(x0, low), face.Point(x0 + panel, low), face.Point(x0 + panel, high), face.Point(x0, high), colors[i % colors.Length]);
            }
            var white = Deco("BandWhite", BandWhite, 0.05f);
            _mural.Quad(face.Point(-face.Width * 0.5f, low - 0.1f), face.Point(face.Width * 0.5f, low - 0.1f),
                face.Point(face.Width * 0.5f, low), face.Point(-face.Width * 0.5f, low), white);
            _mural.Quad(face.Point(-face.Width * 0.5f, high), face.Point(face.Width * 0.5f, high),
                face.Point(face.Width * 0.5f, high + 0.1f), face.Point(-face.Width * 0.5f, high + 0.1f), white);
        }

        private void PaintHalos(Face face, float spacing, float heightFraction, float radius)
        {
            var count = Mathf.Max(1, Mathf.FloorToInt(face.Width / spacing));
            WallHaloCount += count;
            var y = face.Bottom + face.Height * heightFraction;
            for (var i = 0; i < count; i++)
            {
                var x = -face.Width * 0.5f + (i + 0.5f) * face.Width / count;
                if (Mathf.Abs(x) > face.Width * 0.5f - radius - 0.4f) continue;
                var point = face.Point(x, y);
                _mural.Ring(point, face.Tangent, face.Normal, radius, radius * 0.78f, Deco("BandAzurite", BandAzurite, 0.05f));
                _mural.Ring(point, face.Tangent, face.Normal, radius * 0.62f, radius * 0.5f, Deco("BandWhite", BandWhite, 0.05f));
                _mural.Disc(point, face.Tangent, face.Normal, radius * 0.42f, Deco("Halo", HaloGold, 0.05f));
            }
        }

        private void PaintNiche(Face face)
        {
            if (face.Width < 2.6f || face.Height < 2.6f) return;
            const float w = 2.0f;
            const float h = 2.4f;
            // 壁龛按墙面宽度铺开：基准墙宽约 5 米一座，房间放大后长墙按同密度继续排龛，而不是整面墙只留一座。
            const float baseSpacing = 5f;
            var bottom = face.Bottom + 0.5f;
            if (bottom + h > face.Bottom + face.Height - 0.2f) return;
            var frame = Deco("NicheFrame", BandOchre, 0.05f);
            var inner = Deco("NicheInner", NicheRed, 0.06f);
            var halo = Deco("NicheHalo", HaloGold, 0.05f);
            var white = Deco("BandWhite", BandWhite, 0.05f);
            var count = Mathf.Max(1, Mathf.FloorToInt(face.Width / baseSpacing));
            var step = face.Width / count;
            for (var i = 0; i < count; i++)
            {
                var cx = -face.Width * 0.5f + (i + 0.5f) * step;
                _mural.Quad(face.Point(cx - w * 0.5f - 0.18f, bottom - 0.18f), face.Point(cx + w * 0.5f + 0.18f, bottom - 0.18f),
                    face.Point(cx + w * 0.5f + 0.18f, bottom), face.Point(cx - w * 0.5f - 0.18f, bottom), frame);
                _mural.Quad(face.Point(cx - w * 0.5f - 0.18f, bottom + h), face.Point(cx + w * 0.5f + 0.18f, bottom + h),
                    face.Point(cx + w * 0.5f + 0.18f, bottom + h + 0.18f), face.Point(cx - w * 0.5f - 0.18f, bottom + h + 0.18f), frame);
                _mural.Quad(face.Point(cx - w * 0.5f - 0.18f, bottom), face.Point(cx - w * 0.5f, bottom),
                    face.Point(cx - w * 0.5f, bottom + h), face.Point(cx - w * 0.5f - 0.18f, bottom + h), frame);
                _mural.Quad(face.Point(cx + w * 0.5f, bottom), face.Point(cx + w * 0.5f + 0.18f, bottom),
                    face.Point(cx + w * 0.5f + 0.18f, bottom + h), face.Point(cx + w * 0.5f, bottom + h), frame);
                _mural.Quad(face.Point(cx - w * 0.5f, bottom), face.Point(cx + w * 0.5f, bottom),
                    face.Point(cx + w * 0.5f, bottom + h), face.Point(cx - w * 0.5f, bottom + h), inner);
                _mural.Disc(face.Point(cx, bottom + h * 0.62f), face.Tangent, face.Normal, 0.5f, halo);
                _mural.Quad(face.Point(cx - w * 0.62f, bottom - 0.34f), face.Point(cx + w * 0.62f, bottom - 0.34f),
                    face.Point(cx + w * 0.62f, bottom - 0.18f), face.Point(cx - w * 0.62f, bottom - 0.18f), white);
            }

            WallNicheCount += count;
        }

        private void PaintWeather(Face face, float spacing, float scale)
        {
            var count = Mathf.Max(1, Mathf.FloorToInt(face.Width / spacing));
            WallWeatherBlobCount += count;
            var under = Deco("Under", BrickUnder, 0.2f);
            for (var i = 0; i < count; i++)
            {
                var seed = _seed + i * 37 + (int)(face.Bottom * 10f);
                var x = -face.Width * 0.5f + (i + 0.5f) * face.Width / count;
                var y = face.Bottom + (0.25f + 0.5f * Frac(Mathf.Sin(seed * 12.9898f) * 43758.5453f)) * face.Height;
                var radius = scale * (0.5f + Frac(Mathf.Sin(seed * 78.233f) * 12543.123f));
                _mural.Blob(face.Point(x, y), face.Tangent, face.Normal, radius, under);
            }
        }

        // ---- 平台:起落云座、飘带 ----

        private sealed class Pad
        {
            public Vector3 Point;
            public float Top;
        }

        private void DressPlatforms(Room room)
        {
            var platforms = room.Root.Find(RoomBuilder.PlatformsName);
            if (platforms == null) return;
            var pads = new List<Pad>();
            foreach (Transform block in platforms)
            {
                var renderer = block.GetComponent<MeshRenderer>();
                if (renderer == null) continue;
                var center = ToLocal(renderer.bounds.center);
                var size = renderer.bounds.size;
                var top = center.y + size.y * 0.5f;
                if (top < 1.15f) continue; // 低座不画飘带,只当落脚石。
                // 起跳点:顶面上朝向场地中心那条边的中点。
                var hx = size.x * 0.5f;
                var hz = size.z * 0.5f;
                var toCenter = new Vector3(-center.x, 0f, -center.z);
                if (toCenter.sqrMagnitude < 1e-4f) toCenter = Vector3.forward;
                var edge = Mathf.Abs(toCenter.x) >= Mathf.Abs(toCenter.z)
                    ? new Vector3(center.x + Mathf.Sign(toCenter.x) * hx, top, center.z)
                    : new Vector3(center.x, top, center.z + Mathf.Sign(toCenter.z) * hz);
                pads.Add(new Pad { Point = edge, Top = top });
                PaintPad(edge, top);
            }

            var ribbonColors = new[] { RibbonAzurite, RibbonCinnabar, RibbonMalachite, RibbonGold };
            for (var i = 0; i < pads.Count; i++)
            {
                var landing = LandFor(pads[i], pads, room.Bounds.extents, _seed + i * 91);
                var ribbon = Deco("Ribbon" + (i % ribbonColors.Length), ribbonColors[i % ribbonColors.Length], 0.06f);
                _mural.Ribbon(pads[i].Point + Vector3.up * 0.3f, landing, 0.44f, 0.2f, i * 2.1f, ribbon);
                PadRibbonCount++;
            }

            // 两条高空环境飘带,横贯场地,营造壁画的天衣感。
            var half = room.Bounds.extents;
            var wallHeight = room.Bounds.extents.y * 2f;
            _mural.Ribbon(new Vector3(-half.x + 2f, wallHeight * 0.72f, -half.z * 0.4f),
                new Vector3(half.x - 2f, wallHeight * 0.78f, half.z * 0.35f), 0.6f, 0.25f, 5.2f,
                Deco("SkyRibbonA", RibbonAzurite, 0.04f), arc: 1.1f, wave: 0.9f);
            _mural.Ribbon(new Vector3(-half.x + 3f, wallHeight * 0.84f, half.z * 0.5f),
                new Vector3(half.x - 3f, wallHeight * 0.8f, -half.z * 0.45f), 0.5f, 0.2f, 9.7f,
                Deco("SkyRibbonB", CloudWhite, 0.04f), arc: 1.4f, wave: 1.1f);
        }

        private void PaintPad(Vector3 edge, float top)
        {
            var point = new Vector3(edge.x, top + 0.02f, edge.z);
            _mural.Disc(point, Vector3.right, Vector3.forward, 0.85f, Deco("Pad", CloudWhite, 0.1f));
            _mural.Ring(point + Vector3.up * 0.005f, Vector3.right, Vector3.forward, 1.0f, 0.85f, Deco("BandCinnabar", BandCinnabar, 0.05f));
            _mural.ScrollCloud(point + Vector3.right * 1.15f, Vector3.right, Vector3.forward, 0.5f, Deco("PadCloud", CloudWhite, 0.12f));
        }

        private static Vector3 LandFor(Pad pad, List<Pad> pads, Vector3 half, int seed)
        {
            // 落点:优先别的更高台座的起跳点;否则朝场地中心方向的地面点。
            var best = default(Vector3);
            var bestDistance = float.MaxValue;
            for (var i = 0; i < pads.Count; i++)
            {
                if (ReferenceEquals(pads[i], pad)) continue;
                var distance = Vector3.Distance(pads[i].Point, pad.Point);
                if (distance < bestDistance && distance >= 4f)
                {
                    bestDistance = distance;
                    best = pads[i].Point;
                }
            }
            if (bestDistance < float.MaxValue) return best + Vector3.up * 0.25f;
            var toCenter = new Vector3(-pad.Point.x, 0f, -pad.Point.z);
            if (toCenter.sqrMagnitude < 1e-4f) toCenter = Vector3.forward;
            toCenter.Normalize();
            var reach = Mathf.Clamp(6.5f + Frac(Mathf.Sin(seed * 31.7f) * 9631.4f) * 3f, 5f, 10f);
            var landing = new Vector3(pad.Point.x, 0f, pad.Point.z) + toCenter * reach;
            landing.x = Mathf.Clamp(landing.x, -half.x + 2.5f, half.x - 2.5f);
            landing.z = Mathf.Clamp(landing.z, -half.y + 2.5f, half.y - 2.5f);
            return landing + Vector3.up * 0.25f;
        }

        // ---- 地面:莲座环、门边卷云 ----

        private void DressGround(Room room)
        {
            var half = room.Bounds.extents;
            var rings = new[] { BandCinnabar, BandWhite, BandAzurite, HaloGold };
            // 地面莲座环按面积生成：放大后按房间比例的平方补足数量，房间中部不显空。
            var ringCount = Mathf.Max(2, RoomScaleDensity.AreaCount(2, _scale));
            GroundRingCount = ringCount;
            for (var m = 0; m < ringCount; m++)
            {
                var seed = _seed + m * 57;
                var x = (Frac(Mathf.Sin(seed * 12.9898f) * 43758.5453f) * 2f - 1f) * (half.x - 8f);
                var z = (Frac(Mathf.Sin(seed * 78.233f) * 12543.123f) * 2f - 1f) * (half.y - 7f);
                var point = new Vector3(x, 0.012f + (m % 8) * 0.001f, z);
                var radii = new[] { 2.3f, 1.7f, 1.1f, 0.55f };
                for (var i = 0; i < radii.Length; i++)
                {
                    var inner = i + 1 < radii.Length ? radii[i + 1] : 0f;
                    // 莲座环平铺在地面（XZ 平面），不是竖立的半圆拱。
                    _mural.Ring(point, Vector3.right, Vector3.forward, radii[i], inner, Deco("FloorRing" + i, rings[i], 0.08f));
                }
            }

            // 门内两侧各一朵卷云,提示出入口。
            foreach (var door in room.Doors)
            {
                var inward = door.Inward;
                var side = Vector3.Cross(inward, Vector3.up);
                var basePoint = ToLocal(door.Position + inward * 1.6f);
                for (var s = -1; s <= 1; s += 2)
                {
                    _mural.ScrollCloud(new Vector3(basePoint.x + side.x * s * 1.9f, 0.02f, basePoint.z + side.z * s * 1.9f),
                        side, Vector3.forward, 0.62f, Deco("DoorCloud", CloudWhite, 0.12f));
                }
            }

            // 中场簇装饰：复用核心层按面积生成的中场掩体簇中心（仅战斗房有），每簇铺一座莲座小环与一朵卷云，
            // 让放大后的房间中场在掩体之间也有本世界的矿彩布景，而不是只靠随机散点。
            if (_layout != null && _layout.MidfieldClusters != null && _layout.MidfieldClusters.Count > 0)
            {
                var clusterColors = new[] { BandAzurite, BandMalachite, BandCinnabar, HaloGold };
                for (var c = 0; c < _layout.MidfieldClusters.Count; c++)
                {
                    var cluster = _layout.MidfieldClusters[c];
                    var point = new Vector3(cluster.x, 0.014f + c * 0.001f, cluster.y);
                    _mural.Ring(point, Vector3.right, Vector3.forward, 2.6f, 2.0f, Deco("ClusterRingA", BandOchre, 0.08f));
                    _mural.Ring(point, Vector3.right, Vector3.forward, 1.8f, 1.2f,
                        Deco("ClusterRingB" + (c % clusterColors.Length), clusterColors[c % clusterColors.Length], 0.08f));
                    _mural.Disc(point, Vector3.right, Vector3.forward, 0.55f, Deco("ClusterDisc", CloudWhite, 0.1f));
                    var angle = c * 2.39996f;
                    var cloudPoint = point + new Vector3(Mathf.Cos(angle) * 5.2f, 0f, Mathf.Sin(angle) * 5.2f);
                    _mural.ScrollCloud(cloudPoint, Vector3.right, Vector3.forward, 0.9f, Deco("ClusterCloud", CloudWhite, 0.12f));
                    MidfieldClustersUsed++;
                    MidfieldDecorCount += 2;
                }
            }
        }

        // ---- 几何批处理 ----

        private sealed class Face
        {
            public Vector3 Center;
            public Vector3 Normal;
            public Vector3 Tangent;
            public float Width;
            public float Bottom;
            public float Height;
            public float Offset;

            public Vector3 Point(float along, float y) =>
                Center + Tangent * along + Vector3.up * (y - Center.y) + Normal * Offset;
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

        private sealed class Mural
        {
            private readonly Dictionary<Material, List<Vector3>> _vertices = new Dictionary<Material, List<Vector3>>();
            private readonly Dictionary<Material, List<int>> _indices = new Dictionary<Material, List<int>>();

            public int TriangleCount
            {
                get
                {
                    var total = 0;
                    foreach (var list in _indices.Values) total += list.Count / 3;
                    return total;
                }
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material material)
            {
                var n = Vertices(material).Count;
                Add(material, a); Add(material, b); Add(material, c); Add(material, d);
                Indices(material).Add(n); Indices(material).Add(n + 1); Indices(material).Add(n + 2);
                Indices(material).Add(n); Indices(material).Add(n + 2); Indices(material).Add(n + 3);
            }

            /// <summary>双面四边形:飘带这类空中条带两面都要看得见。</summary>
            public void DoubleQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material material)
            {
                Quad(a, b, c, d, material);
                Quad(d, c, b, a, material);
            }

            public void Ring(Vector3 center, Vector3 tangent, Vector3 normal, float outer, float inner, Material material)
            {
                const int segments = 24;
                for (var i = 0; i < segments; i++)
                {
                    var a0 = i * 2f * Mathf.PI / segments;
                    var a1 = (i + 1) * 2f * Mathf.PI / segments;
                    var p0 = center + (tangent * Mathf.Cos(a0) + normal * Mathf.Sin(a0)) * outer;
                    var p1 = center + (tangent * Mathf.Cos(a1) + normal * Mathf.Sin(a1)) * outer;
                    if (inner <= 0f)
                    {
                        Quad(center, p0, p1, center, material);
                        continue;
                    }
                    var p2 = center + (tangent * Mathf.Cos(a1) + normal * Mathf.Sin(a1)) * inner;
                    var p3 = center + (tangent * Mathf.Cos(a0) + normal * Mathf.Sin(a0)) * inner;
                    Quad(p0, p1, p2, p3, material);
                }
            }

            public void Disc(Vector3 center, Vector3 u, Vector3 v, float radius, Material material)
            {
                const int segments = 24;
                for (var i = 0; i < segments; i++)
                {
                    var a0 = i * 2f * Mathf.PI / segments;
                    var a1 = (i + 1) * 2f * Mathf.PI / segments;
                    Quad(center,
                        center + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * radius,
                        center + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * radius,
                        center, material);
                }
            }

            /// <summary>螺旋卷云:平面上的阿基米德螺线条带。</summary>
            public void Spiral(Vector3 center, Vector3 u, Vector3 v, float r0, float r1, float turns, float width, Material material)
            {
                const int steps = 36;
                Vector3? previousLeft = null;
                Vector3? previousRight = null;
                for (var i = 0; i <= steps; i++)
                {
                    var t = i / (float)steps;
                    var angle = t * turns * 2f * Mathf.PI;
                    var radius = Mathf.Lerp(r0, r1, t);
                    var p = center + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius;
                    var taper = width * (1f - 0.6f * t);
                    var dir = (u * -Mathf.Sin(angle) + v * Mathf.Cos(angle)).normalized;
                    var left = p + dir * taper * 0.5f;
                    var right = p - dir * taper * 0.5f;
                    if (previousLeft.HasValue) DoubleQuad(previousLeft.Value, previousRight.Value, right, left, material);
                    previousLeft = left;
                    previousRight = right;
                }
            }

            public void ScrollCloud(Vector3 center, Vector3 u, Vector3 v, float radius, Material material) =>
                Spiral(center, u, v, radius * 0.22f, radius, 1.6f, radius * 0.3f, material);

            /// <summary>不规则剥落块:噪声半径的多边形。</summary>
            public void Blob(Vector3 center, Vector3 u, Vector3 v, float radius, Material material)
            {
                const int segments = 9;
                for (var i = 0; i < segments; i++)
                {
                    var a0 = i * 2f * Mathf.PI / segments;
                    var a1 = (i + 1) * 2f * Mathf.PI / segments;
                    var r0 = radius * (0.6f + 0.4f * Frac(Mathf.Sin(a0 * 12.9898f + center.x) * 43758.5453f));
                    var r1 = radius * (0.6f + 0.4f * Frac(Mathf.Sin(a1 * 78.233f + center.z) * 12543.123f));
                    var p0 = center + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * r0;
                    var p1 = center + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * r1;
                    Quad(center, p0, p1, center, material);
                }
            }

            /// <summary>飘带:从 start 到 end 的弧形条带,带横向波浪,双面。</summary>
            public void Ribbon(Vector3 start, Vector3 end, float widthStart, float widthEnd, float phase, Material material, float arc = 1f, float wave = 0.5f)
            {
                var span = end - start;
                var horizontal = new Vector3(span.x, 0f, span.z);
                var distance = horizontal.magnitude;
                if (distance < 1e-3f) return;
                var right = Vector3.Cross(horizontal.normalized, Vector3.up);
                if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
                right.Normalize();
                var control = (start + end) * 0.5f + Vector3.up * (distance * 0.22f * arc + 1.2f);
                const int steps = 22;
                Vector3? previousLeft = null;
                Vector3? previousRight = null;
                for (var i = 0; i <= steps; i++)
                {
                    var t = i / (float)steps;
                    var p = Bezier(start, control, end, t) + right * (Mathf.Sin(t * Mathf.PI * 2.5f + phase) * wave * Mathf.Sin(t * Mathf.PI));
                    var width = Mathf.Lerp(widthStart, widthEnd, t);
                    var side = Vector3.Cross(BezierTangent(start, control, end, t), Vector3.up);
                    if (side.sqrMagnitude < 1e-6f) side = right;
                    side.Normalize();
                    var left = p + side * width * 0.5f;
                    var r = p - side * width * 0.5f;
                    if (previousLeft.HasValue) DoubleQuad(previousLeft.Value, previousRight.Value, r, left, material);
                    previousLeft = left;
                    previousRight = r;
                }
            }

            private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
            {
                var u = 1f - t;
                return a * (u * u) + b * (2f * u * t) + c * (t * t);
            }

            private static Vector3 BezierTangent(Vector3 a, Vector3 b, Vector3 c, float t)
            {
                var u = 1f - t;
                return (b - a) * (2f * u) + (c - b) * (2f * t);
            }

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

            public void FlushAll(Transform root, List<Object> owned)
            {
                var index = 0;
                foreach (var pair in _vertices)
                {
                    if (pair.Value.Count == 0) continue;
                    var mesh = new Mesh { name = "Dunhuang Decor " + index };
                    owned.Add(mesh);
                    mesh.SetVertices(pair.Value);
                    mesh.SetTriangles(_indices[pair.Key].ToArray(), 0);
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    var go = new GameObject("Dunhuang Decor " + index);
                    go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = pair.Key;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    index++;
                }
            }
        }

        public void Dispose()
        {
            if (_root == null) return;
            if (_sky != null && RenderSettings.skybox == _sky) RenderSettings.skybox = _oldSky;
            foreach (var pair in _originals)
            {
                if (pair.Key != null) pair.Key.sharedMaterial = pair.Value;
            }
            _originals.Clear();
            if (_pastoral != null) _pastoral.gameObject.SetActive(true);
            if (_light != null)
            {
                RoomObjects.Destroy(_light.gameObject);
                _light = null;
            }
            _root.SetActive(false);
            RoomObjects.Destroy(_root);
            foreach (var asset in _owned) RoomObjects.Destroy(asset);
            _owned.Clear();
            _decoCache.Clear();
            _root = null;
        }
    }
}
