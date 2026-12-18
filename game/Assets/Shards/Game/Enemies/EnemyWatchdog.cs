using Shards.Game.Combat;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Enemies
{
    /// <summary>低频核对实际位置和完整路径。仅在尝试接近时监测位移,不把等令牌、硬直或预警当卡死。</summary>
    internal sealed class EnemyWatchdog
    {
        private static readonly Collider[] Colliders = new Collider[32];
        private readonly EnemyContext _context;
        private readonly EnemyActor _enemy;
        private float _elapsed;
        private float _failed;
        private Vector3 _last;
        private int _resets;
        private bool _isolated;

        internal EnemyWatchdog(EnemyContext context, EnemyActor enemy)
        {
            _context = context;
            _enemy = enemy;
            _last = enemy.Position;
            _elapsed = context.Config.WatchdogInterval;
        }

        internal bool Tick(float dt)
        {
            var room = _context.Director.Room;
            if (room == null || room.IsDisposed || _context.Player == null || _enemy.IsTransitioning) return false;
            var position = _enemy.Position;
            var outside = room.IsOutOfBounds(position);
            if (room.ViewMode == ViewModeId.TopDown2D && position.y != room.FloorHeight)
            {
                position.y = room.FloorHeight;
                _enemy.transform.position = position;
            }
            _elapsed += dt;
            if (!outside && _elapsed < _context.Config.WatchdogInterval) return _isolated;
            var player = _context.Player.Position;
            if (!room.TryProjectToNavMesh(player, out var anchor)) anchor = room.PlayerSpawn;
            var approaching = _enemy.State == EnemyState.Approach;
            var stuck = approaching && ((_last - position).sqrMagnitude < 0.01f || _enemy.Navigator.PathFailed);
            _last = position;
            // 在非法位置等待重放时不允许直线降级移动穿墙,也不允许从墙内攻击。
            // 导航与碰撞检查用脚下支撑面的位置：悬浮敌人（如敦煌飘带灵）的视觉高度高于网格，不能因此被误判为孤立。
            var grounded = GroundPoint(room, position);
            _isolated = !_enemy.Def.Movement.Flying && (Blocked(grounded) || !room.IsReachable(anchor, grounded));
            var invalid = outside || stuck || _isolated;
            _failed = invalid ? _failed + _elapsed : 0f;
            _elapsed = 0f;
            if (!invalid && approaching) _resets = 0;
            if (!outside && _failed < _context.Config.StuckTimeout) return _isolated;

            _failed = 0f;
            if (++_resets <= 3)
            {
                var nearest = room.NearestValidPosition(grounded);
                if ((nearest - grounded).sqrMagnitude > 0.25f && TryPlace(anchor, nearest)) return true;
                foreach (var spot in room.EnemySpawns)
                    if ((spot.Position - grounded).sqrMagnitude > 1f && TryPlace(anchor, spot.Position)) return true;
            }

            _enemy.RemoveWithoutKill();
            return true;
        }

        /// <summary>从敌人当前位置向下找到脚下支撑面；找不到时退回房间地面高度，供导航网格检查使用。</summary>
        private static Vector3 GroundPoint(Room room, Vector3 position)
        {
            var origin = position + Vector3.up * 0.25f;
            if (Physics.Raycast(origin, Vector3.down, out var hit, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && room.Owns(hit.collider))
            {
                return hit.point;
            }

            return new Vector3(position.x, room.FloorHeight, position.z);
        }

        private bool TryPlace(Vector3 anchor, Vector3 point)
        {
            if (!_context.Director.Room.IsReachable(anchor, point) || Blocked(point)) return false;
            if ((_context.Player.Position - point).sqrMagnitude < 2.25f) return false;
            foreach (var other in _context.Director.Enemies)
                if (other != null && !other.IsDead && other != _enemy && (other.Position - point).sqrMagnitude < 1.44f)
                    return false;
            _isolated = false;
            _enemy.Navigator.Teleport(point);
            _last = _enemy.Position;
            return true;
        }

        internal static bool Blocked(Vector3 point)
        {
            // 包含运行时加进来的、未烘进导航网格的封闭几何体;忽略自身和其他活动单位。
            var count = Physics.OverlapSphereNonAlloc(point + Vector3.up * 0.75f, 0.32f, Colliders,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var blocked = false;
            for (var i = 0; i < count; i++)
            {
                if (CombatActor.FromCollider(Colliders[i]) == null) blocked = true;
                Colliders[i] = null;
            }
            return blocked;
        }
    }
}
