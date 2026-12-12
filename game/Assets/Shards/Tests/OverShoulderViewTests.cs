using System.Collections;
using NUnit.Framework;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 7.2:越肩第三人称的镜头装置(肩后跟随、鼠标转动、被遮挡时自动避让)与屏幕中心瞄准解算。
    /// 对应 view-modes 规格"越肩第三人称档位"。
    /// </summary>
    public sealed class OverShoulderViewTests : GameplayTestBase
    {
        private Camera Camera => Bootstrap.MainCamera;

        private OverShoulderRig Rig => (OverShoulderRig)Views.Rig;

        private OverShoulderConfig Config => Bootstrap.Tuning.Views.OverShoulder;

        /// <summary>view-modes"越肩第三人称档位"/场景"镜头跟随并可转动":镜头保持在角色肩后并随鼠标转动。</summary>
        [UnityTest]
        public IEnumerator OverTheShoulder_CameraStaysBehindTheShoulder_AndTurnsWithTheMouse()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            AssertBehindRightShoulder("进入房间后");

            // 角色移动,镜头跟着走。
            var cameraStart = Camera.transform.position;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(1f);
            Release(Keyboard.wKey);
            yield return WaitFrames(CameraSettleFrames);
            Assert.That(Player.Position.z - Arena.PlayerSpawn.z, Is.GreaterThan(4f), "角色应该已经向前走了一段。");
            Assert.That(Camera.transform.position.z - cameraStart.z, Is.GreaterThan(4f), "镜头应该跟着角色移动。");
            AssertBehindRightShoulder("移动之后");

            // 鼠标向右:镜头绕角色向右转,转过的角度 = 位移 × 每像素角度 × 灵敏度。
            const float pixels = 300f;
            var expectedYaw = pixels * Bootstrap.Tuning.Views.Look.DegreesPerPixel * Bootstrap.Settings.MouseSensitivity;
            Set(Mouse.delta, new Vector2(pixels, 0f));
            yield return WaitFrames(CameraSettleFrames);
            Assert.That(Rig.Yaw, Is.EqualTo(expectedYaw).Within(0.01f));
            Assert.That(Mathf.DeltaAngle(Camera.transform.eulerAngles.y, expectedYaw), Is.EqualTo(0f).Within(0.5f), "镜头应该随鼠标向右转。");
            AssertBehindRightShoulder("转动之后");

            // 鼠标向上:向上看。
            var pitchBefore = Rig.Pitch;
            Set(Mouse.delta, new Vector2(0f, 100f));
            yield return WaitFrames(CameraSettleFrames);
            Assert.That(Rig.Pitch, Is.LessThan(pitchBefore), "鼠标向上推应该向上看。");
            Assert.That(Camera.transform.forward.y, Is.GreaterThan(0f));

            // 俯仰有上下限,不会翻过头顶。
            Set(Mouse.delta, new Vector2(0f, 5000f));
            yield return WaitFrames(3);
            Assert.That(Rig.Pitch, Is.EqualTo(Config.PitchMin).Within(1e-3f));
            Set(Mouse.delta, new Vector2(0f, -20000f));
            yield return WaitFrames(3);
            Assert.That(Rig.Pitch, Is.EqualTo(Config.PitchMax).Within(1e-3f));
        }

        /// <summary>
        /// 任务 7.2 的验收 / view-modes 场景"镜头避让墙体":角色背靠墙体、镜头原位置被墙体挡住时,
        /// 镜头自动前移,从镜头到角色的射线不被墙挡住。
        /// </summary>
        [UnityTest]
        public IEnumerator OverTheShoulder_BackAgainstTheWall_CameraMovesInFrontOfIt_AndThePlayerStaysVisible()
        {
            // 背贴南墙站着,面朝场地里面(+Z):镜头本来应该在角色身后,也就是墙里或墙外。
            var radius = Bootstrap.Tuning.Player.Body.Radius;
            var againstWall = new Vector3(0f, Arena.FloorHeight, Arena.SouthWallInnerZ + radius + 0.1f);
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder, againstWall, 0f);

            var ideal = Rig.IdealCameraPosition();
            Assert.That(ideal.z, Is.LessThan(Arena.SouthWallInnerZ), "前提:不避让的话,镜头的位置在墙面后方。");
            Assert.That(Physics.Linecast(ideal, Player.EyePosition, out var blocked) && blocked.collider == Arena.SouthWall, Is.True,
                "前提:从不避让的镜头位置看过去,墙会挡住角色。");

            // 避让之后:镜头在墙面前方(场地里面),并与墙保持距离。
            var position = Camera.transform.position;
            Debug.Log($"[Shards][Test] 背靠墙:理想镜头位置 z={ideal.z:F2},墙面 z={Arena.SouthWallInnerZ:F2},避让后镜头 z={position.z:F2}。");
            Assert.That(position.z, Is.GreaterThan(Arena.SouthWallInnerZ), "镜头应该前移到墙面前方。");
            Assert.That(Rig.Follow.CurrentObstacle, Is.SameAs(Arena.SouthWall), "避让的对象应该是这面墙。");

            // 从镜头到角色的射线不被墙挡住:头、出手位置、身体中心都看得到。
            AssertWallDoesNotBlock(Player.EyePosition, "眼睛");
            AssertWallDoesNotBlock(Player.AimOrigin, "出手位置");
            AssertWallDoesNotBlock(Player.Center, "身体中心");

            // 镜头贴近之后角色仍然在画面里(肩部近景),没有被挤出画面,也没有被墙遮住。
            var coverage = ScreenCoverageOfPlayer();
            Debug.Log($"[Shards][Test] 背靠墙:角色占画面的 {coverage:P1}(没有被墙遮住的部分)。");
            Assert.That(coverage, Is.GreaterThan(0.05f), "背靠墙时角色仍然应该在画面里占有可见的一块。");
            AssertInFrameAndNotBehindWall(Player.Avatar.FacingMarker.position, "面罩");

            // 角色离开墙之后,镜头回到正常的肩后距离。
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(1.2f);
            Release(Keyboard.wKey);
            yield return WaitGameSeconds(2.5f);
            Assert.That(Rig.Follow.CurrentObstacle, Is.Null);
            Assert.That(Vector3.Distance(Camera.transform.position, Rig.IdealCameraPosition()), Is.LessThan(0.1f), "离开墙后镜头应该回到肩后的正常位置。");
        }

        /// <summary>任务 7.2:屏幕中心瞄准解算——目标点是屏幕中心射线与场景的交点,方向从出手位置指向它。</summary>
        [UnityTest]
        public IEnumerator OverTheShoulder_AimTargetsWhatTheScreenCenterPointsAt()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            Assert.That(Views.PointerMode, Is.EqualTo(AimPointerMode.ScreenCenter));

            // 平视前方:准星落在远处的北墙上。
            Views.SetLook(0f, 0f);
            yield return WaitFrames(CameraSettleFrames);
            var aim = Views.Aim;
            AssertAimMatchesScreenCenter(aim);
            Assert.That(aim.TargetPoint.z, Is.EqualTo(Arena.Bounds.max.z).Within(0.05f), "平视时准星应该落在北墙的墙面上。");
            Assert.That(aim.TargetPoint.x, Is.EqualTo(Camera.transform.position.x).Within(0.05f));

            // 向下看:准星落在地面上。
            Views.SetLook(0f, 30f);
            yield return WaitFrames(CameraSettleFrames);
            aim = Views.Aim;
            AssertAimMatchesScreenCenter(aim);
            Assert.That(aim.TargetPoint.y, Is.EqualTo(Arena.FloorHeight).Within(0.05f), "向下看时准星应该落在地面上。");
            Assert.That(aim.TargetPoint.z, Is.GreaterThan(Player.Position.z), "目标点在角色前方,不会选中镜头与角色之间的东西。");

            // 转向侧面:角色的身体跟着转向瞄准方向。
            Views.SetLook(90f, 0f);
            yield return WaitFrames(CameraSettleFrames);
            aim = Views.Aim;
            AssertAimMatchesScreenCenter(aim);
            Assert.That(aim.TargetPoint.x, Is.EqualTo(Arena.Bounds.max.x).Within(0.05f), "向右转 90 度后准星应该落在东墙上。");
            Assert.That(Vector3.Angle(Player.Facing, aim.PlanarDirection), Is.LessThan(1f), "角色的身体应该朝向瞄准方向。");
        }

        /// <summary>player-character"移动"/场景"相对镜头移动":在越肩第三人称下按前进键,角色朝镜头正对的方向前进。</summary>
        [UnityTest]
        public IEnumerator OverTheShoulder_ForwardKey_MovesTheCharacterTheWayTheCameraFaces()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);

            // 先用鼠标把镜头向右转 90 度。
            var pixels = 90f / (Bootstrap.Tuning.Views.Look.DegreesPerPixel * Bootstrap.Settings.MouseSensitivity);
            Set(Mouse.delta, new Vector2(pixels, 0f));
            yield return WaitFrames(CameraSettleFrames);

            var cameraForward = Planar(Camera.transform.forward).normalized;
            Assert.That(Vector3.Angle(cameraForward, Vector3.right), Is.LessThan(1f), "镜头现在应该朝 +X。");
            Assert.That(Vector3.Angle(Views.MoveBasis.Forward, cameraForward), Is.LessThan(1f), "移动基的前进方向应该与镜头朝向一致。");

            var start = Player.Position;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.6f);
            Release(Keyboard.wKey);
            yield return WaitFrames(15);
            var moved = Planar(Player.Position - start);
            Assert.That(moved.magnitude, Is.GreaterThan(2f));
            Assert.That(Vector3.Angle(moved, cameraForward), Is.LessThan(1f), "前进键应该让角色朝镜头正对的方向(远离镜头)前进。");
        }

        private void AssertBehindRightShoulder(string when)
        {
            var pivot = Player.Position + Vector3.up * Config.PivotHeight;
            var local = Quaternion.Inverse(Quaternion.Euler(0f, Rig.Yaw, 0f)) * (Camera.transform.position - pivot);
            Assert.That(local.z, Is.LessThan(-Config.CameraDistance * 0.6f), $"{when}:镜头应该在角色身后。");
            Assert.That(local.x, Is.GreaterThan(Config.ShoulderOffset.x * 0.5f), $"{when}:镜头应该偏在右肩一侧。");
            Assert.That(Vector3.Distance(Camera.transform.position, Rig.IdealCameraPosition()), Is.LessThan(0.15f), $"{when}:镜头应该在肩后的正常位置。");

            // 角色在画面里,并且在镜头前方。
            var viewport = Camera.WorldToViewportPoint(Player.Center);
            Assert.That(viewport.z, Is.GreaterThan(0f), $"{when}:角色应该在镜头前方。");
            Assert.That(viewport.x, Is.InRange(0f, 1f), $"{when}:角色应该在画面内。");
            Assert.That(viewport.y, Is.InRange(0f, 1f), $"{when}:角色应该在画面内。");
        }

        private void AssertWallDoesNotBlock(Vector3 target, string what)
        {
            var origin = Camera.transform.position;
            var offset = target - origin;
            foreach (var hit in Physics.RaycastAll(origin, offset.normalized, offset.magnitude))
            {
                Assert.That(hit.collider, Is.Not.SameAs(Arena.SouthWall), $"从镜头到角色{what}的射线被墙挡住了。");
                Assert.That(hit.collider.transform.IsChildOf(Player.transform), Is.True, $"从镜头到角色{what}的射线被 {hit.collider.name} 挡住了。");
            }
        }

        private void AssertInFrameAndNotBehindWall(Vector3 point, string what)
        {
            Assert.That(IsInFrame(point), Is.True, $"角色的{what}应该在画面内。");
            AssertWallDoesNotBlock(point, what);
        }

        private bool IsInFrame(Vector3 point)
        {
            var viewport = Camera.WorldToViewportPoint(point);
            return viewport.z > Camera.nearClipPlane && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
        }

        /// <summary>
        /// 角色在画面上占多大比例:在画面上均匀取样,数一数有多少条视线先碰到角色(而不是先碰到南墙)。
        /// </summary>
        private float ScreenCoverageOfPlayer()
        {
            const int columns = 48;
            const int rows = 27;
            var body = Player.GetComponent<CharacterController>();
            var covered = 0;
            for (var row = 0; row < rows; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    var ray = Camera.ViewportPointToRay(new Vector3((column + 0.5f) / columns, (row + 0.5f) / rows, 0f));
                    if (!body.Raycast(ray, out var bodyHit, 50f))
                    {
                        continue;
                    }

                    if (Arena.SouthWall.Raycast(ray, out var wallHit, 50f) && wallHit.distance < bodyHit.distance)
                    {
                        continue;
                    }

                    covered++;
                }
            }

            return covered / (float)(columns * rows);
        }

        private void AssertAimMatchesScreenCenter(AimState aim)
        {
            Assert.That(Vector3.Distance(aim.Origin, Player.AimOrigin), Is.LessThan(0.2f), "瞄准的起点是角色的出手位置。");
            var viewport = Camera.WorldToViewportPoint(aim.TargetPoint);
            Assert.That(viewport.z, Is.GreaterThan(0f));
            Assert.That(viewport.x, Is.EqualTo(0.5f).Within(0.01f), "目标点应该在屏幕中心。");
            Assert.That(viewport.y, Is.EqualTo(0.5f).Within(0.01f), "目标点应该在屏幕中心。");
            Assert.That(Vector3.Angle(aim.Direction, aim.TargetPoint - aim.Origin), Is.LessThan(0.5f), "方向应该从起点指向目标点。");
            Assert.That(aim.Direction.magnitude, Is.EqualTo(1f).Within(1e-3f));
        }
    }
}
