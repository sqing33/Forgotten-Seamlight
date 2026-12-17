using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Game.Boot;
using Shards.Game.Player;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 【开发工具,不是游戏内容】刺绣织锦截图点。
    /// 主点走生产越肩视角(放玩家、建 EmbroideryWorld、布景与天空接管入画);
    /// mid 点把玩家挪到奖励点朝出口;overview 点用正交俯视覆盖整间场地,用来对照放大前后的布局与装饰密度。
    /// id 是 embroidery.&lt;短名&gt;[.mid|.overview]。命令行 -shardsScreenshot embroidery.court.overview 等即可出图。
    /// </summary>
    public sealed class EmbroideryScreenshotPoint : IScreenshotPoint
    {
        private readonly string _templateId;
        private readonly string _shotId;
        private readonly bool _overview;
        private readonly bool _mid;

        public EmbroideryScreenshotPoint(string templateId, string shotId, bool overview = false, bool mid = false)
        {
            _templateId = templateId;
            _shotId = shotId;
            _overview = overview;
            _mid = mid;
        }

        public string Id => _shotId;

        public string Description => _overview
            ? $"刺绣织锦 {_templateId}:正交俯视全场地,对照放大前后的布局与装饰密度。"
            : _mid
                ? $"刺绣织锦 {_templateId}:场地中段的生产越肩视角,朝出口方向。"
                : $"刺绣织锦 {_templateId}:入口处的生产越肩视角(玩家、出口门标与织锦天空)。";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            RegisterMap("embroidery.ots.combat.embroidery-court", "court");
            RegisterMap("embroidery.ots.combat.loom-workshop", "loom");
            RegisterMap("embroidery.ots.combat.drying-yard", "yard");
        }

        private static void RegisterMap(string templateId, string shortName)
        {
            ScreenshotPoints.Register(new EmbroideryScreenshotPoint(templateId, "embroidery." + shortName + ".overview", overview: true));
            ScreenshotPoints.Register(new EmbroideryScreenshotPoint(templateId, "embroidery." + shortName + ".mid", mid: true));
            ScreenshotPoints.Register(new EmbroideryScreenshotPoint(templateId, "embroidery." + shortName));
        }

        public IEnumerator Setup(ScreenshotContext context)
        {
            var boot = context.Bootstrap;
            var template = boot.RoomTemplates.Find(_templateId) as LayoutRoomTemplate;
            if (template == null)
            {
                throw new InvalidOperationException("找不到刺绣织锦模板 " + _templateId);
            }

            boot.Ui.CloseAllModals();
            var room = template.Build(new RoomBuildContext { Config = boot.Tuning.Rooms, Parent = boot.transform });
            var issues = RoomValidator.Validate(room, boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException($"刺绣织锦房间 {_templateId} 没有通过校验:\n  " + string.Join("\n  ", issues));
            }

            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Combat = boot.Combat,
                Displacement = boot.Displacement,
                Input = boot.Input,
                Interactions = boot.Interactions,
                View = boot.Views,
            }, room.PlayerSpawn, room.PlayerSpawnYaw);
            player.Weapons.Give("weapon.iron_blade");
            player.Weapons.Give("weapon.rifle");
            _ = new EmbroideryWorld(boot, room, player);
            boot.Enemies.BindRoom(room);

            var camera = context.Camera;
            if (_overview)
            {
                var aspect = ScreenshotRunner.Width / (float)ScreenshotRunner.Height;
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(room.Bounds.size.z, room.Bounds.size.x / aspect) * 0.5f * 1.06f;
                camera.nearClipPlane = 0.3f;
                camera.farClipPlane = 800f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = EmbroideryScenery.Background;
                var center = room.Bounds.center;
                camera.transform.SetPositionAndRotation(new Vector3(center.x, room.Bounds.max.y + 80f, center.z), Quaternion.Euler(90f, 0f, 0f));
                yield return null;
                yield return null;
                yield break;
            }

            boot.Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(player));
            if (_mid)
            {
                player.Teleport(room.RewardSpot);
                var target = room.Exits.Count > 0 ? room.Exits[0].Position : room.Bounds.center;
                var dir = target - room.RewardSpot;
                dir.y = 0f;
                player.SnapFacing(dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward);
            }
            else
            {
                player.Teleport(room.PlayerSpawn);
                player.SnapFacing(Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward);
            }

            var settle = Time.time + 1.4f;
            while (Time.time < settle)
            {
                yield return null;
            }
        }
    }
}
