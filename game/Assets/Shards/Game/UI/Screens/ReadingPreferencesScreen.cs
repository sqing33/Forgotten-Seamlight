using System;
using Shards.Core.Localization;
using Shards.Game.Settings;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>阅读与无障碍偏好界面。字号即时作用于整张 UI，高对比度即时作用于当前 UI。</summary>
    public sealed class ReadingPreferencesScreen : UiScreen
    {
        public const string Path = "UI/Screens/ReadingPreferences";
        private readonly ReadingPreferences _reading;
        private readonly SettingsService _service;
        private Button[] _scaleButtons;
        private Toggle _contrast;
        private Label _scaleValue;
        private SettingsFocusNavigation _focus;

        public ReadingPreferencesScreen(ReadingPreferences reading, SettingsService service)
        {
            _reading = reading ?? throw new ArgumentNullException(nameof(reading));
            _service = service;
        }

        public override string TreePath => Path;

        protected override void OnCreate()
        {
            _scaleButtons = new[]
            {
                BindScale("text-scale-100", 1f),
                BindScale("text-scale-115", 1.15f),
                BindScale("text-scale-130", 1.3f),
            };
            _contrast = Require<Toggle>("high-contrast");
            _contrast.RegisterValueChangedCallback(evt =>
            {
                _reading.HighContrast = evt.newValue;
                Apply();
            });
            _scaleValue = Require<Label>("text-scale-value");
            Require<Button>("reset-defaults").clicked += () =>
            {
                _reading.ResetToDefaults();
                Apply();
            };
            Require<Button>("back").clicked += Close;
        }

        protected override void OnOpen()
        {
            _reading.Changed += Refresh;
            Refresh();
            Apply();
            _focus = SettingsFocusNavigation.For(Ui);
            _focus.Track(Root, Close);
        }

        protected override void OnClose()
        {
            _reading.Changed -= Refresh;
            _focus?.Untrack(Root);
            _service?.Flush();
        }

        protected override void OnCancel() => Close();

        private Button BindScale(string name, float scale)
        {
            var button = Require<Button>(name);
            button.userData = scale;
            button.clicked += () =>
            {
                _reading.TextScale = scale;
                Apply();
            };
            return button;
        }

        private void Refresh()
        {
            _contrast.SetValueWithoutNotify(_reading.HighContrast);
            _scaleValue.text = Ui.Text.Format("settings.value.multiplier", new LocArgs { { "value", _reading.TextScale } });
            foreach (var button in _scaleButtons)
            {
                Ui.Text.Set(button, "settings.value.multiplier", new LocArgs { { "value", (float)button.userData } });
                button.EnableInClassList(UiTheme.ButtonSelectedClass,
                    Math.Abs((float)button.userData - _reading.TextScale) < 0.001f);
            }
        }

        private void Apply()
        {
            ReadingPresentation.Install(Ui, _reading);
            Refresh();
        }
    }
}
