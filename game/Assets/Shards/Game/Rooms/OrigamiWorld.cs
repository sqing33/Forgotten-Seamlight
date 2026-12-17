using System;
using Shards.Game.Boot;
using Shards.Game.Movement;
using Shards.Game.Player;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 折纸世界的"纸轻"规则:纸折的身体比血肉轻——洞窟外重力由 25 降到 18 米/秒²,跳跃高度由 1.2 升到 1.7 米。
    /// 玩家侧直接改角色马达的重力与跳跃高度;房间创建后挂接,离房时由持有者释放并还原全部数值。
    /// 房间美术与程序化折纸装饰由 <see cref="OrigamiScenery"/> 承担,随本对象一同创建与释放。
    /// </summary>
    public sealed class OrigamiWorld : IDisposable
    {
        /// <summary>折纸房间里的重力(米/秒²);常态是 25。</summary>
        public const float WorldGravity = 18f;

        /// <summary>纸轻的跳跃高度(米);常态是 1.2。</summary>
        public const float WorldJumpHeight = 1.7f;

        private readonly CharacterMotorSettings _settings;
        private readonly float _baseGravity;
        private readonly float _baseJumpHeight;
        private readonly OrigamiScenery _scenery;
        private Camera _camera;
        private CameraClearFlags _oldClearFlags;
        private Color _oldBackground;
        private bool _disposed;

        public OrigamiWorld(GameBootstrap boot, Room room, PlayerCharacter player)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));
            if (player == null) throw new ArgumentNullException(nameof(player));

            _settings = player.Motor.Settings;
            _baseGravity = _settings.Gravity;
            _baseJumpHeight = _settings.JumpHeight;
            _settings.Gravity = WorldGravity;
            _settings.JumpHeight = WorldJumpHeight;

            // 复用核心层按面积生成的中场簇中心,在簇旁摆本世界的折纸装饰,避免放大后中场只有掩体与空地。
            var template = boot.RoomTemplates.Find(room.TemplateId) as LayoutRoomTemplate;
            var clusters = template != null ? template.Layout.MidfieldClusters : null;
            _scenery = new OrigamiScenery(room, boot.Rendering.PaperNoise, clusters);

            // 透视相机出厂是 SolidColor 清屏,不切 Skybox 时折纸天空盒不会入画;这里接管清屏标记,离房还原。
            _camera = boot.MainCamera;
            if (_camera != null)
            {
                _oldClearFlags = _camera.clearFlags;
                _oldBackground = _camera.backgroundColor;
                _camera.clearFlags = CameraClearFlags.Skybox;
            }
        }

        /// <summary>已释放,不再管用。</summary>
        public bool Disposed => _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _settings.Gravity = _baseGravity;
            _settings.JumpHeight = _baseJumpHeight;
            if (_camera != null)
            {
                _camera.clearFlags = _oldClearFlags;
                _camera.backgroundColor = _oldBackground;
            }

            _scenery?.Dispose();
        }
    }
}
