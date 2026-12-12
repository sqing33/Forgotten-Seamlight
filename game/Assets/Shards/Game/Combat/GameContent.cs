using System.IO;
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

        /// <summary>读取并校验 <paramref name="dataDirectory"/> 下的全部表;有任何问题就抛出异常。</summary>
        public static ContentLoadResult Load(string dataDirectory)
        {
            return ContentLoader.LoadFromDirectory(dataDirectory).ThrowIfInvalid();
        }
    }
}
