using System;
using System.Collections.Generic;
using Shards.Core.Randomness;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Movement;
using Shards.Game.Projectiles;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>房间持有的世界规则(D15)。只暴露本阶段需要的生命周期和位移接缝。</summary>
    public interface IWorldRule : IDisposable, IDisplacementFilter
    {
        void Tick(float scaledDelta);
    }

    /// <summary>田园风场。独立的种子流不消费门、奖励、战斗或场景装饰的随机数。</summary>
    public sealed class PastoralWind : IWorldRule
    {
        private const float Period = 10f;
        private const float Lead = 2.5f;
        private const float Strength = 0.2f;
        private const float GustStrength = 0.32f;
        private const float GustDuration = 1.5f;
        private static readonly Vector3[] Compass = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };

        private readonly Rng _rng;
        private readonly DisplacementEntry _entry;
        private readonly ProjectileSystem _shots;
        private readonly Dictionary<Projectile, float> _shotFactors = new Dictionary<Projectile, float>();
        private readonly PastoralScenery _scenery;
        private int _heading;
        private int _next;
        private float _remaining = Period;
        private float _gust;
        private bool _disposed;

        public PastoralWind(GameBootstrap boot, Room room, ulong seed)
        {
            _rng = new Rng(seed);
            _heading = _rng.NextInt(Compass.Length);
            _next = NextHeading();
            _entry = boot.Displacement;
            _shots = boot.Projectiles;
            _scenery = new PastoralScenery(room, boot.Rendering.Style, seed);
            _scenery.Point(Direction);
            _shots.Spawned += OnSpawned;
            _shots.Despawned += OnDespawned;
            _entry.AddFilter(this);
        }

        public Vector3 Direction => Compass[_heading];
        public Vector3 Forecast => Compass[_next];
        public float WarningSeconds => _remaining <= Lead ? _remaining : 0f;

        /// <summary>预告开始时发一次;此时场景已经转向 Forecast,实际速度仍由 Direction 决定。</summary>
        public event Action Warning;

        public void Tick(float scaledDelta)
        {
            if (_disposed || !(scaledDelta > 0f))
            {
                return;
            }

            _gust = Mathf.Max(0f, _gust - scaledDelta);
            var wasWarning = WarningSeconds > 0f;
            _remaining -= scaledDelta;
            if (!wasWarning && _remaining <= Lead)
            {
                // 长帧也不能吞掉预告,从观察到预告的这一帧起至少再过 2 秒才切换。
                _remaining = Mathf.Max(2f, _remaining);
                _scenery.Point(Forecast);
                Warning?.Invoke();
            }
            else if (_remaining <= 0f)
            {
                _heading = _next;
                _next = NextHeading();
                _remaining = Mathf.Max(Period - Lead, Period + _remaining);
            }
        }

        /// <summary>Boss 阵风短时增强现有风力,不抢占变向预告,也不自行结算攻击。</summary>
        public void Gust() => _gust = GustDuration;

        public Vector3 Filter(in DisplacementRequest request, Vector3 displacement)
        {
            var motion = displacement;
            var factor = 1f;
            if (request.Kind == DisplacementKind.Unit)
            {
                // 贴地速度、重力与起跳既不参与点积也不被放大。EnemyNavigator 传入的是根 Transform。
                motion.y = 0f;
                if (request.Source is Transform root && root.TryGetComponent<EnemyActor>(out var enemy))
                {
                    factor = enemy.Def.Movement.WindFactor;
                }
            }
            else if (request.Source is Projectile shot && _shotFactors.TryGetValue(shot, out var shotFactor))
            {
                factor = shotFactor;
            }

            // 斜射按完整的飞行向量缩放,维持瞄准射线。限制极端数据,避免逆风倒飞。
            var strength = Mathf.Min(0.9f, factor * (_gust > 0f ? GustStrength : Strength));
            return displacement + motion * (strength * Vector3.Dot(motion.normalized, Direction));
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _entry.RemoveFilter(this);
            _shots.Spawned -= OnSpawned;
            _shots.Despawned -= OnDespawned;
            _shotFactors.Clear();
            Warning = null;
            _scenery.Dispose();
        }

        private int NextHeading() => (_heading + _rng.NextInt(1, Compass.Length)) % Compass.Length;

        // 在发射时记住种子弹幕等特殊系数,避免换招、死亡或弹反改变在途弹的风阻。
        private void OnSpawned(Projectile shot)
        {
            var owner = CombatWorld.ActorOf(shot.State.OriginalOwner);
            if (owner != null && owner.TryGetComponent<EnemyActor>(out var enemy)
                && enemy.CurrentAttack?.Projectile != null && enemy.Attack.AttackId == shot.State.AttackId)
            {
                _shotFactors[shot] = enemy.CurrentAttack.Projectile.WindFactor;
            }
        }

        private void OnDespawned(Projectile shot, ProjectileEndReason reason) => _shotFactors.Remove(shot);
    }
}
