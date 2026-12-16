using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;

namespace Shards.Core.Localization
{
    /// <summary>
    /// 一种语言的文本表:键到文本的平铺映射。每种语言一个 JSON 文件,放在数据根目录的 localization/ 下。
    /// </summary>
    public sealed class LocalizationTable
    {
        /// <summary>简体中文的语言代码,也是其他语言缺少文本时的回退语言。</summary>
        public const string SimplifiedChinese = "zh-Hans";

        /// <summary>文本表所在的子目录(相对数据根目录)。</summary>
        public const string DirectoryName = "localization";

        private readonly Dictionary<string, string> _entries;

        public LocalizationTable(string language, IDictionary<string, string> entries)
        {
            if (string.IsNullOrEmpty(language))
            {
                throw new ArgumentException("语言代码不能为空。", nameof(language));
            }

            Language = language;
            _entries = entries == null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(entries, StringComparer.Ordinal);
        }

        /// <summary>语言代码,例如 zh-Hans。</summary>
        public string Language { get; }

        public int Count
        {
            get { return _entries.Count; }
        }

        public IEnumerable<string> Keys
        {
            get { return _entries.Keys; }
        }

        public bool Contains(string key)
        {
            return key != null && _entries.ContainsKey(key);
        }

        public bool TryGet(string key, out string text)
        {
            if (key == null)
            {
                text = null;
                return false;
            }

            return _entries.TryGetValue(key, out text);
        }

        /// <summary>补一条文本;键已存在时保留旧值并返回 false。</summary>
        public bool Add(string key, string text)
        {
            if (string.IsNullOrEmpty(key) || text == null)
            {
                throw new ArgumentException("文本键和文本都不能为空。");
            }

            if (_entries.ContainsKey(key))
            {
                return false;
            }

            _entries.Add(key, text);
            return true;
        }

        /// <summary>某种语言的文本表相对数据根目录的路径。</summary>
        public static string FilePath(string language)
        {
            return DirectoryName + "/" + language + ".json";
        }

        /// <summary>一张没有任何文本的表。</summary>
        public static LocalizationTable Empty(string language)
        {
            return new LocalizationTable(language, null);
        }

        /// <summary>从 JSON 文本解析。内容必须是"键: 文本"的平铺对象,值必须是字符串。</summary>
        public static LocalizationTable Parse(string language, string json)
        {
            JToken root;
            try
            {
                root = ContentJson.Parse(json);
            }
            catch (JsonException e)
            {
                throw new ContentFormatException("文本表(" + language + ")不是合法的 JSON:" + e.Message, e);
            }

            var obj = root as JObject;
            if (obj == null)
            {
                throw new ContentFormatException("文本表(" + language + ")的内容必须是一个\"键: 文本\"的对象");
            }

            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, JToken> pair in obj)
            {
                if (pair.Value == null || pair.Value.Type != JTokenType.String)
                {
                    throw new ContentFormatException("文本表(" + language + ")里键 " + pair.Key + " 的值必须是字符串");
                }

                entries[pair.Key] = (string)pair.Value;
            }

            return new LocalizationTable(language, entries);
        }

        /// <summary>从数据源读取某种语言的文本表。文件不存在时抛出 <see cref="ContentFormatException"/>。</summary>
        public static LocalizationTable Load(IContentSource source, string language)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            string path = FilePath(language);
            if (!source.Exists(path))
            {
                throw new ContentFormatException("找不到文本表文件:" + source.Describe(path));
            }

            return Parse(language, source.ReadText(path));
        }
    }
}
