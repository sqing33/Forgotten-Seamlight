using Shards.Core.Localization;
using UnityEngine;

namespace Shards.Game.UI
{
    /// <summary>界面服务用到的、由启动对象创建的小东西。</summary>
    public static class UiServices
    {
        /// <summary>
        /// 用启动时读到的简体中文文本表建立查表器(design.md D20)。缺键、缺参数的问题写进日志;
        /// 带标记的键名只在开发构建里显示,正式构建里缺键显示为空。
        /// </summary>
        public static Localizer CreateLocalizer(LocalizationTable simplifiedChinese)
        {
            return new Localizer(simplifiedChinese)
            {
                ShowMissingKeyMarker = Debug.isDebugBuild,
                Log = message => Debug.LogWarning("[Shards][Localization] " + message),
            };
        }
    }
}
