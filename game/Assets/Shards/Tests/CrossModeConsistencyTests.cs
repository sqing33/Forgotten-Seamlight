using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Input;
using Shards.Game.Movement;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 7.7 + WP-06:跨档位一致性——同一组语义输入在六个档位下触发相同的动作,前进输入总是远离镜头
    /// (没有对应活动方向的 2D 横版纵深输入不产生位移),2D 俯视下的跳跃输入不产生任何动作。
    /// 对应 view-modes 规格"统一的操作语义""视角由房间决定"与 W02。
    /// </summary>
    public sealed class CrossModeConsistencyTests : GameplayTestBase
    {
        private static readonly ViewModeId[] Modes =
        {
            ViewModeId.OverTheShoulder, ViewModeId.FirstPerson, ViewModeId.TopDown3D,
            ViewModeId.SideScroll25D, ViewModeId.SideScroll2D, ViewModeId.TopDown2D,
        };

        private readonly List<string> _performed = new List<string>();

        private Camera Camera => Bootstrap.MainCamera;

        private static bool IsSideScroll(ViewModeId mode) => mode == ViewModeId.SideScroll25D || mode == ViewModeId.SideScroll2D;

        /// <summary>
        /// view-modes"统一的操作语义"/场景"攻击键跨档位一致":从越肩房间依次走进其余档位,
        /// 普攻、专属动作、武器技能和闪避仍由原来的按键触发;其余语义动作的按键同样不随档位改变。
        /// </summary>
        [UnityTest]
        public IEnumerator SameKeys_TriggerTheSameActions_AcrossAllSixViewModes()
        {
            Assert.That(ViewModeCatalog.Available.Select(profile => profile.Id), Is.EquivalentTo(Modes), "前提:这里走遍全部可用档位。");
            SpawnPlayer(Views);
            yield return null;
            foreach (var action in GameInput.GameplayMap.actions)
            {
                var name = action.name;
                action.performed += _ => _performed.Add(name);
            }

            var keys = new (ButtonControl Control, string Action)[]
            {
                (Mouse.leftButton, InputNames.Gameplay.PrimaryAttack),
                (Mouse.rightButton, InputNames.Gameplay.WeaponAction),
                (Keyboard.qKey, InputNames.Gameplay.WeaponSkill),
                (Keyboard.tKey, InputNames.Gameplay.Reload),
                (Keyboard.eKey, InputNames.Gameplay.ActiveSkill1),
                (Keyboard.rKey, InputNames.Gameplay.ActiveSkill2),
                (Keyboard.leftShiftKey, InputNames.Gameplay.Dodge),
                (Keyboard.spaceKey, InputNames.Gameplay.Jump),
                (Keyboard.digit1Key, InputNames.Gameplay.WeaponSlot1),
                (Keyboard.digit2Key, InputNames.Gameplay.WeaponSlot2),
                (Keyboard.fKey, InputNames.Gameplay.Interact),
            };

            // 2D 横版与 2.5D 横版的可交互物必须放在角色活动平面/纵深带里。
            var plane2D = TestInteractable.Create(Bootstrap.Interactions, Arena.Root, "Plane Interactable 2D",
                new Vector3(6f, Arena.FloorHeight, Arena.Bounds.center.z));
            var plane25D = TestInteractable.Create(Bootstrap.Interactions, Arena.Root, "Plane Interactable 25D",
                new Vector3(6f, Arena.FloorHeight, Arena.PlayerSpawn.z));

            var dodgeDistances = new List<float>();
            var dodges = 0;
            Player.Controller.Dodged += _ => dodges++;
            var interactions = 0;
            Player.Interactor.Interacted += _ => interactions++;

            foreach (var mode in Modes)
            {
                yield return EnterRoom(mode);

                // 每个键触发的语义动作:只有它自己的那一个,并且与别的档位相同。
                foreach (var (control, action) in keys)
                {
                    _performed.Clear();
                    yield return Tap(control);
                    yield return null;
                    Assert.That(_performed, Is.EqualTo(new[] { action }), $"{mode}:{control.path} 应该只触发 {action}。");
                    yield return WaitGameSeconds(Combat.Config.Dodge.TotalDuration + FrameSeconds * 2f);
                }

                // 闪避键在每个档位都让角色做同一件事:闪避,走出同样的距离。
                // 把角色放回活动空间中央、让瞄准与朝向指向屏幕右侧,再闪。
                Player.Teleport(CenterOfMovementSpace());
                yield return WaitFrames(3);
                yield return AimRight(mode);
                yield return WaitUntilGrounded();
                var before = Player.Position;
                var dodgesBefore = dodges;
                yield return Tap(Keyboard.leftShiftKey);
                Assert.That(dodges, Is.EqualTo(dodgesBefore + 1), $"{mode}:闪避键应该让角色闪避。");
                yield return WaitGameSeconds(Combat.Config.Dodge.TotalDuration + FrameSeconds * 2f);
                dodgeDistances.Add(Planar(Player.Position - before).magnitude);

                // 交互键在每个档位都与面前的可交互物互动。
                var interactable = mode == ViewModeId.SideScroll2D ? plane2D
                    : mode == ViewModeId.SideScroll25D ? plane25D
                    : Arena.Interactables[2];
                if (IsSideScroll(mode))
                {
                    Player.Teleport(interactable.InteractionPoint + Vector3.left * 1.2f);
                    yield return WaitFrames(5);
                    yield return AimRight(mode);
                }
                else
                {
                    Player.Teleport(interactable.InteractionPoint + Vector3.back * 1.2f);
                    yield return WaitFrames(20);
                }

                var interactionsBefore = interactions;
                yield return Tap(Keyboard.fKey);
                Assert.That(interactions, Is.EqualTo(interactionsBefore + 1), $"{mode}:交互键应该与附近的可交互物互动。");
            }

            Debug.Log($"[Shards][Test] 六个档位下一次闪避的位移:{string.Join("、", dodgeDistances.Select(d => d.ToString("F3")))} 米。");
            foreach (var distance in dodgeDistances)
            {
                Assert.That(distance, Is.EqualTo(Player.Config.Dodge.Distance).Within(0.02f), "同一个闪避键在每个档位走出同样的距离。");
            }
        }

        /// <summary>
        /// view-modes"统一的操作语义"/场景"前进键远离镜头":在任一有对应活动方向的档位下按前进键,角色朝远离镜头的方向移动;
        /// 2D 横版没有纵深,按前进/后退键不产生纵深位移,左右键仍与屏幕方向一致。
        /// </summary>
        [UnityTest]
        public IEnumerator ForwardKey_MovesTheCharacterAwayFromTheCamera_InAllSixViewModes()
        {
            SpawnPlayer(Views);
            yield return null;
            foreach (var mode in Modes)
            {
                yield return EnterRoom(mode);
                Views.SetLook(55f, 15f);
                yield return WaitFrames(CameraSettleFrames);

                // "远离镜头":镜头朝向在地面上的投影;镜头正对地面时没有这个投影,远离镜头就是画面的上方。
                var away = Planar(Camera.transform.forward);
                if (away.magnitude < 0.01f)
                {
                    away = Planar(Camera.transform.up);
                }

                away.Normalize();

                if (mode == ViewModeId.SideScroll2D)
                {
                    var space = (VerticalPlaneMovementSpace)Bootstrap.Displacement.Space;
                    var start2D = Player.Position;
                    Press(Keyboard.wKey);
                    yield return WaitGameSeconds(0.4f);
                    Release(Keyboard.wKey);
                    yield return WaitFrames(10);
                    Assert.That(Vector3.Distance(Player.Position, start2D), Is.LessThan(1e-3f), "2D 横版的前进键是纵深方向,没有对应活动方向时不应该产生位移。");
                    Assert.That(Player.Position.z, Is.EqualTo(space.PlaneZ).Within(1e-4f), "角色留在竖直平面内。");

                    var screenRight = Planar(Camera.transform.right).normalized;
                    var startRight = Player.Position;
                    Press(Keyboard.dKey);
                    yield return WaitGameSeconds(0.4f);
                    Release(Keyboard.dKey);
                    yield return WaitFrames(10);
                    var rightMove = Planar(Player.Position - startRight);
                    Assert.That(rightMove.magnitude, Is.GreaterThan(1f), "2D 横版的右方向键应该让角色移动。");
                    Assert.That(Vector3.Angle(rightMove, screenRight), Is.LessThan(1f), "2D 横版的移动方向与屏幕右方一致。");
                    continue;
                }

                var start = Player.Position;
                Press(Keyboard.wKey);
                yield return WaitGameSeconds(0.5f);
                Release(Keyboard.wKey);
                yield return WaitFrames(15);
                var forwardMove = Planar(Player.Position - start);
                Assert.That(forwardMove.magnitude, Is.GreaterThan(2f), $"{mode}:前进键应该让角色移动。");
                Assert.That(Vector3.Angle(forwardMove, away), Is.LessThan(1.5f), $"{mode}:前进键应该让角色远离镜头。");

                // 画面上看也是"往里走":透视镜头下角色离镜头所在的位置更远,俯视镜头下角色朝画面上方走。
                var viewportDelta = Camera.WorldToViewportPoint(start + forwardMove) - Camera.WorldToViewportPoint(start);
                Assert.That(Camera.orthographic ? viewportDelta.y : viewportDelta.z, Is.GreaterThan(0f), $"{mode}:在画面上应该是远离镜头的方向。");

                start = Player.Position;
                Press(Keyboard.sKey);
                yield return WaitGameSeconds(0.5f);
                Release(Keyboard.sKey);
                yield return WaitFrames(15);
                Assert.That(Vector3.Angle(Planar(Player.Position - start), -away), Is.LessThan(1.5f), $"{mode}:后退键应该让角色朝镜头走来。");
            }
        }

        /// <summary>
        /// view-modes"统一的操作语义":跳跃键在每个档位都是跳跃;在没有对应活动方向的档位(2D 俯视)下,
        /// 这个输入不产生位移,也不产生任何别的动作。
        /// </summary>
        [UnityTest]
        public IEnumerator JumpKey_JumpsInFiveModes_AndProducesNoActionAtAllInTopDown2D()
        {
            SpawnPlayer(Views);
            yield return null;
            var jumps = 0;
            var dodges = 0;
            var interactions = 0;
            Player.Motor.Jumped += () => jumps++;
            Player.Controller.Dodged += _ => dodges++;
            Player.Interactor.Interacted += _ => interactions++;
            foreach (var action in GameInput.GameplayMap.actions)
            {
                var name = action.name;
                action.performed += _ => _performed.Add(name);
            }

            foreach (var mode in Modes)
            {
                yield return EnterRoom(mode);
                yield return WaitUntilGrounded();
                Player.Teleport(CenterOfMovementSpace());
                yield return WaitUntilGrounded();
                var before = Player.Position;
                var healthBefore = Player.Health;
                var jumpsBefore = jumps;
                _performed.Clear();

                Press(Keyboard.spaceKey);
                var peak = 0f;
                for (var i = 0; i < 20; i++)
                {
                    yield return null;
                    peak = Mathf.Max(peak, Player.Position.y - before.y);
                }

                Release(Keyboard.spaceKey);
                yield return WaitFrames(40);

                // 每个档位下它都只是"跳跃"这一个语义动作。
                Assert.That(_performed, Is.EqualTo(new[] { InputNames.Gameplay.Jump }), $"{mode}:跳跃键只触发跳跃这个语义动作。");
                Assert.That(dodges, Is.Zero);
                Assert.That(interactions, Is.Zero);
                Assert.That(Player.Health, Is.EqualTo(healthBefore));

                if (mode == ViewModeId.TopDown2D)
                {
                    Assert.That(jumps, Is.EqualTo(jumpsBefore), "2D 俯视下跳跃输入不应该让角色起跳。");
                    Assert.That(peak, Is.LessThan(1e-4f), "2D 俯视下跳跃输入不产生竖直位移。");
                    Assert.That(Vector3.Distance(Player.Position, before), Is.LessThan(1e-4f), "2D 俯视下跳跃输入不产生任何位移。");
                    Assert.That(Player.Controller.CurrentForcedMove, Is.Null);
                    Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.TopDown2D));
                }
                else
                {
                    Assert.That(jumps, Is.EqualTo(jumpsBefore + 1), $"{mode}:跳跃键应该让角色起跳。");
                    Assert.That(peak, Is.GreaterThan(0.5f), $"{mode}:角色应该离开地面。");
                }
            }
        }

        /// <summary>
        /// view-modes"视角由房间决定"/场景"房间内视角不变":玩家在一个房间内战斗、拾取物品或打开界面,
        /// 视角档位始终与进入房间时相同。这里把键盘上每一个键、鼠标的每个键和滚轮都按一遍。
        /// </summary>
        [UnityTest]
        public IEnumerator ViewMode_StaysWhatTheRoomSetIt_WhateverThePlayerDoesInside()
        {
            SpawnPlayer(Views);
            yield return null;
            var changes = 0;
            Views.ModeChanged += _ => changes++;
            var plane2D = TestInteractable.Create(Bootstrap.Interactions, Arena.Root, "Stay Plane Interactable 2D",
                new Vector3(-9f, Arena.FloorHeight, Arena.Bounds.center.z));
            var plane25D = TestInteractable.Create(Bootstrap.Interactions, Arena.Root, "Stay Plane Interactable 25D",
                new Vector3(-9f, Arena.FloorHeight, Arena.PlayerSpawn.z));

            foreach (var mode in Modes)
            {
                yield return EnterRoom(mode);
                var profile = Views.Current;
                var rig = Views.Rig;
                var space = Bootstrap.Displacement.Space;
                var orthographic = Camera.orthographic;
                var changesAtEntry = changes;

                // 战斗里会按到的一切:整张键盘、鼠标键、滚轮、鼠标移动。
                foreach (var key in Keyboard.allKeys)
                {
                    if (key == null)
                    {
                        continue;
                    }

                    Press(key);
                    yield return null;
                    Release(key);
                    AssertSameView(mode, profile, rig, space, orthographic, $"按下 {key.name}");
                }

                foreach (var button in new[] { Mouse.leftButton, Mouse.rightButton, Mouse.middleButton, Mouse.forwardButton, Mouse.backButton })
                {
                    yield return Tap(button);
                    AssertSameView(mode, profile, rig, space, orthographic, $"按下鼠标 {button.name}");
                }

                Set(Mouse.scroll, new Vector2(0f, 120f));
                yield return null;
                Set(Mouse.scroll, new Vector2(0f, -120f));
                yield return null;
                Set(Mouse.scroll, Vector2.zero);
                Set(Mouse.delta, new Vector2(40f, -25f));
                yield return null;
                AssertSameView(mode, profile, rig, space, orthographic, "滚轮与鼠标移动");

                // 拾取物品(与可交互物互动)。
                yield return WaitGameSeconds(Combat.Config.Dodge.TotalDuration + FrameSeconds * 2f);
                var interactable = mode == ViewModeId.SideScroll2D ? plane2D
                    : mode == ViewModeId.SideScroll25D ? plane25D
                    : Arena.Interactables[2];
                if (IsSideScroll(mode))
                {
                    Player.Teleport(interactable.InteractionPoint + Vector3.left * 1.2f);
                    yield return WaitFrames(5);
                    yield return AimRight(mode);
                }
                else
                {
                    Player.Teleport(interactable.InteractionPoint + Vector3.back * 1.2f);
                    yield return WaitFrames(20);
                }

                var interactedBefore = interactable.InteractCount;
                yield return Tap(Keyboard.fKey);
                Assert.That(interactable.InteractCount, Is.GreaterThan(interactedBefore));
                AssertSameView(mode, profile, rig, space, orthographic, "交互之后");

                // 打开界面(切到界面动作表、暂停)再回来。
                GameInput.SetMode(InputMode.Ui);
                var pause = Bootstrap.TimeControl.RequestPause("test-panel");
                yield return WaitFrames(5);
                AssertSameView(mode, profile, rig, space, orthographic, "界面打开时");
                pause.Release();
                GameInput.SetMode(InputMode.Gameplay);
                yield return WaitFrames(5);
                AssertSameView(mode, profile, rig, space, orthographic, "界面关闭之后");

                Assert.That(changes, Is.EqualTo(changesAtEntry), $"{mode}:房间内不应该发生任何档位切换。");
            }
        }

        /// <summary>
        /// view-modes"视角由房间决定"/场景"没有切换视角的按键":按键设置和操作提示里不存在切换视角档位或切换 2D/3D 的操作。
        /// 操作提示的按键名取自输入动作的绑定,所以检查全部语义动作就是检查全部可能出现的提示。
        /// </summary>
        [UnityTest]
        public IEnumerator Input_HasNoActionThatSwitchesTheViewModeOrDimension()
        {
            yield return null;
            var forbidden = new[] { "view", "camera", "perspective", "dimension", "2d", "3d", "mode", "toggle" };
            var actions = GameInput.Asset.actionMaps.SelectMany(map => map.actions).ToArray();
            Assert.That(actions, Is.Not.Empty);
            foreach (var action in actions)
            {
                var name = action.name.ToLowerInvariant();
                Assert.That(forbidden.Any(name.Contains), Is.False, $"输入动作 {action.actionMap.name}/{action.name} 看起来是切换视角的操作。");
                Assert.That(GameInput.GetBindingDisplayName(action), Is.Not.Empty);
            }

            // 语义动作的清单就是规格里的那些,没有多出来的。
            Assert.That(GameInput.GameplayMap.actions.Select(action => action.name), Is.EquivalentTo(InputNames.Gameplay.All));
            Assert.That(GameInput.UiMap.actions.Select(action => action.name), Is.EquivalentTo(InputNames.Ui.All));
        }

        private void AssertSameView(ViewModeId mode, ViewModeProfile profile, ICameraRig rig, IMovementSpace space, bool orthographic, string when)
        {
            Assert.That(Views.Current, Is.SameAs(profile), $"{mode}:{when},档位变了。");
            Assert.That(Views.Rig, Is.SameAs(rig), $"{mode}:{when},镜头装置变了。");
            Assert.That(Bootstrap.Displacement.Space, Is.SameAs(space), $"{mode}:{when},活动空间变了。");
            Assert.That(Camera.orthographic, Is.EqualTo(orthographic), $"{mode}:{when},投影方式变了。");
        }

        /// <summary>把瞄准与角色朝向指向屏幕右侧(+X),各档用各自的瞄准方式。</summary>
        private IEnumerator AimRight(ViewModeId mode)
        {
            if (Views.PointerMode == AimPointerMode.ScreenCenter)
            {
                Views.SetLook(90f, 0f);
            }
            else
            {
                // 俯视 3D 的瞄准点是地面落点:把屏幕点取在地面上的角色右侧,而不是抬高的出手高度。
                var target = mode == ViewModeId.TopDown3D
                    ? new Vector3(Player.AimOrigin.x + 3f, Arena.FloorHeight, Player.AimOrigin.z)
                    : Player.AimOrigin + Vector3.right * 3f;
                Set(Mouse.position, (Vector2)Camera.WorldToScreenPoint(target));
            }

            yield return WaitFrames(20);
            Assert.That(Vector3.Angle(Player.Facing, Vector3.right), Is.LessThan(3f), $"{mode}:朝向应该转到屏幕右侧。");
        }

        /// <summary>当前活动空间的中央位置(角色脚底)。</summary>
        private Vector3 CenterOfMovementSpace()
        {
            var space = Bootstrap.Displacement.Space;
            if (space is VerticalPlaneMovementSpace plane)
            {
                return new Vector3(0f, Arena.FloorHeight, plane.PlaneZ);
            }

            if (space is DepthBandMovementSpace band)
            {
                return new Vector3(0f, Arena.FloorHeight, (band.MinZ + band.MaxZ) * 0.5f);
            }

            return new Vector3(0f, Arena.FloorHeight, 0f);
        }

        /// <summary>像走进一个新房间那样进入档位:角色回到出生点,等它站稳、镜头稳定。</summary>
        private IEnumerator EnterRoom(ViewModeId mode)
        {
            Player.Teleport(Arena.PlayerSpawn);
            Player.SnapFacing(Vector3.forward);
            Views.Enter(mode, ArenaContext());
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);
        }
    }
}
