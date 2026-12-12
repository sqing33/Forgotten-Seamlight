using System;

namespace Shards.Game.Settings
{
    /// <summary>显示模式(platform-support"显示设置")。</summary>
    public enum DisplayMode
    {
        /// <summary>独占全屏。</summary>
        Fullscreen = 0,

        /// <summary>无边框窗口:铺满桌面,不独占显示器。</summary>
        Borderless = 1,

        /// <summary>带边框的窗口。</summary>
        Windowed = 2,
    }

    /// <summary>设置项的取值范围与默认值。</summary>
    public sealed class SettingsConfig
    {
        /// <summary>鼠标灵敏度的可调范围与默认值(1 表示基准转速)。</summary>
        public float MouseSensitivityMin = 0.1f;

        public float MouseSensitivityMax = 3f;

        public float MouseSensitivityDefault = 1f;

        public bool InvertYDefault;

        /// <summary>三项音量的默认值,范围都是 0 到 1。</summary>
        public float MasterVolumeDefault = 1f;

        public float MusicVolumeDefault = 0.7f;

        public float SfxVolumeDefault = 1f;

        /// <summary>镜头震动强度的默认值(0 关闭,1 原始强度)。</summary>
        public float CameraShakeDefault = 1f;

        public bool DamageNumbersDefault = true;

        /// <summary>默认无边框窗口:与工程设置里播放器的默认全屏方式一致,第一次启动不会切换显示模式。</summary>
        public DisplayMode DisplayModeDefault = DisplayMode.Borderless;

        public bool VSyncDefault = true;

        /// <summary>窗口模式下的窗口尺寸;桌面放不下时按比例缩小。第一阶段不提供分辨率选项。</summary>
        public int WindowedWidth = 1600;

        public int WindowedHeight = 900;

        /// <summary>设置改动后隔多久(不受时间缩放影响的秒数)写盘:拖动滑杆时不必每一帧都写文件。</summary>
        public float SaveDelaySeconds = 0.4f;
    }

    /// <summary>全部设置项的一份快照:存盘、读盘和恢复默认时整体传递。</summary>
    public struct SettingsData
    {
        public float MasterVolume;
        public float MusicVolume;
        public float SfxVolume;
        public float CameraShake;
        public bool DamageNumbers;
        public float MouseSensitivity;
        public bool InvertY;
        public DisplayMode DisplayMode;
        public bool VSync;

        public static SettingsData Defaults(SettingsConfig config)
        {
            return new SettingsData
            {
                MasterVolume = config.MasterVolumeDefault,
                MusicVolume = config.MusicVolumeDefault,
                SfxVolume = config.SfxVolumeDefault,
                CameraShake = config.CameraShakeDefault,
                DamageNumbers = config.DamageNumbersDefault,
                MouseSensitivity = config.MouseSensitivityDefault,
                InvertY = config.InvertYDefault,
                DisplayMode = config.DisplayModeDefault,
                VSync = config.VSyncDefault,
            };
        }
    }

    /// <summary>
    /// 玩家设置在内存里的当前值(design.md D20):三项音量、镜头震动强度、伤害数字开关、鼠标灵敏度、Y 轴反转、
    /// 显示模式、垂直同步。读设置的一方只认这个对象和 <see cref="Changed"/> 事件。
    /// </summary>
    /// <remarks>
    /// 持久化由 <see cref="SettingsService"/> 负责:启动时把设置文件读进这个对象,之后任何一项改变都会存盘。
    /// 设置界面直接改这里的属性,所以修改立即生效。超出范围的值会被收进范围。
    /// </remarks>
    public sealed class GameSettings
    {
        private readonly SettingsConfig _config;
        private SettingsData _data;

        public GameSettings(SettingsConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _data = Sanitize(SettingsData.Defaults(config));
        }

        /// <summary>任何一项设置改变后触发。</summary>
        public event Action Changed;

        public SettingsConfig Config => _config;

        /// <summary>总音量,0 到 1;音乐和音效都要乘上它。</summary>
        public float MasterVolume
        {
            get => _data.MasterVolume;
            set => Set(ref _data.MasterVolume, Clamp01(value, _config.MasterVolumeDefault));
        }

        /// <summary>音乐音量,0 到 1。</summary>
        public float MusicVolume
        {
            get => _data.MusicVolume;
            set => Set(ref _data.MusicVolume, Clamp01(value, _config.MusicVolumeDefault));
        }

        /// <summary>音效音量,0 到 1。</summary>
        public float SfxVolume
        {
            get => _data.SfxVolume;
            set => Set(ref _data.SfxVolume, Clamp01(value, _config.SfxVolumeDefault));
        }

        /// <summary>镜头震动强度,0 到 1:震动幅度乘上它,0 就是不震(combat-core"反馈强度可调")。</summary>
        public float CameraShakeStrength
        {
            get => _data.CameraShake;
            set => Set(ref _data.CameraShake, Clamp01(value, _config.CameraShakeDefault));
        }

        /// <summary>是否显示伤害数字(combat-core"反馈强度可调")。</summary>
        public bool DamageNumbersEnabled
        {
            get => _data.DamageNumbers;
            set => Set(ref _data.DamageNumbers, value);
        }

        /// <summary>鼠标灵敏度:作用于越肩和第一人称的视线转动。超出范围的值会被收进范围。</summary>
        public float MouseSensitivity
        {
            get => _data.MouseSensitivity;
            set => Set(ref _data.MouseSensitivity, ClampSensitivity(value));
        }

        /// <summary>Y 轴反转:开启后鼠标向上推视线向下。</summary>
        public bool InvertY
        {
            get => _data.InvertY;
            set => Set(ref _data.InvertY, value);
        }

        /// <summary>显示模式:全屏、无边框窗口、窗口。</summary>
        public DisplayMode DisplayMode
        {
            get => _data.DisplayMode;
            set => Set(ref _data.DisplayMode, Enum.IsDefined(typeof(DisplayMode), value) ? value : _config.DisplayModeDefault);
        }

        /// <summary>垂直同步。</summary>
        public bool VSync
        {
            get => _data.VSync;
            set => Set(ref _data.VSync, value);
        }

        /// <summary>全部设置项当前值的快照。</summary>
        public SettingsData Snapshot() => _data;

        /// <summary>整体写入一份设置(读盘、恢复默认);有任何一项变化时只触发一次 <see cref="Changed"/>。</summary>
        public void Apply(SettingsData data)
        {
            var sanitized = Sanitize(data);
            if (sanitized.Equals(_data))
            {
                return;
            }

            _data = sanitized;
            Changed?.Invoke();
        }

        /// <summary>全部恢复成默认值。</summary>
        public void ResetToDefaults() => Apply(SettingsData.Defaults(_config));

        private SettingsData Sanitize(SettingsData data)
        {
            data.MasterVolume = Clamp01(data.MasterVolume, _config.MasterVolumeDefault);
            data.MusicVolume = Clamp01(data.MusicVolume, _config.MusicVolumeDefault);
            data.SfxVolume = Clamp01(data.SfxVolume, _config.SfxVolumeDefault);
            data.CameraShake = Clamp01(data.CameraShake, _config.CameraShakeDefault);
            data.MouseSensitivity = ClampSensitivity(data.MouseSensitivity);
            if (!Enum.IsDefined(typeof(DisplayMode), data.DisplayMode))
            {
                data.DisplayMode = _config.DisplayModeDefault;
            }

            return data;
        }

        private void Set<T>(ref T field, T value) where T : IEquatable<T>
        {
            if (field.Equals(value))
            {
                return;
            }

            field = value;
            Changed?.Invoke();
        }

        private void Set(ref DisplayMode field, DisplayMode value)
        {
            if (field == value)
            {
                return;
            }

            field = value;
            Changed?.Invoke();
        }

        private static float Clamp01(float value, float fallback)
        {
            return float.IsNaN(value) ? fallback : Math.Min(Math.Max(value, 0f), 1f);
        }

        private float ClampSensitivity(float value)
        {
            if (float.IsNaN(value))
            {
                return _config.MouseSensitivityDefault;
            }

            return Math.Min(Math.Max(value, _config.MouseSensitivityMin), _config.MouseSensitivityMax);
        }
    }
}
