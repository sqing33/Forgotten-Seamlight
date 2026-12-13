using System;
using System.Collections.Generic;
using System.Linq;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Input;
using Shards.Game.Views;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>一局前后的菜单和战斗中可叠加的暂停页。只发送选择意图，不持有或推进局状态。</summary>
    public sealed class JourneyMenus : IDisposable
    {
        private readonly GameBootstrap _boot;
        private readonly List<UiScreen> _owned = new List<UiScreen>();
        private readonly JourneyNotices _notices = new JourneyNotices();
        private Page _main;
        private Page _pause;
        private Page _leave;
        private UiRoot Ui => _boot.Ui;

        public JourneyMenus(GameBootstrap boot)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
        }

        public void ShowMain(Action start)
        {
            ClearPages();
            if (_boot.Input.Mode != InputMode.Ui)
            {
                return;
            }

            // 不占模态栈，也不替流程切输入。测试场地等直接接管战斗输入时，同样撤下标题页。
            _main = new Page("JourneyMain", cancelable: false);
            Ui.Show(_main, UiLayer.Hud);
            _boot.Input.ModeChanged += OnModeChanged;
            _main.Closed += OnMainClosed;
            _main.Click("main-start", start, close: true);
            _main.Click("main-settings", Settings);
            _main.Click("main-exit", () => AppExit.Quit(0));
        }

        private void OnModeChanged(InputMode mode)
        {
            if (mode != InputMode.Ui)
            {
                _main?.Close();
            }
        }

        private void OnMainClosed(UiScreen screen)
        {
            _boot.Input.ModeChanged -= OnModeChanged;
            screen.Closed -= OnMainClosed;
            _main = null;
        }

        public void Pause(Action openBuild, Action abandon)
        {
            if (_pause?.IsOpen == true)
            {
                return;
            }

            var page = Push(new Page("JourneyPause"));
            _pause = page;
            Ui.Text.Set(page.Root.Q<Label>("pause-world"), "journey.world", WorldNames());
            page.Click("pause-resume", page.Close);
            page.Click("pause-build", openBuild);
            page.Click("pause-rules", Rules);
            page.Click("pause-controls", Controls);
            page.Click("pause-settings", Settings);
            page.Click("pause-abandon", () => Confirm("abandon", () =>
            {
                page.Close();
                abandon();
            }));
        }

        public void ConfirmLeave(Action yes)
        {
            if (_leave?.IsOpen != true)
            {
                _leave = Confirm("leave", yes);
            }
        }

        private Page Confirm(string kind, Action yes)
        {
            var page = Dialog("journey." + kind + ".title");
            page.Line(Ui.Text.Format("journey." + kind + ".body"));
            var back = page.Root.Q<Button>("back");
            back.name = kind + "-cancel";
            Ui.Text.Set(back, "ui.common.cancel");
            var confirm = page.Root.Q<Button>("confirm");
            confirm.name = kind + "-yes";
            confirm.style.display = DisplayStyle.Flex;
            Ui.Text.Set(confirm, "journey." + kind + ".yes");
            page.Click(confirm.name, yes, close: true);
            return page;
        }

        private void Settings() => Push(new SettingsScreen(_boot.Settings, _boot.SettingsService));

        // P1 只有田园世界。标题与说明使用正式数据表中的同一组键。
        private LocArgs WorldNames() => new LocArgs
        {
            { "world", _boot.Localizer.Get("world.pastoral.name") },
            { "rule", _boot.Localizer.Get("world.pastoral.rule.name") },
        };

        private void Rules()
        {
            var page = Dialog("journey.pause.rules");
            page.Line(Ui.Text.Format("journey.world", WorldNames()), "journey-accent");
            page.Line(Ui.Text.Format("world.pastoral.rule.desc"));
            page.Line(Ui.Text.Format("journey.rules.tip"), UiTheme.TextDimClass);
        }

        private string ModeHint(ViewModeProfile profile, bool first)
        {
            var text = Ui.Text.Format("journey.hint.mode", new LocArgs
            {
                { "mode", _boot.Localizer.Get(profile.NameKey) },
                { "aim", _boot.Localizer.Get(profile.HintKey) },
            });
            if (!first)
            {
                return text;
            }

            var input = _boot.Input;
            text += "\n" + Ui.Text.Format("journey.hint.keys", new LocArgs
            {
                { "move", input.GetBindingDisplayName(input.Move) },
                { "attack", input.GetBindingDisplayName(input.PrimaryAttack) },
                { "dodge", input.GetBindingDisplayName(input.Dodge) },
                { "interact", input.GetBindingDisplayName(input.Interact) },
            });
            // 俯视的档案说明已写明不能跳跃，不展示不可用的跳跃键。
            if (profile.Id != ViewModeId.TopDown2D)
            {
                text += "　　" + Ui.Text.Format("journey.hint.jump", new LocArgs { { "jump", input.GetBindingDisplayName(input.Jump) } });
            }

            return text;
        }

        private void Controls()
        {
            var page = Dialog("journey.pause.controls");
            var input = _boot.Input;
            page.Line(ModeHint(_boot.Views.Current ?? ViewModeCatalog.Get(ViewModeId.OverTheShoulder), true));
            page.Line(Ui.Text.Format("journey.controls.actions", new LocArgs
            {
                { "action", input.GetBindingDisplayName(input.WeaponAction) },
                { "skill", input.GetBindingDisplayName(input.WeaponSkill) },
                { "reload", input.GetBindingDisplayName(input.Reload) },
                { "first", input.GetBindingDisplayName(input.ActiveSkill1) },
                { "second", input.GetBindingDisplayName(input.ActiveSkill2) },
            }));
            page.Line(Ui.Text.Format("journey.controls.switch", new LocArgs
            {
                { "prev", input.GetBindingDisplayName(input.PreviousWeapon) },
                { "next", input.GetBindingDisplayName(input.NextWeapon) },
                { "slots", string.Join(_boot.Localizer.Get("journey.separator"), input.WeaponSlots.Select(input.GetBindingDisplayName)) },
            }));
            page.Line(Ui.Text.Format("journey.controls.menus", new LocArgs
            {
                { "build", input.GetBindingDisplayName(input.BuildPanel) },
                { "pause", input.GetBindingDisplayName(input.Pause) },
            }));
        }

        public void ShowResult(RunResult result, Action restart, Action menu)
        {
            ClearPages();
            var page = Push(new Page("JourneyResults", cancelable: false));
            JourneyResults.Populate(page.Root, Ui.Text, result);
            page.Click("results-again", restart, close: true);
            page.Click("results-menu", menu, close: true);
        }

        public void Fatal(string message, Action menu)
        {
            ClearPages();
            var page = Dialog("journey.fatal.title", menu);
            page.Line(Ui.Text.Format("journey.fatal.body"));
            page.Line(message, UiTheme.TextDimClass).enableRichText = false;
        }

        private Page Dialog(string titleKey, Action menu = null)
        {
            var page = Push(new Page("JourneyDialog", cancelable: menu == null));
            Ui.Text.Set(page.Root.Q<Label>("dialog-title"), titleKey);
            page.Root.Q<Button>("confirm").style.display = DisplayStyle.None;
            if (menu == null)
            {
                page.Click("back", page.Close);
            }
            else
            {
                Ui.Text.Set(page.Root.Q<Button>("back"), "journey.results.menu");
                page.Click("back", menu, close: true);
            }

            return page;
        }

        /// <summary>调用方传入已经本地化的提示，例如进房的世界规则或清房反馈。</summary>
        public void Banner(string text, float seconds) => Ui.Show(_notices, UiLayer.Hud).ShowLine("journey-banner", text, seconds);

        public void Intro() => Ui.Show(_notices, UiLayer.Hud).ShowLine("journey-intro", Ui.Text.Format("journey.intro"), 6f);

        public void Hint(ViewModeId mode, bool first) => Ui.Show(_notices, UiLayer.Hud).ShowLine(
            "journey-hint", ModeHint(ViewModeCatalog.Get(mode), first), first ? 6f : 3f);

        private T Push<T>(T page) where T : UiScreen
        {
            _owned.Add(page);
            page.Closed += Forget;
            return Ui.PushModal(page);
        }

        private void Forget(UiScreen page)
        {
            page.Closed -= Forget;
            _owned.Remove(page);
            if (page == _pause) _pause = null;
            if (page == _leave) _leave = null;
        }

        private void ClearPages()
        {
            _notices.Close();
            _main?.Close();
            // 构筑、奖励等由流程所有，不能用 CloseAllModals 连带弹出。
            for (var i = _owned.Count - 1; i >= 0; i--)
            {
                _owned[i].Close();
            }
        }

        public void Dispose() => ClearPages();

        private sealed class Page : UiScreen
        {
            private readonly bool _cancelable;

            public Page(string tree, bool cancelable = true)
            {
                TreePath = "UI/Screens/" + tree;
                _cancelable = cancelable;
            }

            public override string TreePath { get; }
            public override bool PausesGame => Layer == UiLayer.Modal;

            protected override void OnCancel()
            {
                if (_cancelable) Close();
            }

            public void Click(string name, Action action, bool close = false)
            {
                Require<Button>(name).clicked += () =>
                {
                    // 指针松开前可能已经切页，忽略旧页面上排队的事件。
                    if (!IsOpen || (Layer == UiLayer.Modal ? Ui.TopModal != this : Ui.IsModalOpen)) return;
                    if (close) Close();
                    action();
                };
            }

            public Label Line(string text, string style = null)
            {
                var label = new Label(text);
                label.AddToClassList(UiTheme.TextClass);
                label.AddToClassList("journey-line");
                if (style != null) label.AddToClassList(style);
                Require<ScrollView>("dialog-body").Add(label);
                return label;
            }
        }
    }
}
