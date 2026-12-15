using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Shards.Game.Settings
{
    /// <summary>阅读偏好单独存放。调用方在启动时加载,修改后按需保存。</summary>
    public sealed class ReadingPreferences
    {
        public const string FileName = "reading.json";
        private const int FormatVersion = 1;
        private readonly SettingsStore _store;
        private float _textScale = 1f;
        private bool _highContrast;

        public ReadingPreferences(string userDataDirectory)
        {
            _store = new SettingsStore(Path.Combine(userDataDirectory, FileName));
        }

        public event Action Changed;

        public bool IsReadOnly => _store.IsReadOnly;

        public float TextScale
        {
            get => _textScale;
            set => Apply(value, _highContrast);
        }

        public bool HighContrast
        {
            get => _highContrast;
            set => Apply(_textScale, value);
        }

        public void ResetToDefaults() => Apply(1f, false);

        public bool Save() => _store.SaveJson(new JObject
        {
            ["version"] = FormatVersion,
            ["textScale"] = _textScale,
            ["highContrast"] = _highContrast,
        });

        public SettingsLoadStatus Load()
        {
            var status = _store.LoadJson(FormatVersion, out var root);
            if (status == SettingsLoadStatus.Loaded)
            {
                var scale = root["textScale"];
                var contrast = root["highContrast"];
                Apply(SettingsStore.IsNumber(scale) ? (float)(double)scale : 1f,
                    contrast?.Type == JTokenType.Boolean && (bool)contrast);
            }
            else
            {
                ResetToDefaults();
                if (status == SettingsLoadStatus.Corrupt)
                {
                    Save();
                }
            }

            return status;
        }

        private void Apply(float scale, bool contrast)
        {
            if (scale != 1.15f && scale != 1.3f)
            {
                scale = 1f;
            }

            if (_textScale == scale && _highContrast == contrast)
            {
                return;
            }

            _textScale = scale;
            _highContrast = contrast;
            Changed?.Invoke();
        }
    }
}
