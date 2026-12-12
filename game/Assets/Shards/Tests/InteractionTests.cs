using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Input;
using Shards.Game.Interaction;
using Shards.Game.TestFixtures;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.6:交互系统(同一个键、范围内选中面对或最近的一个并标示、发出提示事件)。
    /// 对应 player-character 规格"交互"。
    /// </summary>
    public sealed class InteractionTests : GameplayTestBase
    {
        private readonly List<InteractionPrompt> _shown = new List<InteractionPrompt>();
        private int _hidden;
        private FixedCameraView _view;

        private TestInteractable First => Arena.Interactables[0];

        private TestInteractable Second => Arena.Interactables[1];

        private TestInteractable Far => Arena.Interactables[2];

        /// <summary>player-character"交互"/场景"靠近显示提示":角色走到可交互物旁边,发出"按交互键"的提示。</summary>
        [UnityTest]
        public IEnumerator Interaction_WalkingUpToAnInteractable_ShowsThePrompt()
        {
            // 从远处正对着第一个可交互物走过去。
            var range = Bootstrap.Tuning.Player.Interaction.Range;
            yield return SpawnAt(First.InteractionPoint + Vector3.back * (range + 3f), Vector3.forward);
            Assert.That(Player.Interactor.Current, Is.Null, "离得远时不应该有交互目标。");
            Assert.That(_shown, Is.Empty, "离得远时不应该有提示。");
            Assert.That(First.IsFocused, Is.False);

            Press(Keyboard.wKey);
            for (var i = 0; i < 240 && _shown.Count == 0; i++)
            {
                yield return null;
            }

            Release(Keyboard.wKey);
            yield return WaitFrames(10);

            Assert.That(_shown, Has.Count.EqualTo(1), "走近后应该发出一次提示。");
            var prompt = _shown[0];
            Assert.That(prompt.Target, Is.SameAs(First));
            Assert.That(prompt.PromptKey, Is.EqualTo(TestInteractable.TestPromptKey));
            Assert.That(prompt.KeyName, Is.EqualTo("F"), "提示里的按键名取自交互键当前的绑定。");
            Assert.That(Player.Interactor.CurrentPrompt.HasValue, Is.True);
            Assert.That(First.IsFocused, Is.True, "交互目标应该被标示出来。");
            Assert.That(Planar(First.InteractionPoint - Player.Position).magnitude, Is.LessThanOrEqualTo(range + 1e-3f));

            // 走开之后提示消失、标示取消。
            Press(Keyboard.sKey);
            yield return WaitGameSeconds(1f);
            Release(Keyboard.sKey);
            yield return WaitFrames(10);
            Assert.That(_hidden, Is.EqualTo(1), "离开范围后应该通知隐藏提示。");
            Assert.That(Player.Interactor.Current, Is.Null);
            Assert.That(Player.Interactor.CurrentPrompt.HasValue, Is.False);
            Assert.That(First.IsFocused, Is.False);
        }

        /// <summary>
        /// player-character"交互"/场景"多个目标时选中最近的":两件可交互物都在范围内,
        /// 只有一件被标示为当前交互目标,按交互键只与这一件互动。
        /// </summary>
        [UnityTest]
        public IEnumerator Interaction_TwoInRange_OnlyTheNearestIsMarked_AndTheKeyInteractsOnlyWithIt()
        {
            // 站在两件之间靠近第二件的位置,背对它们(都不算"面对"),所以按距离选。
            var between = Vector3.Lerp(First.InteractionPoint, Second.InteractionPoint, 0.7f) + Vector3.back * 0.9f;
            yield return SpawnAt(between, Vector3.back);
            var range = Bootstrap.Tuning.Player.Interaction.Range;
            var toFirst = Planar(First.InteractionPoint - Player.Position).magnitude;
            var toSecond = Planar(Second.InteractionPoint - Player.Position).magnitude;
            Assert.That(toFirst, Is.LessThan(range), "夹具摆放:第一件应该在交互范围内。");
            Assert.That(toSecond, Is.LessThan(toFirst), "夹具摆放:第二件应该更近。");

            Assert.That(Player.Interactor.Current, Is.SameAs(Second), "应该选中距离最近的那一件。");
            Assert.That(FocusedItems(), Is.EqualTo(new[] { Second }), "只有当前交互目标被标示。");
            Assert.That(_shown.Select(prompt => prompt.Target), Is.EqualTo(new IInteractable[] { Second }));

            var interacted = new List<IInteractable>();
            Player.Interactor.Interacted += interacted.Add;
            yield return Tap(Keyboard.fKey);
            Assert.That(Second.InteractCount, Is.EqualTo(1), "交互键应该与当前交互目标互动。");
            Assert.That(First.InteractCount, Is.Zero, "交互键不应该碰到范围内的另一件。");
            Assert.That(Far.InteractCount, Is.Zero);
            Assert.That(interacted, Is.EqualTo(new IInteractable[] { Second }));

            // 走到更靠近第一件的位置,目标换成第一件,同一时刻仍然只有一件被标示。
            Player.Teleport(Vector3.Lerp(First.InteractionPoint, Second.InteractionPoint, 0.2f) + Vector3.back * 0.9f);
            yield return WaitFrames(5);
            Assert.That(Player.Interactor.Current, Is.SameAs(First));
            Assert.That(FocusedItems(), Is.EqualTo(new[] { First }));
            yield return Tap(Keyboard.fKey);
            Assert.That(First.InteractCount, Is.EqualTo(1));
            Assert.That(Second.InteractCount, Is.EqualTo(1));
        }

        /// <summary>player-character"交互":范围内有多个时,角色面对的那一个优先于距离更近的。</summary>
        [UnityTest]
        public IEnumerator Interaction_TwoInRange_TheOneBeingFacedWinsOverTheNearerOne()
        {
            // 靠近第一件,但面朝第二件。
            var position = Vector3.Lerp(First.InteractionPoint, Second.InteractionPoint, 0.3f) + Vector3.back * 0.9f;
            yield return SpawnAt(position, Second.InteractionPoint - position);
            var toFirst = Planar(First.InteractionPoint - Player.Position).magnitude;
            var toSecond = Planar(Second.InteractionPoint - Player.Position).magnitude;
            Assert.That(toFirst, Is.LessThan(toSecond), "夹具摆放:第一件更近。");
            Assert.That(toSecond, Is.LessThan(Bootstrap.Tuning.Player.Interaction.Range));

            Assert.That(Player.Interactor.Current, Is.SameAs(Second), "面对的那一件应该被选中,即使另一件更近。");
            Assert.That(FocusedItems(), Is.EqualTo(new[] { Second }));

            // 转身面向第一件,目标跟着换。
            _view.AimDirection = Planar(First.InteractionPoint - Player.Position);
            yield return WaitFrames(20);
            Assert.That(Player.Interactor.Current, Is.SameAs(First));
            Assert.That(FocusedItems(), Is.EqualTo(new[] { First }));

            yield return Tap(Keyboard.fKey);
            Assert.That(First.InteractCount, Is.EqualTo(1));
            Assert.That(Second.InteractCount, Is.Zero);
        }

        /// <summary>不可用的可交互物(例如已经用过的恢复点)不会被选中,交互键对它不起作用。</summary>
        [UnityTest]
        public IEnumerator Interaction_SingleUseTarget_CannotBeUsedTwice()
        {
            Far.SingleUse = true;
            yield return SpawnAt(Far.InteractionPoint + Vector3.back * 1f, Vector3.forward);
            Assert.That(Player.Interactor.Current, Is.SameAs(Far));

            yield return Tap(Keyboard.fKey);
            Assert.That(Far.InteractCount, Is.EqualTo(1));
            Assert.That(Player.Interactor.Current, Is.Null, "用过之后不再是交互目标。");
            Assert.That(Far.IsFocused, Is.False);
            Assert.That(_hidden, Is.EqualTo(1));

            yield return Tap(Keyboard.fKey);
            Assert.That(Far.InteractCount, Is.EqualTo(1), "同一个一次性目标不能重复使用。");
        }

        /// <summary>D18:界面模式下(暂停类界面打开时)交互键不触发互动。</summary>
        [UnityTest]
        public IEnumerator Interaction_InUiMode_TheKeyDoesNothing()
        {
            yield return SpawnAt(First.InteractionPoint + Vector3.back * 1f, Vector3.forward);
            Assert.That(Player.Interactor.Current, Is.SameAs(First));

            GameInput.SetMode(InputMode.Ui);
            yield return Tap(Keyboard.fKey);
            Assert.That(First.InteractCount, Is.Zero);

            GameInput.SetMode(InputMode.Gameplay);
            yield return null;
            yield return Tap(Keyboard.fKey);
            Assert.That(First.InteractCount, Is.EqualTo(1));
        }

        private IEnumerator SpawnAt(Vector3 position, Vector3 facing)
        {
            _shown.Clear();
            _hidden = 0;
            facing = Planar(facing).normalized;
            _view = SpawnPlayerWithFixedCamera(0f, position);
            _view.AimDirection = facing;
            Player.SnapFacing(facing);
            Player.Interactor.PromptShown += _shown.Add;
            Player.Interactor.PromptHidden += () => _hidden++;
            yield return WaitUntilGrounded();
            yield return WaitFrames(3);
        }

        private TestInteractable[] FocusedItems() => Arena.Interactables.Where(item => item.IsFocused).ToArray();
    }
}
