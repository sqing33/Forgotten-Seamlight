using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shards.Core.Combat;
using Shards.Core.Difficulty;
using Shards.Core.Localization;
using Shards.Core.Run;

namespace Shards.Core.Data
{
    /// <summary>
    /// 读取全部内容表并做启动校验(D4)。游戏启动时调用一次;同一段逻辑也是一个单元测试。
    /// </summary>
    public static class ContentLoader
    {
        /// <summary>从数据源加载并校验,使用规则核心内置的全部行为。</summary>
        public static ContentLoadResult Load(IContentSource source)
        {
            return Load(source, CoreBehaviors.CreateRegistry());
        }

        /// <summary>从磁盘目录加载并校验(游戏里是 StreamingAssets/Data)。</summary>
        public static ContentLoadResult LoadFromDirectory(string dataDirectory)
        {
            return Load(new DirectoryContentSource(dataDirectory));
        }

        /// <summary>从数据源加载并校验。</summary>
        /// <param name="source">数据文件来源。</param>
        /// <param name="behaviors">用来核对 behavior 标识的注册表。</param>
        public static ContentLoadResult Load(IContentSource source, BehaviorRegistry behaviors)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (behaviors == null)
            {
                throw new ArgumentNullException(nameof(behaviors));
            }

            var issues = new List<ContentIssue>();
            var database = new ContentDatabase();
            JsonSerializer serializer = ContentJson.CreateSerializer();

            for (int i = 0; i < database.Tables.Count; i++)
            {
                IContentTable table = database.Tables[i];
                JToken root = ReadFile(source, table.FileName, issues);
                if (root != null)
                {
                    table.Load(root, serializer, issues);
                }
            }

            database.Combat = ReadConfig<CombatConfig>(source, CombatConfig.FileName, serializer, issues);
            database.Difficulty = ReadConfig<DifficultyConfig>(source, DifficultyConfig.FileName, serializer, issues);

            // 武器与构筑(任务组 3)
            database.Build = ReadConfig<BuildConfig>(source, BuildConfig.FileName, serializer, issues);

            // 局编排(任务组 4)
            database.Run = ReadConfig<RunConfig>(source, RunConfig.FileName, serializer, issues);

            LocalizationTable localization = LoadFallbackLocalization(source, issues);
            MergeAppendix(source, localization, issues);
            ContentValidator.Validate(database, localization, behaviors, issues);
            return new ContentLoadResult(database, localization, issues);
        }

        /// <summary>读取并解析一个文件。文件缺失或不是合法 JSON 时记一条问题并返回 null。</summary>
        internal static JToken ReadFile(IContentSource source, string fileName, List<ContentIssue> issues)
        {
            if (!source.Exists(fileName))
            {
                issues.Add(new ContentIssue(ContentIssueCode.MissingFile, fileName, null, null, "找不到数据文件:" + source.Describe(fileName)));
                return null;
            }

            try
            {
                return ContentJson.Parse(source.ReadText(fileName));
            }
            catch (JsonException e)
            {
                issues.Add(new ContentIssue(ContentIssueCode.ParseError, fileName, null, null, "不是合法的 JSON:" + e.Message));
                return null;
            }
        }

        /// <summary>读取一个单例参数文件。文件缺失、不是合法 JSON 或字段不对时记一条问题并返回 null。</summary>
        private static T ReadConfig<T>(IContentSource source, string fileName, JsonSerializer serializer, List<ContentIssue> issues) where T : class
        {
            JToken root = ReadFile(source, fileName, issues);
            if (root == null)
            {
                return null;
            }

            if (!(root is JObject))
            {
                issues.Add(new ContentIssue(ContentIssueCode.ParseError, fileName, null, null, "文件内容必须是一个对象"));
                return null;
            }

            try
            {
                return root.ToObject<T>(serializer);
            }
            catch (JsonException e)
            {
                issues.Add(new ContentIssue(ContentIssueCode.ParseError, fileName, null, null, "解析失败:" + e.Message));
                return null;
            }
        }

        /// <summary>
        /// 可选附录文本表:主表 zh-Hans.json 不改，新工作包把新键写进 localization/ 下自己的附录
        /// (WP-03 起 meta.zh-Hans.json，WP-04 起 story.zh-Hans.json，WP-07 起 wp07.zh-Hans.json，WP-05 起 wp05.zh-Hans.json，WP-11 起 wp11.zh-Hans.json，WP-09a 起 wp09a.zh-Hans.json，WP-09b 起 wp09b.zh-Hans.json，WP-09c 起 wp09c.zh-Hans.json，WP-09d 起 wp09d.zh-Hans.json，WP-12a 起 wp12a.zh-Hans.json，WP-13 起 wp13.zh-Hans.json，WP-12b 起 wp12b.zh-Hans.json，WP-21 起 wp21.zh-Hans.json)，
        /// 加载时并入主表(主表同名键优先)。
        /// </summary>
        private static readonly string[] AppendixPaths =
        {
            "localization/meta.zh-Hans.json",
            "localization/story.zh-Hans.json",
            "localization/wp07.zh-Hans.json",
            "localization/wp05.zh-Hans.json",
            "localization/wp11.zh-Hans.json",
            "localization/wp09a.zh-Hans.json",
            "localization/wp09b.zh-Hans.json",
            "localization/wp09c.zh-Hans.json",
            "localization/wp09d.zh-Hans.json",
            "localization/wp12a.zh-Hans.json",
            "localization/wp13.zh-Hans.json",
            "localization/wp12b.zh-Hans.json",
            "localization/wp21.zh-Hans.json",
        };

        private static void MergeAppendix(IContentSource source, LocalizationTable table, List<ContentIssue> issues)
        {
            if (table == null)
            {
                return;
            }

            for (int i = 0; i < AppendixPaths.Length; i++)
            {
                string path = AppendixPaths[i];
                if (!source.Exists(path))
                {
                    continue;
                }

                try
                {
                    LocalizationTable appendix = LocalizationTable.Parse(LocalizationTable.SimplifiedChinese, source.ReadText(path));
                    foreach (string key in appendix.Keys)
                    {
                        appendix.TryGet(key, out string text);
                        table.Add(key, text);
                    }
                }
                catch (ContentFormatException e)
                {
                    issues.Add(new ContentIssue(ContentIssueCode.ParseError, path, null, null, e.Message));
                }
            }
        }

        private static LocalizationTable LoadFallbackLocalization(IContentSource source, List<ContentIssue> issues)
        {
            string path = LocalizationTable.FilePath(LocalizationTable.SimplifiedChinese);
            if (!source.Exists(path))
            {
                issues.Add(new ContentIssue(ContentIssueCode.MissingFile, path, null, null, "找不到简体中文文本表:" + source.Describe(path)));
                return LocalizationTable.Empty(LocalizationTable.SimplifiedChinese);
            }

            try
            {
                return LocalizationTable.Parse(LocalizationTable.SimplifiedChinese, source.ReadText(path));
            }
            catch (ContentFormatException e)
            {
                issues.Add(new ContentIssue(ContentIssueCode.ParseError, path, null, null, e.Message));
                return LocalizationTable.Empty(LocalizationTable.SimplifiedChinese);
            }
        }
    }
}
