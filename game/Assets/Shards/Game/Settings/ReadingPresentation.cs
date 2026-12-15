using System.Collections.Generic;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.Settings
{
    /// <summary>把阅读偏好应用到 UI：按基准字号等比缩放文字，高对比度覆盖文字与按钮边框。</summary>
    [DisallowMultipleComponent]
    public sealed class ReadingPresentation : MonoBehaviour
    {
        private sealed class Entry
        {
            public float BaseFontSize;
            public float LastAppliedScale;
            public bool LastAppliedContrast;
        }

        private readonly Dictionary<TextElement, Entry> _elements = new();
        private UiRoot _ui;
        private ReadingPreferences _reading;
        private bool _pending;
        private int _deferFrames;

        public static void Install(UiRoot ui, ReadingPreferences reading)
        {
            if (ui == null || reading == null) return;
            var presentation = ui.gameObject.GetComponent<ReadingPresentation>();
            if (presentation == null) presentation = ui.gameObject.AddComponent<ReadingPresentation>();
            presentation.Bind(ui, reading);
        }

        private void Bind(UiRoot ui, ReadingPreferences reading)
        {
            if (_reading != null) _reading.Changed -= OnReadingChanged;
            if (_ui != null) _ui.ModalsChanged -= OnModalsChanged;
            _ui = ui;
            _reading = reading;
            _reading.Changed += OnReadingChanged;
            _ui.ModalsChanged += OnModalsChanged;
            _deferFrames = 2;
        }

        private void OnModalsChanged()
        {
            _deferFrames = 2;
        }

        private void OnReadingChanged()
        {
            foreach (var entry in _elements.Values) entry.LastAppliedScale = -1f;
            Apply();
        }

        private void Apply()
        {
            if (_ui == null || _ui.Root == null || _reading == null) return;
            _pending = false;
            var current = new HashSet<TextElement>();
            _ui.Root.Query<TextElement>().ForEach(element =>
            {
                current.Add(element);
                if (!_elements.TryGetValue(element, out var entry))
                {
                    var baseSize = element.resolvedStyle.fontSize;
                    if (float.IsNaN(baseSize) || baseSize <= 0f)
                    {
                        _pending = true;
                        return;
                    }
                    entry = new Entry { BaseFontSize = baseSize, LastAppliedScale = -1f };
                    _elements[element] = entry;
                }

                if (!Mathf.Approximately(entry.LastAppliedScale, _reading.TextScale))
                {
                    element.style.fontSize = entry.BaseFontSize * _reading.TextScale;
                    entry.LastAppliedScale = _reading.TextScale;
                }

                if (entry.LastAppliedContrast != _reading.HighContrast)
                {
                    element.style.color = _reading.HighContrast ? Color.white : StyleKeyword.Null;
                    entry.LastAppliedContrast = _reading.HighContrast;
                }
            });

            _ui.Root.Query<Button>().ForEach(button =>
            {
                if (_reading.HighContrast)
                {
                    button.style.borderTopColor = Color.white;
                    button.style.borderRightColor = Color.white;
                    button.style.borderBottomColor = Color.white;
                    button.style.borderLeftColor = Color.white;
                }
                else
                {
                    button.style.borderTopColor = StyleKeyword.Null;
                    button.style.borderRightColor = StyleKeyword.Null;
                    button.style.borderBottomColor = StyleKeyword.Null;
                    button.style.borderLeftColor = StyleKeyword.Null;
                }
            });

            var stale = new List<TextElement>();
            foreach (var element in _elements.Keys)
            {
                if (!current.Contains(element) || element.panel == null) stale.Add(element);
            }
            foreach (var element in stale) _elements.Remove(element);
            SettingsFocusNavigation.RefreshVisuals(_ui, _reading.HighContrast);
        }

        private void Update()
        {
            if (_deferFrames > 0)
            {
                _deferFrames--;
                if (_deferFrames == 0) Apply();
                return;
            }
            if (_pending) Apply();
        }

        private void OnDestroy()
        {
            if (_reading != null) _reading.Changed -= OnReadingChanged;
            if (_ui != null) _ui.ModalsChanged -= OnModalsChanged;
        }
    }
}
