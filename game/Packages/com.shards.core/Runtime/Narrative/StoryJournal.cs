using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Newtonsoft.Json;
using Shards.Core.Data;

namespace Shards.Core.Narrative
{
    /// <summary>
    /// 独立叙事记录。只用清单里的房间快照推进，不结算、不发奖、不调用商店。
    /// Save 的结果由整合存档持有；每条文本的可见性也随它一起恢复。
    /// </summary>
    public sealed class StoryJournal
    {
        private readonly StoryCatalog _catalog;
        private StoryData _data;

        public StoryJournal(StoryCatalog catalog)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _data = new StoryData();
        }

        public static StoryJournal Load(IContentSource source, string language = "zh-Hans")
        {
            return new StoryJournal(StoryCatalog.Load(source, language));
        }

        public int Attempts { get { return _data.Attempts; } }
        public StoryRunResult LastResult { get { return _data.LastResult; } }
        public bool HasActiveRun { get { return _data.Run != null; } }
        public bool IsRunEnded { get { return _data.Run != null && _data.Run.Ended; } }
        public StoryRunResult ActiveResult { get { return _data.Run == null ? StoryRunResult.None : _data.Run.Result; } }
        public StoryRunMode ActiveMode { get { return _data.Run == null ? StoryRunMode.Prototype : _data.Run.Mode; } }
        public ulong Seed { get { return _data.Run == null ? 0UL : _data.Run.Seed; } }

        public IReadOnlyList<StoryCue> Pending
        {
            get
            {
                var list = new List<StoryCue>();
                if (_data.Run == null) return list.AsReadOnly();
                for (int i = 0; i < _data.Run.Pending.Count; i++)
                {
                    PendingData p = _data.Run.Pending[i];
                    list.Add(new StoryCue(p.Id, p.Key, _catalog.Get(p.Key), p.Kind, _data.Run.Attempt));
                }
                return list.AsReadOnly();
            }
        }

        /// <summary>跨局已见目录按首见顺序保存，不存次数。</summary>
        public IReadOnlyList<StoryArchiveEntry> Archive
        {
            get
            {
                var list = new List<StoryArchiveEntry>();
                for (int i = 0; i < _data.SeenKeys.Count; i++)
                {
                    string key = _data.SeenKeys[i];
                    list.Add(new StoryArchiveEntry(key, _catalog.Get(key)));
                }
                return list.AsReadOnly();
            }
        }

        /// <summary>是否已经见过完整尾声（五层结局）。</summary>
        public bool HasEnding
        {
            get
            {
                for (int i = 0; i < StoryKeys.Ending.Length; i++)
                    if (!_data.SeenKeys.Contains(StoryKeys.Ending[i])) return false;
                return true;
            }
        }

        /// <summary>按尾声顺序取已见结局段落，供回看与重看结局使用；不改动任何状态。</summary>
        public IReadOnlyList<StoryArchiveEntry> Ending
        {
            get
            {
                var list = new List<StoryArchiveEntry>();
                for (int i = 0; i < StoryKeys.Ending.Length; i++)
                {
                    string key = StoryKeys.Ending[i];
                    if (_data.SeenKeys.Contains(key)) list.Add(new StoryArchiveEntry(key, _catalog.Get(key)));
                }
                return list.AsReadOnly();
            }
        }

        /// <summary>新局只开一次开场；未结束的局必须由实际失败/放弃先收口，或读档接续。</summary>
        public StoryCue BeginRun(StoryRunMode mode, ulong seed)
        {
            EnsureMode(mode);
            if (_data.Run != null && !_data.Run.Ended)
                throw new InvalidOperationException("已有一局尚未收尾，不能把读档或保存退出当作新局。");
            _data.Attempts++;
            string key = ChooseOpening(mode);
            var run = new RunData { Mode = mode, Seed = seed, Attempt = _data.Attempts, OpeningKey = key };
            _data.Run = run;
            return Append("open", key, StoryCueKind.Opening, run, null);
        }

        /// <summary>进房、清房、领奖或死亡后均可调用；同一房态重复观察不会再发台词。</summary>
        public IReadOnlyList<StoryCue> Observe(StorySnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (_data.Run == null) throw new InvalidOperationException("尚未开始或接续一局。");
            RunData run = _data.Run;
            var added = new List<StoryCue>();
            if (run.Ended) return added.AsReadOnly();

            bool allowedLayer = run.Mode == StoryRunMode.Prototype ? snapshot.Layer == 1
                : run.Mode == StoryRunMode.CrossingSample ? snapshot.Layer == 1 || snapshot.Layer == 2
                : snapshot.Layer >= 1 && snapshot.Layer <= StoryKeys.FinalLayer;
            if (!allowedLayer) return added.AsReadOnly();
            if (run.Mode == StoryRunMode.FullJourney && snapshot.Layer > run.DeepestLayer) run.DeepestLayer = snapshot.Layer;

            if (snapshot.Observation == StoryObservation.Defeat)
            {
                EndRun(run, StoryRunResult.Failed, snapshot.Layer);
                return added.AsReadOnly();
            }
            if (snapshot.Observation == StoryObservation.Abandoned)
            {
                EndRun(run, StoryRunResult.Abandoned, snapshot.Layer);
                return added.AsReadOnly();
            }

            if (snapshot.Observation == StoryObservation.Victory)
            {
                if (snapshot.Room == StoryRoomKind.Boss) CompleteBoss(run, snapshot.Layer, added);
                return added.AsReadOnly();
            }

            if (snapshot.Room == StoryRoomKind.Boss && snapshot.Step == 8 && snapshot.Observation == StoryObservation.Cleared)
            {
                CompleteBoss(run, snapshot.Layer, added);
                return added.AsReadOnly();
            }

            if (snapshot.Layer == 1 && snapshot.Step == 0)
                Append("field.rice", "story.field.rice", StoryCueKind.Event, run, added);

            if (run.Mode == StoryRunMode.FullJourney)
            {
                ObserveFullJourney(run, snapshot, added);
                return added.AsReadOnly();
            }
            if (run.Mode == StoryRunMode.CrossingSample && snapshot.Layer == 2)
            {
                if (snapshot.Step == 0)
                    Append("layer2.entry", "story.crossing.yard", StoryCueKind.Event, run, added);
                if (snapshot.WorldId == "world.ink" && !run.SawInk)
                {
                    Append("ink.ferry", "story.ink.ferry", StoryCueKind.Event, run, added);
                    Append("ink.door", "story.ink.door", StoryCueKind.Event, run, added);
                    run.SawInk = true;
                }
                if (snapshot.Step == 7)
                    Append("ink.well", "story.ink.well", StoryCueKind.Event, run, added);
                if (snapshot.Step == 8 && snapshot.Room == StoryRoomKind.Boss && snapshot.Observation == StoryObservation.Entered)
                    Append("ink.before", "story.ink.before", StoryCueKind.Event, run, added);
            }
            else if (run.Mode == StoryRunMode.CrossingSample && snapshot.Layer == 1)
            {
                if (snapshot.Step == 7)
                    Append("field.knock", "story.field.knock", StoryCueKind.Event, run, added);
                if (snapshot.Step == 8 && snapshot.Room == StoryRoomKind.Boss && snapshot.Observation == StoryObservation.Entered)
                    Append("field.before", "story.field.before", StoryCueKind.Event, run, added);
            }
            else if (run.Mode == StoryRunMode.Prototype && snapshot.Layer == 1)
            {
                if (snapshot.Step == 7)
                    Append("field.knock", "story.field.knock", StoryCueKind.Event, run, added);
                if (snapshot.Step == 8 && snapshot.Room == StoryRoomKind.Boss && snapshot.Observation == StoryObservation.Entered)
                    Append("field.before", "story.field.before", StoryCueKind.Event, run, added);
            }
            return added.AsReadOnly();
        }

        /// <summary>
        /// 五层完整旅程的必经触发：只按层号、房位与房间功能推进，不读随机世界。
        /// 这样玩家拒绝所有支线、无论本层被抽到哪个画风，都按顺序读到五章。
        /// </summary>
        private void ObserveFullJourney(RunData run, StorySnapshot snapshot, List<StoryCue> added)
        {
            int layer = snapshot.Layer;
            if (snapshot.Step == 0)
            {
                if (layer == 2)
                {
                    Append("layer2.entry", "story.crossing.yard", StoryCueKind.Event, run, added);
                    Append("ink.ferry", "story.ink.ferry", StoryCueKind.Event, run, added);
                    Append("ink.door", "story.ink.door", StoryCueKind.Event, run, added);
                }
                else if (layer == 3) Append("paper.start", "story.paper.start", StoryCueKind.Event, run, added);
                else if (layer == 4) Append("glass.start", "story.glass.start", StoryCueKind.Event, run, added);
                else if (layer == 5) Append("pixel.start", "story.pixel.start", StoryCueKind.Event, run, added);
            }
            if (snapshot.Step == 7)
            {
                if (layer == 1) Append("field.knock", "story.field.knock", StoryCueKind.Event, run, added);
                else if (layer == 2) Append("ink.well", "story.ink.well", StoryCueKind.Event, run, added);
                else if (layer == 3) Append("paper.rest", "story.paper.rest", StoryCueKind.Event, run, added);
                else if (layer == 4) Append("glass.rest", "story.glass.rest", StoryCueKind.Event, run, added);
                else if (layer == 5) Append("pixel.rest", "story.pixel.rest", StoryCueKind.Event, run, added);
            }
            if (snapshot.Step == 8 && snapshot.Room == StoryRoomKind.Boss && snapshot.Observation == StoryObservation.Entered)
            {
                if (layer == 1) Append("field.before", "story.field.before", StoryCueKind.Event, run, added);
                else if (layer == 2) Append("ink.before", "story.ink.before", StoryCueKind.Event, run, added);
                else if (layer == 3) Append("paper.before", "story.paper.before", StoryCueKind.Event, run, added);
                else if (layer == 4) Append("glass.before", "story.glass.before", StoryCueKind.Event, run, added);
                else if (layer == 5) Append("pixel.before", "story.pixel.before", StoryCueKind.Event, run, added);
            }
        }

        /// <summary>播放完成或跳过都移除排队项；已见项只增不删，仍可回看。</summary>
        public bool Dismiss(string cueId)
        {
            if (string.IsNullOrEmpty(cueId) || _data.Run == null) return false;
            List<PendingData> pending = _data.Run.Pending;
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].Id != cueId) continue;
                pending.RemoveAt(i);
                return true;
            }
            return false;
        }

        /// <summary>支线旁证单独登记，只允许在本次已真正见到水墨后记录，不参与结论的发放条件。</summary>
        public StoryCue RecordWitness(StoryWitness witness)
        {
            RunData run = _data.Run;
            if (run == null || run.Ended || run.Mode != StoryRunMode.CrossingSample || !run.SawInk)
                return null;
            string key;
            if (witness == StoryWitness.InkBackReflection) key = "story.ink.witness";
            else throw new ArgumentOutOfRangeException(nameof(witness));
            string id = "witness." + witness;
            if (run.Witnesses.Contains(witness)) return null;
            run.Witnesses.Add(witness);
            return Append(id, key, StoryCueKind.Witness, run, null);
        }

        /// <summary>只在真正返回营地时调用。保存退出或仍在结算界面不触发；一世只迎接一次。</summary>
        public StoryCue VisitCamp()
        {
            RunData run = _data.Run;
            if (run == null || !run.Ended || run.CampEmitted) return null;
            string key;
            if (run.Mode == StoryRunMode.FullJourney)
            {
                if (run.Result == StoryRunResult.JourneyCompleted) key = "story.camp.journey";
                else if (run.Result == StoryRunResult.Abandoned) key = "story.camp.turnback";
                else if (run.DeepestLayer >= StoryKeys.FinalLayer) key = "story.camp.rift";
                else key = run.DeepestLayer >= 2 ? "story.camp.ink" : "story.camp.field";
            }
            else if (run.Result == StoryRunResult.PrototypeReturned) key = "story.camp.prototype";
            else if (run.Result == StoryRunResult.SampleReturned) key = "story.camp.sample";
            else if (run.Result == StoryRunResult.Abandoned) key = "story.camp.turnback";
            else key = run.SawInk ? "story.camp.ink" : "story.camp.field";
            run.CampEmitted = true;
            return Append("camp", key, StoryCueKind.Camp, run, null);
        }

        public string ExportState()
        {
            return JsonConvert.SerializeObject(_data, Formatting.None);
        }

        /// <summary>整份替换。格式错误或键不在叙事表里会报错，保留原记录。</summary>
        public void ImportState(string json)
        {
            if (string.IsNullOrEmpty(json)) throw new ArgumentException("叙事存档为空。", nameof(json));
            StoryData loaded = JsonConvert.DeserializeObject<StoryData>(json);
            Validate(loaded);
            // v1 只有单层/两层叙事；读到旧档后在内存里升级为 v2，下一次保存写回新版本。
            if (loaded.Version == 1) loaded.Version = 2;
            _data = loaded;
        }

        private void CompleteBoss(RunData run, int layer, List<StoryCue> added)
        {
            if (run.Mode == StoryRunMode.Prototype)
            {
                if (layer != 1) return;
                Append("field.after.clue", "story.clue.crack", StoryCueKind.Clue, run, added);
                Append("prototype.return", "story.prototype.return", StoryCueKind.PrototypeReturn, run, added);
                EndRun(run, StoryRunResult.PrototypeReturned, 1);
            }
            else if (run.Mode == StoryRunMode.FullJourney)
            {
                CompleteFullJourney(run, layer, added);
            }
            else if (layer == 1)
            {
                Append("field.after.clue", "story.clue.crack", StoryCueKind.Clue, run, added);
            }
            else if (layer == 2)
            {
                Append("ink.after.clue", "story.clue.link", StoryCueKind.Clue, run, added);
                Append("sample.return", "story.sample.return", StoryCueKind.SampleReturn, run, added);
                EndRun(run, StoryRunResult.SampleReturned, 2);
            }
        }

        private void CompleteFullJourney(RunData run, int layer, List<StoryCue> added)
        {
            if (layer == 1)
            {
                Append("field.after.clue", "story.clue.crack", StoryCueKind.Clue, run, added);
                Append("field.continue", "story.field.continue", StoryCueKind.Event, run, added);
            }
            else if (layer == 2)
            {
                Append("ink.after.clue", "story.clue.link", StoryCueKind.Clue, run, added);
                Append("ink.continue", "story.ink.continue", StoryCueKind.Event, run, added);
            }
            else if (layer == 3)
            {
                Append("paper.after.clue", "story.clue.path", StoryCueKind.Clue, run, added);
            }
            else if (layer == 4)
            {
                Append("glass.after.clue", "story.clue.cost", StoryCueKind.Clue, run, added);
                Append("glass.end", "story.glass.end", StoryCueKind.Event, run, added);
            }
            else if (layer == StoryKeys.FinalLayer)
            {
                // 末层首领清空才发放裂源线索与尾声；只发一次，不产生第六层。
                Append("rift.after.clue", "story.clue.rift", StoryCueKind.Clue, run, added);
                Append("ending.untie", "story.ending.untie", StoryCueKind.Ending, run, added);
                Append("ending.stitch", "story.ending.stitch", StoryCueKind.Ending, run, added);
                Append("ending.knock", "story.ending.knock", StoryCueKind.Ending, run, added);
                Append("ending.road", "story.ending.road", StoryCueKind.Ending, run, added);
                EndRun(run, StoryRunResult.JourneyCompleted, StoryKeys.FinalLayer);
            }
        }

        private void EndRun(RunData run, StoryRunResult result, int layer)
        {
            if (run.Ended) return;
            run.Ended = true;
            run.Result = result;
            _data.LastResult = result;
            _data.LastReachedLayer = layer;
        }

        private StoryCue Append(string id, string key, StoryCueKind kind, RunData run, List<StoryCue> added)
        {
            if (run.Triggered.Contains(id)) return null;
            run.Triggered.Add(id);
            if (!_data.SeenKeys.Contains(key)) _data.SeenKeys.Add(key);
            run.Pending.Add(new PendingData { Id = id, Key = key, Kind = kind });
            var cue = new StoryCue(id, key, _catalog.Get(key), kind, run.Attempt);
            if (added != null) added.Add(cue);
            return cue;
        }

        private string ChooseOpening(StoryRunMode mode)
        {
            if (_data.Attempts == 1)
                return mode == StoryRunMode.FullJourney ? "story.open.journey" : "story.open.first";
            if (_data.LastResult == StoryRunResult.JourneyCompleted)
                return mode == StoryRunMode.FullJourney ? "story.open.revisit" : "story.open.turnback";
            if (_data.LastResult == StoryRunResult.SampleReturned)
                return mode == StoryRunMode.CrossingSample ? "story.open.loop"
                    : mode == StoryRunMode.FullJourney ? "story.open.field" : "story.open.turnback";
            if (_data.LastResult == StoryRunResult.PrototypeReturned)
                return mode == StoryRunMode.CrossingSample || mode == StoryRunMode.FullJourney ? "story.open.field" : "story.open.trail";
            if (_data.LastResult == StoryRunResult.Failed && mode == StoryRunMode.FullJourney && _data.LastReachedLayer >= StoryKeys.FinalLayer)
                return "story.open.rift";
            if (_data.LastResult == StoryRunResult.Failed && mode == StoryRunMode.CrossingSample && _data.LastReachedLayer >= 2)
                return "story.open.ink";
            if (_data.LastResult == StoryRunResult.Failed && mode == StoryRunMode.FullJourney && _data.LastReachedLayer >= 2)
                return "story.open.ink";
            return "story.open.turnback";
        }

        private static void EnsureMode(StoryRunMode mode)
        {
            if (mode != StoryRunMode.Prototype && mode != StoryRunMode.CrossingSample && mode != StoryRunMode.FullJourney)
                throw new ArgumentOutOfRangeException(nameof(mode));
        }

        private void Validate(StoryData data)
        {
            if (data == null || (data.Version != 1 && data.Version != 2)) throw new InvalidOperationException("未知的叙事存档版本。");
            bool legacy = data.Version == 1;
            if (data.Attempts < 0) throw new InvalidOperationException("叙事尝试次数无效。");
            if (!Enum.IsDefined(typeof(StoryRunResult), data.LastResult)) throw new InvalidOperationException("叙事结果无效。");
            if (legacy && (data.LastResult == StoryRunResult.JourneyCompleted || data.LastReachedLayer > 2))
                throw new InvalidOperationException("旧版叙事存档超出单层与两层范围。");
            if (data.LastReachedLayer < 0 || data.LastReachedLayer > StoryKeys.FinalLayer)
                throw new InvalidOperationException("叙事层数超出当前范围。");
            if (data.SeenKeys == null) throw new InvalidOperationException("叙事已见目录缺失。");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < data.SeenKeys.Count; i++)
                if (!seen.Add(data.SeenKeys[i]) || !_catalog.Has(data.SeenKeys[i]))
                    throw new InvalidOperationException("叙事已见目录有重复或未知键。");
            RunData run = data.Run;
            if (run == null) return;
            if (legacy && (run.Mode != StoryRunMode.Prototype && run.Mode != StoryRunMode.CrossingSample))
                throw new InvalidOperationException("旧版叙事存档不能声明五层模式。");
            EnsureMode(run.Mode);
            if (legacy && (run.Result == StoryRunResult.JourneyCompleted || run.DeepestLayer != 0))
                throw new InvalidOperationException("旧版叙事存档不能声明五层结果。");
            if (run.Attempt < 1 || run.Attempt > data.Attempts || !_catalog.Has(run.OpeningKey))
                throw new InvalidOperationException("叙事局号或开场无效。");
            if (run.Triggered == null || run.Pending == null || run.Witnesses == null)
                throw new InvalidOperationException("叙事局进度缺失。");
            if (!Enum.IsDefined(typeof(StoryRunResult), run.Result)) throw new InvalidOperationException("叙事局结果无效。");
            int maxLayer = run.Mode == StoryRunMode.FullJourney ? StoryKeys.FinalLayer : run.Mode == StoryRunMode.CrossingSample ? 2 : 1;
            if (run.DeepestLayer < 0 || run.DeepestLayer > maxLayer)
                throw new InvalidOperationException("叙事局到达层数超出范围。");
            if (run.Result == StoryRunResult.JourneyCompleted && run.Mode != StoryRunMode.FullJourney)
                throw new InvalidOperationException("只有五层完整旅程可以记录结局。");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < run.Triggered.Count; i++)
                if (!ids.Add(run.Triggered[i])) throw new InvalidOperationException("叙事触发号重复。");
            var pending = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < run.Pending.Count; i++)
            {
                PendingData p = run.Pending[i];
                if (p == null || !pending.Add(p.Id) || !ids.Contains(p.Id) || !_catalog.Has(p.Key) || !seen.Contains(p.Key) ||
                    !Enum.IsDefined(typeof(StoryCueKind), p.Kind))
                    throw new InvalidOperationException("叙事排队项与触发记录不一致。");
            }
            for (int i = 0; i < run.Witnesses.Count; i++)
                if (!Enum.IsDefined(typeof(StoryWitness), run.Witnesses[i]))
                    throw new InvalidOperationException("叙事旁证无效。");
            if (run.Ended && run.Result == StoryRunResult.None || !run.Ended && run.Result != StoryRunResult.None)
                throw new InvalidOperationException("叙事局的结束标记与结果不一致。");
            if (run.CampEmitted && !run.Ended) throw new InvalidOperationException("尚未回到营地，不能记营地迎接。");
        }

        [JsonObject(MemberSerialization.OptIn)]
        private sealed class StoryData
        {
            [JsonProperty("version")] public int Version { get; set; } = 2;
            [JsonProperty("attempts")] public int Attempts { get; set; }
            [JsonProperty("lastResult")] public StoryRunResult LastResult { get; set; }
            [JsonProperty("lastReachedLayer")] public int LastReachedLayer { get; set; }
            [JsonProperty("seenKeys")] public List<string> SeenKeys { get; set; } = new List<string>();
            [JsonProperty("run")] public RunData Run { get; set; }
        }

        [JsonObject(MemberSerialization.OptIn)]
        private sealed class RunData
        {
            [JsonProperty("mode")] public StoryRunMode Mode { get; set; }
            [JsonProperty("seed")] public ulong Seed { get; set; }
            [JsonProperty("attempt")] public int Attempt { get; set; }
            [JsonProperty("openingKey")] public string OpeningKey { get; set; }
            [JsonProperty("triggered")] public List<string> Triggered { get; set; } = new List<string>();
            [JsonProperty("pending")] public List<PendingData> Pending { get; set; } = new List<PendingData>();
            [JsonProperty("witnesses")] public List<StoryWitness> Witnesses { get; set; } = new List<StoryWitness>();
            [JsonProperty("sawInk")] public bool SawInk { get; set; }
            [JsonProperty("deepestLayer")] public int DeepestLayer { get; set; }
            [JsonProperty("ended")] public bool Ended { get; set; }
            [JsonProperty("result")] public StoryRunResult Result { get; set; }
            [JsonProperty("campEmitted")] public bool CampEmitted { get; set; }
        }

        [JsonObject(MemberSerialization.OptIn)]
        private sealed class PendingData
        {
            [JsonProperty("id")] public string Id { get; set; }
            [JsonProperty("key")] public string Key { get; set; }
            [JsonProperty("kind")] public StoryCueKind Kind { get; set; }
        }
    }
}
