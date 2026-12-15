using System;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Core.Stats;
using Shards.Game.Boot;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>两层内部样局的墨势试算。房间创建后挂接，离房时由持有者释放。</summary>
    public sealed class InkWorld : IDisposable
    {
        private const int Limit = 4;
        private const float Gain = 0.1f;
        private const float FirstDecay = 1.5f;
        private const float DecayStep = 0.5f;
        private const string InkBonus = "world.ink.damageBonus";

        private readonly CombatUnit _player;
        private readonly CombatEventBus _bus;
        private readonly InkScenery _scenery;
        private double _remaining;
        private bool _disposed;

        public InkWorld(GameBootstrap boot, Room room)
        {
            _player = boot.Combat.Player.Unit;
            _bus = boot.Combat.Bus;
            _scenery = new InkScenery(room, boot.Rendering.PaperNoise, Limit);
            _bus.Subscribe<DamageStageEvent>(ApplyInk, this);
            _bus.Subscribe<AfterHitEvent>(OnHit, this);
        }

        public int Stacks { get; private set; }

        public void Tick(float dt)
        {
            if (_disposed || Stacks == 0 || !(dt > 0f)) return;

            _remaining -= dt;
            var next = Stacks;
            // 分段传入的 float（如 1.4f + 0.1f）在阈值处可能残留不足一微秒。
            while (next > 0 && _remaining <= 1e-6d)
            {
                next--;
                _remaining += DecayStep;
            }
            SetStacks(next);
        }

        private void ApplyInk(DamageStageEvent evt)
        {
            if (evt.Stage != DamageStage.World || Stacks == 0) return;
            var hit = evt.Context.Hit;
            if (hit.Attacker == _player || hit.Target == _player)
            {
                // 只在世界阶段乘一次，避免武器属性继承、目标减免和状态跳伤各自重复计入。
                evt.Context.Amount *= 1f + _player.Stats.Get(InkBonus);
            }
        }

        private void OnHit(AfterHitEvent evt)
        {
            var hit = evt.Hit;
            if (hit.Attacker != _player || hit.Target.Faction != Faction.Enemy || evt.Result.HealthLost <= 0f
                || hit.Kind == AttackKind.Status || hit.Kind == AttackKind.Environment) return;

            // 同一击的多目标以实际结算顺序逐个续墨，满墨也刷新首退计时。
            _remaining = FirstDecay;
            SetStacks(Mathf.Min(Limit, Stacks + 1));
        }

        private void SetStacks(int next)
        {
            if (Stacks == next) return;
            Stacks = next;
            _player.Stats.RemoveSource(this);
            if (next > 0) _player.Stats.Add(InkBonus, ModifierKind.Add, Gain * next, this);
            _scenery.Show(next);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _bus.UnsubscribeSource(this);
            SetStacks(0);
            _scenery.Dispose();
        }
    }
}
