using System;
using System.IO;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;

namespace Shards.Core.Tests
{
    /// <summary>测试共用的数据定位与样例构造。</summary>
    public static class TestData
    {
        private static string _dataDirectory;

        /// <summary>
        /// 仓库里正式数据表所在的目录(game/Assets/StreamingAssets/Data)。
        /// dotnet test 从测试程序集所在目录往上找;Unity 的 EditMode 测试从工程根目录(game/)往上找。
        /// </summary>
        public static string DataDirectory
        {
            get
            {
                if (_dataDirectory == null)
                {
                    _dataDirectory = Locate();
                }

                return _dataDirectory;
            }
        }

        /// <summary>读取仓库里的正式数据表。</summary>
        public static DirectoryContentSource RealSource()
        {
            return new DirectoryContentSource(DataDirectory);
        }

        /// <summary>一份物品表都为空、其余沿用正式数据的内存数据源,测试在此基础上覆盖个别文件。</summary>
        public static InMemoryContentSource EmptySource()
        {
            var source = new InMemoryContentSource();
            var database = new ContentDatabase();
            for (int i = 0; i < database.Tables.Count; i++)
            {
                source.Set(database.Tables[i].FileName, "[]");
            }

            // 参数文件、状态效果表和文本表沿用仓库里的正式版本。
            source.Set(CombatConfig.FileName, RealSource().ReadText(CombatConfig.FileName));
            source.Set(DifficultyConfig.FileName, RealSource().ReadText(DifficultyConfig.FileName));
            source.Set(BuildConfig.FileName, RealSource().ReadText(BuildConfig.FileName));
            source.Set(RunConfig.FileName, RunConfigWithoutStartingWeapons());
            source.Set("statuses.json", RealSource().ReadText("statuses.json"));

            // 碎片世界和房间模板不是物品表:局编排参数引用它们,所以也沿用正式版本。
            source.Set("worlds.json", RealSource().ReadText("worlds.json"));
            source.Set("room_templates.json", RealSource().ReadText("room_templates.json"));
            source.Set("localization/zh-Hans.json", BaseLocalization(string.Empty));
            return source;
        }

        /// <summary>正式的局编排参数,去掉开局武器(物品表为空时它们引用的武器不存在)。</summary>
        private static string RunConfigWithoutStartingWeapons()
        {
            Newtonsoft.Json.Linq.JObject root = Newtonsoft.Json.Linq.JObject.Parse(RealSource().ReadText(RunConfig.FileName));
            root["startingWeapons"] = new Newtonsoft.Json.Linq.JArray();
            return root.ToString();
        }

        /// <summary>
        /// 仓库里的简体中文文本表,末尾追加 extraEntries(以逗号开头的"键: 文本"片段)。
        /// </summary>
        public static string BaseLocalization(string extraEntries)
        {
            string text = RealSource().ReadText("localization/zh-Hans.json").TrimEnd();
            if (!text.EndsWith("}", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("zh-Hans.json 应当以 } 结尾。");
            }

            string combined = text.Substring(0, text.Length - 1) + extraEntries + " }";
            Newtonsoft.Json.Linq.JObject json = Newtonsoft.Json.Linq.JObject.Parse(combined);
            foreach (string appendixPath in new[] { "localization/meta.zh-Hans.json", "localization/wp07.zh-Hans.json", "localization/wp11.zh-Hans.json", "localization/wp09a.zh-Hans.json", "localization/wp09b.zh-Hans.json", "localization/wp09c.zh-Hans.json", "localization/wp09d.zh-Hans.json", "localization/wp12a.zh-Hans.json", "localization/wp13.zh-Hans.json", "localization/wp12b.zh-Hans.json", "localization/wp21.zh-Hans.json" })
            {
                if (!RealSource().Exists(appendixPath))
                {
                    continue;
                }

                Newtonsoft.Json.Linq.JObject appendix = Newtonsoft.Json.Linq.JObject.Parse(RealSource().ReadText(appendixPath));
                foreach (Newtonsoft.Json.Linq.JProperty pair in appendix.Properties())
                {
                    if (json[pair.Name] == null)
                    {
                        json[pair.Name] = pair.Value.DeepClone();
                    }
                }
            }

            return json.ToString();
        }

        private static ContentLoadResult _real;

        /// <summary>仓库里正式数据的加载结果(已通过校验),各测试共用,不要修改其中的对象。</summary>
        public static ContentLoadResult RealContent()
        {
            if (_real == null)
            {
                _real = ContentLoader.Load(RealSource()).ThrowIfInvalid();
            }

            return _real;
        }

        /// <summary>正式的战斗调优参数。</summary>
        public static CombatConfig Combat()
        {
            return RealContent().Database.Combat;
        }

        /// <summary>用正式的战斗参数和固定种子建一个战斗环境。</summary>
        public static CombatContext NewCombat(ulong seed)
        {
            return new CombatContext(RealContent().Database, CoreBehaviors.CreateRegistry(), new Rng(seed), null);
        }

        private static string Locate()
        {
            string[] starts =
            {
                Directory.GetCurrentDirectory(),
                AppDomain.CurrentDomain.BaseDirectory,
            };

            foreach (string start in starts)
            {
                if (string.IsNullOrEmpty(start))
                {
                    continue;
                }

                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    string fromRepoRoot = Path.Combine(dir.FullName, "game", "Assets", "StreamingAssets", "Data");
                    if (Directory.Exists(fromRepoRoot))
                    {
                        return fromRepoRoot;
                    }

                    string fromProjectRoot = Path.Combine(dir.FullName, "Assets", "StreamingAssets", "Data");
                    if (Directory.Exists(fromProjectRoot))
                    {
                        return fromProjectRoot;
                    }

                    dir = dir.Parent;
                }
            }

            throw new DirectoryNotFoundException("找不到数据目录 game/Assets/StreamingAssets/Data(从当前目录和测试程序集目录往上都没有找到)。");
        }
    }
}
