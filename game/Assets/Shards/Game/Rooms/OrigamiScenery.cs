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
    /// 折纸世界的场景美术:平涂折面、清晰折痕与纸张纤维。房间几何体统一换成纸色水彩材质(着色器按世界空间三向投影取样,
    /// 放大后贴图密度不变);装饰(地面折痕、折纸树、纸鹤、折面山脊、纸桥门楼、纸灯柱)一律按房间面积或周长算数量,
    /// 位置由模板 id 播种的随机数在可活动范围内取样,避开掩体/平台/坡道与出生点、出现点、门位,同图必同画。
    /// 只接管房间几何与装饰,战斗提示、门和角色不参与染色;装饰没有碰撞体,不进导航网格。
    /// </summary>
    internal sealed class OrigamiScenery : IDisposable
    {
        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private static readonly Color PaperWhite = Rgb(247, 242, 230);
        private static readonly Color PaperCream = Rgb(236, 226, 204);
        private static readonly Color PaperShade = Rgb(208, 196, 172);
        private static readonly Color PaperLine = Rgb(176, 160, 134);
        private static readonly Color ShadowWarm = Rgb(196, 184, 162);
        private static readonly Color Vermilion = Rgb(198, 78, 60);
        private static readonly Color Indigo = Rgb(72, 102, 150);
        private static readonly Color Bamboo = Rgb(108, 144, 98);
        private static readonly Color Gold = Rgb(222, 178, 96);
        private static readonly Color Teal = Rgb(76, 132, 130);
        private static readonly Color Blossom = Rgb(226, 152, 142);

        private static readonly Color[] FoldPalette = { Vermilion, Indigo, Bamboo, Gold, Teal, Blossom };

        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly Dictionary<string, Material> _decoCache = new Dictionary<string, Material>();
        private readonly List<Rect> _footprints = new List<Rect>();
        private readonly List<Vector2> _reserved = new List<Vector2>();
        private readonly List<Vector2> _placed = new List<Vector2>();
        private readonly List<Rect> _platformRects = new List<Rect>();
        private readonly List<float> _platformTops = new List<float>();
        private readonly Material _oldSky = RenderSettings.skybox;
        private readonly Texture _grain;
        private readonly string _templateId;
        private readonly float _halfX;
        private readonly float _halfZ;
        private readonly float _area;
        private readonly float _perimeter;
        private readonly float _scale;
        private readonly IReadOnlyList<Vector2> _clusters;
        private readonly System.Random _rng;
        private Material _sky;
        private Light _light;
        private GameObject _root;
        private Transform _pastoral;

        public OrigamiScenery(Room room, Texture grain, IReadOnlyList<Vector2> midfieldClusters = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _grain = grain;
            _templateId = room.TemplateId ?? "";
            _rng = new System.Random(SeedFrom(_templateId));
            _scale = room.ScaleFactor > 1f ? room.ScaleFactor : 1f;
            _clusters = midfieldClusters;

            _root = new GameObject("Origami Scenery");
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.localPosition = Vector3.zero;
            _root.transform.localRotation = Quaternion.identity;

            var bounds = room.Bounds;
            _halfX = bounds.extents.x;
            _halfZ = bounds.extents.z;
            _area = bounds.size.x * bounds.size.z;
            _perimeter = 2f * (bounds.size.x + bounds.size.z);

            CollectGeometry(room);

            var scenery = room.Root.Find(RoomBuilder.SceneryName);
            if (scenery != null && scenery.gameObject.activeSelf)
            {
                _pastoral = scenery;
                _pastoral.gameObject.SetActive(false);
            }

            try
            {
                var ground = Paper("Ground", PaperWhite, PaperCream, null, 0f, 16f, 0.05f, 0.2f);
                var wall = Paper("Wall", PaperCream, PaperShade, PaperWhite, 0.25f, 11f, 0.06f, 0.18f);
                var platform = Paper("Platform", Rgb(244, 236, 216), PaperShade, PaperWhite, 0.28f, 9f, 0.06f, 0.16f);
                var ramp = Paper("Ramp", PaperShade, PaperCream, null, 0f, 8f, 0.05f, 0.16f);

                Replace(room, RoomBuilder.GroundName, ground);
                Replace(room, RoomBuilder.PerimeterName, wall);
                Replace(room, RoomBuilder.WallsName, wall);
                ReplaceCycling(room, RoomBuilder.CoverName, i => Deco("Fold " + (i % FoldPalette.Length), FoldPalette[i % FoldPalette.Length], 0.12f));
                Replace(room, RoomBuilder.PlatformsName, platform);
                Replace(room, RoomBuilder.RampsName, ramp);

                DressCreases();
                DressMidfieldClusters();
                if (_templateId.EndsWith("crane-forest", StringComparison.Ordinal))
                {
                    DressTrees();
                    DressCranes();
                }
                else if (_templateId.EndsWith("folded-valley", StringComparison.Ordinal))
                {
                    DressValleyRidges();
                    DressValleyMounds();
                }
                else if (_templateId.EndsWith("bridge-court", StringComparison.Ordinal))
                {
                    DressBridgeGates();
                    DressCourtLanterns();
                }
                DressLanterns();

                _sky = new Material(ShardsShaders.WatercolorSky) { name = "Origami Sky" };
                _owned.Add(_sky);
                _sky.SetTexture("_PaperNoise", _grain);
                _sky.SetColor("_ZenithColor", Rgb(118, 154, 188));
                _sky.SetColor("_HorizonColor", Rgb(246, 234, 210));
                _sky.SetColor("_GroundColor", Rgb(224, 208, 182));
                _sky.SetColor("_CloudColor", Rgb(252, 248, 240));
                _sky.SetColor("_CloudShadeColor", Rgb(212, 202, 184));
                _sky.SetFloat("_CloudCoverage", 0.34f);
                RenderSettings.skybox = _sky;

                _light = new GameObject("Origami Light").AddComponent<Light>();
                _light.transform.SetParent(_root.transform, false);
                _light.type = LightType.Directional;
                _light.color = new Color(1f, 0.97f, 0.9f);
                _light.intensity = 0.55f;
                _light.shadows = LightShadows.Soft;
                _light.transform.rotation = Quaternion.Euler(50f, -38f, 0f);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // ---- 材质 ----

        private Material Paper(string name, Color baseColor, Color wash, Color? top, float topBlend, float washScale, float washStrength, float grain)
        {
            var recipe = new WatercolorRecipe
            {
                BaseColor = baseColor,
                WashColor = wash,
                ColorVariation = 0.35f,
                WashScale = washScale,
                WashStrength = washStrength,
                ShadowTint = ShadowWarm,
                PaperColor = PaperWhite,
                PaperShow = 0.24f,
                PaperGrain = grain,
                DistanceWash = 0f,
            };
            if (top.HasValue)
            {
                recipe.TopColor = top.Value;
                recipe.TopBlend = topBlend;
            }
            var material = recipe.CreateMaterial(_grain);
            material.name = "Origami " + name;
            _owned.Add(material);
            return material;
        }

        private Material Deco(string name, Color color, float grain = 0.1f)
        {
            var key = name + "|" + color.r + "," + color.g + "," + color.b;
            if (_decoCache.TryGetValue(key, out var cached)) return cached;
            var recipe = new WatercolorRecipe
            {
                BaseColor = color,
                WashColor = Color.Lerp(color, PaperShade, 0.16f),
                ColorVariation = 0.2f,
                WashScale = 3f,
                WashStrength = 0.05f,
                ShadowTint = ShadowWarm,
                PaperColor = PaperWhite,
                PaperShow = 0.16f,
                PaperGrain = grain,
                DistanceWash = 0f,
            };
            var material = recipe.CreateMaterial(_grain);
            material.name = "Origami Deco " + name;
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
                _originals[renderer] = renderer.sharedMaterial;
                renderer.sharedMaterial = material;
            }
        }

        private void ReplaceCycling(Room room, string group, Func<int, Material> materialFor)
        {
            var node = room.Root.Find(group);
            if (node == null) return;
            var index = 0;
            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                _originals[renderer] = renderer.sharedMaterial;
                renderer.sharedMaterial = materialFor(index++);
            }
        }

        // ---- 几何取样 ----

        private void CollectGeometry(Room room)
        {
            var root = room.Root;
            void AddGroup(string group)
            {
                var node = root.Find(group);
                if (node == null) return;
                foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
                {
                    if (renderer == null) continue;
                    var b = renderer.bounds;
                    var c = root.InverseTransformPoint(b.center);
                    var e = b.extents;
                    _footprints.Add(Rect.MinMaxRect(c.x - e.x, c.z - e.z, c.x + e.x, c.z + e.z));
                }
            }

            AddGroup(RoomBuilder.WallsName);
            AddGroup(RoomBuilder.CoverName);
            AddGroup(RoomBuilder.PlatformsName);
            AddGroup(RoomBuilder.RampsName);

            var platforms = root.Find(RoomBuilder.PlatformsName);
            if (platforms != null)
            {
                foreach (var renderer in platforms.GetComponentsInChildren<MeshRenderer>())
                {
                    if (renderer == null) continue;
                    var b = renderer.bounds;
                    var c = root.InverseTransformPoint(b.center);
                    var e = b.extents;
                    _platformRects.Add(Rect.MinMaxRect(c.x - e.x, c.z - e.z, c.x + e.x, c.z + e.z));
                    _platformTops.Add(c.y + e.y);
                }
            }

            void Reserve(Vector3 world)
            {
                var l = root.InverseTransformPoint(world);
                _reserved.Add(new Vector2(l.x, l.z));
            }

            Reserve(room.PlayerSpawn);
            for (var i = 0; i < room.EnemySpawns.Count; i++) Reserve(room.EnemySpawns[i].Position);
            Reserve(room.RewardSpot);
            for (var i = 0; i < room.Doors.Count; i++)
            {
                Reserve(room.Doors[i].Position);
                Reserve(room.Doors[i].StandPosition);
            }
        }

        private bool Blocked(Vector2 point, float margin)
        {
            for (var i = 0; i < _footprints.Count; i++)
            {
                var r = _footprints[i];
                if (point.x > r.xMin - margin && point.x < r.xMax + margin && point.y > r.yMin - margin && point.y < r.yMax + margin) return true;
            }
            return false;
        }

        private bool Reserved(Vector2 point, float radius)
        {
            for (var i = 0; i < _reserved.Count; i++)
            {
                if ((_reserved[i] - point).sqrMagnitude < radius * radius) return true;
            }
            return false;
        }

        private bool TrySample(float inset, float margin, float reservedRadius, out Vector2 point, float spacing = 0f)
        {
            for (var attempt = 0; attempt < 80; attempt++)
            {
                var x = Mathf.Lerp(-_halfX + inset, _halfX - inset, (float)_rng.NextDouble());
                var z = Mathf.Lerp(-_halfZ + inset, _halfZ - inset, (float)_rng.NextDouble());
                var p = new Vector2(x, z);
                if (Blocked(p, margin)) continue;
                if (Reserved(p, reservedRadius)) continue;
                if (Spaced(p, spacing)) continue;
                _placed.Add(p);
                point = p;
                return true;
            }
            point = Vector2.zero;
            return false;
        }

        /// <summary>与已经落下的装饰保持最小间距,避免大面积取样后叠成一团。</summary>
        private bool Spaced(Vector2 point, float spacing)
        {
            if (spacing <= 0f) return false;
            for (var i = 0; i < _placed.Count; i++)
            {
                if ((_placed[i] - point).sqrMagnitude < spacing * spacing) return true;
            }
            return false;
        }

        /// <summary>沿内收后的矩形周长走一圈: t 从 0 到周长。</summary>
        private Vector2 OnPerimeter(float t, float inset)
        {
            var hx = Mathf.Max(0.5f, _halfX - inset);
            var hz = Mathf.Max(0.5f, _halfZ - inset);
            var w = 2f * hx;
            var d = 2f * hz;
            t = Mathf.Repeat(t, 2f * (w + d));
            if (t < w) return new Vector2(-hx + t, -hz);
            t -= w;
            if (t < d) return new Vector2(hx, -hz + t);
            t -= d;
            if (t < w) return new Vector2(hx - t, hz);
            t -= w;
            return new Vector2(-hx, hz - t);
        }

        // ---- 装饰件 ----

        private GameObject Cube(string name, Vector3 localPosition, Vector3 localScale, Material material, Quaternion? localRotation = null, bool castShadows = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation ?? Quaternion.identity;
            go.transform.localScale = localScale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (!castShadows)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return go;
        }

        private void Crease(Vector3 position, Vector3 scale, float yaw, Material material)
        {
            Cube("Origami Crease", position, scale, material, Quaternion.Euler(0f, yaw, 0f), false);
        }

        private void DressCreases()
        {
            const float inset = 0.6f;
            var hx = Mathf.Max(1f, _halfX - inset);
            var hz = Mathf.Max(1f, _halfZ - inset);
            var spacing = Mathf.Max(6f, Mathf.Sqrt(_area) / 7f);
            var line = Deco("Crease", PaperLine, 0.04f);

            var acrossX = Mathf.Max(1, Mathf.RoundToInt(2f * hz / spacing));
            for (var i = 1; i < acrossX; i++)
            {
                var z = -hz + 2f * hz * i / acrossX + (float)(_rng.NextDouble() - 0.5) * spacing * 0.16f;
                Crease(new Vector3(0f, 0.03f, z), new Vector3(2f * hx, 0.03f, 0.14f), 0f, line);
            }
            var acrossZ = Mathf.Max(1, Mathf.RoundToInt(2f * hx / spacing));
            for (var i = 1; i < acrossZ; i++)
            {
                var x = -hx + 2f * hx * i / acrossZ + (float)(_rng.NextDouble() - 0.5) * spacing * 0.16f;
                Crease(new Vector3(x, 0.03f, 0f), new Vector3(0.14f, 0.03f, 2f * hz), 0f, line);
            }

            var diag = Mathf.Sqrt(4f * hx * hx + 4f * hz * hz) - 0.4f;
            var yaw = Mathf.Atan2(hx, hz) * Mathf.Rad2Deg;
            Crease(new Vector3(0f, 0.03f, 0f), new Vector3(0.14f, 0.03f, diag), yaw, line);
            Crease(new Vector3(0f, 0.03f, 0f), new Vector3(0.14f, 0.03f, diag), -yaw, line);
        }

        /// <summary>复用核心层按面积生成的中场簇中心:在簇旁空地按本模板布景补装饰簇,让 ×5 后的中场不只有掩体。</summary>
        private void DressMidfieldClusters()
        {
            if (_clusters == null || _clusters.Count == 0) return;
            var offsets = new[]
            {
                new Vector2(2.9f, 0f), new Vector2(-2.9f, 0f), new Vector2(0f, 2.9f), new Vector2(0f, -2.9f),
                new Vector2(6.8f, 0f), new Vector2(-6.8f, 0f), new Vector2(0f, 6.8f), new Vector2(0f, -6.8f),
                new Vector2(5.2f, 5.2f), new Vector2(-5.2f, 5.2f), new Vector2(5.2f, -5.2f), new Vector2(-5.2f, -5.2f),
            };
            var index = 0;
            foreach (var cluster in _clusters)
            {
                var count = 0;
                foreach (var offset in offsets)
                {
                    if (count >= 2) break;
                    var p = cluster + offset;
                    if (Mathf.Abs(p.x) > _halfX - 2.4f || Mathf.Abs(p.y) > _halfZ - 2.4f) continue;
                    if (Blocked(p, 1.6f) || Reserved(p, 2.4f) || Spaced(p, 3.2f)) continue;
                    _placed.Add(p);
                    if (_templateId.EndsWith("crane-forest", StringComparison.Ordinal)) BuildTree(p, index);
                    else if (_templateId.EndsWith("folded-valley", StringComparison.Ordinal)) BuildFoldRock(p);
                    else BuildCourtLantern(p);
                    count++;
                    index++;
                }
            }
        }

        private void BuildTree(Vector2 p, int index)
        {
            var trunk = Deco("Tree Trunk", PaperShade, 0.12f);
            var canopy = Deco("Fold " + (index % FoldPalette.Length), FoldPalette[index % FoldPalette.Length], 0.12f);
            var turn = Quaternion.Euler(0f, 45f + (float)(_rng.NextDouble() - 0.5) * 16f, 0f);
            Cube("Origami Tree Trunk", new Vector3(p.x, 0.9f, p.y), new Vector3(0.5f, 1.8f, 0.5f), trunk);
            Cube("Origami Tree Crown", new Vector3(p.x, 2.1f, p.y), new Vector3(2.6f, 1.5f, 2.6f), canopy, turn);
            Cube("Origami Tree Tip", new Vector3(p.x, 3.15f, p.y), new Vector3(1.6f, 1.0f, 1.6f), canopy, turn);
        }

        private void BuildFoldRock(Vector2 p)
        {
            var body = Deco("Valley Mound", Color.Lerp(PaperCream, Bamboo, 0.28f), 0.1f);
            var tip = Deco("Valley Mound Tip", Color.Lerp(PaperWhite, Teal, 0.12f), 0.08f);
            var h = 1.0f + (float)_rng.NextDouble() * 1.6f;
            var w = 2.0f + (float)_rng.NextDouble() * 1.8f;
            var yaw = 45f + (float)(_rng.NextDouble() - 0.5) * 20f;
            Cube("Origami Fold Rock", new Vector3(p.x, h * 0.5f, p.y), new Vector3(w, h, w), body, Quaternion.Euler(0f, yaw, 0f));
            Cube("Origami Fold Rock Tip", new Vector3(p.x, h + 0.28f, p.y), new Vector3(w * 0.55f, 0.56f, w * 0.55f), tip, Quaternion.Euler(0f, yaw, 0f));
        }

        private void BuildCourtLantern(Vector2 p)
        {
            var post = Deco("Tree Trunk", PaperShade, 0.12f);
            var lamp = Deco("Lantern", Gold, 0.08f);
            var cap = Deco("Lantern Cap", Vermilion, 0.08f);
            Cube("Origami Court Lantern Post", new Vector3(p.x, 1.1f, p.y), new Vector3(0.24f, 2.2f, 0.24f), post);
            Cube("Origami Court Lantern", new Vector3(p.x, 2.5f, p.y), new Vector3(0.6f, 0.6f, 0.6f), lamp, Quaternion.Euler(0f, 45f, 0f));
            Cube("Origami Court Lantern Cap", new Vector3(p.x, 2.86f, p.y), new Vector3(0.74f, 0.14f, 0.74f), cap, Quaternion.Euler(0f, 45f, 0f));
        }

        /// <summary>纸鹤林:折纸树按面积生成(基础 2 棵 × 面积比例²,至少 6 棵;使用 RoomScaleDensity 不设上限截断)。</summary>
        private void DressTrees()
        {
            var count = Mathf.Max(6, RoomScaleDensity.AreaCount(2, _scale));
            for (var i = 0; i < count; i++)
            {
                if (!TrySample(2f, 2.4f, 3.5f, out var p, 4f)) continue;
                BuildTree(p, i);
            }
        }

        /// <summary>纸鹤林:纸鹤按面积生成(基础 3 只 × 面积比例²,至少 8 只;不设上限截断),悬在树梢之间。</summary>
        private void DressCranes()
        {
            var count = Mathf.Max(8, RoomScaleDensity.AreaCount(3, _scale));
            var paper = Deco("Crane Paper", PaperWhite, 0.06f);
            for (var i = 0; i < count; i++)
            {
                if (!TrySample(2f, 0.6f, 1.8f, out var p, 3f)) continue;
                var y = 1.3f + (float)_rng.NextDouble() * 2.2f;
                var yaw = (float)_rng.NextDouble() * 360f;
                var body = i % 3 == 0 ? Deco("Crane Vermilion", Vermilion, 0.08f) : (i % 3 == 1 ? paper : Deco("Crane Indigo", Indigo, 0.08f));
                var crane = new GameObject("Origami Crane");
                crane.transform.SetParent(_root.transform, false);
                crane.transform.localPosition = new Vector3(p.x, y, p.y);
                crane.transform.localRotation = Quaternion.Euler(0f, yaw, (float)(_rng.NextDouble() - 0.5) * 18f);
                Part(crane.transform, "Crane Body", new Vector3(0f, 0f, 0f), new Vector3(0.6f, 0.14f, 0.26f), body, Quaternion.identity);
                Part(crane.transform, "Crane Wing L", new Vector3(-0.37f, 0.12f, 0f), new Vector3(0.62f, 0.06f, 0.3f), paper, Quaternion.Euler(0f, 0f, 35f));
                Part(crane.transform, "Crane Wing R", new Vector3(0.37f, 0.12f, 0f), new Vector3(0.62f, 0.06f, 0.3f), paper, Quaternion.Euler(0f, 0f, -35f));
                Part(crane.transform, "Crane Beak", new Vector3(0f, 0.07f, 0.28f), new Vector3(0.1f, 0.1f, 0.3f), body, Quaternion.identity);
            }
        }

        private void Part(Transform parent, string name, Vector3 localPosition, Vector3 localScale, Material material, Quaternion localRotation)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = localScale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        /// <summary>折纸山谷:沿围墙一圈按周长生成折面山脊(基础 7 座 × 周长比例,至少 4 座;使用 RoomScaleDensity 不设上限截断)。</summary>
        private void DressValleyRidges()
        {
            var count = Mathf.Max(4, RoomScaleDensity.PerimeterCount(7, _scale));
            var peak = Deco("Peak", Color.Lerp(PaperShade, Indigo, 0.22f), 0.12f);
            var tip = Deco("Peak Tip", Color.Lerp(PaperWhite, Teal, 0.15f), 0.1f);
            var step = _perimeter / count;
            for (var i = 0; i < count; i++)
            {
                var t = (i + 0.5f) * step + (float)(_rng.NextDouble() - 0.5) * step * 0.4f;
                var p = OnPerimeter(t, 2.4f);
                if (Blocked(p, 1.2f)) continue;
                var h = 2.6f + (float)_rng.NextDouble() * 2.2f;
                var w = 3.2f + (float)_rng.NextDouble() * 1.6f;
                var turn = Quaternion.Euler(0f, 45f, 0f);
                Cube("Origami Peak", new Vector3(p.x, h * 0.5f, p.y), new Vector3(w, h, w), peak, turn);
                Cube("Origami Peak Tip", new Vector3(p.x, h + 0.5f, p.y), new Vector3(w * 0.5f, 1.0f, w * 0.5f), tip, turn);
            }
        }

        /// <summary>折纸山谷:谷地里按面积散布折面石丘(基础 2 座 × 面积比例²,至少 6 座;使用 RoomScaleDensity 不设上限截断)。</summary>
        private void DressValleyMounds()
        {
            var count = Mathf.Max(6, RoomScaleDensity.AreaCount(2, _scale));
            for (var i = 0; i < count; i++)
            {
                if (!TrySample(2.2f, 2.0f, 2.6f, out var p, 4f)) continue;
                BuildFoldRock(p);
            }
        }

        /// <summary>纸桥庭院:院落里按面积散布纸灯柱(基础 2 根 × 面积比例²,至少 6 根;使用 RoomScaleDensity 不设上限截断)。</summary>
        private void DressCourtLanterns()
        {
            var count = Mathf.Max(6, RoomScaleDensity.AreaCount(2, _scale));
            for (var i = 0; i < count; i++)
            {
                if (!TrySample(2.2f, 1.4f, 2.6f, out var p, 4f)) continue;
                BuildCourtLantern(p);
            }
        }

        /// <summary>纸桥庭院:窄长的桥面各立一座纸门楼,每块平台四角按边长内收放灯柱。</summary>
        private void DressBridgeGates()
        {
            if (_platformRects.Count == 0) return;
            var post = Deco("Gate Post", Vermilion, 0.1f);
            var beam = Deco("Gate Beam", Gold, 0.1f);
            var lamp = Deco("Lantern", Gold, 0.08f);
            for (var i = 0; i < _platformRects.Count; i++)
            {
                var r = _platformRects[i];
                var top = _platformTops[i];
                var alongX = r.width >= r.height;
                if (Mathf.Max(r.width, r.height) > 2.2f * Mathf.Min(r.width, r.height))
                {
                    var halfShort = Mathf.Min(r.width, r.height) * 0.5f;
                    for (var s = -1; s <= 1; s += 2)
                    {
                        var offset = s * (halfShort + 0.25f);
                        var pos = alongX
                            ? new Vector3(r.center.x, top + 1.7f, r.center.y + offset)
                            : new Vector3(r.center.x + offset, top + 1.7f, r.center.y);
                        Cube("Origami Gate Post", pos, new Vector3(0.28f, 3.4f, 0.28f), post);
                    }
                    var span = (halfShort + 0.25f) * 2f + 0.5f;
                    var beamScale = alongX ? new Vector3(0.5f, 0.32f, span) : new Vector3(span, 0.32f, 0.5f);
                    var lintelScale = alongX ? new Vector3(0.35f, 0.2f, span * 0.8f) : new Vector3(span * 0.8f, 0.2f, 0.35f);
                    Cube("Origami Gate Beam", new Vector3(r.center.x, top + 3.55f, r.center.y), beamScale, beam);
                    Cube("Origami Gate Lintel", new Vector3(r.center.x, top + 3.02f, r.center.y), lintelScale, post);
                }

                for (var cx = 0; cx < 2; cx++)
                {
                    for (var cz = 0; cz < 2; cz++)
                    {
                        var x = cx == 0 ? r.xMin + 0.8f : r.xMax - 0.8f;
                        var z = cz == 0 ? r.yMin + 0.8f : r.yMax - 0.8f;
                        Cube("Origami Post", new Vector3(x, top + 0.45f, z), new Vector3(0.2f, 0.9f, 0.2f), post);
                        Cube("Origami Post Lamp", new Vector3(x, top + 1.08f, z), new Vector3(0.36f, 0.36f, 0.36f), lamp, Quaternion.Euler(0f, 45f, 0f));
                    }
                }
            }
        }

        /// <summary>沿围墙一圈按周长放纸灯柱(基础 4 盏 × 周长比例,至少 4 盏;使用 RoomScaleDensity 不设上限截断)。</summary>
        private void DressLanterns()
        {
            var count = Mathf.Max(4, RoomScaleDensity.PerimeterCount(4, _scale));
            var post = Deco("Tree Trunk", PaperShade, 0.12f);
            var lamp = Deco("Lantern", Gold, 0.08f);
            var cap = Deco("Lantern Cap", Vermilion, 0.08f);
            for (var i = 0; i < count; i++)
            {
                var p = OnPerimeter((i + 0.5f) / count * _perimeter, 1.7f);
                if (Blocked(p, 0.5f)) continue;
                Cube("Origami Lantern Post", new Vector3(p.x, 1.0f, p.y), new Vector3(0.22f, 2.0f, 0.22f), post);
                Cube("Origami Lantern", new Vector3(p.x, 2.3f, p.y), new Vector3(0.5f, 0.5f, 0.5f), lamp, Quaternion.Euler(0f, 45f, 0f));
                Cube("Origami Lantern Cap", new Vector3(p.x, 2.62f, p.y), new Vector3(0.62f, 0.12f, 0.62f), cap, Quaternion.Euler(0f, 45f, 0f));
            }
        }

        private static int SeedFrom(string text)
        {
            unchecked
            {
                var hash = 17;
                if (!string.IsNullOrEmpty(text))
                {
                    for (var i = 0; i < text.Length; i++) hash = hash * 31 + text[i];
                }
                return hash & 0x7fffffff;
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
