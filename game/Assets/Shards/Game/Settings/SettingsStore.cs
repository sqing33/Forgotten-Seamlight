using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Shards.Game.Settings
{
    /// <summary>读设置文件的结果。</summary>
    public enum SettingsLoadStatus
    {
        /// <summary>文件存在并且读出来了(个别缺失或不合法的项用了默认值)。</summary>
        Loaded = 0,

        /// <summary>文件不存在:用默认设置。</summary>
        Missing = 1,

        /// <summary>内容无法解析,用默认设置并尝试覆盖坏文件。</summary>
        Corrupt = 2,

        /// <summary>文件来自更新的版本,本次只使用内存设置。</summary>
        UnsupportedVersion = 3,

        /// <summary>无法读取原件,暂时禁止覆盖。</summary>
        Unreadable = 4,
    }

    /// <summary>
    /// 设置的存取(design.md D20):用户数据目录里的一个 JSON 文件。
    /// 写入先写临时文件再替换,中途断电或崩溃不会留下半个文件;读取失败时用默认值并覆盖坏文件。
    /// </summary>
    public sealed class SettingsStore
    {
        public const string FileName = "settings.json";

        /// <summary>当前设置格式版本。版本 1 是九项设置;版本 2(WP-21)加入色觉、闪烁、后处理与按住切换四项。</summary>
        public const int FormatVersion = 2;

        private const string TempSuffix = ".tmp";
        private const string LegacyMarker = ".legacy.";
        private const string DamagedMarker = ".damaged.";
        private bool _hasLoaded;
        private string _archiveMarker;

        public SettingsStore(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                throw new ArgumentException("设置文件路径不能为空。", nameof(filePath));
            }

            FilePath = filePath;
        }

        /// <summary>设置文件的完整路径。</summary>
        public string FilePath { get; }

        public bool IsReadOnly { get; private set; }

        /// <summary>问题日志的出口(坏文件、写盘失败);由上层接到自己的日志。</summary>
        public Action<string> Log { get; set; }

        /// <summary>用户数据目录下设置文件的路径。</summary>
        public static string PathIn(string userDataDirectory) => Path.Combine(userDataDirectory, FileName);

        /// <summary>
        /// 把设置文件读进 <paramref name="settings"/>。文件缺失时保持默认值;内容无法解析时恢复默认值并覆盖坏文件。
        /// 任何情况下都不抛异常。
        /// </summary>
        public SettingsLoadStatus Load(GameSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            var status = LoadJson(FormatVersion, out var root);
            var defaults = SettingsData.Defaults(settings.Config);
            settings.Apply(status == SettingsLoadStatus.Loaded ? FromJson(root, defaults) : defaults);
            if (status == SettingsLoadStatus.Corrupt)
            {
                Save(settings);
            }

            return status;
        }

        // 九项设置和阅读偏好各自维护格式版本,共用文件保护和原子替换。
        internal SettingsLoadStatus LoadJson(int supportedVersion, out JObject root)
        {
            _hasLoaded = true;
            IsReadOnly = false;
            _archiveMarker = null;
            root = null;
            try
            {
                root = JToken.Parse(File.ReadAllText(FilePath, Encoding.UTF8)) as JObject;
            }
            catch (Exception exception) when (exception is FileNotFoundException || exception is DirectoryNotFoundException)
            {
                return SettingsLoadStatus.Missing;
            }
            catch (Exception exception) when (IsFileError(exception))
            {
                IsReadOnly = true;
                Log?.Invoke($"设置文件 {FilePath} 读不出来:{exception.Message}。改用默认设置,保留原件。");
                return SettingsLoadStatus.Unreadable;
            }
            catch (JsonException exception)
            {
                _archiveMarker = DamagedMarker;
                Log?.Invoke($"设置文件 {FilePath} 不是合法的 JSON:{exception.Message}。改用默认设置。");
                return SettingsLoadStatus.Corrupt;
            }

            if (root == null)
            {
                _archiveMarker = DamagedMarker;
                Log?.Invoke($"设置文件 {FilePath} 内容不是一个 JSON 对象。改用默认设置。");
                return SettingsLoadStatus.Corrupt;
            }

            var version = root["version"];
            if (version != null && (version.Type != JTokenType.Integer || (double)version > supportedVersion || (double)version < 0))
            {
                IsReadOnly = true;
                Log?.Invoke($"设置文件 {FilePath} 版本不兼容,保留原件,本次修改不会写盘。");
                return SettingsLoadStatus.UnsupportedVersion;
            }

            // 缺失版本号或更早版本的设置先按旧档读取，写盘升级前保留原始字节。
            if (version == null || (int)version < supportedVersion)
            {
                _archiveMarker = LegacyMarker;
            }

            return SettingsLoadStatus.Loaded;
        }

        /// <summary>把当前设置写进文件(先写临时文件再替换)。写不了时记日志并返回 false,不抛异常。</summary>
        public bool Save(GameSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            return SaveJson(ToJson(settings.Snapshot()));
        }

        internal bool SaveJson(JObject data)
        {
            // 即使调用方首次保存前未加载,也不能覆盖已有的未来版本。
            if (!_hasLoaded && File.Exists(FilePath))
            {
                LoadJson((int)data["version"], out _);
            }

            if (IsReadOnly)
            {
                return false;
            }

            var tempPath = FilePath + TempSuffix;
            try
            {
                var directory = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                if (_archiveMarker != null && File.Exists(FilePath))
                {
                    ArchiveOriginal(_archiveMarker);
                }

                var bytes = new UTF8Encoding(false).GetBytes(data.ToString(Formatting.Indented) + "\n");
                using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }

                if (File.Exists(FilePath))
                {
                    File.Replace(tempPath, FilePath, null);
                }
                else
                {
                    File.Move(tempPath, FilePath);
                }

                _archiveMarker = null;
                return true;
            }
            catch (Exception exception) when (IsFileError(exception))
            {
                Log?.Invoke($"设置文件 {FilePath} 写入失败:{exception.Message}");
                TryDelete(tempPath);
                return false;
            }
        }

        private static bool IsFileError(Exception exception) =>
            exception is IOException || exception is UnauthorizedAccessException || exception is NotSupportedException ||
            exception is System.Security.SecurityException || exception is ArgumentException;

        internal static bool IsNumber(JToken token) =>
            token != null && (token.Type == JTokenType.Float || token.Type == JTokenType.Integer);

        private static JObject ToJson(SettingsData data)
        {
            return new JObject
            {
                ["version"] = FormatVersion,
                ["masterVolume"] = Round(data.MasterVolume),
                ["musicVolume"] = Round(data.MusicVolume),
                ["sfxVolume"] = Round(data.SfxVolume),
                ["cameraShake"] = Round(data.CameraShake),
                ["damageNumbers"] = data.DamageNumbers,
                ["mouseSensitivity"] = Round(data.MouseSensitivity),
                ["invertY"] = data.InvertY,
                ["displayMode"] = DisplayModeName(data.DisplayMode),
                ["vsync"] = data.VSync,
                ["flashStrength"] = Round(data.FlashStrength),
                ["postProcessStrength"] = Round(data.PostProcessStrength),
                ["colorVision"] = ColorVisionName(data.ColorVision),
                ["holdToToggle"] = data.HoldToToggle,
            };
        }

        /// <summary>逐项读取:缺失或类型不对的项保持 <paramref name="data"/> 里的默认值。范围由 <see cref="GameSettings.Apply"/> 收。</summary>
        private static SettingsData FromJson(JObject root, SettingsData data)
        {
            ReadFloat(root, "masterVolume", ref data.MasterVolume);
            ReadFloat(root, "musicVolume", ref data.MusicVolume);
            ReadFloat(root, "sfxVolume", ref data.SfxVolume);
            ReadFloat(root, "cameraShake", ref data.CameraShake);
            ReadBool(root, "damageNumbers", ref data.DamageNumbers);
            ReadFloat(root, "mouseSensitivity", ref data.MouseSensitivity);
            ReadBool(root, "invertY", ref data.InvertY);
            ReadBool(root, "vsync", ref data.VSync);
            ReadFloat(root, "flashStrength", ref data.FlashStrength);
            ReadFloat(root, "postProcessStrength", ref data.PostProcessStrength);
            ReadBool(root, "holdToToggle", ref data.HoldToToggle);

            var mode = root["displayMode"];
            if (mode != null && mode.Type == JTokenType.String && TryParseDisplayMode((string)mode, out var parsed))
            {
                data.DisplayMode = parsed;
            }

            var colorVision = root["colorVision"];
            if (colorVision != null && colorVision.Type == JTokenType.String && TryParseColorVision((string)colorVision, out var vision))
            {
                data.ColorVision = vision;
            }

            return data;
        }

        private static void ReadFloat(JObject root, string name, ref float target)
        {
            var token = root[name];
            if (IsNumber(token))
            {
                // 显式转换也支持 Json.NET 为超出 Int64 的整数生成的 BigInteger。
                var value = (double)token;
                if (!double.IsNaN(value) && !double.IsInfinity(value))
                {
                    target = (float)value;
                }
            }
        }

        private static void ReadBool(JObject root, string name, ref bool target)
        {
            var token = root[name];
            if (token != null && token.Type == JTokenType.Boolean)
            {
                target = token.Value<bool>();
            }
        }

        /// <summary>存盘时保留四位小数:避免 0.7 写成 0.699999988。</summary>
        private static double Round(float value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

        public static string DisplayModeName(DisplayMode mode)
        {
            switch (mode)
            {
                case DisplayMode.Fullscreen:
                    return "fullscreen";
                case DisplayMode.Windowed:
                    return "windowed";
                default:
                    return "borderless";
            }
        }

        public static bool TryParseDisplayMode(string name, out DisplayMode mode)
        {
            switch ((name ?? string.Empty).Trim().ToLower(CultureInfo.InvariantCulture))
            {
                case "fullscreen":
                    mode = DisplayMode.Fullscreen;
                    return true;
                case "borderless":
                    mode = DisplayMode.Borderless;
                    return true;
                case "windowed":
                    mode = DisplayMode.Windowed;
                    return true;
                default:
                    mode = default;
                    return false;
            }
        }

        public static string ColorVisionName(ColorVisionMode mode)
        {
            switch (mode)
            {
                case ColorVisionMode.Protanopia:
                    return "protanopia";
                case ColorVisionMode.Deuteranopia:
                    return "deuteranopia";
                case ColorVisionMode.Tritanopia:
                    return "tritanopia";
                default:
                    return "off";
            }
        }

        public static bool TryParseColorVision(string name, out ColorVisionMode mode)
        {
            switch ((name ?? string.Empty).Trim().ToLower(CultureInfo.InvariantCulture))
            {
                case "off":
                    mode = ColorVisionMode.Off;
                    return true;
                case "protanopia":
                    mode = ColorVisionMode.Protanopia;
                    return true;
                case "deuteranopia":
                    mode = ColorVisionMode.Deuteranopia;
                    return true;
                case "tritanopia":
                    mode = ColorVisionMode.Tritanopia;
                    return true;
                default:
                    mode = default;
                    return false;
            }
        }

        /// <summary>写新档前按内容哈希归档旧版或损坏的原件；归档写不成时拒绝替换主文件。</summary>
        private void ArchiveOriginal(string marker)
        {
            var original = File.ReadAllBytes(FilePath);
            string digest;
            using (var sha = SHA256.Create())
            {
                digest = Convert.ToBase64String(sha.ComputeHash(original));
            }

            var archive = FilePath + marker + digest.Replace('/', '_').Replace('+', '-').TrimEnd('=');
            if (File.Exists(archive))
            {
                string existing;
                using (var sha = SHA256.Create())
                {
                    existing = Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(archive)));
                }

                if (existing != digest)
                {
                    throw new IOException("Archive mismatch");
                }

                return;
            }

            var staged = archive + TempSuffix;
            try
            {
                using (var stream = new FileStream(staged, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(original, 0, original.Length);
                    stream.Flush(true);
                }

                File.Move(staged, archive);
            }
            catch (Exception exception) when (IsFileError(exception))
            {
                TryDelete(staged);
                throw;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception exception) when (IsFileError(exception))
            {
                // 临时文件删不掉不影响功能:下次写入会覆盖它。
            }
        }
    }
}
