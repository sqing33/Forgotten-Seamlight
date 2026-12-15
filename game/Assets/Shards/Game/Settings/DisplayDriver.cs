using System;
using UnityEngine;

namespace Shards.Game.Settings
{
    /// <summary>把显示设置落到窗口和显卡上的那一层。单独抽出来,测试里可以换成记录调用的假实现。</summary>
    public interface IDisplayDriver
    {
        void SetDisplayMode(DisplayMode mode, SettingsConfig config);

        void SetVSync(bool enabled);
    }

    /// <summary>有实际窗口的驱动可回读结果。Unity 的窗口切换可能延迟到帧末。</summary>
    public interface IDisplayModeStatus
    {
        DisplayMode CurrentMode { get; }
    }

    /// <summary>
    /// 真正改窗口的实现:全屏和无边框窗口用显示器的原生分辨率,窗口模式用配置里的窗口尺寸(桌面放不下时缩小)。
    /// </summary>
    public sealed class UnityDisplayDriver : IDisplayDriver, IDisplayModeStatus
    {
        public DisplayMode CurrentMode => Screen.fullScreenMode switch
        {
            FullScreenMode.ExclusiveFullScreen => DisplayMode.Fullscreen,
            FullScreenMode.Windowed => DisplayMode.Windowed,
            _ => DisplayMode.Borderless,
        };

        /// <summary>窗口模式下窗口最多占桌面的比例,给标题栏和任务栏留出位置。</summary>
        public const float WindowedDesktopFraction = 0.9f;

        public void SetDisplayMode(DisplayMode mode, SettingsConfig config)
        {
            var desktop = new Vector2Int(Display.main.systemWidth, Display.main.systemHeight);
            if (mode == DisplayMode.Windowed)
            {
                var size = WindowedSize(config.WindowedWidth, config.WindowedHeight, desktop);
                Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
            }
            else
            {
                Screen.SetResolution(desktop.x, desktop.y, ToFullScreenMode(mode));
            }
        }

        public void SetVSync(bool enabled)
        {
            QualitySettings.vSyncCount = enabled ? 1 : 0;
        }

        public static FullScreenMode ToFullScreenMode(DisplayMode mode)
        {
            switch (mode)
            {
                case DisplayMode.Fullscreen:
                    return FullScreenMode.ExclusiveFullScreen;
                case DisplayMode.Windowed:
                    return FullScreenMode.Windowed;
                default:
                    return FullScreenMode.FullScreenWindow;
            }
        }

        /// <summary>窗口尺寸:想要的尺寸在桌面的九成以内就照用,否则保持宽高比缩小到放得下。</summary>
        public static Vector2Int WindowedSize(int width, int height, Vector2Int desktop)
        {
            if (desktop.x <= 0 || desktop.y <= 0)
            {
                return new Vector2Int(width, height);
            }

            var scale = Math.Min(1f, Math.Min(desktop.x * WindowedDesktopFraction / width, desktop.y * WindowedDesktopFraction / height));
            return new Vector2Int(Math.Max(1, Mathf.RoundToInt(width * scale)), Math.Max(1, Mathf.RoundToInt(height * scale)));
        }
    }

    /// <summary>
    /// 什么都不做的实现:编辑器里用。编辑器没有独立的游戏窗口,而且在那里改垂直同步会改到工程的画质设置资产上。
    /// </summary>
    public sealed class NullDisplayDriver : IDisplayDriver
    {
        public void SetDisplayMode(DisplayMode mode, SettingsConfig config)
        {
        }

        public void SetVSync(bool enabled)
        {
        }
    }
}
