using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Randomness;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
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
            foreach (var id in CyberpunkContent.ReadTemplateIds())
            {
                ScreenshotPoints.Register(new CyberpunkRoomShot(id));
                ScreenshotPoints.Register(new CyberpunkStreetShot(id));
            }
        }
    }

    internal static class CyberpunkShotScene
    {
        public static Room Build(ScreenshotContext context, string templateId)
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

            PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Combat = boot.Combat,
                Displacement = boot.Displacement,
                Input = boot.Input,
                Interactions = boot.Interactions,
            }, room.PlayerSpawn, room.PlayerSpawnYaw);
            boot.Enemies.BindRoom(room);
            CyberpunkContent.EnsureWasp(boot.Combat.Content);
            var world = new CyberpunkWorld(boot, room, (template as LayoutRoomTemplate)?.Layout, unchecked((ulong)context.Seed));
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
            var room = CyberpunkShotScene.Build(context, _templateId);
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
            var room = CyberpunkShotScene.Build(context, _templateId);
            var camera = context.Camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.02f, 0.02f, 0.05f);
            camera.orthographic = false;
            camera.fieldOfView = 58f;
            camera.nearClipPlane = 0.2f;
            camera.farClipPlane = 400f;
            var stand = room.Entry.StandPosition + Vector3.up * 1.7f;
            var look = room.Bounds.center - stand;
            look.y = -0.35f;
            camera.transform.SetPositionAndRotation(stand, Quaternion.LookRotation(look.normalized, Vector3.up));
            yield return CyberpunkRoomShot.Settle(0.6f);
        }
    }
}
