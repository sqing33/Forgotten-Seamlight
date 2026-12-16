using System;
using System.Collections;
using Shards.Core.Combat;
using Shards.Game.Enemies;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 黏土世界的截图场景点:每张战斗图一个,登记进 ScreenshotPoints 登记表
    /// (RuntimeInitializeOnLoadMethod,不改启动装配)。命令行 -shardsScreenshot clay.ots.combat.kiln 等即可出图。
    /// 画面里同时摆出形变证据:一个泥团敌人被连击叠到多层,最近的泥团被拍下压,玩家身上也有一层。
    /// </summary>
    public static class ClayScreenshotPoints
    {
        private static readonly string[] Templates =
        {
            "clay.ots.combat.kiln",
            "clay.ots.combat.press",
            "clay.fp.combat.workshop",
            "clay.fp.combat.shelf",
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            foreach (var id in Templates)
            {
                ScreenshotPoints.Register(new ClayRoomScreenshotPoint(id));
            }
        }
    }

    public sealed class ClayRoomScreenshotPoint : IScreenshotPoint
    {
        private readonly string _templateId;

        public ClayRoomScreenshotPoint(string templateId) => _templateId = templateId;

        public string Id => _templateId;

        public string Description => $"黏土房间 {_templateId}:游玩机位,带形变中的泥团与被拍扁的泥团场。";

        public IEnumerator Setup(ScreenshotContext context)
        {
            var boot = context.Bootstrap;
            var template = ClayLayouts.Resolve(_templateId);
            var room = template.Build(new RoomBuildContext
            {
                Config = boot.Tuning.Rooms,
                Parent = boot.transform,
                Style = slot => ClayDemo.ResolveStyle(boot, slot),
            });
            var issues = RoomValidator.Validate(room, boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException($"黏土房间 {_templateId} 没有通过校验:\n  " + string.Join("\n  ", issues));
            }

            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Input = boot.Input,
                Displacement = boot.Displacement,
                Combat = boot.Combat,
                Interactions = boot.Interactions,
            }, room.PlayerSpawn, room.PlayerSpawnYaw);
            player.Weapons.Give("weapon.rifle");
            player.Weapons.SetPrimaryHeld(true);

            var world = new ClayWorld(boot, room);
            boot.Enemies.BindRoom(room);
            EnemyActor lump = null;
            var spawns = room.EnemySpawns;
            for (var i = 0; i < spawns.Count && i < 3; i++)
            {
                var actor = boot.Enemies.Spawn("enemy.clay_lump", spawns[i].Position);
                if (lump == null) lump = actor;
            }

            // 摆出形变:玩家连击同一泥团四次(第四击承伤已放大),再挨泥团一记,玩家身上也有一层。
            if (lump != null)
            {
                var attack = boot.Combat.Context.NextAttackId();
                for (var i = 0; i < 4; i++)
                {
                    boot.Combat.Context.Hits.Resolve(new HitRequest
                    {
                        Attacker = player.Unit, Target = lump.Unit, BaseDamage = 12f, AttackId = attack,
                    });
                }
                boot.Combat.Context.Hits.Resolve(new HitRequest
                {
                    Attacker = lump.Unit, Target = player.Unit, BaseDamage = 6f, AttackId = boot.Combat.Context.NextAttackId(),
                });
            }

            // 让形变动画走完:泥团拍扁、单位捏小,回弹计时(2.5 秒)还没到,层数保持。
            for (var frame = 0; frame < 110; frame++)
            {
                world.Tick(1f / 60f);
                yield return null;
            }

            PoseCamera(boot, room, player, template.ViewMode);
            var settle = Time.time + 0.2f;
            while (Time.time < settle)
            {
                yield return null;
            }
        }

        private static void PoseCamera(GameBootstrap boot, Room room, PlayerCharacter player, ViewModeId mode)
        {
            var camera = boot.MainCamera;
            var facing = Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward;
            camera.orthographic = false;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 500f;
            if (mode == ViewModeId.FirstPerson)
            {
                // 第一人称:眼位略高于角色头顶,朝出生朝向看进房间。
                camera.transform.SetPositionAndRotation(
                    room.PlayerSpawn + facing * 0.35f + Vector3.up * 1.62f,
                    Quaternion.LookRotation(facing, Vector3.up));
                camera.fieldOfView = 60f;
            }
            else
            {
                // 越肩:角色后上方,看向房间深处的泥团敌人;出生点离围墙太近时把机位夹进房间内,
                // 否则相机沉进外墙、整幅画面只剩一面墙皮。
                var camPos = room.PlayerSpawn - facing * 5.5f + Vector3.up * 3.1f;
                var lo = room.Bounds.min + Vector3.one * 0.8f;
                var hi = room.Bounds.max - Vector3.one * 0.8f;
                camPos = new Vector3(
                    Mathf.Clamp(camPos.x, lo.x, hi.x),
                    Mathf.Clamp(camPos.y, lo.y, hi.y),
                    Mathf.Clamp(camPos.z, lo.z, hi.z));
                camera.transform.SetPositionAndRotation(
                    camPos,
                    Quaternion.LookRotation((room.PlayerSpawn + facing * 8f + Vector3.up * 0.9f) - camPos, Vector3.up));
                camera.fieldOfView = 42f;
            }
        }
    }
}
