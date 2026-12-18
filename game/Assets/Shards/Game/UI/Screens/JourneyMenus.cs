using System;
using System.Collections.Generic;
using System.Linq;
using Shards.Core.Localization;
using Shards.Core.Narrative;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Input;
using Shards.Game.Progress;
using Shards.Game.Views;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>一局前后的菜单和战斗中可叠加的暂停页。只发送选择意图，不持有或推进局状态。</summary>
    public sealed class JourneyMenus : IDisposable
    {
        private readonly GameBootstrap _boot;
        private readonly List<UiScreen> _owned = new List<UiScreen>();
        private readonly JourneyNotices _notices = new JourneyNotices();
        private readonly JourneyStory _story = new JourneyStory();
        private Page _main;
        private Page _pause;
        private Page _leave;
        private ViewModeId? _hintMode;
        private bool _hintFirst;
        private UiRoot Ui => _boot.Ui;

        public JourneyMenus(GameBootstrap boot)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            InputSystem.onActionChange += OnBindingsChanged;
        }

        /// <summary>键位被重绑后,还在画面上的教学提示换成新按键名。</summary>
        private void OnBindingsChanged(object action, InputActionChange change)
        {
            if (change != InputActionChange.BoundControlsChanged || !_hintMode.HasValue)
            {
                return;
            }

            _notices.UpdateText("journey-hint", ModeHint(ViewModeCatalog.Get(_hintMode.Value), _hintFirst));
        }

        /// <summary>收起主菜单页(供非按钮触发的正式入口使用,例如回放驱动或后续整合按钮)。</summary>
        public void CloseMain() => _main?.Close();

        public void ShowMain(Action start, Action crossing = null, Action resume = null, string notice = null,
            string resumeKey = null, bool newRunEnabled = true, Action archive = null, Action camp = null, Action journey = null)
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
            _main.Root.Q<Button>("main-start").SetEnabled(newRunEnabled);
            var continueButton = _main.Root.Q<Button>("main-continue");
            if (continueButton != null)
            {
                if (resume == null) continueButton.style.display = DisplayStyle.None;
                else
                {
                    if (!string.IsNullOrEmpty(resumeKey)) Ui.Text.Set(continueButton, resumeKey);
                    _main.Click("main-continue", resume, close: true);
                }
            }
            var crossingButton = _main.Root.Q<Button>("main-crossing");
            if (crossing == null) crossingButton.style.display = DisplayStyle.None;
            else
            {
                _main.Click("main-crossing", crossing, close: true);
                crossingButton.SetEnabled(newRunEnabled);
            }
            var noticeLabel = _main.Root.Q<Label>("main-notice");
            if (noticeLabel != null)
            {
                if (string.IsNullOrEmpty(notice)) noticeLabel.style.display = DisplayStyle.None;
                else
                {
                    noticeLabel.text = notice;
                    noticeLabel.style.display = DisplayStyle.Flex;
                }
            }
            var storyButton = _main.Root.Q<Button>("main-story");
            if (storyButton != null)
            {
                if (archive == null) storyButton.style.display = DisplayStyle.None;
                else _main.Click("main-story", archive);
            }
            var journeyButton = _main.Root.Q<Button>("main-journey");
            if (journeyButton != null)
            {
                if (journey == null) journeyButton.style.display = DisplayStyle.None;
                else
                {
                    _main.Click("main-journey", journey, close: true);
                    journeyButton.SetEnabled(newRunEnabled);
                }
            }
            var campButton = _main.Root.Q<Button>("main-camp");
            if (campButton != null)
            {
                if (camp == null) campButton.style.display = DisplayStyle.None;
                else _main.Click("main-camp", camp, close: true);
            }
            var creditsButton = _main.Root.Q<Button>("main-credits");
            if (creditsButton != null) _main.Click("main-credits", ShowCredits);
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

        public void Pause(Action openBuild, Action abandon, Action saveExit = null, Action archive = null)
        {
            if (_pause?.IsOpen == true)
            {
                return;
            }

            var page = Push(new Page("JourneyPause"));
            _pause = page;
            // 同一层可能跨世界，暂停页和规则页共用当前房间的世界定义；未知世界回退田园，不抛异常。
            var worldId = _boot.Journey?.Run?.CurrentRoom?.WorldId ?? "world.pastoral";
            if (!_boot.Combat.Content.Worlds.TryGet(worldId, out var world))
                _boot.Combat.Content.Worlds.TryGet("world.pastoral", out world);
            if (world == null) return;
            Ui.Text.Set(page.Root.Q<Label>("pause-world"), "journey.world", WorldNames(world));
            Ui.Text.Set(page.Root.Q<Label>("pause-rule"), world.RuleDescKey);
            page.Click("pause-resume", page.Close);
            page.Click("pause-build", openBuild);
            page.Click("pause-rules", () => Rules(world));
            page.Click("pause-controls", Controls);
            var storyButton = page.Root.Q<Button>("pause-story");
            if (storyButton != null)
            {
                if (archive == null) storyButton.style.display = DisplayStyle.None;
                else page.Click("pause-story", archive);
            }
            page.Click("pause-settings", Settings);
            var saveButton = page.Root.Q<Button>("pause-save-exit");
            if (saveButton != null)
            {
                if (saveExit == null) saveButton.style.display = DisplayStyle.None;
                else page.Click("pause-save-exit", saveExit);
            }
            page.Click("pause-abandon", () => Confirm("abandon", () =>
            {
                page.Close();
                abandon();
            }));
        }

        public void SaveFailed(string messageKey, Action retry)
        {
            var page = Push(new Page("JourneyDialog"));
            Ui.Text.Set(page.Root.Q<Label>("dialog-title"), "journey.save.failed");
            page.Line(Ui.Text.Format(messageKey));
            var back = page.Root.Q<Button>("back");
            back.name = "save-cancel";
            Ui.Text.Set(back, "ui.common.cancel");
            page.Click("save-cancel", page.Close);
            var confirm = page.Root.Q<Button>("confirm");
            confirm.name = "save-retry";
            confirm.style.display = DisplayStyle.Flex;
            Ui.Text.Set(confirm, "journey.save.retry");
            page.Click("save-retry", retry, close: true);
        }

        public void ChooseArchive(IReadOnlyList<ProgressArchive> archives, Action<string> pick)
        {
            var page = Push(new Page("JourneyDialog"));
            Ui.Text.Set(page.Root.Q<Label>("dialog-title"), "journey.save.archiveTitle");
            page.Line(Ui.Text.Format("journey.save.archive"));
            var back = page.Root.Q<Button>("back");
            back.name = "archive-cancel";
            Ui.Text.Set(back, "ui.common.cancel");
            page.Click("archive-cancel", page.Close, close: true);
            page.Root.Q<Button>("confirm").style.display = DisplayStyle.None;
            var body = page.Root.Q<ScrollView>("dialog-body");
            for (var i = 0; i < archives.Count; i++)
            {
                if (!archives[i].CanRestore) continue;
                var id = archives[i].Id;
                page.Line(id, UiTheme.TextDimClass);
                var button = new Button();
                button.name = "archive-restore-" + i;
                button.AddToClassList("shards-button");
                button.AddToClassList("journey-action");
                Ui.Text.Set(button, "journey.save.restore");
                button.clicked += () =>
                {
                    if (!page.IsOpen || Ui.TopModal != page) return;
                    page.Close();
                    pick(id);
                };
                body.Add(button);
            }
        }

        /// <summary>存档恢复/重试对话框：标题直接说明当前状态，确认执行重试或恢复，取消保留原件不动。</summary>
        public void RecoveryDialog(string titleKey, string messageKey, string confirmKey, Action confirm, Action cancel = null)
        {
            var page = Push(new Page("JourneyDialog"));
            Ui.Text.Set(page.Root.Q<Label>("dialog-title"), titleKey);
            if (!string.IsNullOrEmpty(messageKey)) page.Line(Ui.Text.Format(messageKey));
            var back = page.Root.Q<Button>("back");
            back.name = "recovery-cancel";
            Ui.Text.Set(back, "ui.common.cancel");
            page.Click("recovery-cancel", cancel ?? (() => { }), close: true);
            var confirmButton = page.Root.Q<Button>("confirm");
            confirmButton.name = "recovery-yes";
            confirmButton.style.display = DisplayStyle.Flex;
            Ui.Text.Set(confirmButton, confirmKey);
            page.Click("recovery-yes", confirm, close: true);
        }

        public void ShowArchive(IReadOnlyList<StoryArchiveEntry> entries, Action close = null, Action replayEnding = null)
        {
            var page = Push(new Page("JourneyDialog"));
            Ui.Text.Set(page.Root.Q<Label>("dialog-title"), "journey.story.archive");
            if (entries == null || entries.Count == 0)
            {
                page.Line(Ui.Text.Format("journey.story.empty"), UiTheme.TextDimClass);
            }
            else
            {
                for (var i = 0; i < entries.Count; i++)
                {
                    var label = page.Line(entries[i].Text);
                    label.enableRichText = false;
                }
            }
            var back = page.Root.Q<Button>("back");
            back.name = "archive-close";
            Ui.Text.Set(back, "journey.story.close");
            page.Click("archive-close", close ?? (() => { }), close: true);
            page.Root.Q<Button>("confirm").style.display = DisplayStyle.None;
            var extra = page.Root.Q<Button>("dialog-extra");
            if (extra != null)
            {
                extra.name = "archive-replay-ending";
                if (replayEnding == null) extra.style.display = DisplayStyle.None;
                else
                {
                    extra.style.display = DisplayStyle.Flex;
                    Ui.Text.Set(extra, "journey.story.replay");
                    page.Click("archive-replay-ending", replayEnding, close: true);
                }
            }
        }

        /// <summary>制作名单：主菜单与结算页共用。</summary>
        public void ShowCredits()
        {
            var page = Push(new Page("JourneyDialog"));
            Ui.Text.Set(page.Root.Q<Label>("dialog-title"), "journey.credits.title");
            foreach (var key in new[]
            {
                "journey.credits.intro", "journey.credits.design", "journey.credits.art", "journey.credits.audio",
                "journey.credits.tech", "journey.credits.font", "journey.credits.thanks",
            })
            {
                page.Line(Ui.Text.Format(key));
            }
            page.Root.Q<Button>("back").name = "credits-close";
            page.Click("credits-close", page.Close, close: true);
            page.Root.Q<Button>("confirm").style.display = DisplayStyle.None;
            var extra = page.Root.Q<Button>("dialog-extra");
            if (extra != null) extra.style.display = DisplayStyle.None;
        }

        public void ShowStory(string text, float seconds, Action done)
        {
            Ui.Show(_story, UiLayer.Overlay);
            _story.Play(text, seconds, done);
        }

        public void HideStory() => _story.Close();

        public void ConfirmLeave(Action yes)
        {
            if (_leave?.IsOpen != true)
            {
                _leave = Confirm("leave", yes);
            }
        }

        /// <summary>已存在未完成局时选择另开新局:取消保留原局,确认才放弃并重新出发(J01)。</summary>
        public void ConfirmNewRun(Action yes, Action cancel = null)
        {
            var page = Push(new Page("JourneyDialog"));
            Ui.Text.Set(page.Root.Q<Label>("dialog-title"), "journey.newrun.title");
            page.Line(Ui.Text.Format("journey.newrun.body"));
            page.Line(Ui.Text.Format("journey.results.abandonedPolicy"), UiTheme.TextDimClass);
            var back = page.Root.Q<Button>("back");
            back.name = "newrun-cancel";
            Ui.Text.Set(back, "ui.common.cancel");
            page.Click("newrun-cancel", cancel ?? (() => { }), close: true);
            var confirm = page.Root.Q<Button>("confirm");
            confirm.name = "newrun-yes";
            confirm.style.display = DisplayStyle.Flex;
            Ui.Text.Set(confirm, "journey.newrun.yes");
            page.Click("newrun-yes", yes, close: true);
        }

        private Page Confirm(string kind, Action yes)
        {
            var page = Dialog("journey." + kind + ".title");
            page.Line(Ui.Text.Format("journey." + kind + ".body"));
            // D06:主动放弃的二次确认必须显示收益政策(不发局外成长币、已见图鉴与里程碑不回退)。
            if (kind == "abandon") page.Line(Ui.Text.Format("journey.results.abandonedPolicy"), UiTheme.TextDimClass);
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

        private LocArgs WorldNames(WorldDef world) => new LocArgs
        {
            { "world", _boot.Localizer.Get(world.NameKey) },
            { "rule", _boot.Localizer.Get(world.RuleNameKey) },
        };

        private void Rules(WorldDef world)
        {
            var page = Dialog("journey.pause.rules");
            page.Line(Ui.Text.Format("journey.world", WorldNames(world)), "journey-accent");
            page.Line(Ui.Text.Format(world.RuleDescKey));
            if (world.Id == "world.pastoral")
                page.Line(Ui.Text.Format("journey.rules.tip"), UiTheme.TextDimClass);
            else if (world.Id == "world.ink")
                page.Line(Ui.Text.Format("crossing.ink"), UiTheme.TextDimClass);
            else if (world.Id == "world.papercut")
                page.Line(Ui.Text.Format("journey.field.rule.papercut"), UiTheme.TextDimClass);
            else if (world.Id == "world.ukiyo")
                page.Line(Ui.Text.Format("ukiyo.room.rule"), UiTheme.TextDimClass);
            else if (world.Id == "world.clay")
                page.Line(Ui.Text.Format("crossing.clay"), UiTheme.TextDimClass);
            else if (world.Id == "world.woodcut")
                page.Line(Ui.Text.Format("woodcut.room.rule"), UiTheme.TextDimClass);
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
                { "slots", string.Join(_boot.Localizer.Get("journey.separator"), input.WeaponSlots.Select(slot => input.GetBindingDisplayName(slot))) },
            }));
            page.Line(Ui.Text.Format("journey.controls.menus", new LocArgs
            {
                { "build", input.GetBindingDisplayName(input.BuildPanel) },
                { "pause", input.GetBindingDisplayName(input.Pause) },
            }));
        }

        public void ShowResult(RunResult result, Action restart, Action menu, bool crossing = false, Action camp = null,
            SettlementBreakdown settlement = null, int balance = 0)
        {
            ClearPages();
            var page = Push(new Page("JourneyResults", cancelable: false));
            JourneyResults.Populate(page.Root, Ui.Text, result, crossing, settlement, balance);
            page.Click("results-again", restart, close: true);
            page.Click("results-menu", menu, close: true);
            var creditsButton = page.Root.Q<Button>("results-credits");
            if (creditsButton != null) page.Click("results-credits", ShowCredits);
            var campButton = page.Root.Q<Button>("results-camp");
            if (campButton == null) return;
            if (camp == null) campButton.style.display = DisplayStyle.None;
            else page.Click("results-camp", camp, close: true);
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

        public void Intro(bool crossing = false) => Ui.Show(_notices, UiLayer.Hud).ShowLine(
            "journey-intro", Ui.Text.Format(crossing ? "crossing.intro" : "journey.intro"), 6f);

        public void Hint(ViewModeId mode, bool first)
        {
            _hintMode = mode;
            _hintFirst = first;
            Ui.Show(_notices, UiLayer.Hud).ShowLine(
                "journey-hint", ModeHint(ViewModeCatalog.Get(mode), first), first ? 6f : 3f);
        }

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
            _story.Close();
            _main?.Close();
            // 构筑、奖励等由流程所有，不能用 CloseAllModals 连带弹出。
            for (var i = _owned.Count - 1; i >= 0; i--)
            {
                _owned[i].Close();
            }
        }

        public void Dispose()
        {
            InputSystem.onActionChange -= OnBindingsChanged;
            ClearPages();
        }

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
