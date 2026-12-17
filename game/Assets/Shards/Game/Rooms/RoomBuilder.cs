using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 把一份房间布局搭进场景(design.md D12):用基础几何体搭出地面、围墙、墙、掩体、平台与坡道,
    /// 在运行时烘焙导航网格,算出可活动范围,返回一个 <see cref="Room"/>。
    /// 房间的一切都在一个根物体下面;场景、预制体、材质资产一个都不用(design.md D2)。
    /// </summary>
    public static class RoomBuilder
    {
        /// <summary>导航区域"不可行走"的编号(工程自带的三个区域之一)。</summary>
        private const int NotWalkableArea = 1;

        public const string GroundName = "Ground";
        public const string PerimeterName = "Perimeter";
        public const string WallsName = "Walls";
        public const string CoverName = "Cover";
        public const string PlatformsName = "Platforms";
        public const string RampsName = "Ramps";
        public const string PropsName = "Props";
        public const string SceneryName = "Pastoral Scenery";

        /// <summary>四面围墙的名字;顺序是南(-Z)、北(+Z)、西(-X)、东(+X)。</summary>
        public static readonly IReadOnlyList<string> PerimeterWallNames = new[] { "South", "North", "West", "East" };

        public static Room Build(RoomLayout layout, RoomBuildContext context)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            var config = context.Config ?? throw new ArgumentException("缺少房间搭建的调节数值(RoomBuildContext.Config)。", nameof(context));
            var session = new Session(layout, context, config);
            try
            {
                return session.Run();
            }
            catch
            {
                session.Abort();
                throw;
            }
        }

        private sealed class Session
        {
            private readonly RoomLayout _layout;
            private readonly RoomBuildContext _context;
            private readonly RoomBuildConfig _config;
            private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
            private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>(StringComparer.Ordinal);
            private readonly FlatRoomStyle _flatStyle;
            private Transform _root;
            private Material _defaultMaterial;
            private Mesh _wedge;
            private NavMeshSurface _surface;
            private int _objectCount;

            public Session(RoomLayout layout, RoomBuildContext context, RoomBuildConfig config)
            {
                _layout = layout;
                _context = context;
                _config = config;
                _flatStyle = new FlatRoomStyle(config.FlatStyle, () => _defaultMaterial);
            }

            public Room Run()
            {
                var watch = Stopwatch.StartNew();
                _root = NewNode($"Room {_layout.Id}", _context.Parent);
                _root.position = _context.Origin;

                BuildGround();
                BuildPerimeter();
                BuildBoxes(WallsName, _layout.Walls, RoomStyleSlots.Wall, walkable: false);
                BuildBoxes(CoverName, _layout.Cover, RoomStyleSlots.Cover, walkable: false);
                BuildBoxes(PlatformsName, _layout.Platforms, RoomStyleSlots.Platform, walkable: true);
                BuildRamps();
                var propRoot = NewNode(PropsName, _root);
                var doors = BuildDoorSockets(_context.Origin);
                if (_layout.World == "world.pastoral")
                {
                    var scenery = new PastoralRoomScenery(_layout, ResolveMaterial(RoomStyleSlots.Wall), _ownedAssets);
                    var layer = NewNode(SceneryName, _root);
                    scenery.Build(layer, doors, _context.Origin);
                    if (_layout.ViewMode != Views.ViewModeId.TopDown2D)
                    {
                        scenery.BuildHorizon(NewNode("Horizon", layer));
                    }
                }
                else if (_layout.World == "world.clay")
                {
                    // 泥团场先长出来,再和其余几何体一起烘导航网格,可通行边界与视觉从一开始一致;
                    // 材质接管与形变动画由第二段的 ClayScenery 负责。
                    var clayLayer = NewNode(ClayMoundField.FieldName, _root);
                    ClayMoundField.Build(_layout, clayLayer, _ownedAssets, doors, _context.Origin);
                }

                // 刚创建的碰撞体要同步后才能被物理查询和烘焙看到。
                Physics.SyncTransforms();
                var geometryMilliseconds = watch.Elapsed.TotalMilliseconds;

                watch.Restart();
                BakeNavMesh();
                var navMeshMilliseconds = watch.Elapsed.TotalMilliseconds;

                var origin = _context.Origin;
                var arena = _layout.Arena;
                var parts = new RoomParts
                {
                    TemplateId = _layout.Id,
                    World = _layout.World,
                    ViewMode = _layout.ViewMode,
                    Function = _layout.Function,
                    ScaleFactor = _layout.ScaleFactor,
                    Config = _config,
                    Root = _root,
                    PropRoot = propRoot,
                    Surface = _surface,
                    Origin = origin,
                    Bounds = new Bounds(
                        origin + new Vector3(0f, arena.WallHeight * 0.5f, 0f),
                        new Vector3(arena.Size.x, arena.WallHeight, arena.Size.y)),
                    PlayerSpawn = origin + _layout.PlayerSpawn.Position,
                    PlayerSpawnYaw = _layout.PlayerSpawn.Yaw,
                    EnemySpawns = new List<RoomSpawnPoint>(),
                    Doors = doors,
                    WindFlags = new List<Vector3>(),
                    GrassPatches = new List<RoomGrassArea>(),
                    RewardSpot = origin + _layout.RewardSpot,
                    Stats = new RoomBuildStats(geometryMilliseconds, navMeshMilliseconds, _objectCount),
                    Style = ResolveMaterial,
                    OwnedAssets = _ownedAssets,
                    FlatStyle = _flatStyle,
                };

                foreach (var spawn in _layout.EnemySpawns)
                {
                    parts.EnemySpawns.Add(new RoomSpawnPoint(origin + spawn.Position, spawn.Tags.ToArray()));
                }

                foreach (var flag in _layout.Props.WindFlags)
                {
                    parts.WindFlags.Add(origin + flag);
                }

                foreach (var patch in _layout.Props.GrassPatches)
                {
                    parts.GrassPatches.Add(new RoomGrassArea(origin + patch.Position, patch.Radius));
                }

                return new Room(parts);
            }

            /// <summary>搭到一半失败:把已经创建的东西清掉,不留半个房间在场景里。</summary>
            public void Abort()
            {
                if (_surface != null && _surface.navMeshData != null)
                {
                    var data = _surface.navMeshData;
                    _surface.RemoveData();
                    _surface.navMeshData = null;
                    RoomObjects.Destroy(data);
                }

                if (_root != null)
                {
                    _root.gameObject.SetActive(false);
                    RoomObjects.Destroy(_root.gameObject);
                }

                foreach (var asset in _ownedAssets)
                {
                    RoomObjects.Destroy(asset);
                }

                _flatStyle.Dispose();
            }

            private void BuildGround()
            {
                // 地面是一块厚板,上表面在房间的地面高度,四边伸到围墙的外沿。
                var thickness = _config.GroundThickness;
                var skirt = _config.PerimeterWallThickness * 2f;
                var size = _layout.Arena.Size;
                CreateCube(GroundName, _root,
                    new Vector3(0f, -thickness * 0.5f, 0f), 0f,
                    new Vector3(size.x + skirt, thickness, size.y + skirt),
                    RoomStyleSlots.Ground);
            }

            private void BuildPerimeter()
            {
                var group = NewNode(PerimeterName, _root);
                MarkNotWalkable(group);

                var size = _layout.Arena.Size;
                var height = _layout.Arena.WallHeight;
                var thickness = _config.PerimeterWallThickness;
                var offsetX = size.x * 0.5f + thickness * 0.5f;
                var offsetZ = size.y * 0.5f + thickness * 0.5f;
                var lengthX = size.x + thickness * 2f;
                var y = height * 0.5f;

                CreateCube(PerimeterWallNames[0], group, new Vector3(0f, y, -offsetZ), 0f, new Vector3(lengthX, height, thickness), RoomStyleSlots.Wall);
                CreateCube(PerimeterWallNames[1], group, new Vector3(0f, y, offsetZ), 0f, new Vector3(lengthX, height, thickness), RoomStyleSlots.Wall);
                CreateCube(PerimeterWallNames[2], group, new Vector3(-offsetX, y, 0f), 0f, new Vector3(thickness, height, size.y), RoomStyleSlots.Wall);
                CreateCube(PerimeterWallNames[3], group, new Vector3(offsetX, y, 0f), 0f, new Vector3(thickness, height, size.y), RoomStyleSlots.Wall);
            }

            private void BuildBoxes(string groupName, List<RoomBox> boxes, string slot, bool walkable)
            {
                var group = NewNode(groupName, _root);
                if (!walkable)
                {
                    MarkNotWalkable(group);
                }

                for (var i = 0; i < boxes.Count; i++)
                {
                    var box = boxes[i];
                    CreateCube($"{groupName} {i}", group,
                        new Vector3(box.Center.x, box.Base + box.Height * 0.5f, box.Center.y), box.Yaw,
                        new Vector3(box.Size.x, box.Height, box.Size.y),
                        slot);
                }
            }

            private void BuildRamps()
            {
                var group = NewNode(RampsName, _root);
                for (var i = 0; i < _layout.Ramps.Count; i++)
                {
                    var ramp = _layout.Ramps[i];
                    var item = NewNode($"{RampsName} {i}", group);
                    item.localPosition = new Vector3(ramp.Center.x, ramp.Base, ramp.Center.y);
                    item.localRotation = Quaternion.Euler(0f, ramp.Yaw, 0f);
                    item.localScale = new Vector3(ramp.Size.x, ramp.Rise, ramp.Size.y);

                    var wedge = Wedge();
                    item.gameObject.AddComponent<MeshFilter>().sharedMesh = wedge;
                    item.gameObject.AddComponent<MeshRenderer>().sharedMaterial = ResolveMaterial(RoomStyleSlots.Platform);
                    var collider = item.gameObject.AddComponent<MeshCollider>();
                    collider.convex = true;
                    collider.sharedMesh = wedge;
                }
            }

            private void BakeNavMesh()
            {
                var navigation = _config.Navigation;
                _surface = _root.gameObject.AddComponent<NavMeshSurface>();
                _surface.agentTypeID = navigation.AgentTypeId;

                // 只收集这个房间根物体下面的碰撞体:场景里别的东西(玩家、敌人、另一个房间)不进这张网格。
                _surface.collectObjects = CollectObjects.Children;
                _surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                _surface.layerMask = ~0;
                _surface.minRegionArea = navigation.MinRegionArea;
                _surface.BuildNavMesh();

                if (_surface.navMeshData == null)
                {
                    throw new InvalidOperationException($"房间模板 {_layout.Id} 的导航网格没有烘焙出来。");
                }

                _surface.navMeshData.name = $"NavMesh {_layout.Id}";
            }

            private List<RoomDoorSocket> BuildDoorSockets(Vector3 origin)
            {
                var sockets = new List<RoomDoorSocket>();
                var tolerance = _config.Rules.PositionTolerance;

                // 入口在前,出口按模板里的顺序。
                for (var pass = 0; pass < 2; pass++)
                {
                    var role = pass == 0 ? RoomDoorRole.Entry : RoomDoorRole.Exit;
                    var index = 0;
                    foreach (var door in _layout.Doors)
                    {
                        if (door.Role != role)
                        {
                            continue;
                        }

                        if (!RoomDoorGeometry.TryInward(door.Position, _layout.Arena.Size, tolerance, out var inward2))
                        {
                            throw new InvalidOperationException($"房间模板 {_layout.Id} 的一个门位不在边界上;模板没有经过校验就拿来搭建了。");
                        }

                        var position = origin + new Vector3(door.Position.x, 0f, door.Position.y);
                        var inward = new Vector3(inward2.x, 0f, inward2.y);
                        sockets.Add(new RoomDoorSocket(role, index++, position, inward, position + inward * _config.DoorStandOff));
                    }
                }

                return sockets;
            }

            private Transform NewNode(string name, Transform parent)
            {
                var node = new GameObject(name).transform;
                node.SetParent(parent, false);
                _objectCount++;
                return node;
            }

            private void CreateCube(string name, Transform parent, Vector3 localPosition, float yaw, Vector3 size, string slot)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = name;
                var renderer = cube.GetComponent<MeshRenderer>();
                if (_defaultMaterial == null)
                {
                    _defaultMaterial = renderer.sharedMaterial;
                }

                var transform = cube.transform;
                transform.SetParent(parent, false);
                transform.localPosition = localPosition;
                transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                transform.localScale = size;
                renderer.sharedMaterial = ResolveMaterial(slot);
                _objectCount++;
            }

            /// <summary>这一组几何体挡路但顶面不可站立:烘焙时算作不可行走,导航网格不会长到墙头和掩体顶上。</summary>
            private static void MarkNotWalkable(Transform group)
            {
                var modifier = group.gameObject.AddComponent<NavMeshModifier>();
                modifier.overrideArea = true;
                modifier.area = NotWalkableArea;
                modifier.applyToChildren = true;
            }

            /// <summary>风格接缝:先问调用方给的风格档案,没有或缺这个槽时用平涂占位。</summary>
            private Material ResolveMaterial(string slot)
            {
                if (_materials.TryGetValue(slot, out var cached) && cached != null)
                {
                    return cached;
                }

                Material material = null;
                if (_context.Style != null)
                {
                    material = _context.Style(slot);
                    if (material == null)
                    {
                        UnityEngine.Debug.LogWarning($"[Shards] 房间 {_layout.Id}:风格档案没有材质槽 \"{slot}\",用平涂占位材质代替。");
                    }
                }

                if (material == null)
                {
                    material = _flatStyle.Resolve(slot);
                }

                _materials[slot] = material;
                return material;
            }

            /// <summary>
            /// 坡道用的单位楔形体:底面是 1 × 1,沿 +Z 从 0 升到 1。每个房间只建一份,各条坡道用缩放得到自己的尺寸。
            /// </summary>
            private Mesh Wedge()
            {
                if (_wedge != null)
                {
                    return _wedge;
                }

                var lowLeft = new Vector3(-0.5f, 0f, -0.5f);
                var lowRight = new Vector3(0.5f, 0f, -0.5f);
                var highLeft = new Vector3(-0.5f, 0f, 0.5f);
                var highRight = new Vector3(0.5f, 0f, 0.5f);
                var topLeft = new Vector3(-0.5f, 1f, 0.5f);
                var topRight = new Vector3(0.5f, 1f, 0.5f);

                // 每个面用自己的顶点,法线才是平的。
                var vertices = new[]
                {
                    lowLeft, topLeft, topRight, lowRight,        // 坡面
                    lowLeft, lowRight, highRight, highLeft,      // 底面
                    highRight, topRight, topLeft, highLeft,      // 高端的竖直面
                    lowLeft, highLeft, topLeft,                  // 左侧面
                    lowRight, topRight, highRight,               // 右侧面
                };
                var triangles = new[]
                {
                    0, 1, 2, 0, 2, 3,
                    4, 5, 6, 4, 6, 7,
                    8, 9, 10, 8, 10, 11,
                    12, 13, 14,
                    15, 16, 17,
                };

                _wedge = new Mesh { name = "Room Ramp Wedge" };
                _wedge.SetVertices(vertices);
                _wedge.SetTriangles(triangles, 0);
                _wedge.RecalculateNormals();
                _wedge.RecalculateBounds();
                _ownedAssets.Add(_wedge);
                return _wedge;
            }
        }
    }
}
