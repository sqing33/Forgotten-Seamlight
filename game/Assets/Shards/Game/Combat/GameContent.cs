using System.IO;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Combat
{
    /// <summary>
    /// 内容数据表的装载(design.md D4):启动时从 <c>StreamingAssets/Data</c> 读出全部表并做启动校验。
    /// 校验不通过时抛出 <see cref="ContentValidationException"/>,消息里逐条列出问题。
    /// </summary>
    public static class GameContent
    {
        /// <summary>数据表在 StreamingAssets 下的目录名。</summary>
        public const string DataFolderName = "Data";

        /// <summary>数据表的缺省位置。编辑器里是 <c>Assets/StreamingAssets/Data</c>,构建后是产物数据目录下的同名目录。</summary>
        public static string DefaultDataDirectory => Path.Combine(Application.streamingAssetsPath, DataFolderName);

        // 单层使用原始表。样局先合并增量，再让同一套校验检查引用、行为和本地化。
        private sealed class CrossingSource : IContentSource
        {
            private readonly DirectoryContentSource _files;
            public CrossingSource(string directory) => _files = new DirectoryContentSource(directory);
            public bool Exists(string path) => _files.Exists(path);
            public string Describe(string path) => _files.Describe(path);
            public string ReadText(string path)
            {
                var text = _files.ReadText(path);
                if (path != "worlds.json" && path != "enemies.json") return text;
                var list = (JArray)ContentJson.Parse(text);
                var extra = (JArray)ContentJson.Parse(_files.ReadText("crossing/" + path));
                foreach (var item in extra) list.Add(item);
                return list.ToString(Newtonsoft.Json.Formatting.None);
            }
        }

        public static ContentLoadResult LoadCrossing(string directory) =>
            ContentLoader.Load(new CrossingSource(directory)).ThrowIfInvalid();

        /// <summary>读取并校验 <paramref name="dataDirectory"/> 下的全部表;有任何问题就抛出异常。</summary>
        public static ContentLoadResult Load(string dataDirectory)
        {
            return ContentLoader.LoadFromDirectory(dataDirectory).ThrowIfInvalid();
        }
    }
}
