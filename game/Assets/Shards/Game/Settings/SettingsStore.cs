using System;
using System.Globalization;
using System.IO;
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

        /// <summary>文件读不出来或内容无法解析:用默认设置,坏文件已经被默认设置覆盖。</summary>
        Corrupt = 2,
    }

    /// <summary>
    /// 设置的存取(design.md D20):用户数据目录里的一个 JSON 文件。
    /// 写入先写临时文件再替换,中途断电或崩溃不会留下半个文件;读取失败时用默认值并覆盖坏文件。
    /// </summary>
    public sealed class SettingsStore
    {
        public const string FileName = "settings.json";
        public const int FormatVersion = 1;

        private const string TempSuffix = ".tmp";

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

            string text;
            try
            {
                if (!File.Exists(FilePath))
                {
                    settings.ResetToDefaults();
                    return SettingsLoadStatus.Missing;
                }

                text = File.ReadAllText(FilePath, Encoding.UTF8);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return RecoverFromBadFile(settings, "读不出来:" + exception.Message);
            }

            JObject root;
            try
            {
                root = JToken.Parse(text) as JObject;
            }
            catch (JsonException exception)
            {
                return RecoverFromBadFile(settings, "不是合法的 JSON:" + exception.Message);
            }

            if (root == null)
            {
                return RecoverFromBadFile(settings, "内容不是一个 JSON 对象");
            }

            settings.Apply(FromJson(root, SettingsData.Defaults(settings.Config)));
            return SettingsLoadStatus.Loaded;
        }

        /// <summary>把当前设置写进文件(先写临时文件再替换)。写不了时记日志并返回 false,不抛异常。</summary>
        public bool Save(GameSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            var tempPath = FilePath + TempSuffix;
            try
            {
                var directory = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var bytes = new UTF8Encoding(false).GetBytes(ToJson(settings.Snapshot()).ToString(Formatting.Indented) + "\n");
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

                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Log?.Invoke($"设置文件 {FilePath} 写入失败:{exception.Message}");
                TryDelete(tempPath);
                return false;
            }
        }

        private SettingsLoadStatus RecoverFromBadFile(GameSettings settings, string reason)
        {
            Log?.Invoke($"设置文件 {FilePath} {reason}。改用默认设置,并用默认设置覆盖这个文件。");
            settings.ResetToDefaults();
            Save(settings);
            return SettingsLoadStatus.Corrupt;
        }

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

            var mode = root["displayMode"];
            if (mode != null && mode.Type == JTokenType.String && TryParseDisplayMode((string)mode, out var parsed))
            {
                data.DisplayMode = parsed;
            }

            return data;
        }

        private static void ReadFloat(JObject root, string name, ref float target)
        {
            var token = root[name];
            if (token != null && (token.Type == JTokenType.Float || token.Type == JTokenType.Integer))
            {
                var value = token.Value<double>();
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

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // 临时文件删不掉不影响功能:下次写入会覆盖它。
            }
        }
    }
}
