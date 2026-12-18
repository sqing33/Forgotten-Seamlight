using System;
using System.Collections.Generic;
using Shards.Game.UI;
using UnityEngine.UIElements;

namespace Shards.Game.Camp
{
    /// <summary>营地里打开的局外面板种类。</summary>
    public enum MetaPanelKind
    {
        Unlocks = 0,
        Talents = 1,
        Codex = 2,
        History = 3,
    }

    /// <summary>局外面板的一行:标题、说明、可选按钮(购买/升级/历史种子重开)。</summary>
    public sealed class MetaRow
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
        /// <summary>非空时显示操作按钮,文字来自这个本地化键。</summary>
        public string ActionLabelKey { get; set; }
        public bool Enabled { get; set; } = true;
        public string ActionKind { get; set; }
    }

    /// <summary>局外面板的只读快照,由流程每次刷新时给出。</summary>
    public sealed class MetaView
    {
        public string TitleKey { get; set; }
        public int Coins { get; set; }
        public string Summary { get; set; }
        public string Notice { get; set; }
        public List<MetaRow> Rows { get; set; } = new List<MetaRow>();
    }

    /// <summary>营地里的局外解锁/天赋/图鉴/历史面板:只显示快照并回传点击的行,不改档案。</summary>
    public sealed class MetaScreen : UiScreen
    {
        private MetaView _view;
        private Label _title, _coins, _summary, _notice;
        private ScrollView _body;
        private Action<MetaRow> _picked;

        public override string TreePath => "UI/Camp/Meta";

        protected override void OnCreate()
        {
            _title = Require<Label>("meta-title");
            _coins = Require<Label>("meta-coins");
            _summary = Require<Label>("meta-summary");
            _notice = Require<Label>("meta-notice");
            _body = Require<ScrollView>("meta-body");
            var close = Require<Button>("meta-close");
            close.clicked += () =>
            {
                if (IsOpen && Ui.TopModal == this) Close();
            };
        }

        public void Present(MetaView view, Action<MetaRow> picked)
        {
            _view = view ?? throw new ArgumentNullException(nameof(view));
            _picked = picked;
            if (Root == null) return;
            Ui.Text.Set(_title, string.IsNullOrEmpty(view.TitleKey) ? "meta.title.unlocks" : view.TitleKey);
            _coins.text = Ui.Text.Format("meta.coins", new Dictionary<string, object> { { "coins", view.Coins } });
            _summary.text = view.Summary ?? string.Empty;
            _summary.style.display = string.IsNullOrEmpty(view.Summary) ? DisplayStyle.None : DisplayStyle.Flex;
            _notice.text = view.Notice ?? string.Empty;
            _notice.style.display = string.IsNullOrEmpty(view.Notice) ? DisplayStyle.None : DisplayStyle.Flex;
            _body.Clear();
            for (int i = 0; i < view.Rows.Count; i++)
            {
                var row = view.Rows[i];
                var container = new VisualElement { name = "meta-row-" + i };
                container.AddToClassList("meta-row");
                var title = new Label(row.Title ?? string.Empty) { name = "meta-row-title-" + i };
                title.AddToClassList(UiTheme.TextClass);
                title.AddToClassList("meta-row-title");
                container.Add(title);
                var detail = new Label(row.Detail ?? string.Empty) { name = "meta-row-detail-" + i };
                detail.AddToClassList(UiTheme.TextClass);
                detail.AddToClassList(UiTheme.TextDimClass);
                container.Add(detail);
                if (!string.IsNullOrEmpty(row.ActionLabelKey))
                {
                    var button = new Button { name = "meta-action-" + i };
                    button.AddToClassList(UiTheme.ButtonClass);
                    button.AddToClassList("meta-action");
                    Ui.Text.Set(button, row.ActionLabelKey);
                    button.SetEnabled(row.Enabled);
                    var target = row;
                    button.clicked += () =>
                    {
                        if (!IsOpen || Ui.TopModal != this) return;
                        _picked?.Invoke(target);
                    };
                    container.Add(button);
                }

                _body.Add(container);
            }
        }
    }
}
