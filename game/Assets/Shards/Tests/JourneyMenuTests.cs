using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Run;
using Shards.Game.Input;
using Shards.Game.UI;
using Shards.Game.UI.Screens;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    public sealed class JourneyMenuTests : SimulatedInputTestBase
    {
        private UiRoot Ui => Bootstrap.Ui;
        private VisualElement Hud => Ui.GetLayer(UiLayer.Hud);

        protected override IEnumerator OnSceneReady()
        {
            // 清掉正式入口可能已展示的非模态标题页，测试仅驱动自己的回调。
            GameInput.SetMode(InputMode.Gameplay);
            GameInput.SetMode(InputMode.Ui);
            yield return WaitFrames(2);
        }

        [UnityTest]
        public IEnumerator Main_IsNotModal_SettingsReturnAndStartRemovesTitleBeforeCallback()
        {
            using var menus = new JourneyMenus(Bootstrap);
            var starts = 0;
            menus.ShowMain(() =>
            {
                Assert.That(Hud.Q<Button>("main-start"), Is.Null);
                starts++;
            });
            Assert.That(Ui.IsModalOpen, Is.False);
            Assert.That(Hud.Q<Button>("main-exit"), Is.Not.Null);
            yield return Click("main-settings");
            Assert.That(Ui.TopModal, Is.TypeOf<SettingsScreen>());
            yield return Click("back");
            Assert.That(Ui.IsModalOpen, Is.False);
            Assert.That(starts, Is.Zero);
            yield return Click("main-start");
            Assert.That(starts, Is.EqualTo(1));
            menus.ShowMain(() => starts++);
            GameInput.SetMode(InputMode.Gameplay);
            Assert.That(Hud.Q<Button>("main-start"), Is.Null);
            Assert.That(GameInput.Mode, Is.EqualTo(InputMode.Gameplay));
        }

        [UnityTest]
        public IEnumerator Pause_SubpagesAndCanceledAbandonStayPaused_OnlyConfirmationEndsRun()
        {
            using var menus = new JourneyMenus(Bootstrap);
            GameInput.SetMode(InputMode.Gameplay);
            var abandoned = false;
            menus.Pause(() => Ui.PushModal(new SettingsScreen(Bootstrap.Settings, Bootstrap.SettingsService)), () =>
            {
                Assert.That(Ui.IsModalOpen, Is.False);
                abandoned = true;
            });
            var pause = Ui.TopModal;
            Assert.That(pause.Root.Q<Label>("pause-rule").text, Is.EqualTo(Ui.Text.Format("world.pastoral.rule.desc")));
            foreach (var name in new[] { "pause-rules", "pause-controls", "pause-settings", "pause-build" })
            {
                yield return Click(name);
                Assert.That(Ui.Modals.Count, Is.EqualTo(2));
                Assert.That(Bootstrap.TimeControl.IsPaused, Is.True);
                if (name == "pause-rules")
                    Assert.That(Labels(Ui.TopModal.Root), Does.Contain(Ui.Text.Format("world.pastoral.rule.desc")));
                if (name == "pause-controls")
                    Assert.That(Labels(Ui.TopModal.Root), Does.Contain(GameInput.GetBindingDisplayName(GameInput.WeaponSkill)));
                yield return Click("back");
                Assert.That(Ui.TopModal, Is.SameAs(pause));
                Assert.That(Bootstrap.TimeControl.IsPaused, Is.True);
            }

            yield return Click("pause-abandon");
            yield return Click("abandon-cancel");
            Assert.That(abandoned, Is.False);
            Assert.That(Ui.TopModal, Is.SameAs(pause));
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.True);
            yield return Click("pause-abandon");
            yield return Click("abandon-yes");
            Assert.That(abandoned, Is.True);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.False);
            Assert.That(GameInput.Mode, Is.EqualTo(InputMode.Gameplay));
        }

        [UnityTest]
        public IEnumerator Leave_CancelKeepsChoice_ConfirmClosesOnceBeforeEntering()
        {
            using var menus = new JourneyMenus(Bootstrap);
            var count = 0;
            menus.ConfirmLeave(() => count++);
            menus.ConfirmLeave(() => count++);
            Assert.That(Ui.Modals.Count, Is.EqualTo(1));
            yield return Click("leave-cancel");
            Assert.That(count, Is.Zero);
            menus.ConfirmLeave(() =>
            {
                Assert.That(Ui.IsModalOpen, Is.False);
                count++;
            });
            yield return Click("leave-yes");
            Assert.That(count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator IntroAndHints_AreNonBlocking_UseCurrentBindings_AndClearOnReturn()
        {
            using var menus = new JourneyMenus(Bootstrap);
            GameInput.PrimaryAttack.ApplyBindingOverride(0, "<Keyboard>/g");
            GameInput.SetMode(InputMode.Gameplay);
            menus.Intro();
            menus.Banner(Bootstrap.Localizer.Get("world.pastoral.name"), 4f);
            menus.Hint(ViewModeId.FirstPerson, true);
            var hint = Hud.Q<Label>("journey-hint");
            Assert.That(hint.text, Does.Contain("G").And.Contain(GameInput.GetBindingDisplayName(GameInput.Jump)));
            Assert.That(hint.text, Does.Contain(GameInput.GetBindingDisplayName(GameInput.Move)));
            Assert.That(hint.text, Does.Contain(Bootstrap.Localizer.Get("viewmode.first_person.hint")));
            Assert.That(Hud.Q<Label>("journey-intro").text, Does.Contain("裂源"));
            Assert.That(hint.pickingMode, Is.EqualTo(PickingMode.Ignore));
            Assert.That(Ui.IsModalOpen, Is.False);
            Assert.That(GameInput.Mode, Is.EqualTo(InputMode.Gameplay));
            menus.Hint(ViewModeId.TopDown2D, true);
            Assert.That(hint.text, Does.Contain("不能跳跃").And.Not.Contain(GameInput.GetBindingDisplayName(GameInput.Jump)));
            menus.Hint(ViewModeId.FirstPerson, false);
            Assert.That(hint.text, Does.Not.Contain(GameInput.GetBindingDisplayName(GameInput.Move)));
            menus.Pause(() => { }, () => { });
            yield return Click("pause-resume");
            Assert.That(Ui.IsModalOpen, Is.False);
            GameInput.SetMode(InputMode.Ui);
            menus.ShowMain(() => { });
            Assert.That(Hud.Q<Label>("journey-hint"), Is.Null);
        }

        [UnityTest]
        public IEnumerator Results_ReadSnapshotAndSeed_OnlyVictoryShowsEnding_BothExitsPopFirst()
        {
            using var menus = new JourneyMenus(Bootstrap);
            var context = Bootstrap.Combat.Context;
            var run = RunState.Start(context.Content, 123UL, new PlayerBuild(context, context.CreatePlayer("summary", 100f)));
            run.EnterDoor(0);
            run.Tick(65.8f);
            run.PlayerDied();
            var restarted = false;
            menus.ShowResult(run.Result, () => restarted = !Ui.IsModalOpen, () => Assert.Fail());
            yield return WaitFrames(2);
            var root = Ui.TopModal.Root;
            var seed = root.Q<Label>("results-seed");
            Assert.That(seed.text, Does.Contain(run.Result.SeedText));
            Assert.That(seed.worldBound.width, Is.GreaterThan(0f));
            Assert.That(root.Q<Label>("results-rooms").text, Is.EqualTo("1"));
            Assert.That(root.Q<Label>("results-time").text, Is.EqualTo("01:05"));
            Assert.That(root.Q<Label>("results-ending").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            foreach (var weapon in run.Result.Weapons)
                Assert.That(Labels(root), Does.Contain(Bootstrap.Localizer.Get(weapon.Def.NameKey)));
            yield return Click("results-again");
            Assert.That(restarted, Is.True);

            var won = run.PlayAgain(124UL, new PlayerBuild(context, context.CreatePlayer("winner", 100f)));
            for (var i = 0; i < 12 && !won.IsEnded; i++)
            {
                won.EnterDoor(0);
                if (won.Phase == RunPhase.InRoom) won.CompleteRoom();
            }
            Assert.That(won.Outcome, Is.EqualTo(RunOutcome.Victory));
            var returned = false;
            menus.ShowResult(won.Result, () => Assert.Fail(), () => returned = !Ui.IsModalOpen);
            yield return WaitFrames(2);
            var ending = Ui.TopModal.Root.Q<Label>("results-ending");
            Assert.That(ending.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(ending.text, Does.Contain("裂源"));
            yield return Click("results-menu");
            Assert.That(returned, Is.True);
        }

        private static string Labels(VisualElement root) => string.Join("\n", root.Query<Label>().ToList().Select(label => label.text));

        private IEnumerator Click(string name)
        {
            yield return WaitFrames(2);
            var button = (Ui.TopModal?.Root ?? Hud).Q<Button>(name);
            Assert.That(button, Is.Not.Null, name);
            var center = button.worldBound.center * (Screen.height / Ui.PanelSize.y);
            Set(Mouse.position, new Vector2(center.x, Screen.height - center.y));
            yield return null;
            UiInputPump.Pump();
            Press(Mouse.leftButton);
            yield return null;
            UiInputPump.Pump();
            Release(Mouse.leftButton);
            yield return null;
            UiInputPump.Pump();
            yield return null;
        }
    }
}
