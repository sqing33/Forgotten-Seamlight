using System;
using System.Collections.Generic;
using Shards.Game.UI;
using UnityEngine.UIElements;

namespace Shards.Game.Camp
{
    /// <summary>练习步骤面板:列出七项操作,标出已完成、当前和待做。只读,不接收点击。</summary>
    public sealed class PracticeHud : UiScreen
    {
        private CampText _text;
        private VisualElement _steps;
        private Label _hint;
        private readonly List<VisualElement> _rows = new List<VisualElement>();
        private readonly List<Label> _marks = new List<Label>();
        private readonly List<Label> _lines = new List<Label>();
        private string _shown;

        public override string TreePath => "UI/Camp/PracticeHud";

        protected override void OnCreate()
        {
            Root.Query().ForEach(element => element.pickingMode = PickingMode.Ignore);
            _steps = Require<VisualElement>("practice-steps");
            _hint = Require<Label>("practice-hint");
        }

        public void Bind(CampText text)
        {
            _text = text ?? throw new ArgumentNullException(nameof(text));
            text.Set(Require<Label>("practice-title"), "camp.practice.title");
            text.Set(Require<Label>("practice-intro"), "camp.practice.intro");
            _shown = null;
        }

        /// <summary>刷新步骤:每行文字、当前步与完成数;全部完成时在末尾加一行收尾说明。</summary>
        public void Present(IReadOnlyList<string> lines, int current, int done, string hint, string closing)
        {
            if (_text == null) return;
            string signature = string.Join("\n", lines) + "|" + current + "|" + done + "|" + hint + "|" + closing;
            if (signature == _shown) return;
            _shown = signature;
            int rows = lines.Count + (string.IsNullOrEmpty(closing) ? 0 : 1);
            while (_rows.Count < rows)
            {
                var row = new VisualElement();
                row.AddToClassList("camp-step");
                var mark = new Label();
                mark.AddToClassList(UiTheme.TextClass);
                mark.AddToClassList("camp-step-mark");
                var line = new Label();
                line.AddToClassList(UiTheme.TextClass);
                line.AddToClassList("camp-step-text");
                row.Add(mark);
                row.Add(line);
                _steps.Add(row);
                _rows.Add(row);
                _marks.Add(mark);
                _lines.Add(line);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                bool visible = i < rows;
                _rows[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                bool finished = i < lines.Count && i < done;
                bool isCurrent = i == current;
                _rows[i].EnableInClassList("camp-step--done", finished);
                _rows[i].EnableInClassList("camp-step--current", isCurrent);
                _text.Set(_marks[i], finished ? "camp.practice.mark.done" : "camp.practice.mark.todo");
                _lines[i].text = i < lines.Count ? lines[i] : closing;
            }

            _text.Set(_hint, "camp.practice.skipHint", new Shards.Core.Localization.LocArgs { { "pause", hint } });
        }
    }

    /// <summary>练习暂停页:继续练习,或跳过练习回营地。练习没有"放弃本局",也不会保存退出。</summary>
    public sealed class PracticePauseScreen : UiScreen
    {
        public override string TreePath => "UI/Camp/PracticePause";

        public override bool PausesGame => true;

        /// <summary>跳过练习。</summary>
        public Action Skip { get; set; }

        protected override void OnCreate()
        {
            Require<UnityEngine.UIElements.Button>("practice-resume").clicked += Close;
            Require<UnityEngine.UIElements.Button>("practice-skip").clicked += () =>
            {
                if (IsOpen && Ui.TopModal == this) Skip?.Invoke();
            };
        }

        protected override void OnCancel() => Close();

        public void Bind(CampText text)
        {
            text.Set(Require<Label>("practice-pause-title"), "camp.practice.pause.title");
            text.Set(Require<Label>("practice-pause-body"), "camp.practice.pause.body");
            text.Set(Require<Button>("practice-resume"), "camp.practice.resume");
            text.Set(Require<Button>("practice-skip"), "camp.practice.skip");
        }
    }
}
