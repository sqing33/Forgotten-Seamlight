using System;
using System.Collections.Generic;
using Shards.Core.Randomness;
using Shards.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 蓝图制图世界的布景:尺寸标注线与刻度、墙顶与盒体白色描线、地面定位十字,以及按模板主题(车间/装配线/仓库)
    /// 从房间尺寸、周长与布局盒体推导的无碰撞装饰(机床、工作台、传送带托辊、货架层板、托盘等)。
    /// 所有数量都由房间尺寸与周长计算,不写固定数量或固定坐标表;挂在房间 PropRoot 下,随世界规则一起销毁。
    /// </summary>
    public sealed class BlueprintScenery : IDisposable
    {
        /// <summary>按模板 id 决定的装饰主题。</summary>
        public enum ThemeKind
        {
            Generic,
            MachineShop,
            AssemblyLine,
            RackAisle,
        }

        /// <summary>尺寸标注刻度间距(米)。</summary>
        private const float DimensionTickSpacing = 5f;

        /// <summary>地面定位十字的网格间距(米)。</summary>
        private const float FloorMarkerStep = 50f;

        /// <summary>门位周围的净空半径(米),周墙布景避开这里。</summary>
        private const float DoorClearance = 4.2f;

        /// <summary>中场布景密度:每平方米约 1/900 组,目标数量由 RoomScaleDensity.FromArea 换算,不设固定上限。</summary>
        private const float InteriorClusterDensity = 1f / 900f;

        private readonly Room _room;
        private readonly RoomLayout _layout;
        private readonly Rng _rng;
        private readonly GameObject _root;
        private readonly List<Object> _owned = new List<Object>();
        private readonly List<Rect> _blocked = new List<Rect>();
        private readonly List<Vector3> _holes = new List<Vector3>();
        private readonly Dictionary<Color, Material> _glow = new Dictionary<Color, Material>();
        private readonly float _halfX;
        private readonly float _halfZ;
        private readonly float _wallHeight;
        private Material _solidBlue;
        private Material _paleBlue;
        private Material _white;
        private Material _softLine;
        private Material _sheet;
        private GameObject _genericScenery;
        private bool _genericWasActive;
        private bool _disposed;

        /// <summary>本房间的布景主题。</summary>
        public ThemeKind Theme { get; }

        /// <summary>本次生成的布景块数(含描线与道具的每个方块),用于核对密度随面积/周长增长。</summary>
        public int DecorCount { get; private set; }

        /// <summary>按面积铺开的中场布景组数(网格单元,未截断;随场地面积增长)。</summary>
        public int InteriorCount { get; private set; }

        /// <summary>离玩家出生点最近的中场布景距离(米);没有中场布景时为正无穷。</summary>
        public float NearestInteriorDistance { get; private set; } = float.MaxValue;

        public float HalfX => _halfX;

        public float HalfZ => _halfZ;

        public float WallHeight => _wallHeight;

        public Transform Root => _root != null ? _root.transform : null;

        public BlueprintScenery(Room room, RoomLayout layout, ulong seed)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _room = room;
            _layout = layout;
            _rng = new Rng(seed == 0 ? 20261217UL : seed);
            if (layout != null)
            {
                _halfX = layout.Arena.Size.x * 0.5f;
                _halfZ = layout.Arena.Size.y * 0.5f;
                _wallHeight = layout.Arena.WallHeight;
            }
            else
            {
                _halfX = Mathf.Max(5f, room.Bounds.extents.x - 0.5f);
                _halfZ = Mathf.Max(5f, room.Bounds.extents.z - 0.5f);
                _wallHeight = Mathf.Max(3f, room.Bounds.size.y);
            }

            _root = new GameObject("Blueprint Scenery");
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Origin;
            _root.transform.rotation = Quaternion.identity;

            // 通用的田园草丛装饰节点在蓝图房间里是异物,藏起来;离房时按原状态还原。
            var generic = room.Root.Find(RoomBuilder.SceneryName);
            if (generic != null)
            {
                _genericScenery = generic.gameObject;
                _genericWasActive = _genericScenery.activeSelf;
                _genericScenery.SetActive(false);
            }

            _solidBlue = Flat("Blueprint Panel", new Color(0.12f, 0.30f, 0.56f));
            _paleBlue = Flat("Blueprint Panel Pale", new Color(0.55f, 0.72f, 0.94f));
            _sheet = Flat("Blueprint Sheet", new Color(0.93f, 0.96f, 1f));
            _white = Glow(new Color(0.94f, 0.97f, 1f));
            _softLine = Glow(new Color(0.55f, 0.72f, 0.95f));

            Theme = ResolveTheme(room.TemplateId);
            BuildExclusions();
            BuildPerimeterDimensionLines();
            BuildBoxOutlines();
            BuildFloorMarkers();
            switch (Theme)
            {
                case ThemeKind.MachineShop:
                    BuildMachineShop();
                    break;
                case ThemeKind.AssemblyLine:
                    BuildAssemblyLine();
                    break;
                case ThemeKind.RackAisle:
                    BuildRackAisle();
                    break;
                default:
                    PlacePerimeterClusters(1.8f, 28f, 2.4f, (position, rotation, index) => BuildDraftingTable(position, rotation));
                    PlaceInteriorClusters(18f, 2.4f, (position, rotation, index) => BuildDraftingTable(position, rotation));
                    break;
            }
        }

        private static ThemeKind ResolveTheme(string templateId)
        {
            var id = templateId ?? string.Empty;
            if (id.IndexOf("machine", StringComparison.OrdinalIgnoreCase) >= 0) return ThemeKind.MachineShop;
            if (id.IndexOf("assembly", StringComparison.OrdinalIgnoreCase) >= 0) return ThemeKind.AssemblyLine;
            if (id.IndexOf("rack", StringComparison.OrdinalIgnoreCase) >= 0) return ThemeKind.RackAisle;
            return ThemeKind.Generic;
        }

        private void BuildExclusions()
        {
            foreach (var door in _room.Doors)
            {
                var local = door.Position - _room.Origin;
                _holes.Add(new Vector3(local.x, local.z, DoorClearance));
            }

            if (_layout == null) return;
            foreach (var box in _layout.Cover) AddBlocked(box.Center, box.Size, box.Yaw, 0.3f);
            foreach (var box in _layout.Platforms) AddBlocked(box.Center, box.Size, box.Yaw, 0.3f);
            foreach (var ramp in _layout.Ramps) AddBlocked(ramp.Center, ramp.Size, ramp.Yaw, 0.3f);
            foreach (var box in _layout.Walls) AddBlocked(box.Center, box.Size, box.Yaw, 0.3f);
        }

        private void AddBlocked(Vector2 center, Vector2 size, float yawDegrees, float margin)
        {
            var yaw = yawDegrees * Mathf.Deg2Rad;
            var cos = Mathf.Abs(Mathf.Cos(yaw));
            var sin = Mathf.Abs(Mathf.Sin(yaw));
            var hx = (cos * size.x + sin * size.y) * 0.5f + margin;
            var hz = (sin * size.x + cos * size.y) * 0.5f + margin;
            _blocked.Add(new Rect(center.x - hx, center.y - hz, hx * 2f, hz * 2f));
        }

        private bool IsFree(float x, float z, float margin)
        {
            for (var i = 0; i < _holes.Count; i++)
            {
                var hole = _holes[i];
                var dx = x - hole.x;
                var dz = z - hole.y;
                var reach = hole.z + margin;
                if (dx * dx + dz * dz < reach * reach) return false;
            }

            for (var i = 0; i < _blocked.Count; i++)
            {
                var rect = _blocked[i];
                if (x > rect.xMin - margin && x < rect.xMax + margin && z > rect.yMin - margin && z < rect.yMax + margin) return false;
            }

            return true;
        }

        // ---- 尺寸标注与剖面线 ----

        private void BuildPerimeterDimensionLines()
        {
            var y = Mathf.Clamp(_wallHeight * 0.62f, 2.0f, Mathf.Max(2.0f, _wallHeight - 0.8f));
            var inset = 0.06f;
            var tickInset = 0.1f;
            var spanX = Mathf.Max(2f, _halfX * 2f - 1.6f);
            var spanZ = Mathf.Max(2f, _halfZ * 2f - 1.6f);

            // 四条边的尺寸线。
            Block("Dim N", new Vector3(0f, y, _halfZ - inset), Quaternion.identity, new Vector3(spanX, 0.08f, 0.05f), _white);
            Block("Dim S", new Vector3(0f, y, -_halfZ + inset), Quaternion.identity, new Vector3(spanX, 0.08f, 0.05f), _white);
            Block("Dim E", new Vector3(_halfX - inset, y, 0f), Quaternion.identity, new Vector3(0.05f, 0.08f, spanZ), _white);
            Block("Dim W", new Vector3(-_halfX + inset, y, 0f), Quaternion.identity, new Vector3(0.05f, 0.08f, spanZ), _white);

            // 刻度:按边长每 5 米一枚,数量随周长增长。
            var ticksX = Mathf.Max(2, Mathf.FloorToInt(spanX / DimensionTickSpacing));
            var ticksZ = Mathf.Max(2, Mathf.FloorToInt(spanZ / DimensionTickSpacing));
            for (var i = 0; i <= ticksX; i++)
            {
                var x = Mathf.Lerp(-spanX * 0.5f, spanX * 0.5f, i / (float)ticksX);
                Block("Tick N", new Vector3(x, y, _halfZ - tickInset), Quaternion.identity, new Vector3(0.09f, 0.55f, 0.05f), _white);
                Block("Tick S", new Vector3(x, y, -_halfZ + tickInset), Quaternion.identity, new Vector3(0.09f, 0.55f, 0.05f), _white);
            }

            for (var i = 0; i <= ticksZ; i++)
            {
                var z = Mathf.Lerp(-spanZ * 0.5f, spanZ * 0.5f, i / (float)ticksZ);
                Block("Tick E", new Vector3(_halfX - tickInset, y, z), Quaternion.identity, new Vector3(0.05f, 0.55f, 0.09f), _white);
                Block("Tick W", new Vector3(-_halfX + tickInset, y, z), Quaternion.identity, new Vector3(0.05f, 0.55f, 0.09f), _white);
            }

            // 四角十字。
            BuildCornerCross(-_halfX + 0.4f, y, _halfZ - 0.4f);
            BuildCornerCross(_halfX - 0.4f, y, _halfZ - 0.4f);
            BuildCornerCross(-_halfX + 0.4f, y, -_halfZ + 0.4f);
            BuildCornerCross(_halfX - 0.4f, y, -_halfZ + 0.4f);

            // 墙顶压线与踢脚线:给四面墙勾出工程图的轮廓。
            var crownY = _wallHeight - 0.1f;
            var skirtingY = 0.32f;
            var crownSpanX = spanX + 1.4f;
            var crownSpanZ = spanZ + 1.4f;
            Block("Crown N", new Vector3(0f, crownY, _halfZ - 0.06f), Quaternion.identity, new Vector3(crownSpanX, 0.12f, 0.06f), _softLine);
            Block("Crown S", new Vector3(0f, crownY, -_halfZ + 0.06f), Quaternion.identity, new Vector3(crownSpanX, 0.12f, 0.06f), _softLine);
            Block("Crown E", new Vector3(_halfX - 0.06f, crownY, 0f), Quaternion.identity, new Vector3(0.06f, 0.12f, crownSpanZ), _softLine);
            Block("Crown W", new Vector3(-_halfX + 0.06f, crownY, 0f), Quaternion.identity, new Vector3(0.06f, 0.12f, crownSpanZ), _softLine);
            Block("Skirting N", new Vector3(0f, skirtingY, _halfZ - 0.05f), Quaternion.identity, new Vector3(crownSpanX, 0.08f, 0.05f), _softLine);
            Block("Skirting S", new Vector3(0f, skirtingY, -_halfZ + 0.05f), Quaternion.identity, new Vector3(crownSpanX, 0.08f, 0.05f), _softLine);
            Block("Skirting E", new Vector3(_halfX - 0.05f, skirtingY, 0f), Quaternion.identity, new Vector3(0.05f, 0.08f, crownSpanZ), _softLine);
            Block("Skirting W", new Vector3(-_halfX + 0.05f, skirtingY, 0f), Quaternion.identity, new Vector3(0.05f, 0.08f, crownSpanZ), _softLine);

            // 墙面剖面线带:踢脚线以上每 3 米一条 45° 斜线,数量随墙长增长。
            BuildWallHatch(-_halfZ, _halfZ, true);
            BuildWallHatch(_halfX, 0f, false);
        }

        private void BuildCornerCross(float x, float y, float z)
        {
            Block("Corner", new Vector3(x, y, z), Quaternion.identity, new Vector3(0.5f, 0.07f, 0.06f), _white);
            Block("Corner", new Vector3(x, y, z), Quaternion.identity, new Vector3(0.06f, 0.5f, 0.07f), _softLine);
        }

        private void BuildWallHatch(float wallCoord, float unused, bool northSouth)
        {
            // northSouth: 南北墙沿 x 延伸,斜线绕 z 轴转 45°;东西墙沿 z 延伸,绕 x 轴转 45°。
            const float spacing = 3f;
            const float bandHeight = 0.8f;
            var y = 0.32f + bandHeight * 0.5f + 0.12f;
            if (northSouth)
            {
                var half = _halfX - 1.2f;
                var count = Mathf.Max(2, Mathf.FloorToInt(half * 2f / spacing));
                for (var i = 0; i <= count; i++)
                {
                    var x = Mathf.Lerp(-half, half, i / (float)count);
                    Block("Hatch", new Vector3(x, y, wallCoord - Mathf.Sign(wallCoord) * 0.05f), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.05f, bandHeight * 1.25f, 0.04f), _softLine);
                }

                return;
            }

            var halfZ = _halfZ - 1.2f;
            var countZ = Mathf.Max(2, Mathf.FloorToInt(halfZ * 2f / spacing));
            for (var i = 0; i <= countZ; i++)
            {
                var z = Mathf.Lerp(-halfZ, halfZ, i / (float)countZ);
                Block("Hatch", new Vector3(wallCoord - Mathf.Sign(wallCoord) * 0.05f, y, z), Quaternion.Euler(45f, 0f, 0f), new Vector3(0.04f, bandHeight * 1.25f, 0.05f), _softLine);
            }
        }

        private void BuildBoxOutlines()
        {
            if (_layout == null) return;
            foreach (var box in _layout.Platforms) OutlineBox(box, _softLine, 0.1f);
            foreach (var box in _layout.Cover) OutlineBox(box, _white, 0.1f);
            foreach (var box in _layout.Walls) OutlineBox(box, _softLine, 0.09f);
        }

        private void OutlineBox(RoomBox box, Material material, float width)
        {
            var y = box.Top + 0.04f;
            var rotation = Quaternion.Euler(0f, box.Yaw, 0f);
            var center = new Vector3(box.Center.x, y, box.Center.y);
            var sx = box.Size.x;
            var sz = box.Size.y;
            Block("Outline", center + rotation * new Vector3(0f, 0f, sz * 0.5f), rotation, new Vector3(sx + width, 0.06f, width), material);
            Block("Outline", center + rotation * new Vector3(0f, 0f, -sz * 0.5f), rotation, new Vector3(sx + width, 0.06f, width), material);
            Block("Outline", center + rotation * new Vector3(sx * 0.5f, 0f, 0f), rotation, new Vector3(width, 0.06f, sz + width), material);
            Block("Outline", center + rotation * new Vector3(-sx * 0.5f, 0f, 0f), rotation, new Vector3(width, 0.06f, sz + width), material);
        }

        private void BuildFloorMarkers()
        {
            const float edge = 2.5f;
            var spanX = Mathf.Max(1f, _halfX * 2f - edge * 2f);
            var spanZ = Mathf.Max(1f, _halfZ * 2f - edge * 2f);
            var nx = Mathf.FloorToInt(spanX / FloorMarkerStep);
            var nz = Mathf.FloorToInt(spanZ / FloorMarkerStep);
            for (var ix = 0; ix <= nx; ix++)
            {
                var x = -spanX * 0.5f + ix * FloorMarkerStep;
                for (var iz = 0; iz <= nz; iz++)
                {
                    var z = -spanZ * 0.5f + iz * FloorMarkerStep;
                    if (!IsFree(x, z, 0.5f)) continue;
                    Block("Marker", new Vector3(x, 0.03f, z), Quaternion.identity, new Vector3(1.2f, 0.02f, 0.09f), _softLine);
                    Block("Marker", new Vector3(x, 0.03f, z), Quaternion.identity, new Vector3(0.09f, 0.02f, 1.2f), _softLine);
                }
            }
        }

        // ---- 周长布景摆放 ----

        private void PlacePerimeterClusters(float inset, float spacing, float margin, Action<Vector3, Quaternion, int> place)
        {
            var index = 0;
            const float corner = 2.4f;
            for (var side = 0; side < 4; side++)
            {
                var length = side < 2 ? _halfX * 2f : _halfZ * 2f;
                var usable = Mathf.Max(4f, length - corner * 2f);
                var count = Mathf.Max(1, Mathf.FloorToInt(usable / spacing));
                for (var i = 0; i < count; i++)
                {
                    var t = count == 1 ? 0.5f : i / (float)(count - 1);
                    var along = Mathf.Lerp(-usable * 0.5f, usable * 0.5f, t);
                    Vector3 position;
                    Quaternion rotation;
                    switch (side)
                    {
                        case 0:
                            position = new Vector3(along, 0f, _halfZ - inset);
                            rotation = Quaternion.Euler(0f, 180f, 0f);
                            break;
                        case 1:
                            position = new Vector3(along, 0f, -_halfZ + inset);
                            rotation = Quaternion.Euler(0f, 0f, 0f);
                            break;
                        case 2:
                            position = new Vector3(_halfX - inset, 0f, along);
                            rotation = Quaternion.Euler(0f, 270f, 0f);
                            break;
                        default:
                            position = new Vector3(-_halfX + inset, 0f, along);
                            rotation = Quaternion.Euler(0f, 90f, 0f);
                            break;
                    }

                    if (!IsFree(position.x, position.z, margin)) continue;
                    place(position, rotation, index);
                    index++;
                }
            }
        }

        // ---- 中场布景:按面积铺开,不设数量上限 ----

        /// <summary>
        /// 中场主题布景:目标数量由 <see cref="RoomScaleDensity.FromArea"/> 按场地面积换算(无固定上限),
        /// 先复用核心层 <see cref="RoomLayout.MidfieldClusters"/> 按面积生成的中场掩体簇中心,再用主题间距网格补足余量。
        /// 所有候选位置都避开既有盒体、门洞两侧与关键站位,只用无碰撞装饰;离房时随根节点一起销毁。
        /// </summary>
        private void PlaceInteriorClusters(float spacing, float margin, Action<Vector3, Quaternion, int> place)
        {
            var arena = new Vector2(_halfX * 2f, _halfZ * 2f);
            var target = RoomScaleDensity.FromArea(InteriorClusterDensity, arena);
            if (target <= 0) return;

            var playerLocal = _room.PlayerSpawn - _room.Origin;
            var minGap = spacing * 0.5f;
            var placed = new List<Vector2>();
            var index = 0;

            bool TryPlace(float x, float z)
            {
                if (InteriorCount >= target) return false;
                if (!IsFree(x, z, margin)) return false;
                if (IsReserved(x, z)) return false;
                for (var i = 0; i < placed.Count; i++)
                {
                    var dx0 = x - placed[i].x;
                    var dz0 = z - placed[i].y;
                    if (dx0 * dx0 + dz0 * dz0 < minGap * minGap) return false;
                }

                var rotation = Quaternion.Euler(0f, index % 2 == 0 ? 0f : 90f, 0f);
                place(new Vector3(x, 0f, z), rotation, index);
                InteriorCount++;
                index++;
                placed.Add(new Vector2(x, z));
                var dx = x - playerLocal.x;
                var dz = z - playerLocal.z;
                var distance = Mathf.Sqrt(dx * dx + dz * dz);
                if (distance < NearestInteriorDistance) NearestInteriorDistance = distance;
                return true;
            }

            // 1) 优先落在核心层按面积生成的中场簇中心附近(掩体簇的间隙里),与核心层共用同一批面积点位。
            if (_layout != null && _layout.MidfieldClusters.Count > 0)
            {
                var offsets = new[]
                {
                    Vector2.zero, new Vector2(5.2f, 0f), new Vector2(-5.2f, 0f),
                    new Vector2(0f, 5.2f), new Vector2(0f, -5.2f),
                    new Vector2(5.2f, 5.2f), new Vector2(-5.2f, 5.2f),
                    new Vector2(5.2f, -5.2f), new Vector2(-5.2f, -5.2f),
                };
                for (var i = 0; i < _layout.MidfieldClusters.Count && InteriorCount < target; i++)
                {
                    var cluster = _layout.MidfieldClusters[i];
                    for (var k = 0; k < offsets.Length; k++)
                    {
                        if (TryPlace(cluster.x + offsets[k].x, cluster.y + offsets[k].y)) break;
                    }
                }
            }

            // 2) 余量按主题间距网格铺满整个场地内部(包括玩家出生点周围),直到达到面积换算的目标数量。
            if (InteriorCount < target)
            {
                const float edge = 8f;
                var spanX = Mathf.Max(1f, _halfX * 2f - edge * 2f);
                var spanZ = Mathf.Max(1f, _halfZ * 2f - edge * 2f);
                var nx = Mathf.Max(1, Mathf.FloorToInt(spanX / spacing));
                var nz = Mathf.Max(1, Mathf.FloorToInt(spanZ / spacing));
                for (var ix = 0; ix <= nx && InteriorCount < target; ix++)
                {
                    var x = Mathf.Lerp(-spanX * 0.5f, spanX * 0.5f, ix / (float)nx);
                    for (var iz = 0; iz <= nz && InteriorCount < target; iz++)
                    {
                        var z = Mathf.Lerp(-spanZ * 0.5f, spanZ * 0.5f, iz / (float)nz);
                        TryPlace(x, z);
                    }
                }
            }

            // 3) 面积目标仍有余量、但出生点附近被核心层按面积补的掩体占掉近点时,在出生点周围按环补到位。
            if (InteriorCount < target && NearestInteriorDistance > 24f)
            {
                for (var ring = 0; ring < 4 && InteriorCount < target; ring++)
                {
                    var radius = 12f + ring * 6f;
                    for (var step = 0; step < 16 && InteriorCount < target; step++)
                    {
                        var angle = step * Mathf.PI * 2f / 16f + ring * 0.2f;
                        TryPlace(playerLocal.x + Mathf.Cos(angle) * radius, playerLocal.z + Mathf.Sin(angle) * radius);
                    }

                    if (NearestInteriorDistance <= 24f) break;
                }
            }
        }

        /// <summary>关键站位与门洞前的一段通道留给可通行空间,不放中场布景。</summary>
        private bool IsReserved(float x, float z)
        {
            var factor = Mathf.Max(1f, _room.ScaleFactor);
            for (var i = 0; i < _holes.Count; i++)
            {
                var hole = _holes[i];
                var dx = x - hole.x;
                var dz = z - hole.y;
                var reach = hole.z + 3f * factor;
                if (dx * dx + dz * dz < reach * reach) return true;
            }

            var player = _room.PlayerSpawn - _room.Origin;
            var playerReach = 1.8f * factor;
            if ((x - player.x) * (x - player.x) + (z - player.z) * (z - player.z) < playerReach * playerReach) return true;

            if (_layout != null)
            {
                var reward = _layout.RewardSpot;
                var rewardReach = 1.2f * factor;
                if ((x - reward.x) * (x - reward.x) + (z - reward.z) * (z - reward.z) < rewardReach * rewardReach) return true;
            }

            var spawnReach = 2.2f * factor;
            foreach (var spawn in _room.EnemySpawns)
            {
                var local = spawn.Position - _room.Origin;
                if ((x - local.x) * (x - local.x) + (z - local.z) * (z - local.z) < spawnReach * spawnReach) return true;
            }

            return false;
        }

        // ---- 车间:天车、机床与工作台 ----

        private void BuildMachineShop()
        {
            var beamY = Mathf.Max(2.6f, _wallHeight - 0.85f);
            var beamSpan = Mathf.Max(2f, _halfX * 2f - 1.2f);
            Block("Gantry Beam", new Vector3(0f, beamY, 0f), Quaternion.identity, new Vector3(beamSpan, 0.22f, 0.34f), _solidBlue);
            var braces = Mathf.Max(2, Mathf.FloorToInt(beamSpan / 8f));
            for (var i = 0; i <= braces; i++)
            {
                var x = Mathf.Lerp(-beamSpan * 0.5f, beamSpan * 0.5f, i / (float)braces);
                Block("Gantry Brace", new Vector3(x, beamY + 0.16f, 0f), Quaternion.identity, new Vector3(0.12f, 0.22f, 0.7f), _softLine);
            }

            var trolleyX = _rng.NextFloat(-_halfX * 0.45f, _halfX * 0.45f);
            Block("Gantry Trolley", new Vector3(trolleyX, beamY - 0.28f, 0f), Quaternion.identity, new Vector3(0.9f, 0.36f, 0.8f), _paleBlue);
            var hookDrop = Mathf.Max(0.8f, beamY - 2.4f);
            Block("Gantry Cable", new Vector3(trolleyX, beamY - 0.48f - hookDrop * 0.5f, 0f), Quaternion.identity, new Vector3(0.08f, hookDrop, 0.08f), _white);
            Block("Gantry Hook", new Vector3(trolleyX, beamY - 0.56f - hookDrop, 0f), Quaternion.identity, new Vector3(0.42f, 0.26f, 0.42f), _paleBlue);

            PlacePerimeterClusters(2.1f, 26f, 2.5f, (position, rotation, index) =>
            {
                if (index % 2 == 0) BuildMachineTool(position, rotation);
                else BuildWorkbench(position, rotation);
            });

            // 中场按面积铺机床/工作台/料车工位,玩家出生点附近也有布景,不靠围墙与角落。
            PlaceInteriorClusters(18f, 2.6f, (position, rotation, index) =>
            {
                switch (index % 3)
                {
                    case 0: BuildMachineTool(position, rotation); break;
                    case 1: BuildWorkbench(position, rotation); break;
                    default: BuildMaterialCart(position, rotation); break;
                }
            });
        }

        private void BuildMaterialCart(Vector3 position, Quaternion rotation)
        {
            var root = NewCluster("Material Cart", position, rotation);
            Part(root.transform, "Deck", new Vector3(0f, 0.62f, 0f), new Vector3(1.8f, 0.12f, 1.05f), _paleBlue);
            Part(root.transform, "Wheel L", new Vector3(-0.68f, 0.26f, 0f), new Vector3(0.16f, 0.52f, 0.94f), _solidBlue);
            Part(root.transform, "Wheel R", new Vector3(0.68f, 0.26f, 0f), new Vector3(0.16f, 0.52f, 0.94f), _solidBlue);
            Part(root.transform, "Crate A", new Vector3(-0.42f, 0.95f, 0f), new Vector3(0.62f, 0.54f, 0.72f), _solidBlue);
            Part(root.transform, "Crate B", new Vector3(0.4f, 0.87f, 0.04f), new Vector3(0.54f, 0.38f, 0.62f), _sheet);
            Part(root.transform, "Handle", new Vector3(1.05f, 0.86f, 0f), new Vector3(0.1f, 0.1f, 0.86f), _white);
        }

        private void BuildMachineTool(Vector3 position, Quaternion rotation)
        {
            var root = NewCluster("Machine Tool", position, rotation);
            Part(root.transform, "Cabinet", new Vector3(0f, 0.48f, 0f), new Vector3(2.3f, 0.96f, 1.25f), _solidBlue);
            Part(root.transform, "Head", new Vector3(-0.35f, 1.28f, 0f), new Vector3(1.45f, 0.72f, 1.05f), _paleBlue);
            Part(root.transform, "Panel", new Vector3(0.95f, 1.14f, 0.62f), new Vector3(0.5f, 0.42f, 0.08f), _white);
            Part(root.transform, "Chuck", new Vector3(0.45f, 0.99f, 0f), new Vector3(0.34f, 0.34f, 0.34f), _white);
        }

        private void BuildWorkbench(Vector3 position, Quaternion rotation)
        {
            var root = NewCluster("Workbench", position, rotation);
            Part(root.transform, "Top", new Vector3(0f, 0.86f, 0f), new Vector3(2.3f, 0.14f, 1.05f), _paleBlue);
            Part(root.transform, "Leg L", new Vector3(-1.0f, 0.4f, 0f), new Vector3(0.16f, 0.8f, 0.9f), _solidBlue);
            Part(root.transform, "Leg R", new Vector3(1.0f, 0.4f, 0f), new Vector3(0.16f, 0.8f, 0.9f), _solidBlue);
            Part(root.transform, "Sheet", new Vector3(0.1f, 0.95f, 0.05f), new Vector3(0.9f, 0.03f, 0.6f), _sheet);
            Part(root.transform, "Vise", new Vector3(-0.8f, 1.0f, 0f), new Vector3(0.3f, 0.22f, 0.3f), _white);
        }

        // ---- 装配线:轨道、传送带托辊与控制柜 ----

        private void BuildAssemblyLine()
        {
            var railY = Mathf.Max(2.6f, _wallHeight - 0.8f);
            var span = Mathf.Max(2f, _halfX * 2f - 1.2f);
            Block("Monorail", new Vector3(0f, railY, 0f), Quaternion.identity, new Vector3(span, 0.2f, 0.26f), _solidBlue);
            var hangers = Mathf.Max(2, Mathf.FloorToInt(span / 10f));
            for (var i = 0; i <= hangers; i++)
            {
                var x = Mathf.Lerp(-span * 0.5f, span * 0.5f, i / (float)hangers);
                Block("Monorail Hanger", new Vector3(x, railY + 0.3f, 0f), Quaternion.identity, new Vector3(0.1f, 0.42f, 0.42f), _softLine);
            }

            for (var i = 0; i < 2; i++)
            {
                var x = _rng.NextFloat(-span * 0.34f, span * 0.34f);
                Block("Monorail Arm", new Vector3(x, railY - 0.5f, 0f), Quaternion.identity, new Vector3(0.1f, 0.8f, 0.1f), _white);
                Block("Monorail Basket", new Vector3(x, railY - 0.95f, 0f), Quaternion.identity, new Vector3(0.7f, 0.24f, 0.5f), _paleBlue);
            }

            if (_layout != null)
            {
                foreach (var box in _layout.Cover)
                {
                    var alongX = box.Size.x >= box.Size.y;
                    var longLen = alongX ? box.Size.x : box.Size.y;
                    var shortLen = alongX ? box.Size.y : box.Size.x;
                    if (longLen < shortLen * 2.2f) continue;
                    DressConveyor(box, alongX, longLen, shortLen);
                }
            }

            PlacePerimeterClusters(1.8f, 30f, 2.4f, (position, rotation, index) =>
            {
                if (index % 2 == 0) BuildControlPedestal(position, rotation);
                else BuildPartsRack(position, rotation);
            });

            // 中场按面积铺短传送带岛、控制台与料架,把大厅南北两道之间的空地填起来。
            PlaceInteriorClusters(20f, 2.8f, (position, rotation, index) =>
            {
                switch (index % 3)
                {
                    case 0: BuildConveyorIsland(position, rotation); break;
                    case 1: BuildControlPedestal(position, rotation); break;
                    default: BuildPartsRack(position, rotation); break;
                }
            });
        }

        private void BuildConveyorIsland(Vector3 position, Quaternion rotation)
        {
            var root = NewCluster("Conveyor Island", position, rotation);
            Part(root.transform, "Frame", new Vector3(0f, 0.42f, 0f), new Vector3(3.1f, 0.5f, 1.35f), _solidBlue);
            Part(root.transform, "Belt", new Vector3(0f, 0.7f, 0f), new Vector3(3.0f, 0.08f, 1.15f), _paleBlue);
            Part(root.transform, "Leg L", new Vector3(-1.25f, 0.14f, 0f), new Vector3(0.16f, 0.28f, 1.15f), _solidBlue);
            Part(root.transform, "Leg R", new Vector3(1.25f, 0.14f, 0f), new Vector3(0.16f, 0.28f, 1.15f), _solidBlue);
            for (var i = 0; i < 4; i++)
            {
                var x = Mathf.Lerp(-1.15f, 1.15f, i / 3f);
                Part(root.transform, "Roller", new Vector3(x, 0.78f, 0f), new Vector3(0.16f, 0.07f, 1.0f), _white);
            }

            Part(root.transform, "Sensor", new Vector3(1.45f, 1.02f, 0.36f), new Vector3(0.12f, 0.62f, 0.12f), _white);
            Part(root.transform, "Lamp", new Vector3(1.45f, 1.38f, 0.36f), new Vector3(0.24f, 0.16f, 0.24f), _paleBlue);
        }

        private void DressConveyor(RoomBox box, bool alongX, float longLen, float shortLen)
        {
            var rotation = Quaternion.Euler(0f, box.Yaw, 0f);
            var center = new Vector3(box.Center.x, box.Top, box.Center.y);
            var railOffset = alongX
                ? new Vector3(0f, 0.03f, shortLen * 0.5f - 0.1f)
                : new Vector3(shortLen * 0.5f - 0.1f, 0.03f, 0f);
            var railScale = alongX ? new Vector3(longLen, 0.12f, 0.12f) : new Vector3(0.12f, 0.12f, longLen);
            Block("Belt Rail", center + rotation * railOffset, rotation, railScale, _softLine);
            Block("Belt Rail", center + rotation * new Vector3(-railOffset.x, railOffset.y, -railOffset.z), rotation, railScale, _softLine);

            var rollers = Mathf.Max(2, Mathf.FloorToInt(longLen / 3.2f));
            for (var i = 0; i < rollers; i++)
            {
                var t = rollers == 1 ? 0.5f : i / (float)(rollers - 1);
                var along = Mathf.Lerp(-longLen * 0.5f + 0.9f, longLen * 0.5f - 0.9f, t);
                var offset = alongX ? new Vector3(along, 0.05f, 0f) : new Vector3(0f, 0.05f, along);
                var scale = alongX ? new Vector3(0.22f, 0.07f, shortLen - 0.5f) : new Vector3(shortLen - 0.5f, 0.07f, 0.22f);
                Block("Belt Roller", center + rotation * offset, rotation, scale, _white);
            }
        }

        private void BuildControlPedestal(Vector3 position, Quaternion rotation)
        {
            var root = NewCluster("Control Pedestal", position, rotation);
            Part(root.transform, "Base", new Vector3(0f, 0.6f, 0f), new Vector3(0.95f, 1.2f, 0.7f), _solidBlue);
            Part(root.transform, "Console", new Vector3(0f, 1.28f, 0.12f), new Vector3(1.05f, 0.2f, 0.86f), _paleBlue);
            Part(root.transform, "Screen", new Vector3(0f, 1.42f, 0.3f), new Vector3(0.7f, 0.26f, 0.06f), _white);
        }

        private void BuildPartsRack(Vector3 position, Quaternion rotation)
        {
            var root = NewCluster("Parts Rack", position, rotation);
            Part(root.transform, "Frame", new Vector3(0f, 0.75f, 0f), new Vector3(1.3f, 1.5f, 0.6f), _solidBlue);
            Part(root.transform, "Shelf A", new Vector3(0f, 0.56f, 0.31f), new Vector3(1.2f, 0.06f, 0.06f), _white);
            Part(root.transform, "Shelf B", new Vector3(0f, 1.08f, 0.31f), new Vector3(1.2f, 0.06f, 0.06f), _white);
            Part(root.transform, "Bin", new Vector3(0.2f, 0.74f, 0.3f), new Vector3(0.42f, 0.3f, 0.2f), _paleBlue);
        }

        // ---- 仓库:货架层板、巷道线、托盘堆 ----

        private void BuildRackAisle()
        {
            if (_layout != null)
            {
                foreach (var box in _layout.Cover)
                {
                    var alongX = box.Size.x >= box.Size.y;
                    var longLen = alongX ? box.Size.x : box.Size.y;
                    var shortLen = alongX ? box.Size.y : box.Size.x;
                    if (box.Height < 1.8f || longLen < shortLen * 2f) continue;
                    DressRack(box, alongX, longLen, shortLen);
                }
            }

            PlacePerimeterClusters(2.0f, 32f, 2.5f, (position, rotation, index) => BuildPalletStack(position, rotation));

            // 中场按面积在巷道空位摆托盘堆与独立货架,不让货架区中间空着。
            PlaceInteriorClusters(17f, 2.4f, (position, rotation, index) =>
            {
                if (index % 2 == 0) BuildPalletStack(position, rotation);
                else BuildFreeRack(position, rotation);
            });
        }

        private void BuildFreeRack(Vector3 position, Quaternion rotation)
        {
            var root = NewCluster("Free Rack", position, rotation);
            Part(root.transform, "Post L", new Vector3(-1.1f, 0.95f, 0f), new Vector3(0.12f, 1.9f, 0.72f), _solidBlue);
            Part(root.transform, "Post R", new Vector3(1.1f, 0.95f, 0f), new Vector3(0.12f, 1.9f, 0.72f), _solidBlue);
            for (var i = 0; i < 3; i++)
            {
                var y = 0.35f + i * 0.62f;
                Part(root.transform, "Shelf", new Vector3(0f, y, 0f), new Vector3(2.24f, 0.07f, 0.62f), _white);
            }

            Part(root.transform, "Box A", new Vector3(-0.5f, 0.62f, 0f), new Vector3(0.56f, 0.46f, 0.5f), _paleBlue);
            Part(root.transform, "Box B", new Vector3(0.5f, 0.62f, 0f), new Vector3(0.48f, 0.46f, 0.5f), _paleBlue);
            Part(root.transform, "Box C", new Vector3(0.05f, 1.25f, 0f), new Vector3(0.6f, 0.44f, 0.52f), _sheet);
        }

        private void DressRack(RoomBox box, bool alongX, float longLen, float shortLen)
        {
            var rotation = Quaternion.Euler(0f, box.Yaw, 0f);
            var baseCenter = new Vector3(box.Center.x, 0f, box.Center.y);
            var lineOffset = alongX
                ? new Vector3(0f, 0.03f, shortLen * 0.5f + 0.55f)
                : new Vector3(shortLen * 0.5f + 0.55f, 0.03f, 0f);
            var lineScale = alongX ? new Vector3(longLen + 0.8f, 0.02f, 0.1f) : new Vector3(0.1f, 0.02f, longLen + 0.8f);
            Block("Aisle Line", baseCenter + rotation * lineOffset, rotation, lineScale, _softLine);
            Block("Aisle Line", baseCenter + rotation * new Vector3(-lineOffset.x, lineOffset.y, -lineOffset.z), rotation, lineScale, _softLine);

            var levels = Mathf.Max(2, Mathf.FloorToInt(box.Height / 0.85f));
            for (var i = 0; i < levels; i++)
            {
                var y = box.Base + Mathf.Lerp(0.55f, box.Height - 0.25f, levels == 1 ? 0.5f : i / (float)(levels - 1));
                var offset = alongX
                    ? new Vector3(0f, y, shortLen * 0.5f + 0.06f)
                    : new Vector3(shortLen * 0.5f + 0.06f, y, 0f);
                var scale = alongX ? new Vector3(longLen, 0.07f, 0.14f) : new Vector3(0.14f, 0.07f, longLen);
                Block("Rack Shelf", baseCenter + rotation * offset, rotation, scale, _white);
                Block("Rack Shelf", baseCenter + rotation * new Vector3(-offset.x, offset.y, -offset.z), rotation, scale, _white);
            }
        }

        private void BuildPalletStack(Vector3 position, Quaternion rotation)
        {
            var root = NewCluster("Pallet Stack", position, rotation);
            var crates = 2 + _rng.NextInt(2);
            var y = 0f;
            for (var i = 0; i < crates; i++)
            {
                var width = 1.15f - i * 0.14f;
                const float height = 0.62f;
                Part(root.transform, "Crate", new Vector3(i % 2 == 0 ? 0.08f : -0.08f, y + height * 0.5f, 0f), new Vector3(width, height, 0.95f), i == 0 ? _solidBlue : _paleBlue);
                y += height;
            }

            Part(root.transform, "Label", new Vector3(0f, y + 0.01f, 0f), new Vector3(0.7f, 0.03f, 0.5f), _sheet);
        }

        // ---- 通用 ----

        private void BuildDraftingTable(Vector3 position, Quaternion rotation)
        {
            var root = NewCluster("Drafting Table", position, rotation);
            Part(root.transform, "Top", new Vector3(0f, 0.82f, 0f), new Vector3(1.9f, 0.1f, 0.95f), _sheet);
            Part(root.transform, "Leg L", new Vector3(-0.75f, 0.39f, 0f), new Vector3(0.14f, 0.78f, 0.8f), _solidBlue);
            Part(root.transform, "Leg R", new Vector3(0.75f, 0.39f, 0f), new Vector3(0.14f, 0.78f, 0.8f), _solidBlue);
            Part(root.transform, "Plan", new Vector3(0f, 0.89f, 0f), new Vector3(1.2f, 0.03f, 0.6f), _paleBlue);
        }

        // ---- 构造辅助 ----

        private GameObject NewCluster(string name, Vector3 localPosition, Quaternion localRotation)
        {
            var root = new GameObject(name);
            root.transform.SetParent(_root.transform, false);
            root.transform.localPosition = localPosition;
            root.transform.localRotation = localRotation;
            _owned.Add(root);
            return root;
        }

        private GameObject Block(string name, Vector3 localPosition, Quaternion localRotation, Vector3 scale, Material material)
        {
            return Part(_root.transform, name, localPosition, localRotation, scale, material);
        }

        private GameObject Part(Transform parent, string name, Vector3 localPosition, Vector3 scale, Material material)
        {
            return Part(parent, name, localPosition, Quaternion.identity, scale, material);
        }

        private GameObject Part(Transform parent, string name, Vector3 localPosition, Quaternion localRotation, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            DecorCount++;
            return go;
        }

        private Material Glow(Color color)
        {
            if (_glow.TryGetValue(color, out var existing)) return existing;
            var material = new Material(ShardsShaders.Cel) { name = "Blueprint Scenery Line" };
            material.SetColor("_BaseColor", Color.black);
            material.SetColor("_EmissionColor", color);
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_PaperGrain", 0f);
            _glow[color] = material;
            _owned.Add(material);
            return material;
        }

        private Material Flat(string name, Color color)
        {
            var material = new Material(ShardsShaders.Cel) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", Color.black);
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_PaperGrain", 0f);
            _owned.Add(material);
            return material;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_root != null) Object.Destroy(_root);
            if (_genericScenery != null) _genericScenery.SetActive(_genericWasActive);
            _genericScenery = null;
            foreach (var owned in _owned)
            {
                if (owned != null) Object.Destroy(owned);
            }

            _owned.Clear();
            _glow.Clear();
        }
    }
}
