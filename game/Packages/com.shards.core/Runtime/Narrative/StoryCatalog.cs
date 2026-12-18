using System;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Localization;

namespace Shards.Core.Narrative
{
    /// <summary>叙事自己的键；不写进商店、随机事件或共享 zh-Hans.json。</summary>
    public static class StoryKeys
    {
        /// <summary>五层完整旅程的终局层号；第 6 层及以后不产生任何叙事或结果。</summary>
        public const int FinalLayer = 5;

        /// <summary>五层各层必经线索（与随机世界无关）：裂痕、牵连、路径、代价、裂源。</summary>
        public static readonly string[] Clues =
        {
            "story.clue.crack", "story.clue.link", "story.clue.path", "story.clue.cost", "story.clue.rift",
        };

        /// <summary>尾声·多走的一段路，按播放顺序排列；可跳过、可重看，不重复入账。</summary>
        public static readonly string[] Ending =
        {
            "story.ending.untie", "story.ending.stitch", "story.ending.knock", "story.ending.road",
        };

        public static readonly string[] All =
        {
            "story.open.first", "story.open.field", "story.open.ink", "story.open.turnback", "story.open.trail", "story.open.loop",
            "story.field.rice", "story.field.knock", "story.field.before", "story.clue.crack", "story.prototype.return",
            "story.crossing.yard", "story.ink.ferry", "story.ink.door", "story.ink.witness", "story.ink.well", "story.ink.before",
            "story.clue.link", "story.sample.return", "story.camp.prototype", "story.camp.sample", "story.camp.field", "story.camp.ink",
            "story.camp.turnback",
            "story.open.journey", "story.open.revisit", "story.open.rift", "story.field.continue", "story.ink.continue",
            "story.paper.start", "story.paper.rest", "story.paper.before", "story.clue.path",
            "story.glass.start", "story.glass.rest", "story.glass.before", "story.clue.cost", "story.glass.end",
            "story.pixel.start", "story.pixel.rest", "story.pixel.before", "story.clue.rift",
            "story.ending.untie", "story.ending.stitch", "story.ending.knock", "story.ending.road",
            "story.camp.journey", "story.camp.rift",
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
