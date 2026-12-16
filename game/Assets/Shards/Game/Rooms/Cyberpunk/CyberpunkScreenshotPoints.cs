using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Randomness;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Screenshots
{
    /// <summary>
    /// 赛博朋克截图场景点:每张模板两个机位。
    /// cyberpunk.room.&lt;模板 id&gt; 是从西南上方俯瞰的全景(读空间布局与霓虹引导);
    /// cyberpunk.street.&lt;模板 id&gt; 是入口门前的街景平视(读纵深、雨幕与招牌)。
    /// </summary>
    public static class CyberpunkScreenshotPoints
    {
        public static void RegisterAll()
        {
            // 门控:只有命令行显式请求赛博朋克会话(试玩参数或 cyberpunk.* 截图点)时才登记,
            // 避免普通 Play 会话无条件挂上 8 个点;Build 是懒的,登记本身也不创建场景。
            if (!ShouldRegister()) return;
            foreach (var id in CyberpunkContent.ReadTemplateIds())
            {
                ScreenshotPoints.Register(new CyberpunkRoomShot(id));
                ScreenshotPoints.Register(new CyberpunkStreetShot(id));
            }
        }

        private static bool ShouldRegister()
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i] == "-shardsCyberpunk") return true;
                if (args[i] == "-shardsScreenshot" && i + 1 < args.Length && args[i + 1].StartsWith("cyberpunk.", StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }

    internal static class CyberpunkShotScene
    {
        public static Room Build(ScreenshotContext context, string templateId, out PlayerCharacter player, out CyberpunkWorld world)
        {
            var boot = context.Bootstrap;
            var config = boot.Tuning.Rooms;
            var issues = new List<ContentIssue>();
            var source = CyberpunkContent.LoadTemplates(config, issues);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException("赛博朋克布局校验未通过:\n  " + string.Join("\n  ", ToStrings(issues)));
            }

            var template = source.Find(templateId);
            if (template == null) throw new InvalidOperationException($"模板来源里没有 {templateId}。");
            boot.Rendering.Style.SetProfile(CyberpunkStyles.Profile);
            var room = template.Build(new RoomBuildContext
            {
                Config = config,
                Style = slot => boot.Rendering.Style.GetMaterial(MapSlot(slot)),
            });
            var roomIssues = RoomValidator.Validate(room, config);
            if (roomIssues.Count > 0)
            {
                throw new InvalidOperationException($"房间 {templateId} 没有通过校验:\n  " + string.Join("\n  ", ToStrings(roomIssues)));
            }

            player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Combat = boot.Combat,
                Displacement = boot.Displacement,
                Input = boot.Input,
                Interactions = boot.Interactions,
            }, room.PlayerSpawn, room.PlayerSpawnYaw);
            boot.Enemies.BindRoom(room);
            CyberpunkContent.EnsureWasp(boot.Combat.Content);
            world = new CyberpunkWorld(boot, room, (template as LayoutRoomTemplate)?.Layout, unchecked((ulong)context.Seed));
            var rng = new Rng(unchecked((ulong)context.Seed + 17));
            var spots = new List<RoomSpawnPoint>();
            foreach (var spawn in room.EnemySpawns)
            {
                if (!spawn.HasTag(RoomSpawnTags.Boss)) spots.Add(spawn);
            }

            for (var i = 0; i < 4 && spots.Count > 0; i++)
            {
                var index = rng.NextInt(spots.Count);
                boot.Enemies.Spawn(i < 2 ? CyberpunkContent.WaspId : "enemy.chaser", spots[index].Position);
                spots.RemoveAt(index);
            }

            return room;
        }

        /// <summary>拉闸上线分区(闸门开启、炮塔上线),再骇入一座炮塔翻转归属,让机关状态在实拍里可读。</summary>
        internal static void ApplyDemoState(CyberpunkWorld world)
        {
            if (world.Breakers.Count > 0) world.Breakers[0].Toggle();
            if (world.Turrets.Count > 0) world.Turrets[0].Hack();
            if (world.Breakers.Count > 0 && world.Turrets.Count > 0)
            {
                Debug.Log("[Shards][Cyber] 演示状态 供电=" + world.Breakers[0].Powered + " 炮塔0归属=" + world.Turrets[0].Allegiance + " 在线=" + world.Turrets[0].Online);
            }
        }

        private static List<string> ToStrings(List<ContentIssue> issues)
        {
            var texts = new List<string>();
            foreach (var issue in issues) texts.Add(issue.ToString());
            return texts;
        }

        private static StyleSlot MapSlot(string slot)
        {
            switch (slot)
            {
                case RoomStyleSlots.Ground: return StyleSlot.Ground;
                case RoomStyleSlots.Wall: return StyleSlot.Wall;
                case RoomStyleSlots.Cover: return StyleSlot.Wood;
                case RoomStyleSlots.Platform: return StyleSlot.Platform;
                default: return StyleSlot.Prop;
            }
        }
    }

    public sealed class CyberpunkRoomShot : IScreenshotPoint
    {
        private readonly string _templateId;

        public CyberpunkRoomShot(string templateId)
        {
            _templateId = templateId;
        }

        public string Id => "cyberpunk.room." + _templateId;

        public string Description => $"赛博朋克 {_templateId}:西南上方俯瞰的全景,读空间布局、闸门与炮塔分区。";

        public IEnumerator Setup(ScreenshotContext context)
        {
            var room = CyberpunkShotScene.Build(context, _templateId, out _, out var world);
            CyberpunkShotScene.ApplyDemoState(world);
            var camera = context.Camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.02f, 0.02f, 0.05f);
            camera.orthographic = false;
            camera.fieldOfView = 42f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 400f;
            var center = room.Bounds.center;
            var target = new Vector3(center.x, room.FloorHeight + 1f, center.z);
            var direction = new Vector3(-0.5f, -0.78f, -0.55f).normalized;
            camera.transform.rotation = Quaternion.LookRotation(direction);
            var radius = Mathf.Max(room.Bounds.extents.x, room.Bounds.extents.z) * 1.2f + room.Bounds.extents.y;
            var distance = radius * 1.55f;
            camera.transform.position = target - direction * distance;
            yield return Settle(0.6f);
        }

        internal static IEnumerator Settle(float seconds)
        {
            var until = Time.time + seconds;
            while (Time.time < until)
            {
                yield return null;
            }
        }
    }

    public sealed class CyberpunkStreetShot : IScreenshotPoint
    {
        private readonly string _templateId;

        public CyberpunkStreetShot(string templateId)
        {
            _templateId = templateId;
        }

        public string Id => "cyberpunk.street." + _templateId;

        public string Description => $"赛博朋克 {_templateId}:入口门前的街景平视,读纵深巷、霓虹引导与雨幕。";

        public IEnumerator Setup(ScreenshotContext context)
        {
            var room = CyberpunkShotScene.Build(context, _templateId, out var player, out var world);
            CyberpunkShotScene.ApplyDemoState(world);
            // 走真实视角 rig:fp 模板用第一人称、ots 模板用过肩,玩家落在入口 stand 朝房间中心。
            var stand = room.Entry.StandPosition;
            player.Teleport(stand);
            var look = room.Bounds.center - stand;
            look.y = -0.1f;
            player.SnapFacing(look.normalized);
            var mode = _templateId.Contains(".fp.", StringComparison.Ordinal)
                ? ViewModeId.FirstPerson
                : ViewModeId.OverTheShoulder;
            context.Bootstrap.Views.Enter(mode, new ViewModeContext
            {
                Subject = player,
                RoomBounds = room.Bounds,
                FloorHeight = room.FloorHeight,
            });
            yield return CyberpunkRoomShot.Settle(0.8f);
        }
    }
}
