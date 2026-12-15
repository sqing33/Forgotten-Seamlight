using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>非模态剧情字幕。位于最上层但不进入模态栈；自动播完或点击跳过都只回调一次。</summary>
    public sealed class JourneyStory : UiScreen
    {
        private Label _text;
        private Button _skip;
        private IVisualElementScheduledItem _timer;
        private Action _done;
        private float _end;
        private bool _active;

        public override string TreePath => "UI/Screens/JourneyStory";

        protected override void OnCreate()
        {
            _text = Require<Label>("story-text");
            _skip = Require<Button>("story-skip");
            _skip.clicked += Skip;
            _timer = Root.schedule.Execute(Tick).Every(50);
        }

        public void Play(string text, float seconds, Action done)
        {
            _done = done;
            _active = true;
            _text.text = text ?? string.Empty;
            _end = Time.unscaledTime + Mathf.Max(0.5f, seconds);
            _timer.Resume();
        }

        protected override void OnOpen()
        {
            _active = false;
            _done = null;
        }

        protected override void OnClose()
        {
            _active = false;
            _done = null;
            _timer?.Pause();
        }

        private void Tick(TimerState state)
        {
            if (_active && Time.unscaledTime >= _end) Skip();
        }

        private void Skip()
        {
            if (!_active) return;
            _active = false;
            _timer.Pause();
            var done = _done;
            _done = null;
            done?.Invoke();
        }
    }
}
