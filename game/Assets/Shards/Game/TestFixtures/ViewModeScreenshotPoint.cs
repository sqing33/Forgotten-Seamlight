using System;
using System.Collections;
using Shards.Game.Player;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.TestFixtures
{
    /// <summary>
    /// 【测试夹具】视角档位的截图场景点(design.md D21):在测试场地里放一个占位角色,进入某个档位,
    /// 摆好视线后截图,用来读图验收镜头装置的画面(任务 7.2、7.3)。
    /// </summary>
    public sealed class ViewModeScreenshotPoint : IScreenshotPoint
    {
        private static readonly Color Sky = new Color(0.62f, 0.78f, 0.92f);

        private readonly ViewModeId _mode;
        private readonly Func<TestArena, PlayerConfig, Pose> _placement;
        private readonly float _pitch;

        /// <param name="placement">角色站在哪、面朝哪(只用位置和水平朝向)。</param>
        /// <param name="pitch">视线的俯仰角(度,正值向下看);不随鼠标转动的档位忽略它。</param>
        public ViewModeScreenshotPoint(string id, string description, ViewModeId mode, Func<TestArena, PlayerConfig, Pose> placement, float pitch)
        {
            Id = id;
            Description = description;
            _mode = mode;
            _placement = placement;
            _pitch = pitch;
        }

        public string Id { get; }

        public string Description { get; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterPoints()
        {
            ScreenshotPoints.Register(new ViewModeScreenshotPoint(
                "view-ots-wall",
                "越肩第三人称:角色背靠南墙,镜头避让墙体后的画面。",
                ViewModeId.OverTheShoulder,
                (arena, player) => new Pose(
                    new Vector3(0f, arena.FloorHeight, arena.SouthWallInnerZ + player.Body.Radius + 0.1f),
                    Quaternion.identity),
                10f));

            ScreenshotPoints.Register(new ViewModeScreenshotPoint(
                "view-ots",
                "越肩第三人称:角色在场地中间,镜头在右肩后方。",
                ViewModeId.OverTheShoulder,
                (arena, player) => new Pose(arena.PlayerSpawn, Quaternion.Euler(0f, 25f, 0f)),
                10f));

            ScreenshotPoints.Register(new ViewModeScreenshotPoint(
                "view-first-person",
                "第一人称:身体不渲染,手持武器挂在视图锚点上。",
                ViewModeId.FirstPerson,
                (arena, player) => new Pose(arena.PlayerSpawn, Quaternion.Euler(0f, 25f, 0f)),
                6f));

            ScreenshotPoints.Register(new ViewModeScreenshotPoint(
                "view-topdown-2d",
                "2D 俯视:正上方的正交镜头。",
                ViewModeId.TopDown2D,
                (arena, player) => new Pose(arena.PlayerSpawn, Quaternion.Euler(0f, 25f, 0f)),
                0f));

            ScreenshotPoints.Register(new ViewModeScreenshotPoint(
                "view-topdown-3d",
                "俯视 3D:固定角度的高位透视镜头。",
                ViewModeId.TopDown3D,
                (arena, player) => new Pose(arena.PlayerSpawn, Quaternion.Euler(0f, 25f, 0f)),
                0f));

            ScreenshotPoints.Register(new ViewModeScreenshotPoint(
                "view-side-scroll-25d",
                "2.5D 横版:侧向透视镜头,有限纵深带。",
                ViewModeId.SideScroll25D,
                (arena, player) => new Pose(new Vector3(0f, arena.FloorHeight, arena.Bounds.center.z), Quaternion.identity),
                0f));

            ScreenshotPoints.Register(new ViewModeScreenshotPoint(
                "view-side-scroll-2d",
                "2D 横版:侧向正交镜头,单一竖直平面。",
                ViewModeId.SideScroll2D,
                (arena, player) => new Pose(new Vector3(0f, arena.FloorHeight, arena.Bounds.center.z), Quaternion.identity),
                0f));
        }

        public IEnumerator Setup(ScreenshotContext context)
        {
            var bootstrap = context.Bootstrap;
            var arena = TestArena.Build(interactions: bootstrap.Interactions);
            var pose = _placement(arena, bootstrap.Tuning.Player);
            var yaw = pose.rotation.eulerAngles.y;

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
                pose.position,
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

            // 等角色落地、镜头的跟随与避让收敛。输入停在界面模式,所以画面不受开发机上真实键鼠的影响。
            var until = Time.time + 1.5f;
            while (Time.time < until)
            {
                yield return null;
            }
        }
    }
}
