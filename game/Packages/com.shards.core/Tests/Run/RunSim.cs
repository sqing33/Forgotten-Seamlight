using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Tests.Build;

namespace Shards.Core.Tests.Run
{
    /// <summary>模拟的玩家怎么领奖。</summary>
    internal enum RewardPolicy
    {
        /// <summary>随机选一个候选(需要替换时随机换掉一件)。</summary>
        Random = 0,

        /// <summary>选稀有度最高的候选。</summary>
        Best = 1,

        /// <summary>什么都不领。</summary>
        Skip = 2,
    }

    /// <summary>模拟的玩家怎么选门。</summary>
    internal enum DoorPolicy
    {
        /// <summary>随机选一扇。</summary>
        Random = 0,

        /// <summary>总是第一扇。</summary>
        First = 1,

        /// <summary>尽量选和当前房间同一视角档位的门(用来逼近"同一档位连续出现"的上限)。</summary>
        SameViewMode = 2,

        /// <summary>有高难门就进高难门,否则有精英门就进精英门。</summary>
        Hardest = 3,

        /// <summary>只进普通的战斗门。</summary>
        Safest = 4,
    }

    /// <summary>
    /// 不经过游戏层、直接在规则核心上模拟的一局:按给定的策略领奖、选门,把每一步看到的东西记下来。
    /// 选择只取决于策略自己的随机流(种子另给),所以同样的参数总是做出同样的选择序列。
    /// </summary>
    internal sealed class RunSim
    {
        private readonly Rng _choices;
        private readonly StringBuilder _trace = new StringBuilder();

        private RunSim(BuildHarness harness, RunState run, ulong choiceSeed)
        {
            Harness = harness;
            Run = run;
            _choices = new Rng(choiceSeed);
            PowerAtDoors = new List<float>();
            RecordDoors();
        }

        public BuildHarness Harness { get; }

        public RunState Run { get; }

        public PlayerBuild Build
        {
            get { return Harness.Build; }
        }

        /// <summary>每一次生成门时的战力(第 i 项是离开第 i 个房间时)。</summary>
        public List<float> PowerAtDoors { get; }

        /// <summary>这一局到目前为止看到的全部房间、门和奖励候选的文字记录。</summary>
        public string Trace
        {
            get { return _trace.ToString(); }
        }

        /// <summary>在战斗房间里每一步额外消耗多少次战斗随机流(用来验证生成结果不受它影响)。</summary>
        public int CombatDrawsPerRoom { get; set; }

        /// <summary>在每个有敌人的房间里、清房之前调用(用来在房间里真的打一架)。</summary>
        public Action<RunSim, RoomPlan> InRoom { get; set; }

        public static RunSim Start(ulong seed)
        {
            return Start(RunFixtures.Db(), seed, seed ^ 0x5EEDUL);
        }

        public static RunSim Start(ContentDatabase content, ulong seed, ulong choiceSeed)
        {
            // 一份全新的构筑:开局武器由 RunState.Start 按 run.json 发放。
            BuildHarness harness = RunFixtures.EmptyBuild(content);
            RunState run = RunState.Start(content, new RunRandom(seed), harness.Build);
            return new RunSim(harness, run, choiceSeed);
        }

        /// <summary>
        /// 和游戏里一样接线:战斗环境用这一局的战斗随机流(<see cref="RunRandom.Combat"/>),
        /// 所以暴击判定等战斗内随机会真的消耗它。
        /// </summary>
        public static RunSim StartWired(ContentDatabase content, ulong seed, ulong choiceSeed)
        {
            var random = new RunRandom(seed);
            var harness = new BuildHarness(content, CoreBehaviors.CreateRegistry(), random.Combat);
            harness.Combat.Damage.CritEnabled = true;
            RunState run = RunState.Start(content, random, harness.Build);
            return new RunSim(harness, run, choiceSeed);
        }

        /// <summary>选一扇门走进去;有敌人的房间随后清空。返回进入的房间。</summary>
        public RoomPlan Step(DoorPolicy doors)
        {
            Assert.AreEqual(RunPhase.RoomCleared, Run.Phase);
            RoomPlan room = Run.EnterDoor(ChooseDoor(doors));
            _trace.Append("ENTER ").Append(room).Append('\n');
            if (room.HasEnemies)
            {
                Assert.AreEqual(RunPhase.InRoom, Run.Phase);
                for (int i = 0; i < CombatDrawsPerRoom; i++)
                {
                    Run.Random.Combat.NextUInt();
                }

                if (InRoom != null)
                {
                    InRoom(this, room);
                }

                Run.CompleteRoom();
            }

            if (!Run.IsEnded)
            {
                RecordDoors();
            }

            return room;
        }

        /// <summary>按策略领取当前房间的奖励(没有奖励时什么都不做)。</summary>
        public void Claim(RewardPolicy policy)
        {
            RewardOffer offer = Run.Reward;
            if (offer == null || policy == RewardPolicy.Skip)
            {
                return;
            }

            if (!offer.IsChoice)
            {
                offer.ClaimHeal();
                return;
            }

            int guard = 0;
            while (offer.PicksRemaining > 0 && guard++ < 10)
            {
                int index = ChooseCandidate(offer, policy);
                if (index < 0)
                {
                    break;
                }

                AcquireResult result = offer.Take(index);
                if (result.Status == AcquireStatus.NeedsDecision)
                {
                    PendingAcquisition pending = offer.Pending;
                    if (pending.EmptySlots.Count > 0)
                    {
                        result = offer.ResolvePlaceInSlot(pending.EmptySlots[0].Weapon, pending.EmptySlots[0].Slot);
                    }
                    else
                    {
                        result = offer.ResolveReplace(pending.Candidates[_choices.NextInt(pending.Candidates.Count)]);
                    }

                    if (!result.Succeeded)
                    {
                        offer.CancelPending();
                        break;
                    }
                }
                else if (!result.Succeeded)
                {
                    break;
                }
            }
        }

        /// <summary>按策略一直打到这一局结束(通关)。</summary>
        public RunSim PlayToEnd(DoorPolicy doors, RewardPolicy rewards)
        {
            int guard = 0;
            while (!Run.IsEnded && guard++ < 100)
            {
                Claim(rewards);
                Step(doors);
            }

            Assert.IsTrue(Run.IsEnded, "一局应当在有限步内结束");
            return this;
        }

        private void RecordDoors()
        {
            PowerAtDoors.Add(Run.PowerScore);
            if (Run.Reward != null)
            {
                _trace.Append("  REWARD ").Append(Run.Reward.Category).Append(" x").Append(Run.Reward.PicksAllowed).Append(':');
                foreach (RewardCandidate candidate in Run.Reward.Candidates)
                {
                    _trace.Append(' ').Append(candidate.Def.Id).Append('/').Append(candidate.Rarity);
                }

                _trace.Append('\n');
            }

            for (int i = 0; i < Run.Doors.Count; i++)
            {
                _trace.Append("  DOOR ").Append(Run.Doors[i]).Append('\n');
            }
        }

        private int ChooseDoor(DoorPolicy policy)
        {
            IReadOnlyList<RoomPlan> doors = Run.Doors;
            switch (policy)
            {
                case DoorPolicy.First:
                    return 0;
                case DoorPolicy.SameViewMode:
                    for (int i = 0; i < doors.Count; i++)
                    {
                        if (doors[i].ViewMode == Run.CurrentRoom.ViewMode)
                        {
                            return i;
                        }
                    }

                    return 0;
                case DoorPolicy.Hardest:
                    for (int i = 0; i < doors.Count; i++)
                    {
                        if (doors[i].Function == RoomFunction.Hard)
                        {
                            return i;
                        }
                    }

                    for (int i = 0; i < doors.Count; i++)
                    {
                        if (doors[i].Function == RoomFunction.Elite)
                        {
                            return i;
                        }
                    }

                    return 0;
                case DoorPolicy.Safest:
                    for (int i = 0; i < doors.Count; i++)
                    {
                        if (doors[i].Function == RoomFunction.Combat)
                        {
                            return i;
                        }
                    }

                    return 0;
                default:
                    return _choices.NextInt(doors.Count);
            }
        }

        private int ChooseCandidate(RewardOffer offer, RewardPolicy policy)
        {
            var open = new List<int>();
            for (int i = 0; i < offer.Candidates.Count; i++)
            {
                if (!offer.Candidates[i].IsTaken)
                {
                    open.Add(i);
                }
            }

            if (open.Count == 0)
            {
                return -1;
            }

            if (policy == RewardPolicy.Best)
            {
                int best = open[0];
                for (int i = 1; i < open.Count; i++)
                {
                    if (offer.Candidates[open[i]].Rarity > offer.Candidates[best].Rarity)
                    {
                        best = open[i];
                    }
                }

                return best;
            }

            return open[_choices.NextInt(open.Count)];
        }
    }
}
