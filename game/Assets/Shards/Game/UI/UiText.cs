using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Shards.Core.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI
{
    /// <summary>
    /// 界面文字的本地化绑定(design.md D17、D20):界面上的每一段文字都从规则核心的 <see cref="Localizer"/> 取得。
    /// </summary>
    /// <remarks>
    /// 约定:
    /// <list type="bullet">
    /// <item>UXML 里不写面向玩家的字面文本。带文字的属性(<c>text</c>、<c>label</c>)要么留空,要么写成
    /// <c>loc:键名</c>,例如 <c>&lt;ui:Label text="loc:settings.title" /&gt;</c>。界面的 UXML 由
    /// <see cref="UiRoot.LoadTree"/> 载入时自动换成文本表里的文字;EditMode 测试扫描全部 UXML 保证没有别的写法。</item>
    /// <item>文字带参数、或者键要到运行时才知道时,在代码里调用 <see cref="Set"/>;只换参数用 <see cref="SetArgs"/>。</item>
    /// <item>文本表里的 <c>&lt;num&gt;</c>、<c>&lt;kw&gt;</c> 标记按主题的数值色与关键词色显示(<see cref="Style"/>)。</item>
    /// </list>
    /// 绑定过的元素被记住:换语言或主题配色变化后 <see cref="Refresh"/> 会重新取一遍文字。
    /// </remarks>
    public sealed class UiText
    {
        /// <summary>UXML 里表示"这是一个本地化键"的前缀。</summary>
        public const string KeyPrefix = "loc:";

        private readonly Localizer _localizer;
        private readonly ConditionalWeakTable<TextElement, Binding> _bindings = new ConditionalWeakTable<TextElement, Binding>();
        private readonly List<WeakReference<TextElement>> _bound = new List<WeakReference<TextElement>>();

        public UiText(Localizer localizer)
        {
            _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
            Style = UiTheme.CreateRichTextStyle(UiTheme.DefaultNumberColor, UiTheme.DefaultKeywordColor);
        }

        public Localizer Localizer => _localizer;

        /// <summary>数值与关键词片段的富文本样式;颜色来自主题的 USS 变量。</summary>
        public RichTextStyle Style { get; private set; }

        /// <summary>是不是 <c>loc:键名</c> 的写法;是的话给出键名。</summary>
        public static bool TryParseKey(string text, out string key)
        {
            if (text != null && text.StartsWith(KeyPrefix, StringComparison.Ordinal) && text.Length > KeyPrefix.Length)
            {
                key = text.Substring(KeyPrefix.Length).Trim();
                return key.Length > 0;
            }

            key = null;
            return false;
        }

        /// <summary>查表并代入参数,得到可以直接赋给界面元素的富文本。</summary>
        public string Format(string key, IReadOnlyDictionary<string, object> args = null)
        {
            return _localizer.GetText(key, args).ToRichText(Style);
        }

        /// <summary>
        /// 把 <paramref name="root"/> 之下所有写成 <c>loc:键名</c> 的文字换成文本表里的文字
        /// (控件内部的文字元素也算,所以 <c>label="loc:…"</c> 同样生效)。
        /// </summary>
        public void BindTree(VisualElement root)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            root.Query<TextElement>().ForEach(element =>
            {
                if (TryParseKey(element.text, out var key))
                {
                    Set(element, key);
                }
            });
        }

        /// <summary>让一个文字元素显示某个键的文字;<paramref name="args"/> 是文本里 <c>{名字}</c> 占位符的值。</summary>
        public void Set(TextElement element, string key, IReadOnlyDictionary<string, object> args = null)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("本地化键不能为空。", nameof(key));
            }

            if (!_bindings.TryGetValue(element, out var binding))
            {
                binding = new Binding();
                _bindings.Add(element, binding);
                _bound.Add(new WeakReference<TextElement>(element));
            }

            binding.Key = key;
            binding.Args = args;
            Apply(element, binding);
        }

        /// <summary>只换参数,键不变。元素必须已经绑定过键(UXML 里写了 <c>loc:</c>,或者调用过 <see cref="Set"/>)。</summary>
        public void SetArgs(TextElement element, IReadOnlyDictionary<string, object> args)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            if (!_bindings.TryGetValue(element, out var binding))
            {
                throw new InvalidOperationException($"元素 {element.name} 还没有绑定本地化键,不能只设置参数。");
            }

            binding.Args = args;
            Apply(element, binding);
        }

        /// <summary>这个元素绑定的键;没有绑定时为 null。</summary>
        public string GetKey(TextElement element)
        {
            return element != null && _bindings.TryGetValue(element, out var binding) ? binding.Key : null;
        }

        /// <summary>解除绑定:之后这个元素的文字由调用方自己管(例如直接显示一个数字)。</summary>
        public void Unbind(TextElement element)
        {
            if (element != null)
            {
                _bindings.Remove(element);
            }
        }

        /// <summary>重新取一遍所有已绑定元素的文字:换语言、主题配色变化之后调用。</summary>
        public void Refresh()
        {
            for (var i = _bound.Count - 1; i >= 0; i--)
            {
                if (_bound[i].TryGetTarget(out var element) && _bindings.TryGetValue(element, out var binding))
                {
                    Apply(element, binding);
                }
                else
                {
                    _bound.RemoveAt(i);
                }
            }
        }

        /// <summary>主题配色变化后由 <see cref="UiRoot"/> 调用;颜色真的变了才重新取文字。</summary>
        internal void SetHighlightColors(Color number, Color keyword)
        {
            var style = UiTheme.CreateRichTextStyle(number, keyword);
            if (style.NumberOpen == Style.NumberOpen && style.KeywordOpen == Style.KeywordOpen)
            {
                return;
            }

            Style = style;
            Refresh();
        }

        private void Apply(TextElement element, Binding binding)
        {
            element.enableRichText = true;
            element.text = Format(binding.Key, binding.Args);
        }

        private sealed class Binding
        {
            public string Key;
            public IReadOnlyDictionary<string, object> Args;
        }
    }
}
