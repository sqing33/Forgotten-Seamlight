using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Combat;
using Shards.Game.Rooms;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>房间测试共用的东西:样例模板、从磁盘读模板、拼一份有毛病的布局。</summary>
    public static class RoomTestSupport
    {
        /// <summary>任务 10.1 用来验证搭建流程的样例模板:有掩体、平台和两条坡道。</summary>
        public const string SampleTemplateId = "pastoral.ots.combat.orchard";

        public static IContentSource DataSource => new DirectoryContentSource(GameContent.DefaultDataDirectory);

        /// <summary>模板清单里的全部 id(测试用例按它展开)。</summary>
        public static IReadOnlyList<string> TemplateIds()
        {
            var issues = new List<ContentIssue>();
            var ids = LayoutRoomTemplateSource.ReadIndex(DataSource, issues);
            Assert.That(issues, Is.Empty, "房间模板清单读不出来:\n" + Describe(issues));
            return ids;
        }

        /// <summary>磁盘上某个模板的 JSON 文本。</summary>
        public static string LoadText(string templateId = SampleTemplateId)
        {
            return DataSource.ReadText(RoomLayoutFiles.FileOf(templateId));
        }

        /// <summary>从磁盘读出一份布局(每次都是新的对象,测试可以随意改它)。</summary>
        public static RoomLayout LoadLayout(string templateId = SampleTemplateId)
        {
            var issues = new List<ContentIssue>();
            var layout = RoomLayoutReader.Read(templateId, LoadText(templateId), issues);
            Assert.That(issues, Is.Empty, $"模板 {templateId} 的格式有问题:\n" + Describe(issues));
            return layout;
        }

        public static List<ContentIssue> ReadIssues(string json, string templateId = SampleTemplateId)
        {
            var issues = new List<ContentIssue>();
            RoomLayoutReader.Read(templateId, json, issues);
            return issues;
        }

        public static List<ContentIssue> ValidateLayout(RoomLayout layout, RoomBuildConfig config)
        {
            var issues = new List<ContentIssue>();
            RoomLayoutValidator.Validate(layout, config, issues);
            return issues;
        }

        public static RoomBox Box(float x, float z, float sizeX, float sizeZ, float height, float baseHeight = 0f)
        {
            return new RoomBox { Center = new Vector2(x, z), Size = new Vector2(sizeX, sizeZ), Height = height, Base = baseHeight };
        }

        public static string Describe(IEnumerable<ContentIssue> issues) => string.Join("\n", issues.Select(issue => "  " + issue));

        /// <summary>断言问题清单里有一条指向 <paramref name="field"/> 的问题,并且写明了是哪个模板的哪个文件。</summary>
        public static void AssertIssue(IReadOnlyList<ContentIssue> issues, string field, string templateId = SampleTemplateId)
        {
            Assert.That(
                issues.Any(issue => issue.Field == field && issue.Id == templateId && issue.Table == RoomLayoutFiles.FileOf(templateId)),
                Is.True,
                $"应当有一条指向模板 {templateId} 的字段 {field} 的问题。实际的问题:\n{Describe(issues)}");

            var text = issues.First(issue => issue.Field == field).ToString();
            Assert.That(text, Does.Contain(templateId).And.Contain(field), "问题的文字里要写明模板和字段。");
        }
    }
}
