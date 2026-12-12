using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Localization;

namespace Shards.Core.Tests.Localization
{
    /// <summary>任务 1.6:D20 的本地化查表。场景出自 hud-and-menus 规格"界面文字本地化"。</summary>
    public class LocalizerTests
    {
        private static InMemoryContentSource Source(string zhHans, string english)
        {
            var source = new InMemoryContentSource();
            source.Set("localization/zh-Hans.json", zhHans);
            if (english != null)
            {
                source.Set("localization/en.json", english);
            }

            return source;
        }

        [Test]
        public void 场景_所有文字可替换_改文本表后重新启动显示修改后的文字()
        {
            InMemoryContentSource source = Source(@"{ ""menu.start"": ""开始游戏"", ""menu.quit"": ""退出"" }", null);
            Localizer before = Localizer.Load(source, LocalizationTable.SimplifiedChinese);
            Assert.AreEqual("开始游戏", before.Get("menu.start"));

            // 把文本表中的一条文本改成另一段文字,然后"重新启动"(重新读取文本表)。
            source.Set("localization/zh-Hans.json", @"{ ""menu.start"": ""踏入裂隙"", ""menu.quit"": ""退出"" }");
            Localizer after = Localizer.Load(source, LocalizationTable.SimplifiedChinese);

            Assert.AreEqual("踏入裂隙", after.Get("menu.start"));
            Assert.AreEqual("退出", after.Get("menu.quit"), "没改的文本不受影响");
        }

        [Test]
        public void 场景_缺失翻译时回退_当前语言缺少某条文本时显示简体中文()
        {
            InMemoryContentSource source = Source(
                @"{ ""menu.start"": ""开始游戏"", ""menu.settings"": ""设置"" }",
                @"{ ""menu.start"": ""Start"" }");
            Localizer localizer = Localizer.Load(source, "en");
            var log = new List<string>();
            localizer.Log = log.Add;

            Assert.AreEqual("en", localizer.Language);
            Assert.AreEqual("Start", localizer.Get("menu.start"), "有翻译时用当前语言");
            Assert.AreEqual("设置", localizer.Get("menu.settings"), "缺翻译时回退到简体中文,而不是空白或键名");
            Assert.IsTrue(localizer.HasKey("menu.settings"));
            Assert.AreEqual(0, log.Count, "回退到简体中文不算错误");
        }

        [Test]
        public void 简体中文也没有时显示带标记的键名并只记一次日志()
        {
            Localizer localizer = Localizer.Load(Source(@"{ ""menu.start"": ""开始游戏"" }", @"{ }"), "en");
            var log = new List<string>();
            localizer.Log = log.Add;

            LocalizedText text = localizer.GetText("menu.nothing", null);
            Assert.IsTrue(text.IsMissing);
            Assert.AreEqual("⟦menu.nothing⟧", text.ToString());
            Assert.AreEqual("⟦menu.nothing⟧", localizer.Get("menu.nothing"));
            Assert.IsFalse(localizer.HasKey("menu.nothing"));
            Assert.AreEqual(1, log.Count);
            StringAssert.Contains("menu.nothing", log[0]);

            localizer.ShowMissingKeyMarker = false;
            Assert.AreEqual(string.Empty, localizer.Get("menu.nothing"), "正式构建可以不显示键名标记");
        }

        [Test]
        public void 带参数的文本按名字代入()
        {
            var table = new LocalizationTable("zh-Hans", new Dictionary<string, string>
            {
                { "hud.cooldown", "{skill} 还需 {seconds:0.0} 秒" },
                { "item.chance", "有 {chance:0%} 的几率附加燃烧,持续 {duration} 秒" },
                { "item.count", "每第 {n} 发" },
            });
            var localizer = new Localizer(table);

            Assert.AreEqual("突进斩 还需 2.5 秒", localizer.Get("hud.cooldown", new LocArgs { { "skill", "突进斩" }, { "seconds", 2.46f } }));
            Assert.AreEqual("有 25% 的几率附加燃烧,持续 0.3 秒", localizer.Get("item.chance", new LocArgs { { "chance", 0.25f }, { "duration", 0.3f } }));
            Assert.AreEqual("每第 4 发", localizer.Get("item.count", new LocArgs().With("n", 4)));
        }

        [Test]
        public void 缺少参数时保留占位符并记日志()
        {
            var table = new LocalizationTable("zh-Hans", new Dictionary<string, string> { { "item.count", "每第 {n} 发" } });
            var localizer = new Localizer(table);
            var log = new List<string>();
            localizer.Log = log.Add;

            Assert.AreEqual("每第 {n} 发", localizer.Get("item.count"));
            Assert.AreEqual(1, log.Count);
            StringAssert.Contains("item.count", log[0]);
        }

        [Test]
        public void 双写花括号表示字面的花括号()
        {
            var table = new LocalizationTable("zh-Hans", new Dictionary<string, string> { { "help.braces", "写作 {{name}},得到 {name}" } });
            var localizer = new Localizer(table);

            Assert.AreEqual("写作 {name},得到 剑", localizer.Get("help.braces", new LocArgs { { "name", "剑" } }));
        }

        [Test]
        public void 数值与关键词的富文本标记被分成带种类的片段()
        {
            var table = new LocalizationTable("zh-Hans", new Dictionary<string, string>
            {
                { "relic.ember.desc", "击杀<kw>燃烧</kw>中的敌人时引发爆炸,造成 <num>{damage}</num> 点伤害" },
            });
            var localizer = new Localizer(table);

            LocalizedText text = localizer.GetText("relic.ember.desc", new LocArgs { { "damage", 30 } });

            Assert.AreEqual(5, text.Segments.Count);
            Assert.AreEqual(TextSegmentKind.Plain, text.Segments[0].Kind);
            Assert.AreEqual("击杀", text.Segments[0].Text);
            Assert.AreEqual(TextSegmentKind.Keyword, text.Segments[1].Kind);
            Assert.AreEqual("燃烧", text.Segments[1].Text);
            Assert.AreEqual(TextSegmentKind.Plain, text.Segments[2].Kind);
            Assert.AreEqual(TextSegmentKind.Number, text.Segments[3].Kind);
            Assert.AreEqual("30", text.Segments[3].Text);
            Assert.AreEqual(TextSegmentKind.Plain, text.Segments[4].Kind);

            Assert.AreEqual("击杀燃烧中的敌人时引发爆炸,造成 30 点伤害", text.ToString(), "纯文本里不带标记");

            var style = new RichTextStyle("<color=#FFD24A>", "</color>", "<b>", "</b>");
            Assert.AreEqual("击杀<b>燃烧</b>中的敌人时引发爆炸,造成 <color=#FFD24A>30</color> 点伤害", text.ToRichText(style));
        }

        [Test]
        public void 参数里的尖括号不会被当成标记()
        {
            var table = new LocalizationTable("zh-Hans", new Dictionary<string, string> { { "hint.key", "按 {key} 交互" } });
            var localizer = new Localizer(table);

            LocalizedText text = localizer.GetText("hint.key", new LocArgs { { "key", "<num>F</num>" } });
            Assert.AreEqual(1, text.Segments.Count);
            Assert.AreEqual("按 <num>F</num> 交互", text.ToString());
        }

        [Test]
        public void 文本表必须是键到字符串的平铺对象()
        {
            Assert.Throws<ContentFormatException>(() => LocalizationTable.Parse("zh-Hans", "[]"));
            Assert.Throws<ContentFormatException>(() => LocalizationTable.Parse("zh-Hans", @"{ ""a"": 1 }"));
            Assert.Throws<ContentFormatException>(() => LocalizationTable.Parse("zh-Hans", @"{ ""a"": "));
            Assert.Throws<ContentFormatException>(() => Localizer.Load(new InMemoryContentSource(), "zh-Hans"));
        }

        [Test]
        public void 仓库里的简体中文文本表能加载并查到稀有度名称()
        {
            Localizer localizer = Localizer.Load(TestData.RealSource(), LocalizationTable.SimplifiedChinese);
            Assert.AreEqual("普通", localizer.Get(Rarities.NameKey(Rarity.Common)));
            Assert.AreEqual("史诗", localizer.Get(Rarities.NameKey(Rarity.Epic)));
        }
    }
}
