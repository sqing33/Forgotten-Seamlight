using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Localization;
using Shards.Editor.Generation;
using Shards.Editor.Validation;
using Shards.Game.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Editor.Tests
{
    /// <summary>
    /// 任务 12.1 的 EditMode 检查(design.md D17):UXML 里没有面向玩家的字面文本、用到的本地化键都存在、
    /// 主题里没有小于 18 像素的字号、主题定义了稀有度色与警示色、字体带着许可文件、面板设置由生成脚本产出。
    /// </summary>
    public sealed class UiFoundationScanTests
    {
        private const string FontDirectory = "Assets/Authored/Fonts/NotoSansSC";
        private const string ThemeUssPath = "Assets/Shards/Game/UI/Theme/ShardsTheme.uss";

        /// <summary>
        /// hud-and-menus"界面文字本地化":所有面向玩家的文字来自本地化文本表,而不是直接写在界面里。
        /// 扫描 Assets 下的每一份 UXML,出现字面文本就失败。
        /// </summary>
        [Test]
        public void Uxml_ContainsNoPlayerFacingLiteralText_OnlyLocalizationKeys()
        {
            var files = UiTextScanner.ReadFiles(Application.dataPath, "*.uxml");
            Assert.That(files, Is.Not.Empty, "前提:工程里有 UXML 文件。");

            var issues = files.SelectMany(pair => UiTextScanner.ScanUxml(pair.Key, pair.Value)).ToList();
            Assert.That(issues, Is.Empty, "UXML 里有字面文本或过小的字号:\n" + string.Join("\n", issues));
        }

        /// <summary>UXML 里写的每一个 <c>loc:键名</c> 在简体中文文本表里都有文字。</summary>
        [Test]
        public void Uxml_LocalizationKeys_AllExistInTheSimplifiedChineseTable()
        {
            var keys = new HashSet<string>();
            foreach (var pair in UiTextScanner.ReadFiles(Application.dataPath, "*.uxml"))
            {
                UiTextScanner.ScanUxml(pair.Key, pair.Value, keys);
            }

            var tablePath = Path.Combine(Application.streamingAssetsPath, "Data", LocalizationTable.FilePath(LocalizationTable.SimplifiedChinese));
            var table = LocalizationTable.Parse(LocalizationTable.SimplifiedChinese, File.ReadAllText(tablePath));
            // 与运行期 ContentLoader.MergeAppendix 一致：工作包新键放在各自的附录(meta / story / wp07 / wp05 / wp11 / wp09a / wp09b / wp09c / wp09d / wp12a / wp13 / wp12b / wp21)，主表同名键优先。
            foreach (var name in new[] { "meta.zh-Hans.json", "story.zh-Hans.json", "wp07.zh-Hans.json", "wp05.zh-Hans.json", "wp11.zh-Hans.json", "wp09a.zh-Hans.json", "wp09b.zh-Hans.json", "wp09c.zh-Hans.json", "wp09d.zh-Hans.json", "wp12a.zh-Hans.json", "wp13.zh-Hans.json", "wp12b.zh-Hans.json", "wp21.zh-Hans.json" })
            {
                var appendixPath = Path.Combine(Application.streamingAssetsPath, "Data", "localization", name);
                if (!File.Exists(appendixPath)) continue;
                var appendix = LocalizationTable.Parse(LocalizationTable.SimplifiedChinese, File.ReadAllText(appendixPath));
                foreach (string key in appendix.Keys)
                {
                    appendix.TryGet(key, out string text);
                    table.Add(key, text);
                }
            }
            var missing = keys.Where(key => !table.Contains(key)).OrderBy(key => key).ToList();

            Assert.That(keys, Is.Not.Empty, "前提:UXML 里用到了本地化键。");
            Assert.That(missing, Is.Empty, "UXML 用到了文本表里没有的键:" + string.Join(", ", missing));
        }

        /// <summary>扫描本身要抓得住问题:字面的 text、label、元素内容、选项列表、过小的内联字号都报出来。</summary>
        [Test]
        public void UxmlScanner_FlagsLiteralText_InAttributesContentAndChoices()
        {
            const string uxml = @"<ui:UXML xmlns:ui=""UnityEngine.UIElements"">
    <ui:Label text=""开始游戏"" />
    <ui:Slider label=""Volume"" />
    <ui:Label>退出</ui:Label>
    <ui:DropdownField choices=""全屏,窗口"" />
    <ui:Label text=""loc:settings.title"" style=""font-size: 12px;"" />
</ui:UXML>";

            var issues = UiTextScanner.ScanUxml("sample.uxml", uxml);

            Assert.That(issues.Select(issue => issue.Line), Is.EquivalentTo(new[] { 2, 3, 4, 5, 6 }), string.Join("\n", issues));
        }

        /// <summary>扫描不误报:<c>loc:键名</c>、空文本、名字与类名都是允许的,并且能把用到的键收集出来。</summary>
        [Test]
        public void UxmlScanner_AcceptsLocalizationKeysAndEmptyText_AndCollectsKeys()
        {
            const string uxml = @"<ui:UXML xmlns:ui=""UnityEngine.UIElements"">
    <ui:Label name=""title"" class=""shards-title"" text=""loc:settings.title"" />
    <ui:Toggle label=""loc:settings.display.vsync"" />
    <ui:Label name=""value"" text="""" style=""font-size: 18px;"" />
</ui:UXML>";
            var keys = new List<string>();

            var issues = UiTextScanner.ScanUxml("sample.uxml", uxml, keys);

            Assert.That(issues, Is.Empty, string.Join("\n", issues));
            Assert.That(keys, Is.EquivalentTo(new[] { "settings.title", "settings.display.vsync" }));
        }

        /// <summary>
        /// hud-and-menus"文字可读性":1920×1080 下正文字号不小于 18 像素。
        /// 工程里全部 USS 的字号(直接写的或通过变量引用的)都不小于这个下限。
        /// </summary>
        [Test]
        public void Uss_FontSizes_AreNeverBelow18Pixels()
        {
            var files = UiTextScanner.ReadFiles(Application.dataPath, "*.uss");
            Assert.That(files.Keys, Has.Some.EndsWith("ShardsTheme.uss"), "前提:全局主题在扫描范围内。");

            var issues = UiTextScanner.ScanUssFontSizes(files);

            Assert.That(issues, Is.Empty, string.Join("\n", issues));
        }

        [Test]
        public void UssScanner_FlagsFontSizesBelow18Pixels_IncludingThroughVariables()
        {
            var files = new Dictionary<string, string>
            {
                ["a.uss"] = ":root { --tiny: 14px; --ok: 18px; }\n.a { font-size: var(--tiny); }\n.b { font-size: var(--ok); }\n/* .x { font-size: 9px; } */\n.c { font-size: 16px; }\n.d { font-size: 20px; }\n.e { font-size: 120%; }",
            };

            var issues = UiTextScanner.ScanUssFontSizes(files);

            Assert.That(issues.Select(issue => issue.Line), Is.EquivalentTo(new[] { 2, 5, 7 }), string.Join("\n", issues));
        }

        /// <summary>任务 12.1:全局主题定义了四档稀有度色、警示色、己方色,以及说明文字里数值与关键词的颜色。</summary>
        [TestCase("--shards-color-rarity-common")]
        [TestCase("--shards-color-rarity-rare")]
        [TestCase("--shards-color-rarity-epic")]
        [TestCase("--shards-color-rarity-legendary")]
        [TestCase("--shards-color-warning")]
        [TestCase("--shards-color-friendly")]
        [TestCase("--shards-color-number")]
        [TestCase("--shards-color-keyword")]
        [TestCase("--shards-font-size-small")]
        [TestCase("--shards-font-size-body")]
        public void Theme_DefinesVariable(string variable)
        {
            Assert.That(File.ReadAllText(ThemeUssPath), Does.Match(@"(?m)^\s*" + variable + @"\s*:"));
        }

        /// <summary>任务 12.1:OFL 字体放在 Authored/Fonts 下,许可文件在它旁边,并记入 docs/third-party.md。</summary>
        [Test]
        public void ChineseFont_IsOflLicensed_WithLicenseFileAndThirdPartyEntry()
        {
            Assert.That(AssetDatabase.LoadAssetAtPath<Font>(FontDirectory + "/NotoSansSC-Regular.otf"), Is.Not.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<Font>(FontDirectory + "/NotoSansSC-Bold.otf"), Is.Not.Null);

            var license = File.ReadAllText(FontDirectory + "/LICENSE.txt");
            Assert.That(license, Does.Contain("SIL Open Font License"));

            var thirdParty = File.ReadAllText(Path.Combine(Application.dataPath, "..", "..", "docs", "third-party.md"));
            Assert.That(thirdParty, Does.Contain("Noto Sans SC"));
            Assert.That(thirdParty, Does.Contain("OFL"));
        }

        /// <summary>design.md D2:面板设置由生成脚本产出,挂着全局主题,以 1920×1080 为基准缩放。</summary>
        [Test]
        public void PanelSettings_IsGenerated_WithTheGlobalThemeAnd1080pReference()
        {
            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(UiAssetsGenerator.PanelSettingsPath);
            Assert.That(settings, Is.Not.Null, $"缺少 {UiAssetsGenerator.PanelSettingsPath};运行 tools/unity.ps1 generate。");
            Assert.That(Resources.Load<PanelSettings>(UiTheme.PanelSettingsResourcePath), Is.SameAs(settings), "运行时要能从 Resources 读到它。");

            Assert.That(AssetDatabase.GetAssetPath(settings.themeStyleSheet), Is.EqualTo(UiAssetsGenerator.ThemePath));
            Assert.That(settings.scaleMode, Is.EqualTo(PanelScaleMode.ScaleWithScreenSize));
            Assert.That(settings.referenceResolution, Is.EqualTo(new Vector2Int(1920, 1080)));
            Assert.That(settings.targetTexture, Is.Null);
        }
    }
}
