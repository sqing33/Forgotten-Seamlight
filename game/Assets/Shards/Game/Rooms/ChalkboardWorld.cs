using System;
using Shards.Game.Boot;
using Shards.Game.Movement;
using Shards.Game.Player;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 黑板粉笔世界的规则"粉灰":整块板面都是粉笔灰,落脚打滑——起步加速度与松手减速度都明显降低,
    /// 起步更慢、刹停滑得更远,转向要留提前量;空中操控与跳跃不变。玩家侧直接改角色马达的加减速,
    /// 离房时由持有者释放并还原全部数值。房间创建后挂接,布景(贴图、天空、涂鸦)由 <see cref="ChalkboardScenery"/> 接管。
    /// </summary>
    public sealed class ChalkboardWorld : IDisposable
    {
        /// <summary>世界的 id。</summary>
        public const string WorldId = "world.chalkboard";

        /// <summary>起步加速度的比例:板面打滑,起步只剩常态的 65%。</summary>
        public const float AccelerationScale = 0.65f;

        /// <summary>松手减速度的比例:刹停只剩常态的 42%,滑行距离约为 2.4 倍。</summary>
        public const float DecelerationScale = 0.42f;

        private readonly CharacterMotorSettings _settings;
        private readonly float _baseAcceleration;
        private readonly float _baseDeceleration;
        private readonly ChalkboardScenery _scenery;
        private bool _disposed;

        public ChalkboardWorld(GameBootstrap boot, Room room, PlayerCharacter player)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));
            if (player == null) throw new ArgumentNullException(nameof(player));

            _settings = player.Motor.Settings;
            _baseAcceleration = _settings.Acceleration;
            _baseDeceleration = _settings.Deceleration;
            _settings.Acceleration = _baseAcceleration * AccelerationScale;
            _settings.Deceleration = _baseDeceleration * DecelerationScale;

            _scenery = new ChalkboardScenery(boot, room);
        }

        /// <summary>本房间的布景(贴图、天空、按面积/周长生成的粉笔涂鸦)。</summary>
        public ChalkboardScenery Scenery => _scenery;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _settings.Acceleration = _baseAcceleration;
            _settings.Deceleration = _baseDeceleration;
            _scenery?.Dispose();
        }
    }
}
