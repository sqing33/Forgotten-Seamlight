using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Shards.Game.UI;

namespace Shards.Editor.Validation
{
    /// <summary>扫描出的一处问题。</summary>
    public readonly struct UiScanIssue
    {
        public UiScanIssue(string file, int line, string message)
        {
            File = file;
            Line = line;
            Message = message;
        }

        public string File { get; }

        public int Line { get; }

        public string Message { get; }

        public override string ToString() => $"{File}({Line}): {Message}";
    }

    /// <summary>
    /// 界面文本文件(UXML、USS)的静态检查(design.md D17):
    /// UXML 里不许出现面向玩家的字面文本,只能写 <c>loc:键名</c>;字号不许小于 18 像素。
    /// </summary>
    public static class UiTextScanner
    {
        /// <summary>
        /// 会显示给玩家的属性。它们要么留空,要么写成 <c>loc:键名</c>。
        /// <c>choices</c> 是下拉框等控件的选项列表,选项文字必须由代码按键填入,所以只能留空。
        /// </summary>
        public static readonly IReadOnlyCollection<string> TextAttributes = new[]
        {
            "text", "label", "tooltip", "title", "placeholder-text", "header-title",
        };

        public static readonly IReadOnlyCollection<string> MustBeEmptyAttributes = new[] { "choices" };

        private static readonly Regex InlineFontSize = new Regex(@"font-size\s*:\s*([0-9.]+)px", RegexOptions.Compiled);
        private static readonly Regex UssFontSize = new Regex(@"(?<![\w-])font-size\s*:\s*([^;]+);", RegexOptions.Compiled);
        private static readonly Regex UssVariable = new Regex(@"(--[\w-]+)\s*:\s*([^;]+);", RegexOptions.Compiled);
        private static readonly Regex UssComment = new Regex(@"/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);

        /// <summary>检查一份 UXML 的内容:字面文本、过小的内联字号。<paramref name="keys"/> 收集用到的本地化键。</summary>
        public static List<UiScanIssue> ScanUxml(string file, string content, ICollection<string> keys = null)
        {
            var issues = new List<UiScanIssue>();
            XDocument document;
            try
            {
                document = XDocument.Parse(content, LoadOptions.SetLineInfo);
            }
            catch (XmlException exception)
            {
                issues.Add(new UiScanIssue(file, exception.LineNumber, "不是合法的 XML:" + exception.Message));
                return issues;
            }

            foreach (var node in document.DescendantNodes())
            {
                var line = ((IXmlLineInfo)node).LineNumber;
                if (node is XText text)
                {
                    if (!string.IsNullOrWhiteSpace(text.Value))
                    {
                        issues.Add(new UiScanIssue(file, line, $"元素内容里有字面文本 \"{text.Value.Trim()}\";界面文字必须来自本地化键。"));
                    }

                    continue;
                }

                if (!(node is XElement element))
                {
                    continue;
                }

                foreach (var attribute in element.Attributes())
                {
                    var name = attribute.Name.LocalName;
                    var value = attribute.Value;
                    if (TextAttributes.Contains(name))
                    {
                        if (string.IsNullOrEmpty(value))
                        {
                            continue;
                        }

                        if (UiText.TryParseKey(value, out var key))
                        {
                            keys?.Add(key);
                        }
                        else
                        {
                            issues.Add(new UiScanIssue(file, line,
                                $"<{element.Name.LocalName}> 的 {name}=\"{value}\" 是字面文本;要写成 {UiText.KeyPrefix}键名,或者留空由代码设置。"));
                        }
                    }
                    else if (MustBeEmptyAttributes.Contains(name) && !string.IsNullOrEmpty(value))
                    {
                        issues.Add(new UiScanIssue(file, line,
                            $"<{element.Name.LocalName}> 的 {name}=\"{value}\" 是字面文本;选项文字要由代码按本地化键填入。"));
                    }
                    else if (name == "style")
                    {
                        foreach (Match match in InlineFontSize.Matches(value))
                        {
                            var size = float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                            if (size < UiTheme.MinimumFontSize)
                            {
                                issues.Add(new UiScanIssue(file, line, $"内联字号 {size} 像素小于下限 {UiTheme.MinimumFontSize} 像素。"));
                            }
                        }
                    }
                }
            }

            return issues;
        }

        /// <summary>
        /// 检查一组 USS:任何 <c>font-size</c>(直接写的像素值,或者通过变量引用的)都不小于 18 像素。
        /// 变量在这一组文件里统一解析。
        /// </summary>
        public static List<UiScanIssue> ScanUssFontSizes(IReadOnlyDictionary<string, string> filesByPath)
        {
            var issues = new List<UiScanIssue>();
            var variables = new Dictionary<string, string>(StringComparer.Ordinal);
            var stripped = new Dictionary<string, string>();
            foreach (var pair in filesByPath)
            {
                // 注释换成等长的空白,行号不变。
                var content = UssComment.Replace(pair.Value, match => Regex.Replace(match.Value, @"[^\n]", " "));
                stripped[pair.Key] = content;
                foreach (Match match in UssVariable.Matches(content))
                {
                    variables[match.Groups[1].Value] = match.Groups[2].Value.Trim();
                }
            }

            foreach (var pair in stripped)
            {
                foreach (Match match in UssFontSize.Matches(pair.Value))
                {
                    var line = pair.Value.Take(match.Index).Count(c => c == '\n') + 1;
                    var value = match.Groups[1].Value.Trim();
                    if (!TryResolvePixels(value, variables, out var pixels))
                    {
                        issues.Add(new UiScanIssue(pair.Key, line, $"字号 \"{value}\" 不是像素值,也不是能解析成像素值的变量。"));
                    }
                    else if (pixels < UiTheme.MinimumFontSize)
                    {
                        issues.Add(new UiScanIssue(pair.Key, line, $"字号 {value}({pixels} 像素)小于下限 {UiTheme.MinimumFontSize} 像素。"));
                    }
                }
            }

            return issues;
        }

        /// <summary>读出 <paramref name="assetsRoot"/> 下全部指定扩展名的文件(路径 → 内容)。</summary>
        public static Dictionary<string, string> ReadFiles(string assetsRoot, string pattern)
        {
            return Directory.GetFiles(assetsRoot, pattern, SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToDictionary(path => path.Replace('\\', '/'), File.ReadAllText);
        }

        private static bool TryResolvePixels(string value, IReadOnlyDictionary<string, string> variables, out float pixels)
        {
            for (var depth = 0; depth < 8; depth++)
            {
                var variable = Regex.Match(value, @"^var\(\s*(--[\w-]+)\s*\)$");
                if (!variable.Success)
                {
                    break;
                }

                if (!variables.TryGetValue(variable.Groups[1].Value, out value))
                {
                    pixels = 0f;
                    return false;
                }
            }

            var literal = Regex.Match(value, @"^([0-9.]+)px$");
            if (literal.Success)
            {
                pixels = float.Parse(literal.Groups[1].Value, CultureInfo.InvariantCulture);
                return true;
            }

            pixels = 0f;
            return false;
        }
    }
}
