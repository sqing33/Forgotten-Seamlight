using System;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Localization;

namespace Shards.Core.Narrative
{
    /// <summary>叙事自己的键；不写进商店、随机事件或共享 zh-Hans.json。</summary>
    public static class StoryKeys
    {
        public static readonly string[] All =
        {
            "story.open.first", "story.open.field", "story.open.ink", "story.open.turnback", "story.open.trail", "story.open.loop",
            "story.field.rice", "story.field.knock", "story.field.before", "story.clue.crack", "story.prototype.return",
            "story.crossing.yard", "story.ink.ferry", "story.ink.door", "story.ink.witness", "story.ink.well", "story.ink.before",
            "story.clue.link", "story.sample.return", "story.camp.prototype", "story.camp.sample", "story.camp.field", "story.camp.ink",
            "story.camp.turnback",
        };
    }

    /// <summary>从 Data/narrative/seamlight.<语言>.json 读取；缺翻译时回退独立中文表。</summary>
    public sealed class StoryCatalog
    {
        public const string DirectoryName = "narrative";
        public const string FileStem = "seamlight.";
        private readonly LocalizationTable _zh;
        private readonly LocalizationTable _current;

        private StoryCatalog(LocalizationTable zh, LocalizationTable current)
        {
            _zh = zh;
            _current = current ?? zh;
            for (int i = 0; i < StoryKeys.All.Length; i++)
            {
                if (!_zh.Contains(StoryKeys.All[i])) throw new ContentFormatException("叙事表缺少键:" + StoryKeys.All[i]);
            }
        }

        public static string FilePath(string language)
        {
            return DirectoryName + "/" + FileStem + language + ".json";
        }

        public static StoryCatalog Load(IContentSource source, string language)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (string.IsNullOrEmpty(language)) language = LocalizationTable.SimplifiedChinese;
            string zhPath = FilePath(LocalizationTable.SimplifiedChinese);
            LocalizationTable zh = LocalizationTable.Parse(LocalizationTable.SimplifiedChinese, source.ReadText(zhPath));
            LocalizationTable current = null;
            string path = FilePath(language);
            if (language != LocalizationTable.SimplifiedChinese && source.Exists(path))
                current = LocalizationTable.Parse(language, source.ReadText(path));
            return new StoryCatalog(zh, current);
        }

        public bool Has(string key)
        {
            return _zh.Contains(key);
        }

        public string Get(string key)
        {
            string text;
            if (_current.TryGet(key, out text) && !string.IsNullOrEmpty(text)) return text;
            if (_zh.TryGet(key, out text) && !string.IsNullOrEmpty(text)) return text;
            throw new KeyNotFoundException("叙事表缺少键:" + key);
        }
    }
}
