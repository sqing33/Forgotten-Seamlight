using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Input;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 7.7:跨档位一致性——同一组语义输入在三个档位下触发相同的动作,前进输入总是远离镜头,
    /// 2D 俯视下的跳跃输入不产生任何动作。对应 view-modes 规格"统一的操作语义""视角由房间决定"。
    /// </summary>
    public sealed class CrossModeConsistencyTests : GameplayTestBase
    {
        /// <summary>第一阶段的三个档位,按"从越肩房间走进 2D 俯视房间,再进第一人称房间"的顺序。</summary>
        private static readonly ViewModeId[] Modes =
        {
            ViewModeId.OverTheShoulder, ViewModeId.TopDown2D, ViewModeId.FirstPerson,
        };

        private readonly List<string> _performed = new List<string>();

        private Camera Camera => Bootstrap.MainCamera;

        /// <summary>
        /// view-modes"统一的操作语义"/场景"攻击键跨档位一致":从越肩第三人称房间进入 2D 俯视房间(再进第一人称房间),
        /// 普攻、专属动作、武器技能和闪避仍由原来的按键触发;其余语义动作的按键同样不随档位改变。
        /// </summary>
        [UnityTest]
        public IEnumerator SameKeys_TriggerTheSameActions_AfterWalkingFromAnOverShoulderRoomIntoATopDown2DRoom()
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

            var dodgeDistances = new List<float>();
            var dodges = 0;
            Player.Controller.Dodged += _ => dodges++;
            var interactions = 0;
            Player.Interactor.Interacted += _ => interactions++;
            var interactable = Arena.Interactables[2];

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
                // (回到场地中间、面朝北再闪:上面逐个按键时已经闪过一次,不回去会撞上围墙;
                // 用鼠标瞄准的档位把鼠标指到角色北边,否则角色面朝别处、背后是平台。)
                Player.Teleport(Vector3.up * Arena.FloorHeight);
                yield return WaitFrames(3);
                Set(Mouse.position, (Vector2)Camera.WorldToScreenPoint(Player.AimOrigin + Vector3.forward * 3f));
                yield return WaitFrames(20);
                yield return WaitUntilGrounded();
                var before = Player.Position;
                var dodgesBefore = dodges;
                yield return Tap(Keyboard.leftShiftKey);
                Assert.That(dodges, Is.EqualTo(dodgesBefore + 1), $"{mode}:闪避键应该让角色闪避。");
                yield return WaitGameSeconds(Combat.Config.Dodge.TotalDuration + FrameSeconds * 2f);
                dodgeDistances.Add(Planar(Player.Position - before).magnitude);

                // 交互键在每个档位都与面前的可交互物互动。
                Player.Teleport(interactable.InteractionPoint + Vector3.back * 1.2f);
                yield return WaitFrames(20);
                var interactionsBefore = interactions;
                yield return Tap(Keyboard.fKey);
                Assert.That(interactions, Is.EqualTo(interactionsBefore + 1), $"{mode}:交互键应该与附近的可交互物互动。");
            }

            Debug.Log($"[Shards][Test] 三个档位下一次闪避的位移:{string.Join("、", dodgeDistances.Select(d => d.ToString("F3")))} 米。");
            foreach (var distance in dodgeDistances)
            {
                Assert.That(distance, Is.EqualTo(Player.Config.Dodge.Distance).Within(0.02f), "同一个闪避键在每个档位走出同样的距离。");
            }
        }

        /// <summary>
        /// view-modes"统一的操作语义"/场景"前进键远离镜头":在任一有对应活动方向的档位下按前进键,角色朝远离镜头的方向移动。
        /// </summary>
        [UnityTest]
        public IEnumerator ForwardKey_MovesTheCharacterAwayFromTheCamera_InAllThreeViewModes()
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
        public IEnumerator JumpKey_JumpsInThe3DModes_AndProducesNoActionAtAllInTopDown2D()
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
            var interactable = Arena.Interactables[2];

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
                Player.Teleport(interactable.InteractionPoint + Vector3.back * 1.2f);
                yield return WaitFrames(20);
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

        private void AssertSameView(ViewModeId mode, ViewModeProfile profile, ICameraRig rig, Shards.Game.Movement.IMovementSpace space, bool orthographic, string when)
        {
            Assert.That(Views.Current, Is.SameAs(profile), $"{mode}:{when},档位变了。");
            Assert.That(Views.Rig, Is.SameAs(rig), $"{mode}:{when},镜头装置变了。");
            Assert.That(Bootstrap.Displacement.Space, Is.SameAs(space), $"{mode}:{when},活动空间变了。");
            Assert.That(Camera.orthographic, Is.EqualTo(orthographic), $"{mode}:{when},投影方式变了。");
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
