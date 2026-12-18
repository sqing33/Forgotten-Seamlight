using System;
using Shards.Core.Localization;
using Shards.Game.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>阅读与无障碍偏好界面。字号即时作用于整张 UI，高对比度即时作用于当前 UI。
    /// WP-21 起还可改色觉辅助方案、闪烁强度、画面后处理强度与按住类操作切换。</summary>
    public sealed class ReadingPreferencesScreen : UiScreen
    {
        public const string Path = "UI/Screens/ReadingPreferences";
        private readonly ReadingPreferences _reading;
        private readonly SettingsService _service;
        private Button[] _scaleButtons;
        private Toggle _contrast;
        private Label _scaleValue;
        private Button[] _colorButtons;
        private Slider _flash;
        private Slider _postProcess;
        private Toggle _holdToggle;
        private SettingsFocusNavigation _focus;

        public ReadingPreferencesScreen(ReadingPreferences reading, SettingsService service)
        {
            _reading = reading ?? throw new ArgumentNullException(nameof(reading));
            _service = service;
        }

        private GameSettings Settings => _service?.Settings;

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
            _colorButtons = new[]
            {
                BindColorVision("color-vision-off", ColorVisionMode.Off),
                BindColorVision("color-vision-protanopia", ColorVisionMode.Protanopia),
                BindColorVision("color-vision-deuteranopia", ColorVisionMode.Deuteranopia),
                BindColorVision("color-vision-tritanopia", ColorVisionMode.Tritanopia),
            };
            _flash = Require<Slider>("flash-strength");
            _flash.RegisterValueChangedCallback(evt =>
            {
                if (Settings != null) Settings.FlashStrength = evt.newValue;
            });
            _postProcess = Require<Slider>("post-process-strength");
            _postProcess.RegisterValueChangedCallback(evt =>
            {
                if (Settings != null) Settings.PostProcessStrength = evt.newValue;
            });
            _holdToggle = Require<Toggle>("hold-to-toggle");
            _holdToggle.RegisterValueChangedCallback(evt =>
            {
                if (Settings != null) Settings.HoldToToggle = evt.newValue;
            });
            Require<Button>("reset-defaults").clicked += () =>
            {
                _reading.ResetToDefaults();
                var settings = Settings;
                if (settings != null)
                {
                    settings.ColorVision = settings.Config.ColorVisionDefault;
                    settings.FlashStrength = settings.Config.FlashStrengthDefault;
                    settings.PostProcessStrength = settings.Config.PostProcessStrengthDefault;
                    settings.HoldToToggle = settings.Config.HoldToToggleDefault;
                }
                Apply();
            };
            Require<Button>("back").clicked += Close;
        }

        protected override void OnOpen()
        {
            _reading.Changed += Refresh;
            if (Settings != null) Settings.Changed += Refresh;
            Refresh();
            Apply();
            _focus = SettingsFocusNavigation.For(Ui);
            _focus.Track(Root, Close);
        }

        protected override void OnClose()
        {
            _reading.Changed -= Refresh;
            if (Settings != null) Settings.Changed -= Refresh;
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

        private Button BindColorVision(string name, ColorVisionMode mode)
        {
            var button = Require<Button>(name);
            button.userData = mode;
            button.clicked += () =>
            {
                if (Settings != null) Settings.ColorVision = mode;
                Refresh();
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

            var settings = Settings;
            if (settings == null) return;
            foreach (var button in _colorButtons)
            {
                button.EnableInClassList(UiTheme.ButtonSelectedClass, (ColorVisionMode)button.userData == settings.ColorVision);
            }
            _flash.SetValueWithoutNotify(settings.FlashStrength);
            _postProcess.SetValueWithoutNotify(settings.PostProcessStrength);
            _holdToggle.SetValueWithoutNotify(settings.HoldToToggle);
            ShowPercent(Require<Label>("flash-strength-value"), settings.FlashStrength);
            ShowPercent(Require<Label>("post-process-strength-value"), settings.PostProcessStrength);
        }

        private void ShowPercent(Label label, float value)
        {
            Ui.Text.Set(label, "settings.value.percent", new LocArgs { { "value", Mathf.RoundToInt(value * 100f) } });
        }

        private void Apply()
        {
            ReadingPresentation.Install(Ui, _reading);
            Refresh();
        }
    }
}
