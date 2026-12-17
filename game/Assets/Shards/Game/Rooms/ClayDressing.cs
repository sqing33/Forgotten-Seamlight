using System;
using System.Collections.Generic;
using Shards.Core.Randomness;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 黏土世界的泥陶布景:陶罐、坯片、砖垛与泥条卷,全部按房间面积或周长生成(经
    /// <see cref="RoomScaleDensity"/> 换算,只设下限、不设会截断放大后密度的上限),
    /// 并复用核心层 <see cref="RoomLayout.MidfieldClusters"/> 在中场掩体簇旁补本世界的簇心装饰。
    /// 布景不带碰撞体、不参与导航与瞄准;同材质合并成一个网格,几百件只有个位数渲染批次。
    /// 单件尺度按 √房间比例 放大,件数按面积 ×25 增长,放大后房间仍被均匀填满。
    /// </summary>
    internal sealed class ClayDressing
    {
        public const string RootName = "Clay Dressing";

        /// <summary>按面积生成的主题布景:每多少平方米一件(不设上限)。</summary>
        public const float PotAreaStep = 140f;
        public const float ShardAreaStep = 150f;
        public const float BrickAreaStep = 260f;

        /// <summary>按周长生成的泥条卷:沿围墙每多少米一卷(不设下限截断)。</summary>
        public const float CoilPerimeterStep = 26f;

        public const int MinPots = 2;
        public const int MinShards = 2;
        public const int MinBricks = 1;
        public const int MinCoils = 2;

        /// <summary>每个核心中场掩体簇补多少件装饰(簇心一件 + 外圈两件)。</summary>
        public const int MidfieldPropsPerCluster = 3;

        private static readonly Color PotColor = Rgb(190, 112, 74);
        private static readonly Color ShardColor = Rgb(164, 106, 78);
        private static readonly Color BrickColor = Rgb(220, 196, 156);

        private readonly Transform _root;
        private readonly Room _room;
        private readonly RoomLayout _layout;
        private readonly float _floorY;
        private readonly float _unit;
        private readonly float _scale;
        private readonly float _halfX;
        private readonly float _halfZ;
        private readonly Rng _rng;
        private readonly List<Object> _owned;
        private readonly List<Batch> _batches = new List<Batch>();
        private readonly List<Vector3> _points = new List<Vector3>();
        private readonly List<Vector2> _placed = new List<Vector2>();
        private readonly List<float> _placedRadius = new List<float>();
        private int _midfieldClustersUsed;
        private int _midfieldProps;

        /// <summary>本房间按面积/周长与中场簇生成的装饰件数(不含泥团场)。</summary>
        public int DecorationCount => _points.Count;

        /// <summary>每件装饰在世界里的落点(定向用例核对玩家周围与中场簇旁是否有布景)。</summary>
        public IReadOnlyList<Vector3> Decorations => _points;

        /// <summary>复用了多少个核心层中场掩体簇(0 表示非战斗房或未传布局)。</summary>
        public int MidfieldClustersUsed => _midfieldClustersUsed;

        /// <summary>摆在中场掩体簇旁的装饰件数。</summary>
        public int MidfieldPropCount => _midfieldProps;

        /// <summary>非空材质批次数。</summary>
        public int BatchCount
        {
            get
            {
                var count = 0;
                for (var i = 0; i < _batches.Count; i++)
                {
                    if (_batches[i].Vertices.Count > 0) count++;
                }

                return count;
            }
        }

        private sealed class Batch
        {
            public Material Material;
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();
        }

        public ClayDressing(Room room, RoomLayout layout, ulong seed, float unit, Texture coil, Texture speckle,
            Func<string, Color, Texture, float, Material> material, List<Object> owned, Transform root)
        {
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _layout = layout;
            _root = root ?? throw new ArgumentNullException(nameof(root));
            _owned = owned ?? throw new ArgumentNullException(nameof(owned));
            if (material == null) throw new ArgumentNullException(nameof(material));
            _scale = room.ScaleFactor > 1f ? room.ScaleFactor : 1f;
            _unit = Mathf.Max(1f, unit);
            var min = room.Bounds.min;
            var max = room.Bounds.max;
            _halfX = (max.x - min.x) * 0.5f;
            _halfZ = (max.z - min.z) * 0.5f;
            _floorY = min.y;
            var baseSeed = seed != 0UL ? seed : 0x434C4159UL;
            _rng = new Rng(baseSeed, StableSeed(room.TemplateId));

            _batches.Add(new Batch { Material = material("Clay Pot", PotColor, coil, 1f) });
            _batches.Add(new Batch { Material = material("Clay Shard", ShardColor, coil, 1f) });
            _batches.Add(new Batch { Material = material("Clay Brick", BrickColor, speckle, 1f) });

            try
            {
                Build();
                Emit();
            }
            catch
            {
                // 材质已登记进 ClayScenery 的 _owned,由持有者统一销毁;这里只清掉半成品网格。
                foreach (var batch in _batches)
                {
                    batch.Vertices.Clear();
                    batch.Uvs.Clear();
                    batch.Triangles.Clear();
                }
                throw;
            }
        }

        /// <summary>按面积换算件数:每件占 squareMetres 平方米,放大后随面积增长、不设硬上限。</summary>
        public static int AreaCount(float squareMetresPerItem, Vector2 arenaSize) =>
            RoomScaleDensity.FromArea(1f / squareMetresPerItem, arenaSize);

        private int AreaPer(float squareMetresPerItem) =>
            AreaCount(squareMetresPerItem, new Vector2(_halfX * 2f, _halfZ * 2f));

        private int PerimeterPer(float metresPerItem, int minimum)
        {
            var rawPerimeter = 2f * ((_halfX * 2f + _halfZ * 2f) / _scale);
            var baseCount = Mathf.Max(minimum, Mathf.RoundToInt(rawPerimeter / metresPerItem));
            return RoomScaleDensity.PerimeterCount(baseCount, _scale);
        }

        private void Build()
        {
            // 先摆中场簇心装饰,再撒随机布景:簇心由核心层保证避开几何、门与出生点,
            // 先占位后,随机布景会自动绕开它们,不会把簇心挤没。
            MidfieldDressing();

            var pots = Mathf.Max(MinPots, AreaPer(PotAreaStep));
            for (var i = 0; i < pots; i++)
            {
                var radius = _rng.NextFloat(0.55f, 0.85f) * _unit;
                if (TryPlaceArea(radius + 0.2f, out var at))
                {
                    PlacePot(at, radius, _rng.NextFloat(1.1f, 1.7f) * _unit, _rng.NextFloat(0f, 360f));
                }
            }

            var shards = Mathf.Max(MinShards, AreaPer(ShardAreaStep));
            for (var i = 0; i < shards; i++)
            {
                var radius = _rng.NextFloat(0.55f, 1.05f) * _unit;
                if (TryPlaceArea(radius * 0.9f, out var at))
                {
                    PlaceShard(at, radius, _rng.NextFloat(0.12f, 0.26f) * _unit, _rng.NextFloat(0f, 360f));
                }
            }

            var bricks = Mathf.Max(MinBricks, AreaPer(BrickAreaStep));
            for (var i = 0; i < bricks; i++)
            {
                var halfWidth = _rng.NextFloat(0.42f, 0.62f) * _unit;
                if (TryPlaceArea(halfWidth + 0.25f, out var at))
                {
                    PlaceBrickStack(at, halfWidth, _rng.NextFloat(0f, 360f));
                }
            }

            var coils = PerimeterPer(CoilPerimeterStep, MinCoils);
            for (var i = 0; i < coils; i++)
            {
                var radius = _rng.NextFloat(0.18f, 0.28f) * _unit;
                if (TryPlacePerimeter(radius + 0.3f, out var at))
                {
                    PlaceCoil(at, radius, _rng.NextFloat(1.0f, 1.8f) * _unit, _rng.NextFloat(0f, 360f));
                }
            }
        }

        private void MidfieldDressing()
        {
            if (_layout == null || _layout.MidfieldClusters.Count == 0) return;
            var clusterIndex = 0;
            foreach (var cluster in _layout.MidfieldClusters)
            {
                var placedHere = 0;
                clusterIndex++;
                // 簇心一件大陶罐或砖垛;核心层保证簇心地面且避开几何、门与出生点。
                if (TryPlaceAt(cluster, 1.0f * _unit, true, out var center))
                {
                    if ((clusterIndex & 1) == 1)
                    {
                        PlacePot(center, _rng.NextFloat(0.75f, 1.0f) * _unit, _rng.NextFloat(1.3f, 1.9f) * _unit,
                            _rng.NextFloat(0f, 360f));
                    }
                    else
                    {
                        PlaceBrickStack(center, _rng.NextFloat(0.55f, 0.72f) * _unit, _rng.NextFloat(0f, 360f));
                    }

                    placedHere++;
                }

                // 外圈两件小陶片/陶罐:绕簇心 1.0–2.2 m(角色尺度,不随房间放大,避开 4.6 m 外的核心掩体)。
                for (var i = 0; i < MidfieldPropsPerCluster - 1; i++)
                {
                    var angle = _rng.NextFloat(0f, Mathf.PI * 2f);
                    var distance = _rng.NextFloat(1.0f, 2.2f);
                    var offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                    var radius = (i == 0 ? _rng.NextFloat(0.28f, 0.4f) : _rng.NextFloat(0.24f, 0.34f)) * _unit;
                    if (TryPlaceAt(cluster + offset, radius, false, out var ring))
                    {
                        if (i == 0)
                        {
                            PlaceShard(ring, radius * 1.6f, _rng.NextFloat(0.1f, 0.18f) * _unit,
                                _rng.NextFloat(0f, 360f));
                        }
                        else
                        {
                            PlacePot(ring, radius, _rng.NextFloat(0.7f, 1.0f) * _unit, _rng.NextFloat(0f, 360f));
                        }

                        placedHere++;
                    }
                }

                if (placedHere > 0)
                {
                    _midfieldClustersUsed++;
                    _midfieldProps += placedHere;
                }
            }
        }

        private bool TryPlaceArea(float radius, out Vector2 point)
        {
            var margin = radius + 0.8f;
            for (var attempt = 0; attempt < 120; attempt++)
            {
                var x = _rng.NextFloat(-_halfX + margin, _halfX - margin);
                var z = _rng.NextFloat(-_halfZ + margin, _halfZ - margin);
                var candidate = new Vector2(x, z);
                if (Clear(candidate, radius))
                {
                    point = candidate;
                    return true;
                }
            }

            point = default;
            return false;
        }

        private bool TryPlacePerimeter(float radius, out Vector2 point)
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                var side = _rng.NextInt(0, 4);
                var inset = radius + _rng.NextFloat(1.2f, 3.2f);
                var along = _rng.NextFloat(-1f, 1f);
                Vector2 candidate;
                if (side == 0) candidate = new Vector2(-_halfX + inset, along * (_halfZ - inset));
                else if (side == 1) candidate = new Vector2(_halfX - inset, along * (_halfZ - inset));
                else if (side == 2) candidate = new Vector2(along * (_halfX - inset), _halfZ - inset);
                else candidate = new Vector2(along * (_halfX - inset), -_halfZ + inset);
                if (Clear(candidate, radius))
                {
                    point = candidate;
                    return true;
                }
            }

            point = default;
            return false;
        }

        private bool TryPlaceAt(Vector2 center, float radius, bool allowClusterCenter, out Vector2 point)
        {
            if (Clear(center, radius, allowClusterCenter))
            {
                point = center;
                return true;
            }

            for (var attempt = 0; attempt < 24; attempt++)
            {
                var angle = _rng.NextFloat(0f, Mathf.PI * 2f);
                var distance = _rng.NextFloat(0.4f, allowClusterCenter ? 1.6f : 2.4f);
                var candidate = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                if (Clear(candidate, radius, allowClusterCenter))
                {
                    point = candidate;
                    return true;
                }
            }

            point = default;
            return false;
        }

        private bool Clear(Vector2 point, float radius, bool allowClusterCenter = false)
        {
            if (Mathf.Abs(point.x) > _halfX - radius - 0.2f || Mathf.Abs(point.y) > _halfZ - radius - 0.2f)
            {
                return false;
            }

            if (!allowClusterCenter)
            {
                for (var i = 0; i < _placed.Count; i++)
                {
                    var minimum = radius + _placedRadius[i] + 0.15f;
                    if ((point - _placed[i]).sqrMagnitude < minimum * minimum) return false;
                }
            }
            else if (_placed.Count > 0)
            {
                // 簇心允许紧贴已放置的少量簇心装饰,但不允许压到随机散置的大件上。
                for (var i = 0; i < _placed.Count; i++)
                {
                    if (_placedRadius[i] < 0.4f * _unit) continue;
                    var minimum = radius + _placedRadius[i];
                    if ((point - _placed[i]).sqrMagnitude < minimum * minimum) return false;
                }
            }

            if (Blocked(point, radius)) return false;
            return OnGround(point);
        }

        private bool Blocked(Vector2 point, float radius)
        {
            if (_layout == null) return false;
            if (RoomGeometry.SupportHeight(_layout, point, 0f) > 0.02f) return true;
            foreach (var box in _layout.Walls)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < radius + 0.35f) return true;
            }

            foreach (var box in _layout.Cover)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < radius + 0.35f) return true;
            }

            foreach (var box in _layout.Platforms)
            {
                if (RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, point) < radius + 0.35f) return true;
            }

            foreach (var ramp in _layout.Ramps)
            {
                if (RoomGeometry.DistanceToFootprint(ramp.Center, ramp.Size, ramp.Yaw, point) < radius + 0.35f) return true;
            }

            foreach (var door in _layout.Doors)
            {
                if (Vector2.Distance(point, door.Position) < radius + 1.4f) return true;
            }

            var spawn = new Vector2(_layout.PlayerSpawn.Position.x, _layout.PlayerSpawn.Position.z);
            if (Vector2.Distance(point, spawn) < radius + 1.0f) return true;
            var reward = new Vector2(_layout.RewardSpot.x, _layout.RewardSpot.z);
            if (Vector2.Distance(point, reward) < radius + 0.8f) return true;
            return false;
        }

        /// <summary>只落在房间地面:从上方射线打到的第一个面必须就是地面(落在墙、掩体、平台、坡道或泥团上都跳过)。</summary>
        private bool OnGround(Vector2 point)
        {
            Physics.SyncTransforms();
            var world = _root.TransformPoint(new Vector3(point.x, 0f, point.y));
            var from = new Vector3(world.x, _root.position.y + 80f, world.z);
            if (!Physics.Raycast(from, Vector3.down, out var hit, 160f, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            return Mathf.Abs(hit.point.y - _root.position.y) <= 0.08f;
        }

        private void Record(Vector2 point, float radius)
        {
            _placed.Add(point);
            _placedRadius.Add(radius);
            _points.Add(_root.TransformPoint(new Vector3(point.x, 0f, point.y)));
        }

        private void PlacePot(Vector2 point, float radius, float height, float yaw)
        {
            var profile = new[]
            {
                new Vector2(0f, 0.42f), new Vector2(0.10f, 0.46f), new Vector2(0.30f, 0.74f),
                new Vector2(0.50f, 0.82f), new Vector2(0.70f, 0.68f), new Vector2(0.85f, 0.48f),
                new Vector2(0.94f, 0.44f), new Vector2(1f, 0.52f),
            };
            var matrix = Matrix4x4.TRS(new Vector3(point.x, 0.02f, point.y), Quaternion.Euler(0f, yaw, 0f), Vector3.one);
            AppendLathe(_batches[0], matrix, radius, height, profile, 10);
            Record(point, radius);
        }

        private void PlaceShard(Vector2 point, float radius, float thickness, float yaw)
        {
            var profile = new[] { new Vector2(0f, 1f), new Vector2(1f, 0.9f) };
            var matrix = Matrix4x4.TRS(new Vector3(point.x, 0.02f, point.y),
                Quaternion.Euler(0f, yaw, 0f), new Vector3(1f, 1f, 0.62f));
            AppendLathe(_batches[1], matrix, radius, Mathf.Max(0.08f, thickness), profile, 7);
            Record(point, radius);
        }

        private void PlaceBrickStack(Vector2 point, float halfWidth, float yaw)
        {
            var layers = _rng.NextInt(2, 4);
            var baseSize = new Vector3(halfWidth * 2f, _rng.NextFloat(0.24f, 0.34f) * _unit,
                halfWidth * _rng.NextFloat(0.56f, 0.78f));
            var y = 0.02f;
            for (var layer = 0; layer < layers; layer++)
            {
                var size = layer == 0 ? baseSize : baseSize * 0.84f;
                var jitter = layer == 0 ? 0f : _rng.NextFloat(-10f, 10f);
                var center = new Vector3(point.x, y + size.y * 0.5f, point.y);
                AppendBox(_batches[2], center, Quaternion.Euler(0f, yaw + jitter, 0f), size);
                y += size.y;
            }

            Record(point, baseSize.x * 0.5f);
        }

        private void PlaceCoil(Vector2 point, float radius, float length, float yaw)
        {
            var profile = new[]
            {
                new Vector2(0f, 0.72f), new Vector2(0.1f, 1f), new Vector2(0.9f, 1f), new Vector2(1f, 0.72f),
            };
            var matrix = Matrix4x4.TRS(new Vector3(point.x, radius + 0.02f, point.y),
                Quaternion.Euler(90f, yaw, 0f), Vector3.one);
            AppendLathe(_batches[1], matrix, radius, length, profile, 9);
            Record(point, radius);
        }

        /// <summary>旋成体:profile 是 (高度比例, 半径比例) 列表;底部不封口(贴地不可见),顶部封盖。</summary>
        private static void AppendLathe(Batch batch, Matrix4x4 transform, float radius, float height,
            Vector2[] profile, int sides)
        {
            var start = batch.Vertices.Count;
            for (var r = 0; r < profile.Length; r++)
            {
                var y = profile[r].x * height;
                var rad = profile[r].y * radius;
                for (var s = 0; s < sides; s++)
                {
                    var a = s / (float)sides * Mathf.PI * 2f;
                    var local = new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad);
                    batch.Vertices.Add(transform.MultiplyPoint3x4(local));
                    batch.Uvs.Add(new Vector2((Mathf.Cos(a) + 1f) * 0.5f * Mathf.Max(1f, rad * 2f), y * 0.3f));
                }
            }

            for (var r = 0; r < profile.Length - 1; r++)
            {
                for (var s = 0; s < sides; s++)
                {
                    var s1 = (s + 1) % sides;
                    var lowerA = start + r * sides + s;
                    var upperA = start + (r + 1) * sides + s;
                    var upperB = start + (r + 1) * sides + s1;
                    var lowerB = start + r * sides + s1;
                    batch.Triangles.Add(lowerA);
                    batch.Triangles.Add(upperA);
                    batch.Triangles.Add(upperB);
                    batch.Triangles.Add(lowerA);
                    batch.Triangles.Add(upperB);
                    batch.Triangles.Add(lowerB);
                }
            }

            var topCenter = batch.Vertices.Count;
            var topLocal = new Vector3(0f, height, 0f);
            batch.Vertices.Add(transform.MultiplyPoint3x4(topLocal));
            batch.Uvs.Add(new Vector2(0.5f, height * 0.3f));
            var topStart = start + (profile.Length - 1) * sides;
            for (var s = 0; s < sides; s++)
            {
                var s1 = (s + 1) % sides;
                batch.Triangles.Add(topCenter);
                batch.Triangles.Add(topStart + s1);
                batch.Triangles.Add(topStart + s);
            }
        }

        private static void AppendBox(Batch batch, Vector3 center, Quaternion rotation, Vector3 size)
        {
            var h = size * 0.5f;
            // 六个面各用独立顶点,法线才是硬的。
            AddFace(batch, center, rotation, new[]
            {
                new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z),
                new Vector3(h.x, h.y, h.z), new Vector3(h.x, -h.y, h.z),
            });
            AddFace(batch, center, rotation, new[]
            {
                new Vector3(-h.x, -h.y, h.z), new Vector3(-h.x, h.y, h.z),
                new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, -h.y, -h.z),
            });
            AddFace(batch, center, rotation, new[]
            {
                new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, h.y, h.z),
                new Vector3(h.x, h.y, h.z), new Vector3(h.x, h.y, -h.z),
            });
            AddFace(batch, center, rotation, new[]
            {
                new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z),
                new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z),
            });
            AddFace(batch, center, rotation, new[]
            {
                new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z),
                new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z),
            });
            AddFace(batch, center, rotation, new[]
            {
                new Vector3(h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, -h.z),
                new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z),
            });
        }

        private static void AddFace(Batch batch, Vector3 center, Quaternion rotation, Vector3[] corners)
        {
            var start = batch.Vertices.Count;
            for (var i = 0; i < 4; i++)
            {
                var local = corners[i];
                batch.Vertices.Add(center + rotation * local);
                batch.Uvs.Add(new Vector2((local.x + local.z) * 0.3f, local.y * 0.3f));
            }

            batch.Triangles.Add(start);
            batch.Triangles.Add(start + 1);
            batch.Triangles.Add(start + 2);
            batch.Triangles.Add(start);
            batch.Triangles.Add(start + 2);
            batch.Triangles.Add(start + 3);
        }

        private void Emit()
        {
            for (var i = 0; i < _batches.Count; i++)
            {
                var batch = _batches[i];
                if (batch.Vertices.Count == 0) continue;
                var mesh = new Mesh { name = "Clay Dressing " + batch.Material.name };
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(batch.Vertices);
                mesh.SetUVs(0, batch.Uvs);
                mesh.SetTriangles(batch.Triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                _owned.Add(mesh);
                var go = new GameObject("Clay Props " + batch.Material.name);
                go.transform.SetParent(_root, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = batch.Material;
            }
        }

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private static ulong StableSeed(string id)
        {
            unchecked
            {
                var hash = 1469598103934665603UL;
                foreach (var c in id ?? string.Empty)
                {
                    hash ^= c;
                    hash *= 1099511628211UL;
                }

                return hash;
            }
        }
    }
}
