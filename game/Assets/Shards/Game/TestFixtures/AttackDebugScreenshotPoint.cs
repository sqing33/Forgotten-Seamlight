using System.Collections;
using Shards.Core.Combat;
using Shards.Game.Player;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.TestFixtures
{
    /// <summary>
    /// 【测试夹具】判定调试显示的截图场景点(design.md D8、D21):占位角色拿着测试武器挥出一击,
    /// 停在生效窗口里,调试显示打开——用来读图确认判定形状的轮廓画在了该在的地方。
    /// 阶段条是即时界面,不在镜头渲染的画面里,所以截图里只有形状。
    /// </summary>
    public sealed class AttackDebugScreenshotPoint : IScreenshotPoint
    {
        private static readonly Color Sky = new Color(0.62f, 0.78f, 0.92f);

        public string Id => "debug-attack-shape";

        public string Description => "判定调试显示:测试武器的扇形判定停在生效窗口里,面前有一个靶子。";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterPoint() => ScreenshotPoints.Register(new AttackDebugScreenshotPoint());

        public IEnumerator Setup(ScreenshotContext context)
        {
            var bootstrap = context.Bootstrap;
            var arena = TestArena.Build(interactions: bootstrap.Interactions);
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
                arena.PlayerSpawn,
                0f);

            context.Camera.clearFlags = CameraClearFlags.SolidColor;
            context.Camera.backgroundColor = Sky;
            bootstrap.Views.Enter(ViewModeId.OverTheShoulder, new ViewModeContext
            {
                Subject = player,
                RoomBounds = arena.Bounds,
                FloorHeight = arena.FloorHeight,
            });
            bootstrap.Views.SetLook(0f, 28f);
            TestDummy.Create(bootstrap.Combat, arena.PlayerSpawn + Vector3.forward * 1.8f);
            player.Weapons.Give(TestWeapons.CreateBlade());
            bootstrap.AttackDebug.Visible = true;

            // 等角色落地、镜头收敛。
            var until = Time.time + 1.5f;
            while (Time.time < until)
            {
                yield return null;
            }

            // 挥一击,走到生效窗口就把时间停住。
            player.Weapons.PressPrimary();
            var attack = player.Weapons.CurrentAttack;
            while (attack != null && attack.IsRunning && attack.Phase != AttackPhase.Active)
            {
                yield return null;
            }

            bootstrap.TimeControl.RequestPause("screenshot");
            yield return null;
        }
    }
}
