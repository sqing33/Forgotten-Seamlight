using System;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.Camp
{
    /// <summary>
    /// 营地界面的文字来源。先查主文本表(zh-Hans.json);主表还没有并入 camp.* 键时,
    /// 用营地自带的补充表 localization/camp.zh-Hans.json,这样营地模块在整合前也能完整显示。
    /// 整合把键并入主表后,同一键以主表为准,补充表不再生效。
    /// </summary>
    public sealed class CampText
    {
        /// <summary>补充表相对数据根目录的路径。</summary>
        public const string FallbackFile = "localization/camp.zh-Hans.json";

        private readonly UiText _ui;
        private readonly Localizer _localizer;
        private readonly LocalizationTable _fallback;

        public CampText(GameBootstrap boot)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            _ui = boot.Ui.Text;
            _localizer = boot.Localizer;
            _fallback = LoadFallback(boot);
        }

        private static LocalizationTable LoadFallback(GameBootstrap boot)
        {
            try
            {
                var directory = boot.DataDirectoryOverride ?? boot.Options.DataDirectory ?? GameContent.DefaultDataDirectory;
                var source = new DirectoryContentSource(directory);
                if (!source.Exists(FallbackFile)) return LocalizationTable.Empty(LocalizationTable.SimplifiedChinese);
                return LocalizationTable.Parse(LocalizationTable.SimplifiedChinese, source.ReadText(FallbackFile));
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Shards][Camp] 营地补充文本表未加载: {error.Message}");
                return LocalizationTable.Empty(LocalizationTable.SimplifiedChinese);
            }
        }

        /// <summary>这个键在主表或补充表里有没有文字。</summary>
        public bool Has(string key) => !string.IsNullOrEmpty(key) && (_localizer.HasKey(key) || _fallback.Contains(key));

        /// <summary>取一段文字(带数值与关键词标记的富文本)。</summary>
        public string Format(string key, IReadOnlyDictionary<string, object> args = null)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("本地化键不能为空。", nameof(key));
            if (_localizer.HasKey(key)) return _ui.Format(key, args);
            if (_fallback.TryGet(key, out var template))
                return _localizer.FormatTemplate(template, args).ToRichText(_ui.Style);
            // 两张表都没有:交给主表按缺键处理(记日志并显示带标记的键名)。
            return _ui.Format(key, args);
        }

        /// <summary>把一段文字放到元素上;主表有键时走主表的绑定,之后换语言会自动刷新。</summary>
        public void Set(TextElement element, string key, IReadOnlyDictionary<string, object> args = null)
        {
            if (element == null) throw new ArgumentNullException(nameof(element));
            if (_localizer.HasKey(key))
            {
                _ui.Set(element, key, args);
                return;
            }

            _ui.Unbind(element);
            element.enableRichText = true;
            element.text = Format(key, args);
        }

        /// <summary>主表里已有的键(物品名、按键说明等)直接取主表。</summary>
        public string Main(string key) => _localizer.Get(key);
    }
}
