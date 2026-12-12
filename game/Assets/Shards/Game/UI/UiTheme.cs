using Shards.Core.Localization;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI
{
    /// <summary>
    /// 全局主题(<c>UI/Theme/ShardsTheme.uss</c>)里的类名与变量名。界面代码引用这里的常量,不自己拼字符串。
    /// 颜色和字号的数值只写在 USS 里;这里的默认色只在样式还没解析出来的那一帧使用,与 USS 保持一致。
    /// </summary>
    [NoAutoStaticsCleanup] // 只有不可变的常量
    public static class UiTheme
    {
        /// <summary>生成的面板设置资产在 Resources 下的路径(<c>Assets/Generated/Resources/</c>)。</summary>
        public const string PanelSettingsResourcePath = "Shards/UiPanelSettings";

        /// <summary>界面的基准分辨率:字号等尺寸都按它定义。</summary>
        public const int ReferenceWidth = 1920;

        public const int ReferenceHeight = 1080;

        /// <summary>正文允许的最小字号(hud-and-menus"文字可读性":1920×1080 下不小于 18 像素)。</summary>
        public const float MinimumFontSize = 18f;

        // 根、图层、界面
        public const string RootClass = "shards-root";
        public const string LayerClass = "shards-layer";
        public const string ScreenClass = "shards-screen";
        public const string ScrimClass = "shards-scrim";
        public const string WorldAnchorClass = "shards-world-anchor";

        // 文字
        public const string TextClass = "shards-text";
        public const string TextSmallClass = "shards-text--small";
        public const string TextDimClass = "shards-text--dim";
        public const string HeadingClass = "shards-heading";
        public const string TitleClass = "shards-title";
        public const string TextWarningClass = "shards-text--warning";
        public const string TextFriendlyClass = "shards-text--friendly";
        public const string TextPositiveClass = "shards-text--positive";

        // 稀有度:同时设置文字色与边框色
        public const string RarityCommonClass = "shards-rarity-common";
        public const string RarityRareClass = "shards-rarity-rare";
        public const string RarityEpicClass = "shards-rarity-epic";
        public const string RarityLegendaryClass = "shards-rarity-legendary";

        // 面板与控件
        public const string PanelClass = "shards-panel";
        public const string PanelRaisedClass = "shards-panel--raised";
        public const string DividerClass = "shards-divider";
        public const string RowClass = "shards-row";
        public const string RowLabelClass = "shards-row__label";
        public const string RowValueClass = "shards-row__value";
        public const string ButtonClass = "shards-button";
        public const string ButtonPrimaryClass = "shards-button--primary";
        public const string ButtonSelectedClass = "shards-button--selected";
        public const string SliderClass = "shards-slider";
        public const string ToggleClass = "shards-toggle";

        /// <summary>说明文字里数值的颜色。</summary>
        public static readonly CustomStyleProperty<Color> NumberColorProperty = new CustomStyleProperty<Color>("--shards-color-number");

        /// <summary>说明文字里关键词的颜色。</summary>
        public static readonly CustomStyleProperty<Color> KeywordColorProperty = new CustomStyleProperty<Color>("--shards-color-keyword");

        public static readonly CustomStyleProperty<Color> WarningColorProperty = new CustomStyleProperty<Color>("--shards-color-warning");

        public static readonly CustomStyleProperty<Color> FriendlyColorProperty = new CustomStyleProperty<Color>("--shards-color-friendly");

        public static readonly Color DefaultNumberColor = new Color32(255, 215, 114, 255);

        public static readonly Color DefaultKeywordColor = new Color32(127, 224, 195, 255);

        /// <summary>稀有度对应的类名;<paramref name="rarityId"/> 是内容数据里的稀有度 id(common、rare、epic、legendary)。</summary>
        public static string RarityClass(string rarityId)
        {
            return "shards-rarity-" + (rarityId ?? string.Empty).ToLowerInvariant();
        }

        /// <summary>
        /// 数值与关键词片段的富文本样式:数值换颜色,关键词换颜色并加粗
        /// (hud-and-menus"文字可读性":以不同颜色或字重显示)。
        /// </summary>
        public static RichTextStyle CreateRichTextStyle(Color number, Color keyword)
        {
            return new RichTextStyle(
                "<color=#" + ColorUtility.ToHtmlStringRGB(number) + ">",
                "</color>",
                "<b><color=#" + ColorUtility.ToHtmlStringRGB(keyword) + ">",
                "</color></b>");
        }
    }
}
