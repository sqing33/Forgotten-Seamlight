using System;
using Shards.Game.UI;
using UnityEngine.UIElements;

namespace Shards.Game.Camp
{
    /// <summary>
    /// 主菜单上的营地入口。整合前由营地模块自己提供:与主菜单页并排显示,主菜单页收起时自动消失。
    /// 整合把入口按钮并入主菜单后,这个界面不再创建。
    /// </summary>
    public sealed class CampEntryScreen : UiScreen
    {
        private CampText _text;
        private Label _title;
        private Button _button;

        public override string TreePath => "UI/Camp/CampEntry";

        /// <summary>玩家点了入口。</summary>
        public Action Entered { get; set; }

        protected override void OnCreate()
        {
            // 铺满图层的容器不拦截点击:主菜单的按钮要照常点得到。
            Root.Query().ForEach(element =>
            {
                if (!(element is Button)) element.pickingMode = PickingMode.Ignore;
            });
            _title = Require<Label>("camp-entry-title");
            _button = Require<Button>("camp-entry");
            _button.clicked += () =>
            {
                if (IsOpen) Entered?.Invoke();
            };
            Apply();
        }

        /// <summary>入口文字由流程在显示时给出(经过营地文字来源)。</summary>
        public void SetText(CampText text)
        {
            _text = text ?? throw new ArgumentNullException(nameof(text));
            Apply();
        }

        private void Apply()
        {
            if (_text == null || _title == null) return;
            _text.Set(_title, "camp.entry.title");
            _text.Set(_button, "camp.entry");
        }
    }
}
