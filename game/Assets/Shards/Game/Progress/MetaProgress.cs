using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Difficulty;
using Shards.Core.Run;

namespace Shards.Game.Progress
{
    /// <summary>可解锁内容的种类(C03)。</summary>
    public enum UnlockKind
    {
        World = 0,
        Character = 1,
        Weapon = 2,
        Mod = 3,
        Relic = 4,
        Boon = 5,
        Skill = 6,
    }

    /// <summary>购买/领取解锁的结果。</summary>
    public enum UnlockPurchase
    {
        Bought = 0,
        AlreadyOwned = 1,
        Short = 2,
        Locked = 3,
        Blocked = 4,
        Invalid = 5,
    }

    /// <summary>升级永久天赋的结果。</summary>
    public enum TalentPurchase
    {
        Bought = 0,
        Maxed = 1,
        Short = 2,
        Blocked = 3,
        Invalid = 4,
    }

    /// <summary>永久天赋的效果类型。</summary>
    public enum TalentEffect
    {
        DirectDamage = 0,
        MaxHealth = 1,
        MoveSpeed = 2,
        DamageTakenReduction = 3,
        StartingRerolls = 4,
        StartingCoins = 5,
        Revive = 6,
    }

    /// <summary>图鉴条目的三种状态:未知 → 初见 → 发现。</summary>
    public enum CodexState
    {
        Unknown = 0,
        Seen = 1,
        Discovered = 2,
    }

    /// <summary>一项局外解锁的目录条目:名字、花费与条件。</summary>
    public sealed class MetaUnlockDef
    {
        public string Id { get; set; }
        public UnlockKind Kind { get; set; }
        public string TargetId { get; set; }
        public string NameKey { get; set; }
        public int Cost { get; set; }
        /// <summary>需要先达到的里程碑键;为空表示只用成长币解锁。</summary>
        public string RequiresMilestone { get; set; }
    }

    /// <summary>一项永久天赋的定义:等级上限、逐级花费与效果。</summary>
    public sealed class TalentDef
    {
        public string Id { get; set; }
        public string NameKey { get; set; }
        public string DescKey { get; set; }
        public int MaxLevel { get; set; }
        public int[] Costs { get; set; }
        public TalentEffect Effect { get; set; }
        /// <summary>每级直接增幅(百分比)或每级数量。</summary>
        public int PerLevel { get; set; }
    }

    /// <summary>已结算天赋合计后的运行期效果。</summary>
    public struct TalentEffects
    {
        public int DirectDamagePercent;
        public int MaxHealthPercent;
        public int MoveSpeedPercent;
        public int DamageTakenReductionPercent;
        public int StartingRerolls;
        public int StartingCoins;
        public int ReviveCharges;

        /// <summary>直接伤害与生命增幅合计(百分比),规格上限 20。</summary>
        public int TotalDirectPercent => DirectDamagePercent + MaxHealthPercent;
    }

    /// <summary>历史里一把武器的最终形态。</summary>
    public sealed class HistoryWeapon
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("quality")] public string Quality { get; set; }
        [JsonProperty("mods")] public List<string> Mods { get; set; } = new List<string>();
    }

    /// <summary>历史里一项加成与等级。</summary>
    public sealed class HistoryBoon
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("level")] public int Level { get; set; }
    }

    /// <summary>历史里一项共鸣。</summary>
    public sealed class HistoryResonance
    {
        [JsonProperty("tag")] public string Tag { get; set; }
        [JsonProperty("tier")] public int Tier { get; set; }
        [JsonProperty("count")] public int Count { get; set; }
    }

    /// <summary>最近局历史里的最终构筑摘要。</summary>
    public sealed class HistoryBuild
    {
        [JsonProperty("weapons")] public List<HistoryWeapon> Weapons { get; set; } = new List<HistoryWeapon>();
        [JsonProperty("reserveMods")] public List<string> ReserveMods { get; set; } = new List<string>();
        [JsonProperty("relics")] public List<string> Relics { get; set; } = new List<string>();
        [JsonProperty("boons")] public List<HistoryBoon> Boons { get; set; } = new List<HistoryBoon>();
        [JsonProperty("skills")] public List<string> Skills { get; set; } = new List<string>();
        [JsonProperty("resonances")] public List<HistoryResonance> Resonances { get; set; } = new List<HistoryResonance>();
    }

    /// <summary>最近局历史的一条摘要(C04):角色、结果、层房、时间、构筑、难度、版本、种子。</summary>
    public sealed class RunHistoryEntry
    {
        [JsonProperty("runId")] public string RunId { get; set; }
        [JsonProperty("outcome")] public string Outcome { get; set; }
        [JsonProperty("character")] public string CharacterId { get; set; }
        [JsonProperty("layer")] public int Layer { get; set; }
        [JsonProperty("totalLayers")] public int TotalLayers { get; set; }
        [JsonProperty("rooms")] public int RoomsReached { get; set; }
        [JsonProperty("roomsCleared")] public int RoomsCleared { get; set; }
        [JsonProperty("elapsed")] public float ElapsedSeconds { get; set; }
        [JsonProperty("kills")] public int Kills { get; set; }
        [JsonProperty("fixedDifficulty")] public bool FixedDifficulty { get; set; }
        [JsonProperty("version")] public string Version { get; set; }
        [JsonProperty("seed")] public ulong Seed { get; set; }
        [JsonProperty("build")] public HistoryBuild Build { get; set; }

        [JsonIgnore] public string SeedText => RunSeeds.Format(Seed);
    }

    /// <summary>
    /// 待处理结算(C02/C06):先把“本局结算”落盘为完整待处理记录(同时清掉可续玩断点),
    /// 再把同一份记录幂等入账。中途中断时重启只需完成同一笔结算,不会双发或丢掉。
    /// </summary>
    public sealed class PendingSettlement
    {
        [JsonProperty("runId")] public string RunId { get; set; }
        [JsonProperty("outcome")] public string Outcome { get; set; }
        [JsonProperty("coins")] public int Coins { get; set; }
        [JsonProperty("history")] public RunHistoryEntry History { get; set; }
        [JsonProperty("seen")] public List<string> Seen { get; set; } = new List<string>();
        [JsonProperty("discovered")] public List<string> Discovered { get; set; } = new List<string>();
        [JsonProperty("combinations")] public List<string> Combinations { get; set; } = new List<string>();
        [JsonProperty("milestones")] public List<string> Milestones { get; set; } = new List<string>();
    }

    /// <summary>一局结算的局外成长币来源明细:到达层、到达房、精英、首领、高难房。</summary>
    public sealed class SettlementBreakdown
    {
        public RunOutcome Outcome { get; set; }
        public int Layer { get; set; }
        public int RoomsReached { get; set; }
        public int ElitesCleared { get; set; }
        public int BossesCleared { get; set; }
        public int HardRoomsEntered { get; set; }
        public int LayerCoins { get; set; }
        public int RoomCoins { get; set; }
        public int EliteCoins { get; set; }
        public int BossCoins { get; set; }
        public int HardCoins { get; set; }
        public int Total => LayerCoins + RoomCoins + EliteCoins + BossCoins + HardCoins;
        public bool Abandoned => Outcome == RunOutcome.Abandoned;
    }

    /// <summary>结算写入结果。</summary>
    public sealed class SettlementResult
    {
        public ProgressWrite Write { get; set; }
        public bool Completed { get; set; }
        public bool AlreadySettled { get; set; }
    }

    /// <summary>图鉴里的一条。</summary>
    public sealed class CodexEntry
    {
        public string Id { get; set; }
        public string NameKey { get; set; }
        public CodexState State { get; set; }
    }

    /// <summary>图鉴的一个分类。</summary>
    public sealed class CodexCategory
    {
        public string Key { get; set; }
        public string TitleKey { get; set; }
        public List<CodexEntry> Entries { get; set; } = new List<CodexEntry>();
        public int Total => Entries.Count;
        public int SeenCount { get; set; }
        public int DiscoveredCount { get; set; }
        public int UnknownCount { get; set; }
    }

    /// <summary>图鉴总览。</summary>
    public sealed class CodexSummary
    {
        public List<CodexCategory> Categories { get; set; } = new List<CodexCategory>();
        public int Total { get; set; }
        public int SeenCount { get; set; }
        public int DiscoveredCount { get; set; }
    }
}
