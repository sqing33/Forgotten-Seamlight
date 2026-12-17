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
    /// 皮影戏世界的「借光」规则:灯笼(与幕布背光)沿场地四周投下光晕,站在光晕内的玩家出手伤害提高 20%;
    /// 光晕位置、暖色幕布与前景暗区由 <see cref="ShadowPlayScenery"/> 按周长/面积生成。离房时还原镜头清屏并释放场景。
    /// </summary>
    public sealed class ShadowPlayWorld : IDisposable
    {
        /// <summary>光晕内的伤害倍率。</summary>
        public const float LightDamageMultiplier = 1.2f;

        private readonly GameBootstrap _boot;
        private readonly PlayerCharacter _player;
        private readonly ShadowPlayScenery _scenery;
        private readonly CombatEventBus _bus;
        private readonly Camera _camera;
        private readonly CameraClearFlags _oldClearFlags;
        private readonly Color _oldBackground;
        private bool _disposed;

        public ShadowPlayWorld(GameBootstrap boot, Room room, PlayerCharacter player, ulong seed = 0)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            // 复用核心层按面积生成的中场簇(仅当模板布局与房间是同一放大比例;基础尺寸实拍等场景不传)。
            RoomLayout layout = null;
            if (boot.RoomTemplates != null && boot.RoomTemplates.Find(room.TemplateId) is LayoutRoomTemplate template)
            {
                var candidate = template.Layout;
                if (candidate != null && Mathf.Approximately(candidate.ScaleFactor, room.ScaleFactor))
                {
                    layout = candidate;
                }
            }

            _scenery = new ShadowPlayScenery(room, boot.Rendering.PaperNoise, layout);
            _bus = boot.Combat.Bus;
            _bus.Subscribe<DamageStageEvent>(OnDamage, this);

            // 透视相机出厂是纯色清屏;切到天空盒让暖色幕布天光入画,离房还原。
            _camera = boot.MainCamera;
            if (_camera != null)
            {
                _oldClearFlags = _camera.clearFlags;
                _oldBackground = _camera.backgroundColor;
                _camera.clearFlags = CameraClearFlags.Skybox;
            }
        }

        /// <summary>光晕半径(米):以灯笼为中心的水平距离。</summary>
        public float HaloRadius => ShadowPlayScenery.HaloRadius;

        /// <summary>场地里的灯笼(世界坐标)。</summary>
        public IReadOnlyList<Vector3> Lanterns => _scenery.LanternPositions;

        /// <summary>按周长换算出的外墙灯笼候选数(避让门前)。</summary>
        public int LanternCandidateCount => _scenery.LanternCandidates;

        /// <summary>按周长换算出的外墙剪影候选数(避让门前)。</summary>
        public int SilhouetteCandidateCount => _scenery.SilhouetteCandidates;

        /// <summary>实际落地的外墙剪影板数量。</summary>
        public int SilhouetteCount => _scenery.SilhouetteCount;

        /// <summary>实际落地的平台脚灯数量。</summary>
        public int FootlightCount => _scenery.FootlightCount;

        /// <summary>实际落地的戏箱数量。</summary>
        public int CrateCount => _scenery.CrateCount;

        /// <summary>实际落地的中场簇装饰件数。</summary>
        public int ClusterDecorationCount => _scenery.ClusterDecorationCount;

        /// <summary>摆上装饰的中场簇数量。</summary>
        public int ClusterCount => _scenery.ClusterCount;

        /// <summary>某个点是否在任意灯笼的光晕内(只比水平距离)。</summary>
        public bool IsLit(Vector3 position)
        {
            if (_disposed) return false;
            var lanterns = _scenery.LanternPositions;
            for (var i = 0; i < lanterns.Count; i++)
            {
                var dx = position.x - lanterns[i].x;
                var dz = position.z - lanterns[i].z;
                if (dx * dx + dz * dz <= ShadowPlayScenery.HaloRadius * ShadowPlayScenery.HaloRadius) return true;
            }

            return false;
        }

        /// <summary>某个位置出手的伤害倍率:光晕内 1.2,暗处 1。</summary>
        public float DamageMultiplierAt(Vector3 position) => IsLit(position) ? LightDamageMultiplier : 1f;

        private void OnDamage(DamageStageEvent evt)
        {
            if (_disposed || evt.Stage != DamageStage.World) return;
            var hit = evt.Context.Hit;
            if (hit.Attacker == _player.Unit && IsLit(_player.Position))
            {
                evt.Context.Amount *= LightDamageMultiplier;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _bus.UnsubscribeSource(this);
            if (_camera != null)
            {
                _camera.clearFlags = _oldClearFlags;
                _camera.backgroundColor = _oldBackground;
            }

            _scenery.Dispose();
        }
    }
}
