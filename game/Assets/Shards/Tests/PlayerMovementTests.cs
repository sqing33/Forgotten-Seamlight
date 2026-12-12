using System.Collections;
using NUnit.Framework;
using Shards.Game.Movement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.2:角色位移入口与玩家移动(相对镜头、即时响应、松手在半个身位内停下、执行攻击时减速),
    /// 用一台临时的固定镜头。对应 player-character 规格"移动"。
    /// </summary>
    public sealed class PlayerMovementTests : GameplayTestBase
    {
        private const float CameraYaw = 35f;

        /// <summary>player-character"移动"/场景"相对镜头移动":按前进键,角色朝镜头正对的方向前进。</summary>
        [UnityTest]
        public IEnumerator Movement_RelativeToCamera_ForwardKeyMovesAlongCameraFacing()
        {
            var view = SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var cameraForward = Planar(view.Camera.transform.forward).normalized;
            var cameraRight = Planar(view.Camera.transform.right).normalized;

            yield return AssertKeyMovesAlong(Keyboard.wKey, cameraForward, "前进键应该让角色远离镜头(朝镜头正对的方向)。");
            yield return AssertKeyMovesAlong(Keyboard.sKey, -cameraForward, "后退键应该让角色朝镜头走来。");
            yield return AssertKeyMovesAlong(Keyboard.dKey, cameraRight, "右键应该让角色朝画面右侧移动。");
            yield return AssertKeyMovesAlong(Keyboard.aKey, -cameraRight, "左键应该让角色朝画面左侧移动。");
        }

        /// <summary>player-character"移动"/场景"松手即停":松开所有方向键后,在不到半个身位的距离内停下。</summary>
        [UnityTest]
        public IEnumerator Movement_ReleasingAllKeys_StopsWithinHalfABodyLength()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var movement = Player.Config.Movement;
            var halfBodyLength = Player.Config.Body.BodyLength * 0.5f;

            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.6f);
            Assert.That(PlanarSpeed, Is.EqualTo(movement.MoveSpeed).Within(0.05f), "松手前应该已经达到全速。");

            // 松手在下一帧的输入更新里生效,所以从这一刻的位置开始量滑行距离。
            var releasedAt = Player.Position;
            Release(Keyboard.wKey);
            var frames = 0;
            do
            {
                yield return null;
                frames++;
            }
            while (PlanarSpeed > 0f && frames < 120);

            var slide = Planar(Player.Position - releasedAt).magnitude;
            Debug.Log($"[Shards][Test] 全速 {movement.MoveSpeed} 米/秒时松手后的滑行距离:{slide:F3} 米,用了 {frames} 帧;半个身位是 {halfBodyLength:F3} 米。");
            Assert.That(PlanarSpeed, Is.Zero, "松手后角色应该完全停下。");
            Assert.That(slide, Is.LessThan(halfBodyLength), "松手后的滑行距离必须小于半个身位。");
            Assert.That(slide, Is.LessThanOrEqualTo(movement.StopDistance + 1e-3f), "滑行距离不应超过配置的停止距离。");

            // 停下之后不再移动。
            var stoppedAt = Player.Position;
            yield return WaitFrames(30);
            Assert.That(Planar(Player.Position - stoppedAt).magnitude, Is.LessThan(1e-4f));
        }

        /// <summary>player-character"移动":移动对输入即时响应。</summary>
        [UnityTest]
        public IEnumerator Movement_RespondsToInputImmediately()
        {
            var view = SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var movement = Player.Config.Movement;
            var forward = Planar(view.Camera.transform.forward).normalized;

            Press(Keyboard.wKey);
            yield return null;
            yield return null;
            Assert.That(Vector3.Dot(Player.Motor.Velocity, forward), Is.GreaterThan(0f), "按下后的第一帧就应该开始移动。");

            yield return WaitGameSeconds(movement.AccelerationTime + FrameSeconds);
            Assert.That(PlanarSpeed, Is.EqualTo(movement.MoveSpeed).Within(0.05f), "应该在配置的加速时间内达到全速。");

            // 反向:很快就朝相反方向全速移动。
            Release(Keyboard.wKey);
            Press(Keyboard.sKey);
            yield return WaitGameSeconds(movement.AccelerationTime * 2f + FrameSeconds * 2f);
            Assert.That(Vector3.Dot(Player.Motor.Velocity, -forward), Is.EqualTo(movement.MoveSpeed).Within(0.05f));
            Release(Keyboard.sKey);
        }

        /// <summary>斜向移动不比直线快。</summary>
        [UnityTest]
        public IEnumerator Movement_DiagonalInput_IsNotFasterThanStraight()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();

            Press(Keyboard.wKey);
            Press(Keyboard.dKey);
            yield return WaitGameSeconds(0.5f);
            Assert.That(PlanarSpeed, Is.EqualTo(Player.Config.Movement.MoveSpeed).Within(0.05f));
            Release(Keyboard.wKey);
            Release(Keyboard.dKey);
        }

        /// <summary>player-character"移动":执行攻击动作时移动速度降低,动作结束后恢复。</summary>
        [UnityTest]
        public IEnumerator Movement_SlowsDownWhileAttacking_AndRecoversAfterwards()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var movement = Player.Config.Movement;
            Assert.That(movement.AttackMoveSpeedMultiplier, Is.GreaterThan(0f).And.LessThan(1f));

            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.4f);
            Assert.That(PlanarSpeed, Is.EqualTo(movement.MoveSpeed).Within(0.05f));

            var attack = Player.Controller.BeginAttackSlowdown();
            yield return WaitGameSeconds(0.3f);
            Assert.That(PlanarSpeed, Is.EqualTo(movement.MoveSpeed * movement.AttackMoveSpeedMultiplier).Within(0.05f), "攻击动作期间应该减速。");

            attack.Release();
            attack.Release();
            yield return WaitGameSeconds(0.3f);
            Assert.That(PlanarSpeed, Is.EqualTo(movement.MoveSpeed).Within(0.05f), "攻击动作结束后速度应该恢复。");
            Release(Keyboard.wKey);
        }

        /// <summary>D6:玩家的位移全部经过统一的位移入口,活动空间约束在那里生效。</summary>
        [UnityTest]
        public IEnumerator Movement_PassesThroughTheDisplacementEntry()
        {
            SpawnPlayerWithFixedCamera(0f);
            yield return WaitUntilGrounded();
            var start = Player.Position;

            // 换上一个不允许沿 Z 方向移动的活动空间:前进键(+Z)不再产生位移,左右照常。
            Bootstrap.Displacement.Space = new NoDepthSpace();
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.3f);
            Release(Keyboard.wKey);
            yield return WaitFrames(10);
            Assert.That(Planar(Player.Position - start).magnitude, Is.LessThan(1e-3f), "被活动空间禁止的方向上不应该有位移。");

            Press(Keyboard.dKey);
            yield return WaitGameSeconds(0.3f);
            Release(Keyboard.dKey);
            yield return WaitFrames(10);
            Assert.That(Player.Position.x - start.x, Is.GreaterThan(1f), "没有被禁止的方向照常移动。");
            Assert.That(Mathf.Abs(Player.Position.z - start.z), Is.LessThan(1e-3f));

            // 位移入口上的修正同样作用于玩家(以后的风场走这里)。
            Bootstrap.Displacement.Space = null;
            var filter = new ScaleFilter(0f);
            Bootstrap.Displacement.AddFilter(filter);
            var before = Player.Position;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.3f);
            Assert.That(Planar(Player.Position - before).magnitude, Is.LessThan(1e-3f));
            Bootstrap.Displacement.RemoveFilter(filter);
            yield return WaitGameSeconds(0.3f);
            Assert.That(Player.Position.z - before.z, Is.GreaterThan(1f));
            Release(Keyboard.wKey);
        }

        private IEnumerator AssertKeyMovesAlong(UnityEngine.InputSystem.Controls.ButtonControl key, Vector3 expectedDirection, string message)
        {
            var start = Player.Position;
            Press(key);
            yield return WaitGameSeconds(0.4f);
            Release(key);
            yield return WaitFrames(15);

            var moved = Planar(Player.Position - start);
            Assert.That(moved.magnitude, Is.GreaterThan(1f), message);
            Assert.That(Vector3.Angle(moved, expectedDirection), Is.LessThan(1f), message);
        }

        private sealed class NoDepthSpace : IMovementSpace
        {
            public bool AllowsVerticalMotion => true;

            public Vector3 ConstrainDisplacement(Vector3 position, Vector3 displacement)
            {
                displacement.z = 0f;
                return displacement;
            }

            public Vector3 ConstrainPosition(Vector3 position, float heightAbovePlane) => position;
        }

        private sealed class ScaleFilter : IDisplacementFilter
        {
            private readonly float _scale;

            public ScaleFilter(float scale) => _scale = scale;

            public Vector3 Filter(in DisplacementRequest request, Vector3 displacement)
            {
                return new Vector3(displacement.x * _scale, displacement.y, displacement.z * _scale);
            }
        }
    }
}
