using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 7.3:第一人称的镜头装置(眼位、鼠标转动视线)与 D9 的表现(身体不渲染、同一武器模型挂在视图锚点)。
    /// 对应 view-modes 规格"第一人称档位"。
    /// </summary>
    public sealed class FirstPersonViewTests : GameplayTestBase
    {
        private Camera Camera => Bootstrap.MainCamera;

        private FirstPersonConfig Config => Bootstrap.Tuning.Views.FirstPerson;

        /// <summary>view-modes"第一人称档位"/场景"鼠标控制视线":向右移动鼠标,视线向右转动,准星保持在屏幕中心。</summary>
        [UnityTest]
        public IEnumerator FirstPerson_MovingTheMouseRight_TurnsTheViewRight_AndTheCrosshairStaysCentered()
        {
            yield return SpawnPlayerInView(ViewModeId.FirstPerson);
            var forwardBefore = Camera.transform.forward;
            Assert.That(Vector3.Angle(forwardBefore, Vector3.forward), Is.LessThan(0.1f), "进入房间时视线朝角色面对的方向。");
            AssertCrosshairCentered("转动之前");

            const float pixels = 250f;
            var expected = pixels * Bootstrap.Tuning.Views.Look.DegreesPerPixel * Bootstrap.Settings.MouseSensitivity;
            Set(Mouse.delta, new Vector2(pixels, 0f));
            yield return WaitFrames(3);

            var turned = Vector3.SignedAngle(forwardBefore, Camera.transform.forward, Vector3.up);
            Assert.That(turned, Is.EqualTo(expected).Within(0.05f), "鼠标向右移动,视线应该向右转动相应的角度。");
            Assert.That(Camera.transform.forward.x, Is.GreaterThan(0f));
            Assert.That(Views.Rig.Yaw, Is.EqualTo(expected).Within(0.01f));
            AssertCrosshairCentered("转动之后");

            // 鼠标停下,视线不再转动。
            yield return WaitFrames(5);
            Assert.That(Vector3.SignedAngle(forwardBefore, Camera.transform.forward, Vector3.up), Is.EqualTo(expected).Within(0.05f));

            // 鼠标向上推向上看;俯仰有上下限。
            Set(Mouse.delta, new Vector2(0f, 100f));
            yield return WaitFrames(3);
            Assert.That(Camera.transform.forward.y, Is.GreaterThan(0.1f), "鼠标向上推应该向上看。");
            AssertCrosshairCentered("抬头之后");
            Set(Mouse.delta, new Vector2(0f, 10000f));
            yield return WaitFrames(3);
            Assert.That(Views.Rig.Pitch, Is.EqualTo(Config.PitchMin).Within(1e-3f));
            Set(Mouse.delta, new Vector2(0f, -30000f));
            yield return WaitFrames(3);
            Assert.That(Views.Rig.Pitch, Is.EqualTo(Config.PitchMax).Within(1e-3f));

            // 身体跟着视线的水平方向转。
            Views.SetLook(expected, 0f);
            yield return WaitFrames(20);
            Assert.That(Vector3.Angle(Player.Facing, Planar(Camera.transform.forward)), Is.LessThan(1f));
        }

        /// <summary>view-modes"第一人称档位":镜头放在角色眼睛的位置,并跟着角色走和跳。</summary>
        [UnityTest]
        public IEnumerator FirstPerson_CameraSitsAtTheCharactersEyes()
        {
            yield return SpawnPlayerInView(ViewModeId.FirstPerson);
            Assert.That(Camera.orthographic, Is.False);
            Assert.That(Camera.fieldOfView, Is.EqualTo(Config.FieldOfView));
            Assert.That(Vector3.Distance(Camera.transform.position, Player.EyePosition), Is.LessThan(1e-3f), "镜头应该在眼睛的位置。");
            Assert.That(Camera.transform.position.y - Player.Position.y, Is.EqualTo(Bootstrap.Tuning.Player.Body.EyeHeight).Within(1e-3f));

            // 走动和跳跃时镜头一直跟着眼睛。(测试在镜头摆放之前读位置,所以允许一帧的位移。)
            var frameTravel = Bootstrap.Tuning.Player.Movement.MoveSpeed * FrameSeconds + 0.15f;
            Press(Keyboard.wKey);
            Press(Keyboard.spaceKey);
            var highest = 0f;
            for (var i = 0; i < 50; i++)
            {
                yield return null;
                highest = Mathf.Max(highest, Camera.transform.position.y);
                Assert.That(Vector3.Distance(Camera.transform.position, Player.EyePosition), Is.LessThan(frameTravel));
            }

            Release(Keyboard.wKey);
            Release(Keyboard.spaceKey);
            Assert.That(highest, Is.GreaterThan(Arena.FloorHeight + Bootstrap.Tuning.Player.Body.EyeHeight + 0.5f), "跳起来时镜头应该跟着升高。");
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            Assert.That(Vector3.Distance(Camera.transform.position, Player.EyePosition), Is.LessThan(1e-3f));
            Assert.That(Player.Position.z - Arena.PlayerSpawn.z, Is.GreaterThan(2f), "前进键朝视线方向走。");
        }

        /// <summary>
        /// design.md D9 / view-modes"第一人称档位":身体不渲染(只保留投影),画面中显示当前手持的武器——
        /// 同一个武器模型挂在镜头下的视图锚点上。
        /// </summary>
        [UnityTest]
        public IEnumerator FirstPerson_BodyIsNotRendered_AndTheSameWeaponModelHangsOnTheViewAnchor()
        {
            // 先在越肩下看一眼:身体照常渲染,武器在手上。
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            var avatar = Player.Avatar;
            var weapon = avatar.HeldWeapon;
            Assert.That(avatar.BodyRenderers.All(renderer => renderer.shadowCastingMode == ShadowCastingMode.On), Is.True);
            Assert.That(weapon.parent, Is.SameAs(avatar.HandAnchor));

            Views.Enter(ViewModeId.FirstPerson, ArenaContext());
            yield return WaitFrames(5);

            // 身体:不渲染,只投影。
            Assert.That(avatar.BodyRenderers, Is.Not.Empty);
            foreach (var renderer in avatar.BodyRenderers)
            {
                Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.ShadowsOnly), $"{renderer.name} 在第一人称下应该只投影、不渲染。");
            }

            // 武器:还是原来那个模型,换到了镜头下的视图锚点上。
            var anchor = Views.Rig.ViewAnchor;
            Assert.That(anchor, Is.Not.Null);
            Assert.That(anchor.parent, Is.SameAs(Camera.transform), "视图锚点应该挂在镜头下面。");
            Assert.That(anchor.localPosition, Is.EqualTo(Config.WeaponViewOffset));
            Assert.That(avatar.HeldWeapon, Is.SameAs(weapon), "第一人称用的是同一个武器模型。");
            Assert.That(weapon.parent, Is.SameAs(anchor));
            Assert.That(avatar.WeaponRenderers, Is.Not.Empty);
            foreach (var renderer in avatar.WeaponRenderers)
            {
                Assert.That(renderer.enabled, Is.True);
                Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On), "武器照常渲染。");
                AssertInFrame(renderer.bounds.center, $"武器的 {renderer.name}");
            }

            // 转动视线,武器跟着镜头走,在画面里的位置不变。
            var blade = avatar.WeaponRenderers.Last();
            var before = Camera.WorldToViewportPoint(blade.transform.position);
            var forwardBefore = Camera.transform.forward;
            Set(Mouse.delta, new Vector2(400f, -60f));
            yield return WaitFrames(5);
            Assert.That(Vector3.Angle(forwardBefore, Camera.transform.forward), Is.GreaterThan(20f), "视线应该已经转开。");
            var after = Camera.WorldToViewportPoint(blade.transform.position);
            Assert.That(Vector3.Distance(after, before), Is.LessThan(1e-3f), "武器在画面里的位置不应该随视线转动而改变。");
            AssertInFrame(blade.bounds.center, "转动视线后的武器");

            // 回到看得到全身的档位:身体恢复渲染,武器回到手上,视图锚点被清理。
            Views.Enter(ViewModeId.OverTheShoulder, ArenaContext());
            yield return WaitFrames(5);
            Assert.That(avatar.BodyRenderers.All(renderer => renderer.shadowCastingMode == ShadowCastingMode.On), Is.True);
            Assert.That(avatar.HeldWeapon, Is.SameAs(weapon));
            Assert.That(weapon != null && weapon.parent == avatar.HandAnchor, Is.True, "武器应该回到手上,而且没有随旧的视图锚点一起被销毁。");
            Assert.That(anchor == null, Is.True, "第一人称的视图锚点应该已经清理掉。");
        }

        /// <summary>view-modes"统一的操作语义"在第一人称下:前进键朝视线的水平方向(远离镜头)移动。</summary>
        [UnityTest]
        public IEnumerator FirstPerson_ForwardKey_MovesAlongTheViewDirection()
        {
            yield return SpawnPlayerInView(ViewModeId.FirstPerson);
            Views.SetLook(-90f, 20f);
            yield return WaitFrames(5);
            var viewForward = Planar(Camera.transform.forward).normalized;
            Assert.That(Vector3.Angle(viewForward, Vector3.left), Is.LessThan(0.5f));

            var start = Player.Position;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.6f);
            Release(Keyboard.wKey);
            yield return WaitFrames(15);
            var moved = Planar(Player.Position - start);
            Assert.That(moved.magnitude, Is.GreaterThan(2f));
            Assert.That(Vector3.Angle(moved, viewForward), Is.LessThan(1f));
        }

        private void AssertCrosshairCentered(string when)
        {
            Assert.That(Views.PointerMode, Is.EqualTo(AimPointerMode.ScreenCenter));
            Assert.That(Bootstrap.Pointer.Indicator, Is.EqualTo(AimIndicator.Crosshair), $"{when}:瞄准指示应该是屏幕中心准星。");
            Assert.That(Bootstrap.Pointer.LockMode, Is.EqualTo(CursorLockMode.Locked), $"{when}:鼠标应该锁定。");

            // 准星指的地方(瞄准的目标点)始终在屏幕中心。
            var viewport = Camera.WorldToViewportPoint(Views.Aim.TargetPoint);
            Assert.That(viewport.z, Is.GreaterThan(0f));
            Assert.That(viewport.x, Is.EqualTo(0.5f).Within(0.01f), $"{when}:准星应该在屏幕中心。");
            Assert.That(viewport.y, Is.EqualTo(0.5f).Within(0.01f), $"{when}:准星应该在屏幕中心。");
        }

        private void AssertInFrame(Vector3 point, string what)
        {
            var viewport = Camera.WorldToViewportPoint(point);
            Assert.That(viewport.z, Is.GreaterThan(Camera.nearClipPlane), $"{what} 应该在镜头前方、近裁剪面之外。");
            Assert.That(viewport.x, Is.InRange(0f, 1f), $"{what} 应该在画面内。");
            Assert.That(viewport.y, Is.InRange(0f, 1f), $"{what} 应该在画面内。");
        }
    }
}
