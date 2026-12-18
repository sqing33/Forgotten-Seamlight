using System;
using Shards.Game.Boot;
using Shards.Game.Input;
using Shards.Game.Rendering.Readability;
using Shards.Game.UI;
using UnityEngine;

namespace Shards.Game.Settings
{
    /// <summary>
    /// 设置的运行时服务(design.md D20):启动时把设置文件读进 <see cref="GameSettings"/>,
    /// 之后任何一项改变都存盘(稍作延迟,拖动滑杆时不会每帧写文件),显示模式与垂直同步的改变立即落到窗口上。
    /// 挂在启动对象下面。
    /// </summary>
    public sealed class SettingsService : MonoBehaviour
    {
        /// <summary>指定用户数据目录的环境变量;命令行的 <see cref="LaunchOptions.UserDataDirectoryArgument"/> 优先于它。</summary>
        public const string UserDataDirectoryVariable = "SHARDS_USER_DATA_DIR";

        private GameSettings _settings;
        private IDisplayDriver _display;
        private DisplayMode _appliedMode;
        private bool _appliedVSync;
        private bool _dirty;
        private float _saveCountdown;
        private bool _readingDirty;
        private bool _bindingsDirty;
        private bool _settingsFailed;
        private bool _readingFailed;
        private bool _bindingsFailed;
        private DisplayMode _beforePreview;
        private double _deadline;
        private double _settleBy;
        private bool _verifyStartup;
        private bool _verifyRestore;
        private bool _readingPresentationInstalled;

        public const int PreviewSeconds = 15;
        private const double SettleSeconds = 3;
        public ReadingPreferences Reading { get; private set; }

        /// <summary>内存里的玩家设置;阅读与无障碍界面里的色觉等选项直接改它。</summary>
        public GameSettings Settings => _settings;

        /// <summary>
        /// 键鼠键位(任务 6.1 的键鼠部分):启动时读键位文件并落到输入绑定上,之后任何改动都存盘。
        /// 启动对象先建输入再建本服务,所以这里直接从父物体上的启动对象取输入实例;没有输入实例时为空,设置界面不显示键位入口。
        /// </summary>
        public KeyBindings KeyBindings { get; private set; }
        public SettingsLoadStatus ReadingLoadStatus { get; private set; }
        public bool SaveFailed => _settingsFailed || _readingFailed || _bindingsFailed;
        public bool DisplayFailed { get; private set; }
        public DisplayMode? PreviewMode { get; private set; }
        public bool CanConfirm => PreviewMode.HasValue && RemainingSeconds > 0 && Matches(PreviewMode.Value);
        public int RemainingSeconds => PreviewMode.HasValue
            ? Math.Max(0, (int)Math.Ceiling(_deadline - Time.realtimeSinceStartupAsDouble)) : 0;
        public event Action StatusChanged;

        public SettingsStore Store { get; private set; }

        /// <summary>启动时读设置文件的结果。</summary>
        public SettingsLoadStatus LoadStatus { get; private set; }

        /// <summary>有还没写盘的改动。</summary>
        public bool HasUnsavedChanges => _dirty || _readingDirty || _bindingsDirty;

        // 试用只发给窗口。即便自动保存、强退或进程异常,settings.json 也只含已确认的模式。
        public void PreviewDisplayMode(DisplayMode mode)
        {
            if (!Enum.IsDefined(typeof(DisplayMode), mode) || PreviewMode == mode) return;
            if (PreviewMode.HasValue) CancelPreview();
            _verifyStartup = _verifyRestore = false;
            DisplayFailed = false;
            _beforePreview = (_display as IDisplayModeStatus)?.CurrentMode ?? _appliedMode;
            if (mode == _settings.DisplayMode && Matches(mode))
            {
                StatusChanged?.Invoke();
                return;
            }

            PreviewMode = mode;
            _deadline = Time.realtimeSinceStartupAsDouble + PreviewSeconds;
            _settleBy = Time.realtimeSinceStartupAsDouble + SettleSeconds;
            if (!TrySwitch(mode))
            {
                CancelPreview(true);
                return;
            }
            StatusChanged?.Invoke();
        }

        public bool ConfirmPreview()
        {
            if (!CanConfirm) return false;
            _appliedMode = PreviewMode.Value;
            PreviewMode = null;
            _settings.DisplayMode = _appliedMode;
            Flush();
            StatusChanged?.Invoke();
            return true;
        }

        public void CancelPreview() => CancelPreview(false);

        private void CancelPreview(bool failed)
        {
            if (!PreviewMode.HasValue) return;
            PreviewMode = null;
            DisplayFailed = failed;
            if (TrySwitch(_beforePreview))
            {
                _verifyRestore = true;
                _settleBy = Time.realtimeSinceStartupAsDouble + SettleSeconds;
            }
            else RecoverWindow();
            StatusChanged?.Invoke();
        }

        private bool Matches(DisplayMode mode) => !(_display is IDisplayModeStatus status) || status.CurrentMode == mode;

        private bool TrySwitch(DisplayMode mode)
        {
            try
            {
                _display.SetDisplayMode(mode, _settings.Config);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Shards][Settings] 显示模式切换失败: " + exception.Message);
                return false;
            }
        }

        private void RecoverWindow()
        {
            _verifyStartup = _verifyRestore = false;
            DisplayFailed = true;
            if (TrySwitch(DisplayMode.Windowed))
            {
                _appliedMode = DisplayMode.Windowed;
                _settings.DisplayMode = DisplayMode.Windowed;
            }
            StatusChanged?.Invoke();
        }

        /// <summary>
        /// 用户数据目录:依次取显式指定的目录、命令行参数、环境变量,都没有时用系统给这个程序的用户数据目录。
        /// </summary>
        public static string ResolveUserDataDirectory(string overrideDirectory, LaunchOptions options)
        {
            if (!string.IsNullOrEmpty(overrideDirectory))
            {
                return overrideDirectory;
            }

            if (options != null && !string.IsNullOrEmpty(options.UserDataDirectory))
            {
                return options.UserDataDirectory;
            }

            var fromEnvironment = Environment.GetEnvironmentVariable(UserDataDirectoryVariable);
            return string.IsNullOrEmpty(fromEnvironment) ? Application.persistentDataPath : fromEnvironment;
        }

        /// <summary>
        /// 编辑器里用不改窗口的实现,独立构建里用真正的实现。
        /// </summary>
        public static IDisplayDriver CreateDefaultDisplayDriver()
        {
            return Application.isEditor ? (IDisplayDriver)new NullDisplayDriver() : new UnityDisplayDriver();
        }

        /// <summary>
        /// 在 <paramref name="parent"/> 下创建服务并立刻读设置文件。
        /// </summary>
        /// <param name="applyDisplayModeAtStartup">
        /// 启动时是否把存下来的显示模式落到窗口上。命令行显式指定了窗口参数(自动化运行、截图)时传 false,
        /// 这一次启动以命令行为准;之后玩家在设置界面里改显示模式仍然立即生效。
        /// </param>
        public static SettingsService Create(
            Transform parent,
            GameSettings settings,
            string userDataDirectory,
            IDisplayDriver display,
            bool applyDisplayModeAtStartup)
        {
            var host = new GameObject("Settings");
            host.transform.SetParent(parent, false);
            var service = host.AddComponent<SettingsService>();
            service.Initialize(settings, userDataDirectory, display, applyDisplayModeAtStartup);
            return service;
        }

        /// <summary>有没写盘的改动就立刻写。关闭设置界面、退出游戏时调用。</summary>
        public void Flush()
        {
            if (_dirty || _settingsFailed)
            {
                _dirty = false;
                _settingsFailed = !Store.Save(_settings);
            }
            if (_readingDirty || _readingFailed)
            {
                _readingDirty = false;
                _readingFailed = !Reading.Save();
            }
            if (_bindingsDirty || _bindingsFailed)
            {
                _bindingsDirty = false;
                _bindingsFailed = KeyBindings != null && !KeyBindings.Save();
            }
            StatusChanged?.Invoke();
        }

        private void Initialize(GameSettings settings, string userDataDirectory, IDisplayDriver display, bool applyDisplayModeAtStartup)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _display = display ?? throw new ArgumentNullException(nameof(display));
            Store = new SettingsStore(SettingsStore.PathIn(userDataDirectory))
            {
                Log = message => Debug.LogWarning("[Shards][Settings] " + message),
            };

            LoadStatus = Store.Load(settings);
            ReadabilityPalette.SetColorVision(settings.ColorVision);
            Reading = new ReadingPreferences(userDataDirectory);
            ReadingLoadStatus = Reading.Load();
            Reading.Changed += OnReadingChanged;

            var bootstrap = transform.parent != null ? transform.parent.GetComponent<GameBootstrap>() : null;
            var input = bootstrap != null ? bootstrap.Input : null;
            if (input != null)
            {
                KeyBindings = new KeyBindings(input, userDataDirectory, message => Debug.LogWarning("[Shards][Settings] " + message));
                KeyBindings.Load();
                KeyBindings.Changed += OnKeyBindingsChanged;
            }

            _appliedVSync = settings.VSync;
            _display.SetVSync(_appliedVSync);
            _appliedMode = settings.DisplayMode;
            if (applyDisplayModeAtStartup)
            {
                _verifyStartup = true;
                _settleBy = Time.realtimeSinceStartupAsDouble + SettleSeconds;
            }

            settings.Changed += OnSettingsChanged;
            if (applyDisplayModeAtStartup && !TrySwitch(_appliedMode)) RecoverWindow();
        }

        // 启动时界面通常晚于本服务创建：只在自己所属的启动对象下寻找界面，
        // 让已保存的阅读偏好无需先打开无障碍页也能在重启后生效。
        private void EnsureReadingPresentation()
        {
            if (_readingPresentationInstalled || transform.parent == null) return;
            var ui = transform.parent.GetComponentInChildren<UiRoot>(true);
            if (ui == null) return;
            ReadingPresentation.Install(ui, Reading);
            _readingPresentationInstalled = true;
        }

        private void OnReadingChanged()
        {
            _readingDirty = true;
            _saveCountdown = _settings.Config.SaveDelaySeconds;
        }

        private void OnKeyBindingsChanged()
        {
            _bindingsDirty = true;
            _saveCountdown = _settings.Config.SaveDelaySeconds;
        }

        private void OnSettingsChanged()
        {
            _dirty = true;
            _saveCountdown = _settings.Config.SaveDelaySeconds;
            ReadabilityPalette.SetColorVision(_settings.ColorVision);

            if (_settings.VSync != _appliedVSync)
            {
                _appliedVSync = _settings.VSync;
                _display.SetVSync(_appliedVSync);
            }

            if (_settings.DisplayMode != _appliedMode)
            {
                PreviewMode = null;
                _verifyRestore = false;
                _verifyStartup = true;
                _settleBy = Time.realtimeSinceStartupAsDouble + SettleSeconds;
                _appliedMode = _settings.DisplayMode;
                if (!TrySwitch(_appliedMode)) RecoverWindow();
            }
        }

        private void Update()
        {
            EnsureReadingPresentation();
            var now = Time.realtimeSinceStartupAsDouble;
            if (PreviewMode.HasValue)
            {
                if (now >= _deadline) CancelPreview();
                else if (now >= _settleBy && !Matches(PreviewMode.Value)) CancelPreview(true);
            }
            else if ((_verifyStartup || _verifyRestore) && now >= _settleBy)
            {
                var expected = _verifyRestore ? _beforePreview : _appliedMode;
                _verifyStartup = _verifyRestore = false;
                if (!Matches(expected)) RecoverWindow();
            }

            if (!HasUnsavedChanges) return;

            // 不受时间缩放影响:暂停菜单里改设置同样要存盘。
            _saveCountdown -= Time.unscaledDeltaTime;
            if (_saveCountdown <= 0f)
            {
                Flush();
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelPreview();
        }

        private void OnApplicationQuit()
        {
            CancelPreview();
            Flush();
        }

        private void OnDestroy()
        {
            if (_settings != null)
            {
                CancelPreview();
                _settings.Changed -= OnSettingsChanged;
                if (Reading != null) Reading.Changed -= OnReadingChanged;
                if (KeyBindings != null) KeyBindings.Changed -= OnKeyBindingsChanged;
                Flush();
            }
        }
    }
}
