using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Game.Boot;
using Shards.Game.Player;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 刺绣织锦世界的"静织"规则：站定 0.8 秒后进入静织，受到的伤害降低 20%，一移动就解除。
    /// 玩家侧由 Tick 观察水平位移(站定计时)；伤害侧在伤害管线的世界阶段乘上减伤系数。
    /// 布景与天空由 <see cref="EmbroideryScenery"/> 接管；离房时退订事件并还原全部数值与布景。
    /// </summary>
    public sealed class EmbroideryWorld : IDisposable
    {
        public const string WorldId = "world.embroidery";

        /// <summary>站定多久进入静织(秒)。</summary>
        public const float StillSeconds = 0.8f;

        /// <summary>静织时的受伤倍率：受到伤害降低 20%。</summary>
        public const float WeaveDamageScale = 0.8f;

        /// <summary>低于这个水平速度(米/秒)算作站定。</summary>
        private const float StillSpeed = 0.35f;

        private readonly PlayerCharacter _player;
        private readonly CombatEventBus _bus;
        private readonly EmbroideryScenery _scenery;
        private readonly Camera _camera;
        private readonly CameraClearFlags _oldClearFlags;
        private readonly Color _oldBackground;
        private Vector3 _lastPosition;
        private float _stillSeconds;
        private bool _weaving;
        private bool _disposed;

        /// <summary>当前是否处于静织状态。</summary>
        public bool Weaving => _weaving;

        /// <summary>当前已连续站定的秒数。</summary>
        public float StillSecondsElapsed => _stillSeconds;

        /// <summary>布景已撒出的装饰件数。</summary>
        public int DecorationCount => _scenery != null ? _scenery.DecorationCount : 0;

        /// <summary>已盖过锁边布幅的掩体数。</summary>
        public int CoverDressed => _scenery != null ? _scenery.CoverDressed : 0;

        /// <summary>墙边长条装饰数量。</summary>
        public int WallBandCount => _scenery != null ? _scenery.WallBandCount : 0;

        /// <summary>地面织纹的平铺次数(横向, 进深)。</summary>
        public Vector2 GroundTiling => _scenery != null ? _scenery.GroundTiling : Vector2.zero;

        /// <summary>中场布景件数(按面积铺开)。</summary>
        public int InteriorPieceCount => _scenery != null ? _scenery.InteriorPieceCount : 0;

        /// <summary>复用核心层中场簇摆出的装饰件数。</summary>
        public int ClusterDressingCount => _scenery != null ? _scenery.ClusterDressingCount : 0;

        /// <summary>地面散布线轴数量(按面积铺开)。</summary>
        public int SpoolCount => _scenery != null ? _scenery.SpoolCount : 0;

        /// <summary>中场布景在房间局部坐标里的落点。</summary>
        public IReadOnlyList<Vector3> InteriorPositions => _scenery != null ? _scenery.InteriorPositions : Array.Empty<Vector3>();

        public EmbroideryWorld(GameBootstrap boot, Room room, PlayerCharacter player)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _bus = boot.Combat.Bus;
            _bus.Subscribe<DamageStageEvent>(OnDamage, this);
            // 放大后的战斗房把核心层生成的中场簇交给布景复用；基础尺寸(测试房)不取缩放布局的簇。
            RoomLayout layout = null;
            if (room.ScaleFactor > 1.01f)
            {
                var template = boot.RoomTemplates.Find(room.TemplateId) as LayoutRoomTemplate;
                layout = template != null ? template.Layout : null;
            }
            _scenery = new EmbroideryScenery(room, layout);
            // 透视相机出厂是 SolidColor 清屏,不切 Skybox 时织锦天空不会入画;离房还原。
            _camera = boot.MainCamera;
            if (_camera != null)
            {
                _oldClearFlags = _camera.clearFlags;
                _oldBackground = _camera.backgroundColor;
                _camera.clearFlags = CameraClearFlags.Skybox;
            }
            _lastPosition = player.Position;
        }

        /// <summary>每帧推进站定计时。只在房间里调用。</summary>
        public void Tick(float dt)
        {
            if (_disposed || !(dt > 0f)) return;
            var delta = _player.Position - _lastPosition;
            delta.y = 0f;
            _lastPosition = _player.Position;
            var stationary = _player.Motor != null && _player.Motor.IsGrounded && delta.magnitude / dt < StillSpeed;
            _stillSeconds = stationary ? _stillSeconds + dt : 0f;
            _weaving = _stillSeconds >= StillSeconds;
        }

        private void OnDamage(DamageStageEvent evt)
        {
            if (_disposed || evt.Stage != DamageStage.World) return;
            if (!_weaving) return;
            if (!ReferenceEquals(evt.Context.Target, _player.Unit)) return;
            evt.Context.Amount *= WeaveDamageScale;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _weaving = false;
            _stillSeconds = 0f;
            _bus.UnsubscribeSource(this);
            if (_camera != null)
            {
                _camera.clearFlags = _oldClearFlags;
                _camera.backgroundColor = _oldBackground;
            }
            _scenery?.Dispose();
        }
    }
}
