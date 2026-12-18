using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Run;

namespace Shards.Core.Tests.Difficulty
{
    /// <summary>任务 4.3 的测试共用的数据构造:在正式数据的副本上改动个别字段后重新加载。</summary>
    public static class EncounterTestData
    {
        public const string Pastoral = "world.pastoral";

        /// <summary>一个不存在原生敌人的世界 id,用来代表"非田园世界"。</summary>
        public const string OtherWorld = "world.other";

        public static readonly ViewMode[] Phase1Modes = { ViewMode.OverShoulder, ViewMode.FirstPerson, ViewMode.TopDown2D };

        /// <summary>正式数据全部文件的内存副本。</summary>
        public static InMemoryContentSource FullSource()
        {
            DirectoryContentSource real = TestData.RealSource();
            var source = new InMemoryContentSource();
            var database = new ContentDatabase();
            for (int i = 0; i < database.Tables.Count; i++)
            {
                string file = database.Tables[i].FileName;
                source.Set(file, real.ReadText(file));
            }

            source.Set(CombatConfig.FileName, real.ReadText(CombatConfig.FileName));
            source.Set(DifficultyConfig.FileName, real.ReadText(DifficultyConfig.FileName));
            source.Set(BuildConfig.FileName, real.ReadText(BuildConfig.FileName));
            source.Set(RunConfig.FileName, real.ReadText(RunConfig.FileName));
            source.Set("localization/zh-Hans.json", real.ReadText("localization/zh-Hans.json"));
            foreach (string appendix in new[] { "localization/meta.zh-Hans.json", "localization/wp07.zh-Hans.json", "localization/wp11.zh-Hans.json", "localization/wp09a.zh-Hans.json", "localization/wp09b.zh-Hans.json", "localization/wp09c.zh-Hans.json", "localization/wp09d.zh-Hans.json", "localization/wp12a.zh-Hans.json", "localization/wp13.zh-Hans.json", "localization/wp12b.zh-Hans.json", "localization/wp21.zh-Hans.json" })
            {
                if (real.Exists(appendix))
                {
                    source.Set(appendix, real.ReadText(appendix));
                }
            }

            return source;
        }

        /// <summary>改动某张表里的一条定义后加载。</summary>
        public static ContentLoadResult LoadWithDef(string fileName, string id, Action<JObject> edit)
        {
            InMemoryContentSource source = FullSource();
            JArray array = JArray.Parse(source.ReadText(fileName));
            bool found = false;
            foreach (JToken token in array)
            {
                if ((string)token["id"] == id)
                {
                    edit((JObject)token);
                    found = true;
                }
            }

            if (!found)
            {
                throw new InvalidOperationException(fileName + " 里没有 " + id);
            }

            return ContentLoader.Load(source.Set(fileName, array.ToString()));
        }

        /// <summary>改动 difficulty.json 后加载(其余文件是正式数据)。</summary>
        public static ContentLoadResult LoadWithDifficulty(Action<JObject> edit)
        {
            InMemoryContentSource source = FullSource();
            JObject root = JObject.Parse(source.ReadText(DifficultyConfig.FileName));
            edit(root);
            return ContentLoader.Load(source.Set(DifficultyConfig.FileName, root.ToString()));
        }

        /// <summary>改动 difficulty.json 后直接解析成参数对象,不经过启动校验(用来构造极端的编组参数)。</summary>
        public static DifficultyConfig EditedConfig(Action<JObject> edit)
        {
            JObject root = JObject.Parse(TestData.RealSource().ReadText(DifficultyConfig.FileName));
            edit(root);
            return root.ToObject<DifficultyConfig>(ContentJson.CreateSerializer());
        }

        public static string Describe(ContentLoadResult result)
        {
            var lines = new List<string>();
            foreach (ContentIssue issue in result.Issues)
            {
                lines.Add(issue.ToString());
            }

            return string.Join("\n", lines.ToArray());
        }

        /// <summary>加载结果里是否有针对某条定义某个字段的"取值不合规"问题。</summary>
        public static bool HasInvalid(ContentLoadResult result, string id, string field)
        {
            foreach (ContentIssue issue in result.Issues)
            {
                if (issue.Code == ContentIssueCode.InvalidValue && issue.Id == id && issue.Field == field)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
