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
    /// 水彩世界的场景美术:透明水色晕染的水洼与色斑、行道树、花丛、长椅、荷叶、芦苇与茶丛。
    /// 全部按房间面积与周长生成,不写固定坐标表:院内散布的数量随面积走,沿围墙一圈的数量随周长走,
    /// 物件大小随房间比例同步(√scale),所以面积 ×25 后房间依然被均匀填满、不显空旷也不缩成小点。
    /// 装饰只做画面:不带碰撞体、不参与导航与瞄准;同模板同种子必同画。
    /// 同一材质的装饰合并成一个网格,几百件装饰只有个位数渲染批次。
    /// </summary>
    internal sealed class WatercolorScenery : IDisposable
    {
        private const string RootName = "Watercolor Scenery";

        private readonly Transform _root;
        private readonly WorldStyleService _style;
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<Material> _materials = new List<Material>();
        private readonly List<Batch> _batches = new List<Batch>();
        private readonly Dictionary<StyleSlot, Batch> _bySlot = new Dictionary<StyleSlot, Batch>();
        private readonly Rect _field;
        private readonly float _floorY;
        private readonly float _height;
        private readonly float _unit;
        private readonly float _scale;
        private readonly float _width;
        private readonly float _depth;
        private readonly RoomLayout _layout;
        private readonly Vector3 _origin;
        private readonly List<Vector3> _decorations = new List<Vector3>();
        private int _count;

        /// <summary>装饰实例总数(按面积/周长生成的件数;定向用例据此核对放大前后的密度)。</summary>
        public int DecorationCount => _count;

        /// <summary>每件装饰在世界里的落点(定向用例核对玩家周围有没有布景)。</summary>
        public IReadOnlyList<Vector3> Decorations => _decorations;

        /// <summary>合并后的渲染对象数(同材质一个批次)。</summary>
        public int BatchCount
        {
            get
            {
                var count = 0;
                for (var i = 0; i < _batches.Count; i++)
                {
                    if (!_batches[i].IsEmpty) count++;
                }

                return count;
            }
        }

        public WatercolorScenery(Room room, WorldStyleService style, ulong seed, RoomLayout layout = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _style = style ?? throw new ArgumentNullException(nameof(style));

            var min = room.Bounds.min;
            var max = room.Bounds.max;
            var width = max.x - min.x;
            var depth = max.z - min.z;
            _width = width;
            _depth = depth;
            _scale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            _layout = layout;
            // 布景挂在 room.PropRoot 下,顶点按房间局部坐标生成;射线落点在世界里,所以要减去房间原点。
            _origin = room.Origin;
            _floorY = min.y - _origin.y;
            _height = max.y - min.y;
            _field = Rect.MinMaxRect(min.x - _origin.x, min.z - _origin.z, max.x - _origin.x, max.z - _origin.z);
            // 房间被面积放大时,物件大小按 √比例 放大:件数按面积成倍增多,单件也不至于缩成小点。
            _unit = Mathf.Sqrt(Mathf.Max(1f, _scale));

            _root = new GameObject(RootName).transform;
            _root.SetParent(room.PropRoot, false);

            var random = new Rng(seed, 0x5741544552434F4CUL);
            var theme = Theme(room.TemplateId);

            try
            {
                var wash = BuildWashPalette();

                // 地面水色色斑:面积驱动,几种透明水色轮换,像颜料在纸面上洇开。
                var blooms = Mathf.Max(3, AreaPer(220f));
                for (var i = 0; i < blooms; i++)
                {
                    if (!TryPlace(random, 1.2f * _unit, false, out var point)) continue;
                    var radius = random.NextFloat(2.2f, 4.8f) * _unit;
                    var thickness = random.NextFloat(0.02f, 0.07f);
                    var layer = wash[i % wash.Length];
                    var at = new Vector3(point.x, _floorY + thickness * 0.5f + i * 0.0007f, point.z);
                    layer.Append(CylinderShape, Matrix4x4.TRS(
                        at,
                        Quaternion.Euler(0f, random.NextFloat(0f, 360f), 0f),
                        new Vector3(radius * 2f, thickness, radius * 2f)));
                    Record(at);
                }

                var afterBlooms = _count;
                switch (theme)
                {
                    case "lotuswalk":
                        BuildLotuswalk(random);
                        break;
                    case "teahill":
                        BuildTeahill(random);
                        break;
                    default:
                        BuildRainpark(random);
                        break;
                }

                var afterTheme = _count;
                MidfieldDressing(random, theme);
                Debug.Log($"[Shards][Watercolor] scenery {room.TemplateId} scale={room.ScaleFactor} unit={_unit:0.00} area={_width * _depth:0} blooms={afterBlooms} themeCount={afterTheme - afterBlooms} clusterDecor={_count - afterTheme} clusters={(_layout != null ? _layout.MidfieldClusters.Count : 0)} total={_count}");
                EmitLayers(theme);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private static string Theme(string templateId)
        {
            if (string.IsNullOrEmpty(templateId)) return "";
            if (templateId.IndexOf("lotuswalk", StringComparison.OrdinalIgnoreCase) >= 0) return "lotuswalk";
            if (templateId.IndexOf("teahill", StringComparison.OrdinalIgnoreCase) >= 0) return "teahill";
            if (templateId.IndexOf("rainpark", StringComparison.OrdinalIgnoreCase) >= 0) return "rainpark";
            return "";
        }

        /// <summary>按面积换算数量:每件占 squareMetresPerItem 平方米,放大后件数随面积成倍增多、不设硬上限。</summary>
        private int AreaPer(float squareMetresPerItem) =>
            RoomScaleDensity.FromArea(1f / squareMetresPerItem, new Vector2(_width, _depth));

        /// <summary>按周长换算数量:先按原尺寸周长取基础件数,再按核心层口径乘房间水平比例,不设硬上限。</summary>
        private int PerimeterPer(float metresPerItem, int minimum)
        {
            var baseCount = Mathf.Max(minimum, Mathf.RoundToInt(2f * (_width + _depth) / _scale / metresPerItem));
            return RoomScaleDensity.PerimeterCount(baseCount, _scale);
        }

        /// <summary>雨后街心公园:行道树、花丛、水洼与沿园路一圈的长椅。</summary>
        private void BuildRainpark(Rng random)
        {
            var trees = Mathf.Max(2, AreaPer(320f));
            for (var i = 0; i < trees; i++)
            {
                if (!TryPlace(random, 2.4f * _unit, false, out var foot)) continue;
                var trunk = random.NextFloat(2.2f, 3.2f) * _unit;
                var girth = random.NextFloat(0.3f, 0.42f) * _unit;
                Layer(StyleSlot.Wood).Append(CylinderShape, Matrix4x4.TRS(
                    foot + Vector3.up * (trunk * 0.5f), Quaternion.identity, new Vector3(girth, trunk, girth)));
                var crown = random.NextFloat(2.8f, 3.6f) * _unit;
                Layer(StyleSlot.Foliage).Append(SphereShape, Matrix4x4.TRS(
                    foot + Vector3.up * (trunk + crown * 0.32f), Quaternion.identity,
                    new Vector3(crown, crown * 0.82f, crown)));
                Layer(StyleSlot.Foliage).Append(SphereShape, Matrix4x4.TRS(
                    foot + Vector3.up * (trunk + crown * 0.14f) + new Vector3(crown * 0.34f, 0f, crown * 0.18f),
                    Quaternion.identity, new Vector3(crown * 0.62f, crown * 0.5f, crown * 0.62f)));
                Record(foot);
            }

            var flowers = Mathf.Max(4, AreaPer(110f));
            for (var i = 0; i < flowers; i++)
            {
                if (!TryPlace(random, 0.8f * _unit, false, out var foot)) continue;
                var size = random.NextFloat(0.42f, 0.7f) * _unit;
                var slot = (i & 1) == 0 ? StyleSlot.Cloth : StyleSlot.Prop;
                Layer(slot).Append(SphereShape, Matrix4x4.TRS(
                    foot + Vector3.up * (size * 0.32f), Quaternion.Euler(0f, random.NextFloat(0f, 360f), 0f),
                    new Vector3(size, size * 0.62f, size)));
                Record(foot);
            }

            var puddles = Mathf.Max(1, AreaPer(700f));
            for (var i = 0; i < puddles; i++)
            {
                if (!TryPlace(random, 1.6f * _unit, true, out var point)) continue;
                var radius = random.NextFloat(1.4f, 3.0f) * _unit;
                var thickness = random.NextFloat(0.025f, 0.06f);
                var at = new Vector3(point.x, _floorY + thickness * 0.5f + i * 0.0009f, point.z);
                Wash(2).Append(CylinderShape, Matrix4x4.TRS(
                    at,
                    Quaternion.Euler(0f, random.NextFloat(0f, 360f), 0f),
                    new Vector3(radius * 2f, thickness, radius * 2.6f)));
                Record(at);
            }

            var benches = PerimeterPer(30f, 2);
            for (var i = 0; i < benches; i++)
            {
                var foot = PerimeterPoint(random, 1.5f * _unit, out var inward);
                var facing = Quaternion.LookRotation(inward, Vector3.up);
                var seat = new Vector3(3.2f, 0.22f, 0.9f) * _unit;
                var back = new Vector3(3.2f, 0.9f, 0.16f) * _unit;
                Layer(StyleSlot.Wood).Append(CubeShape, Matrix4x4.TRS(
                    foot + Vector3.up * (0.62f * _unit), facing, seat));
                Layer(StyleSlot.Wood).Append(CubeShape, Matrix4x4.TRS(
                    foot + Vector3.up * (1.12f * _unit) - inward * (0.42f * _unit), facing, back));
                Record(foot);
            }
        }

        /// <summary>荷塘栈桥:铺满水面的荷叶与偶尔一朵荷花,岸边芦苇,水里散落几块塘石。</summary>
        private void BuildLotuswalk(Rng random)
        {
            var pads = Mathf.Max(6, AreaPer(90f));
            for (var i = 0; i < pads; i++)
            {
                if (!TryPlace(random, 1.0f * _unit, true, out var point)) continue;
                var radius = random.NextFloat(0.8f, 1.6f) * _unit;
                var thickness = random.NextFloat(0.03f, 0.06f);
                var yaw = Quaternion.Euler(0f, random.NextFloat(0f, 360f), 0f);
                var at = new Vector3(point.x, _floorY + thickness * 0.5f + 0.03f + i * 0.0004f, point.z);
                Layer(StyleSlot.Grass).Append(CylinderShape, Matrix4x4.TRS(
                    at, yaw,
                    new Vector3(radius * 2f, thickness, radius * 2f)));
                if (random.NextFloat() < 0.16f)
                {
                    var bud = random.NextFloat(0.34f, 0.5f) * _unit;
                    Layer(StyleSlot.Cloth).Append(SphereShape, Matrix4x4.TRS(
                        new Vector3(point.x, _floorY + radius * 0.34f + 0.1f, point.z), Quaternion.identity,
                        new Vector3(bud, bud * 0.9f, bud)));
                }

                Record(point);
            }

            var reeds = PerimeterPer(14f, 4);
            for (var i = 0; i < reeds; i++)
            {
                var foot = PerimeterPoint(random, 1.0f * _unit, out _);
                for (var stalk = 0; stalk < 3; stalk++)
                {
                    var height = random.NextFloat(1.4f, 2.6f) * _unit;
                    var offset = new Vector3(random.NextFloat(-0.45f, 0.45f), 0f, random.NextFloat(-0.45f, 0.45f)) * _unit;
                    Layer(StyleSlot.Grass).Append(CylinderShape, Matrix4x4.TRS(
                        foot + offset + Vector3.up * (height * 0.5f), Quaternion.identity,
                        new Vector3(0.12f * _unit, height, 0.12f * _unit)));
                }

                Record(foot);
            }

            var stones = Mathf.Max(1, AreaPer(1500f));
            for (var i = 0; i < stones; i++)
            {
                if (!TryPlace(random, 1.5f * _unit, true, out var point)) continue;
                var size = random.NextFloat(1.2f, 2.0f) * _unit;
                Layer(StyleSlot.Rock).Append(SphereShape, Matrix4x4.TRS(
                    point + Vector3.up * (size * 0.18f), Quaternion.Euler(0f, random.NextFloat(0f, 360f), 0f),
                    new Vector3(size, size * 0.55f, size * 0.86f)));
                Record(point);
            }
        }

        /// <summary>坡地茶园:茶丛沿梯面成片分布,外围一圈竹丛,低处几汪雨水。</summary>
        private void BuildTeahill(Rng random)
        {
            var bushes = Mathf.Max(6, AreaPer(70f));
            for (var i = 0; i < bushes; i++)
            {
                if (!TryPlace(random, 1.0f * _unit, false, out var point)) continue;
                var width = random.NextFloat(1.0f, 1.6f) * _unit;
                var height = random.NextFloat(0.7f, 1.05f) * _unit;
                var slot = (i % 3) == 0 ? StyleSlot.Grass : StyleSlot.Foliage;
                Layer(slot).Append(SphereShape, Matrix4x4.TRS(
                    point + Vector3.up * (height * 0.34f), Quaternion.Euler(0f, random.NextFloat(0f, 360f), 0f),
                    new Vector3(width, height, width)));
                Record(point);
            }

            var bamboo = PerimeterPer(40f, 2);
            for (var i = 0; i < bamboo; i++)
            {
                var foot = PerimeterPoint(random, 1.5f * _unit, out _);
                for (var stalk = 0; stalk < 2; stalk++)
                {
                    var height = random.NextFloat(3.2f, 4.6f) * _unit;
                    var offset = new Vector3(random.NextFloat(-0.5f, 0.5f), 0f, random.NextFloat(-0.5f, 0.5f)) * _unit;
                    Layer(StyleSlot.Wood).Append(CylinderShape, Matrix4x4.TRS(
                        foot + offset + Vector3.up * (height * 0.5f), Quaternion.identity,
                        new Vector3(0.16f * _unit, height, 0.16f * _unit)));
                    Layer(StyleSlot.Foliage).Append(SphereShape, Matrix4x4.TRS(
                        foot + offset + Vector3.up * (height * 0.92f), Quaternion.identity,
                        new Vector3(0.9f, 0.7f, 0.9f) * _unit));
                }

                Record(foot);
            }

            var puddles = Mathf.Max(1, AreaPer(900f));
            for (var i = 0; i < puddles; i++)
            {
                if (!TryPlace(random, 1.4f * _unit, true, out var point)) continue;
                var radius = random.NextFloat(1.0f, 2.2f) * _unit;
                var thickness = random.NextFloat(0.025f, 0.05f);
                var at = new Vector3(point.x, _floorY + thickness * 0.5f + i * 0.0009f, point.z);
                Wash(2).Append(CylinderShape, Matrix4x4.TRS(
                    at,
                    Quaternion.Euler(0f, random.NextFloat(0f, 360f), 0f),
                    new Vector3(radius * 2f, thickness, radius * 2f)));
                Record(at);
            }
        }

        // 复用核心层按面积生成的中场簇位置:在簇中心及四周空地补本世界的装饰,放大后中场不再只有掩体与空地面。
        private void MidfieldDressing(Rng random, string theme)
        {
            if (_layout == null || _layout.MidfieldClusters.Count == 0) return;
            var offsets = new[]
            {
                Vector2.zero, new Vector2(2.6f, 0f), new Vector2(-2.6f, 0f),
                new Vector2(0f, 2.6f), new Vector2(0f, -2.6f),
            };
            const float margin = 1.0f;
            foreach (var cluster in _layout.MidfieldClusters)
            {
                var placed = 0;
                for (var i = 0; i < offsets.Length && placed < 3; i++)
                {
                    var local = cluster + offsets[i];
                    if (local.x < _field.xMin + margin || local.x > _field.xMax - margin) continue;
                    if (local.y < _field.yMin + margin || local.y > _field.yMax - margin) continue;
                    var rayOrigin = _origin + new Vector3(local.x, _floorY + _height + 1f, local.y);
                    if (!Physics.Raycast(rayOrigin, Vector3.down, out var hit, _height + 4f)) continue;
                    if (!IsWalkSurface(hit.collider)) continue;
                    var foot = hit.point - _origin;
                    AddClusterDecor(theme, placed, foot, random);
                    Record(foot);
                    placed++;
                }
            }
        }

        /// <summary>簇旁装饰:按主题在掩体簇旁补一小组本世界的景(公园小树与花丛/大荷叶与花苞/茶丛)。</summary>
        private void AddClusterDecor(string theme, int slot, Vector3 foot, Rng random)
        {
            if (theme == "lotuswalk")
            {
                var radius = random.NextFloat(1.3f, 1.9f) * _unit;
                var thickness = random.NextFloat(0.03f, 0.06f);
                var at = new Vector3(foot.x, _floorY + thickness * 0.5f + 0.04f + slot * 0.0006f, foot.z);
                Layer(StyleSlot.Grass).Append(CylinderShape, Matrix4x4.TRS(
                    at, Quaternion.Euler(0f, random.NextFloat(0f, 360f), 0f),
                    new Vector3(radius * 2f, thickness, radius * 2f)));
                if (slot == 0)
                {
                    var bud = random.NextFloat(0.5f, 0.7f) * _unit;
                    Layer(StyleSlot.Cloth).Append(SphereShape, Matrix4x4.TRS(
                        new Vector3(foot.x, _floorY + radius * 0.34f + 0.12f, foot.z), Quaternion.identity,
                        new Vector3(bud, bud * 0.95f, bud)));
                }

                return;
            }

            if (theme == "teahill")
            {
                for (var i = 0; i < 3; i++)
                {
                    var offset = new Vector3(random.NextFloat(-0.9f, 0.9f), 0f, random.NextFloat(-0.9f, 0.9f)) * _unit;
                    var width = random.NextFloat(1.1f, 1.6f) * _unit;
                    var height = random.NextFloat(0.75f, 1.05f) * _unit;
                    var slotIndex = (slot + i) % 3 == 0 ? StyleSlot.Grass : StyleSlot.Foliage;
                    Layer(slotIndex).Append(SphereShape, Matrix4x4.TRS(
                        foot + offset + Vector3.up * (height * 0.34f),
                        Quaternion.Euler(0f, random.NextFloat(0f, 360f), 0f),
                        new Vector3(width, height, width)));
                }

                return;
            }

            if (slot == 0)
            {
                var trunk = random.NextFloat(1.9f, 2.7f) * _unit;
                var girth = random.NextFloat(0.26f, 0.36f) * _unit;
                Layer(StyleSlot.Wood).Append(CylinderShape, Matrix4x4.TRS(
                    foot + Vector3.up * (trunk * 0.5f), Quaternion.identity, new Vector3(girth, trunk, girth)));
                var crown = random.NextFloat(2.4f, 3.1f) * _unit;
                Layer(StyleSlot.Foliage).Append(SphereShape, Matrix4x4.TRS(
                    foot + Vector3.up * (trunk + crown * 0.3f), Quaternion.identity,
                    new Vector3(crown, crown * 0.8f, crown)));
                return;
            }

            for (var i = 0; i < 3; i++)
            {
                var offset = new Vector3(random.NextFloat(-0.8f, 0.8f), 0f, random.NextFloat(-0.8f, 0.8f)) * _unit;
                var size = random.NextFloat(0.46f, 0.72f) * _unit;
                var colorSlot = (slot + i) % 2 == 0 ? StyleSlot.Cloth : StyleSlot.Prop;
                Layer(colorSlot).Append(SphereShape, Matrix4x4.TRS(
                    foot + offset + Vector3.up * (size * 0.32f),
                    Quaternion.Euler(0f, random.NextFloat(0f, 360f), 0f),
                    new Vector3(size, size * 0.62f, size)));
            }
        }

        // ---- 摆放 ----

        /// <summary>在场地内随机取一点,再从上方投射线落在可站立表面上(地面/平台/坡道);落在墙或掩体上就换一点。</summary>
        private bool TryPlace(Rng random, float margin, bool groundOnly, out Vector3 point)
        {
            point = default;
            for (var attempt = 0; attempt < 8; attempt++)
            {
                var x = Mathf.Lerp(_field.xMin + margin, _field.xMax - margin, random.NextFloat());
                var z = Mathf.Lerp(_field.yMin + margin, _field.yMax - margin, random.NextFloat());
                var origin = _origin + new Vector3(x, _floorY + _height + 1f, z);
                if (!Physics.Raycast(origin, Vector3.down, out var hit, _height + 4f)) continue;
                if (!IsWalkSurface(hit.collider)) continue;
                if (groundOnly && hit.point.y > _origin.y + _floorY + 0.2f) continue;
                point = hit.point - _origin;
                return true;
            }

            return false;
        }

        private void Record(Vector3 localPoint)
        {
            _count++;
            _decorations.Add(_origin + localPoint);
        }

        private Vector3 PerimeterPoint(Rng random, float inset, out Vector3 inward)
        {
            var side = random.NextInt(0, 4);
            var t = random.NextFloat();
            switch (side)
            {
                case 0:
                    inward = Vector3.forward;
                    return new Vector3(Mathf.Lerp(_field.xMin + inset, _field.xMax - inset, t), _floorY, _field.yMin + inset);
                case 1:
                    inward = Vector3.back;
                    return new Vector3(Mathf.Lerp(_field.xMin + inset, _field.xMax - inset, t), _floorY, _field.yMax - inset);
                case 2:
                    inward = Vector3.right;
                    return new Vector3(_field.xMin + inset, _floorY, Mathf.Lerp(_field.yMin + inset, _field.yMax - inset, t));
                default:
                    inward = Vector3.left;
                    return new Vector3(_field.xMax - inset, _floorY, Mathf.Lerp(_field.yMin + inset, _field.yMax - inset, t));
            }
        }

        private static bool IsWalkSurface(Collider collider)
        {
            if (collider == null) return false;
            var node = collider.transform;
            // 地面立方体直接挂在房间根节点下(名字就是 Ground);墙/掩体/平台/坡道按组节点区分。
            if (node.name == RoomBuilder.GroundName) return true;
            var parent = node.parent;
            if (parent == null) return false;
            var name = parent.name;
            return name == RoomBuilder.PlatformsName || name == RoomBuilder.RampsName;
        }

        // ---- 材质与批次 ----

        private Batch Layered(StyleSlot slot)
        {
            if (_bySlot.TryGetValue(slot, out var existing)) return existing;
            var batch = new Batch(slot.ToString());
            _bySlot.Add(slot, batch);
            _batches.Add(batch);
            return batch;
        }

        private Batch Layer(StyleSlot slot) => Layered(slot);

        private Batch[] _wash;

        private Batch[] BuildWashPalette()
        {
            var ground = _style.GetMaterial(StyleSlot.Ground);
            var colors = new[]
            {
                new[] { Rgb(236, 196, 198), Rgb(214, 156, 164) }, // 藕粉
                new[] { Rgb(188, 218, 212), Rgb(140, 192, 196) }, // 水青
                new[] { Rgb(184, 210, 236), Rgb(140, 176, 220) }, // 天青
                new[] { Rgb(244, 230, 190), Rgb(226, 196, 150) }, // 藤黄
            };
            _wash = new Batch[colors.Length];
            for (var i = 0; i < colors.Length; i++)
            {
                var material = new Material(ground) { name = "Watercolor Wash " + i };
                material.SetColor("_BaseColor", colors[i][0]);
                material.SetColor("_WashColor", colors[i][1]);
                material.SetFloat("_WashScale", 5f);
                material.SetFloat("_WashStrength", 0.3f);
                material.SetFloat("_PaperShow", 0.3f);
                material.SetFloat("_PatchCoverage", 0f);
                material.SetFloat("_FleckDensity", 0f);
                material.SetFloat("_EdgeDarken", 0.36f);
                material.SetFloat("_DistanceWash", 0.55f);
                _materials.Add(material);
                _wash[i] = new Batch("Wash " + i);
                _batches.Add(_wash[i]);
                _washMaterials.Add(material);
            }

            return _wash;
        }

        private readonly List<Material> _washMaterials = new List<Material>();

        private Batch Wash(int index) => _wash[index % _wash.Length];

        private void EmitLayers(string theme)
        {
            var slotOrder = new[]
            {
                StyleSlot.Foliage, StyleSlot.Grass, StyleSlot.Wood, StyleSlot.Rock, StyleSlot.Cloth, StyleSlot.Prop,
            };
            foreach (var slot in slotOrder)
            {
                if (_bySlot.TryGetValue(slot, out var batch))
                {
                    Emit(batch, _style.GetMaterial(slot));
                }
            }

            for (var i = 0; i < _wash.Length; i++)
            {
                Emit(_wash[i], _washMaterials[i]);
            }
        }

        private void Emit(Batch batch, Material material)
        {
            if (batch.IsEmpty) return;
            var mesh = batch.ToMesh(batch.Name);
            _meshes.Add(mesh);
            var item = new GameObject(batch.Name);
            item.transform.SetParent(_root, false);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---- 网格 ----

        private sealed class Batch
        {
            private readonly List<Vector3> _verts = new List<Vector3>();
            private readonly List<int> _tris = new List<int>();

            public Batch(string name) { Name = name; }

            public string Name { get; }

            public bool IsEmpty => _tris.Count == 0;

            public void Append(Shape shape, Matrix4x4 matrix)
            {
                var offset = _verts.Count;
                var verts = shape.Verts;
                for (var i = 0; i < verts.Length; i++) _verts.Add(matrix.MultiplyPoint3x4(verts[i]));
                var tris = shape.Tris;
                for (var i = 0; i < tris.Length; i++) _tris.Add(offset + tris[i]);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_verts);
                mesh.SetTriangles(_tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private readonly struct Shape
        {
            public Shape(Vector3[] verts, int[] tris)
            {
                Verts = verts;
                Tris = tris;
            }

            public Vector3[] Verts { get; }

            public int[] Tris { get; }
        }

        // 单位立方体(-0.5..0.5):24 个独立顶点,法线按面拉开。
        private static readonly Shape CubeShape = MakeCube();

        // 单位球(直径 1):6 纬 × 10 经。
        private static readonly Shape SphereShape = MakeSphere(6, 10);

        // 单位圆柱(直径 1,高 1,轴在 y,中心在原点):10 边 + 上下盖。
        private static readonly Shape CylinderShape = MakeCylinder(10);

        private static void AddTriangle(List<int> tris, Vector3[] verts, int a, int b, int c, Vector3 outward)
        {
            var normal = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
            if (Vector3.Dot(normal, outward) < 0f)
            {
                var swap = b;
                b = c;
                c = swap;
            }

            tris.Add(a);
            tris.Add(b);
            tris.Add(c);
        }

        private static Shape MakeCube()
        {
            var axes = new[]
            {
                new Vector3(1f, 0f, 0f), new Vector3(-1f, 0f, 0f),
                new Vector3(0f, 1f, 0f), new Vector3(0f, -1f, 0f),
                new Vector3(0f, 0f, 1f), new Vector3(0f, 0f, -1f),
            };
            var verts = new List<Vector3>();
            var tris = new List<int>();
            foreach (var n in axes)
            {
                var center = n * 0.5f;
                var right = Vector3.Cross(n, Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up).normalized * 0.5f;
                var up = Vector3.Cross(n, right).normalized * 0.5f;
                var first = verts.Count;
                verts.Add(center - right - up);
                verts.Add(center + right - up);
                verts.Add(center + right + up);
                verts.Add(center - right + up);
                AddTriangle(tris, verts.ToArray(), first, first + 1, first + 2, n);
                AddTriangle(tris, verts.ToArray(), first, first + 2, first + 3, n);
            }

            return new Shape(verts.ToArray(), tris.ToArray());
        }

        private static Shape MakeSphere(int latBands, int lonBands)
        {
            var verts = new List<Vector3>();
            for (var lat = 0; lat <= latBands; lat++)
            {
                var theta = Mathf.PI * lat / latBands;
                var y = Mathf.Cos(theta) * 0.5f;
                var r = Mathf.Sin(theta) * 0.5f;
                for (var lon = 0; lon <= lonBands; lon++)
                {
                    var phi = Mathf.PI * 2f * lon / lonBands;
                    verts.Add(new Vector3(Mathf.Cos(phi) * r, y, Mathf.Sin(phi) * r));
                }
            }

            var tris = new List<int>();
            var arr = verts.ToArray();
            for (var lat = 0; lat < latBands; lat++)
            {
                for (var lon = 0; lon < lonBands; lon++)
                {
                    var a = lat * (lonBands + 1) + lon;
                    var b = a + lonBands + 1;
                    var outward = (arr[a] + arr[a + 1] + arr[b] + arr[b + 1]) * 0.25f;
                    if (lat > 0) AddTriangle(tris, arr, a, a + 1, b, outward);
                    if (lat < latBands - 1) AddTriangle(tris, arr, a + 1, b + 1, b, outward);
                }
            }

            return new Shape(arr, tris.ToArray());
        }

        private static Shape MakeCylinder(int sides)
        {
            var verts = new List<Vector3>();
            var topStart = verts.Count;
            for (var i = 0; i < sides; i++)
            {
                var a = Mathf.PI * 2f * i / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.5f, 0.5f, Mathf.Sin(a) * 0.5f));
            }

            var bottomStart = verts.Count;
            for (var i = 0; i < sides; i++)
            {
                var a = Mathf.PI * 2f * i / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.5f, -0.5f, Mathf.Sin(a) * 0.5f));
            }

            var topCenter = verts.Count;
            verts.Add(new Vector3(0f, 0.5f, 0f));
            var bottomCenter = verts.Count;
            verts.Add(new Vector3(0f, -0.5f, 0f));

            var tris = new List<int>();
            var arr = verts.ToArray();
            for (var i = 0; i < sides; i++)
            {
                var next = (i + 1) % sides;
                var t0 = topStart + i;
                var t1 = topStart + next;
                var b0 = bottomStart + i;
                var b1 = bottomStart + next;
                var radial = new Vector3(arr[t0].x + arr[t1].x, 0f, arr[t0].z + arr[t1].z);
                AddTriangle(tris, arr, t0, t1, b0, radial);
                AddTriangle(tris, arr, t1, b1, b0, radial);
                AddTriangle(tris, arr, topCenter, t0, t1, Vector3.up);
                AddTriangle(tris, arr, bottomCenter, b0, b1, Vector3.down);
            }

            return new Shape(arr, tris.ToArray());
        }

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        public void Dispose()
        {
            if (_root != null)
            {
                _root.gameObject.SetActive(false);
                RoomObjects.Destroy(_root.gameObject);
            }

            foreach (var mesh in _meshes) RoomObjects.Destroy(mesh);
            foreach (var material in _materials) RoomObjects.Destroy(material);
            _meshes.Clear();
            _materials.Clear();
            _batches.Clear();
            _bySlot.Clear();
            _decorations.Clear();
        }
    }
}
