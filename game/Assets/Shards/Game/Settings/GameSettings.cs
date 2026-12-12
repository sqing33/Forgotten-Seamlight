using System;

namespace Shards.Game.Settings
{
    /// <summary>设置项的取值范围与默认值。</summary>
    public sealed class SettingsConfig
    {
        /// <summary>鼠标灵敏度的可调范围与默认值(1 表示基准转速)。</summary>
        public float MouseSensitivityMin = 0.1f;

        public float MouseSensitivityMax = 3f;

        public float MouseSensitivityDefault = 1f;

        public bool InvertYDefault;
    }

    /// <summary>
    /// 玩家设置在内存里的当前值。目前只有视线转动要读的两项:鼠标灵敏度和 Y 轴反转(platform-support"鼠标灵敏度")。
    /// </summary>
    /// <remarks>
    /// 接缝:设置的持久化与设置界面是任务 12.10(design.md D20:用户数据目录里的一个 JSON 文件)。
    /// 届时由它在启动时读文件并写进这个对象,界面修改时改这里的属性并存盘;
    /// 读设置的一方(镜头装置)只认这个对象和 <see cref="Changed"/> 事件,不需要改动。
    /// 其余设置项(音量、镜头震动强度、伤害数字开关、显示模式、垂直同步)也加在这里。
    /// </remarks>
    public sealed class GameSettings
    {
        private readonly SettingsConfig _config;
        private float _mouseSensitivity;
        private bool _invertY;

        public GameSettings(SettingsConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _mouseSensitivity = Clamp(config.MouseSensitivityDefault);
            _invertY = config.InvertYDefault;
        }

        /// <summary>任何一项设置改变后触发。</summary>
        public event Action Changed;

        public SettingsConfig Config => _config;

        /// <summary>鼠标灵敏度:作用于越肩和第一人称的视线转动。超出范围的值会被收进范围。</summary>
        public float MouseSensitivity
        {
            get => _mouseSensitivity;
            set
            {
                var clamped = Clamp(value);
                if (clamped.Equals(_mouseSensitivity))
                {
                    return;
                }

                _mouseSensitivity = clamped;
                Changed?.Invoke();
            }
        }

        /// <summary>Y 轴反转:开启后鼠标向上推视线向下。</summary>
        public bool InvertY
        {
            get => _invertY;
            set
            {
                if (value == _invertY)
                {
                    return;
                }

                _invertY = value;
                Changed?.Invoke();
            }
        }

        private float Clamp(float value)
        {
            if (float.IsNaN(value))
            {
                return _config.MouseSensitivityDefault;
            }

            return Math.Min(Math.Max(value, _config.MouseSensitivityMin), _config.MouseSensitivityMax);
        }
    }
}
