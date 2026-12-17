using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Movement;
using Shards.Game.Player;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 敦煌壁画世界的"飞天"规则(shard-worlds 规格"敦煌壁画世界"):重力降低、跳跃更高、空中按住跳跃滑翔,
    /// 空中发动的攻击获得伤害加成。玩家侧直接改角色马达的重力与跳跃高度;飘带灵侧由
    /// <see cref="DunhuangRibbonSpirit"/> 的滑翔状态触发同一加成。房间创建后挂接,离房时由持有者释放并还原全部数值。
    /// </summary>
    public sealed class DunhuangWorld : IDisposable
    {
        /// <summary>洞窟里的重力(米/秒²);常态是 25。</summary>
        public const float WorldGravity = 11f;

        /// <summary>飞天跳跃高度(米);常态是 1.2。</summary>
        public const float WorldJumpHeight = 2.6f;

        /// <summary>滑翔时的重力(米/秒²):按住跳跃下落时套用,飘落感来自它。</summary>
        public const float GlideGravity = 3f;

        /// <summary>空中攻击的伤害倍率。</summary>
        public const float AirDamageMultiplier = 1.3f;

        private readonly GameBootstrap _boot;
        private Camera _camera;
        private CameraClearFlags _oldClearFlags;
        private Color _oldBackground;
        private readonly PlayerCharacter _player;
        private readonly CharacterMotorSettings _settings;
        private readonly float _baseGravity;
        private readonly float _baseJumpHeight;
        private readonly CombatEventBus _bus;
        private readonly EnemyCombatDirector _director;
        private readonly DunhuangScenery _scenery;
        private readonly Dictionary<CombatUnit, DunhuangRibbonSpirit> _spirits = new Dictionary<CombatUnit, DunhuangRibbonSpirit>();
        private bool _disposed;
        private bool _gliding;

        /// <summary>滑翔按键的来源;测试里可以替换成固定值。</summary>
        public Func<bool> GlideHeldOverride { get; set; }

        /// <summary>当前是否在滑翔。</summary>
        public bool Gliding => _gliding;

        /// <summary>按面积生成的地面莲座环数量（离房后为 0）。</summary>
        public int GroundRingCount => _scenery != null ? _scenery.GroundRingCount : 0;

        /// <summary>按墙面宽度生成的壁龛数量。</summary>
        public int WallNicheCount => _scenery != null ? _scenery.WallNicheCount : 0;

        /// <summary>墙面彩带条板数量。</summary>
        public int WallRegisterPanelCount => _scenery != null ? _scenery.WallRegisterPanelCount : 0;

        /// <summary>墙面佛光数量。</summary>
        public int WallHaloCount => _scenery != null ? _scenery.WallHaloCount : 0;

        /// <summary>复用的中场掩体簇数量（仅战斗房有）。</summary>
        public int MidfieldClustersUsed => _scenery != null ? _scenery.MidfieldClustersUsed : 0;

        /// <summary>中场簇旁补的布景件数。</summary>
        public int MidfieldDecorCount => _scenery != null ? _scenery.MidfieldDecorCount : 0;

        /// <summary>壁画装饰三角形总数，用来核对布景密度随面积增长。</summary>
        public int DecorTriangleCount => _scenery != null ? _scenery.DecorTriangleCount : 0;

        /// <summary>滑翔状态变化(起落点提示、HUD 或飘带反馈用)。</summary>
        public event Action<bool> GlideChanged;

        public DunhuangWorld(GameBootstrap boot, Room room, PlayerCharacter player, RoomLayout layout = null)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            DunhuangContent.EnsureEnemyDef(boot.Combat.Content);
            _player = player ?? throw new ArgumentNullException(nameof(player));
            if (room == null) throw new ArgumentNullException(nameof(room));

            _settings = player.Motor.Settings;
            _baseGravity = _settings.Gravity;
            _baseJumpHeight = _settings.JumpHeight;
            _settings.Gravity = WorldGravity;
            _settings.JumpHeight = WorldJumpHeight;

            _bus = boot.Combat.Bus;
            _bus.Subscribe<DamageStageEvent>(OnDamage, this);
            _director = boot.Enemies;
            _director.Spawned += OnSpawned;
            _director.Defeated += OnDefeated;
            _scenery = new DunhuangScenery(room, boot.Rendering.PaperNoise, layout);

            // 透视相机出厂是 SolidColor 清屏(BlankBackground 清屏色),不切 Skybox 时
            // RenderSettings.skybox 上的敦煌天空盒不会入画;这里接管清屏标记,离房还原。
            _camera = boot.MainCamera;
            if (_camera != null)
            {
                _oldClearFlags = _camera.clearFlags;
                _oldBackground = _camera.backgroundColor;
                _camera.clearFlags = CameraClearFlags.Skybox;
            }
        }

        /// <summary>每帧推进滑翔判定。只在房间里调用。</summary>
        public void Tick(float dt)
        {
            if (_disposed || !(dt > 0f)) return;

            var motor = _player.Motor;
            var hold = GlideHeldOverride != null ? GlideHeldOverride() : JumpHeld();
            var want = hold && !motor.IsGrounded && motor.VerticalVelocity <= 0.01f;
            if (want != _gliding)
            {
                _gliding = want;
                GlideChanged?.Invoke(want);
            }
            _settings.Gravity = _gliding ? GlideGravity : WorldGravity;
        }

        private bool JumpHeld()
        {
            var jump = _player.Input != null ? _player.Input.Jump : null;
            return jump != null && jump.IsPressed();
        }

        private void OnDamage(DamageStageEvent evt)
        {
            if (_disposed || evt.Stage != DamageStage.World) return;
            var hit = evt.Context.Hit;

            // 玩家在空中出手:伤害加成。只乘一次,和世界阶段的其他修正叠在同一个位置。
            if (hit.Attacker == _player.Unit && !_player.Motor.IsGrounded)
            {
                evt.Context.Amount *= AirDamageMultiplier;
                return;
            }

            // 飘带灵滑翔中出手:同一套空中加成,双方遵守同一条规则。
            if (_spirits.TryGetValue(hit.Attacker, out var spirit) && spirit != null && spirit.Gliding)
            {
                evt.Context.Amount *= AirDamageMultiplier;
            }
        }

        private void OnSpawned(EnemyActor actor)
        {
            if (_disposed || actor == null || actor.Def == null || actor.Def.Id != DunhuangContent.RibbonEnemyId) return;
            var spirit = actor.GetComponent<DunhuangRibbonSpirit>();
            if (spirit == null) spirit = actor.gameObject.AddComponent<DunhuangRibbonSpirit>();
            spirit.Attach(actor);
            _spirits[actor.Unit] = spirit;
        }

        private void OnDefeated(EnemyActor actor)
        {
            if (actor != null && actor.Unit != null) _spirits.Remove(actor.Unit);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _settings.Gravity = _baseGravity;
            _settings.JumpHeight = _baseJumpHeight;
            _bus.UnsubscribeSource(this);
            _director.Spawned -= OnSpawned;
            _director.Defeated -= OnDefeated;
            _spirits.Clear();
            if (_camera != null)
            {
                _camera.clearFlags = _oldClearFlags;
                _camera.backgroundColor = _oldBackground;
            }

            _scenery?.Dispose();
            if (_gliding)
            {
                _gliding = false;
                GlideChanged?.Invoke(false);
            }
        }
    }
}
