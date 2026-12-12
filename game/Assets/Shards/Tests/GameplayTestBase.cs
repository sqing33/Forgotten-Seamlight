using System.Collections;
using NUnit.Framework;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>
    /// 需要一个可操作角色的 PlayMode 测试的底座:在模拟输入的基础上搭好测试场地,并提供生成玩家的方法。
    /// </summary>
    public abstract class GameplayTestBase : SimulatedInputTestBase
    {
        protected TestArena Arena { get; private set; }

        protected PlayerCharacter Player { get; private set; }

        protected override IEnumerator OnSceneReady()
        {
            Arena = TestArena.Build(interactions: Bootstrap.Interactions);
            // 批处理模式没有游戏窗口,镜头的宽高比不确定;固定成目标分辨率 1920×1080 的比例,
            // 与画面范围有关的断言(角色是否在画面内、俯视镜头是否越出房间)才有意义。
            Bootstrap.MainCamera.aspect = 16f / 9f;
            GameInput.SetMode(InputMode.Gameplay);
            yield return null;
        }

        /// <summary>在测试场地里生成玩家(默认在场地的出生点,面朝 +Z)。</summary>
        protected PlayerCharacter SpawnPlayer(IGameplayView view = null, Vector3? position = null, float yawDegrees = 0f)
        {
            Player = PlayerFactory.Create(
                new PlayerDependencies
                {
                    Config = Bootstrap.Tuning.Player,
                    Input = GameInput,
                    Displacement = Bootstrap.Displacement,
                    Interactions = Bootstrap.Interactions,
                    View = view,
                },
                position ?? Arena.PlayerSpawn,
                yawDegrees);
            return Player;
        }

        /// <summary>
        /// 生成玩家并配一台临时的固定镜头(任务 6.2)。镜头在角色后上方,水平朝向是 <paramref name="cameraYawDegrees"/>。
        /// </summary>
        protected FixedCameraView SpawnPlayerWithFixedCamera(float cameraYawDegrees = 0f, Vector3? position = null)
        {
            var spawn = position ?? Arena.PlayerSpawn;
            var back = Quaternion.Euler(0f, cameraYawDegrees, 0f) * Vector3.back;
            var view = new FixedCameraView(
                Bootstrap.MainCamera,
                spawn + back * 10f + Vector3.up * 8f,
                spawn + Vector3.up,
                () => Player.AimOrigin);
            SpawnPlayer(view, spawn, cameraYawDegrees);
            return view;
        }

        protected ViewModeController Views => Bootstrap.Views;

        /// <summary>把测试场地当作一个房间交给视角档位。</summary>
        protected ViewModeContext ArenaContext()
        {
            return new ViewModeContext { Subject = Player, RoomBounds = Arena.Bounds, FloorHeight = Arena.FloorHeight };
        }

        /// <summary>生成玩家并进入一个视角档位,等角色落地、镜头稳定。</summary>
        protected IEnumerator SpawnPlayerInView(ViewModeId mode, Vector3? position = null, float yawDegrees = 0f)
        {
            SpawnPlayer(Views, position, yawDegrees);
            Views.Enter(mode, ArenaContext());
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);
        }

        /// <summary>等镜头的跟随阻尼收敛所需的帧数。</summary>
        protected const int CameraSettleFrames = 45;

        /// <summary>等角色落稳在地面上。</summary>
        protected IEnumerator WaitUntilGrounded(int maxFrames = 120)
        {
            for (var i = 0; i < maxFrames && !Player.Motor.IsGrounded; i++)
            {
                yield return null;
            }

            Assert.That(Player.Motor.IsGrounded, Is.True, "角色没有落到地面上。");
            yield return null;
        }

        protected static Vector3 Planar(Vector3 value) => new Vector3(value.x, 0f, value.z);

        protected float PlanarSpeed => Planar(Player.Motor.Velocity).magnitude;
    }
}
