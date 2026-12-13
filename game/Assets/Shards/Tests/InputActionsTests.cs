using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.1:输入动作资产、默认绑定、战斗与界面两张动作表(design.md D18)。
    /// 对照 platform-support 规格"键鼠输入":WASD 移动、鼠标瞄准、左键普攻、右键专属动作、Q 武器技能、
    /// E 和 R 主动技能、Shift 闪避、空格跳跃、滚轮和数字键切换武器、F 交互、Tab 构筑面板、Esc 暂停。
    /// </summary>
    public sealed class InputActionsTests : SimulatedInputTestBase
    {
        private readonly Dictionary<string, int> _performed = new Dictionary<string, int>();

        /// <summary>platform-support"键鼠输入"/场景"默认按键可完成全部操作"。</summary>
        [UnityTest]
        public IEnumerator KeyboardMouseInput_DefaultKeysTriggerEverySemanticAction()
        {
            GameInput.SetMode(InputMode.Gameplay);
            CountPerformed(GameInput.GameplayMap);
            yield return null;

            // WASD 移动:四个方向各自给出对应的移动向量。
            yield return AssertMoveKey(Keyboard.wKey, Vector2.up);
            yield return AssertMoveKey(Keyboard.sKey, Vector2.down);
            yield return AssertMoveKey(Keyboard.aKey, Vector2.left);
            yield return AssertMoveKey(Keyboard.dKey, Vector2.right);

            // 鼠标瞄准:位移转动视线,位置给不锁定鼠标的档位瞄准用。
            Set(Mouse.delta, new Vector2(12f, -7f));
            yield return null;
            Assert.That(GameInput.Look.ReadValue<Vector2>(), Is.EqualTo(new Vector2(12f, -7f)), "鼠标位移应该驱动视线动作。");
            yield return null;
            Assert.That(GameInput.Look.ReadValue<Vector2>(), Is.EqualTo(Vector2.zero), "鼠标停下后视线输入归零。");

            Set(Mouse.position, new Vector2(321f, 123f));
            yield return null;
            Assert.That(GameInput.Point.ReadValue<Vector2>(), Is.EqualTo(new Vector2(321f, 123f)));

            // 其余按键:每个键只触发它自己的那个动作。
            yield return AssertButton(Mouse.leftButton, InputNames.Gameplay.PrimaryAttack);
            yield return AssertButton(Mouse.rightButton, InputNames.Gameplay.WeaponAction);
            yield return AssertButton(Keyboard.qKey, InputNames.Gameplay.WeaponSkill);
            yield return AssertButton(Keyboard.tKey, InputNames.Gameplay.Reload);
            yield return AssertButton(Keyboard.eKey, InputNames.Gameplay.ActiveSkill1);
            yield return AssertButton(Keyboard.rKey, InputNames.Gameplay.ActiveSkill2);
            yield return AssertButton(Keyboard.leftShiftKey, InputNames.Gameplay.Dodge);
            yield return AssertButton(Keyboard.rightShiftKey, InputNames.Gameplay.Dodge);
            yield return AssertButton(Keyboard.spaceKey, InputNames.Gameplay.Jump);
            yield return AssertButton(Keyboard.digit1Key, InputNames.Gameplay.WeaponSlot1);
            yield return AssertButton(Keyboard.digit2Key, InputNames.Gameplay.WeaponSlot2);
            yield return AssertButton(Keyboard.digit3Key, InputNames.Gameplay.WeaponSlot3);
            yield return AssertButton(Keyboard.digit4Key, InputNames.Gameplay.WeaponSlot4);
            yield return AssertButton(Keyboard.fKey, InputNames.Gameplay.Interact);
            yield return AssertButton(Keyboard.tabKey, InputNames.Gameplay.BuildPanel);
            yield return AssertButton(Keyboard.escapeKey, InputNames.Gameplay.Pause);

            // 滚轮:向上是上一把,向下是下一把。
            yield return AssertScroll(120f, InputNames.Gameplay.PreviousWeapon);
            yield return AssertScroll(-120f, InputNames.Gameplay.NextWeapon);

            // 清单无遗漏:战斗动作表里的每个语义动作都被默认按键触发过。
            foreach (var action in InputNames.Gameplay.All)
            {
                Assert.That(GameplayCount(action), Is.GreaterThan(0), $"语义动作 {action} 没有被任何默认按键触发。");
            }
        }

        /// <summary>资产里的动作与清单逐个对应,不多不少;尤其没有切换视角档位或 2D/3D 的动作。</summary>
        [UnityTest]
        public IEnumerator ActionAsset_DeclaresExactlyTheSemanticActions()
        {
            yield return null;
            Assert.That(GameInput.Asset.actionMaps.Select(map => map.name), Is.EquivalentTo(new[] { InputNames.GameplayMap, InputNames.UiMap }));
            Assert.That(GameInput.GameplayMap.actions.Select(action => action.name), Is.EquivalentTo(InputNames.Gameplay.All));
            Assert.That(GameInput.UiMap.actions.Select(action => action.name), Is.EquivalentTo(InputNames.Ui.All));
        }

        /// <summary>默认绑定按规格:逐个动作核对绑定的控件路径。</summary>
        [UnityTest]
        public IEnumerator ActionAsset_DefaultBindingsMatchTheSpecList()
        {
            yield return null;
            var expected = new Dictionary<string, string[]>
            {
                { InputNames.Gameplay.Move, new[] { "<Keyboard>/w", "<Keyboard>/s", "<Keyboard>/a", "<Keyboard>/d" } },
                { InputNames.Gameplay.Look, new[] { "<Mouse>/delta" } },
                { InputNames.Gameplay.Point, new[] { "<Mouse>/position" } },
                { InputNames.Gameplay.PrimaryAttack, new[] { "<Mouse>/leftButton" } },
                { InputNames.Gameplay.WeaponAction, new[] { "<Mouse>/rightButton" } },
                { InputNames.Gameplay.WeaponSkill, new[] { "<Keyboard>/q" } },
                { InputNames.Gameplay.Reload, new[] { "<Keyboard>/t" } },
                { InputNames.Gameplay.ActiveSkill1, new[] { "<Keyboard>/e" } },
                { InputNames.Gameplay.ActiveSkill2, new[] { "<Keyboard>/r" } },
                { InputNames.Gameplay.Dodge, new[] { "<Keyboard>/shift" } },
                { InputNames.Gameplay.Jump, new[] { "<Keyboard>/space" } },
                { InputNames.Gameplay.PreviousWeapon, new[] { "<Mouse>/scroll/up" } },
                { InputNames.Gameplay.NextWeapon, new[] { "<Mouse>/scroll/down" } },
                { InputNames.Gameplay.WeaponSlot1, new[] { "<Keyboard>/1" } },
                { InputNames.Gameplay.WeaponSlot2, new[] { "<Keyboard>/2" } },
                { InputNames.Gameplay.WeaponSlot3, new[] { "<Keyboard>/3" } },
                { InputNames.Gameplay.WeaponSlot4, new[] { "<Keyboard>/4" } },
                { InputNames.Gameplay.Interact, new[] { "<Keyboard>/f" } },
                { InputNames.Gameplay.BuildPanel, new[] { "<Keyboard>/tab" } },
                { InputNames.Gameplay.Pause, new[] { "<Keyboard>/escape" } },
            };

            Assert.That(expected.Keys, Is.EquivalentTo(InputNames.Gameplay.All), "测试里的期望表要覆盖全部语义动作。");
            foreach (var pair in expected)
            {
                var action = GameInput.GameplayMap.FindAction(pair.Key, true);
                var paths = action.bindings.Where(binding => !binding.isComposite).Select(binding => binding.path).ToArray();
                Assert.That(paths, Is.EquivalentTo(pair.Value), $"动作 {pair.Key} 的默认绑定与规格不符。");
            }
        }

        /// <summary>D18:战斗与界面两张动作表互斥,启动时是界面模式。</summary>
        [UnityTest]
        public IEnumerator ActionMaps_GameplayAndUiAreMutuallyExclusive()
        {
            Assert.That(GameInput.Mode, Is.EqualTo(InputMode.Ui), "启动(主菜单)时应该处于界面模式。");
            Assert.That(GameInput.UiMap.enabled, Is.True);
            Assert.That(GameInput.GameplayMap.enabled, Is.False);

            CountPerformed(GameInput.GameplayMap);
            CountPerformed(GameInput.UiMap);
            var modes = new List<InputMode>();
            GameInput.ModeChanged += modes.Add;

            // 界面模式下:Esc 是"取消",不会触发战斗动作表里的"暂停";左键是界面点击,不是普攻。
            yield return Tap(Keyboard.escapeKey);
            yield return Tap(Mouse.leftButton);
            Assert.That(UiCount(InputNames.Ui.Cancel), Is.EqualTo(1));
            Assert.That(UiCount(InputNames.Ui.Click), Is.GreaterThan(0));
            Assert.That(GameplayCount(InputNames.Gameplay.Pause), Is.Zero);
            Assert.That(GameplayCount(InputNames.Gameplay.PrimaryAttack), Is.Zero);

            GameInput.SetMode(InputMode.Gameplay);
            Assert.That(GameInput.GameplayMap.enabled, Is.True);
            Assert.That(GameInput.UiMap.enabled, Is.False);
            yield return null;

            yield return Tap(Keyboard.escapeKey);
            Assert.That(GameplayCount(InputNames.Gameplay.Pause), Is.EqualTo(1));
            Assert.That(UiCount(InputNames.Ui.Cancel), Is.EqualTo(1), "战斗模式下界面动作表不应该再响应。");

            GameInput.SetMode(InputMode.Ui);
            Assert.That(GameInput.GameplayMap.enabled, Is.False);
            Assert.That(GameInput.UiMap.enabled, Is.True);
            Assert.That(modes, Is.EqualTo(new[] { InputMode.Gameplay, InputMode.Ui }));
        }

        /// <summary>D18:操作提示里的按键名取自当前绑定。</summary>
        [UnityTest]
        public IEnumerator BindingDisplayName_ComesFromTheCurrentBinding()
        {
            yield return null;
            Assert.That(GameInput.GetBindingDisplayName(GameInput.Interact), Is.EqualTo("F"));
            Assert.That(GameInput.GetBindingDisplayName(GameInput.WeaponSkill), Is.EqualTo("Q"));

            // 绑定换了之后提示跟着变(以后的重绑定界面走的就是这条路)。
            GameInput.Interact.ApplyBindingOverride(0, "<Keyboard>/g");
            Assert.That(GameInput.GetBindingDisplayName(GameInput.Interact), Is.EqualTo("G"));
        }

        private void CountPerformed(InputActionMap map)
        {
            foreach (var action in map.actions)
            {
                var key = Key(map.name, action.name);
                _performed[key] = 0;
                action.performed += _ => _performed[key]++;
            }
        }

        private static string Key(string map, string action) => $"{map}/{action}";

        private int GameplayCount(string action) => _performed[Key(InputNames.GameplayMap, action)];

        private int UiCount(string action) => _performed[Key(InputNames.UiMap, action)];

        private IEnumerator AssertMoveKey(ButtonControl key, Vector2 expected)
        {
            Press(key);
            yield return null;
            Assert.That(GameInput.Move.ReadValue<Vector2>(), Is.EqualTo(expected), $"按住 {key.displayName} 时的移动向量不对。");
            Release(key);
            yield return null;
            Assert.That(GameInput.Move.ReadValue<Vector2>(), Is.EqualTo(Vector2.zero), $"松开 {key.displayName} 后移动向量应该归零。");
        }

        private IEnumerator AssertButton(ButtonControl button, string expectedAction)
        {
            var before = new Dictionary<string, int>(_performed);
            yield return Tap(button);
            AssertOnlyActionPerformed(before, expectedAction, button.path);
        }

        private IEnumerator AssertScroll(float amount, string expectedAction)
        {
            var before = new Dictionary<string, int>(_performed);
            Set(Mouse.scroll, new Vector2(0f, amount));
            yield return null;
            yield return null;
            AssertOnlyActionPerformed(before, expectedAction, $"滚轮 {amount}");
        }

        private void AssertOnlyActionPerformed(Dictionary<string, int> before, string expectedAction, string source)
        {
            var expectedKey = Key(InputNames.GameplayMap, expectedAction);
            Assert.That(_performed[expectedKey], Is.EqualTo(before[expectedKey] + 1), $"{source} 应该触发一次 {expectedAction}。");
            foreach (var pair in before)
            {
                if (pair.Key != expectedKey)
                {
                    Assert.That(_performed[pair.Key], Is.EqualTo(pair.Value), $"{source} 不应该触发 {pair.Key}。");
                }
            }
        }
    }
}
