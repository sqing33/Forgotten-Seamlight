using System;
using System.Collections.Generic;
using Shards.Core.Localization;
using Shards.Game.Characters;
using Shards.Game.UI;
using UnityEngine.UIElements;

namespace Shards.Game.Camp
{
    /// <summary>营地界面当前要显示的内容;只读快照,由流程在每次刷新时给出。</summary>
    public sealed class CampView
    {
        public CampLoadout Loadout { get; set; }
        public CampLastRun Last { get; set; }

        /// <summary>能不能出发;不能出发的理由由 <see cref="Notice"/> 给出。</summary>
        public bool CanDepart { get; set; }

        /// <summary>有没有可以继续的未完成局。</summary>
        public bool CanResume { get; set; }

        /// <summary>存档或内容方面的外部提示;没有时为空。</summary>
        public string Notice { get; set; }

        /// <summary>本次启动以来是否进过练习(进过后按钮改成"重看练习")。</summary>
        public bool PracticeSeen { get; set; }

    }

    /// <summary>
    /// 营地界面(J01、C02):查看角色、初始技能、专属被动、装备容量和难度,选择初始武器,
    /// 进入练习、出发、继续未完成的局、打开设置或回主菜单。只发送意图,不持有局状态,也不写存档。
    /// </summary>
    public sealed class CampScreen : UiScreen
    {
        private CampText _text;
        private CampView _view;
        private VisualElement _prepare, _loadout;
        private Label _notice, _loadoutStatus, _last, _lastRetry;
        private readonly List<Button> _weaponButtons = new List<Button>();
        private readonly List<Label> _weaponNotes = new List<Label>();

        public override string TreePath => "UI/Camp/Camp";

        /// <summary>进入练习。</summary>
        public Action Practice { get; set; }

        /// <summary>按当前准备出发。</summary>
        public Action Depart { get; set; }

        /// <summary>继续未完成的局。</summary>
        public Action Resume { get; set; }

        /// <summary>打开设置。</summary>
        public Action Settings { get; set; }

        /// <summary>回主菜单。</summary>
        public Action Back { get; set; }

        /// <summary>点了一件初始武器。</summary>
        public Action<string> Toggle { get; set; }

        protected override void OnCreate()
        {
            _prepare = Require<VisualElement>("camp-prepare");
            _loadout = Require<VisualElement>("camp-loadout");
            _notice = Require<Label>("camp-notice");
            _loadoutStatus = Require<Label>("camp-loadout-status");
            _last = Require<Label>("camp-last");
            _lastRetry = Require<Label>("camp-last-retry");
            Click("camp-practice", () => Practice?.Invoke());
            Click("camp-depart", () => Depart?.Invoke());
            Click("camp-continue", () => Resume?.Invoke());
            Click("camp-settings", () => Settings?.Invoke());
            Click("camp-back", () => Back?.Invoke());
        }

        private void Click(string name, Action action)
        {
            var button = Require<Button>(name);
            button.clicked += () =>
            {
                // 指针松开前界面可能已经收起:忽略旧界面上排队的事件。
                if (IsOpen && Ui.TopModal == this) action();
            };
        }

        /// <summary>用新的内容刷新整个界面。</summary>
        public void Present(CampText text, CampView view)
        {
            _text = text ?? throw new ArgumentNullException(nameof(text));
            _view = view ?? throw new ArgumentNullException(nameof(view));
            if (Root == null) return;
            text.Set(Require<Label>("camp-title"), "camp.title");
            text.Set(Require<Label>("camp-subtitle"), "camp.subtitle");
            text.Set(Require<Label>("camp-section-prepare"), "camp.section.prepare");
            text.Set(Require<Label>("camp-section-loadout"), "camp.section.loadout");
            var lastHeading = Require<Label>("camp-section-last");
            text.Set(lastHeading, "camp.section.last");
            text.Set(Require<Button>("camp-practice"), view.PracticeSeen ? "camp.practice.again" : "camp.practice");
            text.Set(Require<Button>("camp-settings"), "camp.settings");
            text.Set(Require<Button>("camp-back"), "camp.back");
            text.Set(Require<Button>("camp-continue"), "camp.continue");

            _notice.text = view.Notice ?? string.Empty;
            _notice.style.display = string.IsNullOrEmpty(view.Notice) ? DisplayStyle.None : DisplayStyle.Flex;

            _prepare.Clear();
            Row("camp.prepare.character", PlayableCharacters.Selected.NameKey);
            Row("camp.prepare.skill", "camp.value.none");
            Row("camp.prepare.passive", "camp.value.none");
            Row("camp.prepare.capacity", "camp.capacity.value", CapacityArgs());
            Row("camp.prepare.difficulty", "camp.difficulty.dynamic");

            var loadout = view.Loadout;
            _loadout.Clear();
            _weaponButtons.Clear();
            _weaponNotes.Clear();
            if (loadout != null)
            {
                for (int i = 0; i < loadout.Options.Count; i++)
                {
                    var option = loadout.Options[i];
                    var cell = new VisualElement { name = "camp-weapon-cell-" + i };
                    cell.AddToClassList("camp-weapon");
                    var button = new Button { name = "camp-weapon-" + i };
                    button.AddToClassList(UiTheme.ButtonClass);
                    button.AddToClassList("camp-weapon-button");
                    button.AddToClassList(option.Selected ? UiTheme.ButtonSelectedClass : option.Authorized ? UiTheme.ButtonPrimaryClass : "camp-weapon-locked");
                    text.Set(button, option.NameKey);
                    button.clicked += () =>
                    {
                        if (IsOpen && Ui.TopModal == this) Toggle?.Invoke(option.Id);
                    };
                    var note = new Label { name = "camp-weapon-note-" + i };
                    note.AddToClassList(UiTheme.TextClass);
                    note.AddToClassList(UiTheme.TextSmallClass);
                    note.AddToClassList(UiTheme.TextDimClass);
                    text.Set(note, option.Selected ? "camp.loadout.selected" : option.Authorized ? "camp.loadout.available" : "camp.loadout.locked");
                    cell.Add(button);
                    cell.Add(note);
                    _loadout.Add(cell);
                    _weaponButtons.Add(button);
                    _weaponNotes.Add(note);
                }
            }

            if (loadout != null)
            {
                var args = new LocArgs { { "count", loadout.SelectedCount }, { "capacity", loadout.Capacity },
                    { "missing", Math.Max(0, loadout.Capacity - loadout.SelectedCount) },
                    { "extra", Math.Max(0, loadout.SelectedCount - loadout.Capacity) } };
                text.Set(_loadoutStatus, loadout.StatusKey, args);
                _loadoutStatus.EnableInClassList("shards-text--warning", !loadout.IsComplete);
            }

            var last = view.Last;
            bool hasLast = last != null && last.HasResult;
            lastHeading.style.display = hasLast ? DisplayStyle.Flex : DisplayStyle.None;
            _last.style.display = hasLast ? DisplayStyle.Flex : DisplayStyle.None;
            _lastRetry.style.display = hasLast && last.Failed ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasLast)
            {
                text.Set(_last, "camp.last.summary", new LocArgs
                {
                    { "outcome", text.Format("camp.outcome." + last.Outcome) },
                    { "layer", last.Layer },
                    { "runs", last.SettledRuns },
                });
                text.Set(_lastRetry, "camp.last.retry");
            }

            var depart = Require<Button>("camp-depart");
            bool retry = hasLast && last.Failed;
            text.Set(depart, retry ? "camp.depart.retry" : "camp.depart");
            depart.SetEnabled(view.CanDepart);
            var continueButton = Require<Button>("camp-continue");
            continueButton.style.display = view.CanResume ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Row(string labelKey, string valueKey, IReadOnlyDictionary<string, object> args = null)
        {
            var row = new VisualElement();
            row.AddToClassList("camp-row");
            var label = new Label();
            label.AddToClassList(UiTheme.TextClass);
            label.AddToClassList(UiTheme.TextDimClass);
            _text.Set(label, labelKey);
            var value = new Label();
            value.AddToClassList(UiTheme.TextClass);
            value.AddToClassList("camp-row-value");
            _text.Set(value, valueKey, args);
            row.Add(label);
            row.Add(value);
            _prepare.Add(row);
        }

        private LocArgs CapacityArgs() => new LocArgs
        {
            { "weapons", _capacity[0] }, { "mods", _capacity[1] }, { "relics", _capacity[2] }, { "skills", _capacity[3] },
        };

        private readonly int[] _capacity = new int[4];

        /// <summary>装备容量来自内容数据:武器、模组储备、遗物、主动技能。</summary>
        public void SetCapacity(int weapons, int mods, int relics, int skills)
        {
            _capacity[0] = weapons;
            _capacity[1] = mods;
            _capacity[2] = relics;
            _capacity[3] = skills;
        }
    }
}
