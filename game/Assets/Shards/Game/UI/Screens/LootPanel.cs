using System;
using Shards.Core.Build;
using Shards.Core.Localization;
using Shards.Core.Weapons;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>选奖、替换、构筑共用的模态框和物品卡。靠近地面武器只显示卡片,不捕获输入。</summary>
    internal sealed class LootPanel : UiScreen
    {
        private readonly Action<LootPanel> _render;
        private readonly bool _preview;
        private VisualElement _columns;

        public LootPanel(Action<LootPanel> render, bool preview = false)
        {
            _render = render;
            _preview = preview;
        }

        public override string TreePath => "UI/Screens/LootPanel";
        public override bool PausesGame => !_preview;
        public VisualElement Footer => Require<VisualElement>("loot-footer");
        public UiText Text => Ui.Text;

        protected override void OnCreate()
        {
            _columns = Require<VisualElement>("loot-columns");
            if (_preview)
            {
                Require<VisualElement>("loot-scrim").style.display = DisplayStyle.None;
                _columns = new VisualElement { pickingMode = PickingMode.Ignore };
                _columns.AddToClassList("loot-preview");
                Root.Add(_columns);
                return;
            }

            Require<Button>("loot-cancel").clicked += Close;
        }

        protected override void OnOpen() => Refresh();
        protected override void OnCancel() => Close();

        public void Refresh()
        {
            _columns.Clear();
            _render(this);
        }

        public void Title(string key, LocArgs args = null) => Text.Set(Require<Label>("loot-title"), key, args);
        public void Hint(string key, LocArgs args = null) => Text.Set(Require<Label>("loot-hint"), key, args);

        public ScrollView Column(out VisualElement column)
        {
            column = Box(_columns, "loot-column");
            var list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("loot-scroll");
            column.Add(list);
            return list;
        }

        public Button ActionButton(VisualElement parent, string name, string key, Action clicked, LocArgs args = null)
        {
            var button = new Button { name = name };
            button.AddToClassList(UiTheme.ButtonClass);
            Text.Set(button, key, args);
            button.clicked += () =>
            {
                // 弹窗被覆盖、刷新或关闭后,旧控件的迟到事件不能再提交。
                if (Ui.TopModal == this && button.enabledInHierarchy && Root.Contains(button))
                {
                    clicked();
                }
            };
            parent.Add(button);
            return button;
        }

        public Label Line(VisualElement parent, string key, LocArgs args = null, string style = null)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(UiTheme.TextClass);
            if (style != null)
            {
                label.AddToClassList(style);
            }

            Text.Set(label, key, args);
            parent.Add(label);
            return label;
        }

        public void Section(VisualElement parent, string key, LocArgs args = null)
        {
            Line(parent, key, args, UiTheme.HeadingClass).AddToClassList("loot-section");
        }

        private static VisualElement Box(VisualElement parent, string style)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList(style);
            parent.Add(box);
            return box;
        }

        public VisualElement Card(ItemCard item, VisualElement parent = null)
        {
            var card = Box(parent ?? _columns, "loot-card");
            var name = Line(card, item.NameKey, style: UiTheme.HeadingClass);
            name.AddToClassList(UiTheme.RarityClass(item.Rarity.ToString()));
            var tags = Box(card, "loot-tags");
            Line(tags, item.RarityNameKey, style: UiTheme.RarityClass(item.Rarity.ToString()));
            Line(tags, item.Weapon?.TypeNameKey ?? item.KindNameKey, style: UiTheme.TextDimClass);
            foreach (var tag in item.Tags)
            {
                Line(tags, tag.NameKey, style: UiTheme.TextFriendlyClass);
            }

            if (item.ShownLevel > 0)
            {
                Line(tags, item.IsUpgrade ? "loot.upgrade" : "loot.level",
                    new LocArgs().With("level", item.ShownLevel).With("max", item.MaxLevel), UiTheme.TextPositiveClass);
            }

            foreach (var preview in item.ActivatesResonances)
            {
                Line(card, "loot.activates", new LocArgs().With("tag", Text.Format(preview.Tag.NameKey)).With("tier", preview.Tier), UiTheme.TextPositiveClass);
                Line(card, preview.TierDef.DescKey, preview.TierDef.CreateLocArgs());
            }

            foreach (var preview in item.ActivatesCombinations)
            {
                Line(card, "loot.comboHint", new LocArgs().With("combo", Text.Format(preview.Def.NameKey)), UiTheme.TextPositiveClass);
                Line(card, preview.Def.DescKey, preview.Def.CreateLocArgs());
            }

            foreach (var part in item.Texts)
            {
                if (part.LabelKey != null)
                {
                    Line(card, part.LabelKey, style: UiTheme.TextFriendlyClass);
                }

                Line(card, part.TextKey, part.Args);
            }

            if (item.Comparison != null)
            {
                Compare(card, item.Comparison);
            }

            return card;
        }

        private void Compare(VisualElement card, WeaponComparison comparison)
        {
            if (comparison.Current != null)
            {
                Line(card, "loot.compared", new LocArgs().With("name", Text.Format(comparison.Current.NameKey)), UiTheme.TextDimClass);
            }
            else if (comparison.Candidate.Weapon.IsHeld)
            {
                Line(card, "loot.held", style: UiTheme.TextFriendlyClass);
            }

            foreach (var row in comparison.Rows)
            {
                var stat = Box(card, "loot-stat");
                Line(stat, row.NameKey, style: UiTheme.TextSmallClass);
                string key = row.Verdict switch
                {
                    StatVerdict.Higher => "loot.higher",
                    StatVerdict.Lower => "loot.lower",
                    StatVerdict.Equal => "loot.equal",
                    _ => "loot.value",
                };
                string color = row.IsBetter == true ? UiTheme.TextPositiveClass : row.IsBetter == false ? UiTheme.TextWarningClass : null;
                Line(stat, key, new LocArgs().With("value", row.Value).With("other", row.OtherValue), color);
            }
        }
    }
}
