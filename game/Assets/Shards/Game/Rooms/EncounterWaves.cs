using System;
using System.Collections.Generic;
using System.Text;
using Shards.Core.Build;
using Shards.Core.Run;
using Shards.Core.Stats;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Flow;
using Shards.Game.Rendering.Readability;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>只执行门上定稿的编组。由房间流程在交出控制权后推进,清房与离房仍由流程负责。</summary>
    public sealed class EncounterWaves : IDisposable
    {
        private const float RetrySeconds = 0.25f;
        private readonly float _previewSeconds;
        private readonly GameBootstrap _boot;
        private readonly Room _room;
        private readonly RoomPlan _plan;
        private readonly EnemyCombatDirector _director;
        private readonly PlayerBuild _build;
        private readonly int _startBelow;
        private readonly EncounterWavesPlacement _placement;
        private readonly List<ReadabilityGroundMark> _marks = new List<ReadabilityGroundMark>();
        private readonly HashSet<EnemyActor> _living = new HashSet<EnemyActor>();
        private int _sent;
        private float _remaining;
        private bool _waitingForSpace;
        private bool _disposed;

        /// <param name="startBelow">所有波合计存活数严格小于此值时允许下一波。默认必须清空。</param>
        public EncounterWaves(GameBootstrap boot, Room room, RoomPlan plan, int startBelow = 1)
        {
            _boot = boot ? boot : throw new ArgumentNullException(nameof(boot));
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _plan = plan ?? throw new ArgumentNullException(nameof(plan));
            if (!plan.HasEnemies || plan.Encounter == null || plan.Encounter.EnemyCount == 0 || room.EnemySpawns.Count == 0)
            {
                throw new ArgumentException($"{plan.TemplateId} -> {room.TemplateId}: 缺少敌人编组或出现点。");
            }

            if (startBelow < 1) throw new ArgumentOutOfRangeException(nameof(startBelow));
            _startBelow = startBelow;
            _director = boot.Enemies;
            _previewSeconds = Mathf.Max(0.8f, _director.Warnings.MinimumDuration);
            _build = boot.Combat.Build ?? throw new InvalidOperationException("战斗开始前需要玩家构筑。");
            _placement = new EncounterWavesPlacement(boot, room);
            _director.Spawned += OnSpawned;
            _director.Defeated += OnDefeated;
            // Clear 是外部回收,即使正处于两波之间或最后一次死亡回调中,也不能因此推进。
            _director.Cleared += Dispose;
            foreach (var actor in _director.Enemies) OnSpawned(actor);
            _build.EnemiesAlive = _living.Count != 0;
        }

        /// <summary>正在预告或已派发的最近一波,从 0 起;首次预告前为 -1。</summary>
        public int WaveIndex { get; private set; } = -1;

        public bool Complete { get; private set; }
        private bool _bossRemoved;

        public void Tick(float scaledDelta)
        {
            if (_disposed || Complete) return;
            if (_room.IsDisposed || !_room.Root || !_boot || !_director || _director.Room != _room
                || !_boot.Combat || !_boot.Combat.Player || _boot.Combat.Build != _build || _build.Player.IsDead
                || _boot.Flow.Current == FlowStateId.Results
                || (_boot.Journey?.Run is RunState run && (run.IsEnded || run.CurrentRoom != _plan)))
            {
                Dispose();
                return;
            }

            // 看门狗无法救回 Boss 时走诊断退出，不能把异常回收当作通关。
            if (_bossRemoved) throw new InvalidOperationException($"{_plan.TemplateId}: Boss 被异常移除，无法结算胜利。");

            // 看门狗失败移除也发 Defeated,但直接销毁对象不发。后者应交由上层终止,不能凭空算作全灭。
            var alive = _director.AliveCount;
            _build.EnemiesAlive = alive != 0;
            if (alive != _living.Count)
            {
                Dispose();
                throw new InvalidOperationException($"{_plan.TemplateId} wave={WaveIndex + 1}: 存活记录 {_living.Count} 与场景 {alive} 不一致。");
            }

            if (!(scaledDelta > 0f) || _director.PendingEffects != 0) return;
            if (_sent == _plan.Encounter.Waves.Count)
            {
                Complete = _sent > 0 && alive == 0;
                return;
            }

            if (alive >= _startBelow) return;
            _remaining -= scaledDelta;
            if (_remaining > 0f)
            {
                foreach (var mark in _marks) mark.Progress = 1f - _remaining / _previewSeconds;
                return;
            }

            try
            {
                if (_marks.Count != 0)
                {
                    ClearMarks();
                    if (_placement.StillFree())
                    {
                        SpawnWave();
                        return;
                    }
                    // 预告期间有人走到了落点:整波重新选位,新位置必须重新走满预告。
                }

                var wave = _plan.Encounter.Waves[_sent];
                if (!_placement.Reserve(wave, _sent))
                {
                    if (!_waitingForSpace)
                    {
                        Debug.LogWarning($"[Shards] {_plan.TemplateId} -> {_room.TemplateId} wave={_sent + 1}: 等待安全出现点。");
                    }

                    _waitingForSpace = true;
                    _remaining = RetrySeconds;
                    return;
                }

                _waitingForSpace = false;
                WaveIndex = _sent;
                _remaining = _previewSeconds;
                foreach (var slot in _placement.Slots)
                {
                    var mark = _boot.Rendering.Readability.CreateGroundMark("Enemy Spawn", ReadabilityRole.HostileWarning, _room.Root);
                    _marks.Add(mark);
                    mark.transform.position = slot.Position + Vector3.up * ReadabilityKit.GroundLift;
                    mark.SetCircle(slot.Radius);
                }
            }
            catch
            {
                // 半波构造失败不能在下帧从头重刷。上层负责报告错误并收回已生成的敌人。
                Dispose();
                throw;
            }
        }

        private void SpawnWave()
        {
            var log = new StringBuilder($"[Shards] Encounter {_plan.TemplateId} -> {_room.TemplateId} seed={_plan.Seed:X16} wave={_sent + 1}/{_plan.Encounter.Waves.Count}");
            foreach (var slot in _placement.Slots)
            {
                var entry = slot.Enemy;
                var actor = _director.Spawn(entry, slot.Position);
                if (_disposed) return; // Spawned 订阅者可能同步终止本局。
                if (!actor) throw new InvalidOperationException($"{log}: {entry.EnemyId} 生成失败。");
                log.Append($" | {actor.Def.Id} pack={actor.PackId} elite={actor.IsElite} affixes=[{string.Join(",", actor.Affixes)}]" +
                    $" hp={actor.Unit.MaxHealth:R} hpScale={entry.HealthMultiplier:R} dmgScale={actor.Unit.Stats.GetBase(StatIds.DamageDealt):R} at={actor.Position}");
            }

            _sent++;
            Debug.Log(log.ToString());
        }

        private void OnSpawned(EnemyActor enemy)
        {
            if (!_disposed && enemy && !enemy.IsDead && _living.Add(enemy)) _build.EnemiesAlive = true;
        }

        private void OnDefeated(EnemyActor enemy)
        {
            if (_disposed || !_living.Remove(enemy)) return;
            _bossRemoved |= enemy.IsBoss && enemy.WasRemoved;
            _build.EnemiesAlive = _living.Count != 0;
        }

        private void ClearMarks()
        {
            foreach (var mark in _marks)
            {
                if (!mark) continue;
                mark.gameObject.SetActive(false);
                RoomObjects.Destroy(mark.gameObject);
            }

            _marks.Clear();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _director.Spawned -= OnSpawned;
            _director.Defeated -= OnDefeated;
            _director.Cleared -= Dispose;
            ClearMarks();
            _build.EnemiesAlive = false;
        }
    }
}
