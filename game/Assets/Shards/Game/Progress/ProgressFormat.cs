using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Shards.Game.Progress
{
    /// <summary>由续关层只读检查整份快照。缺内容、未知业务版本须返回 Incompatible，禁止回退旧局。</summary>
    public enum ProgressCheck { Invalid, Valid, Incompatible }

    public enum ProgressStatus { Missing, Ready, Backup, Damaged, Incompatible, Unavailable }
    public enum ProgressWrite { Saved, Invalid, Blocked, Changed, Unavailable }

    /// <summary>不可变读凭据。仅 Ready / Backup 提供快照，后者必须先显式恢复。</summary>
    public sealed class ProgressRead
    {
        public ProgressStatus Status { get; }
        public string Json { get; }
        public bool IsLegacy { get; }
        internal string Fingerprint { get; }

        internal ProgressRead(ProgressStatus status, string fingerprint = null, string json = null, bool legacy = false)
        {
            Status = status;
            Fingerprint = fingerprint;
            Json = json;
            IsLegacy = legacy;
        }
    }

    // 存储版本与载荷的业务版本独立。原样封装字符串，避免日期、浮点数和大种子被重写。
    internal sealed class ProgressFormat
    {
        internal const int Version = 2;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly Func<string, ProgressCheck> _check;

        internal ProgressFormat(Func<string, ProgressCheck> check)
        {
            _check = check ?? throw new ArgumentNullException(nameof(check));
        }

        internal static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(bytes));
        }

        private static JObject Parse(string json)
        {
            using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
            var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new JsonReaderException("Unexpected trailing content");
            return root;
        }

        private ProgressCheck Check(string json)
        {
            // 业务校验失败不能退化成“新档”，校验器也不能在试读主备档时实际发奖。
            try { return _check(json); }
            catch (Exception) { return ProgressCheck.Incompatible; }
        }

        internal byte[] Encode(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                Parse(json);
                if (Check(json) != ProgressCheck.Valid) return null;
                var envelope = new JObject
                {
                    ["storageVersion"] = Version,
                    ["sha256"] = Hash(Utf8.GetBytes(json)),
                    ["payload"] = json,
                };
                return Utf8.GetBytes(envelope.ToString(Formatting.None));
            }
            catch (Exception e) when (IsMalformed(e)) { return null; }
        }

        internal ProgressRead Decode(byte[] bytes)
        {
            var fingerprint = Hash(bytes);
            var damaged = new ProgressRead(ProgressStatus.Damaged, fingerprint);
            var incompatible = new ProgressRead(ProgressStatus.Incompatible, fingerprint);
            try
            {
                var text = Utf8.GetString(bytes);
                if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
                var root = Parse(text);
                var version = root["storageVersion"];
                bool legacy = version == null;
                if (legacy)
                {
                    // 仅接纳明确标注 version=1 且能通过业务校验的裸快照，不能把破损外壳当旧档。
                    if (root["version"] == null) return damaged;
                    if (!IsVersion(root["version"], 1)) return incompatible;
                    if (root["sha256"] != null || root["payload"] != null) return damaged;
                }
                else
                {
                    if (!IsVersion(version, Version)) return incompatible;
                    if (root["payload"]?.Type != JTokenType.String || root["sha256"]?.Type != JTokenType.String)
                        return damaged;
                    text = (string)root["payload"];
                    if (Hash(Utf8.GetBytes(text)) != (string)root["sha256"]) return damaged;
                    Parse(text);
                }

                switch (Check(text))
                {
                    case ProgressCheck.Valid: return new ProgressRead(ProgressStatus.Ready, fingerprint, text, legacy);
                    case ProgressCheck.Invalid: return damaged;
                    default: return incompatible;
                }
            }
            catch (Exception e) when (IsMalformed(e)) { return damaged; }
        }

        private static bool IsVersion(JToken token, int expected) =>
            token.Type == JTokenType.Integer && token.ToString(Formatting.None) == expected.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static bool IsMalformed(Exception e) => e is JsonException || e is ArgumentException || e is OverflowException || e is FormatException;
    }
}
