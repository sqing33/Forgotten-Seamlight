using System.Collections.Generic;
using Shards.Core.Difficulty;
using Shards.Game.Boot;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>先给整波预留站位,再显示预告。仅使用房间给出的锚点,不消耗随机流。</summary>
    internal sealed class EncounterWavesPlacement
    {
        internal readonly struct Slot
        {
            public Slot(EncounterEnemy enemy, Vector3 position, float radius)
            {
                Enemy = enemy;
                Position = position;
                Radius = radius;
            }

            public EncounterEnemy Enemy { get; }
            public Vector3 Position { get; }
            public float Radius { get; }
        }

        // 只在同一锚点附近展开群体,优先十字形,边缘遇阻时再尝试四角。
        private static readonly Vector3[] Offsets =
        {
            Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back,
            Vector3.right + Vector3.forward, Vector3.left + Vector3.forward,
            Vector3.right + Vector3.back, Vector3.left + Vector3.back,
        };

        private readonly GameBootstrap _boot;
        private readonly Room _room;
        private readonly RoomRuleConfig _rules;
        private readonly List<Slot> _slots = new List<Slot>();

        public EncounterWavesPlacement(GameBootstrap boot, Room room)
        {
            _boot = boot;
            _room = room;
            _rules = boot.Tuning.Rooms.Rules;
        }

        public IReadOnlyList<Slot> Slots => _slots;

        public bool Reserve(EncounterWave wave, int waveIndex)
        {
            _slots.Clear();
            var enemies = wave.Enemies;
            var anchors = _room.EnemySpawns;
            var order = AnchorOrder();
            var next = waveIndex;
            while (_slots.Count < enemies.Count)
            {
                // EncounterBuilder 按项连续写入同群个体;负编号各自独立。
                var first = _slots.Count;
                var member = enemies[first];
                var end = first + 1;
                while (member.PackId >= 0 && end < enemies.Count && enemies[end].PackId == member.PackId) end++;

                var boss = _room.Function == RoomFunction.Boss;
                var radius = boss ? _rules.BossClearanceRadius : _rules.ClearanceRadius * member.Resolve(_boot.Combat.Content).SizeScale;
                for (var a = 0; a < order.Count; a++)
                {
                    var positionInOrder = (next % order.Count + a) % order.Count;
                    var anchor = anchors[order[positionInOrder]];
                    if (boss != anchor.HasTag(RoomSpawnTags.Boss)) continue;

                    var count = member.PackId < 0 ? 1 : Offsets.Length;
                    for (var j = 0; j < count && _slots.Count < end; j++)
                    {
                        var position = anchor.Position + Offsets[j] * (2f * radius + 0.1f);
                        var slot = new Slot(enemies[_slots.Count], position, radius);
                        if (!OverlapsReservation(slot) && Free(slot)) _slots.Add(slot);
                    }

                    if (_slots.Count == end)
                    {
                        next = positionInOrder + 1;
                        break;
                    }

                    // 这一个锚点容不下整群,撤回该群的临时预留,不可把余下的群员拆到另一边。
                    _slots.RemoveRange(first, _slots.Count - first);
                }

                if (_slots.Count != end) return false;
            }

            return true;
        }

        /// <summary>
        /// 出现点的轮转顺序：普通房间优先用离玩家不超过上限(默认 40 米)的锚点，房间太大时只把波次落在玩家半场，
        /// 显著缩短跨场追击；没有这样的锚点或 Boss 房间时退回全部锚点。
        /// </summary>
        private List<int> AnchorOrder()
        {
            var all = new List<int>();
            var anchors = _room.EnemySpawns;
            var player = _boot.Combat.Player.Position;
            var near = new List<int>();
            for (var i = 0; i < anchors.Count; i++)
            {
                all.Add(i);
                if (_room.Function == RoomFunction.Boss || anchors[i].HasTag(RoomSpawnTags.Boss))
                {
                    continue;
                }

                var offset = anchors[i].Position - player;
                offset.y = 0f;
                if (offset.sqrMagnitude <= _rules.EnemySpawnMaxDistanceFromPlayer * _rules.EnemySpawnMaxDistanceFromPlayer)
                {
                    near.Add(i);
                }
            }

            // 近处锚点优先；近处都被占用时仍可退到全部锚点，避免大房间里因锚点筛选反而卡住波次。
            if (near.Count == 0 || near.Count == all.Count)
            {
                return all;
            }

            foreach (var index in all)
            {
                if (!near.Contains(index))
                {
                    near.Add(index);
                }
            }

            return near;
        }

        public bool StillFree()
        {
            foreach (var slot in _slots)
            {
                if (!Free(slot)) return false;
            }

            return true;
        }

        private bool OverlapsReservation(Slot slot)
        {
            foreach (var other in _slots)
            {
                if (TooClose(slot.Position, other.Position, slot.Radius + other.Radius)) return true;
            }

            return false;
        }

        private bool Free(Slot slot)
        {
            var p = slot.Position;
            if (!_room.Bounds.Contains(p) || TooClose(p, _boot.Combat.Player.Position, _rules.EnemySpawnMinDistanceFromPlayer)) return false;
            foreach (var actor in _boot.Enemies.Enemies)
            {
                if (actor && !actor.IsDead && TooClose(p, actor.Position, slot.Radius + _rules.ClearanceRadius * actor.transform.lossyScale.x))
                {
                    return false;
                }
            }

            // 偏移点必须有同一高度的真实支撑面,不能跨出平台后只靠 NavMesh 容差悬空。
            const float skin = 0.05f;
            if (!Physics.Raycast(p + Vector3.up * skin, Vector3.down, out var ground, 2f * skin,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || !_room.Owns(ground.collider)) return false;
            var bottom = p + Vector3.up * (slot.Radius + skin);
            var top = p + Vector3.up * Mathf.Max(_rules.ClearanceHeight - slot.Radius, slot.Radius + skin);
            return !Physics.CheckCapsule(bottom, top, slot.Radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && _room.IsReachable(_room.PlayerSpawn, p) && _room.IsReachable(p, _room.PlayerSpawn);
        }

        private static bool TooClose(Vector3 a, Vector3 b, float distance)
        {
            var offset = a - b;
            offset.y = 0f;
            return offset.sqrMagnitude < distance * distance;
        }
    }
}
