using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Shards.Game.Enemies;
using Shards.Game.Player;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 【开发工具,不是游戏内容】敦煌截图点。主点走真实越肩视角:放玩家、建 DunhuangWorld
    /// (飘带灵挂上专属外观、敦煌天空接管),等一只飘带灵起手把贴地预警带进画面,再用游戏内相机出图;
    /// 不覆盖 clearFlags,天空盒如实入画。cloudseats 点用低角度近景对准最高的起跳云座,
    /// 让云座与飘带在画面里占主体。id 是 dunhuang.&lt;短名&gt;[.cloudseats]。
    /// </summary>
    public sealed class DunhuangScreenshotPoint : IScreenshotPoint
    {
        private const float FieldOfView = 45f;

        private readonly string _templateId;
        private readonly string _shotId;
        private readonly bool _cloudSeats;

        public DunhuangScreenshotPoint(string templateId, string shotId, bool cloudSeats = false)
        {
            _templateId = templateId;
            _shotId = shotId;
            _cloudSeats = cloudSeats;
        }

        public string Id => _shotId;

        public string Description => _cloudSeats
            ? $"敦煌 {_templateId}:起跳云座与飘带的低角度近景。"
            : $"敦煌 {_templateId}:真实越肩视角(玩家、起手预警、敦煌天空)。";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            RegisterMap("dunhuang.ots.combat.niche-court", "niche-court");
            RegisterMap("dunhuang.ots.combat.ribbon-corridor", "ribbon-corridor");
            RegisterMap("dunhuang.ots.combat.cloud-terrace", "cloud-terrace");
        }

        private static void RegisterMap(string templateId, string shortName)
        {
            ScreenshotPoints.Register(new DunhuangScreenshotPoint(templateId, "dunhuang." + shortName));
            ScreenshotPoints.Register(new DunhuangScreenshotPoint(templateId, "dunhuang." + shortName + ".cloudseats", cloudSeats: true));
        }

        public IEnumerator Setup(ScreenshotContext context)
        {
            var boot = context.Bootstrap;
            DunhuangContent.LoadEnemiesInto(boot.Combat.Content);
            var template = DunhuangLayouts.Resolve(_templateId);
            var room = template.Build(new RoomBuildContext { Config = boot.Tuning.Rooms });
            var issues = RoomValidator.Validate(room, boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException($"敦煌房间 {_templateId} 没有通过校验:\n  " + string.Join("\n  ", issues));
            }

            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Combat = boot.Combat,
                Displacement = boot.Displacement,
                Input = boot.Input,
                Interactions = boot.Interactions,
                View = boot.Views,
            }, Vector3.zero, 0f);
            player.Weapons.Give("weapon.iron_blade");
            player.Weapons.Give("weapon.rifle");

            // 建世界:scenery 与天空接管,飘带灵在 director.Spawned 里挂上专属外观。
            _ = new DunhuangWorld(boot, room, player);
            player.Teleport(room.PlayerSpawn);
            player.SnapFacing(Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward);
            boot.Enemies.BindRoom(room);
            var agentTypeId = boot.Tuning.Rooms.Navigation.AgentTypeId;
            var actors = new List<EnemyActor>();
            foreach (var spawn in room.EnemySpawns)
            {
                actors.Add(boot.Enemies.Spawn(DunhuangContent.RibbonEnemyId, spawn.Position, agentTypeId));
            }

            // 出入口标记与试玩入口同一套:入口朱砂金梁、出口石青白梁,实拍里可辨。
            Boot.DunhuangPlaytest.BuildDoorMarkers(room, new List<Material>());

            var camera = context.Camera;
            camera.orthographic = false;
            camera.fieldOfView = FieldOfView;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 500f;
            // 不覆盖 clearFlags:让 scenery 接管的敦煌天空盒如实入画。

            if (!_cloudSeats)
            {
                boot.Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(player));
                // 主视角站到出口门内 8m 的净视线位,朝门站,让出入口标记(朱砂金梁/石青白梁)入画。
                foreach (var door in room.Doors)
                {
                    if (door.Role == RoomDoorRole.Entry)
                    {
                        continue;
                    }

                    var inward = door.Inward;
                    inward.y = 0f;
                    if (inward.sqrMagnitude < 0.01f)
                    {
                        continue;
                    }

                    inward.Normalize();
                    player.Teleport(door.Position + inward * 18f + Vector3.up * 0.1f);
                    player.SnapFacing(-inward);
                    break;
                }

                var settle = Time.time + 1.2f;
                while (Time.time < settle)
                {
                    yield return null;
                }

                // 等一只飘带灵起手,贴地预警入画后再等半拍,取起手中段。
                var deadline = Time.time + 12f;
                while (Time.time < deadline)
                {
                    if (actors.Any(actor => actor != null && actor.CurrentWarning != null))
                    {
                        var midWindup = Time.time + 0.3f;
                        while (Time.time < midWindup)
                        {
                            yield return null;
                        }

                        break;
                    }

                    yield return null;
                }

                yield break;
            }

            // 低角度近景:对准最高的一块平台(起跳云座),飘带从云座之间穿过。
            var pad = template.Layout.Platforms.OrderByDescending(platform => platform.Top).FirstOrDefault();
            var target = pad != null
                ? new Vector3(pad.Center.x, pad.Top, pad.Center.y)
                : room.Bounds.center;
            var toCenter = room.Bounds.center - target;
            toCenter.y = 0f;
            if (toCenter.sqrMagnitude < 0.01f)
            {
                toCenter = Vector3.forward;
            }

            var position = target + toCenter.normalized * 7.5f + Vector3.up * 3.2f;
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target + Vector3.up * 0.9f - position));
            var hold = Time.time + 0.4f;
            while (Time.time < hold)
            {
                yield return null;
            }
        }
    }
}
