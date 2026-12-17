using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Movement;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 7.1:D6 的 <see cref="ViewModeProfile"/>(镜头装置、活动空间约束、瞄准解算三个部件)与切换接口;
    /// 档位清单声明全部六个档位,只有三个带实现。对应 view-modes 规格"六个视角档位"。
    /// </summary>
    public sealed class ViewModeProfileTests : GameplayTestBase
    {
        private static readonly ViewModeId[] PhaseOneModes =
        {
            ViewModeId.OverTheShoulder, ViewModeId.FirstPerson, ViewModeId.TopDown2D,
        };

        /// <summary>view-modes"六个视角档位"/场景"档位清单完整":存在且仅存在六个档位,各有确定的镜头类型、活动空间和瞄准方式。</summary>
        [Test]
        public void ViewModes_CatalogDeclaresExactlyTheSixModes_EachWithFixedCameraSpaceAndAim()
        {
            var expected = new Dictionary<ViewModeId, (CameraKind Camera, MovementSpaceKind Space, AimKind Aim)>
            {
                { ViewModeId.FirstPerson, (CameraKind.FirstPersonEye, MovementSpaceKind.Full3D, AimKind.ScreenCenter) },
                { ViewModeId.OverTheShoulder, (CameraKind.ShoulderFollow, MovementSpaceKind.Full3D, AimKind.ScreenCenter) },
                { ViewModeId.TopDown3D, (CameraKind.FixedHighAngle, MovementSpaceKind.Full3D, AimKind.PointerOnGround) },
                { ViewModeId.SideScroll25D, (CameraKind.SidePerspective, MovementSpaceKind.DepthBand, AimKind.PointerOnScreen) },
                { ViewModeId.SideScroll2D, (CameraKind.SideOrthographic, MovementSpaceKind.VerticalPlane, AimKind.PointerOnScreen) },
                { ViewModeId.TopDown2D, (CameraKind.OverheadOrthographic, MovementSpaceKind.HorizontalPlane, AimKind.PointerOnScreen) },
            };

            Assert.That(Enum.GetValues(typeof(ViewModeId)), Has.Length.EqualTo(6));
            Assert.That(ViewModeCatalog.All.Select(profile => profile.Id), Is.EquivalentTo(expected.Keys), "档位清单应该恰好是六个档位。");
            foreach (var profile in ViewModeCatalog.All)
            {
                var (camera, space, aim) = expected[profile.Id];
                Assert.That(profile.Camera, Is.EqualTo(camera), $"{profile.Id} 的镜头类型");
                Assert.That(profile.Space, Is.EqualTo(space), $"{profile.Id} 的活动空间");
                Assert.That(profile.Aim, Is.EqualTo(aim), $"{profile.Id} 的瞄准方式");
                Assert.That(profile.NameKey, Is.Not.Empty);
                Assert.That(ViewModeCatalog.Get(profile.Id), Is.SameAs(profile));
            }
        }

        /// <summary>
        /// 任务 7.1 的验收 / view-modes 场景"第一阶段可用档位":遍历可用档位只得到越肩、第一人称、2D 俯视;
        /// 其余三个只有声明,进不去,也不会动到当前档位。
        /// </summary>
        [UnityTest]
        public IEnumerator ViewModes_AvailableInPhaseOne_AreOnlyOverTheShoulderFirstPersonAndTopDown2D()
        {
            Assert.That(ViewModeCatalog.Available.Select(profile => profile.Id), Is.EquivalentTo(PhaseOneModes));

            SpawnPlayer(Views);
            yield return WaitUntilGrounded();

            var entered = new List<ViewModeId>();
            foreach (var profile in ViewModeCatalog.All)
            {
                var before = Views.Current;
                var spaceBefore = Bootstrap.Displacement.Space;
                try
                {
                    Views.Enter(profile.Id, ArenaContext());
                    entered.Add(profile.Id);
                }
                catch (NotSupportedException)
                {
                    Assert.That(profile.IsImplemented, Is.False);
                    Assert.That(Views.Current, Is.SameAs(before), "进不去的档位不应该改变当前档位。");
                    Assert.That(Bootstrap.Displacement.Space, Is.SameAs(spaceBefore));
                    continue;
                }

                yield return null;
                Assert.That(Views.Current, Is.SameAs(profile));
                Assert.That(Views.IsActive, Is.True);
            }

            Assert.That(entered, Is.EquivalentTo(PhaseOneModes), "能进入的档位应该只有越肩、第一人称、2D 俯视。");
        }

        /// <summary>D6:每个可用档位都由三个部件组成,切换档位就是换这三个部件。</summary>
        [UnityTest]
        public IEnumerator ViewModes_EnteringAMode_InstallsItsThreeParts()
        {
            SpawnPlayer(Views);
            yield return WaitUntilGrounded();
            Assert.That(Views.IsActive, Is.False);
            Assert.That(Bootstrap.Displacement.Space, Is.SameAs(FreeMovementSpace.Instance));

            var changes = new List<ViewModeProfile>();
            Views.ModeChanged += changes.Add;

            Views.Enter(ViewModeId.OverTheShoulder, ArenaContext());
            yield return WaitFrames(3);
            Assert.That(Views.Rig, Is.InstanceOf<OverShoulderRig>());
            Assert.That(Views.AimSolver, Is.InstanceOf<ScreenCenterAimSolver>());
            Assert.That(Bootstrap.Displacement.Space, Is.SameAs(FreeMovementSpace.Instance));
            Assert.That(Bootstrap.MainCamera.orthographic, Is.False);
            Assert.That(Views.MoveBasis.IsValid, Is.True);
            Assert.That(Views.Aim.IsValid, Is.True);

            Views.Enter(ViewModeId.TopDown2D, ArenaContext());
            yield return WaitFrames(3);
            Assert.That(Views.Rig, Is.InstanceOf<TopDown2DRig>());
            Assert.That(Views.AimSolver, Is.InstanceOf<PointerPlaneAimSolver>());
            Assert.That(Bootstrap.Displacement.Space, Is.InstanceOf<PlanarMovementSpace>());
            Assert.That(Views.MovementSpace, Is.SameAs(Bootstrap.Displacement.Space));
            Assert.That(Bootstrap.MainCamera.orthographic, Is.True);

            Views.Enter(ViewModeId.FirstPerson, ArenaContext());
            yield return WaitFrames(3);
            Assert.That(Views.Rig, Is.InstanceOf<FirstPersonRig>());
            Assert.That(Views.AimSolver, Is.InstanceOf<ScreenCenterAimSolver>());
            Assert.That(Bootstrap.Displacement.Space, Is.SameAs(FreeMovementSpace.Instance));
            Assert.That(Bootstrap.MainCamera.orthographic, Is.False);

            Views.Exit();
            Assert.That(Views.IsActive, Is.False);
            Assert.That(Views.Rig, Is.Null);
            Assert.That(Bootstrap.Displacement.Space, Is.SameAs(FreeMovementSpace.Instance));

            Assert.That(changes.Select(profile => profile?.Id), Is.EqualTo(new ViewModeId?[]
            {
                ViewModeId.OverTheShoulder, ViewModeId.TopDown2D, ViewModeId.FirstPerson, null,
            }));
        }

        /// <summary>
        /// D6 的检验:加一个新档位只需要加一份档案。这里现场拼一份清单之外的档案
        /// (越肩的镜头 + 水平面约束 + 鼠标落点瞄准),不改任何玩家代码,角色照样能用它移动和瞄准。
        /// </summary>
        [UnityTest]
        public IEnumerator ViewModes_ANewModeIsJustAnotherProfile()
        {
            SpawnPlayer(Views);
            yield return WaitUntilGrounded();

            var custom = new ViewModeProfile(
                ViewModeId.TopDown3D, "viewmode.test_mix",
                CameraKind.ShoulderFollow, MovementSpaceKind.HorizontalPlane, AimKind.PointerOnScreen,
                () => new OverShoulderRig(),
                context => new PlanarMovementSpace(context.FloorHeight),
                () => new PointerPlaneAimSolver());
            Views.Enter(custom, ArenaContext());
            yield return WaitFrames(CameraSettleFrames);
            Assert.That(Views.Current, Is.SameAs(custom));

            // 前进键仍然是"远离镜头"。
            var forward = Planar(Bootstrap.MainCamera.transform.forward).normalized;
            var start = Player.Position;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.5f);
            Release(Keyboard.wKey);
            yield return WaitFrames(10);
            var moved = Planar(Player.Position - start);
            Assert.That(moved.magnitude, Is.GreaterThan(1f));
            Assert.That(Vector3.Angle(moved, forward), Is.LessThan(2f));

            // 活动空间约束来自档案:这份档案是水平面,所以跳不起来。
            var height = Player.Position.y;
            yield return Tap(Keyboard.spaceKey);
            yield return WaitFrames(10);
            Assert.That(Player.Position.y, Is.EqualTo(height).Within(1e-4f));
        }

        /// <summary>三个部件必须成套:只给一部分是配置错误。</summary>
        [Test]
        public void ViewModeProfile_RequiresAllThreePartsOrNone()
        {
            Assert.Throws<ArgumentException>(() => new ViewModeProfile(
                ViewModeId.TopDown3D, "viewmode.broken",
                CameraKind.FixedHighAngle, MovementSpaceKind.Full3D, AimKind.PointerOnGround,
                () => new FirstPersonRig()));

            var declared = ViewModeCatalog.Get(ViewModeId.SideScroll2D);
            Assert.That(declared.IsImplemented, Is.False);
            Assert.Throws<NotSupportedException>(() => declared.CreateCameraRig());
            Assert.Throws<NotSupportedException>(() => declared.CreateAimSolver());
        }

        /// <summary>退出销毁顺序：角色先于视角控制器被销毁时，Exit 必须安全停用装置，不抛空引用（独立包退出栈）。</summary>
        [UnityTest]
        public IEnumerator ViewModeProfile_ExitAfterSubjectDestroyed_DeactivatesWithoutThrowing()
        {
            SpawnPlayer(Views);
            yield return WaitUntilGrounded();
            Views.Enter(ViewModeId.OverTheShoulder, ArenaContext());
            yield return WaitFrames(3);
            Assert.That(Views.IsActive, Is.True, "前提：销毁角色前已进入越肩档位。");
            Assert.That(Views.Rig, Is.Not.Null, "前提：档位装置已建立。");

            Views.enabled = false; // 只测显式 Exit（独立包在 GameBootstrap.OnDestroy 里由 Dispose 触发）。
            UnityEngine.Object.Destroy(Player.gameObject);
            yield return null;
            Assert.That(Player == null, Is.True, "前提：角色对象已被销毁。");

            Assert.That(() => Views.Exit(), Throws.Nothing);
            Assert.That(Views.IsActive, Is.False);
            Assert.That(Views.Rig, Is.Null);
            Assert.That(Bootstrap.Displacement.Space, Is.SameAs(FreeMovementSpace.Instance));
        }
    }
}
