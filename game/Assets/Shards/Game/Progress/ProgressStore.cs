using System;
using System.Collections.Generic;
using System.IO;

namespace Shards.Game.Progress
{
    public enum ProgressArchiveKind { Legacy, Damaged, Incompatible }

    /// <summary>一份保留的原始字节。只有 Legacy 且仍能通过校验的归档可由当前版本显式恢复。</summary>
    public sealed class ProgressArchive
    {
        public string Id { get; }
        public ProgressArchiveKind Kind { get; }
        public ProgressRead Content { get; }
        public bool CanRestore => Kind == ProgressArchiveKind.Legacy && Content.Status == ProgressStatus.Ready && Content.IsLegacy;

        internal ProgressArchive(string id, ProgressArchiveKind kind, ProgressRead content)
        {
            Id = id;
            Kind = kind;
            Content = content;
        }
    }

    /// <summary>
    /// 单个本地进度文件。只收发完整 JSON，不创建局号、不修改余额、不解释房间或结算。
    /// 调用者传入自己的进度路径与纯校验函数。读取绝不写盘；试读备份不执行奖励结算。
    /// </summary>
    public sealed class ProgressStore
    {
        public const int StorageVersion = ProgressFormat.Version;
        public string FilePath { get; }
        private string BackupPath => FilePath + ".bak";
        private readonly ProgressFormat _format;
        private const string LegacyMarker = ".v1.";
        private const string DamagedMarker = ".damaged.";
        private const string UnknownMarker = ".incompatible.";

        public ProgressStore(string filePath, Func<string, ProgressCheck> check)
        {
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException(nameof(filePath));
            FilePath = Path.GetFullPath(filePath);
            _format = new ProgressFormat(check);
        }

        /// <summary>只读。损坏的主档可由有效备份取代返回值，但必须另行调用 Restore 才改文件。</summary>
        public ProgressRead Load()
        {
            try { return Inspect(); }
            catch (Exception e) when (FileError(e)) { return new ProgressRead(ProgressStatus.Unavailable); }
        }

        private ProgressRead ReadFile(string path)
        {
            // File.Exists 在拒绝访问时也可能返回 false。只有明确不存在才按缺档处理。
            try { return _format.Decode(File.ReadAllBytes(path)); }
            catch (FileNotFoundException) { return new ProgressRead(ProgressStatus.Missing); }
            catch (DirectoryNotFoundException) { return new ProgressRead(ProgressStatus.Missing); }
            catch (Exception e) when (FileError(e)) { return new ProgressRead(ProgressStatus.Unavailable); }
        }

        private ProgressRead Inspect()
        {
            var main = ReadFile(FilePath);
            if (main.Status == ProgressStatus.Ready || main.Status == ProgressStatus.Incompatible) return main;

            var backup = ReadFile(BackupPath);
            if (main.Status == ProgressStatus.Unavailable)
            {
                // 暂时读不了主档时仍可只读查看备份；恢复前必须重新核对主档不再被占用。
                return backup.Status == ProgressStatus.Ready
                    ? new ProgressRead(ProgressStatus.Backup, "unavailable:" + backup.Fingerprint, backup.Json, backup.IsLegacy)
                    : main;
            }
            if (backup.Status == ProgressStatus.Missing) return main;
            if (backup.Status == ProgressStatus.Ready)
                return new ProgressRead(ProgressStatus.Backup, main.Fingerprint + ":" + backup.Fingerprint,
                    backup.Json, backup.IsLegacy);
            // 主备一同参与读凭据，防止只改损坏主档后仍被当成同一份可恢复状态。
            return new ProgressRead(backup.Status, main.Fingerprint + ":" + backup.Fingerprint);
        }

        /// <summary>把新快照提交到空槽或当前有效主档。旧档升级、备份恢复不得走 Save。</summary>
        public ProgressWrite Save(ref ProgressRead current, string json) => Commit(ref current, json, false);

        /// <summary>
        /// 仅在确认后，将当前旧档或已验证备份原样升级/恢复为现行存储封装；不接受替代载荷。
        /// 旧档原始字节先归档；损坏原件、未知版本备份不会在替换中丢失。失败后可重试。
        /// </summary>
        public ProgressWrite Restore(ref ProgressRead current) => Commit(ref current, current?.Json, true);

        private ProgressWrite Commit(ref ProgressRead current, string json, bool restore)
        {
            if (current == null) return ProgressWrite.Blocked;
            bool repair = current.Status == ProgressStatus.Backup || current.IsLegacy;
            if (repair != restore || (!repair && current.Status != ProgressStatus.Ready && current.Status != ProgressStatus.Missing))
                return ProgressWrite.Blocked;

            var bytes = _format.Encode(json);
            if (bytes == null) return ProgressWrite.Invalid;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                // 独占句柄随进程释放，遗留空锁文件不表示上次仍在运行。
                using var gate = new FileStream(FilePath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
                var actual = Inspect();
                if (actual.Status != current.Status || actual.Fingerprint != current.Fingerprint)
                    return ProgressWrite.Changed;

                bool fromBackup = actual.Status == ProgressStatus.Backup;
                if (fromBackup)
                {
                    var primary = ReadFile(FilePath);
                    if (primary.Status != ProgressStatus.Missing && primary.Status != ProgressStatus.Damaged)
                        return ProgressWrite.Blocked;
                }
                else if (actual.Status == ProgressStatus.Ready)
                {
                    if (PrepareBackupForReplacement() != ProgressWrite.Saved) return ProgressWrite.Blocked;
                }

                if (actual.IsLegacy) PreserveFile(fromBackup ? BackupPath : FilePath, LegacyMarker);
                var staged = FilePath + ".tmp";
                Stage(staged, bytes);
                var next = new ProgressRead(ProgressStatus.Ready, ProgressFormat.Hash(bytes), json);
                // 提交点只有同目录移动或替换。绝不提升中断留下的暂存文件，也不先删旧档。
                if (actual.Status == ProgressStatus.Missing) File.Move(staged, FilePath);
                else if (fromBackup && ReadFile(FilePath).Status == ProgressStatus.Missing) File.Move(staged, FilePath);
                else
                {
                    // 从备份恢复时把坏主档另存；.bak 本身保持不动，不能拿它填 File.Replace 的备份槽。
                    string previous = fromBackup ? FilePath + DamagedMarker + Guid.NewGuid().ToString("N") : BackupPath;
                    File.Replace(staged, FilePath, previous);
                }
                current = next;
                return ProgressWrite.Saved;
            }
            catch (Exception e) when (FileError(e)) { return ProgressWrite.Unavailable; }
        }

        /// <summary>轮换前保留不可比较或被替换的旧备份；只有当前有效备份允许随新主档正常换代。</summary>
        private ProgressWrite PrepareBackupForReplacement()
        {
            var backup = ReadFile(BackupPath);
            switch (backup.Status)
            {
                case ProgressStatus.Missing:
                case ProgressStatus.Ready when !backup.IsLegacy:
                    return ProgressWrite.Saved;
                case ProgressStatus.Ready:
                    PreserveFile(BackupPath, LegacyMarker);
                    return ProgressWrite.Saved;
                case ProgressStatus.Damaged:
                    PreserveFile(BackupPath, DamagedMarker);
                    return ProgressWrite.Saved;
                case ProgressStatus.Incompatible:
                    PreserveFile(BackupPath, UnknownMarker);
                    return ProgressWrite.Saved;
                default:
                    return ProgressWrite.Blocked;
            }
        }

        /// <summary>列出保留的旧版、损坏和未知版本原件；不自动清理，也不把未知版本列为可恢复。</summary>
        public IReadOnlyList<ProgressArchive> ListArchives()
        {
            var result = new List<ProgressArchive>();
            try
            {
                var dir = Path.GetDirectoryName(FilePath);
                var prefix = Path.GetFileName(FilePath);
                if (!Directory.Exists(dir)) return result;
                foreach (var path in Directory.EnumerateFiles(dir, prefix + ".*"))
                {
                    var name = Path.GetFileName(path);
                    if (name.EndsWith(".tmp", StringComparison.Ordinal)) continue;
                    ProgressArchiveKind kind;
                    if (name.StartsWith(prefix + LegacyMarker, StringComparison.Ordinal)) kind = ProgressArchiveKind.Legacy;
                    else if (name.StartsWith(prefix + DamagedMarker, StringComparison.Ordinal)) kind = ProgressArchiveKind.Damaged;
                    else if (name.StartsWith(prefix + UnknownMarker, StringComparison.Ordinal)) kind = ProgressArchiveKind.Incompatible;
                    else continue;
                    result.Add(new ProgressArchive(name, kind, _format.Decode(File.ReadAllBytes(path))));
                }
                result.Sort((a, b) =>
                {
                    int byKind = a.Kind.CompareTo(b.Kind);
                    return byKind != 0 ? byKind : string.CompareOrdinal(a.Id, b.Id);
                });
            }
            catch (Exception e) when (FileError(e)) { return new List<ProgressArchive>(); }
            return result;
        }

        /// <summary>
        /// 仅在主备皆坏（或空槽）且用户明确选择可恢复旧档后调用。不覆盖有效主档、备份或未知版本。
        /// 原损坏文件转存归档，再以当前封装提交所选旧快照；返回值与 Save / Restore 共用。
        /// </summary>
        public ProgressWrite RestoreArchive(ref ProgressRead current, string archiveId)
        {
            if (current == null || (current.Status != ProgressStatus.Damaged && current.Status != ProgressStatus.Missing))
                return ProgressWrite.Blocked;
            ProgressArchive selected = null;
            foreach (var archive in ListArchives())
            {
                if (archive.Id == archiveId) { selected = archive; break; }
            }
            if (selected == null || !selected.CanRestore) return ProgressWrite.Invalid;
            var bytes = _format.Encode(selected.Content.Json);
            if (bytes == null) return ProgressWrite.Invalid;
            try
            {
                using var gate = new FileStream(FilePath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
                var actual = Inspect();
                if (actual.Status != current.Status || actual.Fingerprint != current.Fingerprint)
                    return ProgressWrite.Changed;
                var primary = ReadFile(FilePath);
                if (primary.Status != ProgressStatus.Missing && primary.Status != ProgressStatus.Damaged)
                    return ProgressWrite.Blocked;
                var backup = ReadFile(BackupPath);
                if (backup.Status == ProgressStatus.Damaged) PreserveFile(BackupPath, DamagedMarker);
                else if (backup.Status == ProgressStatus.Unavailable) return ProgressWrite.Blocked;

                var staged = FilePath + ".tmp";
                Stage(staged, bytes);
                var next = new ProgressRead(ProgressStatus.Ready, ProgressFormat.Hash(bytes), selected.Content.Json);
                if (primary.Status == ProgressStatus.Missing) File.Move(staged, FilePath);
                else File.Replace(staged, FilePath, FilePath + DamagedMarker + Guid.NewGuid().ToString("N"));
                current = next;
                return ProgressWrite.Saved;
            }
            catch (Exception e) when (FileError(e)) { return ProgressWrite.Unavailable; }
        }

        private void PreserveFile(string source, string marker)
        {
            // 内容寻址，重试复用同一归档，先落盘原件再原子晋位。归档不覆盖不同字节。
            var original = File.ReadAllBytes(source);
            var digest = ProgressFormat.Hash(original);
            var archive = FilePath + marker + digest.Replace('/', '_').Replace('+', '-').TrimEnd('=');
            if (File.Exists(archive))
            {
                if (ProgressFormat.Hash(File.ReadAllBytes(archive)) != digest) throw new IOException("Archive mismatch");
                return;
            }
            Stage(archive + ".tmp", original);
            File.Move(archive + ".tmp", archive);
        }

        private static void Stage(string path, byte[] bytes)
        {
            using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        private static bool FileError(Exception e) => e is IOException || e is UnauthorizedAccessException ||
            e is System.Security.SecurityException || e is NotSupportedException;
    }
}
