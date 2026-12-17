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
    /// 皮影戏世界的场景美术:暖色幕布背光、镂空剪影、灯笼与光晕。
    /// 围墙(幕布)染成亮暖纸色,地面、掩体与道具(前景)压暗,灯笼与剪影沿场地周长按间距均分,
    /// 灯排、幕帘、戏箱等额外装饰从房间几何(墙、平台、掩体)与模板特征推导,数量统一按
    /// <see cref="RoomScaleDensity"/> 由基准房间尺寸换算(不设会截断放大后密度的硬上限),
    /// 并复用核心层按面积生成的中场簇 <see cref="RoomLayout.MidfieldClusters"/> 摆放戏箱与皮影立牌。
    /// 灯笼位置同时供 <see cref="ShadowPlayWorld"/> 的"借光"规则判定。
    /// </summary>
    internal sealed class ShadowPlayScenery : IDisposable
    {
        /// <summary>光晕半径(米):规则与地面光晕共用。</summary>
        public const float HaloRadius = 8f;

        private const int MaxLanternLights = 12;

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        // ---- 皮影戏色表:暖色幕布亮、前景暗 ----
        private static readonly Color PaperWarm = Rgb(248, 220, 162);
        private static readonly Color PaperWash = Rgb(232, 190, 116);
        private static readonly Color ShadowWarm = Rgb(198, 152, 100);
        private static readonly Color GroundBase = Rgb(78, 50, 36);
        private static readonly Color GroundWash = Rgb(60, 38, 28);
        private static readonly Color CoverBase = Rgb(46, 30, 24);
        private static readonly Color CoverWash = Rgb(66, 42, 32);
        private static readonly Color StageBase = Rgb(146, 98, 56);
        private static readonly Color StageWash = Rgb(120, 76, 44);
        private static readonly Color StageTop = Rgb(176, 122, 70);
        private static readonly Color RampBase = Rgb(120, 80, 48);
        private static readonly Color RampWash = Rgb(98, 64, 38);
        private static readonly Color CurtainBase = Rgb(132, 46, 38);
        private static readonly Color CurtainWash = Rgb(98, 32, 28);
        private static readonly Color LanternGlow = new Color(1f, 0.80f, 0.44f);
        private static readonly Color HaloGlow = new Color(1f, 0.58f, 0.24f);
        private static readonly Color SilhouetteDark = new Color(0.05f, 0.025f, 0.02f);
        private static readonly Color WarmWood = new Color(0.34f, 0.22f, 0.14f);

        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly Dictionary<string, Material> _decoCache = new Dictionary<string, Material>();
        private readonly List<Vector3> _lanternPositions = new List<Vector3>();
        private readonly Material _oldSky = RenderSettings.skybox;
        private Material _sky;
        private readonly Texture _grain;
        private readonly Transform _pastoral;
        private readonly Vector3 _origin;
        private readonly float _halfX;
        private readonly float _halfZ;
        private readonly float _height;
        private readonly float _scale;
        private readonly RoomLayout _layout;
        private GameObject _root;
        private Light _light;
        private int _realLights;
        private bool _disposed;

        /// <summary>场地里所有灯笼的世界坐标(灯芯中心)。</summary>
        public IReadOnlyList<Vector3> LanternPositions => _lanternPositions;

        /// <summary>按周长换算出的外墙灯笼候选数(避让门前)。</summary>
        public int LanternCandidates { get; private set; }

        /// <summary>按周长换算出的外墙剪影候选数(避让门前)。</summary>
        public int SilhouetteCandidates { get; private set; }

        /// <summary>实际落地的外墙剪影板数量。</summary>
        public int SilhouetteCount { get; private set; }

        /// <summary>实际落地的平台脚灯数量。</summary>
        public int FootlightCount { get; private set; }

        /// <summary>实际落地的戏箱数量(掩体顶箱 + 外墙落地箱 + 中场簇戏箱)。</summary>
        public int CrateCount { get; private set; }

        /// <summary>实际落地的中场簇装饰件数(戏箱与皮影立牌)。</summary>
        public int ClusterDecorationCount { get; private set; }

        /// <summary>摆上装饰的中场簇数量。</summary>
        public int ClusterCount { get; private set; }

        private struct Side
        {
            public bool AlongX;
            public float Fixed;
            public float From;
            public float To;
            public Vector3 Inward;

            public Vector3 Point(float t, float inset) => AlongX
                ? new Vector3(t, 0f, Fixed + Inward.z * inset)
                : new Vector3(Fixed + Inward.x * inset, 0f, t);

            public float Length => To - From;
        }

        public ShadowPlayScenery(Room room, Texture grain, RoomLayout layout = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _grain = grain;
            _layout = layout;
            _origin = room.Bounds.center - Vector3.up * room.Bounds.extents.y;
            _halfX = room.Bounds.extents.x;
            _halfZ = room.Bounds.extents.z;
            _height = room.Bounds.extents.y * 2f;
            _scale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;

            _root = new GameObject("ShadowPlay Scenery");
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = _origin;
            _root.transform.rotation = Quaternion.identity;

            var generic = room.Root.Find(RoomBuilder.SceneryName);
            if (generic != null && generic.gameObject.activeSelf)
            {
                _pastoral = generic;
                _pastoral.gameObject.SetActive(false);
            }

            try
            {
                var ground = Pigment("Ground", GroundBase, GroundWash, null, 0f, 0.1f);
                var screen = Pigment("Screen", PaperWarm, PaperWash, Rgb(252, 238, 206), 0.35f, 0.16f);
                var curtain = Pigment("Curtain", CurtainBase, CurtainWash, null, 0f, 0.12f);
                var cover = Pigment("Cover", CoverBase, CoverWash, null, 0f, 0.08f);
                var stage = Pigment("Stage", StageBase, StageWash, StageTop, 0.5f, 0.12f);
                var ramp = Pigment("Ramp", RampBase, RampWash, null, 0f, 0.12f);

                Replace(room, RoomBuilder.GroundName, ground);
                Replace(room, RoomBuilder.PerimeterName, screen);
                Replace(room, RoomBuilder.WallsName, curtain);
                Replace(room, RoomBuilder.CoverName, cover);
                Replace(room, RoomBuilder.PlatformsName, stage);
                Replace(room, RoomBuilder.RampsName, ramp);

                BuildSky();
                BuildLight();
                DressWalls(room);
                DressInterior(room);
                DressMidfieldClusters(room);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // ---- 材质 ----

        private Material Pigment(string name, Color pigment, Color wash, Color? top, float topBlend, float grain)
        {
            var recipe = new WatercolorRecipe
            {
                BaseColor = pigment,
                WashColor = wash,
                ColorVariation = 0.72f,
                WashScale = 9f,
                WashStrength = 0.16f,
                ShadowTint = ShadowWarm,
                PaperColor = PaperWarm,
                PaperShow = 0.18f,
                PaperGrain = grain,
                DistanceWash = 0f,
            };
            if (top.HasValue)
            {
                recipe.TopColor = top.Value;
                recipe.TopBlend = topBlend;
            }

            var material = recipe.CreateMaterial(_grain);
            material.name = "ShadowPlay " + name;
            _owned.Add(material);
            return material;
        }

        private Material Glow(string name, Color color, float intensity)
        {
            var key = "glow|" + name + "|" + color.r + "," + color.g + "," + color.b + "|" + intensity;
            if (_decoCache.TryGetValue(key, out var cached)) return cached;
            var material = new Material(ShardsShaders.Cel) { name = "ShadowPlay " + name };
            material.SetColor("_BaseColor", Color.black);
            material.SetColor("_EmissionColor", new Color(color.r * intensity, color.g * intensity, color.b * intensity, 1f));
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_PaperGrain", 0f);
            _decoCache[key] = material;
            _owned.Add(material);
            return material;
        }

        private Material Flat(string name, Color color)
        {
            var key = "flat|" + name + "|" + color.r + "," + color.g + "," + color.b;
            if (_decoCache.TryGetValue(key, out var cached)) return cached;
            var material = new Material(ShardsShaders.Cel) { name = "ShadowPlay " + name };
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", Color.black);
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_PaperGrain", 0f);
            _decoCache[key] = material;
            _owned.Add(material);
            return material;
        }

        private void Replace(Room room, string group, Material material)
        {
            var node = room.Root.Find(group);
            if (node == null) return;
            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                if (!_originals.ContainsKey(renderer)) _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = material;
            }
        }

        private void BuildSky()
        {
            _sky = new Material(ShardsShaders.WatercolorSky) { name = "ShadowPlay Sky" };
            _owned.Add(_sky);
            _sky.SetTexture("_PaperNoise", _grain);
            _sky.SetColor("_ZenithColor", Rgb(58, 30, 24));
            _sky.SetColor("_HorizonColor", Rgb(196, 118, 56));
            _sky.SetColor("_GroundColor", Rgb(64, 36, 26));
            _sky.SetColor("_CloudColor", Rgb(240, 182, 104));
            _sky.SetColor("_CloudShadeColor", Rgb(156, 92, 58));
            _sky.SetFloat("_CloudCoverage", 0.28f);
            RenderSettings.skybox = _sky;
        }

        private void BuildLight()
        {
            _light = new GameObject("ShadowPlay Light").AddComponent<Light>();
            _light.transform.SetParent(_root.transform, false);
            _light.type = LightType.Directional;
            _light.color = new Color(1f, 0.82f, 0.58f);
            _light.intensity = 0.62f;
            _light.shadows = LightShadows.Soft;
            _light.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
        }

        // ---- 外墙:灯笼、地面光晕、剪影板(全部按周长与边长均分) ----

        private Side[] Sides()
        {
            return new[]
            {
                new Side { AlongX = true, Fixed = _halfZ - 1.0f, From = -_halfX + 2f, To = _halfX - 2f, Inward = Vector3.back },
                new Side { AlongX = true, Fixed = -_halfZ + 1.0f, From = -_halfX + 2f, To = _halfX - 2f, Inward = Vector3.forward },
                new Side { AlongX = false, Fixed = _halfX - 1.0f, From = -_halfZ + 2f, To = _halfZ - 2f, Inward = Vector3.left },
                new Side { AlongX = false, Fixed = -_halfX + 1.0f, From = -_halfZ + 2f, To = _halfZ - 2f, Inward = Vector3.right },
            };
        }

        private void DressWalls(Room room)
        {
            var lanternHeight = Mathf.Clamp(_height - 2.4f, 2.6f, 3.6f);
            var inset = 0.15f * _scale;
            var halo = 3.4f * Mathf.Sqrt(_scale);
            foreach (var side in Sides())
            {
                var length = side.Length;
                if (length < 4f) continue;

                // 灯笼:基准房间每 ~11 米一盏,按 RoomScaleDensity 由基准边长换算到放大后(不设上限);离墙按放大比例内缩,避免大灯笼穿墙。
                var baseSpan = (side.AlongX ? _halfX : _halfZ) * 2f / _scale;
                var baseLanterns = Mathf.Max(1, Mathf.RoundToInt(baseSpan / 11f));
                var lanterns = Mathf.Max(1, RoomScaleDensity.PerimeterCount(baseLanterns, _scale));
                LanternCandidates += lanterns;
                for (var i = 0; i < lanterns; i++)
                {
                    var t = Mathf.Lerp(side.From, side.To, (i + 0.5f) / lanterns);
                    var basePoint = side.Point(t, inset);
                    if (NearDoor(room, basePoint, 2.8f * _scale)) continue;
                    AddLantern(basePoint + Vector3.up * lanternHeight, _lanternPositions.Count);
                    Primitive(PrimitiveType.Cylinder, "Light Pool", basePoint + Vector3.up * 0.03f, Quaternion.identity,
                        new Vector3(halo, 0.012f, halo), Glow("Halo", HaloGlow, 0.30f));
                }

                // 镂空剪影:基准房间每 ~16 米一块,按 RoomScaleDensity 换算数量,贴在亮幕布前 0.35 米处。
                var baseSilhouettes = Mathf.Max(1, Mathf.RoundToInt(baseSpan / 16f));
                var silhouettes = Mathf.Max(1, RoomScaleDensity.PerimeterCount(baseSilhouettes, _scale));
                SilhouetteCandidates += silhouettes;
                for (var i = 0; i < silhouettes; i++)
                {
                    var t = Mathf.Lerp(side.From, side.To, (i + 0.5f) / silhouettes);
                    var point = side.Point(t, -0.65f);
                    if (NearDoor(room, point, 2.2f * _scale)) continue;
                    AddSilhouette(point, side.AlongX, i);
                    SilhouetteCount++;
                }
            }
        }

        private void AddLantern(Vector3 local, int index)
        {
            // 横向随场地比例放大,高度受限(层高不变),避免大灯笼碰顶;比例 1 时尺寸与原来一致。
            var horizontal = Mathf.Min(_scale, 3f);
            var vertical = Mathf.Min(_scale, 2.2f);
            _lanternPositions.Add(_origin + local);
            Primitive(PrimitiveType.Sphere, "Lantern", local, Quaternion.identity,
                new Vector3(0.62f * horizontal, 0.78f * vertical, 0.62f * horizontal), Glow("LanternGlow", LanternGlow, 1.4f));
            Primitive(PrimitiveType.Cylinder, "Lantern Cap", local + Vector3.up * 0.44f * vertical, Quaternion.identity,
                new Vector3(0.3f * horizontal, 0.05f * vertical, 0.3f * horizontal), Flat("LanternCap", WarmWood));
            var dropTop = Mathf.Max(local.y + 0.5f, _height - 0.15f);
            var cord = Mathf.Max(0.25f, dropTop - local.y - 0.35f * vertical);
            var cordWidth = 0.04f * Mathf.Min(_scale, 3f);
            Primitive(PrimitiveType.Cube, "Lantern Cord", local + Vector3.up * (0.4f * vertical + cord * 0.5f), Quaternion.identity,
                new Vector3(cordWidth, cord, cordWidth), Flat("Cord", WarmWood));

            if (_realLights < MaxLanternLights && index % 4 == 0)
            {
                _realLights++;
                var go = new GameObject("Lantern Light");
                go.transform.SetParent(_root.transform, false);
                go.transform.localPosition = local;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.72f, 0.4f);
                light.intensity = 1.4f;
                light.range = 13f * Mathf.Min(_scale, 2.5f);
                light.shadows = LightShadows.None;
            }
        }

        private void AddSilhouette(Vector3 wallPoint, bool wallAlongX, int variant)
        {
            var dark = Flat("Silhouette", SilhouetteDark);
            var rotation = wallAlongX ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);
            var width = (1.7f + (variant % 3) * 0.25f) * _scale;
            var height = Mathf.Min(2.4f * _scale, _height * 0.55f);
            var thickness = 0.05f * Mathf.Min(_scale, 3f);
            var center = wallPoint + Vector3.up * (1.15f + height * 0.5f);
            Primitive(PrimitiveType.Cube, "Silhouette", center, rotation,
                new Vector3(width, height, thickness), dark);
            // 皮影人物的侧影头与操纵杆,朝向随墙边旋转,尺寸按放大比例但不超过板高。
            var headSize = Mathf.Min(0.52f * _scale, height * 0.8f);
            var headOffset = rotation * new Vector3(width * 0.32f, height * 0.5f - headSize * 0.35f, 0f);
            Primitive(PrimitiveType.Sphere, "Silhouette Head", center + headOffset, rotation,
                new Vector3(headSize, headSize, 0.08f * Mathf.Min(_scale, 3f)), dark);
            var rodOffset = rotation * new Vector3(-width * 0.25f, -(height * 0.5f + 0.35f), 0f);
            var rodWidth = 0.06f * Mathf.Min(_scale, 4f);
            Primitive(PrimitiveType.Cube, "Silhouette Rod", center + rodOffset, rotation,
                new Vector3(rodWidth, 1.1f, rodWidth), dark);
        }

        // ---- 场内装饰:从模板特征与房间几何推导 ----

        private void DressInterior(Room room)
        {
            var id = room.TemplateId ?? string.Empty;
            if (id.Contains("lantern-corridor")) DressLanternCorridor(room);
            else if (id.Contains("stage-backstage")) DressStage(room);
            else if (id.Contains("prop-vault")) DressPropVault(room);
        }

        private void DressLanternCorridor(Room room)
        {
            // 灯影长廊:沿长轴在南北两排灯列上均匀挂灯,上方加横梁;灯列数量按 RoomScaleDensity 由基准长度换算(不设上限)。
            var baseRowCount = Mathf.Max(2, Mathf.RoundToInt(_halfX * 2f / (_scale * 8f)));
            var count = Mathf.Max(2, RoomScaleDensity.PerimeterCount(baseRowCount, _scale));
            var rowZ = _halfZ * 0.74f;
            var rowHalo = 2.8f * Mathf.Sqrt(_scale);
            for (var r = 0; r < 2; r++)
            {
                var z = r == 0 ? rowZ : -rowZ;
                for (var i = 0; i < count; i++)
                {
                    var x = Mathf.Lerp(-_halfX + 3f, _halfX - 3f, (i + 0.5f) / count);
                    var basePoint = new Vector3(x, 0f, z);
                    if (NearDoor(room, basePoint, 2.6f * _scale)) continue;
                    var local = new Vector3(x, Mathf.Clamp(_height - 1.6f, 2.4f, 4.0f), z);
                    AddLantern(local, _lanternPositions.Count);
                    Primitive(PrimitiveType.Cylinder, "Light Pool", new Vector3(x, 0.035f + r * 0.004f, z), Quaternion.identity,
                        new Vector3(rowHalo, 0.012f, rowHalo), Glow("Halo", HaloGlow, 0.26f));
                }
            }

            // 横梁数量保持基准间距(按放大比例折算回基准长度),沿跨度对称分布,避免近景横梁挡满视野。
            var beams = Mathf.Max(2, Mathf.RoundToInt(_halfX * 2f / (9f * _scale)));
            var beamSize = 0.34f * Mathf.Min(_scale, 2.5f);
            for (var i = 0; i < beams; i++)
            {
                var x = Mathf.Lerp(-_halfX + 3f, _halfX - 3f, i / (float)(beams - 1));
                Primitive(PrimitiveType.Cube, "Beam", new Vector3(x, _height - 0.65f, 0f), Quaternion.identity,
                    new Vector3(beamSize, beamSize, _halfZ * 2f - 2f), Flat("Beam", WarmWood));
            }
        }

        private void DressStage(Room room)
        {
            // 戏台前后台:隔幕墙挂深红幕帘条(沿墙长均分),各平台顶沿装一圈脚灯(按周长均分)。
            var walls = room.Root.Find(RoomBuilder.WallsName);
            if (walls != null)
            {
                foreach (Transform block in walls)
                {
                    var renderer = block.GetComponent<MeshRenderer>();
                    if (renderer == null) continue;
                    var center = renderer.bounds.center - _origin;
                    var size = renderer.bounds.size;
                    var alongX = size.x >= size.z;
                    var length = alongX ? size.x : size.z;
                    if (length < 1.2f) continue;
                    var baseCount = Mathf.Max(2, Mathf.RoundToInt(length / _scale / 2.6f));
                    var count = Mathf.Max(2, RoomScaleDensity.PerimeterCount(baseCount, _scale));
                    for (var i = 0; i < count; i++)
                    {
                        var t = Mathf.Lerp(-length * 0.5f, length * 0.5f, (i + 0.5f) / count);
                        var pos = alongX
                            ? new Vector3(center.x + t, size.y * 0.62f, center.z)
                            : new Vector3(center.x, size.y * 0.62f, center.z + t);
                        var scale = alongX
                            ? new Vector3(length / count * 0.62f, size.y * 0.62f, size.z + 0.22f)
                            : new Vector3(size.x + 0.22f, size.y * 0.62f, length / count * 0.62f);
                        Primitive(PrimitiveType.Cube, "Curtain Strip", pos, Quaternion.identity, scale,
                            Flat("CurtainStrip", new Color(0.36f, 0.09f, 0.08f)));
                    }
                }
            }

            var platforms = room.Root.Find(RoomBuilder.PlatformsName);
            if (platforms != null)
            {
                foreach (Transform block in platforms)
                {
                    var renderer = block.GetComponent<MeshRenderer>();
                    if (renderer == null) continue;
                    var center = renderer.bounds.center - _origin;
                    var size = renderer.bounds.size;
                    var top = center.y + size.y * 0.5f;
                    var perimeter = 2f * (size.x + size.z);
                    var baseCount = Mathf.Max(4, Mathf.RoundToInt(perimeter / _scale / 5f));
                    var count = Mathf.Max(4, RoomScaleDensity.PerimeterCount(baseCount, _scale));
                    FootlightCount += count;
                    var inset = 0.45f * Mathf.Min(_scale, 4f);
                    var ax = Mathf.Max(0.2f, size.x * 0.5f - inset);
                    var az = Mathf.Max(0.2f, size.z * 0.5f - inset);
                    var bulb = 0.26f * Mathf.Min(_scale, 4f);
                    var lift = 0.22f * Mathf.Min(_scale, 2f);
                    for (var i = 0; i < count; i++)
                    {
                        var p = PerimeterPoint(center.x, center.z, ax, az, i / (float)count);
                        Primitive(PrimitiveType.Sphere, "Footlight", new Vector3(p.x, top + lift, p.y), Quaternion.identity,
                            new Vector3(bulb, bulb, bulb), Glow("Footlight", LanternGlow, 1.1f));
                    }
                }
            }
        }

        private void DressPropVault(Room room)
        {
            // 道具库房:掩体顶上按长边均分堆小戏箱(数量由几何推导),沿外墙再摆一圈落地戏箱(按周长均分,避开门口)。
            var cover = room.Root.Find(RoomBuilder.CoverName);
            if (cover != null)
            {
                var index = 0;
                foreach (Transform block in cover)
                {
                    var renderer = block.GetComponent<MeshRenderer>();
                    if (renderer == null) continue;
                    var center = renderer.bounds.center - _origin;
                    var size = renderer.bounds.size;
                    // 只在本模板原有的大掩体(放大 ×5 后的戏箱/货架)顶上堆箱;核心层按面积补的小掩体不堆大箱。
                    if (Mathf.Max(size.x, size.z) < 4f) continue;
                    var top = center.y + size.y * 0.5f;
                    var alongX = size.x >= size.z;
                    var longSide = alongX ? size.x : size.z;
                    var count = Mathf.Max(1, Mathf.RoundToInt(longSide / (1.8f * _scale)));
                    CrateCount += count;
                    for (var i = 0; i < count; i++)
                    {
                        var k = index * 7 + i * 3;
                        var t = Mathf.Lerp(-longSide * 0.5f, longSide * 0.5f, (i + 0.5f) / count);
                        var crate = 0.55f + Frac(Mathf.Sin(k * 12.9898f) * 43758.5453f) * 0.35f;
                        var crateXZ = crate * _scale;
                        var crateY = crate * Mathf.Min(_scale, 1.6f);
                        var pos = alongX
                            ? new Vector3(center.x + t, top + crateY * 0.5f, center.z)
                            : new Vector3(center.x, top + crateY * 0.5f, center.z + t);
                        Primitive(PrimitiveType.Cube, "Crate", pos, Quaternion.Euler(0f, (k % 17) - 8f, 0f),
                            new Vector3(crateXZ, crateY, crateXZ), Flat("Crate", new Color(0.24f, 0.15f, 0.1f)));
                    }

                    index++;
                }
            }

            foreach (var side in Sides())
            {
                var length = side.Length;
                if (length < 4f) continue;
                var baseCrates = Mathf.Max(1, Mathf.RoundToInt(length / _scale / 14f));
                var crates = Mathf.Max(1, RoomScaleDensity.PerimeterCount(baseCrates, _scale));
                for (var i = 0; i < crates; i++)
                {
                    var t = Mathf.Lerp(side.From, side.To, (i + 0.5f) / crates);
                    var point = side.Point(t, 0.55f * _scale);
                    if (NearDoor(room, point, 3.2f * _scale)) continue;
                    CrateCount++;
                    var k = i * 5 + side.AlongX.GetHashCode() + (int)Mathf.Round(side.Fixed * 3f);
                    var crate = 0.8f + Frac(Mathf.Sin(k * 78.233f) * 12543.123f) * 0.45f;
                    var crateXZ = crate * _scale;
                    var crateY = crate * Mathf.Min(_scale, 1.6f);
                    Primitive(PrimitiveType.Cube, "Floor Crate", point + Vector3.up * (crateY * 0.5f),
                        Quaternion.Euler(0f, (k % 23) - 11f, 0f), new Vector3(crateXZ, crateY, crateXZ), Flat("Crate", new Color(0.24f, 0.15f, 0.1f)));
                }
            }
        }

        // ---- 中场簇装饰:复用核心层 RoomLayout.MidfieldClusters ----

        /// <summary>
        /// 复用核心层按面积生成的中场簇中心(每簇已围 2–3 块角色尺度小掩体):在簇旁空地摆一只皮影立牌与两只戏箱,
        /// 让放大后的中场除了小掩体也有本世界的布景;位置避开既有几何、浮空平台与已摆的装饰。
        /// </summary>
        private void DressMidfieldClusters(Room room)
        {
            if (_layout == null || _layout.MidfieldClusters == null || _layout.MidfieldClusters.Count == 0) return;
            var offsets = new[]
            {
                new Vector2(2.7f, 2.7f), new Vector2(-2.7f, 2.7f),
                new Vector2(2.7f, -2.7f), new Vector2(-2.7f, -2.7f),
            };
            var used = new List<Vector2>();
            var crateMaterial = Flat("ClusterCrate", new Color(0.26f, 0.17f, 0.11f));
            var dark = Flat("Silhouette", SilhouetteDark);
            var index = 0;
            foreach (var cluster in _layout.MidfieldClusters)
            {
                var placed = 0;
                foreach (var offset in offsets)
                {
                    if (placed >= 3) break;
                    var point = cluster + offset;
                    if (!ClusterSpotFree(point, 1.0f, used)) continue;
                    used.Add(point);
                    if (placed == 0)
                    {
                        AddClusterCutout(point, index, dark);
                    }
                    else
                    {
                        var k = index * 11 + placed * 7;
                        var size = 0.95f + Frac(Mathf.Sin(k * 17.13f) * 2743.7f) * 0.35f;
                        Primitive(PrimitiveType.Cube, "Cluster Crate", new Vector3(point.x, size * 0.5f, point.y),
                            Quaternion.Euler(0f, (k % 19) - 9f, 0f), new Vector3(size, size, size), crateMaterial);
                        CrateCount++;
                    }

                    placed++;
                    ClusterDecorationCount++;
                }

                if (placed > 0) ClusterCount++;
                index++;
            }
        }

        private void AddClusterCutout(Vector2 point, int variant, Material dark)
        {
            var yaw = (variant * 53) % 180 - 90f;
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            var width = 0.8f + (variant % 3) * 0.12f;
            var height = 1.5f;
            var center = new Vector3(point.x, 0.18f + height * 0.5f, point.y);
            Primitive(PrimitiveType.Cube, "Cluster Cutout", center, rotation,
                new Vector3(width, height, 0.06f), dark);
            var head = 0.42f;
            var headOffset = rotation * new Vector3(width * 0.32f, height * 0.5f - head * 0.35f, 0f);
            Primitive(PrimitiveType.Sphere, "Cluster Cutout Head", center + headOffset, rotation,
                new Vector3(head, head, 0.07f), dark);
            Primitive(PrimitiveType.Cube, "Cluster Cutout Rod", center + rotation * new Vector3(-width * 0.25f, -(height * 0.5f + 0.16f), 0f), rotation,
                new Vector3(0.06f, 0.6f, 0.06f), dark);
        }

        private bool ClusterSpotFree(Vector2 point, float clearance, List<Vector2> used)
        {
            if (Mathf.Abs(point.x) > _halfX - 2f || Mathf.Abs(point.y) > _halfZ - 2f) return false;
            foreach (var other in used)
            {
                if (Vector2.Distance(other, point) < 1.8f) return false;
            }

            if (_layout == null) return true;
            if (RoomGeometry.SupportHeight(_layout, point, 0f) > 0.02f) return false;
            foreach (var box in _layout.Cover)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return false;
            }
            foreach (var box in _layout.Walls)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return false;
            }
            foreach (var box in _layout.Platforms)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return false;
            }
            foreach (var ramp in _layout.Ramps)
            {
                if (RoomGeometry.DistanceToFootprint(ramp.Center, ramp.Size, ramp.Yaw, point) < clearance) return false;
            }

            return true;
        }

        // ---- 工具 ----

        private GameObject Primitive(PrimitiveType type, string name, Vector3 localPosition, Quaternion localRotation,
            Vector3 localScale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = localScale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            return go;
        }

        private bool NearDoor(Room room, Vector3 localPoint, float radius)
        {
            var doors = room.Doors;
            for (var i = 0; i < doors.Count; i++)
            {
                var p = doors[i].Position - _origin;
                var dx = p.x - localPoint.x;
                var dz = p.z - localPoint.z;
                if (dx * dx + dz * dz < radius * radius) return true;
            }

            return false;
        }

        private static Vector2 PerimeterPoint(float cx, float cz, float ax, float az, float u)
        {
            var total = 4f * (ax + az);
            var d = Frac(u) * total;
            if (d < 2f * ax) return new Vector2(cx - ax + d, cz - az);
            d -= 2f * ax;
            if (d < 2f * az) return new Vector2(cx + ax, cz - az + d);
            d -= 2f * az;
            if (d < 2f * ax) return new Vector2(cx + ax - d, cz + az);
            d -= 2f * ax;
            return new Vector2(cx - ax, cz + az - d);
        }

        private static float Frac(float v) => v - Mathf.Floor(v);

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
            if (_pastoral != null) _pastoral.gameObject.SetActive(true);
            if (_light != null && _light.gameObject != null) RoomObjects.Destroy(_light.gameObject);
            _light = null;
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
            _decoCache.Clear();
            _lanternPositions.Clear();
        }
    }
}
