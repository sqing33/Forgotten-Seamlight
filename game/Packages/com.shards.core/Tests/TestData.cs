using System;
using System.IO;
using Shards.Core.Data;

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

        /// <summary>一份全部表都为空、文本表只有稀有度名称的内存数据源,测试在此基础上覆盖个别文件。</summary>
        public static InMemoryContentSource EmptySource()
        {
            var source = new InMemoryContentSource();
            var database = new ContentDatabase();
            for (int i = 0; i < database.Tables.Count; i++)
            {
                source.Set(database.Tables[i].FileName, "[]");
            }

            source.Set("localization/zh-Hans.json", BaseLocalization("") );
            return source;
        }

        /// <summary>带稀有度名称的简体中文文本表,extraEntries 是追加的"键: 文本"片段(以逗号开头)。</summary>
        public static string BaseLocalization(string extraEntries)
        {
            return "{ \"rarity.common\": \"普通\", \"rarity.rare\": \"稀有\", \"rarity.epic\": \"史诗\", \"rarity.legendary\": \"传说\"" + extraEntries + " }";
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
