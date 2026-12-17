using System;
using System.Collections.Generic;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 像素世界的场景美术：有限调色板（深靛地面 + 青/品红/琥珀点缀）接管房间几何，
    /// 再铺"大像素"棋盘地格、网格线、行动边界饰条、出入口发光垫、入口到奖励点的电路走线、
    /// 四角的像素块堆，以及按面积/周长生成的像素块簇、沿墙像素块、发光信标与中场掩体簇旁的数据块。
    /// 只接管房间几何与装饰，战斗提示、门和角色不参与染色。
    /// 房间面积 ×25 放大后：地格格距仍保持世界规则格距（不随房间拉粗），布景数量按面积/周长增长，不设硬上限。
    /// 离房时 Dispose 恢复原材质并销毁全部装饰与自有资产，不残留场景状态。
    /// </summary>
    public sealed class PixelScenery : IDisposable
    {
        // 有限调色板：地面压深，让敌我可读性色（敌红橙、己方白蓝）永远能和背景分离。
        // 俯视下场景光照很暗：结构面靠自发光兜底亮度，墙最亮、掩体次之、地面再次之，
        // 网格线压到墙以下，保证「墙/掩体/地面」三层可辨而装饰线不抢主体。
        private static readonly Color FloorBase = Rgb(44, 46, 78);
        private static readonly Color Tile = Rgb(58, 60, 96);
        private static readonly Color GridLine = Rgb(86, 90, 136);
        private static readonly Color WallBody = Rgb(96, 102, 156);
        private static readonly Color WallTrim = Rgb(140, 146, 204);
        private static readonly Color CoverBody = Rgb(40, 116, 108);
        private static readonly Color AccentCyan = Rgb(53, 224, 214);
        private static readonly Color AccentMagenta = Rgb(224, 71, 158);
        private static readonly Color EntryAmber = Rgb(242, 163, 60);
        private static readonly Color Outline = Rgb(8, 9, 18);

        /// <summary>地砖碎块在 ×1 房间的基准数量（按面积 × scale² 换算，不设硬上限）。</summary>
        public const int FloorBitBaseCount = 24;

        /// <summary>地砖碎块合并成的网格批次数（测试按批次数核对顶点总数）。</summary>
        public const int FloorBitBatchCount = 3;

        /// <summary>像素块簇的平均占地（平方米/簇）；数量按场地面积换算，不设硬上限。</summary>
        public const float BlockClusterSquareMetres = 140f;

        /// <summary>发光信标的平均占地（平方米/座）；数量按场地面积换算，不设硬上限。</summary>
        public const float BeaconSquareMetres = 420f;

        /// <summary>沿墙像素块的基础间距（米/块，在 ×1 房间口径下）；数量按周长 × scale 换算，不设硬上限。</summary>
        public const float PerimeterBlockMetres = 6f;

        /// <summary>每个中场掩体簇旁补的数据块件数。</summary>
        public const int ClusterDecorPieces = 3;

        // 以下尺寸/内缩全部以地面格距（世界规则格距 1.5 米）为相对单位，不写死房间坐标。
        private const float BoundaryInsetCells = 0.2333f;
        private const float BoundaryWidthCells = 0.1467f;
        private const float DoorPadOffsetCells = 0.8f;
        private const float DoorPadInnerOffsetCells = 1.7333f;
        private const float DoorPadSizeCells = 1.4667f;
        private const float DoorPadInnerSizeCells = 0.4667f;
        private const float TraceStartCells = 1.2f;
        private const float TraceWidthCells = 0.06f;
        private const float CornerOffsetCells = 0.7333f;
        private static readonly float[] CornerSizeCells = { 0.3467f, 0.2467f, 0.1467f };
        private static readonly float[] CornerHeightCells = { 0.1733f, 0.47f, 0.6667f };

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private readonly Room _room;
        private readonly RoomLayout _layout;
        private readonly float _grid;
        private readonly float _scale;
        private readonly float _halfX;
        private readonly float _halfZ;
        private readonly float _width;
        private readonly float _depth;
        private readonly int _cellsX;
        private readonly int _cellsZ;
        private readonly List<Vector3> _decorations = new List<Vector3>();
        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly GameObject _root = new GameObject("Pixel Scenery");
        private Transform _pastoral;
        private int _count;
        private int _meshBatches;
        private bool _disposed;

        /// <summary>按面积/周长生成的布景实例总数（地砖碎块、像素块簇、沿墙块、信标与簇旁数据块）。</summary>
        public int DecorationCount => _count;

        /// <summary>每件布景在世界里的落点（定向用例核对玩家周围有没有布景）。</summary>
        public IReadOnlyList<Vector3> Decorations => _decorations;

        /// <summary>地格边长（世界米）。放大后仍等于世界规则格距，地面图案不会变粗。</summary>
        public float FloorCellSize => _grid;

        /// <summary>棋盘地格四边形数量（随房间面积自动增长）。</summary>
        public int FloorTileCount { get; private set; }

        /// <summary>地砖碎块四边形数量（按面积密度生成）。</summary>
        public int FloorBitCount { get; private set; }

        /// <summary>场内像素块簇数量（按面积密度生成）。</summary>
        public int BlockClusterCount { get; private set; }

        /// <summary>沿墙像素块数量（按周长生成）。</summary>
        public int PerimeterBlockCount { get; private set; }

        /// <summary>发光信标数量（按面积密度生成）。</summary>
        public int BeaconCount { get; private set; }

        /// <summary>中场掩体簇旁的数据块件数（复用核心层 MidfieldClusters）。</summary>
        public int ClusterDecorationCount { get; private set; }

        /// <summary>合并后的网格批次数（同色同类一批）。</summary>
        public int BatchCount => _meshBatches;

        public PixelScenery(Room room, float grid, RoomLayout layout = null)
        {
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _layout = layout;
            _grid = grid > 0f ? grid : PixelWorld.GridSize;
            _scale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            var extents = room.Bounds.extents;
            _halfX = extents.x;
            _halfZ = extents.z;
            _width = _halfX * 2f;
            _depth = _halfZ * 2f;
            _cellsX = 2 * Mathf.FloorToInt(_halfX / _grid);
            _cellsZ = 2 * Mathf.FloorToInt(_halfZ / _grid);
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;

            // 房间自带的田园装饰先藏起来，避免两套美术叠在一起。
            var scenery = room.Root.Find(RoomBuilder.SceneryName);
            if (scenery != null && scenery.gameObject.activeSelf)
            {
                _pastoral = scenery;
                scenery.gameObject.SetActive(false);
            }

            Replace(room, RoomBuilder.GroundName, Cel("Pixel Floor", FloorBase, Scale(FloorBase, 0.5f), 0f));
            Replace(room, RoomBuilder.PerimeterName, Cel("Pixel Perimeter", WallBody, Scale(WallBody, 0.65f), 2.4f));
            Replace(room, RoomBuilder.WallsName, Cel("Pixel Wall", WallBody, Scale(WallBody, 0.65f), 2.4f));
            Replace(room, RoomBuilder.CoverName, Cel("Pixel Cover", CoverBody, Scale(CoverBody, 0.65f), 2.4f));
            Replace(room, RoomBuilder.PlatformsName, Cel("Pixel Platform", CoverBody, Scale(CoverBody, 0.65f), 2.4f));
            Replace(room, RoomBuilder.RampsName, Cel("Pixel Ramp", CoverBody, Scale(CoverBody, 0.65f), 2.4f));

            var random = new System.Random(SeedOf(room.TemplateId));
            BuildFloor();
            BuildFloorBits(random);
            BuildBlockClusters(random);
            BuildPerimeterBlocks(random);
            BuildBeacons(random);
            BuildMidfieldDressing(random);
            BuildBoundary();
            BuildDoorPads();
            BuildTraces();
            BuildCornerStacks();
            Debug.Log($"[Shards][Pixel] scenery template={room.TemplateId} scale={_scale:0.##} floorCell={_grid:0.###} " +
                      $"floorTiles={FloorTileCount} floorBits={FloorBitCount} blockClusters={BlockClusterCount} " +
                      $"perimeterBlocks={PerimeterBlockCount} beacons={BeaconCount} clusters={(_layout != null ? _layout.MidfieldClusters.Count : 0)} " +
                      $"clusterDecor={ClusterDecorationCount} decorations={_count} batches={_meshBatches}");
        }

        private void BuildFloor()
        {
            var tiles = new Batch();
            var lines = new Batch();
            var spanX = _cellsX * _grid;
            var spanZ = _cellsZ * _grid;
            var startX = -spanX * 0.5f;
            var startZ = -spanZ * 0.5f;
            for (var i = 0; i < _cellsX; i++)
            {
                for (var j = 0; j < _cellsZ; j++)
                {
                    if ((i + j) % 2 != 0) continue;
                    tiles.Quad(startX + (i + 0.5f) * _grid, startZ + (j + 0.5f) * _grid, _grid, _grid, 0.012f);
                    FloorTileCount++;
                }
            }

            // 网格线：每格边界一条细线，"格距"作为场地尺度直接读得出来。
            var lineWidth = _grid * 0.04f;
            for (var i = 0; i <= _cellsX; i++)
            {
                lines.Quad(startX + i * _grid, 0f, lineWidth, spanZ, 0.02f);
            }

            for (var j = 0; j <= _cellsZ; j++)
            {
                lines.Quad(0f, startZ + j * _grid, spanX, lineWidth, 0.02f);
            }

            AddMesh("Pixel Tiles", tiles, Cel("Pixel Tile", Tile, Scale(Tile, 0.5f), 0f));
            AddMesh("Pixel Grid Lines", lines, Cel("Pixel Grid Line", GridLine, Scale(GridLine, 0.45f), 0f));
        }

        // 地砖碎块：按面积密度散在场内（基准 FloorBitBaseCount 块 ×scale²，不设上限），用低饱和结构色不抢敌我可读性色。
        private void BuildFloorBits(System.Random rng)
        {
            var count = RoomScaleDensity.AreaCount(FloorBitBaseCount, _scale);
            if (count <= 0) return;
            var batches = new[] { new Batch(), new Batch(), new Batch() };
            var margin = _grid * 1.5f;
            var spanX = Mathf.Max(_grid * 0.1f, _halfX - margin);
            var spanZ = Mathf.Max(_grid * 0.1f, _halfZ - margin);
            for (var i = 0; i < count; i++)
            {
                var x = Mathf.Lerp(-spanX, spanX, (float)rng.NextDouble());
                var z = Mathf.Lerp(-spanZ, spanZ, (float)rng.NextDouble());
                var size = _grid * (0.2f + (float)rng.NextDouble() * 0.3f);
                batches[i % batches.Length].Quad(x, z, size, size, 0.026f + (i % batches.Length) * 0.0004f);
                FloorBitCount++;
                Record(new Vector2(x, z));
            }

            var paints = new[]
            {
                Cel("Pixel Flat Bit", Tile, Scale(Tile, 0.4f), 0f),
                Cel("Pixel Grid Bit", GridLine, Scale(GridLine, 0.4f), 0f),
                Cel("Pixel Trim Bit", WallTrim, Scale(WallTrim, 0.35f), 0f),
            };
            for (var i = 0; i < batches.Length; i++)
            {
                if (batches[i].Count > 0)
                {
                    AddMesh("Pixel Floor Bits " + i, batches[i], paints[i]);
                }
            }
        }

        // 像素块簇：按面积每约 140 平方米一簇（不设上限），每簇 2–4 块结构色方块 + 内嵌亮心，
        // 放大后俯视 32×18 米窗口里也有稳定的像素细节，不显空旷。
        private void BuildBlockClusters(System.Random rng)
        {
            var count = Mathf.Max(3, AreaPer(BlockClusterSquareMetres));
            if (count <= 0) return;
            var batches = new[] { new Batch(), new Batch(), new Batch(), new Batch() };
            for (var i = 0; i < count; i++)
            {
                if (!TryPlace(rng, _grid * 1.5f, _grid * 0.55f, out var point)) continue;
                BlockClusterCount++;
                Record(point);
                var pieces = 2 + rng.Next(0, 3);
                for (var p = 0; p < pieces; p++)
                {
                    var ox = _grid * ((float)rng.NextDouble() * 0.7f - 0.35f);
                    var oz = _grid * ((float)rng.NextDouble() * 0.7f - 0.35f);
                    var size = _grid * (0.25f + (float)rng.NextDouble() * 0.3f);
                    var batchIndex = rng.Next(0, batches.Length);
                    var y = 0.030f + p * 0.0004f;
                    batches[batchIndex].Quad(point.x + ox, point.y + oz, size, size, y);
                    if ((p & 1) == 0)
                    {
                        batches[(batchIndex + 1) % batches.Length].Quad(
                            point.x + ox, point.y + oz, size * 0.45f, size * 0.45f, y + 0.0002f);
                    }
                }
            }

            var paints = new[]
            {
                Cel("Pixel Block Tile", Tile, Scale(Tile, 0.5f), 0f),
                Cel("Pixel Block Grid", GridLine, Scale(GridLine, 0.48f), 0f),
                Cel("Pixel Block Trim", WallTrim, Scale(WallTrim, 0.42f), 0f),
                Cel("Pixel Block Cover", CoverBody, Scale(CoverBody, 0.42f), 0f),
            };
            for (var i = 0; i < batches.Length; i++)
            {
                if (batches[i].Count > 0) AddMesh("Pixel Blocks " + i, batches[i], paints[i]);
            }
        }

        // 沿墙像素块：按周长每约 6 米一块（不设上限），沿四边均布并沿切线抖动；避开门前。
        private void BuildPerimeterBlocks(System.Random rng)
        {
            var count = PerimeterPer(PerimeterBlockMetres, 8);
            if (count <= 0) return;
            var inset = _grid;
            var left = -_halfX + inset;
            var right = _halfX - inset;
            var bottom = -_halfZ + inset;
            var top = _halfZ - inset;
            var spanX = Mathf.Max(0.1f, right - left);
            var spanZ = Mathf.Max(0.1f, top - bottom);
            var perimeter = 2f * (spanX + spanZ);
            var batches = new[] { new Batch(), new Batch(), new Batch() };
            var clampX = Mathf.Max(0.1f, _halfX - _grid * 0.8f);
            var clampZ = Mathf.Max(0.1f, _halfZ - _grid * 0.8f);
            for (var i = 0; i < count; i++)
            {
                var t = (i + 0.5f) / count * perimeter;
                Vector2 point;
                Vector2 tangent;
                if (t < spanX)
                {
                    point = new Vector2(left + t, bottom);
                    tangent = Vector2.right;
                }
                else if (t < spanX + spanZ)
                {
                    point = new Vector2(right, bottom + (t - spanX));
                    tangent = Vector2.up;
                }
                else if (t < spanX * 2f + spanZ)
                {
                    point = new Vector2(right - (t - spanX - spanZ), top);
                    tangent = Vector2.left;
                }
                else
                {
                    point = new Vector2(left, top - (t - spanX * 2f - spanZ));
                    tangent = Vector2.down;
                }

                point += tangent * (_grid * ((float)rng.NextDouble() * 0.9f - 0.45f));
                point.x = Mathf.Clamp(point.x, -clampX, clampX);
                point.y = Mathf.Clamp(point.y, -clampZ, clampZ);
                if (!AvoidsGeometry(point, _grid * 0.45f)) continue;
                PerimeterBlockCount++;
                Record(point);
                var size = _grid * (0.35f + (float)rng.NextDouble() * 0.25f);
                var batchIndex = i % batches.Length;
                batches[batchIndex].Quad(point.x, point.y, size, size, 0.032f);
                var inward = new Vector2(-point.x, -point.y);
                if (inward.sqrMagnitude > 1e-4f) inward.Normalize();
                batches[(batchIndex + 1) % batches.Length].Quad(
                    point.x + inward.x * _grid * 0.45f, point.y + inward.y * _grid * 0.45f,
                    size * 0.55f, size * 0.55f, 0.0324f);
            }

            var paints = new[]
            {
                Cel("Pixel Wall Bit", WallTrim, Scale(WallTrim, 0.42f), 0f),
                Cel("Pixel Wall Bit Dark", Tile, Scale(Tile, 0.5f), 0f),
                Cel("Pixel Wall Bit Cover", CoverBody, Scale(CoverBody, 0.46f), 0f),
            };
            for (var i = 0; i < batches.Length; i++)
            {
                if (batches[i].Count > 0) AddMesh("Pixel Wall Bits " + i, batches[i], paints[i]);
            }
        }

        // 发光信标：按面积每约 420 平方米一座（不设上限），深色底座加青/品红/琥珀亮心，稀疏点缀不抢主体。
        private void BuildBeacons(System.Random rng)
        {
            var count = Mathf.Max(2, AreaPer(BeaconSquareMetres));
            if (count <= 0) return;
            var bases = new Batch();
            var accents = new[] { new Batch(), new Batch(), new Batch() };
            for (var i = 0; i < count; i++)
            {
                if (!TryPlace(rng, _grid * 1.5f, _grid * 0.5f, out var point)) continue;
                BeaconCount++;
                Record(point);
                var outer = _grid * (0.45f + (float)rng.NextDouble() * 0.25f);
                bases.Quad(point.x, point.y, outer, outer, 0.038f);
                accents[i % accents.Length].Quad(point.x, point.y, outer * 0.5f, outer * 0.5f, 0.040f);
            }

            if (bases.Count > 0)
            {
                AddMesh("Pixel Beacon Bases", bases, Cel("Pixel Beacon Base", FloorBase, Scale(FloorBase, 0.25f), 0f));
            }

            var accentsPaint = new[]
            {
                Cel("Pixel Beacon Cyan", AccentCyan, Scale(AccentCyan, 0.55f), 0f),
                Cel("Pixel Beacon Magenta", AccentMagenta, Scale(AccentMagenta, 0.55f), 0f),
                Cel("Pixel Beacon Amber", EntryAmber, Scale(EntryAmber, 0.55f), 0f),
            };
            for (var i = 0; i < accents.Length; i++)
            {
                if (accents[i].Count > 0) AddMesh("Pixel Beacons " + i, accents[i], accentsPaint[i]);
            }
        }

        // 中场掩体簇旁的数据块：复用核心层按面积生成的 MidfieldClusters，每簇周围环向找空位铺 3 块结构色数据块，
        // 让放大后按面积补的掩体簇旁边也有本世界的布景，而不是孤立盒子。簇心可能正是核心层放的掩体，所以不写死簇心。
        private void BuildMidfieldDressing(System.Random rng)
        {
            if (_layout == null || _layout.MidfieldClusters.Count == 0) return;
            var batches = new[] { new Batch(), new Batch(), new Batch() };
            var ringRadii = new[] { _grid * 1.5f, _grid * 1.15f, _grid * 1.9f, _grid * 0.85f };
            for (var clusterIndex = 0; clusterIndex < _layout.MidfieldClusters.Count; clusterIndex++)
            {
                var cluster = _layout.MidfieldClusters[clusterIndex];
                for (var p = 0; p < ClusterDecorPieces; p++)
                {
                    var placed = false;
                    Vector2 point = default;
                    for (var radiusIndex = 0; radiusIndex < ringRadii.Length && !placed; radiusIndex++)
                    {
                        for (var attempt = 0; attempt < 12 && !placed; attempt++)
                        {
                            var angle = (p + clusterIndex * 0.7f) * Mathf.PI * 2f / ClusterDecorPieces + attempt * Mathf.PI / 6f;
                            var candidate = cluster + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * ringRadii[radiusIndex];
                            if (Mathf.Abs(candidate.x) > _halfX - _grid || Mathf.Abs(candidate.y) > _halfZ - _grid) continue;
                            if (!AvoidsGeometry(candidate, _grid * 0.25f)) continue;
                            point = candidate;
                            placed = true;
                        }
                    }

                    if (!placed) continue;
                    ClusterDecorationCount++;
                    Record(point);
                    var size = _grid * (0.35f + (float)rng.NextDouble() * 0.2f);
                    var batchIndex = p % batches.Length;
                    var y = 0.033f + p * 0.0005f;
                    batches[batchIndex].Quad(point.x, point.y, size, size, y);
                    batches[(batchIndex + 1) % batches.Length].Quad(point.x, point.y, size * 0.45f, size * 0.45f, y + 0.0002f);
                }
            }

            var paints = new[]
            {
                Cel("Pixel Cluster Tile", Tile, Scale(Tile, 0.5f), 0f),
                Cel("Pixel Cluster Grid", GridLine, Scale(GridLine, 0.46f), 0f),
                Cel("Pixel Cluster Trim", WallTrim, Scale(WallTrim, 0.42f), 0f),
            };
            for (var i = 0; i < batches.Length; i++)
            {
                if (batches[i].Count > 0) AddMesh("Pixel Cluster Bits " + i, batches[i], paints[i]);
            }
        }

        private static int SeedOf(string text)
        {
            unchecked
            {
                var hash = 2166136261;
                if (text != null)
                {
                    for (var i = 0; i < text.Length; i++) hash = (hash ^ text[i]) * 16777619;
                }

                return unchecked((int)hash);
            }
        }

        private int AreaPer(float squareMetresPerItem) =>
            RoomScaleDensity.FromArea(1f / squareMetresPerItem, new Vector2(_width, _depth));

        private int PerimeterPer(float metresPerItem, int minimum)
        {
            var baseCount = Mathf.Max(minimum, Mathf.RoundToInt(2f * (_width + _depth) / _scale / metresPerItem));
            return RoomScaleDensity.PerimeterCount(baseCount, _scale);
        }

        private bool TryPlace(System.Random rng, float margin, float clearance, out Vector2 point)
        {
            for (var attempt = 0; attempt < 16; attempt++)
            {
                point = new Vector2(
                    Mathf.Lerp(-_halfX + margin, _halfX - margin, (float)rng.NextDouble()),
                    Mathf.Lerp(-_halfZ + margin, _halfZ - margin, (float)rng.NextDouble()));
                if (!AvoidsGeometry(point, clearance)) continue;
                return true;
            }

            point = default;
            return false;
        }

        private bool AvoidsGeometry(Vector2 point, float clearance)
        {
            if (_layout == null) return true;
            if (ClashesWithBoxes(point, clearance)) return false;
            foreach (var door in _layout.Doors)
            {
                if (Vector2.Distance(door.Position, point) < clearance + _grid * 1.5f) return false;
            }

            return true;
        }

        private bool ClashesWithBoxes(Vector2 point, float clearance)
        {
            if (_layout == null) return false;
            foreach (var box in _layout.Walls)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            }

            foreach (var box in _layout.Cover)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            }

            foreach (var box in _layout.Platforms)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < clearance) return true;
            }

            foreach (var ramp in _layout.Ramps)
            {
                if (RoomGeometry.DistanceToFootprint(ramp.Center, ramp.Size, ramp.Yaw, point) < clearance) return true;
            }

            return false;
        }

        private void Record(Vector2 local)
        {
            _count++;
            var origin = _root.transform.position;
            _decorations.Add(new Vector3(origin.x + local.x, origin.y, origin.z + local.y));
        }

        private void BuildBoundary()
        {
            // 围墙内沿一圈亮色饰条：行动边界在任何档位都一眼可读。
            var inset = _grid * BoundaryInsetCells;
            var width = _grid * BoundaryWidthCells;
            var batch = new Batch();
            batch.Quad(0f, _halfZ - inset, _halfX * 2f - inset * 2f, width, 0.03f);
            batch.Quad(0f, -_halfZ + inset, _halfX * 2f - inset * 2f, width, 0.03f);
            batch.Quad(_halfX - inset, 0f, width, _halfZ * 2f - inset * 2f, 0.03f);
            batch.Quad(-_halfX + inset, 0f, width, _halfZ * 2f - inset * 2f, 0.03f);
            AddMesh("Pixel Boundary", batch, Cel("Pixel Trim", WallTrim, Scale(WallTrim, 0.4f), 0f));
        }

        private void BuildDoorPads()
        {
            var entries = new Batch();
            var exits = new Batch();
            var pad = _grid * DoorPadSizeCells;
            var innerSize = _grid * DoorPadInnerSizeCells;
            foreach (var door in _room.Doors)
            {
                var local = door.Position + door.Inward * (_grid * DoorPadOffsetCells) - _root.transform.position;
                var inner = door.Position + door.Inward * (_grid * DoorPadInnerOffsetCells) - _root.transform.position;
                var batch = door.Role == RoomDoorRole.Entry ? entries : exits;
                batch.Quad(local.x, local.z, pad, pad, 0.05f);
                batch.Quad(inner.x, inner.z, innerSize, innerSize, 0.05f);
            }

            if (entries.Count > 0)
            {
                AddMesh("Pixel Entry Pads", entries, Cel("Pixel Entry", EntryAmber, Scale(EntryAmber, 0.6f), 0f));
            }

            if (exits.Count > 0)
            {
                AddMesh("Pixel Exit Pads", exits, Cel("Pixel Exit", AccentCyan, Scale(AccentCyan, 0.6f), 0f));
            }
        }

        private void BuildTraces()
        {
            RoomDoorSocket entry = null;
            foreach (var door in _room.Doors)
            {
                if (door.Role == RoomDoorRole.Entry)
                {
                    entry = door;
                    break;
                }
            }

            if (entry == null) return;
            var origin = _root.transform.position;
            var start = entry.Position + entry.Inward * (_grid * TraceStartCells) - origin;
            var end = _room.RewardSpot - origin;
            var targetX = SnapToLine(end.x, _cellsX);
            var targetZ = SnapToLine(end.z, _cellsZ);
            var batch = new Batch();
            var width = _grid * TraceWidthCells;
            Segment(batch, start.x, start.z, targetX, start.z, width);
            Segment(batch, targetX, start.z, targetX, targetZ, width);
            if (batch.Count > 0)
            {
                AddMesh("Pixel Trace", batch, Cel("Pixel Trace", AccentMagenta, Scale(AccentMagenta, 0.55f), 0f));
            }
        }

        // 网格线位于 -span/2 + i*grid;把端点吸附到最近的线上,走线永远沿格线。
        private float SnapToLine(float value, int cells)
        {
            var start = -cells * _grid * 0.5f;
            return start + Mathf.Round((value - start) / _grid) * _grid;
        }

        private static void Segment(Batch batch, float x0, float z0, float x1, float z1, float width)
        {
            var epsilon = width * 0.5f;
            if (Math.Abs(x1 - x0) < epsilon && Math.Abs(z1 - z0) < epsilon) return;
            if (Math.Abs(z1 - z0) < epsilon)
            {
                batch.Quad((x0 + x1) * 0.5f, z0, Math.Abs(x1 - x0), width, 0.017f);
            }
            else if (Math.Abs(x1 - x0) < epsilon)
            {
                batch.Quad(x0, (z0 + z1) * 0.5f, width, Math.Abs(z1 - z0), 0.017f);
            }
            else
            {
                batch.Quad((x0 + x1) * 0.5f, (z0 + z1) * 0.5f, Math.Abs(x1 - x0), Math.Abs(z1 - z0), 0.017f);
            }
        }

        private void BuildCornerStacks()
        {
            var paint = new[]
            {
                Cel("Pixel Bit Cyan", AccentCyan, Scale(AccentCyan, 0.5f), 0f),
                Cel("Pixel Bit Magenta", AccentMagenta, Scale(AccentMagenta, 0.5f), 0f),
                Cel("Pixel Bit Amber", EntryAmber, Scale(EntryAmber, 0.5f), 0f),
            };
            var cornerOffset = _grid * CornerOffsetCells;
            for (var sx = -1; sx <= 1; sx += 2)
            {
                for (var sz = -1; sz <= 1; sz += 2)
                {
                    for (var level = 0; level < CornerSizeCells.Length; level++)
                    {
                        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        cube.name = "Pixel Bit " + sx + " " + sz + " " + level;
                        RemoveCollider(cube);
                        cube.transform.SetParent(_root.transform, false);
                        cube.transform.localPosition = new Vector3(
                            sx * (_halfX - cornerOffset), _grid * CornerHeightCells[level], sz * (_halfZ - cornerOffset));
                        cube.transform.localScale = Vector3.one * (_grid * CornerSizeCells[level]);
                        cube.GetComponent<MeshRenderer>().sharedMaterial = paint[(level + (sx > 0 ? 0 : 1) + (sz > 0 ? 0 : 2)) % paint.Length];
                    }
                }
            }
        }

        private static void RemoveCollider(GameObject target)
        {
            var collider = target.GetComponent<Collider>();
            if (collider == null) return;
            if (Application.isPlaying) Object.Destroy(collider);
            else Object.DestroyImmediate(collider);
        }

        private Material Cel(string name, Color baseColor, Color emission, float outline)
        {
            var recipe = new CelRecipe
            {
                BaseColor = baseColor,
                VertexColorAmount = 0f,
                ShadowTint = new Color(baseColor.r * 0.6f + 0.03f, baseColor.g * 0.6f + 0.03f, baseColor.b * 0.65f + 0.07f),
                ToneSteps = 2,
                Emission = emission,
                OutlineColor = Outline,
                OutlineWidth = outline,
                OutlineMaxWorld = 0.05f,
                PaperGrain = 0f,
            };
            var material = recipe.CreateMaterial(null);
            material.name = name;
            _owned.Add(material);
            return material;
        }

        private static Color Scale(Color color, float factor) => new Color(color.r * factor, color.g * factor, color.b * factor, color.a);

        private void Replace(Room room, string group, Material material)
        {
            var node = room.Root.Find(group);
            if (node == null) return;
            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                if (_originals.ContainsKey(renderer)) continue;
                _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = material;
            }
        }

        private MeshRenderer AddMesh(string name, Batch batch, Material paint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            var mesh = new Mesh { name = name };
            _owned.Add(mesh);
            mesh.SetVertices(batch.Vertices);
            mesh.SetNormals(batch.Normals);
            mesh.SetUVs(0, batch.Uvs);
            mesh.SetIndices(batch.Indices.ToArray(), MeshTopology.Triangles, 0);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = paint;
            _meshBatches++;
            return renderer;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var pair in _originals)
            {
                if (pair.Key != null) pair.Key.sharedMaterial = pair.Value;
            }

            _originals.Clear();
            if (_pastoral != null) _pastoral.gameObject.SetActive(true);
            if (_root != null) _root.SetActive(false);
            RoomObjects.Destroy(_root);
            foreach (var asset in _owned) RoomObjects.Destroy(asset);
            _owned.Clear();
        }

        /// <summary>
        /// XZ 平面上的水平四边形。两种绕序都发(双面兜底),法线一律朝上:
        /// 主通道 Cull Back 只画其中一面,描边通道 Cull Front 画另一面,互不打架。
        /// </summary>
        private sealed class Batch
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<int> _indices = new List<int>();

            public List<Vector3> Vertices => _vertices;
            public List<Vector3> Normals => _normals;
            public List<Vector2> Uvs => _uvs;
            public List<int> Indices => _indices;
            public int Count => _indices.Count;

            public void Quad(float cx, float cz, float width, float depth, float y)
            {
                var x0 = cx - width * 0.5f;
                var x1 = cx + width * 0.5f;
                var z0 = cz - depth * 0.5f;
                var z1 = cz + depth * 0.5f;
                var start = _vertices.Count;
                _vertices.Add(new Vector3(x0, y, z0));
                _vertices.Add(new Vector3(x1, y, z0));
                _vertices.Add(new Vector3(x1, y, z1));
                _vertices.Add(new Vector3(x0, y, z1));
                for (var i = 0; i < 4; i++)
                {
                    _normals.Add(Vector3.up);
                }

                _uvs.Add(new Vector2(0f, 0f));
                _uvs.Add(new Vector2(1f, 0f));
                _uvs.Add(new Vector2(1f, 1f));
                _uvs.Add(new Vector2(0f, 1f));
                _indices.Add(start);
                _indices.Add(start + 3);
                _indices.Add(start + 2);
                _indices.Add(start);
                _indices.Add(start + 2);
                _indices.Add(start + 1);
                _indices.Add(start);
                _indices.Add(start + 2);
                _indices.Add(start + 3);
                _indices.Add(start);
                _indices.Add(start + 1);
                _indices.Add(start + 2);
            }
        }
    }
}
