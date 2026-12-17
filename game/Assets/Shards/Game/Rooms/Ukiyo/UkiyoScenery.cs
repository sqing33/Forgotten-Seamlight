using System;
using System.Collections.Generic;
using Shards.Core.Randomness;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 浮世绘世界的木版布景:把房间几何按靛蓝、朱红、赭石平涂重新染色(只换这个房间的材质副本),
    /// 场地外摆层叠浪形的远景浪脊、一轮朱红日轮,滩面按周长撒退潮泡沫、按面积铺潮池与沙纹,
    /// 并复用核心层按面积生成的中场掩体簇补本世界的装饰。放大后数量走 RoomScaleDensity、不设上限,
    /// 物件大小随房间比例开方(√scale),房间不显空旷也不缩成小点。
    /// 天空用同一份水彩天空着色器换浮世绘配色;全部材质与网格归它所有,Dispose 时还原并销毁,
    /// 不改动任何共享渲染资源。
    /// </summary>
    public sealed class UkiyoScenery : IDisposable
    {
        /// <summary>退潮泡沫的基础数量(沿周长,×房间比例)。</summary>
        public const int BaseTideFoam = 14;

        /// <summary>潮池的面密度:每多少平方米一处(按实际场地面积换算,不设上限)。</summary>
        public const float TidePoolAreaStep = 260f;

        /// <summary>沙纹的面密度:每多少平方米一道(按实际场地面积换算,不设上限)。</summary>
        public const float SandRippleAreaStep = 95f;

        /// <summary>岸边芦苇的基础簇数(沿周长,×房间比例)。</summary>
        public const int BaseShoreReeds = 12;

        // 木版套色:纸白、赭石沙、靛蓝墙、礁石青、栈木褐、浪三层靛、泡沫白、朱红。
        private static readonly Color Paper = new Color32(240, 233, 210, 255);
        private static readonly Color SandOchre = new Color32(224, 202, 160, 255);
        private static readonly Color SandWash = new Color32(186, 166, 130, 255);
        private static readonly Color SandRipple = new Color32(176, 146, 110, 255);
        private static readonly Color SandRippleWash = new Color32(150, 120, 90, 255);
        private static readonly Color IndigoDeep = new Color32(28, 46, 86, 255);
        private static readonly Color IndigoWall = new Color32(43, 66, 112, 255);
        private static readonly Color ReefSlate = new Color32(74, 86, 98, 255);
        private static readonly Color ReefWash = new Color32(46, 56, 68, 255);
        private static readonly Color PierWood = new Color32(172, 114, 76, 255);
        private static readonly Color PierWash = new Color32(126, 80, 52, 255);
        private static readonly Color WaveDeep = new Color32(30, 56, 104, 255);
        private static readonly Color WaveMid = new Color32(58, 94, 146, 255);
        private static readonly Color WavePale = new Color32(126, 158, 196, 255);
        private static readonly Color Foam = new Color32(238, 242, 236, 255);
        private static readonly Color Vermilion = new Color32(206, 74, 52, 255);

        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly Material _oldSky = RenderSettings.skybox;
        private readonly List<Vector3> _decorations = new List<Vector3>();
        private Material _sky;
        private readonly GameObject _root = new GameObject("Ukiyo Landscape");
        private readonly Transform _pastoral;
        private readonly float _scale;
        private readonly float _unit;
        private readonly float _rise;
        private readonly RoomLayout _layout;
        private readonly Vector3 _rootPosition;

        /// <summary>按周长生成的退潮泡沫圆斑数量。</summary>
        public int TideFoamCount { get; private set; }

        /// <summary>按面积生成的潮池数量。</summary>
        public int TidePoolCount { get; private set; }

        /// <summary>按面积生成的沙纹数量(每道可含数条弧线)。</summary>
        public int SandRippleCount { get; private set; }

        /// <summary>按周长生成的岸边芦苇簇数量。</summary>
        public int ShoreReedCount { get; private set; }

        /// <summary>复用到的核心层中场掩体簇数量。</summary>
        public int MidfieldClusterCount { get; private set; }

        /// <summary>围绕中场簇摆放的装饰数量。</summary>
        public int MidfieldDressingCount { get; private set; }

        /// <summary>地面布景总数(潮池、沙纹、退潮泡沫、芦苇、中场簇装饰)。</summary>
        public int TotalDecorationCount =>
            TideFoamCount + TidePoolCount + SandRippleCount + ShoreReedCount + MidfieldDressingCount;

        /// <summary>地面布景的世界坐标(测试核对密度与中场簇覆盖用)。</summary>
        public IReadOnlyList<Vector3> Decorations => _decorations;

        /// <summary>按周长该生成多少退潮泡沫(从实际房间比例推导,不设上限)。</summary>
        public static int ExpectedTideFoam(float roomScale) =>
            Mathf.Max(BaseTideFoam, RoomScaleDensity.PerimeterCount(BaseTideFoam, roomScale));

        /// <summary>按面积该生成多少潮池(从实际场地面积推导,不设上限)。</summary>
        public static int ExpectedTidePools(Vector2 arenaSize) =>
            Mathf.Max(2, RoomScaleDensity.FromArea(1f / TidePoolAreaStep, arenaSize));

        /// <summary>按面积该生成多少沙纹(从实际场地面积推导,不设上限)。</summary>
        public static int ExpectedSandRipples(Vector2 arenaSize) =>
            Mathf.Max(6, RoomScaleDensity.FromArea(1f / SandRippleAreaStep, arenaSize));

        /// <summary>按周长该生成多少岸边芦苇簇(从实际房间比例推导,不设上限)。</summary>
        public static int ExpectedShoreReeds(float roomScale) =>
            Mathf.Max(6, RoomScaleDensity.PerimeterCount(BaseShoreReeds, roomScale));

        public UkiyoScenery(Room room, Texture grain, ulong seed, RoomLayout layout = null)
        {
            _scale = room.ScaleFactor > 1f ? room.ScaleFactor : 1f;
            _unit = Mathf.Sqrt(_scale);
            _rise = Mathf.Pow(_scale, 0.75f);
            // 只接受与房间同一比例尺的布局;比例不一致时宁可不复用几何,避免用放大坐标去碰未放大的点。
            _layout = layout != null && Mathf.Approximately(layout.ScaleFactor, _scale) ? layout : null;
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;
            _rootPosition = _root.transform.position;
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
                        BaseColor = pigment, WashColor = wash, PaperColor = Paper, PaperGrain = 0.12f,
                        PaperShow = 0.05f, ShadowTint = new Color(0.72f, 0.76f, 0.82f), DistanceWash = 0f,
                    };
                    var material = recipe.CreateMaterial(grain);
                    material.name = name;
                    _owned.Add(material);
                    return material;
                }

                var sand = Wash("Ukiyo Sand", SandOchre, SandWash);
                var outer = Wash("Ukiyo Outer Wall", IndigoDeep, IndigoDeep);
                var wall = Wash("Ukiyo Wall", IndigoWall, IndigoDeep);
                var reef = Wash("Ukiyo Reef", ReefSlate, ReefWash);
                var pier = Wash("Ukiyo Pier", PierWood, PierWash);
                var ripple = Wash("Ukiyo Sand Ripple", SandRipple, SandRippleWash);
                Replace(room, RoomBuilder.GroundName, sand);
                Replace(room, RoomBuilder.PerimeterName, outer);
                Replace(room, RoomBuilder.WallsName, wall);
                Replace(room, RoomBuilder.CoverName, reef);
                Replace(room, RoomBuilder.PlatformsName, pier);
                Replace(room, RoomBuilder.RampsName, pier);

                var deep = Wash("Ukiyo Wave Deep", WaveDeep, WaveDeep);
                var mid = Wash("Ukiyo Wave Mid", WaveMid, WaveMid);
                var pale = Wash("Ukiyo Wave Pale", WavePale, WavePale);
                var foam = Wash("Ukiyo Foam", Foam, Foam);
                var seal = Wash("Ukiyo Vermilion", Vermilion, Vermilion);
                BuildBackdrop(room, deep, mid, pale, foam, seal, seed);
                BuildGroundDressing(room, pale, foam, deep, ripple, seed);
                DressMidfieldClusters(room, pale, foam);

                var gateExit = Wash("Ukiyo Gate Indigo", IndigoWall, IndigoDeep);
                BuildDoors(room, seal, gateExit, pale);

                _sky = new Material(Shards.Game.Rendering.ShardsShaders.WatercolorSky) { name = "Ukiyo Sky" };
                _owned.Add(_sky);
                _sky.SetTexture("_PaperNoise", grain);
                _sky.SetColor("_ZenithColor", IndigoDeep);
                _sky.SetColor("_HorizonColor", Paper);
                _sky.SetColor("_GroundColor", SandWash);
                _sky.SetColor("_CloudColor", Paper);
                _sky.SetColor("_CloudShadeColor", WavePale);
                RenderSettings.skybox = _sky;
            }
            catch
            {
                Dispose();
                throw;
            }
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

        /// <summary>场地外的层叠浪脊、朱红日轮与滩面泡沫;坐标相对房间地面中心,尺寸随房间比例放大。</summary>
        private void BuildBackdrop(Room room, Material deep, Material mid, Material pale, Material foam, Material seal, ulong seed)
        {
            var half = room.Bounds.extents;
            var random = new Rng(unchecked(seed + 7919));
            var u = _unit;
            var v = _rise;

            // 北面三道浪脊:近深远淡,顶边随正弦起伏,像套印的浪形。
            AddBand("Ridge North Deep", 2 * half.x + 34f * u, 4.6f * v, 0.0f, new Vector3(0f, 0f, half.z + 5.5f * u), deep);
            AddBand("Ridge North Mid", 2 * half.x + 40f * u, 7.0f * v, 0.37f, new Vector3(0f, 0f, half.z + 11f * u), mid);
            AddBand("Ridge North Pale", 2 * half.x + 46f * u, 9.6f * v, 0.71f, new Vector3(0f, 0f, half.z + 17.5f * u), pale);
            AddCrestFoam("Ridge Foam", 2 * half.x + 34f * u, 4.6f * v, 0.0f, new Vector3(0f, 0f, half.z + 5.2f * u), foam);

            // 东西两面各两道,收住侧方的视线。
            AddBand("Ridge East Mid", 2 * half.z + 30f * u, 5.2f * v, 0.21f, new Vector3(half.x + 6f * u, 0f, 0f), mid, 90f);
            AddBand("Ridge East Pale", 2 * half.z + 36f * u, 7.8f * v, 0.63f, new Vector3(half.x + 12f * u, 0f, 0f), pale, 90f);
            AddBand("Ridge West Mid", 2 * half.z + 30f * u, 5.2f * v, 0.44f, new Vector3(-half.x - 6f * u, 0f, 0f), mid, 90f);
            AddBand("Ridge West Pale", 2 * half.z + 36f * u, 7.8f * v, 0.86f, new Vector3(-half.x - 12f * u, 0f, 0f), pale, 90f);

            // 朱红日轮:西北高空,木版画的标志性色块。
            AddSun("Vermilion Sun", 4.4f * u, new Vector3(-half.x - 9f * u, 12.5f * v, half.z + 15f * u), seal);

            // 滩面退潮泡沫:沿围墙内侧撒一圈白纸色圆斑,提示浪扫过的痕迹。
            var discs = new List<Vector3>();
            var indices = new List<int>();
            // 退潮泡沫沿周长分布：房间水平放大后按周长比例补足数量，密度不下降。
            var foamCount = ExpectedTideFoam(_scale);
            for (var i = 0; i < foamCount; i++)
            {
                var edge = random.NextInt(4);
                var along = random.NextFloat() - 0.5f;
                var inset = (0.9f + random.NextFloat() * 1.8f) * u;
                var center = edge switch
                {
                    0 => new Vector3(along * 2 * half.x, 0.02f, half.z - inset),
                    1 => new Vector3(along * 2 * half.x, 0.02f, -half.z + inset),
                    2 => new Vector3(half.x - inset, 0.02f, along * 2 * half.z),
                    _ => new Vector3(-half.x + inset, 0.02f, along * 2 * half.z),
                };
                var radius = (0.35f + random.NextFloat() * 0.5f) * u;
                AddDisc(discs, indices, center, radius);
                RecordDecoration(center);
            }

            TideFoamCount = foamCount;
            AddMesh("Tide Foam", discs, indices, foam);
        }

        /// <summary>
        /// 滩面内部布景:潮池与沙纹按面积生成,岸边芦苇按周长生成。
        /// 数量经 <see cref="RoomScaleDensity"/> 推导、不设上限;尺寸随比例开方,放大后不显空旷。
        /// </summary>
        private void BuildGroundDressing(Room room, Material pale, Material foam, Material deep, Material ripplePaint, ulong seed)
        {
            var half = new Vector2(room.Bounds.extents.x, room.Bounds.extents.z);
            var arena = new Vector2(room.Bounds.size.x, room.Bounds.size.z);
            var random = new Rng(unchecked(seed + 104729));
            var u = _unit;

            // 潮池:按面积铺在滩面,浅潮蓝池面配一圈泡沫碎点。
            var poolTarget = ExpectedTidePools(arena);
            var poolVerts = new List<Vector3>();
            var poolIndices = new List<int>();
            var rimVerts = new List<Vector3>();
            var rimIndices = new List<int>();
            var poolPlaced = new List<Vector2>();
            var poolAttempts = 0;
            while (TidePoolCount < poolTarget && poolAttempts++ < poolTarget * 12)
            {
                if (!TrySampleGround(half, random, 2.6f * u, 4.6f * u, poolPlaced, out var p))
                {
                    continue;
                }

                var radius = (0.8f + random.NextFloat() * 0.9f) * u;
                AddBlob(poolVerts, poolIndices, new Vector3(p.x, 0.016f, p.y), radius, 11, random);
                var rimCount = 3 + random.NextInt(2);
                for (var k = 0; k < rimCount; k++)
                {
                    var angle = random.NextFloat() * Mathf.PI * 2f;
                    var reach = radius * (0.84f + random.NextFloat() * 0.28f);
                    var rim = new Vector3(p.x + Mathf.Cos(angle) * reach, 0.021f, p.y + Mathf.Sin(angle) * reach);
                    AddDisc(rimVerts, rimIndices, rim, (0.12f + random.NextFloat() * 0.16f) * u);
                }

                TidePoolCount++;
                RecordDecoration(new Vector3(p.x, 0f, p.y));
                poolPlaced.Add(p);
            }

            if (poolVerts.Count > 0) AddMesh("Tide Pools", poolVerts, poolIndices, pale);
            if (rimVerts.Count > 0) AddMesh("Tide Pool Rim", rimVerts, rimIndices, foam);

            // 沙纹:按面积铺 1–2 道细弧线,像木版刻出的退潮纹理。
            var rippleTarget = ExpectedSandRipples(arena);
            var rippleVerts = new List<Vector3>();
            var rippleIndices = new List<int>();
            var ripplePlaced = new List<Vector2>();
            var rippleAttempts = 0;
            while (SandRippleCount < rippleTarget && rippleAttempts++ < rippleTarget * 10)
            {
                if (!TrySampleGround(half, random, 1.6f * u, 1.9f * u, ripplePlaced, out var p))
                {
                    continue;
                }

                var yaw = random.NextFloat() * Mathf.PI * 2f;
                var length = (1.6f + random.NextFloat() * 1.6f) * u;
                var bend = (0.35f + random.NextFloat() * 0.5f) * u;
                AddRipple(rippleVerts, rippleIndices, p.x, 0.018f, p.y, yaw, length, bend, 0.11f * u);
                if (random.NextFloat() < 0.62f)
                {
                    var side = new Vector2(-Mathf.Sin(yaw), Mathf.Cos(yaw)) * (0.34f * u);
                    AddRipple(rippleVerts, rippleIndices, p.x + side.x, 0.018f, p.y + side.y, yaw,
                        length * 0.82f, bend * 0.9f, 0.09f * u);
                }

                SandRippleCount++;
                RecordDecoration(new Vector3(p.x, 0f, p.y));
                ripplePlaced.Add(p);
            }

            if (rippleVerts.Count > 0) AddMesh("Sand Ripples", rippleVerts, rippleIndices, ripplePaint);

            // 岸边芦苇:沿围墙内侧按周长成簇,细长深靛剪影让场地边缘有层次。
            var reedTarget = ExpectedShoreReeds(_scale);
            var reedVerts = new List<Vector3>();
            var reedIndices = new List<int>();
            var reedPlaced = new List<Vector2>();
            var reedAttempts = 0;
            while (ShoreReedCount < reedTarget && reedAttempts++ < reedTarget * 16)
            {
                if (!TrySampleRing(half, random, 1.2f * u, 5.2f * u, 2.0f * u, reedPlaced, out var p))
                {
                    continue;
                }

                var blades = 3 + random.NextInt(3);
                for (var b = 0; b < blades; b++)
                {
                    var off = random.NextFloat() * Mathf.PI * 2f;
                    var spread = random.NextFloat() * 0.28f * u;
                    var height = (0.7f + random.NextFloat() * 0.75f) * u;
                    var lean = new Vector2(Mathf.Cos(off), Mathf.Sin(off)) * (0.12f + random.NextFloat() * 0.22f) * u;
                    AddBlade(reedVerts, reedIndices,
                        new Vector3(p.x + Mathf.Cos(off) * spread, 0f, p.y + Mathf.Sin(off) * spread),
                        height, 0.055f * u, lean.x, lean.y);
                }

                ShoreReedCount++;
                RecordDecoration(new Vector3(p.x, 0f, p.y));
                reedPlaced.Add(p);
            }

            if (reedVerts.Count > 0) AddMesh("Shore Reeds", reedVerts, reedIndices, deep);
        }

        /// <summary>
        /// 复用核心层按面积生成的中场簇中心(<see cref="RoomLayout.MidfieldClusters"/>):
        /// 每簇旁铺一圈潮池与泡沫,让 ×5 后的中场不只有掩体而没有本画风的布景。
        /// </summary>
        private void DressMidfieldClusters(Room room, Material pale, Material foam)
        {
            if (_layout == null || _layout.MidfieldClusters == null || _layout.MidfieldClusters.Count == 0)
            {
                return;
            }

            var half = new Vector2(room.Bounds.extents.x, room.Bounds.extents.z);
            var seed = 7919;
            foreach (var c in _layout.Id ?? string.Empty)
            {
                seed = unchecked((seed ^ c) * 16777619);
            }

            var random = new Rng(unchecked((ulong)(uint)seed + 15485863UL));
            var u = _unit;
            var offsets = new[]
            {
                new Vector2(2.7f, 0f), new Vector2(-2.7f, 0f), new Vector2(0f, 2.7f), new Vector2(0f, -2.7f),
                new Vector2(2.4f, 2.4f), new Vector2(-2.4f, 2.4f), new Vector2(2.4f, -2.4f), new Vector2(-2.4f, -2.4f),
                new Vector2(3.5f, 1.2f), new Vector2(-3.5f, -1.2f),
            };
            var verts = new List<Vector3>();
            var indices = new List<int>();
            var rimVerts = new List<Vector3>();
            var rimIndices = new List<int>();

            foreach (var cluster in _layout.MidfieldClusters)
            {
                MidfieldClusterCount++;
                var placed = 0;
                var start = random.NextInt(offsets.Length);
                for (var i = 0; i < offsets.Length && placed < 2; i++)
                {
                    var p = cluster + offsets[(start + i) % offsets.Length];
                    if (Mathf.Abs(p.x) > half.x - 1.4f * u || Mathf.Abs(p.y) > half.y - 1.4f * u) continue;
                    if (!IsOpenGround(p, 0.2f)) continue;

                    var radius = (0.9f + random.NextFloat() * 0.5f) * u;
                    AddBlob(verts, indices, new Vector3(p.x, 0.024f, p.y), radius, 9, random);
                    var angle = random.NextFloat() * Mathf.PI * 2f;
                    AddDisc(rimVerts, rimIndices,
                        new Vector3(p.x + Mathf.Cos(angle) * radius * 0.9f, 0.027f, p.y + Mathf.Sin(angle) * radius * 0.9f),
                        0.16f * u);
                    MidfieldDressingCount++;
                    RecordDecoration(new Vector3(p.x, 0f, p.y));
                    placed++;
                }

                if (placed == 0)
                {
                    // 四周被几何占满时退到簇心铺一枚平贴泡沫:不挡路,也保证簇心附近有本世界布景。
                    AddDisc(rimVerts, rimIndices, new Vector3(cluster.x, 0.024f, cluster.y), 1.2f * u);
                    MidfieldDressingCount++;
                    RecordDecoration(new Vector3(cluster.x, 0f, cluster.y));
                }
            }

            if (verts.Count > 0) AddMesh("Midfield Tide Pools", verts, indices, pale);
            if (rimVerts.Count > 0) AddMesh("Midfield Foam", rimVerts, rimIndices, foam);
        }

        private void RecordDecoration(Vector3 local)
        {
            _decorations.Add(_rootPosition + new Vector3(local.x, 0f, local.z));
        }

        /// <summary>这个位置离房间已有几何、出生点、出现点、门与奖励点是否够远(留出 clearance 余量)。</summary>
        private bool IsOpenGround(Vector2 point, float clearance)
        {
            if (_layout == null)
            {
                return true;
            }

            if (RoomGeometry.SupportHeight(_layout, point, 0f) > 0.05f) return false;
            foreach (var box in _layout.Walls)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance + 0.5f) return false;
            }

            foreach (var box in _layout.Cover)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance + 0.5f) return false;
            }

            foreach (var box in _layout.Platforms)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance + 0.5f) return false;
            }

            foreach (var ramp in _layout.Ramps)
            {
                if (RoomGeometry.DistanceToFootprint(ramp.Center, ramp.Size, ramp.Yaw, point) < clearance + 0.5f) return false;
            }

            var player = new Vector2(_layout.PlayerSpawn.Position.x, _layout.PlayerSpawn.Position.z);
            if (Vector2.Distance(point, player) < 1.6f + clearance) return false;
            foreach (var door in _layout.Doors)
            {
                if (Vector2.Distance(point, door.Position) < 2.0f + clearance) return false;
            }

            foreach (var spawn in _layout.EnemySpawns)
            {
                if (Vector2.Distance(point, new Vector2(spawn.Position.x, spawn.Position.z)) < 1.2f + clearance) return false;
            }

            if (Vector2.Distance(point, new Vector2(_layout.RewardSpot.x, _layout.RewardSpot.z)) < 1.8f + clearance) return false;
            return true;
        }

        private bool TrySampleGround(Vector2 half, Rng random, float margin, float minSpacing, List<Vector2> placed, out Vector2 point)
        {
            var limitX = Mathf.Max(0.1f, half.x - margin);
            var limitZ = Mathf.Max(0.1f, half.y - margin);
            for (var attempt = 0; attempt < 24; attempt++)
            {
                var candidate = new Vector2(
                    (random.NextFloat() * 2f - 1f) * limitX,
                    (random.NextFloat() * 2f - 1f) * limitZ);
                if (!IsOpenGround(candidate, 0.35f)) continue;
                var tooNear = false;
                foreach (var other in placed)
                {
                    if (Vector2.Distance(candidate, other) < minSpacing)
                    {
                        tooNear = true;
                        break;
                    }
                }

                if (tooNear) continue;
                point = candidate;
                return true;
            }

            point = Vector2.zero;
            return false;
        }

        private bool TrySampleRing(Vector2 half, Rng random, float insetMin, float insetMax, float minSpacing, List<Vector2> placed, out Vector2 point)
        {
            for (var attempt = 0; attempt < 24; attempt++)
            {
                var edge = random.NextInt(4);
                var along = random.NextFloat() - 0.5f;
                var inset = insetMin + random.NextFloat() * (insetMax - insetMin);
                var usableX = Mathf.Max(0.1f, half.x - inset);
                var usableZ = Mathf.Max(0.1f, half.y - inset);
                var candidate = edge switch
                {
                    0 => new Vector2(along * 2f * usableX, half.y - inset),
                    1 => new Vector2(along * 2f * usableX, -half.y + inset),
                    2 => new Vector2(half.x - inset, along * 2f * usableZ),
                    _ => new Vector2(-half.x + inset, along * 2f * usableZ),
                };
                if (!IsOpenGround(candidate, 0.9f)) continue;
                var tooNear = false;
                foreach (var other in placed)
                {
                    if (Vector2.Distance(candidate, other) < minSpacing)
                    {
                        tooNear = true;
                        break;
                    }
                }

                if (tooNear) continue;
                point = candidate;
                return true;
            }

            point = Vector2.zero;
            return false;
        }

        private void AddBand(string name, float width, float height, float phase, Vector3 position, Material paint, float yaw = 0f)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var segments = 30;
            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var x = (t - 0.5f) * width;
                var wave = 0.72f + 0.28f * Mathf.Sin(t * Mathf.PI * 6f + phase * Mathf.PI * 2f);
                var top = height * wave;
                // 双面:正面朝场地,背面给侧向镜头。
                vertices.Add(new Vector3(x, 0f, 0f));
                vertices.Add(new Vector3(x, top, 0f));
                vertices.Add(new Vector3(x, 0f, 0.06f));
                vertices.Add(new Vector3(x, top, 0.06f));
            }

            for (var i = 0; i < segments; i++)
            {
                var a = i * 4;
                // 正面两个三角
                indices.Add(a); indices.Add(a + 1); indices.Add(a + 5);
                indices.Add(a); indices.Add(a + 5); indices.Add(a + 4);
                // 背面两个三角
                indices.Add(a + 2); indices.Add(a + 6); indices.Add(a + 7);
                indices.Add(a + 2); indices.Add(a + 7); indices.Add(a + 3);
            }

            var mesh = BuildMesh(name, vertices, indices);
            AddMeshObject(name, mesh, position, yaw, paint);
        }

        private void AddCrestFoam(string name, float width, float height, float phase, Vector3 position, Material paint)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var segments = 30;
            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var x = (t - 0.5f) * width;
                var wave = 0.72f + 0.28f * Mathf.Sin(t * Mathf.PI * 6f + phase * Mathf.PI * 2f);
                var crest = height * wave;
                vertices.Add(new Vector3(x, crest - 0.1f, 0f));
                vertices.Add(new Vector3(x, crest + 0.34f, 0f));
            }

            for (var i = 0; i < segments; i++)
            {
                var a = i * 2;
                indices.Add(a); indices.Add(a + 1); indices.Add(a + 3);
                indices.Add(a); indices.Add(a + 3); indices.Add(a + 2);
            }

            var mesh = BuildMesh(name, vertices, indices);
            AddMeshObject(name, mesh, position, 0f, paint);
        }

        private void AddSun(string name, float radius, Vector3 position, Material paint)
        {
            // 双面:前后各一套顶点(沿法线错开 5 厘米)。共用顶点会让 RecalculateNormals
            // 把两面法线相消归零,日轮在光照下就是一枚黑洞。
            const int segments = 26;
            var vertices = new List<Vector3> { Vector3.zero, new Vector3(0f, 0f, -0.05f) };
            for (var i = 0; i <= segments; i++)
            {
                var angle = i / (float)segments * Mathf.PI * 2f;
                vertices.Add(new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f));
            }
            for (var i = 0; i <= segments; i++)
            {
                var angle = i / (float)segments * Mathf.PI * 2f;
                vertices.Add(new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, -0.05f));
            }
            var front = 2;
            var back = 2 + segments + 1;
            var indices = new List<int>();
            for (var i = 0; i < segments; i++)
            {
                indices.Add(0); indices.Add(front + i); indices.Add(front + i + 1);
                indices.Add(1); indices.Add(back + i + 1); indices.Add(back + i);
            }

            var mesh = BuildMesh(name, vertices, indices);
            AddMeshObject(name, mesh, position, 180f, paint);
        }

        private static void AddDisc(List<Vector3> vertices, List<int> indices, Vector3 center, float radius)
        {
            const int segments = 9;
            var start = vertices.Count;
            vertices.Add(center);
            for (var i = 0; i <= segments; i++)
            {
                var angle = i / (float)segments * Mathf.PI * 2f;
                vertices.Add(center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }

            // 从上往下看顺时针绕序,面法线朝上;水彩着色器 Cull Back,反绕会被整片剔掉。
            for (var i = 1; i <= segments; i++)
            {
                indices.Add(start);
                indices.Add(start + i + 1);
                indices.Add(start + i);
            }
        }

        private static void AddBlob(List<Vector3> vertices, List<int> indices, Vector3 center, float radius, int segments, Rng random)
        {
            var start = vertices.Count;
            vertices.Add(center);
            var first = radius * (0.86f + random.NextFloat() * 0.24f);
            for (var i = 0; i <= segments; i++)
            {
                var r = i == segments ? first : radius * (0.86f + random.NextFloat() * 0.28f);
                var angle = i / (float)segments * Mathf.PI * 2f;
                vertices.Add(center + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r));
            }

            for (var i = 1; i <= segments; i++)
            {
                indices.Add(start);
                indices.Add(start + i + 1);
                indices.Add(start + i);
            }
        }

        private static void AddRipple(List<Vector3> vertices, List<int> indices, float x, float y, float z,
            float yaw, float length, float bend, float width)
        {
            const int segments = 8;
            var start = vertices.Count;
            var direction = new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw));
            var side = new Vector2(-direction.y, direction.x);
            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var along = (t - 0.5f) * length;
                var bow = bend * (1f - Mathf.Pow(2f * t - 1f, 2f)) * 0.5f;
                var center = new Vector2(x, z) + direction * along + side * bow;
                var left = center - side * (width * 0.5f);
                var right = center + side * (width * 0.5f);
                vertices.Add(new Vector3(left.x, y, left.y));
                vertices.Add(new Vector3(right.x, y, right.y));
            }

            for (var i = 0; i < segments; i++)
            {
                var l0 = start + i * 2;
                var r0 = l0 + 1;
                var l1 = l0 + 2;
                var r1 = l0 + 3;
                indices.Add(l0); indices.Add(r0); indices.Add(r1);
                indices.Add(l0); indices.Add(r1); indices.Add(l1);
            }
        }

        private static void AddBlade(List<Vector3> vertices, List<int> indices, Vector3 baseCenter, float height, float width, float leanX, float leanZ)
        {
            var apex = new Vector3(baseCenter.x + leanX, baseCenter.y + height, baseCenter.z + leanZ);
            var b0 = new Vector3(baseCenter.x - width, baseCenter.y, baseCenter.z - width);
            var b1 = new Vector3(baseCenter.x + width, baseCenter.y, baseCenter.z - width);
            var b2 = new Vector3(baseCenter.x, baseCenter.y, baseCenter.z + width);
            var inside = new Vector3(baseCenter.x, baseCenter.y + height * 0.35f, baseCenter.z);
            AddOutwardTriangle(vertices, indices, b0, b1, apex, inside);
            AddOutwardTriangle(vertices, indices, b1, b2, apex, inside);
            AddOutwardTriangle(vertices, indices, b2, b0, apex, inside);
        }

        private static void AddOutwardTriangle(List<Vector3> vertices, List<int> indices, Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
        {
            var normal = Vector3.Cross(b - a, c - a);
            var outward = (a + b + c) / 3f - inside;
            if (Vector3.Dot(normal, outward) < 0f)
            {
                var swap = b;
                b = c;
                c = swap;
            }

            var start = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
        }

        private static Mesh BuildMesh(string name, List<Vector3> vertices, List<int> indices)
        {
            var mesh = new Mesh { name = name, vertices = vertices.ToArray(), triangles = indices.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void AddMeshObject(string name, Mesh mesh, Vector3 position, float yaw, Material paint)
        {
            _owned.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterial = paint;
        }

        private void AddMesh(string name, List<Vector3> vertices, List<int> indices, Material paint)
        {
            var mesh = BuildMesh(name, vertices, indices);
            AddMeshObject(name, mesh, Vector3.zero, 0f, paint);
        }

        /// <summary>门表现:RoomBuilder 只为田园世界摆门布景,浮世绘房间只有门位 socket;
        /// 这里补鸟居式门标——入口朱红、出口靛蓝,地上再压一条门槛,出入口一眼可辨。
        /// 门标不挂碰撞体:不挡走路,也不挡浪的遮挡射线。</summary>
        private void BuildDoors(Room room, Material entryPaint, Material exitPaint, Material thresholdPaint)
        {
            foreach (var door in room.Doors)
            {
                var paint = door.Role == RoomDoorRole.Entry ? entryPaint : exitPaint;
                var inward = door.Inward;
                inward.y = 0f;
                inward.Normalize();
                var across = new Vector3(-inward.z, 0f, inward.x);
                var yaw = Mathf.Atan2(inward.x, inward.z);
                var basePos = door.Position + inward * 0.4f;

                AddBox("Gate Post L", basePos - across * 1.5f + Vector3.up * 1.6f, new Vector3(0.3f, 3.2f, 0.3f), yaw, paint);
                AddBox("Gate Post R", basePos + across * 1.5f + Vector3.up * 1.6f, new Vector3(0.3f, 3.2f, 0.3f), yaw, paint);
                AddBox("Gate Lintel", basePos + Vector3.up * 3.35f, new Vector3(3.8f, 0.34f, 0.42f), yaw, paint);
                AddBox("Gate Beam", basePos + Vector3.up * 2.7f, new Vector3(3.1f, 0.24f, 0.36f), yaw, paint);
                AddBox("Gate Threshold", door.Position + Vector3.up * 0.03f, new Vector3(3f, 0.06f, 0.7f), yaw, thresholdPaint);
            }
        }

        private void AddBox(string name, Vector3 position, Vector3 size, float yaw, Material paint)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(_root.transform, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = size;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                RoomObjects.Destroy(collider);
            }
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterial = paint;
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
            _originals.Clear();
            _owned.Clear();
            _decorations.Clear();
        }
    }
}
