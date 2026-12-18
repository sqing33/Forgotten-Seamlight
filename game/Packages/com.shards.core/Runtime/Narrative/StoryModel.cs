using System;
using System.Collections.Generic;
using Shards.Core.Difficulty;
using Shards.Core.Run;

namespace Shards.Core.Narrative
{
    /// <summary>单层原型、两层样局与五层完整旅程。旧存档里的 0/1 含义保持不变。</summary>
    public enum StoryRunMode
    {
        Prototype = 0,
        CrossingSample = 1,
        FullJourney = 2,
    }

    public enum StoryRoomKind
    {
        Start = 0,
        Combat = 1,
        Rest = 2,
        Boss = 3,
    }

    /// <summary>一次观察是进房、清房，还是 RunState 已结算。</summary>
    public enum StoryObservation
    {
        Entered = 0,
        Cleared = 1,
        Victory = 2,
        Defeat = 3,
        Abandoned = 4,
    }

    public enum StoryCueKind
    {
        Opening = 0,
        Event = 1,
        Clue = 2,
        PrototypeReturn = 3,
        SampleReturn = 4,
        Camp = 5,
        Witness = 6,
        Ending = 7,
    }

    public enum StoryRunResult
    {
        None = 0,
        PrototypeReturned = 1,
        SampleReturned = 2,
        Failed = 3,
        Abandoned = 4,
        JourneyCompleted = 5,
    }

    /// <summary>由事件模块在真实成交后报告的旁证；它不决定支付、奖励或主线。</summary>
    public enum StoryWitness
    {
        InkBackReflection = 0,
    }

    public sealed class StorySnapshot
    {
        public StorySnapshot(int layer, int step, StoryRoomKind room, string worldId, StoryObservation observation, string bossId = null)
        {
            if (layer < 1 || step < 0 || string.IsNullOrEmpty(worldId)) throw new ArgumentException("剧情快照缺少层、房位或世界。");
            Layer = layer;
            Step = step;
            Room = room;
            WorldId = worldId;
            Observation = observation;
            BossId = bossId;
        }

        public int Layer { get; }
        public int Step { get; }
        public StoryRoomKind Room { get; }
        public string WorldId { get; }
        public StoryObservation Observation { get; }
        /// <summary>Boss 房实际带入的首领节点 id（run.json bossCandidates[].enemy）；非 Boss 房为空。</summary>
        public string BossId { get; }
    }

    /// <summary>只映射已经存在的 RunState；不读奖励候选，也不改变任何局状态。</summary>
    public static class StorySnapshotMapper
    {
        public static StorySnapshot FromRun(RunState run)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            RoomPlan room = run.CurrentRoom;
            if (room == null) throw new InvalidOperationException("开局的 RunState 尚无当前房间。");
            StoryObservation observation;
            if (run.Phase == RunPhase.InRoom) observation = StoryObservation.Entered;
            else if (run.Phase == RunPhase.RoomCleared) observation = StoryObservation.Cleared;
            else if (run.Outcome == RunOutcome.Victory) observation = StoryObservation.Victory;
            else if (run.Outcome == RunOutcome.Death) observation = StoryObservation.Defeat;
            else observation = StoryObservation.Abandoned;
            var kind = room.Function == RoomFunction.Start ? StoryRoomKind.Start
                : room.Function == RoomFunction.Rest ? StoryRoomKind.Rest
                : room.Function == RoomFunction.Boss ? StoryRoomKind.Boss : StoryRoomKind.Combat;
            string bossId = null;
            if (kind == StoryRoomKind.Boss && room.Encounter?.Waves != null)
            {
                for (int w = 0; w < room.Encounter.Waves.Count && bossId == null; w++)
                {
                    var enemies = room.Encounter.Waves[w]?.Enemies;
                    if (enemies == null) continue;
                    for (int e = 0; e < enemies.Count; e++)
                    {
                        if (!string.IsNullOrEmpty(enemies[e]?.EnemyId)) { bossId = enemies[e].EnemyId; break; }
                    }
                }
            }
            return new StorySnapshot(room.Layer, room.Step, kind, room.WorldId, observation, bossId);
        }
    }

    public sealed class StoryCue
    {
        internal StoryCue(string id, string key, string text, StoryCueKind kind, int attempt)
        {
            Id = id; Key = key; Text = text; Kind = kind; Attempt = attempt;
        }
        public string Id { get; }
        public string Key { get; }
        public string Text { get; }
        public StoryCueKind Kind { get; }
        public int Attempt { get; }
    }

    public sealed class StoryArchiveEntry
    {
        internal StoryArchiveEntry(string key, string text)
        {
            Key = key; Text = text;
        }
        public string Key { get; }
        public string Text { get; }
    }
}
