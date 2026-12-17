using System;
using Shards.Game.Boot;
using Shards.Game.Movement;
using Shards.Game.Player;
using Shards.Game.Projectiles;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// W04 像素世界的专属规则「量化」(worlds.md W04 行):场上所有单位与投射物的位移吸附到最近八方向
    /// (偏轴瞄准与敌弹同限),闪避距离固定为整格数。格跳虫的突进 lunge(数据里是两格)同样落在格距上。
    /// 全部挂钩走既有接缝:<see cref="DisplacementEntry.AddFilter"/>、<see cref="ProjectileSystem.Spawned"/>
    /// 与玩家自己的闪避配置,不改任何共享规则代码;离房时 <see cref="Dispose"/> 撤掉全部修正并还原闪避距离。
    /// </summary>
    public sealed class PixelWorld : IDisposable
    {
        /// <summary>格距(米):地面一格"大像素"的宽度,也是移动、闪避与突进的共同尺度。</summary>
        public const float GridSize = 1.5f;

        /// <summary>闪避固定的格数。</summary>
        public const int DodgeCells = 3;

        /// <summary>格跳虫突进的固定格数(enemies.json 里 lunge = 2 × GridSize)。</summary>
        public const int ChargeCells = 2;

        private readonly GameBootstrap _boot;
        private readonly PlayerCharacter _player;
        private readonly QuantizationFilter _filter;
        private readonly Action<Projectile> _snapSpawned;
        private float _savedDodgeDistance;
        private bool _dodgeQuantized;
        private bool _disposed;

        public PixelWorld(GameBootstrap boot, PlayerCharacter player)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _filter = new QuantizationFilter();
            _boot.Displacement.AddFilter(_filter);
            _snapSpawned = SnapProjectile;
            _boot.Projectiles.Spawned += _snapSpawned;
            QuantizeDodge();
        }

        /// <summary>规则是否还在生效;离房释放后为假。</summary>
        public bool IsActive => !_disposed;

        /// <summary>当前闪避距离(米):生效期间总是整格数。</summary>
        public float DodgeDistance => _player.Config.Dodge == null ? 0f : _player.Config.Dodge.Distance;

        /// <summary>把距离圆整到整格(至少一格)。</summary>
        public static float QuantizeDistance(float distance)
        {
            if (float.IsNaN(distance) || distance <= 0f) return GridSize;
            return Mathf.Max(1f, Mathf.Round(distance / GridSize)) * GridSize;
        }

        /// <summary>把方向吸附到最近八方向:水平分量取最近的 45° 整数倍,保留长度与竖直分量。</summary>
        public static Vector3 Snap8(Vector3 direction)
        {
            var horizontal = new Vector3(direction.x, 0f, direction.z);
            if (horizontal.sqrMagnitude < 1e-8f)
            {
                return direction;
            }

            var step = Mathf.PI / 4f;
            var angle = Mathf.Round(Mathf.Atan2(horizontal.z, horizontal.x) / step) * step;
            var magnitude = horizontal.magnitude;
            return new Vector3(Mathf.Cos(angle) * magnitude, direction.y, Mathf.Sin(angle) * magnitude);
        }

        private void QuantizeDodge()
        {
            var dodge = _player.Config.Dodge;
            if (dodge == null) return;
            _savedDodgeDistance = dodge.Distance;
            dodge.Distance = QuantizeDistance(_savedDodgeDistance);
            _dodgeQuantized = true;
        }

        private void SnapProjectile(Projectile projectile)
        {
            if (_disposed || projectile == null) return;
            projectile.Direction = Snap8(projectile.Direction);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _boot.Displacement.RemoveFilter(_filter);
            _boot.Projectiles.Spawned -= _snapSpawned;
            if (_dodgeQuantized)
            {
                _player.Config.Dodge.Distance = _savedDodgeDistance;
                _dodgeQuantized = false;
            }
        }

        /// <summary>位移修正:把场上每一步位移改写成八方向。世界规则按 design.md D15 挂在这里。</summary>
        private sealed class QuantizationFilter : IDisplacementFilter
        {
            public Vector3 Filter(in DisplacementRequest request, Vector3 displacement) => Snap8(displacement);
        }
    }
}
