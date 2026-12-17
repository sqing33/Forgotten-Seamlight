using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Game.Boot;
using Shards.Game.Player;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.AI;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 【开发工具,不是游戏内容】折纸世界截图点:搭共享模板池里的折纸战斗房、挂 OrigamiWorld(纸色材质、程序化折纸布景与折纸天空)、
    /// 放出共享敌人并画门位标记,用游戏内越肩镜头出两张图——出生点的越肩视角,以及沿入口往里走一段后的中段视角。
    /// id 是 origami.&lt;短名&gt; 与 origami.&lt;短名&gt;.mid。
    /// </summary>
    public sealed class OrigamiScreenshotPoint : IScreenshotPoint
    {
        private const float FieldOfView = 55f;

        private readonly string _templateId;
        private readonly string _shotId;
        private readonly bool _mid;

        public OrigamiScreenshotPoint(string templateId, string shotId, bool mid = false)
        {
            _templateId = templateId;
            _shotId = shotId;
            _mid = mid;
        }

        public string Id => _shotId;

        public string Description => _mid
            ? $"折纸 {_templateId}:走进房间前段后的越肩中段视角(折纸布景、纸色材质与折纸天空)。"
            : $"折纸 {_templateId}:出生点越肩视角(玩家、折纸布景、门位标记与折纸天空)。";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            RegisterMap("origami.ots.combat.crane-forest", "crane-forest");
            RegisterMap("origami.ots.combat.folded-valley", "folded-valley");
            RegisterMap("origami.ots.combat.bridge-court", "bridge-court");
        }

        private static void RegisterMap(string templateId, string shortName)
        {
            ScreenshotPoints.Register(new OrigamiScreenshotPoint(templateId, "origami." + shortName));
            ScreenshotPoints.Register(new OrigamiScreenshotPoint(templateId, "origami." + shortName + ".mid", mid: true));
        }

        public IEnumerator Setup(ScreenshotContext context)
        {
            var boot = context.Bootstrap;
            var template = boot.RoomTemplates.Find(_templateId);
            if (template == null) throw new InvalidOperationException("找不到折纸模板 " + _templateId);
            var room = template.Build(new RoomBuildContext { Config = boot.Tuning.Rooms });
            var issues = RoomValidator.Validate(room, boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException($"折纸房间 {_templateId} 没有通过校验:\n  " + string.Join("\n  ", issues));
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

            _ = new OrigamiWorld(boot, room, player);
            player.Teleport(room.PlayerSpawn);
            player.SnapFacing(Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward);
            boot.Enemies.BindRoom(room);

            var agentTypeId = boot.Tuning.Rooms.Navigation.AgentTypeId;
            for (var i = 0; i < room.EnemySpawns.Count; i++)
            {
                boot.Enemies.Spawn(i % 2 == 0 ? "enemy.chaser" : "enemy.shooter", room.EnemySpawns[i].Position, agentTypeId);
            }
            OrigamiPlaytest.BuildDoorMarkers(room, new List<Material>());

            var camera = context.Camera;
            camera.orthographic = false;
            camera.fieldOfView = FieldOfView;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 500f;

            boot.Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(player));

            var stand = room.PlayerSpawn;
            var facing = Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward;
            if (_mid && room.Entry != null)
            {
                var inward = room.Entry.Inward;
                var target = room.Entry.StandPosition + inward * Mathf.Min(room.Bounds.extents.z * 0.45f, 40f);
                if (NavMesh.SamplePosition(target, out var hit, Mathf.Min(room.Bounds.extents.x, 14f), NavMesh.AllAreas))
                {
                    stand = hit.position;
                }
                facing = new Vector3(inward.x, 0f, inward.z).normalized;
            }
            player.Teleport(stand);
            player.SnapFacing(facing);

            var settle = Time.time + 1.4f;
            while (Time.time < settle) yield return null;
            Debug.Log($"[Shards][Origami][Shot] id={_shotId} stand={stand} camera={camera.transform.position} forward={camera.transform.forward}");
        }
    }
}
