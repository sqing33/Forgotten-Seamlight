using System;
using System.Collections;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Screenshots;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 剪纸世界的实拍场景点(design.D21):每张纸景房搭好、挂上分层规则与布景、
    /// 放好玩家与分布在纸层上的纸梭,等镜头装置落位后由截图流程取 1920×1080 的画面。
    /// 场景点 id 以 papercut- 开头,不与布局标记图(room-)冲突。
    /// </summary>
    public static class PaperCutScreenshotPoints
    {
        // 展示落点按模板的基础尺寸(×1)登记，搭房时按 room.ScaleFactor 等比换算，
        // 放大 ×5 后纸梭仍落在各自纸层的同一相对位置上。
        private static readonly Vector3[] FoldgateShowcase =
        {
            new Vector3(5f, 0f, -12.5f), new Vector3(8f, 0f, 2f), new Vector3(8f, 0f, 11f),
        };

        private static readonly Vector3[] KitemarshShowcase =
        {
            new Vector3(-11f, 0f, 2f), new Vector3(8f, 0f, 6f), new Vector3(-12f, 0f, -8f),
        };

        private static readonly Vector3[] ScissorsShowcase =
        {
            new Vector3(-10.5f, 0f, 0f), new Vector3(-3f, 0f, 2f), new Vector3(9f, 0f, -5f),
        };

        private static readonly Vector3[] KitefieldShowcase =
        {
            new Vector3(-13f, 0f, -8f), new Vector3(-8f, 0f, 4f), new Vector3(6f, 0f, 4f),
        };

        /// <summary>某模板的基础尺度展示落点(相对房间原点的水平偏移，高度为 0)；未知模板返回空数组。</summary>
        public static Vector3[] ShowcaseFor(string templateId)
        {
            switch (templateId)
            {
                case "papercut.ots.combat.foldgate": return FoldgateShowcase;
                case "papercut.ots.combat.kitemarsh": return KitemarshShowcase;
                case "papercut.td2d.combat.scissors": return ScissorsShowcase;
                case "papercut.td2d.combat.kitefield": return KitefieldShowcase;
                default: return Array.Empty<Vector3>();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            ScreenshotPoints.Register(new PaperCutRoomPoint("papercut-ots-foldgate", "papercut.ots.combat.foldgate",
                "三层折纸屏(越肩):南黄、中绿、北紫三张纸,折线纸门与中层纸台,纸梭分布在三张纸上。",
                FoldgateShowcase));
            ScreenshotPoints.Register(new PaperCutRoomPoint("papercut-ots-kitemarsh", "papercut.ots.combat.kitemarsh",
                "纸鸢泽(越肩):底层大厅、东北与西南两块岛纸,纸门与坡道纸台。",
                KitemarshShowcase));
            ScreenshotPoints.Register(new PaperCutRoomPoint("papercut-td2d-scissors", "papercut.td2d.combat.scissors",
                "三道剪刀裁(2D 俯视):西中东三条竖纸,错开的纸门与纸窗棂掩体。",
                ScissorsShowcase));
            ScreenshotPoints.Register(new PaperCutRoomPoint("papercut-td2d-kitefield", "papercut.td2d.combat.kitefield",
                "纸鸢畑(2D 俯视):南场大纸,北场被走廊分成西北、东北两张纸。",
                KitefieldShowcase));
        }

        private sealed class PaperCutRoomPoint : IScreenshotPoint
        {
            private readonly string _id;
            private readonly string _templateId;
            private readonly string _description;
            private readonly Vector3[] _showcase;
            private PaperCutWorld _world;

            public PaperCutRoomPoint(string id, string templateId, string description, Vector3[] showcase)
            {
                _id = id;
                _templateId = templateId;
                _description = description;
                _showcase = showcase;
            }

            public string Id => _id;

            public string Description => _description;

            public IEnumerator Setup(ScreenshotContext context)
            {
                var boot = context.Bootstrap ?? throw new InvalidOperationException("截图上下文缺少启动对象。");
                boot.Ui.CloseAllModals();
                context.Camera.aspect = 16f / 9f;

                var template = boot.RoomTemplates.Find(_templateId)
                    ?? throw new InvalidOperationException($"模板来源里没有 {_templateId}。");
                var room = template.Build(new RoomBuildContext
                {
                    Config = boot.Tuning.Rooms,
                    Style = slot => boot.Rendering.Style.GetMaterial(SlotOf(slot)),
                });
                var issues = RoomValidator.Validate(room, boot.Tuning.Rooms);
                if (issues.Count != 0)
                {
                    throw new Shards.Core.Data.ContentValidationException(issues);
                }

                boot.Rendering.Style.ApplyEnvironment(boot.MainCamera);
                _world = new PaperCutWorld(boot, room);
                boot.Enemies.BindRoom(room);

                var player = PlayerFactory.Create(new PlayerDependencies
                {
                    Config = boot.Tuning.Player,
                    Combat = boot.Combat,
                    Displacement = boot.Displacement,
                    Input = boot.Input,
                    Interactions = boot.Interactions,
                    View = boot.Views,
                }, room.PlayerSpawn, room.PlayerSpawnYaw);
                player.Weapons.Give("weapon.rifle");
                boot.Views.Enter(room.ViewMode, room.CreateViewContext(player));

                var roomScale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
                foreach (var spot in _showcase)
                {
                    boot.Enemies.Spawn("enemy.paper_shuttle", room.Origin + new Vector3(spot.x * roomScale, spot.y, spot.z * roomScale));
                }

                // 先让镜头装置落位。
                for (var frame = 0; frame < 60; frame++)
                {
                    _world.Tick(Time.deltaTime);
                    yield return null;
                }

                // 确定性预警:给最近的一只纸梭手工挂一枚近战起手标记(与 EnemyActor 起手同口径),
                // 再 Hold 十帧让箭纹进度渲染,实拍稳定看得见预警,不赌 AI 起手时机。
                EnemyActor near = null;
                foreach (var actor in boot.Enemies.Enemies)
                {
                    if (actor != null && !actor.IsDead)
                    {
                        near = actor;
                        break;
                    }
                }

                if (near != null)
                {
                    var toPlayer = room.PlayerSpawn - near.Position;
                    var planar = new Vector3(toPlayer.x, 0f, toPlayer.z);
                    if (planar.sqrMagnitude < 1e-4f)
                    {
                        planar = Vector3.forward;
                    }
                    planar.Normalize();
                    var attack = near.Def.Attacks[0];
                    var warnings = boot.Enemies.Warnings;
                    var windup = Mathf.Max(attack.Timeline.Windup, warnings.MinimumDuration);
                    var request = EnemyAttackGeometry.BuildWarning(attack, near.Actor, near.Position, planar, boot.Enemies.Config.AimHeight, windup);
                    warnings.Show(request);
                }

                for (var frame = 0; frame < 10; frame++)
                {
                    _world.Tick(Time.deltaTime);
                    yield return null;
                }

                for (var frame = 0; frame < 6; frame++)
                {
                    _world.Tick(Time.deltaTime);
                    yield return null;
                }
            }

            private static bool WarningActive(GameBootstrap boot)
            {
                foreach (var actor in boot.Enemies.Enemies)
                {
                    if (actor != null && actor.CurrentWarning != null)
                    {
                        return true;
                    }
                }
                return false;
            }

            private static StyleSlot SlotOf(string slot)
            {
                return slot switch
                {
                    RoomStyleSlots.Ground => StyleSlot.Ground,
                    RoomStyleSlots.Wall => StyleSlot.Wall,
                    RoomStyleSlots.Cover => StyleSlot.Wood,
                    RoomStyleSlots.Platform => StyleSlot.Platform,
                    _ => StyleSlot.Prop,
                };
            }
        }
    }
}
