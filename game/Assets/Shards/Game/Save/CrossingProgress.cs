using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Narrative;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Trading;
using Shards.Game.Progress;

namespace Shards.Game.Save
{
    /// <summary>整合层的统一进度文档。存储与版本保护交给 ProgressStore，这里只解释 schema=1 与旧版 version=1 的业务形状。</summary>
    public sealed class CrossingProgressDocument
    {
        [JsonProperty("schema")] public int Schema { get; set; } = CrossingProgress.BusinessSchema;
        [JsonProperty("profile")] public ProgressProfile Profile { get; set; } = new ProgressProfile();
        [JsonProperty("checkpoint")] public CrossingCheckpoint Checkpoint { get; set; }
    }

    /// <summary>局外档案：唯一结算去重与跨局叙事状态。商店与历史后续沿用同一对象扩展。</summary>
    public sealed class ProgressProfile
    {
        [JsonProperty("settledRuns")] public List<string> SettledRuns { get; set; } = new List<string>();
        [JsonProperty("lastOutcome")] public string LastOutcome { get; set; }
        [JsonProperty("storyState")] public string StoryState { get; set; }
    }

    /// <summary>
    /// 把两层样局断点、唯一结算记录和叙事状态作为同一份统一档案存取。打开时自动升级旧版存储封装，
    /// 但保存、恢复与归档恢复的结果都原样返回给界面处理；不改写未知版本或损坏原件。
    /// 所有校验只读：用一次性内存构筑验证断点，绝不入账、领取或改变场景。
    /// </summary>
    public sealed class CrossingProgress
    {
        public const int BusinessSchema = 1;
        public const string FileName = "progress.json";

        private readonly ProgressStore _files;
        private readonly ContentDatabase _content;
        private readonly StoryCatalog _storyCatalog;
        private ProgressRead _read;

        public CrossingProgress(string filePath)
            : this(filePath, null, null)
        {
        }

        public CrossingProgress(string filePath, ContentDatabase content, StoryCatalog storyCatalog = null)
        {
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("进度文件路径不能为空。", nameof(filePath));
            _content = content;
            _storyCatalog = storyCatalog;
            _files = new ProgressStore(filePath, Validate);
        }

        public ProgressRead Read => _read;
        public CrossingProgressDocument Document { get; private set; }
        public CrossingProgressDocument PeekDocument { get; private set; }
        public bool LegacyUpgradeFailed { get; private set; }
        public ProgressWrite LastRestoreWrite { get; private set; } = ProgressWrite.Saved;

        public ProgressRead Open()
        {
            LegacyUpgradeFailed = false;
            Document = PeekDocument = null;
            _read = _files.Load();
            if (_read.Status == ProgressStatus.Ready && _read.IsLegacy)
            {
                ProgressRead legacy = _read;
                ProgressWrite write = _files.Restore(ref _read);
                LastRestoreWrite = write;
                if (write != ProgressWrite.Saved)
                {
                    LegacyUpgradeFailed = true;
                    _read = legacy;
                    return _read;
                }
            }

            if (_read.Status == ProgressStatus.Ready)
            {
                if (!TryParse(_read.Json, out var document))
                {
                    LegacyUpgradeFailed = true;
                    return _read;
                }
                Document = document;
                PeekDocument = document;
            }
            else if (_read.Status == ProgressStatus.Backup && TryParse(_read.Json, out var backup))
            {
                PeekDocument = backup;
            }
            return _read;
        }

        public ProgressWrite Save(CrossingCheckpoint checkpoint, string storyState = null)
        {
            if (_read == null) return ProgressWrite.Blocked;
            ProgressProfile profile = CloneProfile(Document?.Profile);
            if (storyState != null) profile.StoryState = storyState;
            if (checkpoint != null && storyState != null) checkpoint = checkpoint.WithStoryState(storyState);
            CrossingProgressDocument next = Build(profile, checkpoint);
            ProgressWrite write = _files.Save(ref _read, Serialize(next));
            if (write == ProgressWrite.Saved)
            {
                Document = next;
                PeekDocument = next;
            }
            return write;
        }

        public ProgressWrite SaveSettled(string runId, RunOutcome outcome, string storyState = null)
        {
            if (_read == null) return ProgressWrite.Blocked;
            ProgressProfile profile = CloneProfile(Document?.Profile);
            if (!string.IsNullOrEmpty(runId) && !profile.SettledRuns.Contains(runId)) profile.SettledRuns.Add(runId);
            profile.LastOutcome = outcome.ToString();
            if (storyState != null) profile.StoryState = storyState;
            CrossingProgressDocument next = Build(profile, null);
            ProgressWrite write = _files.Save(ref _read, Serialize(next));
            if (write == ProgressWrite.Saved)
            {
                Document = next;
                PeekDocument = next;
            }
            return write;
        }

        /// <summary>显式升级旧档或确认恢复备份。</summary>
        public ProgressWrite Restore()
        {
            if (_read == null) return ProgressWrite.Blocked;
            ProgressWrite write = _files.Restore(ref _read);
            LastRestoreWrite = write;
            if (write == ProgressWrite.Saved && _read.Status == ProgressStatus.Ready)
            {
                if (TryParse(_read.Json, out var document))
                {
                    Document = document;
                    PeekDocument = document;
                }
            }
            return write;
        }

        public IReadOnlyList<ProgressArchive> ListArchives() => _files.ListArchives();

        public ProgressWrite RestoreArchive(string archiveId)
        {
            if (_read == null) return ProgressWrite.Blocked;
            ProgressWrite write = _files.RestoreArchive(ref _read, archiveId);
            if (write == ProgressWrite.Saved && _read.Status == ProgressStatus.Ready)
            {
                if (TryParse(_read.Json, out var document))
                {
                    Document = document;
                    PeekDocument = document;
                }
            }
            return write;
        }

        public bool TryPeekDocument(out CrossingProgressDocument document)
        {
            document = PeekDocument;
            return document != null;
        }

        private static CrossingProgressDocument Build(ProgressProfile profile, CrossingCheckpoint checkpoint)
        {
            return new CrossingProgressDocument { Schema = BusinessSchema, Profile = CloneProfile(profile), Checkpoint = checkpoint };
        }

        private static ProgressProfile CloneProfile(ProgressProfile source)
        {
            return new ProgressProfile
            {
                SettledRuns = source?.SettledRuns == null ? new List<string>() : new List<string>(source.SettledRuns),
                LastOutcome = source?.LastOutcome,
                StoryState = source?.StoryState,
            };
        }

        private static string Serialize(CrossingProgressDocument document)
        {
            return new JObject
            {
                ["schema"] = BusinessSchema,
                ["profile"] = JToken.FromObject(document.Profile ?? new ProgressProfile()),
                ["checkpoint"] = document.Checkpoint == null ? JValue.CreateNull() : JToken.FromObject(document.Checkpoint),
            }.ToString(Formatting.None);
        }

        private static bool TryParse(string json, out CrossingProgressDocument document)
        {
            document = null;
            try
            {
                JObject root = ParseObject(json);
                JToken schema = root["schema"];
                bool legacy = schema == null;
                if (schema != null && (!IsInteger(schema) || (int)schema != BusinessSchema)) return false;
                if (legacy && root["version"] != null && (!IsInteger(root["version"]) || (int)root["version"] != 1))
                    return false;
                JObject profileToken = root["profile"] as JObject;
                if (profileToken == null && !legacy) return false;
                var profile = profileToken == null ? new ProgressProfile() : (profileToken.ToObject<ProgressProfile>() ?? new ProgressProfile());
                if (profile.SettledRuns == null) profile.SettledRuns = new List<string>();
                CrossingCheckpoint checkpoint = null;
                JToken checkpointToken = root["checkpoint"];
                if (checkpointToken != null && checkpointToken.Type != JTokenType.Null)
                {
                    checkpoint = checkpointToken.ToObject<CrossingCheckpoint>();
                    if (checkpoint == null) return false;
                }
                document = new CrossingProgressDocument { Schema = BusinessSchema, Profile = profile, Checkpoint = checkpoint };
                return true;
            }
            catch (Exception exception) when (IsMalformed(exception))
            {
                return false;
            }
        }

        /// <summary>只做业务形状校验，不依赖内容库；供单独测试与存储层回调复用。</summary>
        public static ProgressCheck ValidateDocument(string json)
        {
            return ValidateShape(json, out _);
        }

        private ProgressCheck Validate(string json)
        {
            ProgressCheck shape = ValidateShape(json, out CrossingCheckpoint checkpoint);
            if (shape != ProgressCheck.Valid) return shape;
            if (checkpoint != null && !string.IsNullOrEmpty(checkpoint.StoryState) && _storyCatalog != null)
            {
                try
                {
                    var journal = new StoryJournal(_storyCatalog);
                    journal.ImportState(checkpoint.StoryState);
                }
                catch (Exception)
                {
                    return ProgressCheck.Invalid;
                }
            }
            JObject root;
            try { root = ParseObject(json); }
            catch (Exception exception) when (IsMalformed(exception)) { return ProgressCheck.Invalid; }
            JObject profileToken = root["profile"] as JObject;
            if (profileToken != null && profileToken["storyState"] != null && profileToken["storyState"].Type != JTokenType.Null)
            {
                if (profileToken["storyState"].Type != JTokenType.String) return ProgressCheck.Invalid;
                string storyState = profileToken.Value<string>("storyState");
                if (!string.IsNullOrEmpty(storyState) && _storyCatalog != null)
                {
                    try
                    {
                        var journal = new StoryJournal(_storyCatalog);
                        journal.ImportState(storyState);
                    }
                    catch (Exception)
                    {
                        return ProgressCheck.Invalid;
                    }
                }
            }
            if (checkpoint != null && _content != null)
            {
                try
                {
                    var context = new CombatContext(_content, CoreBehaviors.CreateRegistry(), new Rng(1UL), null);
                    var build = new PlayerBuild(context, context.CreatePlayer("progress-validate", 100f));
                    checkpoint.Restore(_content, build);
                }
                catch (Exception exception) when (IsValidationFailure(exception))
                {
                    return ProgressCheck.Invalid;
                }
                catch (Exception)
                {
                    return ProgressCheck.Incompatible;
                }
            }
            return ProgressCheck.Valid;
        }

        private static ProgressCheck ValidateShape(string json, out CrossingCheckpoint checkpoint)
        {
            checkpoint = null;
            try
            {
                JObject root = ParseObject(json);
                JToken schema = root["schema"];
                bool legacy = schema == null;
                if (legacy)
                {
                    JToken version = root["version"];
                    if (version == null || !IsInteger(version)) return ProgressCheck.Invalid;
                    long value = version.Value<long>();
                    if (value > 1) return ProgressCheck.Incompatible;
                    if (value != 1) return ProgressCheck.Invalid;
                }
                else
                {
                    if (!IsInteger(schema)) return ProgressCheck.Invalid;
                    long value = schema.Value<long>();
                    if (value > BusinessSchema) return ProgressCheck.Incompatible;
                    if (value != BusinessSchema) return ProgressCheck.Invalid;
                }

                JToken profileToken = root["profile"];
                if (profileToken != null && profileToken.Type != JTokenType.Object) return ProgressCheck.Invalid;
                if (!legacy && profileToken == null) return ProgressCheck.Invalid;
                if (profileToken is JObject profile)
                {
                    JToken settled = profile["settledRuns"];
                    if (settled != null && settled.Type != JTokenType.Null && settled.Type != JTokenType.Array)
                        return ProgressCheck.Invalid;
                    JToken outcome = profile["lastOutcome"];
                    if (outcome != null && outcome.Type != JTokenType.Null && outcome.Type != JTokenType.String)
                        return ProgressCheck.Invalid;
                    JToken story = profile["storyState"];
                    if (story != null && story.Type != JTokenType.Null && story.Type != JTokenType.String)
                        return ProgressCheck.Invalid;
                }
                JToken checkpointToken = root["checkpoint"];
                if (checkpointToken != null && checkpointToken.Type != JTokenType.Null)
                {
                    if (checkpointToken.Type != JTokenType.Object) return ProgressCheck.Invalid;
                    checkpoint = checkpointToken.ToObject<CrossingCheckpoint>();
                    if (checkpoint == null || !StructurallyValid(checkpoint)) return ProgressCheck.Invalid;
                }
                return ProgressCheck.Valid;
            }
            catch (Exception exception) when (IsMalformed(exception))
            {
                return ProgressCheck.Invalid;
            }
            catch (Exception)
            {
                return ProgressCheck.Incompatible;
            }
        }

        private static bool StructurallyValid(CrossingCheckpoint checkpoint)
        {
            if (checkpoint.IsCrossing == checkpoint.IsFullJourney || string.IsNullOrWhiteSpace(checkpoint.RunId)) return false;
            int maxRooms = checkpoint.IsCrossing ? 18 : CrossingCheckpoint.MaxFullJourneyRooms;
            if (checkpoint.RoomIndex < 0 || checkpoint.RoomIndex >= maxRooms || checkpoint.Phase == RunPhase.Ended) return false;
            if (checkpoint.History == null || checkpoint.History.Count == 0 || checkpoint.History.Count > maxRooms) return false;
            if (checkpoint.History[checkpoint.History.Count - 1].RoomIndex != checkpoint.RoomIndex) return false;
            if (checkpoint.Doors == null || checkpoint.DoorHistory == null || checkpoint.Build == null) return false;
            if (checkpoint.Build.Weapons == null || checkpoint.Build.Weapons.Count != 2) return false;
            if (checkpoint.Build.ModReserve == null || checkpoint.Build.Relics == null || checkpoint.Build.Boons == null
                || checkpoint.Build.Cooldowns == null) return false;
            if (checkpoint.Reward != null && checkpoint.Reward.Candidates == null) return false;
            if (checkpoint.Trade != null)
            {
                TradeLedger trade = checkpoint.Trade;
                if (trade.Coins < 0 || trade.Rerolls < 0) return false;
                if (trade.Income == null || trade.Sold == null || trade.Declined == null || trade.Redraws == null) return false;
            }
            return true;
        }

        private static JObject ParseObject(string json)
        {
            using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
            var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new JsonReaderException("Unexpected trailing content");
            return root;
        }

        private static bool IsInteger(JToken token)
        {
            return token.Type == JTokenType.Integer;
        }

        private static bool IsMalformed(Exception exception)
        {
            return exception is JsonException || exception is ArgumentException || exception is OverflowException || exception is FormatException;
        }

        private static bool IsValidationFailure(Exception exception)
        {
            return exception is JsonException || exception is ArgumentException || exception is InvalidOperationException
                || exception is KeyNotFoundException || exception is OverflowException || exception is FormatException
                || exception is IndexOutOfRangeException;
        }
    }
}
