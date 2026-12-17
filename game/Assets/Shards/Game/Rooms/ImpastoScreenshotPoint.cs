using System;
using System.Collections;
using Shards.Game.Boot;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 【开发工具,不是游戏内容】油画厚涂截图点。
    /// impasto.&lt;短名&gt;:真实越肩视角(玩家、厚涂场景、按出现点放出的敌人与厚涂天空);
    /// impasto.&lt;短名&gt;.overview:高机位俯拍布局总览(隐藏界面、关闭远景洗色)。
    /// 模板从主目录读取,默认按白名单 ×5 放大;-shardsRoomScale 1 时按未放大基础尺寸出图。
    /// </summary>
    public sealed class ImpastoScreenshotPoint : IScreenshotPoint
    {
        private const string EnemyId = "enemy.chaser";
        private const int EnemyBudget = 5;
        private const int EnterWarmupFrames = 40;

        private readonly string _templateId;
        private readonly string _shotId;
        private readonly bool _overview;

        private ImpastoScreenshotPoint(string templateId, string shotId, bool overview = false)
        {
            _templateId = templateId;
            _shotId = shotId;
            _overview = overview;
        }

        public string Id => _shotId;

        public string Description => _overview
            ? $"油画厚涂 {_templateId}:高机位俯拍布局总览。"
            : $"油画厚涂 {_templateId}:真实越肩视角(玩家、厚涂场景、敌人与厚涂天空)。";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            RegisterMap("impasto.ots.combat.wheat-slope", "wheat-slope");
            RegisterMap("impasto.ots.combat.harbor-quay", "harbor-quay");
            RegisterMap("impasto.ots.combat.garden-court", "garden-court");
        }

        private static void RegisterMap(string templateId, string shortName)
        {
            ScreenshotPoints.Register(new ImpastoScreenshotPoint(templateId, "impasto." + shortName));
            ScreenshotPoints.Register(new ImpastoScreenshotPoint(templateId, "impasto." + shortName + ".overview", overview: true));
        }

        public IEnumerator Setup(ScreenshotContext context)
        {
            var boot = context.Bootstrap;
            var template = boot.RoomTemplates.Find(_templateId);
            if (template == null) throw new InvalidOperationException($"未找到油画厚涂模板 {_templateId}");
            var room = template.Build(new RoomBuildContext { Config = boot.Tuning.Rooms, Parent = boot.transform });
            var issues = RoomValidator.Validate(room, boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException($"油画厚涂房间 {_templateId} 没有通过校验:\n  " + string.Join("\n  ", issues));
            }

            if (_overview)
            {
                _ = new ImpastoWorld(boot, room);
                var ui = boot.Ui.Root;
                if (ui != null) ui.style.display = DisplayStyle.None;
                var camera = context.Camera;
                var bounds = room.Bounds;
                var extent = Mathf.Max(bounds.size.x, bounds.size.z);
                var position = bounds.center + new Vector3(0f, extent * 0.85f, -extent * 0.95f);
                camera.orthographic = false;
                camera.fieldOfView = 45f;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = extent * 4f + 300f;
                camera.transform.position = position;
                camera.transform.rotation = Quaternion.LookRotation(bounds.center - position, Vector3.up);
                // 大房间俯拍关掉远景洗色,免得地面被洗成天际色。
                var washId = Shader.PropertyToID("_ShardsDistanceWashColor");
                var wash = Shader.GetGlobalVector(washId);
                Shader.SetGlobalVector(washId, new Vector4(wash.x, wash.y, wash.z, 0f));
                yield return null;
                yield break;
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

            _ = new ImpastoWorld(boot, room);
            boot.Enemies.BindRoom(room);
            var agentTypeId = boot.Tuning.Rooms.Navigation.AgentTypeId;
            for (var i = 0; i < room.EnemySpawns.Count && i < EnemyBudget; i++)
            {
                boot.Enemies.Spawn(EnemyId, room.EnemySpawns[i].Position, agentTypeId);
            }

            boot.Views.Enter(room.ViewMode, room.CreateViewContext(player));
            boot.Views.SetLook(room.PlayerSpawnYaw, 13f);
            for (var i = 0; i < EnterWarmupFrames; i++) yield return null;
        }
    }
}
