using System.Collections;
using NUnit.Framework;
using Shards.Game.Movement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.3:跳跃与空中方向控制,是否可用由活动空间约束决定。对应 player-character 规格"跳跃"。
    /// </summary>
    public sealed class PlayerJumpTests : GameplayTestBase
    {
        /// <summary>player-character"跳跃"/场景"三维档位下跳跃":角色跳起,并可以在空中调整水平方向。</summary>
        [UnityTest]
        public IEnumerator Jump_InThreeDimensionalSpace_RisesAndCanSteerInAir()
        {
            var view = SpawnPlayerWithFixedCamera(0f);
            yield return WaitUntilGrounded();
            var jumps = 0;
            Player.Motor.Jumped += () => jumps++;
            var ground = Player.Position.y;
            var right = Planar(view.Camera.transform.right).normalized;
            var jumpConfig = Player.Config.Jump;
            Assert.That(jumpConfig.AirControl, Is.GreaterThan(0f), "配置里应该保留空中的方向控制。");

            // 原地起跳。
            yield return Tap(Keyboard.spaceKey);
            Assert.That(jumps, Is.EqualTo(1), "按跳跃键应该起跳一次。");
            Assert.That(Player.Motor.IsGrounded, Is.False);

            // 空中才按方向键:落地前水平速度和位置都朝那个方向改变。
            var takeoff = Player.Position;
            Press(Keyboard.dKey);
            var apex = ground;
            var airborneFrames = 0;
            var steeredSpeedInAir = 0f;
            while (!Player.Motor.IsGrounded && airborneFrames < 240)
            {
                yield return null;
                airborneFrames++;
                apex = Mathf.Max(apex, Player.Position.y);
                if (!Player.Motor.IsGrounded)
                {
                    steeredSpeedInAir = Mathf.Max(steeredSpeedInAir, Vector3.Dot(Player.Motor.Velocity, right));
                }
            }

            Release(Keyboard.dKey);
            Assert.That(Player.Motor.IsGrounded, Is.True, "角色应该落回地面。");
            Assert.That(apex - ground, Is.EqualTo(jumpConfig.JumpHeight).Within(0.05f), "跳跃高度应该等于配置值。");
            Assert.That(steeredSpeedInAir, Is.GreaterThan(1f), "空中按方向键应该改变水平速度。");
            Assert.That(Vector3.Dot(Player.Position - takeoff, right), Is.GreaterThan(0.5f), "落点应该朝空中调整的方向偏移。");

            // 空中再按跳跃键不会二段跳。
            yield return WaitFrames(5);
            yield return Tap(Keyboard.spaceKey);
            yield return Tap(Keyboard.spaceKey);
            Assert.That(jumps, Is.EqualTo(2), "空中再按跳跃键不应该再次起跳。");
            yield return WaitUntilGrounded();
        }

        /// <summary>空中可以改变已有的水平方向:带着前进速度起跳,空中改按后退,落地前前进速度明显下降。</summary>
        [UnityTest]
        public IEnumerator Jump_AirControl_CanReverseHorizontalDirectionBeforeLanding()
        {
            var view = SpawnPlayerWithFixedCamera(0f);
            yield return WaitUntilGrounded();
            var forward = Planar(view.Camera.transform.forward).normalized;
            var speed = Player.Config.Movement.MoveSpeed;

            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.3f);
            Press(Keyboard.spaceKey);
            yield return null;
            yield return null;
            Release(Keyboard.spaceKey);
            Assert.That(Player.Motor.IsGrounded, Is.False);
            Assert.That(Vector3.Dot(Player.Motor.Velocity, forward), Is.EqualTo(speed).Within(0.1f));

            Release(Keyboard.wKey);
            Press(Keyboard.sKey);
            var minForwardSpeed = speed;
            for (var i = 0; i < 240 && !Player.Motor.IsGrounded; i++)
            {
                yield return null;
                if (!Player.Motor.IsGrounded)
                {
                    minForwardSpeed = Mathf.Min(minForwardSpeed, Vector3.Dot(Player.Motor.Velocity, forward));
                }
            }

            Release(Keyboard.sKey);
            Assert.That(minForwardSpeed, Is.LessThan(0f), "空中改按相反方向,落地前应该已经掉头。");
        }

        /// <summary>player-character"跳跃"/场景"跳上平台":朝一个低于跳跃高度的平台跳跃,角色落在平台上。</summary>
        [UnityTest]
        public IEnumerator Jump_TowardsPlatformLowerThanJumpHeight_LandsOnThePlatform()
        {
            var layout = Arena.Layout;
            Assert.That(layout.PlatformHeight, Is.LessThan(Bootstrap.Tuning.Player.Jump.JumpHeight), "夹具里的平台必须低于跳跃高度。");
            Assert.That(layout.PlatformHeight, Is.GreaterThan(Bootstrap.Tuning.Player.Body.StepOffset), "平台必须高到迈不上去,只能跳。");

            // 站在平台南侧,面朝平台(+Z)。
            var nearEdgeZ = layout.PlatformCenter.z - layout.PlatformSize.y * 0.5f;
            var start = new Vector3(layout.PlatformCenter.x, Arena.FloorHeight, nearEdgeZ - 1.6f);
            SpawnPlayerWithFixedCamera(0f, start);
            yield return WaitUntilGrounded();

            // 不跳只走:被平台挡住,留在地面上。
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(1f);
            Assert.That(Player.Position.y, Is.EqualTo(Arena.FloorHeight).Within(0.1f), "不跳的话走不上平台。");
            Assert.That(Player.Position.z, Is.LessThan(nearEdgeZ), "不跳的话会被平台挡在外面。");
            Release(Keyboard.wKey);
            yield return WaitFrames(5);

            // 退回去,朝平台边走边跳。
            Player.Teleport(start);
            yield return WaitUntilGrounded();
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.1f);
            Press(Keyboard.spaceKey);
            yield return null;
            yield return null;
            Release(Keyboard.spaceKey);
            Assert.That(Player.Motor.IsGrounded, Is.False, "应该已经起跳。");
            for (var i = 0; i < 240 && !Player.Motor.IsGrounded; i++)
            {
                yield return null;
            }

            Release(Keyboard.wKey);
            yield return WaitFrames(20);

            Assert.That(Player.Motor.IsGrounded, Is.True);
            Assert.That(Player.Position.y, Is.EqualTo(Arena.PlatformTop).Within(0.1f), "角色应该落在平台的上表面。");
            var onPlatform = Arena.Platform.bounds;
            Assert.That(Player.Position.x, Is.InRange(onPlatform.min.x, onPlatform.max.x));
            Assert.That(Player.Position.z, Is.InRange(onPlatform.min.z, onPlatform.max.z));
        }

        /// <summary>任务 6.3:跳跃是否可用由活动空间约束决定——活动空间没有高度时,跳跃键不产生任何动作。</summary>
        [UnityTest]
        public IEnumerator Jump_Availability_IsDecidedByTheMovementSpace()
        {
            SpawnPlayerWithFixedCamera(0f);
            yield return WaitUntilGrounded();
            var jumps = 0;
            Player.Motor.Jumped += () => jumps++;

            Bootstrap.Displacement.Space = new FlatSpace(Arena.FloorHeight);
            yield return null;
            var before = Player.Position;
            yield return Tap(Keyboard.spaceKey);
            yield return WaitFrames(20);
            Assert.That(jumps, Is.Zero, "活动空间没有高度时不能跳。");
            Assert.That(Player.Position.y, Is.EqualTo(before.y).Within(1e-4f));
            Assert.That(Player.Motor.VerticalVelocity, Is.Zero);
            Assert.That(Planar(Player.Position - before).magnitude, Is.LessThan(1e-4f), "跳跃键也不应该触发别的位移。");

            // 换回完整三维的活动空间,同一个键又能跳了。
            Bootstrap.Displacement.Space = FreeMovementSpace.Instance;
            yield return WaitUntilGrounded();
            yield return Tap(Keyboard.spaceKey);
            Assert.That(jumps, Is.EqualTo(1));
            yield return WaitUntilGrounded();
        }

        /// <summary>测试用的"没有高度"的活动空间;真正的水平面约束在任务 7.4 实现。</summary>
        private sealed class FlatSpace : IMovementSpace
        {
            private readonly float _height;

            public FlatSpace(float height) => _height = height;

            public bool AllowsVerticalMotion => false;

            public Vector3 ConstrainDisplacement(Vector3 position, Vector3 displacement)
            {
                displacement.y = 0f;
                return displacement;
            }

            public Vector3 ConstrainPosition(Vector3 position, float heightAbovePlane)
            {
                position.y = _height + heightAbovePlane;
                return position;
            }
        }
    }
}
