using System;
using System.Collections.Generic;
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
            _scenery = new InkScenery(room, boot.Rendering.PaperNoise, Limit, MidfieldClusters(boot, room));
            _bus.Subscribe<DamageStageEvent>(ApplyInk, this);
            _bus.Subscribe<AfterHitEvent>(OnHit, this);
        }

        public int Stacks { get; private set; }

        /// <summary>按面积生成的地面墨渍件数；×5 房间由 RoomScaleDensity.AreaCount 换算，不设上限。</summary>
        public int WashCount => _scenery.WashCount;

        /// <summary>按周长生成的沿岸墨痕件数；×5 房间由 RoomScaleDensity.PerimeterCount 换算。</summary>
        public int ShoreInkCount => _scenery.ShoreInkCount;

        /// <summary>复用核心层中场掩体簇中心铺下的墨渍件数（未放大房间为 0）。</summary>
        public int MidfieldWashCount => _scenery.MidfieldWashCount;

        public IReadOnlyList<Vector3> WashCenters => _scenery.WashCenters;

        public IReadOnlyList<Vector3> ShoreCenters => _scenery.ShoreCenters;

        /// <summary>只对缩放后的水墨战斗房复用核心层中场簇；其他房间或模板不可解析时返回空。</summary>
        private static IReadOnlyList<Vector2> MidfieldClusters(GameBootstrap boot, Room room)
        {
            if (room == null || room.ScaleFactor <= 1.01f || room.World != "world.ink") return null;
            try
            {
                IRoomTemplate template = boot != null && boot.RoomTemplates != null ? boot.RoomTemplates.Find(room.TemplateId) : null;
                template ??= CrossingLayouts.Resolve(room.TemplateId);
                return (template as LayoutRoomTemplate)?.Layout?.MidfieldClusters;
            }
            catch (Exception)
            {
                return null;
            }
        }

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
