using System;
using Shards.Game.Boot;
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

        public SettingsStore Store { get; private set; }

        /// <summary>启动时读设置文件的结果。</summary>
        public SettingsLoadStatus LoadStatus { get; private set; }

        /// <summary>有还没写盘的改动。</summary>
        public bool HasUnsavedChanges => _dirty;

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
            if (!_dirty)
            {
                return;
            }

            _dirty = false;
            Store.Save(_settings);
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

            _appliedVSync = settings.VSync;
            _display.SetVSync(_appliedVSync);
            _appliedMode = settings.DisplayMode;
            if (applyDisplayModeAtStartup)
            {
                _display.SetDisplayMode(_appliedMode, settings.Config);
            }

            settings.Changed += OnSettingsChanged;
        }

        private void OnSettingsChanged()
        {
            _dirty = true;
            _saveCountdown = _settings.Config.SaveDelaySeconds;

            if (_settings.VSync != _appliedVSync)
            {
                _appliedVSync = _settings.VSync;
                _display.SetVSync(_appliedVSync);
            }

            if (_settings.DisplayMode != _appliedMode)
            {
                _appliedMode = _settings.DisplayMode;
                _display.SetDisplayMode(_appliedMode, _settings.Config);
            }
        }

        private void Update()
        {
            if (!_dirty)
            {
                return;
            }

            // 不受时间缩放影响:暂停菜单里改设置同样要存盘。
            _saveCountdown -= Time.unscaledDeltaTime;
            if (_saveCountdown <= 0f)
            {
                Flush();
            }
        }

        private void OnApplicationQuit() => Flush();

        private void OnDestroy()
        {
            if (_settings != null)
            {
                _settings.Changed -= OnSettingsChanged;
                Flush();
            }
        }
    }
}
