using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>三条独立的 HUD 提示。同帧到达时错开出场；新房提示直接替换旧房的同类内容。</summary>
    internal sealed class JourneyNotices : UiScreen
    {
        private sealed class Line
        {
            public Label Label;
            public float Start;
            public float End;
        }

        private IVisualElementScheduledItem _timer;
        private Line[] _lines;
        private float _lastTick;
        private float _clock;
        private float _nextStart;

        public override string TreePath => "UI/Screens/JourneyNotices";

        protected override void OnCreate()
        {
            _lines = new[]
            {
                new Line { Label = Require<Label>("journey-banner") },
                new Line { Label = Require<Label>("journey-intro") },
                new Line { Label = Require<Label>("journey-hint") },
            };
            _timer = Root.schedule.Execute(Tick).Every(40);
        }

        protected override void OnOpen()
        {
            _lastTick = Time.unscaledTime;
            _nextStart = _clock = 0f;
            _timer.Resume();
        }

        protected override void OnClose()
        {
            _timer.Pause();
            foreach (var line in _lines)
            {
                line.End = 0f;
                line.Label.style.display = DisplayStyle.None;
                line.Label.text = string.Empty;
            }
        }

        public void ShowLine(string name, string text, float seconds)
        {
            foreach (var line in _lines)
            {
                if (line.Label.name != name) continue;
                line.Label.text = text;
                if (line.End <= _clock)
                {
                    line.Start = Mathf.Max(_clock, _nextStart);
                    _nextStart = line.Start + 0.35f;
                }
                line.End = Mathf.Max(_clock, line.Start) + seconds;
                Tick();
                return;
            }
        }

        /// <summary>只换一条还在显示时段内的提示的文字,不改变它的出场与收起时间(按键重绑后刷新提示里的按键名)。</summary>
        public void UpdateText(string name, string text)
        {
            if (_lines == null)
            {
                return;
            }

            foreach (var line in _lines)
            {
                if (line.Label.name != name || line.End <= _clock)
                {
                    continue;
                }

                line.Label.text = text;
                return;
            }
        }

        private void Tick()
        {
            var now = Time.unscaledTime;
            if (!Ui.IsModalOpen) _clock += now - _lastTick;
            _lastTick = now;
            Root.style.display = Ui.IsModalOpen ? DisplayStyle.None : DisplayStyle.Flex;
            var pending = false;
            foreach (var line in _lines)
            {
                pending |= line.End > _clock;
                var visible = line.Start <= _clock && line.End > _clock;
                line.Label.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (!pending) Close();
        }
    }
}
