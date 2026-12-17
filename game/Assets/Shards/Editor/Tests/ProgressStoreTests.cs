using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Run;
using Shards.Game.Progress;
using Shards.Game.Save;

namespace Shards.Editor.Tests
{
    /// <summary>
    /// plan-full-game 3.7 的存储边界验证。样本只写到临时隔离目录，不代表已发行的业务 DTO。
    /// 这里验证持久化协议；局号、余额、房初快照和续关入口仍由整合层解释并接线。
    /// </summary>
    public sealed class ProgressStoreTests
    {
        private const string Before = "{\"version\":1,\"seed\":18446744073709551615,\"coins\":23,\"gear\":\"青穗\",\"floor\":1,\"room\":9,\"claimed\":false}";
        private const string After = "{\"version\":1,\"seed\":18446744073709551615,\"coins\":13,\"gear\":\"墨影\",\"floor\":2,\"room\":1,\"claimed\":true}";
        private const string Ended = "{\"version\":1,\"run\":7,\"settled\":[7],\"coins\":41,\"active\":null}";
        private const string FutureEnvelope = "{\"storageVersion\":99,\"sha256\":\"future\",\"payload\":\"{}\"}";
        private const string FutureDomain = "{\"version\":7,\"coins\":999}";
        private const string FutureShape = "{\"storageVersion\":\"2\",\"payload\":\"{}\",\"sha256\":\"future\"}";
        private const string LegacyMarker = ".v1.";
        private const string DamagedMarker = ".damaged.";
        private const string UnknownMarker = ".incompatible.";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private string _dir;

        private string Main => Path.Combine(_dir, "progress.json");
        private string Backup => Main + ".bak";

        private ProgressStore Open(Func<string, ProgressCheck> check = null) =>
            new ProgressStore(Main, check ?? CheckSample);

        private static ProgressCheck CheckSample(string json) =>
            json == Before || json == After || json == Ended ? ProgressCheck.Valid : ProgressCheck.Invalid;

        private static byte[] Utf8Bytes(string text, bool bom = false) =>
            (bom ? new UTF8Encoding(true) : Utf8).GetBytes(text);

        [SetUp]
        public void Isolate()
        {
            // 批处理运行前把 SHARDS_PROGRESS_TEST_ROOT 指向本任务 _work；不接触真实用户目录。
            var root = Environment.GetEnvironmentVariable("SHARDS_PROGRESS_TEST_ROOT");
            if (string.IsNullOrWhiteSpace(root)) root = Path.Combine("Library", "ProgressStoreTests");
            _dir = Path.GetFullPath(Path.Combine(root, Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(_dir);
        }

        private ProgressRead WritePair()
        {
            var store = Open();
            var current = store.Load();
            Assert.That(current.Status, Is.EqualTo(ProgressStatus.Missing), "前提：隔离目录是空槽。");
            Assert.That(store.Save(ref current, Before), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(store.Save(ref current, After), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(After));
            Assert.That(File.Exists(Backup), Is.True, "前提：第二次提交已有可轮换备份。");
            return current;
        }

        private string ArchivePath(string id) => Path.Combine(_dir, id);

        private static string Envelope(string payload)
        {
            string sha;
            using (var hash = SHA256.Create())
            {
                sha = Convert.ToBase64String(hash.ComputeHash(Utf8.GetBytes(payload)));
            }

            return new JObject
            {
                ["storageVersion"] = ProgressStore.StorageVersion,
                ["sha256"] = sha,
                ["payload"] = payload,
            }.ToString(Newtonsoft.Json.Formatting.None);
        }

        private static string CurrentUser => Environment.UserDomainName + "\\" + Environment.UserName;

        private static void RunIcacls(string arguments)
        {
            var info = new ProcessStartInfo("icacls.exe", arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var process = Process.Start(info))
            {
                Assert.That(process, Is.Not.Null, "无法启动 icacls。");
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.That(process.ExitCode, Is.EqualTo(0), "icacls 失败: " + arguments + "\n" + output + error);
            }
        }

        private static void DenyDirectoryWrite(string directory) =>
            RunIcacls("\"" + directory + "\" /deny \"" + CurrentUser + ":(W)\"");

        private static void RestoreDirectoryWrite(string directory) =>
            RunIcacls("\"" + directory + "\" /remove:d \"" + CurrentUser + "\"");

        private void AssertMainAndBackup(byte[] main, byte[] backup)
        {
            CollectionAssert.AreEqual(main, File.ReadAllBytes(Main), "主档必须保持提交前/损坏时的原始字节。");
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(Backup), "备份必须保持原始字节。");
        }

        [TestCase("{\"version\":1,\"masterVolume\":0.3}")]
        [TestCase("{bad")]
        public void SettingsOnlyAreNeitherProgressNorOverwritten(string settings)
        {
            var settingsPath = Path.Combine(_dir, "settings.json");
            File.WriteAllBytes(settingsPath, Utf8Bytes(settings));
            var original = File.ReadAllBytes(settingsPath);

            var empty = Open().Load();
            Assert.That(empty.Status, Is.EqualTo(ProgressStatus.Missing));
            Assert.That(File.Exists(Main), Is.False, "读旧设置不得静默新建进度文件。");
            Assert.That(Open().Save(ref empty, Before), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Before));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(settingsPath), "进度操作不得改写设置文件。");
        }

        [Test]
        public void WholeSnapshotSurvivesRestartsAndBackupRotatesOnlyOnCommit()
        {
            var current = WritePair();
            var oldMain = File.ReadAllBytes(Main);
            var oldBackup = File.ReadAllBytes(Backup);
            Assert.That(Open().Save(ref current, Ended), Is.EqualTo(ProgressWrite.Saved));
            CollectionAssert.AreEqual(oldMain, File.ReadAllBytes(Backup), "新提交生效后备份应为上一笔完整主档。");
            Assert.That(Open().Load().Json, Is.EqualTo(Ended), "重新打开只读到完整新快照。");
            Assert.That(File.ReadAllBytes(Backup).SequenceEqual(oldBackup), Is.False, "前提：备份确实参与轮换。");
            Assert.That(File.Exists(Main + ".tmp"), Is.False);
        }

        [Test]
        public void LegacyUpgradePreservesRawOriginalFieldsAndAllowsContinue()
        {
            var raw = Utf8Bytes(Before, true);
            File.WriteAllBytes(Main, raw);
            var store = Open();
            var legacy = store.Load();
            Assert.That(legacy.Status, Is.EqualTo(ProgressStatus.Ready));
            Assert.That(legacy.IsLegacy, Is.True, "前提：无存储封装的 version=1 样本被识别为旧档。");
            Assert.That(legacy.Json, Is.EqualTo(Before));
            Assert.That(store.Save(ref legacy, After), Is.EqualTo(ProgressWrite.Blocked), "旧档必须先显式升级，不能直接覆盖。");
            CollectionAssert.AreEqual(raw, File.ReadAllBytes(Main));

            Assert.That(store.Restore(ref legacy), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(legacy.IsLegacy, Is.False);
            Assert.That(legacy.Json, Is.EqualTo(Before), "升级不回写金额、装备或种子。");
            var stored = File.ReadAllText(Main);
            StringAssert.Contains("\"storageVersion\":2", stored);
            StringAssert.Contains("\"payload\":", stored);
            Assert.That(Open().Load().Json, Is.EqualTo(Before), "重新解析后载荷逐字保留，含大种子与中文装备。");
            var archives = store.ListArchives();
            Assert.That(archives.Count, Is.EqualTo(1));
            Assert.That(archives[0].Kind, Is.EqualTo(ProgressArchiveKind.Legacy));
            Assert.That(archives[0].CanRestore, Is.True);
            CollectionAssert.AreEqual(raw, File.ReadAllBytes(ArchivePath(archives[0].Id)), "归档保留含 BOM 的旧版原始字节。");

            var reopened = Open().Load();
            Assert.That(reopened.Status, Is.EqualTo(ProgressStatus.Ready));
            Assert.That(reopened.Json, Is.EqualTo(Before));
            Assert.That(reopened.IsLegacy, Is.False);
            Assert.That(Open().Save(ref reopened, After), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(After));
        }

        [Test]
        public void LegacyMainUpgradesEvenIfBackupIsUnknownWithoutLosingEither()
        {
            var old = Utf8Bytes(Before);
            var future = Utf8Bytes(FutureEnvelope);
            File.WriteAllBytes(Main, old);
            File.WriteAllBytes(Backup, future);
            var store = Open();
            var legacy = store.Load();
            Assert.That(legacy.IsLegacy, Is.True);
            Assert.That(store.Save(ref legacy, After), Is.EqualTo(ProgressWrite.Blocked));
            Assert.That(store.Restore(ref legacy), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(store.Load().Json, Is.EqualTo(Before));

            var archives = store.ListArchives();
            Assert.That(archives.Any(a => a.Kind == ProgressArchiveKind.Legacy && Utf8Bytes(Before).SequenceEqual(File.ReadAllBytes(ArchivePath(a.Id)))), Is.True);
            var unknown = archives.Single(a => a.Kind == ProgressArchiveKind.Incompatible);
            Assert.That(unknown.CanRestore, Is.False);
            CollectionAssert.AreEqual(future, File.ReadAllBytes(ArchivePath(unknown.Id)), "未来备份被原样隔离而非覆盖。");
            Assert.That(store.Save(ref legacy, After), Is.EqualTo(ProgressWrite.Saved));
        }

        [Test]
        public void KnownMainPreservesFutureBackupBeforeRotatingIt()
        {
            var current = WritePair();
            var future = Utf8Bytes(FutureEnvelope);
            File.WriteAllBytes(Backup, future);
            Assert.That(Open().Save(ref current, Ended), Is.EqualTo(ProgressWrite.Saved));
            var unknown = Open().ListArchives().Single(a => a.Kind == ProgressArchiveKind.Incompatible);
            CollectionAssert.AreEqual(future, File.ReadAllBytes(ArchivePath(unknown.Id)));
            Assert.That(Open().Load().Json, Is.EqualTo(Ended));
        }

        [TestCase(FutureEnvelope)]
        [TestCase(FutureDomain)]
        [TestCase(FutureShape)]
        public void UnknownVersionsNeverBecomeNewSlotsAndAreNeverOverwritten(string sample)
        {
            var main = Utf8Bytes(sample);
            var backup = Utf8Bytes(Ended);
            File.WriteAllBytes(Main, main);
            File.WriteAllBytes(Backup, backup);
            var store = Open();
            var current = store.Load();
            Assert.That(current.Status, Is.EqualTo(ProgressStatus.Incompatible));
            Assert.That(current.Json, Is.Null, "未知版本不得交给业务解析器。");
            Assert.That(store.Save(ref current, Before), Is.EqualTo(ProgressWrite.Blocked));
            Assert.That(store.Restore(ref current), Is.EqualTo(ProgressWrite.Blocked));
            Assert.That(store.RestoreArchive(ref current, "任意归档"), Is.EqualTo(ProgressWrite.Blocked));
            AssertMainAndBackup(main, backup);
            Assert.That(store.ListArchives(), Is.Empty);
        }

        [Test]
        public void ThrowingValidatorFailsClosedWithoutPromotingOrOverwriting()
        {
            var source = WritePair();
            var main = File.ReadAllBytes(Main);
            var backup = File.ReadAllBytes(Backup);
            var store = Open(_ => throw new InvalidOperationException("模拟业务解析失败"));
            var current = store.Load();
            Assert.That(current.Status, Is.EqualTo(ProgressStatus.Incompatible));
            Assert.That(current.Json, Is.Null);
            Assert.That(store.Save(ref current, Before), Is.EqualTo(ProgressWrite.Blocked));
            AssertMainAndBackup(main, backup);
            Assert.That(Open().Load().Json, Is.EqualTo(After));
        }

        [Test]
        public void StaleWriterCannotOverwriteNewerCommit()
        {
            var first = Open();
            var second = Open();
            var a = first.Load();
            var b = second.Load();
            Assert.That(first.Save(ref a, Before), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(second.Save(ref b, After), Is.EqualTo(ProgressWrite.Changed));
            Assert.That(Open().Load().Json, Is.EqualTo(Before));
            Assert.That(first.Save(ref a, After), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(After));
        }

        [Test]
        public void InvalidPayloadLeavesCommittedPairAndRetryTokenUsable()
        {
            var current = WritePair();
            var main = File.ReadAllBytes(Main);
            var backup = File.ReadAllBytes(Backup);
            Assert.That(Open().Save(ref current, "{\"version\":1,\"coins\":-5}"), Is.EqualTo(ProgressWrite.Invalid));
            Assert.That(current.Status, Is.EqualTo(ProgressStatus.Ready));
            AssertMainAndBackup(main, backup);
            Assert.That(Open().Save(ref current, Ended), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Ended));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InterruptedWriteLeavesOnlyMainAcceptedEvenIfTempIsComplete(bool complete)
        {
            var current = WritePair();
            var main = File.ReadAllBytes(Main);
            var backup = File.ReadAllBytes(Backup);
            var source = new ProgressStore(Path.Combine(_dir, "staging-source.json"), CheckSample);
            var slot = source.Load();
            Assert.That(source.Save(ref slot, Ended), Is.EqualTo(ProgressWrite.Saved));
            var bytes = File.ReadAllBytes(source.FilePath);
            using (var file = new FileStream(Main + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, complete ? bytes.Length : bytes.Length / 2);
                file.Flush(true);
            }
            Assert.That(Open().Load().Json, Is.EqualTo(After), "加载不得提升暂存文件。");
            AssertMainAndBackup(main, backup);
            Assert.That(Open().Save(ref current, Ended), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Ended));
        }

        [TestCase(".tmp")]
        [TestCase(".lock")]
        public void UnwritableStageOrBusyWriterKeepsLastCommitAndCanRetry(string suffix)
        {
            var current = WritePair();
            var main = File.ReadAllBytes(Main);
            var backup = File.ReadAllBytes(Backup);
            using (new FileStream(Main + suffix, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.That(Open().Save(ref current, Ended), Is.EqualTo(ProgressWrite.Unavailable));
                AssertMainAndBackup(main, backup);
                Assert.That(Open().Load().Json, Is.EqualTo(After));
            }
            Assert.That(Open().Save(ref current, Ended), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Ended));
        }

        [Test]
        public void UnreadablePrimaryExposesBackupOnlyAsReadAndBlocksRestoreUntilRetry()
        {
            var current = WritePair();
            var main = File.ReadAllBytes(Main);
            var backup = File.ReadAllBytes(Backup);
            ProgressRead fallback;
            using (new FileStream(Main, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                fallback = Open().Load();
                Assert.That(fallback.Status, Is.EqualTo(ProgressStatus.Backup));
                Assert.That(fallback.Json, Is.EqualTo(Before), "主档一时打不开时可只读检查备份。");
                Assert.That(Open().Save(ref fallback, Ended), Is.EqualTo(ProgressWrite.Blocked));
                Assert.That(Open().Restore(ref fallback), Is.EqualTo(ProgressWrite.Blocked), "主档仍被占用时不能覆盖。");
            }
            AssertMainAndBackup(main, backup);
            Assert.That(Open().Load().Json, Is.EqualTo(After));
            Assert.That(Open().Restore(ref fallback), Is.EqualTo(ProgressWrite.Changed), "锁释放后必须重新读取才能决定。");
            AssertMainAndBackup(main, backup);
        }

        [Test]
        public void ReadOnlyPrimaryRejectsReplacementAndRetriesAfterPermissionRestored()
        {
            var current = WritePair();
            var main = File.ReadAllBytes(Main);
            var backup = File.ReadAllBytes(Backup);
            File.SetAttributes(Main, FileAttributes.ReadOnly);
            try
            {
                Assert.That(Open().Save(ref current, Ended), Is.EqualTo(ProgressWrite.Unavailable));
            }
            finally
            {
                File.SetAttributes(Main, FileAttributes.Normal);
            }
            AssertMainAndBackup(main, backup);
            Assert.That(Open().Save(ref current, Ended), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Ended));
        }

        [Test]
        public void UnreadableBackupBlocksRotationAndLeavesBothFilesIntact()
        {
            var current = WritePair();
            var main = File.ReadAllBytes(Main);
            var backup = File.ReadAllBytes(Backup);
            using (new FileStream(Backup, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var loaded = Open().Load();
                Assert.That(loaded.Status, Is.EqualTo(ProgressStatus.Ready));
                Assert.That(Open().Save(ref loaded, Ended), Is.EqualTo(ProgressWrite.Blocked));
            }
            AssertMainAndBackup(main, backup);
            var retried = Open().Load();
            Assert.That(Open().Save(ref retried, Ended), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Ended));
        }

        [Test]
        public void CorruptPrimaryRestoresBackupOnlyAfterConfirmationAndArchivesDamage()
        {
            WritePair();
            var backup = File.ReadAllBytes(Backup);
            var originalText = File.ReadAllText(Main);
            var tampered = originalText.Replace("墨影", "青穗");
            Assert.That(tampered, Is.Not.EqualTo(originalText), "前提：篡改了载荷且它仍是合法 JSON。");
            File.WriteAllText(Main, tampered, Utf8);
            var damaged = File.ReadAllBytes(Main);
            var store = new ProgressStore(Main, _ => ProgressCheck.Valid);
            var current = store.Load();
            Assert.That(current.Status, Is.EqualTo(ProgressStatus.Backup));
            Assert.That(current.Json, Is.EqualTo(Before));
            Assert.That(store.Save(ref current, Ended), Is.EqualTo(ProgressWrite.Blocked), "仅读取备份不得成为可写新主档。");
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(Main));

            Assert.That(store.Restore(ref current), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Before));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(Backup), "备份恢复不得用自己的轮换覆盖唯一好备份。");
            var damagedCopy = Directory.GetFiles(_dir, Path.GetFileName(Main) + DamagedMarker + "*").Single();
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(damagedCopy), "被替换的损坏原件另存，不丢失。");
            Assert.That(Open().Save(ref current, After), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(After));
        }

        [Test]
        public void MissingMainRestoresSoleBackupAndFailurePreservesIt()
        {
            var current = WritePair();
            File.Move(Main, Path.Combine(_dir, "offline.json"));
            var good = File.ReadAllBytes(Backup);
            var fallback = Open().Load();
            Assert.That(fallback.Status, Is.EqualTo(ProgressStatus.Backup));
            using (new FileStream(Main + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.That(Open().Restore(ref fallback), Is.EqualTo(ProgressWrite.Unavailable));
                CollectionAssert.AreEqual(good, File.ReadAllBytes(Backup));
            }
            Assert.That(Open().Restore(ref fallback), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Before));
            CollectionAssert.AreEqual(good, File.ReadAllBytes(Backup));
        }

        [Test]
        public void BothDamagedPreserveOriginalsAndOnlyExplicitLegacyArchiveRestores()
        {
            File.WriteAllBytes(Main, Utf8Bytes(Before));
            var store = Open();
            var current = store.Load();
            Assert.That(current.IsLegacy, Is.True);
            Assert.That(store.Restore(ref current), Is.EqualTo(ProgressWrite.Saved));
            var legacy = store.ListArchives().Single(a => a.Kind == ProgressArchiveKind.Legacy);
            Assert.That(store.Save(ref current, After), Is.EqualTo(ProgressWrite.Saved));

            var badMain = Utf8Bytes("{broken");
            var badBackup = Utf8Bytes("not json");
            File.WriteAllBytes(Main, badMain);
            File.WriteAllBytes(Backup, badBackup);
            var damaged = store.Load();
            Assert.That(damaged.Status, Is.EqualTo(ProgressStatus.Damaged));
            Assert.That(damaged.Json, Is.Null, "两份都坏时不猜测可用进度。");
            Assert.That(store.Save(ref damaged, Ended), Is.EqualTo(ProgressWrite.Blocked));
            Assert.That(store.Restore(ref damaged), Is.EqualTo(ProgressWrite.Blocked));
            AssertMainAndBackup(badMain, badBackup);
            Assert.That(store.RestoreArchive(ref damaged, "不存在或带路径的标识"), Is.EqualTo(ProgressWrite.Invalid));
            AssertMainAndBackup(badMain, badBackup);

            Assert.That(store.RestoreArchive(ref damaged, legacy.Id), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Before), "只恢复明确选择且通过校验的旧档。");
            var rawCopies = Directory.GetFiles(_dir, Path.GetFileName(Main) + DamagedMarker + "*")
                .Select(File.ReadAllBytes).ToArray();
            Assert.That(rawCopies.Any(b => b.SequenceEqual(badMain)), Is.True, "损坏主档原件保留。");
            Assert.That(rawCopies.Any(b => b.SequenceEqual(badBackup)), Is.True, "损坏备份原件保留。");
            var archives = store.ListArchives();
            Assert.That(archives.Any(a => a.Id == legacy.Id && a.CanRestore), Is.True, "恢复后旧版归档仍保留。");
            Assert.That(archives.Where(a => a.Kind == ProgressArchiveKind.Damaged).All(a => !a.CanRestore), Is.True);
            Assert.That(Open().Save(ref damaged, After), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(After));
        }

        [Test]
        public void RestoreArchiveIsBlockedForHealthyOrUnknownCurrentProgress()
        {
            var current = WritePair();
            var main = File.ReadAllBytes(Main);
            var backup = File.ReadAllBytes(Backup);
            Assert.That(Open().RestoreArchive(ref current, "any"), Is.EqualTo(ProgressWrite.Blocked));
            AssertMainAndBackup(main, backup);

            File.WriteAllBytes(Main, Utf8Bytes(FutureEnvelope));
            var future = Open().Load();
            Assert.That(Open().RestoreArchive(ref future, "any"), Is.EqualTo(ProgressWrite.Blocked));
            CollectionAssert.AreEqual(Utf8Bytes(FutureEnvelope), File.ReadAllBytes(Main));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FirstWriteInterrupted_DoesNotCreateProgressOrPromoteTemp(bool complete)
        {
            var bytes = Utf8.GetBytes(Envelope(Ended));
            using (var file = new FileStream(Main + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, complete ? bytes.Length : bytes.Length / 2);
                file.Flush(true);
            }
            var temp = File.ReadAllBytes(Main + ".tmp");
            var store = Open();
            var loaded = store.Load();
            Assert.That(loaded.Status, Is.EqualTo(ProgressStatus.Missing), "首次写入中断留下的暂存件不得被当成进度。");
            Assert.That(File.Exists(Main), Is.False);
            Assert.That(File.Exists(Backup), Is.False);
            CollectionAssert.AreEqual(temp, File.ReadAllBytes(Main + ".tmp"), "读取不得改写中断现场。");

            Assert.That(store.Save(ref loaded, Before), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Before));
            Assert.That(File.Exists(Main + ".tmp"), Is.False, "成功提交后暂存件被移动为完整主档。");
        }

        [Test]
        public void ReadOnlyDirectoryRejectsWritesAndRecoversAfterPermissionRestored()
        {
            var current = WritePair();
            var main = File.ReadAllBytes(Main);
            var backup = File.ReadAllBytes(Backup);
            DenyDirectoryWrite(_dir);
            try
            {
                Assert.That(Open().Save(ref current, Ended), Is.EqualTo(ProgressWrite.Unavailable), "只读目录/权限拒绝必须拒写。");
                AssertMainAndBackup(main, backup);
                Assert.That(Open().Load().Json, Is.EqualTo(After), "只读目录下的读取不受影响。");
            }
            finally
            {
                RestoreDirectoryWrite(_dir);
            }
            AssertMainAndBackup(main, backup);
            Assert.That(Open().Save(ref current, Ended), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(Open().Load().Json, Is.EqualTo(Ended));
        }

        [Test]
        public void ReadOnlyDirectoryRejectsFirstWriteWithoutLeavingProgressFiles()
        {
            DenyDirectoryWrite(_dir);
            var store = Open();
            var missing = store.Load();
            try
            {
                Assert.That(missing.Status, Is.EqualTo(ProgressStatus.Missing));
                Assert.That(store.Save(ref missing, Before), Is.EqualTo(ProgressWrite.Unavailable));
            }
            finally
            {
                RestoreDirectoryWrite(_dir);
            }
            Assert.That(File.Exists(Main), Is.False);
            Assert.That(File.Exists(Backup), Is.False);
            Assert.That(Directory.GetFiles(_dir, Path.GetFileName(Main) + "*").Length, Is.EqualTo(0), "拒写不得留下主档、备份或暂存件。");
        }

        [Test]
        public void BusinessValidationFailedPrimary_ExposesBackupAndRestoresAfterConfirm()
        {
            var progress = new CrossingProgress(Main);
            Assert.That(progress.Open().Status, Is.EqualTo(ProgressStatus.Missing));
            Assert.That(progress.SaveSettled("cx-1", RunOutcome.Victory), Is.EqualTo(ProgressWrite.Saved));
            Assert.That(progress.SaveSettled("cx-2", RunOutcome.Death), Is.EqualTo(ProgressWrite.Saved));
            var backup = File.ReadAllBytes(Backup);
            var badMain = Utf8Bytes(Envelope("{\"schema\":1,\"profile\":{\"settledRuns\":\"broken\"},\"checkpoint\":null}"));
            File.WriteAllBytes(Main, badMain);

            var reopened = new CrossingProgress(Main);
            var read = reopened.Open();
            Assert.That(read.Status, Is.EqualTo(ProgressStatus.Backup), "信封哈希有效但业务校验失败的主档应判损坏并暴露备份。");
            Assert.That(read.Json, Is.Not.Null);
            Assert.That(reopened.Document, Is.Null, "仅查看备份不产生已生效文档。");
            Assert.That(reopened.Save(null), Is.EqualTo(ProgressWrite.Blocked), "未确认前不得直接写入。");
            CollectionAssert.AreEqual(badMain, File.ReadAllBytes(Main));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(Backup));

            Assert.That(reopened.Restore(), Is.EqualTo(ProgressWrite.Saved));
            var recovered = new CrossingProgress(Main);
            Assert.That(recovered.Open().Status, Is.EqualTo(ProgressStatus.Ready));
            Assert.That(recovered.Document.Profile.SettledRuns, Does.Contain("cx-1"));
            Assert.That(recovered.Document.Profile.SettledRuns, Does.Not.Contain("cx-2"), "恢复的是最近一份完整备份。");
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(Backup), "备份原件保持不动。");
            string damaged = Directory.GetFiles(_dir, Path.GetFileName(Main) + DamagedMarker + "*").Single();
            CollectionAssert.AreEqual(badMain, File.ReadAllBytes(damaged), "业务校验失败的损坏主档原件归档保留。");
        }

        [Test]
        public void BothDamagedWithoutArchive_RejectsAllWritesAndKeepsOriginals()
        {
            var badMain = Utf8Bytes("{ broken");
            var badBackup = Utf8Bytes("not json");
            File.WriteAllBytes(Main, badMain);
            File.WriteAllBytes(Backup, badBackup);
            var store = Open();
            var current = store.Load();
            Assert.That(current.Status, Is.EqualTo(ProgressStatus.Damaged));
            Assert.That(store.Save(ref current, Before), Is.EqualTo(ProgressWrite.Blocked));
            Assert.That(store.Restore(ref current), Is.EqualTo(ProgressWrite.Blocked));
            Assert.That(store.RestoreArchive(ref current, "anything"), Is.EqualTo(ProgressWrite.Invalid));
            Assert.That(store.ListArchives(), Is.Empty);
            AssertMainAndBackup(badMain, badBackup);
            Assert.That(Directory.GetFiles(_dir).Select(Path.GetFileName).OrderBy(n => n),
                Is.EqualTo(new[] { "progress.json", "progress.json.bak" }), "主备均坏且无归档时不得偷偷归档、新建或改名。");
        }

        [Test]
        public void FutureBusinessSchemaEnvelope_IsIncompatibleAndNeverOverwritten()
        {
            var futurePayload = "{\"schema\":2,\"profile\":{\"settledRuns\":[\"cx-future\"],\"lastOutcome\":\"Victory\",\"storyState\":null},\"checkpoint\":null}";
            var knownPayload = "{\"schema\":1,\"profile\":{\"settledRuns\":[\"cx-known\"],\"lastOutcome\":\"Victory\",\"storyState\":null},\"checkpoint\":null}";
            var futureMain = Utf8Bytes(Envelope(futurePayload));
            var knownBackup = Utf8Bytes(Envelope(knownPayload));
            File.WriteAllBytes(Main, futureMain);
            File.WriteAllBytes(Backup, knownBackup);
            var progress = new CrossingProgress(Main);
            var read = progress.Open();
            Assert.That(read.Status, Is.EqualTo(ProgressStatus.Incompatible), "信封版本相同、业务 schema 更新必须判不兼容。");
            Assert.That(read.Json, Is.Null, "未来业务版本不得交给业务解析器。");
            Assert.That(progress.Save(null), Is.EqualTo(ProgressWrite.Blocked));
            Assert.That(progress.Restore(), Is.EqualTo(ProgressWrite.Blocked));
            Assert.That(progress.RestoreArchive("any"), Is.EqualTo(ProgressWrite.Blocked));
            AssertMainAndBackup(futureMain, knownBackup);
            Assert.That(progress.ListArchives(), Is.Empty);
        }
    }
}
