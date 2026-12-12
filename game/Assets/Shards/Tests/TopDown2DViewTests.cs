using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Game.Input;
using Shards.Game.Movement;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 7.4:2D 俯视的镜头装置(正上方正交、跟随并限制在房间内)、水平面约束(实体与投射物锁定高度、跳跃禁用)
    /// 与鼠标落点瞄准解算。对应 view-modes 规格"2D 俯视档位"。
    /// </summary>
    public sealed class TopDown2DViewTests : GameplayTestBase
    {
        private Camera Camera => Bootstrap.MainCamera;

        /// <summary>view-modes"2D 俯视档位"/场景"屏幕方向移动":按"上"方向键,角色朝屏幕上方移动。</summary>
        [UnityTest]
        public IEnumerator TopDown2D_PressingUp_MovesTheCharacterTowardsTheTopOfTheScreen()
        {
            // 镜头视野比房间小一些,这样角色走动时镜头会跟着走;这里用世界坐标换算屏幕方向。
            yield return SpawnPlayerInView(ViewModeId.TopDown2D);
            var screenUp = Planar(Camera.transform.up).normalized;
            var screenRight = Planar(Camera.transform.right).normalized;
            Assert.That(Vector3.Angle(Camera.transform.forward, Vector3.down), Is.LessThan(0.01f), "镜头应该正对地面。");

            yield return AssertKeyMovesAlong(Keyboard.wKey, screenUp, "上");
            yield return AssertKeyMovesAlong(Keyboard.sKey, -screenUp, "下");
            yield return AssertKeyMovesAlong(Keyboard.dKey, screenRight, "右");
            yield return AssertKeyMovesAlong(Keyboard.aKey, -screenRight, "左");

            // 在屏幕上也确实是朝上:镜头被房间边界夹住不动时,角色的屏幕坐标只在竖直方向增加。
            Player.Teleport(new Vector3(0f, Arena.FloorHeight, Arena.Bounds.min.z + 2f));
            yield return WaitFrames(5);
            var cameraBefore = Camera.transform.position;
            var screenBefore = Camera.WorldToViewportPoint(Player.Position);
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.3f);
            Release(Keyboard.wKey);
            yield return WaitFrames(10);
            var screenAfter = Camera.WorldToViewportPoint(Player.Position);
            Assert.That(Vector3.Distance(Camera.transform.position, cameraBefore), Is.LessThan(1e-3f), "前提:角色靠近房间边缘时镜头被边界夹住。");
            Assert.That(screenAfter.y - screenBefore.y, Is.GreaterThan(0.05f), "角色在画面上应该向上移动。");
            Assert.That(screenAfter.x, Is.EqualTo(screenBefore.x).Within(1e-3f), "角色在画面上不应该左右偏移。");
        }

        /// <summary>view-modes"2D 俯视档位"/场景"跳跃不可用":按跳跃键,角色不跳跃,也不触发其他动作。</summary>
        [UnityTest]
        public IEnumerator TopDown2D_PressingJump_DoesNotJumpOrTriggerAnythingElse()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown2D);
            Assert.That(Bootstrap.Displacement.AllowsVerticalMotion, Is.False, "2D 俯视的活动空间没有高度。");

            var jumps = 0;
            Player.Motor.Jumped += () => jumps++;
            var otherActions = new List<string>();
            foreach (var action in GameInput.GameplayMap.actions)
            {
                if (action.name != InputNames.Gameplay.Jump && action.name != InputNames.Gameplay.Point && action.name != InputNames.Gameplay.Look)
                {
                    var name = action.name;
                    action.performed += _ => otherActions.Add(name);
                }
            }

            var before = Player.Position;
            var facingBefore = Player.Facing;
            Press(Keyboard.spaceKey);
            yield return WaitFrames(10);
            Release(Keyboard.spaceKey);
            yield return WaitFrames(30);

            Assert.That(jumps, Is.Zero, "2D 俯视下跳跃键不应该让角色起跳。");
            Assert.That(Player.Position.y, Is.EqualTo(Arena.FloorHeight).Within(1e-4f), "角色不应该离开活动平面。");
            Assert.That(Vector3.Distance(Player.Position, before), Is.LessThan(1e-4f), "跳跃键不应该产生任何位移。");
            Assert.That(Player.Motor.VerticalVelocity, Is.Zero);
            Assert.That(Player.Motor.Velocity.magnitude, Is.LessThan(1e-4f));
            Assert.That(Vector3.Angle(Player.Facing, facingBefore), Is.LessThan(0.01f));
            Assert.That(otherActions, Is.Empty, "跳跃键不应该触发别的动作。");

            // 同一个角色回到三维档位后,同一个键又能跳:是否可用完全取决于档位的活动空间约束。
            Views.Enter(ViewModeId.OverTheShoulder, ArenaContext());
            yield return WaitUntilGrounded();
            yield return Tap(Keyboard.spaceKey);
            Assert.That(jumps, Is.EqualTo(1));
            yield return WaitUntilGrounded();
        }

        /// <summary>
        /// view-modes"2D 俯视档位"/场景"任意角度瞄准":把鼠标放在角色右上方约 30 度方向,瞄准方向就指向那里;
        /// 沿瞄准方向经位移入口射出的投射物朝该方向飞,并且不离开活动平面。
        /// </summary>
        [UnityTest]
        public IEnumerator TopDown2D_PointerAt30DegreesUpRight_AimsAndFiresInThatDirection()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown2D);
            Assert.That(Views.PointerMode, Is.EqualTo(AimPointerMode.FreePointer));
            var screenUp = Planar(Camera.transform.up).normalized;
            var screenRight = Planar(Camera.transform.right).normalized;

            // 任意角度:30 度(规格场景),再换几个象限。
            foreach (var degrees in new[] { 30f, 120f, 205f, 330f })
            {
                var radians = degrees * Mathf.Deg2Rad;
                var expected = (screenRight * Mathf.Cos(radians) + screenUp * Mathf.Sin(radians)).normalized;
                var pointerWorld = Player.AimOrigin + expected * 4f;
                Vector2 pointerScreen = Camera.WorldToScreenPoint(pointerWorld);
                Set(Mouse.position, pointerScreen);
                yield return WaitFrames(3);

                var aim = Views.Aim;
                Assert.That(Vector3.Distance(aim.Origin, Player.AimOrigin), Is.LessThan(1e-3f));
                Assert.That(Vector3.Angle(aim.Direction, expected), Is.LessThan(0.5f), $"鼠标在角色的 {degrees} 度方向时,瞄准方向应该指向那里。");
                Assert.That(aim.Direction.y, Is.Zero, "瞄准方向在活动平面内。");
                Assert.That(Vector3.Distance(aim.TargetPoint, pointerWorld), Is.LessThan(0.05f), "目标点是鼠标在活动平面上的落点。");

                // 角色的身体转向瞄准方向。
                yield return WaitFrames(20);
                Assert.That(Vector3.Angle(Player.Facing, expected), Is.LessThan(1f));
            }

            // 回到 30 度,沿瞄准方向"开一枪":投射物的每一步位移都经过位移入口。
            {
                var radians = 30f * Mathf.Deg2Rad;
                var expected = (screenRight * Mathf.Cos(radians) + screenUp * Mathf.Sin(radians)).normalized;
                Set(Mouse.position, (Vector2)Camera.WorldToScreenPoint(Player.AimOrigin + expected * 4f));
                yield return WaitFrames(3);
                var aim = Views.Aim;

                var start = aim.Origin;
                var bullet = start;
                const float speed = 20f;
                for (var step = 0; step < 30; step++)
                {
                    // 故意带一点向下的分量:活动空间约束会把它去掉。
                    var wanted = (aim.Direction + Vector3.down * 0.2f) * speed * FrameSeconds;
                    bullet += Bootstrap.Displacement.Resolve(new DisplacementRequest(DisplacementKind.Projectile, bullet, wanted, FrameSeconds));
                }

                var flown = bullet - start;
                Assert.That(flown.magnitude, Is.GreaterThan(5f));
                Assert.That(Vector3.Angle(flown, expected), Is.LessThan(0.5f), "投射物应该朝鼠标所指的 30 度方向飞出。");
                Assert.That(bullet.y, Is.EqualTo(start.y).Within(1e-4f), "投射物的高度锁定在活动平面上。");
            }
        }

        /// <summary>任务 7.4:镜头是正上方的正交镜头,跟随角色,并限制在房间内。</summary>
        [UnityTest]
        public IEnumerator TopDown2D_CameraIsOrthographicFromAbove_FollowsThePlayer_AndStaysInsideTheRoom()
        {
            // 把视野调小,让房间在两个方向上都比画面大,跟随和边界限制都看得出来。
            var config = Bootstrap.Tuning.Views.TopDown2D;
            config.OrthographicSize = 5f;
            yield return SpawnPlayerInView(ViewModeId.TopDown2D, new Vector3(0f, Arena.FloorHeight, 0f));

            Assert.That(Camera.orthographic, Is.True, "2D 俯视用正交镜头。");
            Assert.That(Camera.orthographicSize, Is.EqualTo(config.OrthographicSize));
            Assert.That(Vector3.Angle(Camera.transform.forward, Vector3.down), Is.LessThan(0.01f), "镜头在正上方、正对地面。");
            Assert.That(Camera.transform.position.y, Is.GreaterThan(Arena.Bounds.max.y), "镜头在房间上方。");

            // 房间中间:镜头正对着角色。
            AssertCameraCenteredOnPlayer();
            Press(Keyboard.wKey);
            Press(Keyboard.dKey);
            yield return WaitGameSeconds(0.5f);
            Release(Keyboard.wKey);
            Release(Keyboard.dKey);
            yield return WaitFrames(10);
            Assert.That(Planar(Player.Position).magnitude, Is.GreaterThan(2f));
            AssertCameraCenteredOnPlayer();

            // 走到四个角落:画面不越过房间的边,角色仍然在画面里。
            var bounds = Arena.Bounds;
            var inset = Bootstrap.Tuning.Player.Body.Radius + 0.2f;
            var corners = new[]
            {
                new Vector3(bounds.min.x + inset, Arena.FloorHeight, bounds.min.z + inset),
                new Vector3(bounds.max.x - inset, Arena.FloorHeight, bounds.min.z + inset),
                new Vector3(bounds.max.x - inset, Arena.FloorHeight, bounds.max.z - inset),
                new Vector3(bounds.min.x + inset, Arena.FloorHeight, bounds.max.z - inset),
            };
            foreach (var corner in corners)
            {
                Player.Teleport(corner);
                yield return WaitFrames(5);
                var halfHeight = Camera.orthographicSize;
                var halfWidth = halfHeight * Camera.aspect;
                var position = Camera.transform.position;
                Assert.That(position.x - halfWidth, Is.GreaterThanOrEqualTo(bounds.min.x - 1e-3f), "画面左边不应该越过房间。");
                Assert.That(position.x + halfWidth, Is.LessThanOrEqualTo(bounds.max.x + 1e-3f), "画面右边不应该越过房间。");
                Assert.That(position.z - halfHeight, Is.GreaterThanOrEqualTo(bounds.min.z - 1e-3f), "画面下边不应该越过房间。");
                Assert.That(position.z + halfHeight, Is.LessThanOrEqualTo(bounds.max.z + 1e-3f), "画面上边不应该越过房间。");

                var viewport = Camera.WorldToViewportPoint(Player.Position);
                Assert.That(viewport.x, Is.InRange(0f, 1f), "角色应该仍然在画面内。");
                Assert.That(viewport.y, Is.InRange(0f, 1f), "角色应该仍然在画面内。");
            }

            // 鼠标位移不转动俯视镜头。
            var rotation = Camera.transform.rotation;
            Set(Mouse.delta, new Vector2(500f, 300f));
            yield return WaitFrames(5);
            Assert.That(Quaternion.Angle(rotation, Camera.transform.rotation), Is.LessThan(0.01f));
        }

        /// <summary>任务 7.4:水平面约束——实体与投射物的高度锁定在同一个水平面上。</summary>
        [UnityTest]
        public IEnumerator TopDown2D_EntitiesAndProjectilesStayOnThePlane()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown2D);
            var space = Bootstrap.Displacement.Space;
            Assert.That(space, Is.InstanceOf<PlanarMovementSpace>());
            Assert.That(((PlanarMovementSpace)space).PlaneHeight, Is.EqualTo(Arena.FloorHeight));

            // 位移入口对任何一类物体都去掉竖直分量,并能把位置拉回平面。
            foreach (var kind in new[] { DisplacementKind.Unit, DisplacementKind.Projectile })
            {
                var allowed = Bootstrap.Displacement.Resolve(new DisplacementRequest(kind, new Vector3(1f, 5f, 2f), new Vector3(0.3f, 0.7f, -0.2f), FrameSeconds));
                Assert.That(allowed, Is.EqualTo(new Vector3(0.3f, 0f, -0.2f)), $"{kind} 的位移不应该有竖直分量。");
            }

            Assert.That(Bootstrap.Displacement.ResolvePosition(new Vector3(1f, 5f, 2f)), Is.EqualTo(new Vector3(1f, Arena.FloorHeight, 2f)));
            Assert.That(Bootstrap.Displacement.ResolvePosition(new Vector3(1f, -3f, 2f), 1.3f), Is.EqualTo(new Vector3(1f, Arena.FloorHeight + 1.3f, 2f)), "投射物锁在平面上方它自己的飞行高度。");

            // 角色走来走去、顶着矮平台走,高度始终不变,也不会走上平台。
            var layout = Arena.Layout;
            Player.Teleport(new Vector3(layout.PlatformCenter.x, Arena.FloorHeight, layout.PlatformCenter.z - layout.PlatformSize.y * 0.5f - 1.5f));
            yield return WaitFrames(5);
            Press(Keyboard.wKey);
            for (var i = 0; i < 90; i++)
            {
                yield return null;
                Assert.That(Player.Position.y, Is.EqualTo(Arena.FloorHeight).Within(1e-4f), "角色不应该离开活动平面。");
            }

            Release(Keyboard.wKey);
            Assert.That(Player.Position.z, Is.LessThan(Arena.Platform.bounds.min.z), "平台仍然是障碍,角色被挡在外面。");

            // 从半空进入 2D 俯视房间的角色会被放到平面上,不会悬空或下落。
            Views.Enter(ViewModeId.OverTheShoulder, ArenaContext());
            Player.Teleport(new Vector3(-2f, Arena.FloorHeight + 3f, -2f));
            yield return null;
            Assert.That(Player.Position.y, Is.GreaterThan(Arena.FloorHeight + 2f));
            Views.Enter(ViewModeId.TopDown2D, ArenaContext());
            yield return WaitFrames(3);
            Assert.That(Player.Position.y, Is.EqualTo(Arena.FloorHeight).Within(1e-4f));
            Assert.That(Player.Motor.IsGrounded, Is.True);
        }

        private IEnumerator AssertKeyMovesAlong(UnityEngine.InputSystem.Controls.ButtonControl key, Vector3 expectedDirection, string screenDirection)
        {
            var start = Player.Position;
            Press(key);
            yield return WaitGameSeconds(0.4f);
            Release(key);
            yield return WaitFrames(15);
            var moved = Planar(Player.Position - start);
            Assert.That(moved.magnitude, Is.GreaterThan(1f), $"按「{screenDirection}」方向键角色应该移动。");
            Assert.That(Vector3.Angle(moved, expectedDirection), Is.LessThan(0.5f), $"按「{screenDirection}」方向键,角色应该朝屏幕{screenDirection}方移动。");
        }

        private void AssertCameraCenteredOnPlayer()
        {
            var offset = Planar(Camera.transform.position - Player.Position);
            // 测试在镜头摆放之前读位置,允许一帧的位移。
            Assert.That(offset.magnitude, Is.LessThan(Bootstrap.Tuning.Player.Movement.MoveSpeed * FrameSeconds + 1e-3f), "镜头应该跟随角色。");
        }
    }
}
