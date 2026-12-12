using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Shards.Core.Data;

namespace Shards.Core.Localization
{
    /// <summary>文本片段的种类。物品说明里的数值和关键词要用区别于正文的样式显示。</summary>
    public enum TextSegmentKind
    {
        /// <summary>正文。</summary>
        Plain,

        /// <summary>数值,文本表里写作 &lt;num&gt;…&lt;/num&gt;。</summary>
        Number,

        /// <summary>关键词(状态效果名等),文本表里写作 &lt;kw&gt;…&lt;/kw&gt;。</summary>
        Keyword,
    }

    /// <summary>一段带种类的文本。</summary>
    public readonly struct TextSegment
    {
        public TextSegment(TextSegmentKind kind, string text)
        {
            Kind = kind;
            Text = text;
        }

        public TextSegmentKind Kind { get; }

        public string Text { get; }
    }

    /// <summary>
    /// 把数值与关键词片段包成界面层的富文本标签时使用的前后缀。
    /// 具体写什么由界面层决定(例如 UI Toolkit 的 &lt;color&gt; 与 &lt;b&gt;),规则核心不关心。
    /// </summary>
    public sealed class RichTextStyle
    {
        public RichTextStyle(string numberOpen, string numberClose, string keywordOpen, string keywordClose)
        {
            NumberOpen = numberOpen ?? string.Empty;
            NumberClose = numberClose ?? string.Empty;
            KeywordOpen = keywordOpen ?? string.Empty;
            KeywordClose = keywordClose ?? string.Empty;
        }

        public string NumberOpen { get; }

        public string NumberClose { get; }

        public string KeywordOpen { get; }

        public string KeywordClose { get; }
    }

    /// <summary>查表并代入参数之后的一条文本,保留了数值与关键词的分段信息。</summary>
    public sealed class LocalizedText
    {
        private readonly List<TextSegment> _segments;

        public LocalizedText(string key, List<TextSegment> segments, bool missing)
        {
            Key = key;
            _segments = segments ?? new List<TextSegment>();
            IsMissing = missing;
        }

        /// <summary>查表用的键;直接格式化模板时为 null。</summary>
        public string Key { get; }

        /// <summary>当前语言和简体中文里都没有这个键。</summary>
        public bool IsMissing { get; }

        public IReadOnlyList<TextSegment> Segments
        {
            get { return _segments; }
        }

        /// <summary>不带任何标记的纯文本。</summary>
        public override string ToString()
        {
            if (_segments.Count == 1)
            {
                return _segments[0].Text;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < _segments.Count; i++)
            {
                sb.Append(_segments[i].Text);
            }

            return sb.ToString();
        }

        /// <summary>按给定样式把数值与关键词包起来,得到界面层可以直接显示的富文本。</summary>
        public string ToRichText(RichTextStyle style)
        {
            if (style == null)
            {
                throw new ArgumentNullException(nameof(style));
            }

            var sb = new StringBuilder();
            for (int i = 0; i < _segments.Count; i++)
            {
                TextSegment segment = _segments[i];
                switch (segment.Kind)
                {
                    case TextSegmentKind.Number:
                        sb.Append(style.NumberOpen).Append(segment.Text).Append(style.NumberClose);
                        break;
                    case TextSegmentKind.Keyword:
                        sb.Append(style.KeywordOpen).Append(segment.Text).Append(style.KeywordClose);
                        break;
                    default:
                        sb.Append(segment.Text);
                        break;
                }
            }

            return sb.ToString();
        }
    }

    /// <summary>文本参数。用法:new LocArgs { { "damage", 12 }, { "status", "燃烧" } }。</summary>
    public sealed class LocArgs : Dictionary<string, object>
    {
        public LocArgs() : base(StringComparer.Ordinal)
        {
        }

        public LocArgs With(string name, object value)
        {
            this[name] = value;
            return this;
        }
    }

    /// <summary>
    /// 本地化查表(D20)。先查当前语言,查不到回退到简体中文;简体中文也没有时返回带标记的键名并记一次日志。
    /// 文本里可以带参数占位符 {name} 或 {name:格式},以及数值 / 关键词标记 &lt;num&gt;…&lt;/num&gt;、&lt;kw&gt;…&lt;/kw&gt;。
    /// 字面的花括号写成 {{ 和 }}。
    /// </summary>
    public sealed class Localizer
    {
        private readonly LocalizationTable _fallback;
        private readonly HashSet<string> _reported = new HashSet<string>(StringComparer.Ordinal);
        private LocalizationTable _current;

        /// <param name="simplifiedChinese">简体中文文本表,也是回退表。</param>
        public Localizer(LocalizationTable simplifiedChinese) : this(simplifiedChinese, null)
        {
        }

        /// <param name="simplifiedChinese">简体中文文本表,也是回退表。</param>
        /// <param name="current">当前语言的文本表;为 null 时当前语言就是简体中文。</param>
        public Localizer(LocalizationTable simplifiedChinese, LocalizationTable current)
        {
            if (simplifiedChinese == null)
            {
                throw new ArgumentNullException(nameof(simplifiedChinese));
            }

            _fallback = simplifiedChinese;
            _current = current ?? simplifiedChinese;
        }

        /// <summary>当前语言代码。</summary>
        public string Language
        {
            get { return _current.Language; }
        }

        /// <summary>
        /// 两种语言里都没有某个键时是否显示带标记的键名。开发构建打开,正式构建可以关掉(此时显示为空)。
        /// </summary>
        public bool ShowMissingKeyMarker { get; set; } = true;

        /// <summary>问题日志的出口(缺键、缺参数)。同一条问题只报一次。由上层接到自己的日志系统。</summary>
        public Action<string> Log { get; set; }

        /// <summary>切换当前语言。传 null 表示切回简体中文。</summary>
        public void SetLanguage(LocalizationTable table)
        {
            _current = table ?? _fallback;
        }

        /// <summary>从数据源读取文本表并建立查表器。当前语言不是简体中文时两张表都会读。</summary>
        public static Localizer Load(IContentSource source, string language)
        {
            LocalizationTable fallback = LocalizationTable.Load(source, LocalizationTable.SimplifiedChinese);
            if (string.IsNullOrEmpty(language) || string.Equals(language, LocalizationTable.SimplifiedChinese, StringComparison.Ordinal))
            {
                return new Localizer(fallback);
            }

            return new Localizer(fallback, LocalizationTable.Load(source, language));
        }

        /// <summary>这个键在当前语言或简体中文里是否有文本。</summary>
        public bool HasKey(string key)
        {
            return _current.Contains(key) || _fallback.Contains(key);
        }

        /// <summary>查表,不带参数。返回纯文本。</summary>
        public string Get(string key)
        {
            return GetText(key, null).ToString();
        }

        /// <summary>查表并代入参数。返回纯文本。</summary>
        public string Get(string key, IReadOnlyDictionary<string, object> args)
        {
            return GetText(key, args).ToString();
        }

        /// <summary>查表并代入参数,保留数值与关键词的分段信息。</summary>
        public LocalizedText GetText(string key, IReadOnlyDictionary<string, object> args)
        {
            string template;
            if (_current.TryGet(key, out template) || _fallback.TryGet(key, out template))
            {
                return Format(key, template, args);
            }

            Report("本地化键不存在:" + key + "(当前语言 " + _current.Language + ",回退语言 " + _fallback.Language + ")");
            var segments = new List<TextSegment>();
            segments.Add(new TextSegment(TextSegmentKind.Plain, ShowMissingKeyMarker ? MissingKeyMarker(key) : string.Empty));
            return new LocalizedText(key, segments, true);
        }

        /// <summary>键不存在时显示的带标记的键名。</summary>
        public static string MissingKeyMarker(string key)
        {
            return "⟦" + key + "⟧";
        }

        /// <summary>列出一段模板文本里用到的参数名(去重,按出现先后)。</summary>
        public static List<string> GetPlaceholderNames(string template)
        {
            var names = new List<string>();
            if (string.IsNullOrEmpty(template))
            {
                return names;
            }

            int i = 0;
            while (i < template.Length)
            {
                char c = template[i];
                if (c == '{')
                {
                    if (i + 1 < template.Length && template[i + 1] == '{')
                    {
                        i += 2;
                        continue;
                    }

                    int close = template.IndexOf('}', i + 1);
                    if (close > i)
                    {
                        string name = template.Substring(i + 1, close - i - 1);
                        int colon = name.IndexOf(':');
                        if (colon >= 0)
                        {
                            name = name.Substring(0, colon);
                        }

                        name = name.Trim();
                        if (!names.Contains(name))
                        {
                            names.Add(name);
                        }

                        i = close + 1;
                        continue;
                    }
                }

                i++;
            }

            return names;
        }

        /// <summary>不查表,直接对一段模板文本代入参数并解析标记。</summary>
        public LocalizedText FormatTemplate(string template, IReadOnlyDictionary<string, object> args)
        {
            return Format(null, template ?? string.Empty, args);
        }

        private LocalizedText Format(string key, string template, IReadOnlyDictionary<string, object> args)
        {
            var segments = new List<TextSegment>();
            var buffer = new StringBuilder();
            TextSegmentKind kind = TextSegmentKind.Plain;
            int i = 0;
            while (i < template.Length)
            {
                char c = template[i];
                if (c == '<')
                {
                    TextSegmentKind next;
                    int length;
                    if (TryReadTag(template, i, kind, out next, out length))
                    {
                        Flush(segments, buffer, kind);
                        kind = next;
                        i += length;
                        continue;
                    }
                }
                else if (c == '{')
                {
                    if (i + 1 < template.Length && template[i + 1] == '{')
                    {
                        buffer.Append('{');
                        i += 2;
                        continue;
                    }

                    int close = template.IndexOf('}', i + 1);
                    if (close > i)
                    {
                        string placeholder = template.Substring(i + 1, close - i - 1);
                        buffer.Append(Resolve(key, placeholder, args));
                        i = close + 1;
                        continue;
                    }
                }
                else if (c == '}' && i + 1 < template.Length && template[i + 1] == '}')
                {
                    buffer.Append('}');
                    i += 2;
                    continue;
                }

                buffer.Append(c);
                i++;
            }

            Flush(segments, buffer, kind);
            if (segments.Count == 0)
            {
                segments.Add(new TextSegment(TextSegmentKind.Plain, string.Empty));
            }

            return new LocalizedText(key, segments, false);
        }

        private static bool TryReadTag(string template, int index, TextSegmentKind current, out TextSegmentKind next, out int length)
        {
            if (current == TextSegmentKind.Plain)
            {
                if (StartsWithAt(template, index, "<num>"))
                {
                    next = TextSegmentKind.Number;
                    length = 5;
                    return true;
                }

                if (StartsWithAt(template, index, "<kw>"))
                {
                    next = TextSegmentKind.Keyword;
                    length = 4;
                    return true;
                }
            }
            else if (current == TextSegmentKind.Number && StartsWithAt(template, index, "</num>"))
            {
                next = TextSegmentKind.Plain;
                length = 6;
                return true;
            }
            else if (current == TextSegmentKind.Keyword && StartsWithAt(template, index, "</kw>"))
            {
                next = TextSegmentKind.Plain;
                length = 5;
                return true;
            }

            next = current;
            length = 0;
            return false;
        }

        private static bool StartsWithAt(string text, int index, string token)
        {
            return string.CompareOrdinal(text, index, token, 0, token.Length) == 0;
        }

        private static void Flush(List<TextSegment> segments, StringBuilder buffer, TextSegmentKind kind)
        {
            if (buffer.Length == 0)
            {
                return;
            }

            segments.Add(new TextSegment(kind, buffer.ToString()));
            buffer.Length = 0;
        }

        private string Resolve(string key, string placeholder, IReadOnlyDictionary<string, object> args)
        {
            string name = placeholder;
            string format = null;
            int colon = placeholder.IndexOf(':');
            if (colon >= 0)
            {
                name = placeholder.Substring(0, colon);
                format = placeholder.Substring(colon + 1);
            }

            name = name.Trim();
            object value;
            if (args == null || !args.TryGetValue(name, out value))
            {
                Report("文本 " + (key ?? "<模板>") + " 需要参数 " + name + ",但调用时没有提供");
                return "{" + placeholder + "}";
            }

            return FormatValue(value, format);
        }

        private static string FormatValue(object value, string format)
        {
            if (value == null)
            {
                return string.Empty;
            }

            if (string.IsNullOrEmpty(format) && (value is float || value is double))
            {
                // 浮点数默认最多保留两位小数,避免把 0.3 显示成 0.30000001。
                format = "0.##";
            }

            var formattable = value as IFormattable;
            if (formattable != null)
            {
                return formattable.ToString(format, CultureInfo.InvariantCulture);
            }

            return value.ToString();
        }

        private void Report(string message)
        {
            if (_reported.Add(message) && Log != null)
            {
                Log(message);
            }
        }
    }
}
