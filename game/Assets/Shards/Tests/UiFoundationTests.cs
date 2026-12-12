using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Localization;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Input;
using Shards.Game.UI;
using Shards.Game.UI.Dev;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 12.1:UI Toolkit 基础(design.md D17)。图层与模态栈、本地化绑定、主题里的字号与富文本样式、
    /// 中文字体的覆盖范围、世界坐标投影。对应 hud-and-menus 规格"界面文字本地化"与"文字可读性"。
    /// </summary>
    public sealed class UiFoundationTests : SimulatedInputTestBase
    {
        private UiRoot Ui => Bootstrap.Ui;

        private ThemeShowcaseScreen _showcase;

        protected override IEnumerator OnSceneReady()
        {
            Bootstrap.MainCamera.aspect = 16f / 9f;
            _showcase = Ui.Show(new ThemeShowcaseScreen(), UiLayer.Hud);
            // 等面板解析样式、算出布局。
            yield return WaitFrames(3);
        }

        /// <summary>任务 12.1:界面服务把唯一的面板分成世界、HUD、模态、覆盖四个图层,从下到上。</summary>
        [UnityTest]
        public IEnumerator UiRoot_ProvidesWorldHudModalAndOverlayLayers_FromBottomToTop()
        {
            var layers = new[] { UiLayer.World, UiLayer.Hud, UiLayer.Modal, UiLayer.Overlay }.Select(Ui.GetLayer).ToList();

            Assert.That(layers, Has.None.Null);
            Assert.That(layers.Select(layer => Ui.Root.IndexOf(layer)), Is.EqualTo(new[] { 0, 1, 2, 3 }), "图层在根元素里的先后就是叠放次序。");
            Assert.That(layers, Has.All.Matches<VisualElement>(layer => layer.pickingMode == PickingMode.Ignore), "图层本身不挡点击。");
            Assert.That(Ui.Root.panel, Is.Not.Null, "根元素已经挂在运行时面板上。");
            Assert.That(_showcase.Root.parent, Is.SameAs(Ui.GetLayer(UiLayer.Hud)));
            yield break;
        }

        /// <summary>
        /// hud-and-menus"界面文字本地化":UXML 里写的是键(<c>loc:键名</c>),界面上显示的是文本表里的文字。
        /// </summary>
        [UnityTest]
        public IEnumerator UxmlLocalizationKey_IsReplacedByTheTextFromTheTable()
        {
            var title = _showcase.Root.Q<Label>("title");
            var button = _showcase.Root.Q<Button>("sample-button");

            Assert.That(title.text, Is.EqualTo(Bootstrap.Localizer.Get("dev.themeShowcase.title")));
            Assert.That(title.text, Is.EqualTo("界面主题校验"));
            Assert.That(button.text, Is.EqualTo("返回"));
            Assert.That(Ui.Text.GetKey(title), Is.EqualTo("dev.themeShowcase.title"));

            var leftovers = _showcase.Root.Query<TextElement>().ToList().Where(element => element.text.StartsWith(UiText.KeyPrefix)).ToList();
            Assert.That(leftovers, Is.Empty, "界面上不应该还留着没有换成文字的键。");
            yield break;
        }

        /// <summary>
        /// hud-and-menus"界面文字本地化"/场景"所有文字可替换":把文本表中的一条文本改成另一段文字后启动游戏,
        /// 界面上对应位置显示修改后的文字。
        /// </summary>
        [UnityTest]
        public IEnumerator TextTableEntryEdited_ThenGameStarted_TheScreenShowsTheEditedText()
        {
            const string edited = "改写后的史诗";
            var directory = Path.Combine(Application.temporaryCachePath, "shards-edited-text-" + Guid.NewGuid().ToString("N"));
            CopyDirectory(GameContent.DefaultDataDirectory, directory);
            try
            {
                var tablePath = Path.Combine(directory, LocalizationTable.FilePath(LocalizationTable.SimplifiedChinese));
                var json = File.ReadAllText(tablePath);
                var changed = json.Replace("\"rarity.epic\": \"史诗\"", "\"rarity.epic\": \"" + edited + "\"");
                Assert.That(changed, Is.Not.EqualTo(json), "前提:文本表里有 rarity.epic 这一条。");
                File.WriteAllText(tablePath, changed);

                // 换一个读修改后文本表的启动对象,相当于改完文本表重新启动游戏。
                UnityEngine.Object.Destroy(Bootstrap.gameObject);
                yield return null;
                var host = new GameObject("Bootstrap (edited text table)");
                host.SetActive(false);
                var restarted = host.AddComponent<GameBootstrap>();
                restarted.DataDirectoryOverride = directory;
                host.SetActive(true);
                yield return null;

                var screen = restarted.Ui.Show(new ThemeShowcaseScreen(), UiLayer.Hud);

                Assert.That(screen.Root.Q<Label>("rarity-epic").text, Is.EqualTo(edited));
                Assert.That(screen.Root.Q<Label>("rarity-rare").text, Is.EqualTo("稀有"), "没改的条目不受影响。");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        /// <summary>
        /// hud-and-menus"界面文字本地化"/场景"缺失翻译时回退":当前语言缺少某条文本的翻译时,
        /// 该处显示简体中文文本,而不是空白或键名。
        /// </summary>
        [UnityTest]
        public IEnumerator CurrentLanguageMissingATranslation_TheScreenFallsBackToSimplifiedChinese()
        {
            var partial = new LocalizationTable("en", new Dictionary<string, string> { { "rarity.rare", "Rare" } });

            Bootstrap.Localizer.SetLanguage(partial);
            Ui.Text.Refresh();

            Assert.That(_showcase.Root.Q<Label>("rarity-rare").text, Is.EqualTo("Rare"), "当前语言有的条目用当前语言。");
            Assert.That(_showcase.Root.Q<Label>("rarity-epic").text, Is.EqualTo("史诗"), "当前语言没有的条目回退到简体中文。");
            Assert.That(_showcase.Root.Q<Label>("title").text, Is.EqualTo("界面主题校验"));
            yield break;
        }

        /// <summary>
        /// hud-and-menus"文字可读性":1920×1080 下正文字号不小于 18 像素。
        /// 面板以 1920×1080 为基准缩放,所以面板坐标里的字号就是 1080p 下的像素字号。
        /// </summary>
        [UnityTest]
        public IEnumerator BodyText_IsNeverSmallerThan18Pixels_At1920x1080()
        {
            var texts = _showcase.Root.Query<TextElement>().ToList().Where(element => !string.IsNullOrEmpty(element.text)).ToList();
            Assert.That(texts.Count, Is.GreaterThan(10), "前提:校验画面上有足够多的文字元素。");

            foreach (var element in texts)
            {
                Assert.That(element.resolvedStyle.fontSize, Is.GreaterThanOrEqualTo(UiTheme.MinimumFontSize),
                    $"元素 {element.name}(\"{element.text}\")的字号小于 18 像素。");
            }

            Assert.That(_showcase.SmallDescription.resolvedStyle.fontSize, Is.EqualTo(18f), "最小一档正文正好是 18 像素。");
            Assert.That(_showcase.ItemDescription.resolvedStyle.fontSize, Is.EqualTo(20f));
            Assert.That(Ui.Document.panelSettings.scaleMode, Is.EqualTo(PanelScaleMode.ScaleWithScreenSize));
            Assert.That(Ui.Document.panelSettings.referenceResolution, Is.EqualTo(new Vector2Int(1920, 1080)));
            yield break;
        }

        /// <summary>
        /// hud-and-menus"文字可读性"/场景"说明中的数值突出":查看一件遗物的说明时,
        /// 说明里的数值和状态效果名称以不同颜色或字重显示。
        /// </summary>
        [UnityTest]
        public IEnumerator RelicDescription_NumbersAndStatusNames_AreStyledDifferentlyFromBodyText()
        {
            Assert.That(Ui.IsThemeResolved, Is.True, "数值色与关键词色应该已经从主题的 USS 变量读到。");
            var style = Ui.Text.Style;
            var description = _showcase.ItemDescription;
            var bodyColor = "#" + ColorUtility.ToHtmlStringRGB(description.resolvedStyle.color);

            // 遗物"余烬护符"的说明:数值 3(半径)和 40(伤害),关键词"燃烧"。
            Assert.That(description.enableRichText, Is.True);
            Assert.That(description.text, Does.Contain(style.NumberOpen + "3" + style.NumberClose));
            Assert.That(description.text, Does.Contain(style.NumberOpen + "40" + style.NumberClose));
            Assert.That(description.text, Does.Contain(style.KeywordOpen + "燃烧" + style.KeywordClose));
            Assert.That(description.text, Does.Not.Contain("<num>").And.Not.Contain("<kw>"), "文本表的标记不应该原样出现在界面上。");

            Assert.That(style.NumberOpen, Does.StartWith("<color=#"), "数值换颜色。");
            Assert.That(style.KeywordOpen, Does.StartWith("<b><color=#"), "关键词换颜色并加粗。");
            Assert.That(style.NumberOpen, Does.Not.Contain(bodyColor), "数值的颜色不同于正文。");
            Assert.That(style.KeywordOpen, Does.Not.Contain(bodyColor), "关键词的颜色不同于正文。");
            Assert.That(style.KeywordOpen, Does.Not.Contain(style.NumberOpen), "数值与关键词彼此也不同色。");
            yield break;
        }

        /// <summary>任务 12.1:带参数的文字换参数后立即更新,键不变。</summary>
        [UnityTest]
        public IEnumerator LocalizedText_WithArguments_UpdatesWhenTheArgumentsChange()
        {
            var value = _showcase.Root.Q<Label>("sample-value");
            Assert.That(value.text, Is.EqualTo("60%"));

            Ui.Text.SetArgs(value, new LocArgs { { "value", 35 } });

            Assert.That(value.text, Is.EqualTo("35%"));
            Assert.That(Ui.Text.GetKey(value), Is.EqualTo("settings.value.percent"));
            yield break;
        }

        /// <summary>
        /// 任务 12.1:中文字体覆盖文本表里出现的每一个字。主题给正文用常规体、给标题用粗体,两个字体文件都要查。
        /// </summary>
        [UnityTest]
        public IEnumerator ChineseFont_CoversEveryCharacterUsedInTheTextTable()
        {
            var body = _showcase.ItemDescription.resolvedStyle.unityFontDefinition.font;
            var heading = _showcase.Root.Q<Label>("title").resolvedStyle.unityFontDefinition.font;
            Assert.That(body, Is.Not.Null, "正文没有解析出字体。");
            Assert.That(heading, Is.Not.Null, "标题没有解析出字体。");
            Assert.That(body.name, Is.EqualTo("NotoSansSC-Regular"));
            Assert.That(heading.name, Is.EqualTo("NotoSansSC-Bold"));
            Assert.That(body.dynamic, Is.True, "字体应该是动态字形图集。");

            var table = Bootstrap.Combat.Localization;
            var characters = new HashSet<char>();
            foreach (var key in table.Keys)
            {
                table.TryGet(key, out var text);
                foreach (var character in text)
                {
                    if (!char.IsWhiteSpace(character) && !char.IsControl(character))
                    {
                        characters.Add(character);
                    }
                }
            }

            Assert.That(characters.Count, Is.GreaterThan(300), "前提:文本表里有足够多的不同的字。");
            foreach (var font in new[] { body, heading })
            {
                var missing = characters.Where(character => !font.HasCharacter(character)).OrderBy(character => character).ToArray();
                Assert.That(missing, Is.Empty, $"{font.name} 缺少这些字:{new string(missing)}");
            }

            yield break;
        }

        /// <summary>
        /// 任务 12.1(design.md D18、D19):模态界面是一个栈。栈非空时输入在界面动作表;
        /// 栈里有要求暂停的界面时游戏暂停;只有栈顶可见;清空后恢复原来的输入模式并解除暂停。
        /// </summary>
        [UnityTest]
        public IEnumerator ModalStack_SwitchesInputToUi_PausesWhileAPausingScreenIsOpen_AndRestoresOnClose()
        {
            GameInput.SetMode(InputMode.Gameplay);
            var pausing = new TestModal(pausesGame: true);
            var child = new TestModal(pausesGame: false);
            var changes = 0;
            Ui.ModalsChanged += () => changes++;

            Ui.PushModal(pausing);
            yield return null;

            Assert.That(Ui.TopModal, Is.SameAs(pausing));
            Assert.That(GameInput.Mode, Is.EqualTo(InputMode.Ui), "打开模态界面时切到界面动作表。");
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.True, "要求暂停的界面打开期间游戏暂停。");
            Assert.That(Time.timeScale, Is.Zero);

            Ui.PushModal(child);
            yield return null;

            Assert.That(Ui.TopModal, Is.SameAs(child));
            Assert.That(pausing.Root.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "被压住的界面不可见。");
            Assert.That(child.Root.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.True, "下面的界面仍然要求暂停。");

            child.Close();
            yield return null;

            Assert.That(Ui.TopModal, Is.SameAs(pausing));
            Assert.That(pausing.Root.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "收起栈顶后下面的界面重新露出来。");
            Assert.That(child.IsOpen, Is.False);
            Assert.That(child.ClosedCount, Is.EqualTo(1));

            pausing.Close();
            yield return null;

            Assert.That(Ui.IsModalOpen, Is.False);
            Assert.That(GameInput.Mode, Is.EqualTo(InputMode.Gameplay), "栈清空后恢复打开之前的输入模式。");
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(changes, Is.EqualTo(4));
        }

        /// <summary>
        /// 任务 12.1(design.md D17):跟随世界物体的元素按世界坐标投影定位;点在镜头后面时隐藏。
        /// </summary>
        [UnityTest]
        public IEnumerator WorldAnchor_IsPlacedAtTheProjectionOfAWorldPosition_AndHiddenBehindTheCamera()
        {
            var camera = Bootstrap.MainCamera;
            camera.transform.SetPositionAndRotation(new Vector3(0f, 2f, -8f), Quaternion.identity);
            var anchor = Ui.CreateWorldAnchor("test-anchor");
            var marker = new VisualElement();
            marker.style.width = 40f;
            marker.style.height = 20f;
            anchor.Add(marker);
            var world = new Vector3(2f, 3f, 4f);

            var visible = Ui.PlaceAtWorld(anchor, world);
            yield return WaitFrames(2);

            var viewport = camera.WorldToViewportPoint(world);
            var expected = new Vector2(viewport.x * Ui.PanelSize.x, (1f - viewport.y) * Ui.PanelSize.y);
            Assert.That(visible, Is.True);
            Assert.That(anchor.parent, Is.SameAs(Ui.GetLayer(UiLayer.World)));
            Assert.That(viewport.x, Is.InRange(0.5f, 1f), "前提:这个点在画面右半边。");
            Assert.That(viewport.y, Is.InRange(0.5f, 1f), "前提:这个点在画面上半边。");
            Assert.That(marker.worldBound.center.x, Is.EqualTo(expected.x).Within(1f), "子元素以投影点为中心(横向)。");
            Assert.That(marker.worldBound.center.y, Is.EqualTo(expected.y).Within(1f), "子元素以投影点为中心(纵向)。");

            var behind = Ui.PlaceAtWorld(anchor, new Vector3(0f, 2f, -20f));
            yield return null;

            Assert.That(behind, Is.False);
            Assert.That(anchor.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "镜头后面的点不显示。");
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source))
            {
                if (!file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
                }
            }

            foreach (var directory in Directory.GetDirectories(source))
            {
                CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
            }
        }

        private sealed class TestModal : UiScreen
        {
            private readonly bool _pausesGame;

            public TestModal(bool pausesGame)
            {
                _pausesGame = pausesGame;
            }

            public int ClosedCount { get; private set; }

            public override string TreePath => "UI/Dev/ThemeShowcase";

            public override bool PausesGame => _pausesGame;

            protected override void OnClose() => ClosedCount++;
        }
    }
}
