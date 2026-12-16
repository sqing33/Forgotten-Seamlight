using System;
using System.Collections;
using Shards.Core.Localization;
using Shards.Game.Screenshots;
using Shards.Game.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>
    /// 设置界面(任务 12.10,design.md D20):三项音量、镜头震动强度、伤害数字开关、鼠标灵敏度、Y 轴反转、
    /// 显示模式、垂直同步。控件直接改 <see cref="GameSettings"/>,所以修改立即生效;存盘由 <see cref="SettingsService"/> 负责。
    /// </summary>
    /// <remarks>
    /// 用法(主菜单和暂停菜单相同):<c>ui.PushModal(new SettingsScreen(bootstrap.Settings, bootstrap.SettingsService))</c>。
    /// 它自己不要求暂停:叠在暂停菜单之上时下面的界面已经暂停了游戏,在主菜单里则不需要暂停。
    /// 点"返回"或按 Esc 收起,收起时把没写盘的改动立刻写盘。
    /// </remarks>
    public sealed class SettingsScreen : UiScreen
    {
        public const string Path = "UI/Screens/Settings";

        private const string PercentKey = "settings.value.percent";
        private const string RebindTitleKey = "settings.rebind.title";
        private const string MultiplierKey = "settings.value.multiplier";

        private readonly GameSettings _settings;
        private readonly SettingsService _service;

        private Slider _master;
        private Slider _music;
        private Slider _sfx;
        private Slider _shake;
        private Slider _sensitivity;
        private Toggle _damageNumbers;
        private Toggle _invertY;
        private Toggle _vsync;
        private Button[] _modeButtons;
        private Button _previewConfirm;
        private Button _previewCancel;
        private Label _previewStatus;
        private VisualElement _rebindRow;
        private Label _rebindLabel;
        private Button _rebindButton;
        private Label _status;
        private SettingsFocusNavigation _focus;

        public SettingsScreen(GameSettings settings, SettingsService service)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _service = service;
        }

        public override string TreePath => Path;

        protected override void OnCreate()
        {
            _master = BindSlider("master-volume", value => _settings.MasterVolume = value);
            _music = BindSlider("music-volume", value => _settings.MusicVolume = value);
            _sfx = BindSlider("sfx-volume", value => _settings.SfxVolume = value);
            _shake = BindSlider("camera-shake", value => _settings.CameraShakeStrength = value);
            _sensitivity = BindSlider("mouse-sensitivity", value => _settings.MouseSensitivity = value);
            _sensitivity.lowValue = _settings.Config.MouseSensitivityMin;
            _sensitivity.highValue = _settings.Config.MouseSensitivityMax;

            _damageNumbers = BindToggle("damage-numbers", value => _settings.DamageNumbersEnabled = value);
            _invertY = BindToggle("invert-y", value => _settings.InvertY = value);
            _vsync = BindToggle("vsync", value => _settings.VSync = value);

            _modeButtons = new[]
            {
                BindModeButton("display-fullscreen", DisplayMode.Fullscreen),
                BindModeButton("display-borderless", DisplayMode.Borderless),
                BindModeButton("display-windowed", DisplayMode.Windowed),
            };

            // 恢复默认:九项设置与键位一起回到默认值。
            Require<Button>("reset-defaults").clicked += () =>
            {
                _settings.ResetToDefaults();
                _service?.KeyBindings?.ResetToDefaults();
            };
            Require<Button>("accessibility").clicked += OpenAccessibility;
            _rebindRow = Require<VisualElement>("rebind-row");
            _rebindLabel = Require<Label>("rebind-label");
            _rebindButton = Require<Button>("rebind");
            _rebindButton.clicked += OpenKeyBindings;
            _status = Require<Label>("settings-status");
            _previewConfirm = Require<Button>("display-preview-confirm");
            _previewCancel = Require<Button>("display-preview-cancel");
            _previewStatus = Require<Label>("display-preview-status");
            _previewConfirm.clicked += ConfirmDisplayPreview;
            _previewCancel.clicked += CancelDisplayPreview;
            Require<Button>("back").clicked += Close;
        }

        protected override void OnOpen()
        {
            _settings.Changed += Refresh;
            if (_service != null)
            {
                _service.StatusChanged += Refresh;
            }
            Refresh();
            _focus = SettingsFocusNavigation.For(Ui);
            _focus.Track(Root, Close);
        }

        protected override void OnClose()
        {
            _settings.Changed -= Refresh;
            _focus?.Untrack(Root);
            if (_service != null)
            {
                _service.StatusChanged -= Refresh;
                _service.CancelPreview();
                _service.Flush();
            }
        }

        protected override void OnCancel() => Close();

        /// <summary>把控件摆成设置的当前值(打开时、恢复默认后、值被收进范围后)。不触发控件的变更回调。</summary>
        private void Refresh()
        {
            _master.SetValueWithoutNotify(_settings.MasterVolume);
            _music.SetValueWithoutNotify(_settings.MusicVolume);
            _sfx.SetValueWithoutNotify(_settings.SfxVolume);
            _shake.SetValueWithoutNotify(_settings.CameraShakeStrength);
            _sensitivity.SetValueWithoutNotify(_settings.MouseSensitivity);
            _damageNumbers.SetValueWithoutNotify(_settings.DamageNumbersEnabled);
            _invertY.SetValueWithoutNotify(_settings.InvertY);
            _vsync.SetValueWithoutNotify(_settings.VSync);
            // 键位入口:没有输入实例,或文本表里还没有键位设置的文字(整合前)时整行隐藏,界面上不留占位键名。
            var rebindAvailable = _service?.KeyBindings != null && Ui.Text.Localizer.HasKey(RebindTitleKey);
            _rebindRow.style.display = rebindAvailable ? DisplayStyle.Flex : DisplayStyle.None;
            if (rebindAvailable)
            {
                Ui.Text.Set(_rebindLabel, RebindTitleKey);
                Ui.Text.Set(_rebindButton, RebindTitleKey);
            }

            ShowPercent("master-volume-value", _settings.MasterVolume);
            ShowPercent("music-volume-value", _settings.MusicVolume);
            ShowPercent("sfx-volume-value", _settings.SfxVolume);
            ShowPercent("camera-shake-value", _settings.CameraShakeStrength);
            Ui.Text.Set(Require<Label>("mouse-sensitivity-value"), MultiplierKey, new LocArgs { { "value", _settings.MouseSensitivity } });

            for (var i = 0; i < _modeButtons.Length; i++)
            {
                var selected = _service?.PreviewMode ?? _settings.DisplayMode;
                _modeButtons[i].EnableInClassList(UiTheme.ButtonSelectedClass, (DisplayMode)_modeButtons[i].userData == selected);
            }

            var hasPreview = _service?.PreviewMode.HasValue == true;
            _previewConfirm.SetEnabled(_service != null && _service.CanConfirm);
            _previewCancel.SetEnabled(hasPreview);
            if (hasPreview)
            {
                Ui.Text.Set(_previewStatus, "settings.display.preview", new LocArgs { { "seconds", _service.RemainingSeconds } });
            }
            else if (_service?.DisplayFailed == true)
            {
                Ui.Text.Set(_previewStatus, "settings.display.failed");
            }
            else
            {
                Ui.Text.Set(_previewStatus, "settings.display.mode");
            }

            UpdateStatus();
        }

        private void UpdateStatus()
        {
            string key = null;
            if (_service != null)
            {
                if (_service.Store.IsReadOnly || _service.Reading.IsReadOnly || _service.KeyBindings?.IsReadOnly == true) key = "settings.status.readOnly";
                else if (_service.SaveFailed) key = "settings.status.saveFailed";
            }

            if (key == null)
            {
                _status.text = string.Empty;
                _status.style.display = DisplayStyle.None;
            }
            else
            {
                _status.style.display = DisplayStyle.Flex;
                Ui.Text.Set(_status, key);
            }
        }

        private void ShowPercent(string labelName, float value)
        {
            Ui.Text.Set(Require<Label>(labelName), PercentKey, new LocArgs { { "value", Mathf.RoundToInt(value * 100f) } });
        }

        private void OpenAccessibility()
        {
            if (_service?.Reading != null)
            {
                Ui.PushModal(new ReadingPreferencesScreen(_service.Reading, _service));
            }
        }

        private void OpenKeyBindings()
        {
            if (_service?.KeyBindings != null)
            {
                Ui.PushModal(new KeyBindingsScreen(_service.KeyBindings, _service));
            }
        }

        private void ConfirmDisplayPreview() => _service?.ConfirmPreview();

        private void CancelDisplayPreview() => _service?.CancelPreview();

        private Slider BindSlider(string name, Action<float> apply)
        {
            var slider = Require<Slider>(name);
            slider.RegisterValueChangedCallback(evt => apply(evt.newValue));
            return slider;
        }

        private Toggle BindToggle(string name, Action<bool> apply)
        {
            var toggle = Require<Toggle>(name);
            toggle.RegisterValueChangedCallback(evt => apply(evt.newValue));
            return toggle;
        }

        private Button BindModeButton(string name, DisplayMode mode)
        {
            var button = Require<Button>(name);
            button.userData = mode;
            button.clicked += () =>
            {
                if (_service != null)
                {
                    _service.PreviewDisplayMode(mode);
                }
                else
                {
                    _settings.DisplayMode = mode;
                }
            };
            return button;
        }
    }

    /// <summary>截图场景点 <c>ui-settings</c>(任务 12.10):设置界面在 1080p 下的样子。</summary>
    public sealed class SettingsScreenshotPoint : IScreenshotPoint
    {
        public string Id => "ui-settings";

        public string Description => "设置界面:三项音量、镜头震动强度、伤害数字、鼠标灵敏度、Y 轴反转、显示模式、垂直同步。";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => ScreenshotPoints.Register(new SettingsScreenshotPoint());

        public IEnumerator Setup(ScreenshotContext context)
        {
            var bootstrap = context.Bootstrap;
            // 截图不读也不改开发机上的设置:界面接到一份单独的设置对象上,摆成固定的一组值。
            var preview = new GameSettings(bootstrap.Tuning.Settings)
            {
                DisplayMode = DisplayMode.Windowed,
                MouseSensitivity = 1.25f,
            };
            bootstrap.Ui.PushModal(new SettingsScreen(preview, null));
            yield return null;
            yield return null;
        }
    }
}
