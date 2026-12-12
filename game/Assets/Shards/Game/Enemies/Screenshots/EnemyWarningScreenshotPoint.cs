using System.Collections;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Player;
using Shards.Game.Screenshots;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Enemies.Screenshots
{
    /// <summary>
    /// 【截图场景点】任务 9.2 的验收:三个档位各截一张预警图,由 agent 读图确认可见。
    /// 在测试场地里放一个角色、两个敌人轮廓和三条不同形状的预警(扇形带不可弹反标识、线形、圆形),
    /// 让预警推进到自己涂满之前的样子再截图。批处理用法见 <c>tools/unity.ps1 screenshot -Shot enemy-warning-ots</c>。
    /// </summary>
    public sealed class EnemyWarningScreenshotPoint : IScreenshotPoint
    {
        private static readonly Color Sky = new Color(0.62f, 0.78f, 0.92f);
        private const float WarningDuration = 3f;
        private const float SettleSeconds = 1.2f;

        private readonly ViewModeId _mode;
        private readonly float _pitch;

        public EnemyWarningScreenshotPoint(string id, string description, ViewModeId mode, float pitch)
        {
            Id = id;
            Description = description;
            _mode = mode;
            _pitch = pitch;
        }

        public string Id { get; }

        public string Description { get; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterPoints()
        {
            ScreenshotPoints.Register(new EnemyWarningScreenshotPoint(
                "enemy-warning-ots",
                "任务 9.2:越肩第三人称下的扇形、线形、圆形预警与不可弹反标识。",
                ViewModeId.OverTheShoulder,
                20f));
            ScreenshotPoints.Register(new EnemyWarningScreenshotPoint(
                "enemy-warning-first-person",
                "任务 9.2:第一人称下的扇形、线形、圆形预警与不可弹反标识。",
                ViewModeId.FirstPerson,
                14f));
            ScreenshotPoints.Register(new EnemyWarningScreenshotPoint(
                "enemy-warning-topdown-2d",
                "任务 9.2:2D 俯视下的扇形、线形、圆形预警与不可弹反标识。",
                ViewModeId.TopDown2D,
                0f));
        }

        public IEnumerator Setup(ScreenshotContext context)
        {
            var bootstrap = context.Bootstrap;
            var arena = TestArena.Build(interactions: bootstrap.Interactions);
            var yaw = 0f;
            var spawn = arena.PlayerSpawn;

            var player = PlayerFactory.Create(
                new PlayerDependencies
                {
                    Config = bootstrap.Tuning.Player,
                    Input = bootstrap.Input,
                    Displacement = bootstrap.Displacement,
                    Combat = bootstrap.Combat,
                    Interactions = bootstrap.Interactions,
                    View = bootstrap.Views,
                },
                spawn,
                yaw);

            context.Camera.clearFlags = CameraClearFlags.SolidColor;
            context.Camera.backgroundColor = Sky;
            bootstrap.Views.Enter(_mode, new ViewModeContext
            {
                Subject = player,
                RoomBounds = arena.Bounds,
                FloorHeight = arena.FloorHeight,
            });
            bootstrap.Views.SetLook(yaw, _pitch);

            var floor = arena.FloorHeight;
            var forward = Vector3.forward;
            var right = Vector3.right;

            // 两个敌人的轮廓:矮壮的追击者与高瘦的射手,在预警旁边作为参照。
            var director = EnemyCombatDirector.Create(
                bootstrap.transform,
                bootstrap.Combat,
                bootstrap.Displacement,
                bootstrap.Projectiles,
                bootstrap.Rendering.Readability,
                context.Camera);
            director.Spawn("enemy.chaser", spawn + forward * 5.4f + right * 2.4f);
            director.Spawn("enemy.shooter", spawn + forward * 8.6f - right * 2.4f);

            // 四条手工预警(不依赖 AI 的出手时机),覆盖圆、扇形、矩形、线与不可弹反标识。
            director.Warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Sector,
                Position = spawn + forward * 2.6f,
                Direction = forward,
                Radius = 3f,
                Angle = 110f,
                Duration = WarningDuration,
                Parryable = false,
                Delivery = EnemyWarningDelivery.Melee,
            });
            director.Warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Box,
                Position = spawn + forward * 3.4f - right * 2.2f,
                Direction = forward,
                Length = 3f,
                Width = 1.4f,
                Duration = WarningDuration,
                Parryable = true,
                Delivery = EnemyWarningDelivery.Melee,
            });
            director.Warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Line,
                Position = spawn + forward * 8.2f + right * 1.4f,
                Direction = forward,
                Length = 10f,
                Width = 0.5f,
                Duration = WarningDuration,
                Parryable = true,
                Delivery = EnemyWarningDelivery.Ranged,
            });
            director.Warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Circle,
                Position = spawn + forward * 4.2f + right * 2.4f,
                Direction = forward,
                Radius = 1.8f,
                Duration = WarningDuration,
                Parryable = true,
                Delivery = EnemyWarningDelivery.Area,
            });

            // 等角色落地、镜头收敛、预警推进到一半多一点(还没涂满,也不至于刚出现)。
            var until = Time.time + SettleSeconds;
            while (Time.time < until)
            {
                yield return null;
            }
        }
    }
}
