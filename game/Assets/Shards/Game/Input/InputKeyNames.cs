using System;
using System.Collections.Generic;

namespace Shards.Game.Input
{
    /// <summary>
    /// 按键路径的辅助规则:哪些路径可以拿来改键、两个路径是不是同一个物理按键、哪些按键名需要本地化。
    /// </summary>
    public static class InputKeyNames
    {
        private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
        private const string KeyboardPrefix = "<Keyboard>/";
        private const string MousePrefix = "<Mouse>/";

        /// <summary>鼠标上可以绑定的按键:五个键与滚轮上下。位移、位置、点击次数不是按键。</summary>
        private static readonly HashSet<string> MouseButtons = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "leftButton", "rightButton", "middleButton", "backButton", "forwardButton", "scroll/up", "scroll/down",
        };

        /// <summary>
        /// 这个路径是不是一个可以绑定的按键:键盘上的单个按键,或鼠标的五个键与滚轮上下。
        /// 鼠标位移(视线)与鼠标位置(瞄准落点)是轴,不是按键。
        /// </summary>
        public static bool IsBindable(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var text = path.Trim();
            if (text.StartsWith(KeyboardPrefix, IgnoreCase))
            {
                var key = text.Substring(KeyboardPrefix.Length);
                return key.Length > 0 && key.IndexOf('/') < 0 && !string.Equals(key, "anyKey", IgnoreCase);
            }

            return text.StartsWith(MousePrefix, IgnoreCase) && MouseButtons.Contains(text.Substring(MousePrefix.Length));
        }

        /// <summary>
        /// 两个路径会不会响应同一次按键。左 Shift、右 Shift 与"任意 Shift"是同一个物理按键,算同一个;
        /// 其余按路径比较(不区分大小写)。
        /// </summary>
        public static bool SameKey(string left, string right)
        {
            return string.Equals(Canonical(left), Canonical(right), StringComparison.Ordinal);
        }

        /// <summary>两个路径是不是同一条绑定(只比较路径本身,不区分大小写;左 Shift 与"任意 Shift"算两条不同的绑定)。</summary>
        public static bool SamePath(string left, string right)
        {
            return string.Equals(left == null ? string.Empty : left.Trim(), right == null ? string.Empty : right.Trim(), IgnoreCase);
        }

        /// <summary>比较用的规范形式:小写、去掉首尾空白,左右修饰键并到对应的"任意修饰键"上。</summary>
        public static string Canonical(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            var text = path.Trim().ToLowerInvariant();
            if (text.StartsWith(KeyboardPrefix, IgnoreCase))
            {
                switch (text.Substring(KeyboardPrefix.Length))
                {
                    case "shift":
                    case "leftshift":
                    case "rightshift":
                        return "<keyboard>/shift";
                    case "ctrl":
                    case "leftctrl":
                    case "rightctrl":
                        return "<keyboard>/ctrl";
                    case "alt":
                    case "leftalt":
                    case "rightalt":
                        return "<keyboard>/alt";
                    case "meta":
                    case "leftmeta":
                    case "rightmeta":
                        return "<keyboard>/meta";
                }
            }

            return text;
        }

        /// <summary>这个按键在提示里要显示的本地化键(例如鼠标左键显示"鼠标左键");其余按键返回 false,显示输入系统给的短名。</summary>
        public static bool TryGetLocalizationKey(string path, out string key)
        {
            switch (path == null ? string.Empty : path.Trim().ToLowerInvariant())
            {
                case "<mouse>/leftbutton":
                    key = "input.key.mouse.left";
                    return true;
                case "<mouse>/rightbutton":
                    key = "input.key.mouse.right";
                    return true;
                case "<mouse>/middlebutton":
                    key = "input.key.mouse.middle";
                    return true;
                case "<mouse>/backbutton":
                    key = "input.key.mouse.back";
                    return true;
                case "<mouse>/forwardbutton":
                    key = "input.key.mouse.forward";
                    return true;
                case "<mouse>/scroll/up":
                    key = "input.key.mouse.scrollUp";
                    return true;
                case "<mouse>/scroll/down":
                    key = "input.key.mouse.scrollDown";
                    return true;
                case "<keyboard>/space":
                    key = "input.key.space";
                    return true;
                case "<keyboard>/leftshift":
                    key = "input.key.leftShift";
                    return true;
                case "<keyboard>/rightshift":
                    key = "input.key.rightShift";
                    return true;
                case "<keyboard>/leftctrl":
                    key = "input.key.leftCtrl";
                    return true;
                case "<keyboard>/rightctrl":
                    key = "input.key.rightCtrl";
                    return true;
                case "<keyboard>/leftalt":
                    key = "input.key.leftAlt";
                    return true;
                case "<keyboard>/rightalt":
                    key = "input.key.rightAlt";
                    return true;
                case "<keyboard>/leftmeta":
                    key = "input.key.leftMeta";
                    return true;
                case "<keyboard>/rightmeta":
                    key = "input.key.rightMeta";
                    return true;
                case "<keyboard>/uparrow":
                    key = "input.key.up";
                    return true;
                case "<keyboard>/downarrow":
                    key = "input.key.down";
                    return true;
                case "<keyboard>/leftarrow":
                    key = "input.key.left";
                    return true;
                case "<keyboard>/rightarrow":
                    key = "input.key.right";
                    return true;
                default:
                    key = null;
                    return false;
            }
        }
    }
}
