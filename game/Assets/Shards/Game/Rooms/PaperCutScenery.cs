using System;
using System.Collections.Generic;
using Shards.Core.Randomness;
using Shards.Game.Rendering;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 剪纸世界的布景(shard-worlds"剪纸世界":彩色卡纸分层、层间有投影)。
    /// 接管房间几何体的材质,给每层铺彩色纸面,沿折线墙加摺条,在纸门位置立镂空门架,
    /// 围墙外站三圈由近及远的剪纸天际线(山丘、纸亭、纸树、纸鸢),每块剪纸背后压一张深色影板做出层间投影。
    /// 只接管房间几何;战斗提示、门和角色不参与染色(与水墨布景同一边界)。布景不参与碰撞、瞄准与导航。
    /// </summary>
    internal sealed class PaperCutScenery : IDisposable
    {
        private static readonly Color PaperBase = new Color32(243, 236, 218, 255);
        private static readonly Color PerimeterInk = new Color32(84, 90, 124, 255);
        private static readonly Color WallInk = new Color32(108, 116, 152, 255);
        private static readonly Color KraftPaper = new Color32(172, 150, 118, 255);
        private static readonly Color CoverInk = new Color32(40, 44, 74, 255);
        private static readonly Color StagePaper = new Color32(208, 188, 146, 255);
        private static readonly Color FoldInk = new Color32(66, 72, 108, 255);
        private static readonly Color GateInk = new Color32(44, 70, 96, 255);
        private static readonly Color GateGold = new Color32(226, 178, 74, 255);
        private static readonly Color ShadowInk = new Color32(30, 34, 58, 255);
        private static readonly Color ScrapPaper = new Color32(250, 246, 236, 255);

        // 纸纹走水彩着色器的世界空间三向投影，_WashScale 单位是"米/周期"，不随房间 ×5 放大；
        // 地面、墙、纸面共用同一米制尺度，放大后纸纹不会被拉粗。
        internal const float PaperWashScale = 3.5f;

        // 地面剪纸碎屑按面积密度铺：每 80 平方米一片（×5 的 180×150 场地约 338 片），不设硬上限。
        internal const float ScatterDensityPerSquareMetre = 1f / 80f;

        private static readonly Color[] RingColors =
        {
            new Color32(56, 66, 104, 255),
            new Color32(108, 120, 156, 255),
            new Color32(168, 178, 202, 255),
        };

        private readonly Room _room;
        private readonly Texture _grain;
        private readonly List<Object> _owned = new List<Object>();
        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly GameObject _root = new GameObject("Paper Cut Scenery");
        private bool _disposed;
        private readonly Material[] _sheets;
        private readonly Material[] _tagMats;
        private readonly Material _sky;
        private readonly Material _oldSky = RenderSettings.skybox;
        private int _sheetCount;
        private int _scatterCount;
        private int _skylineCount;
        private int _gateCount;
        private int _dressedClusterCount;

        public PaperCutScenery(Room room, Texture grain, IReadOnlyList<Vector2> midfieldClusters = null)
        {
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _grain = grain;
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;

            try
            {
                _sheets = new Material[PaperCutLayouts.LayerColors.Length];
                for (var i = 0; i < _sheets.Length; i++)
                {
                    var pigment = PaperCutLayouts.LayerColors[i];
                    _sheets[i] = Paper("Paper Sheet " + i, pigment, Color.Lerp(pigment, FoldInk, 0.22f));
                }

                _tagMats = new Material[PaperCutLayouts.LayerTagColors.Length];
                for (var i = 0; i < _tagMats.Length; i++)
                {
                    _tagMats[i] = Paper("Layer Tag " + i, PaperCutLayouts.LayerTagColors[i], PaperCutLayouts.LayerTagColors[i], 0.04f, 0f);
                }

                ScrapMaterial = Paper("Scrap Paper", ScrapPaper, Color.Lerp(ScrapPaper, FoldInk, 0.12f), 0.05f, 0f);

                var ground = Paper("Rice Ground", PaperBase, Color.Lerp(PaperBase, FoldInk, 0.10f));
                var perimeter = Paper("Perimeter Paper", PerimeterInk, Color.Lerp(PerimeterInk, ShadowInk, 0.3f));
                var wall = Paper("Fold Wall", WallInk, Color.Lerp(WallInk, ShadowInk, 0.35f));
                var cover = Paper("Ink Cover", CoverInk, Color.Lerp(CoverInk, ShadowInk, 0.2f));
                var stage = Paper("Stage Paper", StagePaper, Color.Lerp(StagePaper, FoldInk, 0.2f));

                Replace(RoomBuilder.GroundName, ground);
                Replace(RoomBuilder.PerimeterName, perimeter);
                Replace(RoomBuilder.WallsName, wall);
                Replace(RoomBuilder.CoverName, cover);
                Replace(RoomBuilder.PlatformsName, stage);
                Replace(RoomBuilder.RampsName, stage);

                var roomScale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
                var plan = PaperCutLayouts.For(room.TemplateId, roomScale);
                BuildSheets(plan);
                BuildFoldRidges();
                BuildGates(plan);
                BuildSkyline(plan, roomScale);
                BuildPaperScatter(plan);
                DressMidfieldClusters(plan, midfieldClusters);

                _sky = new Material(ShardsShaders.WatercolorSky) { name = "Paper Cut Sky" };
                _owned.Add(_sky);
                _sky.SetTexture("_PaperNoise", _grain);
                _sky.SetColor("_ZenithColor", new Color32(250, 246, 234, 255));
                _sky.SetColor("_HorizonColor", new Color32(246, 228, 190, 255));
                _sky.SetColor("_GroundColor", new Color32(238, 230, 210, 255));
                _sky.SetColor("_CloudColor", new Color32(255, 252, 244, 255));
                _sky.SetColor("_CloudShadeColor", new Color32(236, 220, 194, 255));
                RenderSettings.skybox = _sky;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>铺好的纸面数量(测试用)。</summary>
        public int SheetCount => _sheetCount;

        /// <summary>按面积铺出的地面剪纸碎屑数量(测试用)。</summary>
        public int ScatterCount => _scatterCount;

        /// <summary>围墙外三圈剪纸天际线块数(按周长换算，测试用)。</summary>
        public int SkylineCount => _skylineCount;

        /// <summary>折线上立起的纸门架数量(测试用)。</summary>
        public int GateCount => _gateCount;

        /// <summary>中场掩体簇旁摆上团花与纸灯柱的簇数(测试用)。</summary>
        public int DressedClusterCount => _dressedClusterCount;

        public Transform Root => _root.transform;

        public Material TagMaterial(int layer)
        {
            if (_tagMats == null || _tagMats.Length == 0)
            {
                return null;
            }

            return _tagMats[Mathf.Clamp(layer, 0, _tagMats.Length - 1)];
        }

        public Material ScrapMaterial { get; private set; }

        private Material Paper(string name, Color pigment, Color wash, float grain = 0.12f, float washStrength = 0.05f)
        {
            var recipe = new WatercolorRecipe
            {
                BaseColor = pigment,
                WashColor = wash,
                PaperColor = new Color32(246, 240, 224, 255),
                PaperGrain = grain,
                PaperShow = 0.1f,
                WashScale = PaperWashScale,
                WashStrength = washStrength,
                ShadowTint = new Color(0.72f, 0.74f, 0.86f),
                EdgeDarken = 0.22f,
                BloomStrength = 0.08f,
                RimDarken = 0.1f,
                ColorVariation = 0.5f,
                DistanceWash = 0f,
            };

            var material = recipe.CreateMaterial(_grain);
            material.name = name;
            _owned.Add(material);
            return material;
        }

        private void Replace(string group, Material material)
        {
            var node = _room.Root.Find(group);
            if (node == null)
            {
                return;
            }

            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = material;
            }
        }

        // 每层一张彩色纸面,层号越高铺得越高,叠出"叠纸"的厚度。
        private void BuildSheets(PaperCutLayerPlan plan)
        {
            foreach (var region in plan.Regions)
            {
                if (region.Layer >= _sheets.Length)
                {
                    continue;
                }

                var size = region.Max - region.Min;
                if (size.x <= 0f || size.y <= 0f)
                {
                    continue;
                }

                var sheet = GameObject.CreatePrimitive(PrimitiveType.Plane);
                sheet.name = "Paper Sheet L" + region.Layer;
                var collider = sheet.GetComponent<Collider>();
                if (collider != null)
                {
                    Object.Destroy(collider);
                }

                sheet.transform.SetParent(_root.transform, false);
                sheet.transform.localPosition = new Vector3(
                    (region.Min.x + region.Max.x) * 0.5f,
                    0.02f + region.Layer * 0.008f,
                    (region.Min.y + region.Max.y) * 0.5f);
                sheet.transform.localScale = new Vector3(size.x * 0.1f, 1f, size.y * 0.1f);

                var renderer = sheet.GetComponent<Renderer>();
                renderer.sharedMaterial = _sheets[region.Layer];
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                _sheetCount++;
            }
        }

        // 折线墙脚下的摺条:像对折纸压出的棱,两侧各露出一条深色折线。
        private void BuildFoldRidges()
        {
            var walls = _room.Root.Find(RoomBuilder.WallsName);
            if (walls == null)
            {
                return;
            }

            var ridgeMat = Paper("Fold Ridge", FoldInk, Color.Lerp(FoldInk, ShadowInk, 0.3f), 0.08f, 0f);
            foreach (Transform wall in walls)
            {
                var scale = wall.localScale;
                var along = scale.x >= scale.z;
                var ridge = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ridge.name = "Fold Ridge";
                var collider = ridge.GetComponent<Collider>();
                if (collider != null)
                {
                    Object.Destroy(collider);
                }

                ridge.transform.SetParent(_root.transform, false);
                ridge.transform.localPosition = new Vector3(wall.localPosition.x, 0.09f, wall.localPosition.z);
                ridge.transform.localRotation = wall.localRotation;
                ridge.transform.localScale = along
                    ? new Vector3(scale.x + 0.3f, 0.18f, scale.z + 0.55f)
                    : new Vector3(scale.x + 0.55f, 0.18f, scale.z + 0.3f);

                var renderer = ridge.GetComponent<Renderer>();
                renderer.sharedMaterial = ridgeMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }
        }

        // 纸门:通道两侧的立柱、双横梁与悬挂的菱形剪纸,标记可换层的镂空口子。
        private void BuildGates(PaperCutLayerPlan plan)
        {
            if (plan.Passages.Count == 0)
            {
                return;
            }

            var gateInk = Paper("Gate Ink", GateInk, Color.Lerp(GateInk, ShadowInk, 0.35f), 0.08f, 0f);
            var gateGold = Paper("Gate Gold", GateGold, Color.Lerp(GateGold, FoldInk, 0.2f), 0.05f, 0f);

            foreach (var passage in plan.Passages)
            {
                var gate = new GameObject("Paper Gate");
                gate.transform.SetParent(_root.transform, false);
                gate.transform.localPosition = new Vector3(passage.Position.x, 0f, passage.Position.y);
                gate.transform.localRotation = Quaternion.Euler(0f, passage.Yaw, 0f);

                // 通道位置与宽度已随房间比例换算；折线墙高度不随缩放变化（始终是角色尺度的 2.4 米），
                // 所以门架只横向跨满缺口，立柱/横梁/菱形剪纸保持基础高度，避免 ×5 下立起 13 米高的巨门。
                var half = passage.Width * 0.5f + 0.18f;
                Cut(gate.transform, "Post L", new Vector3(-half, 1.3f, 0f), new Vector3(0.22f, 2.6f, 0.22f), Quaternion.identity, gateInk);
                Cut(gate.transform, "Post R", new Vector3(half, 1.3f, 0f), new Vector3(0.22f, 2.6f, 0.22f), Quaternion.identity, gateInk);
                Cut(gate.transform, "Lintel", new Vector3(0f, 2.72f, 0f), new Vector3(passage.Width + 0.9f, 0.26f, 0.4f), Quaternion.identity, gateInk);
                Cut(gate.transform, "Lintel Low", new Vector3(0f, 2.36f, 0f), new Vector3(passage.Width + 0.4f, 0.16f, 0.3f), Quaternion.identity, gateInk);
                Cut(gate.transform, "Charm", new Vector3(0f, 1.95f, 0f), new Vector3(0.34f, 0.34f, 0.08f), Quaternion.Euler(0f, 0f, 45f), gateGold);
                _gateCount++;
            }
        }

        // 围墙外三圈剪纸天际线:近圈深、远圈浅,每块剪纸背后压一张更大的深色影板(层间投影)。
        private void BuildSkyline(PaperCutLayerPlan plan, float roomScale)
        {
            var seed = PaperCutLayouts.SeedOf(_room.TemplateId);
            var halfX = _room.Bounds.extents.x;
            var halfZ = _room.Bounds.extents.z;
            var skyHorizon = new Color32(246, 228, 190, 255);
            var scale = roomScale > 0f ? roomScale : 1f;

            for (var ring = 0; ring < 3; ring++)
            {
                var rng = new Rng(unchecked(seed + (ulong)ring * 7919UL));
                var face = Paper("Skyline Ring " + ring, RingColors[ring], Color.Lerp(RingColors[ring], ShadowInk, 0.3f), 0.08f, 0f);
                var hole = Paper("Skyline Hole " + ring, Color.Lerp(RingColors[ring], skyHorizon, 0.55f), skyHorizon, 0.02f, 0f);
                var offset = ring == 0 ? 5f : ring == 1 ? 11f : 18f;
                var spacing = ring == 0 ? 9f : ring == 1 ? 14f : 20f;

                // 每侧一条纸基地条,把这一圈的剪纸连成一座纸景台。
                Strip(new Vector3(0f, 0f, halfZ + offset - 1.2f), new Vector3(halfX * 2f + offset * 2f, 0.24f, 1.6f), face);
                Strip(new Vector3(0f, 0f, -halfZ - offset + 1.2f), new Vector3(halfX * 2f + offset * 2f, 0.24f, 1.6f), face);
                Strip(new Vector3(halfX + offset - 1.2f, 0f, 0f), new Vector3(1.6f, 0.24f, halfZ * 2f + offset * 2f), face);
                Strip(new Vector3(-halfX - offset + 1.2f, 0f, 0f), new Vector3(1.6f, 0.24f, halfZ * 2f + offset * 2f), face);

                for (var side = 0; side < 4; side++)
                {
                    var alongX = side < 2;
                    var halfAlong = alongX ? halfX : halfZ;
                    var sign = side % 2 == 0 ? 1f : -1f;
                    var yaw = side == 0 ? 180f : side == 1 ? 0f : side == 2 ? 270f : 90f;
                    // 每侧剪纸块数按周长换算（基准块数 ×scale，不设上限），放大后密度不降。
                    var rawHalf = halfAlong / scale;
                    var baseCount = Mathf.Max(1, Mathf.FloorToInt(rawHalf * 2f / spacing) + 1);
                    var count = Mathf.Max(1, RoomScaleDensity.PerimeterCount(baseCount, scale));
                    for (var index = 0; index < count; index++)
                    {
                        var t = count == 1 ? 0.5f : index / (float)(count - 1);
                        var step = -halfAlong + t * 2f * halfAlong;
                        var jitter = (rng.NextFloat(-0.3f, 0.3f)) * spacing;
                        var along = Mathf.Clamp(step + jitter, -halfAlong - 1f, halfAlong + 1f);
                        var outward = offset + rng.NextFloat(0f, 2f);
                        var position = alongX
                            ? new Vector3(along, 0f, sign * (halfZ + outward))
                            : new Vector3(sign * (halfX + outward), 0f, along);
                        var roll = rng.NextInt(100);
                        _skylineCount++;
                        if (ring == 2)
                        {
                            Ridge(position, yaw, roll, face, hole, rng);
                        }
                        else if (ring == 0 && roll < 14)
                        {
                            Kite(position, yaw, rng, face);
                        }
                        else if (roll < 44)
                        {
                            Hill(position, yaw, rng, face, hole);
                        }
                        else if (roll < 68)
                        {
                            Pavilion(position, yaw, face);
                        }
                        else
                        {
                            Tree(position, yaw, rng, face, hole);
                        }
                    }
                }
            }
        }

        // 地面剪纸碎屑:按场地面积密度铺满场内（每 80 平方米一片，不设上限），放大后与放大前每平方米密度一致。
        private void BuildPaperScatter(PaperCutLayerPlan plan)
        {
            var halfX = _room.Bounds.extents.x;
            var halfZ = _room.Bounds.extents.z;
            var count = RoomScaleDensity.FromArea(ScatterDensityPerSquareMetre, new Vector2(halfX * 2f, halfZ * 2f));
            if (count <= 0)
            {
                return;
            }

            var rng = new Rng(unchecked(PaperCutLayouts.SeedOf(_room.TemplateId + ":scatter")));
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();
            for (var i = 0; i < count; i++)
            {
                var x = rng.NextFloat(-halfX + 2.5f, halfX - 2.5f);
                var z = rng.NextFloat(-halfZ + 2.5f, halfZ - 2.5f);
                var layer = Mathf.Clamp(plan.LayerAtLocal(new Vector2(x, z)), 0, PaperCutLayouts.LayerColors.Length - 1);
                var y = 0.024f + layer * 0.008f;
                var width = rng.NextFloat(0.45f, 1.15f);
                var depth = width * rng.NextFloat(0.55f, 0.95f);
                var angle = rng.NextFloat(0f, Mathf.PI * 2f);
                var cos = Mathf.Cos(angle);
                var sin = Mathf.Sin(angle);
                var start = vertices.Count;
                void Corner(float sx, float sz, float u, float v)
                {
                    var lx = sx * width * 0.5f;
                    var lz = sz * depth * 0.5f;
                    vertices.Add(new Vector3(x + lx * cos - lz * sin, y, z + lx * sin + lz * cos));
                    normals.Add(Vector3.up);
                    uvs.Add(new Vector2(u, v));
                }

                Corner(-1f, -1f, 0f, 0f);
                Corner(1f, -1f, 1f, 0f);
                Corner(1f, 1f, 1f, 1f);
                Corner(-1f, 1f, 0f, 1f);
                indices.Add(start); indices.Add(start + 3); indices.Add(start + 2);
                indices.Add(start); indices.Add(start + 2); indices.Add(start + 1);
                indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
                indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
                _scatterCount++;
            }

            var scatter = Element("Paper Scraps", Vector3.zero, 0f);
            var mesh = new Mesh { name = "Paper Scraps" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetIndices(indices.ToArray(), MeshTopology.Triangles, 0);
            mesh.RecalculateBounds();
            _owned.Add(mesh);
            scatter.AddComponent<MeshFilter>().sharedMesh = mesh;
            var material = Paper("Paper Ground Scraps", ScrapPaper, Color.Lerp(ScrapPaper, FoldInk, 0.14f), 0.06f, 0f);
            var renderer = scatter.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        // 中场纸饰:×5 战斗房由核心层按面积生成若干中场掩体簇(MidfieldClusters)，
        // 每簇中心铺一枚地面团花、旁侧立一根纸灯柱（角色尺度、无碰撞），把放大后的中场填起来。
        private void DressMidfieldClusters(PaperCutLayerPlan plan, IReadOnlyList<Vector2> clusters)
        {
            if (clusters == null || clusters.Count == 0)
            {
                return;
            }

            var rng = new Rng(unchecked(PaperCutLayouts.SeedOf(_room.TemplateId + ":midfield")));
            var rosetteInk = Paper("Rosette Ink", FoldInk, Color.Lerp(FoldInk, ShadowInk, 0.25f), 0.08f, 0f);
            var rosetteGold = Paper("Rosette Gold", GateGold, Color.Lerp(GateGold, FoldInk, 0.2f), 0.05f, 0f);
            var lanternInk = Paper("Lantern Ink", GateInk, Color.Lerp(GateInk, ShadowInk, 0.35f), 0.08f, 0f);
            var lanternPaper = Paper("Lantern Paper", StagePaper, Color.Lerp(StagePaper, FoldInk, 0.2f), 0.05f, 0f);
            var maxLayer = PaperCutLayouts.LayerColors.Length - 1;

            foreach (var cluster in clusters)
            {
                var layer = Mathf.Clamp(plan.LayerAtLocal(cluster), 0, maxLayer);
                var baseY = 0.03f + layer * 0.008f;
                var rosette = Element("Paper Rosette", new Vector3(cluster.x, 0f, cluster.y), rng.NextFloat(0f, 90f));
                Cut(rosette.transform, "Petal A", new Vector3(0f, baseY + 0.008f, 0f), new Vector3(1.05f, 0.016f, 1.05f), Quaternion.identity, rosetteInk);
                Cut(rosette.transform, "Petal B", new Vector3(0f, baseY + 0.014f, 0f), new Vector3(0.72f, 0.016f, 0.72f), Quaternion.Euler(0f, 45f, 0f), rosetteGold);
                Cut(rosette.transform, "Petal C", new Vector3(0f, baseY + 0.020f, 0f), new Vector3(0.4f, 0.016f, 0.4f), Quaternion.identity, rosetteInk);

                var angle = rng.NextFloat(0f, Mathf.PI * 2f);
                var spot = cluster + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 2.4f;
                var spotLayer = Mathf.Clamp(plan.LayerAtLocal(spot), 0, maxLayer);
                var spotY = 0.03f + spotLayer * 0.008f;
                var lantern = Element("Paper Lantern", new Vector3(spot.x, 0f, spot.y), rng.NextFloat(0f, 360f));
                Cut(lantern.transform, "Post", new Vector3(0f, spotY + 1.15f, 0f), new Vector3(0.14f, 2.3f, 0.14f), Quaternion.identity, lanternInk);
                Cut(lantern.transform, "Arm", new Vector3(0.26f, spotY + 2.24f, 0f), new Vector3(0.52f, 0.08f, 0.08f), Quaternion.identity, lanternInk);
                Cut(lantern.transform, "Lantern", new Vector3(0.46f, spotY + 1.95f, 0f), new Vector3(0.46f, 0.58f, 0.46f), Quaternion.identity, lanternPaper);
                Cut(lantern.transform, "Cap", new Vector3(0.46f, spotY + 2.27f, 0f), new Vector3(0.56f, 0.07f, 0.56f), Quaternion.identity, lanternInk);
                Cut(lantern.transform, "Tassel", new Vector3(0.46f, spotY + 1.54f, 0f), new Vector3(0.07f, 0.24f, 0.07f), Quaternion.identity, rosetteGold);
                _dressedClusterCount++;
            }
        }

        private GameObject Element(string name, Vector3 position, float yaw)
        {
            var element = new GameObject(name);
            element.transform.SetParent(_root.transform, false);
            element.transform.localPosition = position;
            element.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return element;
        }

        // 剪纸背后的影板:比主体大一圈,压在外侧,做出层与层之间的投影。
        private void Shadow(Transform parent, Vector3 center, Vector3 size)
        {
            Cut(parent, "Shadow", center + new Vector3(0f, 0f, -0.45f), size * 1.1f + Vector3.one * 0.06f, Quaternion.identity, ShadowMaterial());
        }

        private Material _shadowMaterial;

        private Material ShadowMaterial()
        {
            return _shadowMaterial ??= Paper("Paper Shadow", ShadowInk, ShadowInk, 0.02f, 0f);
        }

        private void Hill(Vector3 position, float yaw, Rng rng, Material face, Material hole)
        {
            var element = Element("Paper Hill", position, yaw);
            var width = rng.NextFloat(4.5f, 8.5f);
            var height = rng.NextFloat(2.6f, 5f);
            var first = height * 0.44f;
            var second = height * 0.34f;
            var third = height * 0.26f;
            Cut(element.transform, "Tier 1", new Vector3(0f, first * 0.5f - 0.15f, 0f), new Vector3(width, first, 0.3f), Quaternion.identity, face);
            Cut(element.transform, "Tier 2", new Vector3(0f, first + second * 0.5f - 0.15f, 0f), new Vector3(width * 0.62f, second, 0.3f), Quaternion.identity, face);
            Cut(element.transform, "Tier 3", new Vector3(0f, first + second + third * 0.5f - 0.15f, 0f), new Vector3(width * 0.34f, third, 0.3f), Quaternion.identity, face);
            Shadow(element.transform, new Vector3(0f, height * 0.5f - 0.15f, 0f), new Vector3(width, height, 0.06f));
            if (rng.NextInt(2) == 0)
            {
                Cut(element.transform, "Cutout", new Vector3(width * 0.1f, first + second * 0.6f, 0.17f), new Vector3(0.55f, 0.55f, 0.05f), Quaternion.Euler(0f, 0f, 45f), hole);
            }
        }

        private void Pavilion(Vector3 position, float yaw, Material face)
        {
            var element = Element("Paper Pavilion", position, yaw);
            Cut(element.transform, "Base", new Vector3(0f, 0.25f - 0.15f, 0f), new Vector3(2.8f, 0.5f, 1.6f), Quaternion.identity, face);
            Cut(element.transform, "Column", new Vector3(0f, 1.6f - 0.15f, 0f), new Vector3(0.5f, 2.2f, 0.5f), Quaternion.identity, face);
            Cut(element.transform, "Roof", new Vector3(0f, 2.85f - 0.15f, 0f), new Vector3(3.6f, 0.28f, 2.2f), Quaternion.identity, face);
            Cut(element.transform, "Roof Top", new Vector3(0f, 3.2f - 0.15f, 0f), new Vector3(1.7f, 0.5f, 1.2f), Quaternion.identity, face);
            Shadow(element.transform, new Vector3(0f, 1.6f, 0f), new Vector3(3.6f, 3.6f, 0.06f));
        }

        private void Tree(Vector3 position, float yaw, Rng rng, Material face, Material hole)
        {
            var element = Element("Paper Tree", position, yaw);
            var height = rng.NextFloat(2.8f, 4.4f);
            Cut(element.transform, "Trunk", new Vector3(0f, height * 0.3f - 0.15f, 0f), new Vector3(0.32f, height * 0.6f, 0.3f), Quaternion.identity, face);
            Cut(element.transform, "Crown 1", new Vector3(0f, height * 0.62f - 0.15f, 0f), new Vector3(2.5f, 0.42f, 0.9f), Quaternion.identity, face);
            Cut(element.transform, "Crown 2", new Vector3(0.15f, height * 0.78f - 0.15f, 0f), new Vector3(1.7f, 0.4f, 0.8f), Quaternion.identity, face);
            Cut(element.transform, "Crown 3", new Vector3(-0.1f, height * 0.92f - 0.15f, 0f), new Vector3(0.9f, 0.38f, 0.7f), Quaternion.identity, face);
            Shadow(element.transform, new Vector3(0f, height * 0.55f, 0f), new Vector3(2.5f, height, 0.06f));
            if (rng.NextInt(2) == 0)
            {
                Cut(element.transform, "Cutout", new Vector3(0.2f, height * 0.64f, 0.47f), new Vector3(0.4f, 0.4f, 0.05f), Quaternion.Euler(0f, 0f, 45f), hole);
            }
        }

        private void Ridge(Vector3 position, float yaw, int roll, Material face, Material hole, Rng rng)
        {
            var element = Element("Paper Ridge", position, yaw);
            var width = rng.NextFloat(7f, 13f);
            var height = rng.NextFloat(1.6f, 3.2f);
            Cut(element.transform, "Slab", new Vector3(0f, height * 0.5f - 0.15f, 0f), new Vector3(width, height, 0.35f), Quaternion.identity, face);
            Shadow(element.transform, new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, 0.06f));
            if (roll % 3 == 0)
            {
                Cut(element.transform, "Cutout", new Vector3(-width * 0.2f, height * 0.55f, 0.19f), new Vector3(0.5f, 0.5f, 0.05f), Quaternion.Euler(0f, 0f, 45f), hole);
            }
        }

        // 纸鸢:近圈上空飘着的菱形风筝,带一条尾巴。
        private void Kite(Vector3 position, float yaw, Rng rng, Material face)
        {
            var element = Element("Paper Kite", position, yaw + rng.NextFloat(-25f, 25f));
            var height = rng.NextFloat(4.5f, 7f);
            element.transform.localPosition = position + Vector3.up * height;
            Cut(element.transform, "Body", Vector3.zero, new Vector3(0.95f, 0.95f, 0.08f), Quaternion.Euler(0f, 0f, 45f), face);
            for (var i = 0; i < 3; i++)
            {
                Cut(element.transform, "Tail " + i, new Vector3(0.08f * i, -0.75f - i * 0.5f, 0f), new Vector3(0.1f, 0.42f, 0.04f), Quaternion.Euler(0f, 0f, 12f * i), face);
            }
        }

        private void Strip(Vector3 position, Vector3 scale, Material face)
        {
            var strip = Element("Scenery Base", position, 0f);
            Cut(strip.transform, "Base", Vector3.zero, scale, Quaternion.identity, face);
        }

        private GameObject Cut(Transform parent, string name, Vector3 localPosition, Vector3 localScale, Quaternion rotation, Material material)
        {
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name = name;
            var collider = piece.GetComponent<Collider>();
            if (collider != null)
            {
                Object.Destroy(collider);
            }

            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = localPosition;
            piece.transform.localScale = localScale;
            piece.transform.localRotation = rotation;

            var renderer = piece.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return piece;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (RenderSettings.skybox == _sky)
            {
                RenderSettings.skybox = _oldSky;
            }

            foreach (var pair in _originals)
            {
                if (pair.Key != null)
                {
                    pair.Key.sharedMaterial = pair.Value;
                }
            }

            _originals.Clear();
            if (_root != null)
            {
                _root.SetActive(false);
                RoomObjects.Destroy(_root);
            }

            foreach (var asset in _owned)
            {
                RoomObjects.Destroy(asset);
            }

            _owned.Clear();
        }
    }
}
