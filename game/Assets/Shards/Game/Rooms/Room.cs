using System;
using System.Collections.Generic;
using Shards.Game.Views;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Shards.Game.Rooms
{
    /// <summary>一个敌人出现点(世界坐标)。</summary>
    public sealed class RoomSpawnPoint
    {
        public RoomSpawnPoint(Vector3 position, IReadOnlyList<string> tags)
        {
            Position = position;
            Tags = tags;
        }

        /// <summary>脚底位置。</summary>
        public Vector3 Position { get; }

        /// <summary>见 <see cref="RoomSpawnTags"/>。</summary>
        public IReadOnlyList<string> Tags { get; }

        public bool HasTag(string tag)
        {
            for (var i = 0; i < Tags.Count; i++)
            {
                if (string.Equals(Tags[i], tag, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>一个门位(世界坐标):裂隙门出现在边界上的这个位置。</summary>
    public sealed class RoomDoorSocket
    {
        public RoomDoorSocket(RoomDoorRole role, int index, Vector3 position, Vector3 inward, Vector3 standPosition)
        {
            Role = role;
            Index = index;
            Position = position;
            Inward = inward;
            StandPosition = standPosition;
        }

        public RoomDoorRole Role { get; }

        /// <summary>同一角色里的序号(出口 0、1、2,顺序与模板里写的相同)。</summary>
        public int Index { get; }

        /// <summary>门在边界上的位置,高度是地面。</summary>
        public Vector3 Position { get; }

        /// <summary>从门指向房间内部的水平单位方向;门朝这个方向开。</summary>
        public Vector3 Inward { get; }

        /// <summary>门前的站立点:从入口进房的角色出现在这里;它保证在导航网格上并且与玩家出生点连通。</summary>
        public Vector3 StandPosition { get; }
    }

    /// <summary>一片草丛的位置与半径(世界坐标)。</summary>
    public readonly struct RoomGrassArea
    {
        public RoomGrassArea(Vector3 position, float radius)
        {
            Position = position;
            Radius = radius;
        }

        public Vector3 Position { get; }

        public float Radius { get; }
    }

    /// <summary>搭一个房间花了多久。换房间的时限是 3 秒(platform-support 规格"性能目标")。</summary>
    public readonly struct RoomBuildStats
    {
        public RoomBuildStats(double geometryMilliseconds, double navMeshMilliseconds, int objectCount)
        {
            GeometryMilliseconds = geometryMilliseconds;
            NavMeshMilliseconds = navMeshMilliseconds;
            ObjectCount = objectCount;
        }

        /// <summary>创建几何体并同步物理。</summary>
        public double GeometryMilliseconds { get; }

        /// <summary>收集几何体并烘焙导航网格。</summary>
        public double NavMeshMilliseconds { get; }

        public double TotalMilliseconds => GeometryMilliseconds + NavMeshMilliseconds;

        /// <summary>房间根物体下的物体数量(含根)。</summary>
        public int ObjectCount { get; }
    }

    /// <summary><see cref="RoomBuilder"/> 交给 <see cref="Room"/> 的全部内容。</summary>
    internal sealed class RoomParts
    {
        public string TemplateId;
        public string World;
        public ViewModeId ViewMode;
        public RoomFunction Function;
        public float ScaleFactor;
        public RoomBuildConfig Config;
        public Transform Root;
        public Transform PropRoot;
        public NavMeshSurface Surface;
        public Vector3 Origin;
        public Bounds Bounds;
        public Vector3 PlayerSpawn;
        public float PlayerSpawnYaw;
        public List<RoomSpawnPoint> EnemySpawns;
        public List<RoomDoorSocket> Doors;
        public List<Vector3> WindFlags;
        public List<RoomGrassArea> GrassPatches;
        public Vector3 RewardSpot;
        public RoomBuildStats Stats;
        public Func<string, Material> Style;
        public List<UnityEngine.Object> OwnedAssets;
        public FlatRoomStyle FlatStyle;
    }

    /// <summary>
    /// 搭在场景里的一个房间(design.md D12):几何体、导航网格、可活动范围,以及后面的系统要用的全部位置。
    /// 用完必须 <see cref="Dispose"/>:它会移除根物体、导航网格数据和自己创建的材质与网格。
    /// </summary>
    public sealed class Room : IDisposable
    {
        private readonly RoomBuildConfig _config;
        private readonly NavMeshSurface _surface;
        private readonly Func<string, Material> _style;
        private readonly List<UnityEngine.Object> _ownedAssets;
        private readonly FlatRoomStyle _flatStyle;
        private readonly List<RoomDoorSocket> _doors;
        private readonly List<RoomDoorSocket> _exits = new List<RoomDoorSocket>();
        private readonly NavMeshQueryFilter _filter;
        private readonly NavMeshPath _path = new NavMeshPath();
        private readonly RaycastHit[] _groundHits = new RaycastHit[16];

        internal Room(RoomParts parts)
        {
            TemplateId = parts.TemplateId;
            World = parts.World;
            ViewMode = parts.ViewMode;
            Function = parts.Function;
            ScaleFactor = parts.ScaleFactor > 0f ? parts.ScaleFactor : 1f;
            _config = parts.Config;
            Root = parts.Root;
            PropRoot = parts.PropRoot;
            _surface = parts.Surface;
            Origin = parts.Origin;
            Bounds = parts.Bounds;
            PlayerSpawn = parts.PlayerSpawn;
            PlayerSpawnYaw = parts.PlayerSpawnYaw;
            EnemySpawns = parts.EnemySpawns;
            _doors = parts.Doors;
            WindFlags = parts.WindFlags;
            GrassPatches = parts.GrassPatches;
            RewardSpot = parts.RewardSpot;
            Stats = parts.Stats;
            _style = parts.Style;
            _ownedAssets = parts.OwnedAssets;
            _flatStyle = parts.FlatStyle;
            _filter = new NavMeshQueryFilter { agentTypeID = _config.Navigation.AgentTypeId, areaMask = NavMesh.AllAreas };

            foreach (var door in _doors)
            {
                if (door.Role == RoomDoorRole.Entry)
                {
                    Entry = door;
                }
                else
                {
                    _exits.Add(door);
                }
            }
        }

        /// <summary>这个房间是按哪个模板搭的。</summary>
        public string TemplateId { get; }

        /// <summary>所属碎片世界的 id;与 <see cref="ViewMode"/> 一起就是房间类别。</summary>
        public string World { get; }

        public ViewModeId ViewMode { get; }

        public RoomFunction Function { get; }

        /// <summary>这个房间应用的长宽比例；未放大的模板是 1。</summary>
        public float ScaleFactor { get; }

        /// <summary>房间的根物体:房间的一切都在它下面。</summary>
        public Transform Root { get; }

        /// <summary>世界规则摆的道具(旗帜、草丛)挂在这个节点下,随房间一起销毁。</summary>
        public Transform PropRoot { get; }

        /// <summary>布局坐标的原点在世界里的位置。</summary>
        public Vector3 Origin { get; }

        /// <summary>地面上表面的高度(世界坐标):交给视角档位,2D 俯视把一切锁在这个高度上。</summary>
        public float FloorHeight => Origin.y;

        /// <summary>可活动范围:围墙内侧围出的盒子,从地面到墙顶。</summary>
        public Bounds Bounds { get; }

        /// <summary>掉落回收平面的高度:低于它就是掉出了场景。</summary>
        public float FallPlaneHeight => FloorHeight - _config.FallPlaneDepth;

        /// <summary>玩家出生点(脚底位置)。</summary>
        public Vector3 PlayerSpawn { get; }

        /// <summary>玩家出生时面朝的水平角(度)。</summary>
        public float PlayerSpawnYaw { get; }

        public IReadOnlyList<RoomSpawnPoint> EnemySpawns { get; }

        /// <summary>全部门位:入口在前,出口按模板里的顺序。</summary>
        public IReadOnlyList<RoomDoorSocket> Doors => _doors;

        public RoomDoorSocket Entry { get; }

        public IReadOnlyList<RoomDoorSocket> Exits => _exits;

        /// <summary>旗帜的位置(杆底)。</summary>
        public IReadOnlyList<Vector3> WindFlags { get; }

        public IReadOnlyList<RoomGrassArea> GrassPatches { get; }

        /// <summary>奖励点:清房后奖励出现在这里;休整房间里是恢复点的位置。</summary>
        public Vector3 RewardSpot { get; }

        public RoomBuildStats Stats { get; }

        public bool IsDisposed { get; private set; }

        /// <summary>这个房间用的风格接缝:材质槽 → 材质。摆道具的一方用 <see cref="RoomStyleSlots.Prop"/> 取道具的材质。</summary>
        public Material ResolveStyle(string slot) => _style(slot);

        /// <summary>进入这个房间的视角档位时要交给 <c>ViewModeController.Enter</c> 的房间信息。</summary>
        public ViewModeContext CreateViewContext(IViewSubject subject)
        {
            return new ViewModeContext { Subject = subject, RoomBounds = Bounds, FloorHeight = FloorHeight, RoomScale = ScaleFactor };
        }

        /// <summary>一个碰撞体是不是这个房间的几何体。</summary>
        public bool Owns(Collider collider)
        {
            return collider != null && Root != null && collider.transform.IsChildOf(Root);
        }

        /// <summary>
        /// 这个位置是否已经离开了房间:掉到回收平面以下,或者水平方向出了可活动范围(room-system 规格"房间边界")。
        /// </summary>
        public bool IsOutOfBounds(Vector3 position)
        {
            if (position.y < FallPlaneHeight)
            {
                return true;
            }

            var margin = _config.OutOfBoundsMargin;
            return position.x < Bounds.min.x - margin || position.x > Bounds.max.x + margin
                || position.z < Bounds.min.z - margin || position.z > Bounds.max.z + margin;
        }

        /// <summary>
        /// 离 <paramref name="point"/> 最近的合法位置(脚底):在导航网格上、与玩家出生点连通、落在真实表面上。
        /// 用来把掉出场景或卡进几何体的角色送回去。任何输入都会得到一个位置;实在找不到时是玩家出生点。
        /// </summary>
        public Vector3 NearestValidPosition(Vector3 point)
        {
            ThrowIfDisposed();

            // 先拉回可活动范围:掉到地面以下的从地面高度找起。
            var clamped = new Vector3(
                Mathf.Clamp(point.x, Bounds.min.x, Bounds.max.x),
                Mathf.Clamp(point.y, FloorHeight, Bounds.max.y),
                Mathf.Clamp(point.z, Bounds.min.z, Bounds.max.z));

            var radii = _config.Navigation.NearestSearchRadii;
            for (var i = 0; i < radii.Length; i++)
            {
                if (!NavMesh.SamplePosition(clamped, out var hit, radii[i], _filter))
                {
                    continue;
                }

                var candidate = hit.position;
                if (!TryProjectToNavMesh(PlayerSpawn, out var anchor))
                {
                    return SnapToSurface(candidate);
                }

                // 导航网格上可能有与主区域不连通的小块(跳得上去但走不上去的平台)。
                // 路径不完整时,它的终点就是主区域里离目标最近的点。
                if (NavMesh.CalculatePath(anchor, candidate, _filter, _path))
                {
                    if (_path.status == NavMeshPathStatus.PathComplete)
                    {
                        return SnapToSurface(candidate);
                    }

                    var corners = _path.corners;
                    if (corners.Length > 0)
                    {
                        return SnapToSurface(corners[corners.Length - 1]);
                    }
                }

                return SnapToSurface(anchor);
            }

            return PlayerSpawn;
        }

        /// <summary>
        /// 把一个位置投到导航网格上;它离网格太远(超过"在网格上"的容差)时返回假。
        /// </summary>
        public bool TryProjectToNavMesh(Vector3 point, out Vector3 onMesh)
        {
            ThrowIfDisposed();
            var navigation = _config.Navigation;
            var radius = Mathf.Max(navigation.OnMeshHorizontalTolerance, navigation.OnMeshVerticalTolerance);
            if (NavMesh.SamplePosition(point, out var hit, radius, _filter))
            {
                var offset = hit.position - point;
                var horizontal = new Vector2(offset.x, offset.z).magnitude;
                if (horizontal <= navigation.OnMeshHorizontalTolerance && Mathf.Abs(offset.y) <= navigation.OnMeshVerticalTolerance)
                {
                    onMesh = hit.position;
                    return true;
                }
            }

            onMesh = point;
            return false;
        }

        /// <summary>两个位置是否都在导航网格上,并且有完整的路径相连。</summary>
        public bool IsReachable(Vector3 from, Vector3 to)
        {
            ThrowIfDisposed();
            return TryProjectToNavMesh(from, out var start)
                && TryProjectToNavMesh(to, out var end)
                && NavMesh.CalculatePath(start, end, _filter, _path)
                && _path.status == NavMeshPathStatus.PathComplete;
        }

        /// <summary>移除根物体、导航网格数据,以及房间自己创建的材质与网格。可以重复调用。</summary>
        public void Dispose()
        {
            if (IsDisposed)
            {
                return;
            }

            IsDisposed = true;

            // NavMeshSurface 被销毁时只会把数据从导航系统里摘掉,不会销毁数据本身;这里两件事都做。
            if (_surface != null)
            {
                var data = _surface.navMeshData;
                _surface.RemoveData();
                _surface.navMeshData = null;
                RoomObjects.Destroy(data);
            }

            if (Root != null)
            {
                // 播放中的销毁要到帧末才生效;先停用,碰撞体立刻退出物理查询,下一个房间可以在同一帧里搭。
                Root.gameObject.SetActive(false);
                RoomObjects.Destroy(Root.gameObject);
            }

            foreach (var asset in _ownedAssets)
            {
                RoomObjects.Destroy(asset);
            }

            _ownedAssets.Clear();
            _flatStyle?.Dispose();
        }

        /// <summary>导航网格的高度有体素误差:向下探一次,把位置落到房间的真实表面上。</summary>
        private Vector3 SnapToSurface(Vector3 onMesh)
        {
            var navigation = _config.Navigation;
            var origin = onMesh + Vector3.up * navigation.GroundProbeLift;
            var count = Physics.RaycastNonAlloc(
                origin, Vector3.down, _groundHits, navigation.GroundProbeLift + navigation.GroundProbeDepth,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            var best = float.MaxValue;
            var result = onMesh;
            for (var i = 0; i < count; i++)
            {
                if (_groundHits[i].distance < best && Owns(_groundHits[i].collider))
                {
                    best = _groundHits[i].distance;
                    result = _groundHits[i].point;
                }
            }

            return result;
        }

        private void ThrowIfDisposed()
        {
            if (IsDisposed)
            {
                throw new ObjectDisposedException($"Room {TemplateId}");
            }
        }
    }
}
