using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Game.Boot;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 黏土世界的专属规则"形变"(shard-worlds 规格):连续命中同一目标累积形变层数,
    /// 每层使该目标受到的伤害提高 <see cref="GainPerStack"/>,最多 <see cref="Limit"/> 层——
    /// 第五击因此比首击重;停手 <see cref="FirstDecay"/> 秒后每 <see cref="DecayStep"/> 秒回弹一层,
    /// 层数清零外形恢复。玩家受击同样累积形变,规则对双方对等。
    /// 层数变化广播给 <see cref="ClayScenery"/>:最近的泥团被拍形变,视觉与可通行边界一致。
    /// 房间创建后挂接,离房时由持有者释放;释放后全部层数与场景形变归零。
    /// </summary>
    public sealed class ClayWorld : IDisposable
    {
        /// <summary>形变层数上限。</summary>
        public const int Limit = 5;

        /// <summary>每层形变提高的承伤比例。</summary>
        public const float GainPerStack = 0.10f;

        /// <summary>停手多久后开始回弹(秒)。</summary>
        public const float FirstDecay = 2.5f;

        /// <summary>开始回弹后,每退一层间隔(秒)。</summary>
        public const float DecayStep = 0.6f;

        private readonly CombatUnit _player;
        private readonly CombatEventBus _bus;
        private readonly GameBootstrap _boot;
        private readonly ClayScenery _scenery;
        private readonly Dictionary<CombatUnit, Deform> _targets = new Dictionary<CombatUnit, Deform>();
        private readonly List<CombatUnit> _decayBuffer = new List<CombatUnit>();
        private int _playerStacks;
        private double _playerRemaining;
        private bool _disposed;

        private struct Deform
        {
            public int Stacks;
            public double Remaining;
        }

        /// <summary>任一单位(玩家或敌人)的形变层数变化;黏土场景据此拍泥团。</summary>
        public event Action<CombatUnit, int> DeformationChanged;

        public ClayWorld(GameBootstrap boot, Room room, RoomLayout layout = null, ulong seed = 0UL)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));
            _player = boot.Combat.Player.Unit;
            _bus = boot.Combat.Bus;
            _boot = boot;
            _scenery = new ClayScenery(room, this, layout, seed);
            _bus.Subscribe<DamageStageEvent>(ApplyDeform, this);
            _bus.Subscribe<AfterHitEvent>(OnHit, this);
            _boot.Enemies.Spawned += OnEnemySpawned;
        }

        /// <summary>玩家当前的形变层数。</summary>
        public int PlayerStacks => _playerStacks;

        /// <summary>本房间按面积/周长生成的泥陶布景件数(不含泥团场)。</summary>
        public int DecorationCount => _scenery != null ? _scenery.DecorationCount : 0;

        /// <summary>每件泥陶布景的世界落点(定向用例核对玩家周围与中场簇旁有没有布景)。</summary>
        public IReadOnlyList<Vector3> Decorations => _scenery != null ? _scenery.Decorations : Array.Empty<Vector3>();

        /// <summary>泥陶布景合并后的渲染批次数。</summary>
        public int BatchCount => _scenery != null ? _scenery.BatchCount : 0;

        /// <summary>本房间复用的核心层中场掩体簇数量。</summary>
        public int MidfieldClustersUsed => _scenery != null ? _scenery.MidfieldClustersUsed : 0;

        /// <summary>摆在中场掩体簇旁的装饰件数。</summary>
        public int MidfieldPropCount => _scenery != null ? _scenery.MidfieldPropCount : 0;

        /// <summary>泥团场里实际长出的泥团数量。</summary>
        public int MoundCount => _scenery != null ? _scenery.MoundCount : 0;

        /// <summary>黏土镜头的清屏方式:透视画天空盒,背景色兜底。</summary>
        public static void ConfigureCamera(Camera camera) => ClayScenery.ConfigureCamera(camera);

        /// <summary>黏土镜头镜头外兜底色。</summary>
        public static Color Background => ClayScenery.Background;

        /// <summary>给定单位当前的形变层数;玩家传玩家单位,敌人传其战斗单位。</summary>
        public int StacksOf(CombatUnit unit)
        {
            if (unit == null) return 0;
            if (unit == _player) return _playerStacks;
            return _targets.TryGetValue(unit, out var deform) ? deform.Stacks : 0;
        }

        public void Tick(float scaledDelta)
        {
            if (_disposed || !(scaledDelta > 0f)) return;
            _scenery.Animate(scaledDelta);
            DecayPlayer(scaledDelta);
            DecayTargets(scaledDelta);
        }

        private void ApplyDeform(DamageStageEvent evt)
        {
            if (evt.Stage != DamageStage.World) return;
            var stacks = StacksOf(evt.Context.Hit.Target);
            if (stacks > 0)
            {
                // 只在世界阶段乘一次:承伤方自己的形变层数放大这次伤害,敌我同规则。
                evt.Context.Amount *= 1f + GainPerStack * stacks;
            }
        }

        private void OnHit(AfterHitEvent evt)
        {
            var hit = evt.Hit;
            if (evt.Result.HealthLost <= 0f || hit.Kind == AttackKind.Status || hit.Kind == AttackKind.Environment) return;

            if (hit.Target == _player)
            {
                // 玩家受击同样累积形变:挨打越多,接下来挨得越疼,停手回弹。
                if (hit.Attacker.Faction == Faction.Enemy)
                {
                    _playerRemaining = FirstDecay;
                    SetPlayerStacks(Mathf.Min(Limit, _playerStacks + 1));
                }
                return;
            }

            if (hit.Attacker == _player && hit.Target.Faction == Faction.Enemy)
            {
                if (!_targets.TryGetValue(hit.Target, out var deform)) deform = new Deform();
                deform.Remaining = FirstDecay;
                SetTargetStacks(hit.Target, Mathf.Min(Limit, deform.Stacks + 1), deform);
            }
        }

        private void DecayPlayer(float dt)
        {
            if (_playerStacks <= 0) return;
            _playerRemaining -= dt;
            while (_playerStacks > 0 && _playerRemaining <= 1e-6)
            {
                _playerStacks--;
                _playerRemaining += DecayStep;
                DeformationChanged?.Invoke(_player, _playerStacks);
            }
        }

        private void DecayTargets(float dt)
        {
            if (_targets.Count == 0) return;
            _decayBuffer.Clear();
            foreach (var pair in _targets) _decayBuffer.Add(pair.Key);
            foreach (var unit in _decayBuffer)
            {
                if (!_targets.TryGetValue(unit, out var deform)) continue;
                if (unit.IsDead)
                {
                    _targets.Remove(unit);
                    DeformationChanged?.Invoke(unit, 0);
                    continue;
                }
                deform.Remaining -= dt;
                var next = deform.Stacks;
                // 分段传入的浮点可能在阈值处残留不足一微秒,与墨势同样的容差。
                while (next > 0 && deform.Remaining <= 1e-6)
                {
                    next--;
                    deform.Remaining += DecayStep;
                }
                var changed = next != deform.Stacks;
                deform.Stacks = next;
                // deform 是结构体副本:计时与层数都要写回字典,否则回弹永远不会发生。
                if (next == 0) _targets.Remove(unit);
                else _targets[unit] = deform;
                if (changed) DeformationChanged?.Invoke(unit, next);
            }
        }

        private void SetPlayerStacks(int next)
        {
            if (_playerStacks == next) return;
            _playerStacks = next;
            DeformationChanged?.Invoke(_player, next);
        }

        private void SetTargetStacks(CombatUnit unit, int next, Deform deform)
        {
            deform.Stacks = next;
            _targets[unit] = deform;
            DeformationChanged?.Invoke(unit, next);
        }

        /// <summary>截图/演示摆位:压一块泥团做形变对照,见 <see cref="ClayScenery.StageSquash"/>。</summary>
        internal bool StageMoundSquash(Vector3 worldPosition, int level) => _scenery != null && _scenery.StageSquash(worldPosition, level);

        /// <summary>离指定点最近的泥团位置;没有泥团场时返回 false。</summary>
        internal bool TryNearestMound(Vector3 worldPosition, out Vector3 position)
        {
            position = default;
            return _scenery != null && _scenery.TryNearestMound(worldPosition, out position);
        }

        /// <summary>新入场的敌人染成同一窑的泥色:泥团敌人不穿别界的占位皮。</summary>
        private void OnEnemySpawned(Shards.Game.Enemies.EnemyActor enemy)
        {
            _scenery?.StyleEnemy(enemy);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _boot.Enemies.Spawned -= OnEnemySpawned;
            _bus.UnsubscribeSource(this);
            _targets.Clear();
            _playerStacks = 0;
            _scenery.Dispose();
        }
    }
}
