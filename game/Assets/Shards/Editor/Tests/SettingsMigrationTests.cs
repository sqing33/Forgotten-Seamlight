using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Game.Settings;

namespace Shards.Editor.Tests
{
    /// <summary>
    /// 旧版本设置迁移、未来版本拒写与损坏设置的存储边界验证。
    /// 所有样本只写隔离的临时目录，不接触真实用户设置。
    /// </summary>
    public sealed class SettingsMigrationTests
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private string _dir;
        private string SettingsFile => SettingsStore.PathIn(_dir);

        [SetUp]
        public void Isolate()
        {
            var root = Environment.GetEnvironmentVariable("SHARDS_PROGRESS_TEST_ROOT");
            if (string.IsNullOrWhiteSpace(root)) root = Path.Combine("Library", "SettingsMigrationTests");
            _dir = Path.GetFullPath(Path.Combine(root, Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void Cleanup()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private static byte[] Bytes(string text) => Utf8.GetBytes(text);

        private static string Digest(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                return Convert.ToBase64String(sha.ComputeHash(bytes)).Replace('/', '_').Replace('+', '-').TrimEnd('=');
            }
        }

        [TestCase("{\"version\":0,\"masterVolume\":0.25,\"invertY\":true,\"cameraShake\":0.4}")]
        [TestCase("{\"masterVolume\":0.25,\"musicVolume\":0.5}")]
        public void LegacySettings_AreMigratedAndOriginalBytesArchived(string legacy)
        {
            File.WriteAllBytes(SettingsFile, Bytes(legacy));
            var original = File.ReadAllBytes(SettingsFile);
            var config = new SettingsConfig();
            var settings = new GameSettings(config);
            var store = new SettingsStore(SettingsFile);

            Assert.That(store.Load(settings), Is.EqualTo(SettingsLoadStatus.Loaded), "旧版本设置应照常读取。");
            Assert.That(settings.MasterVolume, Is.EqualTo(0.25f).Within(1e-4f));
            Assert.That(settings.InvertY, Is.EqualTo(legacy.Contains("invertY")), "缺失项用默认值，已知项保留。");
            Assert.That(settings.CameraShakeStrength, Is.EqualTo(legacy.Contains("cameraShake") ? 0.4f : config.CameraShakeDefault).Within(1e-4f));
            Assert.That(settings.MusicVolume, Is.EqualTo(legacy.Contains("musicVolume") ? 0.5f : config.MusicVolumeDefault).Within(1e-4f));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(SettingsFile), "首次读取旧设置不得改写原件。");

            settings.SfxVolume = 0.6f;
            Assert.That(store.Save(settings), Is.True, "保存时迁移到当前版本。");
            var written = JObject.Parse(File.ReadAllText(SettingsFile, Utf8));
            Assert.That((int)written["version"], Is.EqualTo(SettingsStore.FormatVersion));
            Assert.That((float)written["masterVolume"], Is.EqualTo(0.25f).Within(1e-4f));
            Assert.That((float)written["sfxVolume"], Is.EqualTo(0.6f).Within(1e-4f));
            Assert.That(written.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
            {
                "version", "masterVolume", "musicVolume", "sfxVolume", "cameraShake", "damageNumbers",
                "mouseSensitivity", "invertY", "displayMode", "vsync",
                "flashStrength", "postProcessStrength", "colorVision", "holdToToggle",
            }), "迁移后写出完整的当前版本设置。");

            var archive = SettingsFile + ".legacy." + Digest(original);
            Assert.That(File.Exists(archive), Is.True, "迁移前原始字节应按内容寻址归档保留。");
            CollectionAssert.AreEqual(original, File.ReadAllBytes(archive));

            Assert.That(store.Save(settings), Is.True, "迁移后的再次保存应正常。");
            Assert.That(Directory.GetFiles(_dir).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal),
                Is.EqualTo(new[] { SettingsStore.FileName, Path.GetFileName(archive) }.OrderBy(n => n, StringComparer.Ordinal)),
                "再次保存不重复归档，也不留下临时文件。");

            var reloaded = new GameSettings(config);
            Assert.That(new SettingsStore(SettingsFile).Load(reloaded), Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(reloaded.MasterVolume, Is.EqualTo(0.25f).Within(1e-4f));
            Assert.That(reloaded.SfxVolume, Is.EqualTo(0.6f).Within(1e-4f));
            Assert.That(reloaded.InvertY, Is.EqualTo(legacy.Contains("invertY")));
        }

        [Test]
        public void ArchiveWriteFailure_RejectsMigrationAndKeepsOriginalSettings()
        {
            const string legacy = "{\"version\":0,\"masterVolume\":0.25,\"musicVolume\":0.5}";
            File.WriteAllBytes(SettingsFile, Bytes(legacy));
            var original = File.ReadAllBytes(SettingsFile);
            var archive = SettingsFile + ".legacy." + Digest(original);
            Directory.CreateDirectory(archive);

            var config = new SettingsConfig();
            var settings = new GameSettings(config);
            var store = new SettingsStore(SettingsFile);
            Assert.That(store.Load(settings), Is.EqualTo(SettingsLoadStatus.Loaded));
            settings.SfxVolume = 0.6f;

            Assert.That(store.Save(settings), Is.False, "归档写入失败时必须拒绝设置升级。");
            CollectionAssert.AreEqual(original, File.ReadAllBytes(SettingsFile), "归档失败时原设置文件字节必须保持不变。");
            Assert.That(File.Exists(SettingsFile + ".tmp"), Is.False, "归档失败不得留下设置临时文件。");
            Assert.That(File.Exists(archive + ".tmp"), Is.False, "归档失败不得留下归档临时文件。");
            var reread = new GameSettings(config);
            Assert.That(new SettingsStore(SettingsFile).Load(reread), Is.EqualTo(SettingsLoadStatus.Loaded), "失败后原设置仍可正常读取。");
            Assert.That(reread.MasterVolume, Is.EqualTo(0.25f).Within(1e-4f));

            Directory.Delete(archive);
            Assert.That(store.Save(settings), Is.True, "解除归档路径阻塞后重试迁移应成功。");
            CollectionAssert.AreEqual(original, File.ReadAllBytes(archive), "归档最终保存的是原始设置字节。");
            var written = JObject.Parse(File.ReadAllText(SettingsFile, Utf8));
            Assert.That((int)written["version"], Is.EqualTo(SettingsStore.FormatVersion));
            Assert.That((float)written["sfxVolume"], Is.EqualTo(0.6f).Within(1e-4f));
        }

        [TestCase("{ broken")]
        [TestCase("[1, 2, 3]")]
        public void CorruptSettings_ResetDefaultsAndKeepDamagedOriginal(string content)
        {
            File.WriteAllBytes(SettingsFile, Bytes(content));
            var original = File.ReadAllBytes(SettingsFile);
            var config = new SettingsConfig();
            var settings = new GameSettings(config);
            var store = new SettingsStore(SettingsFile);

            Assert.That(store.Load(settings), Is.EqualTo(SettingsLoadStatus.Corrupt));
            Assert.That(settings.MasterVolume, Is.EqualTo(config.MasterVolumeDefault), "损坏设置以默认值启动。");
            var written = JObject.Parse(File.ReadAllText(SettingsFile, Utf8));
            Assert.That((int)written["version"], Is.EqualTo(SettingsStore.FormatVersion), "按既有 D20 用默认设置重置坏文件。");
            Assert.That((float)written["masterVolume"], Is.EqualTo(config.MasterVolumeDefault).Within(1e-4f));

            var archive = SettingsFile + ".damaged." + Digest(original);
            Assert.That(File.Exists(archive), Is.True, "被重置的损坏设置原件应归档保留，而不是直接丢失。");
            CollectionAssert.AreEqual(original, File.ReadAllBytes(archive));
            Assert.That(new SettingsStore(SettingsFile).Load(new GameSettings(config)), Is.EqualTo(SettingsLoadStatus.Loaded));
        }

        [TestCase("{\"version\":99,\"masterVolume\":0.1}")]
        [TestCase("{\"version\":\"2\"}")]
        [TestCase("{\"version\":null}")]
        public void FutureSettings_StayReadOnlyAndAreNeverOverwrittenOrArchived(string future)
        {
            File.WriteAllBytes(SettingsFile, Bytes(future));
            var original = File.ReadAllBytes(SettingsFile);
            var settings = new GameSettings(new SettingsConfig());
            var store = new SettingsStore(SettingsFile);

            Assert.That(store.Load(settings), Is.EqualTo(SettingsLoadStatus.UnsupportedVersion));
            Assert.That(store.IsReadOnly, Is.True, "未来版本设置本次只读。");
            settings.MasterVolume = 0.5f;
            Assert.That(store.Save(settings), Is.False, "读取后的修改不得写盘。");
            Assert.That(new SettingsStore(SettingsFile).Save(settings), Is.False, "未加载的新实例也不得覆盖未来版本。");
            CollectionAssert.AreEqual(original, File.ReadAllBytes(SettingsFile), "未来版本原件必须逐字节保留。");
            Assert.That(Directory.GetFiles(_dir).Select(Path.GetFileName), Is.EqualTo(new[] { SettingsStore.FileName }),
                "拒写不得留下归档或临时文件。");
        }

        [Test]
        public void LegacyReadingPreferences_MigrateWithArchive()
        {
            var readingFile = Path.Combine(_dir, ReadingPreferences.FileName);
            File.WriteAllBytes(readingFile, Bytes("{\"version\":0,\"textScale\":1.15,\"highContrast\":true}"));
            var original = File.ReadAllBytes(readingFile);
            var reading = new ReadingPreferences(_dir);

            Assert.That(reading.Load(), Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(reading.TextScale, Is.EqualTo(1.15f));
            Assert.That(reading.HighContrast, Is.True);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(readingFile), "读取旧阅读偏好不得改写原件。");
            Assert.That(reading.Save(), Is.True);
            var written = JObject.Parse(File.ReadAllText(readingFile, Utf8));
            Assert.That((int)written["version"], Is.EqualTo(1));
            Assert.That((float)written["textScale"], Is.EqualTo(1.15f));
            Assert.That((bool)written["highContrast"], Is.True);

            var archive = readingFile + ".legacy." + Digest(original);
            Assert.That(File.Exists(archive), Is.True);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(archive));
        }

        [Test]
        public void Version1Settings_MigrateToVersion2_KeepingEveryOldValue()
        {
            const string v1 = "{\"version\":1,\"masterVolume\":0.35,\"musicVolume\":0.6,\"sfxVolume\":0.45,\"cameraShake\":0.3,\"damageNumbers\":false,\"mouseSensitivity\":1.75,\"invertY\":true,\"displayMode\":\"windowed\",\"vsync\":false}";
            File.WriteAllBytes(SettingsFile, Bytes(v1));
            var original = File.ReadAllBytes(SettingsFile);
            var config = new SettingsConfig();
            var settings = new GameSettings(config);
            var store = new SettingsStore(SettingsFile);

            Assert.That(store.Load(settings), Is.EqualTo(SettingsLoadStatus.Loaded), "版本 1 的旧设置照常读取，不拒载。");
            Assert.That(settings.MasterVolume, Is.EqualTo(0.35f).Within(1e-4f));
            Assert.That(settings.MusicVolume, Is.EqualTo(0.6f).Within(1e-4f));
            Assert.That(settings.SfxVolume, Is.EqualTo(0.45f).Within(1e-4f));
            Assert.That(settings.CameraShakeStrength, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(settings.DamageNumbersEnabled, Is.False);
            Assert.That(settings.MouseSensitivity, Is.EqualTo(1.75f).Within(1e-4f));
            Assert.That(settings.InvertY, Is.True);
            Assert.That(settings.DisplayMode, Is.EqualTo(DisplayMode.Windowed));
            Assert.That(settings.VSync, Is.False);
            Assert.That(settings.ColorVision, Is.EqualTo(ColorVisionMode.Off), "新增的色觉项旧档没有，按默认关闭。");
            Assert.That(settings.FlashStrength, Is.EqualTo(config.FlashStrengthDefault));
            Assert.That(settings.PostProcessStrength, Is.EqualTo(config.PostProcessStrengthDefault));
            Assert.That(settings.HoldToToggle, Is.False);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(SettingsFile), "首次读取旧设置不得改写原件。");

            settings.HoldToToggle = true;
            Assert.That(store.Save(settings), Is.True, "保存时迁移到版本 2。");
            var written = JObject.Parse(File.ReadAllText(SettingsFile, Utf8));
            Assert.That((int)written["version"], Is.EqualTo(SettingsStore.FormatVersion));
            Assert.That((float)written["masterVolume"], Is.EqualTo(0.35f).Within(1e-4f));
            Assert.That((float)written["musicVolume"], Is.EqualTo(0.6f).Within(1e-4f));
            Assert.That((float)written["sfxVolume"], Is.EqualTo(0.45f).Within(1e-4f));
            Assert.That((float)written["cameraShake"], Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That((bool)written["damageNumbers"], Is.False);
            Assert.That((float)written["mouseSensitivity"], Is.EqualTo(1.75f).Within(1e-4f));
            Assert.That((bool)written["invertY"], Is.True);
            Assert.That((string)written["displayMode"], Is.EqualTo("windowed"));
            Assert.That((bool)written["vsync"], Is.False);
            Assert.That((string)written["colorVision"], Is.EqualTo("off"));
            Assert.That((bool)written["holdToToggle"], Is.True);

            var archive = SettingsFile + ".legacy." + Digest(original);
            Assert.That(File.Exists(archive), Is.True, "迁移前的版本 1 原始字节按内容寻址归档。");
            CollectionAssert.AreEqual(original, File.ReadAllBytes(archive));
        }
    }
}
