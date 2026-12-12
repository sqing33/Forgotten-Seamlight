using System.Collections;
using NUnit.Framework;
using Shards.Game.Input;
using Shards.Game.Settings;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 7.5:鼠标灵敏度与 Y 轴反转接到越肩和第一人称的视线转动,并按档位切换鼠标锁定与瞄准光标。
    /// 对应 platform-support 规格"鼠标灵敏度"和 design.md D18。
    /// </summary>
    public sealed class LookSettingsTests : GameplayTestBase
    {
        private const float MousePixels = 200f;

        private Camera Camera => Bootstrap.MainCamera;

        private GameSettings Settings => Bootstrap.Settings;

        /// <summary>
        /// platform-support"鼠标灵敏度"/场景"调节灵敏度":把灵敏度调高后在第一人称房间里移动鼠标,
        /// 同样的鼠标位移使视线转动更大的角度。
        /// </summary>
        [UnityTest]
        public IEnumerator MouseSensitivity_Raised_SameMouseMovementTurnsTheViewFarther_InFirstPerson()
        {
            yield return SpawnPlayerInView(ViewModeId.FirstPerson);
            yield return AssertHigherSensitivityTurnsFarther();
        }

        /// <summary>任务 7.5:灵敏度同样作用于越肩第三人称的镜头转动。</summary>
        [UnityTest]
        public IEnumerator MouseSensitivity_Raised_SameMouseMovementTurnsTheCameraFarther_InOverTheShoulder()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            yield return AssertHigherSensitivityTurnsFarther();
        }

        /// <summary>任务 7.5 的验收:2D 俯视不受灵敏度影响——镜头不转,同一个鼠标位置给出同一个瞄准方向。</summary>
        [UnityTest]
        public IEnumerator MouseSensitivity_HasNoEffect_InTopDown2D()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown2D);
            Vector2 pointer = Camera.WorldToScreenPoint(Player.AimOrigin + new Vector3(3f, 0f, 2f));

            Settings.MouseSensitivity = Settings.Config.MouseSensitivityMin;
            Set(Mouse.position, pointer);
            Set(Mouse.delta, new Vector2(MousePixels, MousePixels));
            yield return WaitFrames(5);
            var rotationLow = Camera.transform.rotation;
            var basisLow = Views.MoveBasis;
            var aimLow = Views.Aim;

            Settings.MouseSensitivity = Settings.Config.MouseSensitivityMax;
            Settings.InvertY = true;
            Set(Mouse.delta, new Vector2(MousePixels, MousePixels));
            yield return WaitFrames(5);

            Assert.That(Quaternion.Angle(rotationLow, Camera.transform.rotation), Is.LessThan(1e-3f), "2D 俯视的镜头不随鼠标转动,灵敏度对它没有作用。");
            Assert.That(Vector3.Angle(basisLow.Forward, Views.MoveBasis.Forward), Is.LessThan(1e-3f));
            Assert.That(Vector3.Angle(aimLow.Direction, Views.Aim.Direction), Is.LessThan(1e-3f), "同一个鼠标位置应该给出同一个瞄准方向。");
            Assert.That(Vector3.Distance(aimLow.TargetPoint, Views.Aim.TargetPoint), Is.LessThan(1e-3f));
            Assert.That(Vector3.Angle(Views.Aim.Direction, new Vector3(3f, 0f, 2f)), Is.LessThan(0.5f));
        }

        /// <summary>platform-support"鼠标灵敏度":Y 轴反转选项——开启后鼠标向上推,视线向下;水平方向不变。</summary>
        [UnityTest]
        public IEnumerator InvertY_FlipsVerticalLook_InFirstPersonAndOverTheShoulder()
        {
            SpawnPlayer(Views);
            yield return WaitUntilGrounded();
            foreach (var mode in new[] { ViewModeId.FirstPerson, ViewModeId.OverTheShoulder })
            {
                Views.Enter(mode, ArenaContext());
                Views.SetLook(0f, 0f);
                Settings.InvertY = false;
                yield return WaitFrames(3);

                Set(Mouse.delta, new Vector2(0f, MousePixels));
                yield return WaitFrames(3);
                var normalPitch = Views.Rig.Pitch;
                Assert.That(normalPitch, Is.LessThan(-1f), $"{mode}:默认情况下鼠标向上推应该向上看。");

                Views.SetLook(0f, 0f);
                Settings.InvertY = true;
                yield return WaitFrames(3);
                Set(Mouse.delta, new Vector2(MousePixels, MousePixels));
                yield return WaitFrames(3);
                Assert.That(Views.Rig.Pitch, Is.EqualTo(-normalPitch).Within(1e-3f), $"{mode}:开启 Y 轴反转后,同样的鼠标位移应该向下看同样的角度。");
                Assert.That(Views.Rig.Yaw, Is.EqualTo(MousePixels * Bootstrap.Tuning.Views.Look.DegreesPerPixel * Settings.MouseSensitivity).Within(1e-2f),
                    $"{mode}:Y 轴反转不影响水平方向。");
            }
        }

        /// <summary>
        /// design.md D18 / 任务 7.5:按档位切换鼠标锁定与瞄准光标——越肩和第一人称锁定鼠标、显示中心准星,
        /// 2D 俯视不锁定、显示瞄准光标;打开暂停类界面时释放鼠标。
        /// </summary>
        [UnityTest]
        public IEnumerator Pointer_LockedWithCrosshairInShoulderAndFirstPerson_AimCursorInTopDown2D_ReleasedInUi()
        {
            var pointer = Bootstrap.Pointer;
            var changes = 0;
            pointer.Changed += () => changes++;

            SpawnPlayer(Views);
            yield return WaitUntilGrounded();
            AssertPointer(CursorLockMode.None, true, AimIndicator.None, "还没有进入任何档位时");

            Views.Enter(ViewModeId.OverTheShoulder, ArenaContext());
            AssertPointer(CursorLockMode.Locked, false, AimIndicator.Crosshair, "越肩第三人称");

            Views.Enter(ViewModeId.TopDown2D, ArenaContext());
            AssertPointer(CursorLockMode.Confined, true, AimIndicator.AimCursor, "2D 俯视");
            Assert.That(pointer.LockMode, Is.Not.EqualTo(CursorLockMode.Locked), "2D 俯视下鼠标不能锁定,要用它指瞄准点。");

            Views.Enter(ViewModeId.FirstPerson, ArenaContext());
            AssertPointer(CursorLockMode.Locked, false, AimIndicator.Crosshair, "第一人称");

            // 打开暂停类界面:切到界面动作表,鼠标释放。
            GameInput.SetMode(InputMode.Ui);
            AssertPointer(CursorLockMode.None, true, AimIndicator.None, "界面打开时");

            // 界面打开期间鼠标位移不转动视线。
            var yaw = Views.Rig.Yaw;
            Set(Mouse.delta, new Vector2(MousePixels, 0f));
            yield return WaitFrames(3);
            Assert.That(Views.Rig.Yaw, Is.EqualTo(yaw), "界面打开期间鼠标位移不应该转动视线。");

            // 回到战斗:按当前档位恢复。
            GameInput.SetMode(InputMode.Gameplay);
            AssertPointer(CursorLockMode.Locked, false, AimIndicator.Crosshair, "回到第一人称战斗");

            Views.Enter(ViewModeId.TopDown2D, ArenaContext());
            GameInput.SetMode(InputMode.Ui);
            AssertPointer(CursorLockMode.None, true, AimIndicator.None, "2D 俯视下打开界面");
            GameInput.SetMode(InputMode.Gameplay);
            AssertPointer(CursorLockMode.Confined, true, AimIndicator.AimCursor, "回到 2D 俯视战斗");

            Views.Exit();
            AssertPointer(CursorLockMode.None, true, AimIndicator.None, "离开档位后");
            Assert.That(changes, Is.GreaterThanOrEqualTo(8));
        }

        /// <summary>设置值:灵敏度被收在配置的范围内,修改后发出变更通知。</summary>
        [Test]
        public void Settings_MouseSensitivityIsClampedToTheConfiguredRange_AndRaisesChanged()
        {
            var config = new SettingsConfig();
            var settings = new GameSettings(config);
            var changed = 0;
            settings.Changed += () => changed++;

            Assert.That(settings.MouseSensitivity, Is.EqualTo(config.MouseSensitivityDefault));
            Assert.That(settings.InvertY, Is.EqualTo(config.InvertYDefault));

            settings.MouseSensitivity = 1000f;
            Assert.That(settings.MouseSensitivity, Is.EqualTo(config.MouseSensitivityMax));
            settings.MouseSensitivity = -5f;
            Assert.That(settings.MouseSensitivity, Is.EqualTo(config.MouseSensitivityMin));
            settings.MouseSensitivity = config.MouseSensitivityMin;
            settings.InvertY = !config.InvertYDefault;
            settings.InvertY = !config.InvertYDefault;
            Assert.That(changed, Is.EqualTo(3), "只有值真的变了才通知。");
        }

        private IEnumerator AssertHigherSensitivityTurnsFarther()
        {
            var perPixel = Bootstrap.Tuning.Views.Look.DegreesPerPixel;

            Settings.MouseSensitivity = 1f;
            Views.SetLook(0f, 0f);
            yield return WaitFrames(3);
            var start = Planar(Camera.transform.forward);
            Set(Mouse.delta, new Vector2(MousePixels, 0f));
            yield return WaitFrames(CameraSettleFrames);
            var turnedAtDefault = Vector3.SignedAngle(start, Planar(Camera.transform.forward), Vector3.up);
            Assert.That(turnedAtDefault, Is.EqualTo(MousePixels * perPixel).Within(0.2f));

            // 调高灵敏度,回到同一个起点,做同样的鼠标位移。
            Settings.MouseSensitivity = 2.5f;
            Assert.That(Settings.MouseSensitivity, Is.EqualTo(2.5f), "前提:2.5 在灵敏度的可调范围内。");
            Views.SetLook(0f, 0f);
            yield return WaitFrames(CameraSettleFrames);
            start = Planar(Camera.transform.forward);
            Set(Mouse.delta, new Vector2(MousePixels, 0f));
            yield return WaitFrames(CameraSettleFrames);
            var turnedAtHigh = Vector3.SignedAngle(start, Planar(Camera.transform.forward), Vector3.up);

            Debug.Log($"[Shards][Test] {Views.Current.Id}:鼠标位移 {MousePixels} 像素,灵敏度 1 时转 {turnedAtDefault:F2} 度,灵敏度 2.5 时转 {turnedAtHigh:F2} 度。");
            Assert.That(turnedAtHigh, Is.GreaterThan(turnedAtDefault), "调高灵敏度后同样的鼠标位移应该转更大的角度。");
            Assert.That(turnedAtHigh, Is.EqualTo(turnedAtDefault * 2.5f).Within(0.5f), "转角与灵敏度成正比。");

            // 调低也一样成比例。
            Settings.MouseSensitivity = 0.5f;
            Views.SetLook(0f, 0f);
            yield return WaitFrames(CameraSettleFrames);
            start = Planar(Camera.transform.forward);
            Set(Mouse.delta, new Vector2(MousePixels, 0f));
            yield return WaitFrames(CameraSettleFrames);
            var turnedAtLow = Vector3.SignedAngle(start, Planar(Camera.transform.forward), Vector3.up);
            Assert.That(turnedAtLow, Is.EqualTo(turnedAtDefault * 0.5f).Within(0.2f));
        }

        private void AssertPointer(CursorLockMode lockMode, bool systemCursorVisible, AimIndicator indicator, string when)
        {
            var pointer = Bootstrap.Pointer;
            Assert.That(pointer.LockMode, Is.EqualTo(lockMode), $"{when}:鼠标的锁定状态");
            Assert.That(pointer.SystemCursorVisible, Is.EqualTo(systemCursorVisible), $"{when}:系统指针是否显示");
            Assert.That(pointer.Indicator, Is.EqualTo(indicator), $"{when}:瞄准指示");
        }
    }
}
