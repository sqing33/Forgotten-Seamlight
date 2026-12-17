using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Data;

namespace Shards.Core.Tests.Data
{
    /// <summary>任务 1.5:D4 的内容定义模型、JSON 加载与启动校验。</summary>
    public class ContentValidationTests
    {
        /// <summary>样例模组的行为:什么都不做,只用来通过"behavior 已注册且种类正确"的校验。</summary>
        private sealed class SampleBehavior : ModBehavior
        {
            protected override void InstallMelee(ModContext context)
            {
            }

            protected override void InstallRanged(ModContext context)
            {
            }
        }

        private const string SampleTags = @"[
            { ""id"": ""tag.fire"", ""nameKey"": ""sample.fire.name"", ""descKey"": ""sample.fire.desc"" },
            { ""id"": ""tag.frost"", ""nameKey"": ""sample.frost.name"" }
        ]";

        private const string SampleMods = @"[
            {
                ""id"": ""mod.sample"",
                ""nameKey"": ""mod.sample.name"",
                ""meleeDescKey"": ""mod.sample.desc"",
                ""rangedDescKey"": ""mod.sample.ranged"",
                ""castingDescKey"": ""mod.sample.casting"",
                ""rarity"": ""rare"",
                ""tags"": [""tag.fire""],
                ""behavior"": ""sample.behavior"",
                ""values"": { ""burnChance"": 0.25, ""everyNthShot"": 4 }
            }
        ]";

        private const string SampleLocalizationEntries =
            @", ""sample.fire.name"": ""火焰"", ""sample.fire.desc"": ""持有 2 件火焰物品时激活共鸣"", ""sample.frost.name"": ""冰霜"""
            + @", ""mod.sample.name"": ""样例模组"", ""mod.sample.desc"": ""样例说明"", ""mod.sample.ranged"": ""样例说明(远程)"", ""mod.sample.casting"": ""样例说明(施法)""";

        private static BehaviorRegistry SampleBehaviors()
        {
            BehaviorRegistry registry = CoreBehaviors.CreateRegistry();
            registry.Register<IModBehavior>("sample.behavior", () => new SampleBehavior());
            return registry;
        }

        private static InMemoryContentSource ValidSample()
        {
            return TestData.EmptySource()
                .Set("tags.json", SampleTags)
                .Set("mods.json", SampleMods)
                .Set("localization/zh-Hans.json", TestData.BaseLocalization(SampleLocalizationEntries));
        }

        private static List<ContentIssue> IssuesOf(ContentLoadResult result, ContentIssueCode code)
        {
            var list = new List<ContentIssue>();
            foreach (ContentIssue issue in result.Issues)
            {
                if (issue.Code == code)
                {
                    list.Add(issue);
                }
            }

            return list;
        }

        private static string Describe(ContentLoadResult result)
        {
            var lines = new List<string>();
            foreach (ContentIssue issue in result.Issues)
            {
                lines.Add(issue.ToString());
            }

            return string.Join("\n", lines.ToArray());
        }

        [Test]
        public void 合法样例通过校验()
        {
            ContentLoadResult result = ContentLoader.Load(ValidSample(), SampleBehaviors());

            Assert.IsTrue(result.Ok, Describe(result));
            Assert.AreEqual(2, result.Database.Tags.Count);
            Assert.AreEqual(1, result.Database.Mods.Count);

            ModDef mod = result.Database.Mods.Get("mod.sample");
            Assert.AreEqual("mod.sample.name", mod.NameKey);
            Assert.AreEqual(Rarity.Rare, mod.Rarity);
            Assert.AreEqual("sample.behavior", mod.Behavior);
            CollectionAssert.AreEqual(new[] { "tag.fire" }, mod.Tags);
            Assert.AreEqual(0.25f, mod.GetValue("burnChance"), 1e-6f);
            Assert.AreEqual(4f, mod.GetValue("everyNthShot"), 1e-6f);
            Assert.AreEqual(7f, mod.GetValue("notThere", 7f), 1e-6f);
            Assert.Throws<KeyNotFoundException>(() => mod.GetValue("notThere"));

            Assert.AreSame(mod, result.Database.Find("mod.sample"));
            Assert.IsNull(result.Database.Find("mod.nothing"));
            Assert.DoesNotThrow(() => result.ThrowIfInvalid());
        }

        [Test]
        public void 重复id报出明确错误()
        {
            string duplicated = @"[
                { ""id"": ""tag.fire"", ""nameKey"": ""tag.fire.name"" },
                { ""id"": ""tag.fire"", ""nameKey"": ""tag.frost.name"" },
                { ""id"": ""tag.frost"", ""nameKey"": ""tag.frost.name"" }
            ]";
            ContentLoadResult result = ContentLoader.Load(ValidSample().Set("tags.json", duplicated), SampleBehaviors());

            List<ContentIssue> issues = IssuesOf(result, ContentIssueCode.DuplicateId);
            Assert.AreEqual(1, issues.Count, Describe(result));
            Assert.AreEqual("tags", issues[0].Table);
            Assert.AreEqual("tag.fire", issues[0].Id);
            StringAssert.Contains("tag.fire", issues[0].ToString());
            StringAssert.Contains("重复", issues[0].ToString());
        }

        [Test]
        public void 跨表的重复id同样报错()
        {
            string modWithTagId = SampleMods.Replace("\"mod.sample\"", "\"tag.fire\"");
            ContentLoadResult result = ContentLoader.Load(ValidSample().Set("mods.json", modWithTagId), SampleBehaviors());

            List<ContentIssue> issues = IssuesOf(result, ContentIssueCode.DuplicateId);
            Assert.AreEqual(1, issues.Count, Describe(result));
            Assert.AreEqual("mods", issues[0].Table);
            StringAssert.Contains("tags", issues[0].Message);
        }

        [Test]
        public void 悬空引用报出明确错误()
        {
            string dangling = SampleMods.Replace("[\"tag.fire\"]", "[\"tag.storm\"]");
            ContentLoadResult result = ContentLoader.Load(ValidSample().Set("mods.json", dangling), SampleBehaviors());

            List<ContentIssue> issues = IssuesOf(result, ContentIssueCode.DanglingReference);
            Assert.AreEqual(1, issues.Count, Describe(result));
            Assert.AreEqual("mods", issues[0].Table);
            Assert.AreEqual("mod.sample", issues[0].Id);
            Assert.AreEqual("tags[0]", issues[0].Field);
            StringAssert.Contains("tag.storm", issues[0].Message);
            StringAssert.Contains("不存在", issues[0].Message);
        }

        [Test]
        public void 缺失本地化键报出明确错误()
        {
            string withoutDesc = TestData.BaseLocalization(SampleLocalizationEntries.Replace(@", ""mod.sample.desc"": ""样例说明""", ""));
            ContentLoadResult result = ContentLoader.Load(ValidSample().Set("localization/zh-Hans.json", withoutDesc), SampleBehaviors());

            List<ContentIssue> issues = IssuesOf(result, ContentIssueCode.MissingLocalizationKey);
            Assert.AreEqual(1, issues.Count, Describe(result));
            Assert.AreEqual("mods", issues[0].Table);
            Assert.AreEqual("mod.sample", issues[0].Id);
            Assert.AreEqual("meleeDescKey", issues[0].Field);
            StringAssert.Contains("mod.sample.desc", issues[0].Message);
            StringAssert.Contains("zh-Hans", issues[0].Message);
        }

        [Test]
        public void 未注册的behavior报出明确错误()
        {
            // 只有规则核心内置的行为,没有样例模组用到的那个。
            ContentLoadResult result = ContentLoader.Load(ValidSample(), CoreBehaviors.CreateRegistry());

            List<ContentIssue> issues = IssuesOf(result, ContentIssueCode.UnknownBehavior);
            Assert.AreEqual(1, issues.Count, Describe(result));
            Assert.AreEqual("mod.sample", issues[0].Id);
            StringAssert.Contains("sample.behavior", issues[0].Message);
        }

        [Test]
        public void 构筑物品缺少behavior_稀有度或标签时报错()
        {
            string bare = @"[ { ""id"": ""mod.bare"", ""nameKey"": ""mod.sample.name"" } ]";
            ContentLoadResult result = ContentLoader.Load(ValidSample().Set("mods.json", bare), SampleBehaviors());

            Assert.AreEqual(1, IssuesOf(result, ContentIssueCode.UnknownBehavior).Count, Describe(result));
            List<ContentIssue> invalid = IssuesOf(result, ContentIssueCode.InvalidValue);
            var fields = new List<string>();
            foreach (ContentIssue issue in invalid)
            {
                fields.Add(issue.Field);
            }

            CollectionAssert.AreEquivalent(new[] { "rarity", "meleeDescKey", "rangedDescKey", "castingDescKey", "tags" }, fields, Describe(result));
        }

        [Test]
        public void 未知字段和缺少必填字段报解析错误并指出是哪一条()
        {
            string typo = @"[
                { ""id"": ""tag.fire"", ""nameKey"": ""tag.fire.name"", ""nmaeKey"": ""写错的字段"" },
                { ""id"": ""tag.frost"" }
            ]";
            ContentLoadResult result = ContentLoader.Load(TestData.EmptySource().Set("tags.json", typo), SampleBehaviors());

            List<ContentIssue> issues = IssuesOf(result, ContentIssueCode.ParseError);
            Assert.AreEqual(2, issues.Count, Describe(result));
            Assert.AreEqual("tag.fire", issues[0].Id);
            StringAssert.Contains("nmaeKey", issues[0].Message);
            Assert.AreEqual("tag.frost", issues[1].Id);
            StringAssert.Contains("nameKey", issues[1].Message);
        }

        [Test]
        public void 文件缺失或不是合法JSON时报错而不是抛异常()
        {
            InMemoryContentSource source = ValidSample();
            source.Remove("relics.json");
            source.Set("boons.json", "[ { \"id\": ");
            ContentLoadResult result = ContentLoader.Load(source, SampleBehaviors());

            List<ContentIssue> missing = IssuesOf(result, ContentIssueCode.MissingFile);
            Assert.AreEqual(1, missing.Count, Describe(result));
            Assert.AreEqual("relics.json", missing[0].Table);

            List<ContentIssue> parse = IssuesOf(result, ContentIssueCode.ParseError);
            Assert.AreEqual(1, parse.Count, Describe(result));
            Assert.AreEqual("boons.json", parse[0].Table);
        }

        [Test]
        public void 校验未通过时启动入口抛出列出全部问题的异常()
        {
            InMemoryContentSource source = ValidSample();
            source.Set("mods.json", SampleMods.Replace("tag.fire", "tag.storm").Replace("sample.behavior", "nothing.registered"));
            ContentLoadResult result = ContentLoader.Load(source, SampleBehaviors());

            ContentValidationException error = Assert.Throws<ContentValidationException>(() => result.ThrowIfInvalid());
            Assert.AreEqual(2, error.Issues.Count);
            StringAssert.Contains("tag.storm", error.Message);
            StringAssert.Contains("nothing.registered", error.Message);
        }

        [Test]
        public void 行为注册表按标识创建行为并拒绝重复注册()
        {
            BehaviorRegistry registry = SampleBehaviors();
            Assert.IsTrue(registry.Contains("sample.behavior"));
            Assert.IsNotNull(registry.Create<IModBehavior>("sample.behavior"));
            Assert.Throws<KeyNotFoundException>(() => registry.Create<IModBehavior>("sample.other"));
            Assert.Throws<System.InvalidOperationException>(() => registry.Register<IModBehavior>("sample.behavior", () => new SampleBehavior()));
        }

        [Test]
        public void 仓库里的正式数据表通过启动校验()
        {
            ContentLoadResult result = ContentLoader.Load(TestData.RealSource());
            Assert.IsTrue(result.Ok, Describe(result));
        }
    }
}
