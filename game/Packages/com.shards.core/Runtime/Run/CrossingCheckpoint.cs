using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Trading;
using Shards.Core.Weapons;

namespace Shards.Core.Run
{
    /// <summary>两层样局与五层完整旅程的纯规则断点。它只描述规则状态，不负责文件或 Unity 生命周期。</summary>
    [JsonObject(MemberSerialization.OptIn)]
    public sealed class CrossingCheckpoint
    {
        /// <summary>完整旅程按 route.maxLayers(5) 与每层最多 7 常规位算出的房间总数上限。</summary>
        public const int MaxFullJourneyRooms = 50;

        [JsonProperty(Required = Required.Always)] public string RunId { get; private set; }
        [JsonProperty(Required = Required.Always)] public ulong Seed { get; private set; }
        [JsonProperty(Required = Required.Always)] public int RoomIndex { get; private set; }
        [JsonProperty(Required = Required.Always)] public bool IsCrossing { get; private set; }
        // 以下两项为可选扩展：旧样局断点缺少时按 false 读取，不拒载。
        [JsonProperty] public bool IsFullJourney { get; private set; }
        [JsonProperty] public bool FixedDifficulty { get; private set; }
        [JsonProperty] public List<string> LockedWorlds { get; private set; }
        [JsonProperty(Required = Required.Always)] public RunPhase Phase { get; private set; }
        [JsonProperty(Required = Required.Always)] public RunOutcome Outcome { get; private set; }
        [JsonProperty(Required = Required.Always)] public List<RoomPlan> History { get; private set; }
        [JsonProperty(Required = Required.Always)] public List<RoomPlan> Doors { get; private set; }
        [JsonProperty(Required = Required.Always)] public List<List<RoomPlan>> DoorHistory { get; private set; }
        [JsonProperty(Required = Required.AllowNull)] public RewardSnapshot Reward { get; private set; }
        [JsonProperty(Required = Required.Always)] public BuildSnapshot Build { get; private set; }
        [JsonProperty(Required = Required.Always)] public int RoomsCleared { get; private set; }
        [JsonProperty(Required = Required.Always)] public float ElapsedSeconds { get; private set; }
        [JsonProperty(Required = Required.Always)] public int Kills { get; private set; }
        [JsonProperty(Required = Required.Always)] public bool EliteDoorOffered { get; private set; }
        [JsonProperty(Required = Required.Always)] public bool RestPointUsed { get; private set; }
        [JsonProperty(Required = Required.Always)] public RngState CombatRandom { get; private set; }
        // 以下两项为可选扩展：旧断点缺少时保持默认，不拒载。
        [JsonProperty] public string StoryState { get; private set; }
        [JsonProperty] public TradeLedger Trade { get; private set; }
        // WP-05 可选扩展：旧断点缺少时按 0 读取，不拒载。
        [JsonProperty] public int RevivesLeft { get; private set; }
        [JsonProperty] public int RevivesUsed { get; private set; }
        // WP-13 可选扩展：旧断点缺少时按空读取（按默认角色骑士处理），不拒载。
        [JsonProperty] public string CharacterId { get; private set; }

        public static CrossingCheckpoint Capture(RunState run, string runId, string storyState = null, TradeLedger trade = null, string characterId = null)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            if (string.IsNullOrWhiteSpace(runId)) throw new ArgumentException("局号不能为空。", nameof(runId));
            if (!run.UsesCheckpoint) throw new InvalidOperationException("CrossingCheckpoint 只能捕获两层样局或五层完整旅程。");
            if (run.IsEnded) throw new InvalidOperationException("已结束的局不能捕获继续战斗的断点。");
            if (run.CurrentRoom == null) throw new InvalidOperationException("当前房间尚未建立。");
            if (run.Build.Weapons.Count != 2)
                throw new InvalidOperationException("续玩断点必须保持两把固定武器。");

            var checkpoint = new CrossingCheckpoint
            {
                RunId = runId,
                Seed = run.Seed,
                RoomIndex = run.CurrentRoom.RoomIndex,
                IsCrossing = run.IsCrossing,
                IsFullJourney = run.IsFullJourney,
                FixedDifficulty = run.FixedDifficulty,
                LockedWorlds = run.LockedWorlds == null || run.LockedWorlds.Count == 0 ? null : new List<string>(run.LockedWorlds),
                Phase = run.Phase,
                Outcome = run.Outcome,
                History = new List<RoomPlan>(run.History),
                Doors = new List<RoomPlan>(run.Doors),
                DoorHistory = CopyDoorHistory(run.DoorHistory),
                Reward = CaptureReward(run.Reward),
                Build = CaptureBuild(run.Build),
                RoomsCleared = run.RoomsCleared,
                ElapsedSeconds = run.ElapsedSeconds,
                Kills = run.Kills,
                EliteDoorOffered = run.EliteDoorOffered,
                RestPointUsed = !run.CanUseRestPoint && run.CurrentRoom.Function == RoomFunction.Rest,
                CombatRandom = run.Random.Combat.State,
                StoryState = storyState,
                Trade = trade,
                RevivesLeft = run.RevivesLeft,
                RevivesUsed = run.RevivesUsed,
                CharacterId = characterId,
            };
            return checkpoint;
        }

        /// <summary>保持房间、构筑与奖励快照不变，只刷新随断点一起保存的叙事字符串与已扣复活次数。</summary>
        public CrossingCheckpoint WithStoryState(string storyState, TradeLedger trade = null, int? revivesLeft = null, int? revivesUsed = null)
        {
            return new CrossingCheckpoint
            {
                RunId = RunId,
                Seed = Seed,
                RoomIndex = RoomIndex,
                IsCrossing = IsCrossing,
                IsFullJourney = IsFullJourney,
                FixedDifficulty = FixedDifficulty,
                LockedWorlds = LockedWorlds == null ? null : new List<string>(LockedWorlds),
                Phase = Phase,
                Outcome = Outcome,
                History = History == null ? null : new List<RoomPlan>(History),
                Doors = Doors == null ? null : new List<RoomPlan>(Doors),
                DoorHistory = DoorHistory == null ? null : new List<List<RoomPlan>>(DoorHistory),
                Reward = Reward,
                Build = Build,
                RoomsCleared = RoomsCleared,
                ElapsedSeconds = ElapsedSeconds,
                Kills = Kills,
                EliteDoorOffered = EliteDoorOffered,
                RestPointUsed = RestPointUsed,
                CombatRandom = CombatRandom,
                StoryState = storyState,
                Trade = trade ?? Trade,
                RevivesLeft = revivesLeft ?? RevivesLeft,
                RevivesUsed = revivesUsed ?? RevivesUsed,
                CharacterId = CharacterId,
            };
        }

        public RunState Restore(ContentDatabase content, PlayerBuild freshBuild)
        {
            ValidateEnvelope(content, freshBuild);
            RunState run = IsFullJourney
                ? RunState.StartJourney(content, Seed, freshBuild, FixedDifficulty, LockedWorlds)
                : RunState.StartCrossing(content, Seed, freshBuild);
            RestoreBuild(content, freshBuild);
            RewardOffer reward = RestoreReward(content, freshBuild, Reward);
            var history = History ?? throw new InvalidOperationException("快照缺少房间历史。");
            var doors = Doors ?? throw new InvalidOperationException("快照缺少当前门。");
            var doorHistory = new List<IReadOnlyList<RoomPlan>>();
            if (DoorHistory == null) throw new InvalidOperationException("快照缺少门历史。");
            for (int i = 0; i < DoorHistory.Count; i++) doorHistory.Add(DoorHistory[i]);

            if (RoomIndex != history[history.Count - 1].RoomIndex)
                throw new InvalidOperationException("快照的当前房间索引与历史不一致。");
            run.RestoreCheckpointState(history, doorHistory, doors, reward, Phase, Outcome, RoomsCleared,
                ElapsedSeconds, Kills, EliteDoorOffered, RestPointUsed, Build.EnemiesAlive, CombatRandom,
                RevivesLeft, RevivesUsed);

            if (Reward != null && Reward.PendingCandidateIndex >= 0)
            {
                if (reward == null) throw new InvalidOperationException("快照记录了待决定奖励，但奖励本身缺失。");
                AcquireResult result = reward.Take(Reward.PendingCandidateIndex);
                if (result.Status != AcquireStatus.NeedsDecision)
                    throw new InvalidOperationException("快照中的待决定奖励无法恢复为待决定状态。");
            }

            return run;
        }

        private void ValidateEnvelope(ContentDatabase content, PlayerBuild freshBuild)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            if (freshBuild == null) throw new ArgumentNullException(nameof(freshBuild));
            if (IsCrossing == IsFullJourney) throw new InvalidOperationException("快照必须且只能是两层样局或五层完整旅程。");
            if (Phase == RunPhase.Ended) throw new InvalidOperationException("已结束的局没有可恢复的战斗断点。");
            if (RevivesLeft < 0 || RevivesUsed < 0) throw new InvalidOperationException("快照的复活次数无效。");
            if (string.IsNullOrEmpty(RunId)) throw new InvalidOperationException("快照缺少局号。");
            if (Doors == null || DoorHistory == null) throw new InvalidOperationException("快照路线不完整。");
            if (Build == null) throw new InvalidOperationException("快照缺少构筑。");
            if (!ReferenceEquals(freshBuild.Content, content)) throw new ArgumentException("新构筑使用的内容数据不是恢复内容。", nameof(freshBuild));
            if (content.Run == null || content.Run.Rewards == null || content.Build == null || content.Difficulty == null)
                throw new InvalidOperationException("恢复需要完整的 run、build 和 difficulty 配置。");
            int maxRooms;
            if (IsCrossing)
            {
                RunState.ValidateCrossing(content);
                maxRooms = 18;
            }
            else
            {
                if (content.Run.Layers == null || content.Run.Layers.Count < 2)
                    throw new InvalidOperationException("完整旅程恢复需要至少两层的 run.json 编排。");
                maxRooms = RunState.TotalRoomsFor(content.Run);
                if (maxRooms <= 0 || maxRooms > MaxFullJourneyRooms) maxRooms = MaxFullJourneyRooms;
            }

            if (History == null || History.Count == 0 || History.Count > maxRooms) throw new InvalidOperationException("快照房间历史不完整。");
            if (RoomIndex < 0 || RoomIndex >= maxRooms) throw new InvalidOperationException("快照房间索引超出路线范围。");
            if (History[History.Count - 1].RoomIndex != RoomIndex) throw new InvalidOperationException("快照当前房间与历史不一致。");
            if (IsFullJourney)
            {
                int layers = content.Run.Layers.Count;
                RoomPlan current = History[History.Count - 1];
                if (current.Layer < 1 || current.Layer > layers)
                    throw new InvalidOperationException("快照所在层超出 run.json 的层数范围。");
                if (RoomIndex != History.Count - 1)
                    throw new InvalidOperationException("五层完整旅程的房间索引必须与历史连续一致。");
            }
        }

        private void RestoreBuild(ContentDatabase content, PlayerBuild build)
        {
            if (Build.Weapons == null || Build.Weapons.Count != 2 || build.Weapons.Count != 2)
                throw new InvalidOperationException("恢复要求两把固定武器。");
            build.EnemiesAlive = false;
            for (int i = 0; i < Build.Weapons.Count; i++)
            {
                WeaponSnapshot snapshot = Build.Weapons[i];
                if (snapshot == null) throw new InvalidOperationException("快照武器条目缺失。");
                WeaponDef weaponDef = content.Weapons.Get(snapshot.DefId);
                WeaponInstance weapon = build.Weapons.Slots[i];
                if (weapon == null || weapon.Def.Id != snapshot.DefId || weapon.Quality != snapshot.Quality)
                {
                    weapon = build.Weapons.Create(weaponDef, snapshot.Quality);
                    build.Weapons.RestoreSlot(i, weapon);
                }

                if (snapshot.Mods == null || snapshot.Mods.Count != weapon.ModSlotCount)
                    throw new InvalidOperationException("武器模组槽快照与内容配置不一致。");
                for (int slot = 0; slot < snapshot.Mods.Count; slot++)
                {
                    string modId = snapshot.Mods[slot];
                    if (modId == null) continue;
                    AcquireResult acquired = build.AcquireMod(content.Mods.Get(modId));
                    var mod = acquired.Item as ModInstance;
                    if (mod == null || build.Mods.Install(mod, weapon, slot) != ModChangeResult.Ok)
                        throw new InvalidOperationException("快照中的已装模组无法恢复。");
                }
                weapon.Gun?.Magazine.Restore(snapshot.MagazineRemaining, snapshot.ReloadWork);
            }
            if (Build.ModReserve == null) throw new InvalidOperationException("快照缺少模组储备。");
            for (int i = 0; i < Build.ModReserve.Count; i++) RequireSucceeded(build.AcquireMod(content.Mods.Get(Build.ModReserve[i])), "模组储备");
            if (Build.Relics == null || Build.Boons == null || Build.Skills == null || Build.Cooldowns == null)
                throw new InvalidOperationException("快照构筑数据不完整。");
            for (int i = 0; i < Build.Relics.Count; i++)
                RequireSucceeded(build.AcquireRelic(content.Relics.Get(Build.Relics[i])), "遗物");
            for (int i = 0; i < Build.Boons.Count; i++)
            {
                BoonSnapshot boon = Build.Boons[i];
                for (int level = 0; level < boon.Level; level++) RequireSucceeded(build.AcquireBoon(content.Boons.Get(boon.DefId)), "加成");
            }
            for (int i = 0; i < Build.Skills.Count; i++)
            {
                SkillSnapshot skill = Build.Skills[i];
                if (skill != null) build.Skills.Equip(content.Skills.Get(skill.DefId), i);
            }
            for (int i = 0; i < build.Weapons.Slots.Count; i++)
                if (build.Weapons.Slots[i] != null) build.Weapons.Slots[i].SyncDerived();
            build.Player.SetHealth(Build.Health);
            build.Weapons.RestoreHeld(Build.HeldIndex);
            for (int i = 0; i < Build.Cooldowns.Count; i++)
            {
                CooldownSnapshot cooldown = Build.Cooldowns[i];
                if (!build.Cooldowns.Contains(cooldown.Key)) throw new InvalidOperationException("快照冷却在当前配置中不存在: " + cooldown.Key);
                build.Cooldowns.Get(cooldown.Key).Restore(cooldown.CurrentDuration, cooldown.Remaining);
            }
            build.EnemiesAlive = Build.EnemiesAlive;
        }

        private static RewardOffer RestoreReward(ContentDatabase content, PlayerBuild build, RewardSnapshot snapshot)
        {
            if (snapshot == null) return null;
            if (snapshot.Candidates == null) throw new InvalidOperationException("快照奖励候选缺失。");
            var candidates = new List<RewardCandidate>();
            for (int i = 0; i < snapshot.Candidates.Count; i++)
            {
                CandidateSnapshot item = snapshot.Candidates[i];
                ContentDef def = content.Find(item.DefId);
                if (def == null || (!item.IsTaken && item.Kind != ItemKind.Weapon && !build.CanAcquire(def)))
                    throw new InvalidOperationException("快照奖励候选在当前配置中不存在或已不可获得: " + item.DefId);
                WeaponInstance weapon = item.Kind == ItemKind.Weapon
                    ? build.Weapons.Create(content.Weapons.Get(item.DefId), item.Rarity)
                    : null;
                var candidate = new RewardCandidate(def, item.Kind, item.Rarity, weapon) { IsTaken = item.IsTaken };
                candidates.Add(candidate);
            }
            return new RewardOffer(build, snapshot.Category, snapshot.RoomTier, snapshot.Floor, snapshot.Bonus,
                candidates, snapshot.PicksAllowed, snapshot.HealFraction, snapshot.IsHealClaimed, snapshot.IsSkipped);
        }

        private static RewardSnapshot CaptureReward(RewardOffer reward)
        {
            if (reward == null) return null;
            var snapshot = new RewardSnapshot
            {
                Category = reward.Category, RoomTier = reward.RoomTier, Floor = reward.Floor, Bonus = reward.Bonus,
                PicksAllowed = reward.PicksAllowed, HealFraction = reward.HealFraction,
                IsHealClaimed = reward.IsHealClaimed, IsSkipped = reward.IsSkipped, PendingCandidateIndex = -1,
                Candidates = new List<CandidateSnapshot>(),
            };
            PendingAcquisition pending = reward.Pending;
            for (int i = 0; i < reward.Candidates.Count; i++)
            {
                RewardCandidate candidate = reward.Candidates[i];
                snapshot.Candidates.Add(new CandidateSnapshot
                {
                    DefId = candidate.Def.Id, Kind = candidate.Kind, Rarity = candidate.Rarity, IsTaken = candidate.IsTaken,
                });
                if (pending != null && candidate.Def.Id == pending.Def.Id && !candidate.IsTaken)
                    snapshot.PendingCandidateIndex = i;
            }
            return snapshot;
        }

        private static BuildSnapshot CaptureBuild(PlayerBuild build)
        {
            var snapshot = new BuildSnapshot
            {
                Health = build.Player.Health, HeldIndex = build.Weapons.HeldIndex, EnemiesAlive = build.EnemiesAlive,
                Weapons = new List<WeaponSnapshot>(), ModReserve = new List<string>(), Relics = new List<string>(),
                Boons = new List<BoonSnapshot>(), Skills = new List<SkillSnapshot>(), Cooldowns = new List<CooldownSnapshot>(),
            };
            for (int i = 0; i < build.Weapons.Slots.Count; i++)
            {
                WeaponInstance weapon = build.Weapons.Slots[i];
                if (weapon == null) throw new InvalidOperationException("固定武器栏位不能为空。");
                var state = new WeaponSnapshot { DefId = weapon.Def.Id, Quality = weapon.Quality, Mods = new List<string>(), MagazineRemaining = weapon.Gun?.Magazine.Remaining ?? 0, ReloadWork = weapon.Gun?.Magazine.ReloadWork ?? 0 };
                for (int slot = 0; slot < weapon.ModSlotCount; slot++) state.Mods.Add(weapon.GetMod(slot)?.Def.Id);
                snapshot.Weapons.Add(state);
            }
            for (int i = 0; i < build.Mods.Reserve.Count; i++) snapshot.ModReserve.Add(build.Mods.Reserve[i].Def.Id);
            for (int i = 0; i < build.Relics.Items.Count; i++) snapshot.Relics.Add(build.Relics.Items[i].Def.Id);
            for (int i = 0; i < build.Boons.Items.Count; i++) snapshot.Boons.Add(new BoonSnapshot { DefId = build.Boons.Items[i].Def.Id, Level = build.Boons.Items[i].Level });
            for (int i = 0; i < build.Skills.Slots.Count; i++) snapshot.Skills.Add(build.Skills.Slots[i] == null ? null : new SkillSnapshot { DefId = build.Skills.Slots[i].Def.Id });
            for (int i = 0; i < build.Cooldowns.All.Count; i++)
            {
                Cooldown c = build.Cooldowns.All[i];
                snapshot.Cooldowns.Add(new CooldownSnapshot { Key = c.Key, CurrentDuration = c.CurrentDuration, Remaining = c.Remaining });
            }
            return snapshot;
        }

        private static List<List<RoomPlan>> CopyDoorHistory(IReadOnlyList<IReadOnlyList<RoomPlan>> source)
        {
            var copy = new List<List<RoomPlan>>();
            for (int i = 0; i < source.Count; i++) copy.Add(new List<RoomPlan>(source[i]));
            return copy;
        }

        private static void RequireSucceeded(AcquireResult result, string label)
        {
            if (!result.Succeeded) throw new InvalidOperationException("快照中的" + label + "无法恢复。");
        }

        public sealed class RewardSnapshot
        {
            [JsonProperty(Required = Required.Always)] public RewardCategory Category { get; set; }
            [JsonProperty(Required = Required.Always)] public RewardRoomTier RoomTier { get; set; }
            [JsonProperty(Required = Required.Always)] public int Floor { get; set; }
            [JsonProperty(Required = Required.Always)] public HardRewardBonus Bonus { get; set; }
            [JsonProperty(Required = Required.Always)] public int PicksAllowed { get; set; }
            [JsonProperty(Required = Required.Always)] public float HealFraction { get; set; }
            [JsonProperty(Required = Required.Always)] public bool IsHealClaimed { get; set; }
            [JsonProperty(Required = Required.Always)] public bool IsSkipped { get; set; }
            [JsonProperty(Required = Required.Always)] public int PendingCandidateIndex { get; set; }
            [JsonProperty(Required = Required.Always)] public List<CandidateSnapshot> Candidates { get; set; }
        }

        public sealed class CandidateSnapshot
        {
            [JsonProperty(Required = Required.Always)] public string DefId { get; set; }
            [JsonProperty(Required = Required.Always)] public ItemKind Kind { get; set; }
            [JsonProperty(Required = Required.Always)] public Rarity Rarity { get; set; }
            [JsonProperty(Required = Required.Always)] public bool IsTaken { get; set; }
        }

        public sealed class BuildSnapshot
        {
            [JsonProperty(Required = Required.Always)] public float Health { get; set; }
            [JsonProperty(Required = Required.Always)] public int HeldIndex { get; set; }
            [JsonProperty(Required = Required.Always)] public bool EnemiesAlive { get; set; }
            [JsonProperty(Required = Required.Always)] public List<WeaponSnapshot> Weapons { get; set; }
            [JsonProperty(Required = Required.Always)] public List<string> ModReserve { get; set; }
            [JsonProperty(Required = Required.Always)] public List<string> Relics { get; set; }
            [JsonProperty(Required = Required.Always)] public List<BoonSnapshot> Boons { get; set; }
            [JsonProperty(Required = Required.AllowNull)] public List<SkillSnapshot> Skills { get; set; }
            [JsonProperty(Required = Required.Always)] public List<CooldownSnapshot> Cooldowns { get; set; }
        }

        public sealed class WeaponSnapshot
        {
            [JsonProperty(Required = Required.Always)] public string DefId { get; set; }
            [JsonProperty(Required = Required.Always)] public Rarity Quality { get; set; }
            [JsonProperty(Required = Required.Always)] public List<string> Mods { get; set; }
            [JsonProperty(Required = Required.Always)] public int MagazineRemaining { get; set; }
            [JsonProperty(Required = Required.Always)] public double ReloadWork { get; set; }
        }

        public sealed class BoonSnapshot
        {
            [JsonProperty(Required = Required.Always)] public string DefId { get; set; }
            [JsonProperty(Required = Required.Always)] public int Level { get; set; }
        }

        public sealed class SkillSnapshot
        {
            [JsonProperty(Required = Required.Always)] public string DefId { get; set; }
        }

        public sealed class CooldownSnapshot
        {
            [JsonProperty(Required = Required.Always)] public string Key { get; set; }
            [JsonProperty(Required = Required.Always)] public float CurrentDuration { get; set; }
            [JsonProperty(Required = Required.Always)] public float Remaining { get; set; }
        }
    }
}
