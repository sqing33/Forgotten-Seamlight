using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;

namespace Shards.Core.Run
{
    /// <summary>一局进行到哪一步。</summary>
    public enum RunPhase
    {
        /// <summary>玩家在一个还没清空的房间里(有敌人的房间,从进门到清房)。</summary>
        InRoom = 0,

        /// <summary>当前房间已清空(或本来就没有敌人):奖励可以领取,门已经生成,等玩家选门。</summary>
        RoomCleared = 1,

        /// <summary>这一局已经结束。</summary>
        Ended = 2,
    }

    /// <summary>一局是怎么结束的。</summary>
    public enum RunOutcome
    {
        /// <summary>还没有结束。</summary>
        None = 0,

        /// <summary>通关:击败了最后一层的 Boss。</summary>
        Victory = 1,

        /// <summary>玩家死亡。</summary>
        Death = 2,

        /// <summary>玩家放弃了本局。</summary>
        Abandoned = 3,
    }

    /// <summary>
    /// 一局的状态(D13):玩家在哪个房间、眼前有哪些门、清房奖励领到哪一步。
    /// <para>游戏层的流程这样用它:</para>
    /// <list type="number">
    /// <item><see cref="Start(ContentDatabase, RunRandom, PlayerBuild)"/> 开局:玩家在起始房间,<see cref="Doors"/> 里是通向第一个战斗房间的那扇门。</item>
    /// <item>玩家走进一扇门:<see cref="EnterDoor"/>,得到要搭建的房间的 <see cref="RoomPlan"/>(模板、类别、敌人编组)。</item>
    /// <item>房间的最后一波敌人被击败:<see cref="CompleteRoom"/>。此时生成清房奖励 <see cref="Reward"/> 和下一次的门 <see cref="Doors"/>。</item>
    /// <item>玩家领奖(<see cref="RewardOffer"/> 上的操作)、选门,回到第 2 步。没有敌人的房间(休整)进门后立即处于"已清空"。</item>
    /// <item>Boss 房间清空后这一局以通关结束。</item>
    /// </list>
    /// 门在清房的那一刻按当时的战力生成:之后才领取的奖励不会改变已经生成的门。
    /// </summary>
    public sealed class RunState
    {
        private static readonly RoomPlan[] NoDoors = new RoomPlan[0];

        private readonly List<RoomPlan> _history = new List<RoomPlan>();
        private readonly List<IReadOnlyList<RoomPlan>> _doorHistory = new List<IReadOnlyList<RoomPlan>>();
        private IReadOnlyList<RoomPlan> _doors = NoDoors;

        private RunState(ContentDatabase content, RunRandom random, PlayerBuild build)
        {
            Content = content;
            Random = random;
            Build = build;
        }

        /// <summary>内容数据。</summary>
        public ContentDatabase Content { get; }

        /// <summary>这一局的随机源。战斗内随机用它的 <see cref="RunRandom.Combat"/>。</summary>
        public RunRandom Random { get; }

        /// <summary>这一局的种子。结算界面显示它。</summary>
        public ulong Seed
        {
            get { return Random.Seed; }
        }

        /// <summary>玩家的构筑。</summary>
        public PlayerBuild Build { get; }

        public RunPhase Phase { get; private set; }

        /// <summary>这一局的结局;还没结束时为 None。</summary>
        public RunOutcome Outcome { get; private set; }

        public bool IsEnded
        {
            get { return Phase == RunPhase.Ended; }
        }

        /// <summary>玩家所在的房间。</summary>
        public RoomPlan CurrentRoom { get; private set; }

        /// <summary>玩家进过的全部房间,按先后,最后一个是当前房间。</summary>
        public IReadOnlyList<RoomPlan> History
        {
            get { return _history; }
        }

        /// <summary>
        /// 眼前的门:每扇门就是它通向的房间的计划。只有 <see cref="RunPhase.RoomCleared"/> 时才有,其余时候为空。
        /// </summary>
        public IReadOnlyList<RoomPlan> Doors
        {
            get { return _doors; }
        }

        /// <summary>每一次提供过的门,按先后(第 i 项是离开第 i 个房间时提供的门)。用于记录和复现比对。</summary>
        public IReadOnlyList<IReadOnlyList<RoomPlan>> DoorHistory
        {
            get { return _doorHistory; }
        }

        /// <summary>
        /// 当前房间的清房奖励;当前房间没有奖励(起始、休整、Boss)或还没清空时为 null。
        /// 玩家带着没领完的奖励(<see cref="RewardOffer.HasUnclaimed"/>)走向门时,游戏层提醒一次;进门即视为放弃。
        /// </summary>
        public RewardOffer Reward { get; private set; }

        /// <summary>这一层到目前为止有没有提供过精英门。</summary>
        public bool EliteDoorOffered { get; private set; }

        /// <summary>包括当前房间在内,已经连续经过了几个与当前房间同一视角档位的房间。</summary>
        public int ViewModeStreak
        {
            get
            {
                int streak = 0;
                for (int i = _history.Count - 1; i >= 0 && _history[i].ViewMode == CurrentRoom.ViewMode; i--)
                {
                    streak++;
                }

                return streak;
            }
        }

        /// <summary>玩家当前的战力评分。</summary>
        public float PowerScore
        {
            get { return Difficulty.PowerScore.Evaluate(Build); }
        }

        /// <summary>开始一局。</summary>
        /// <param name="content">已通过启动校验的内容数据。</param>
        /// <param name="random">这一局的随机源(决定种子)。</param>
        /// <param name="build">玩家的构筑。</param>
        public static RunState Start(ContentDatabase content, RunRandom random, PlayerBuild build)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            if (random == null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            if (build == null)
            {
                throw new ArgumentNullException(nameof(build));
            }

            if (!ReferenceEquals(build.Content, content))
            {
                throw new ArgumentException("构筑使用的内容数据和这一局的不是同一份。", nameof(build));
            }

            var run = new RunState(content, random, build);
            run.Enter(RunPlanner.PlanStart(content, random, 1, 0, run.PowerScore));
            return run;
        }

        /// <summary>开始一局,用给定的种子。</summary>
        public static RunState Start(ContentDatabase content, ulong seed, PlayerBuild build)
        {
            return Start(content, new RunRandom(seed), build);
        }

        /// <summary>
        /// 当前房间的最后一波敌人被击败:生成清房奖励和下一次的门。Boss 房间清空即通关。
        /// 门按此刻的战力生成;这个房间的奖励此时还没领,不计入。
        /// </summary>
        public void CompleteRoom()
        {
            if (Phase != RunPhase.InRoom)
            {
                throw new InvalidOperationException(Phase == RunPhase.Ended ? "这一局已经结束。" : "当前房间已经清空了。");
            }

            RoomPlan room = CurrentRoom;
            if (room.Function == RoomFunction.Boss)
            {
                // 第一阶段:击败唯一的 Boss 即通关。
                End(RunOutcome.Victory);
                return;
            }

            if (room.Reward != RewardCategory.None)
            {
                Reward = RewardGenerator.Generate(Build, room.Reward, room.RewardTier, room.Layer, room.Bonus,
                    Random.CreateStream(SeedPurposes.Rewards, room.RoomIndex, room.DoorIndex));
            }

            OpenDoors();
        }

        /// <summary>
        /// 玩家走进第 doorIndex 扇门:到达对应的房间,其余的门失效,不能返回。
        /// 当前房间没领完的奖励视为放弃;掉在房间里的武器不再保留。
        /// </summary>
        /// <returns>到达的房间的计划。</returns>
        public RoomPlan EnterDoor(int doorIndex)
        {
            if (Phase != RunPhase.RoomCleared)
            {
                throw new InvalidOperationException(Phase == RunPhase.Ended ? "这一局已经结束。" : "当前房间还没有清空,门还没有打开。");
            }

            if (doorIndex < 0 || doorIndex >= _doors.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(doorIndex), "没有第 " + doorIndex + " 扇门。");
            }

            RoomPlan next = _doors[doorIndex];
            if (Reward != null && Reward.HasUnclaimed)
            {
                Reward.Skip();
            }

            Build.LeaveRoom();
            Enter(next);
            return next;
        }

        private void Enter(RoomPlan room)
        {
            CurrentRoom = room;
            _history.Add(room);
            _doors = NoDoors;
            Reward = null;
            if (room.HasEnemies)
            {
                Phase = RunPhase.InRoom;
            }
            else
            {
                // 起始房间和休整房间没有敌人:进门就可以继续往前走。
                OpenDoors();
            }
        }

        private void OpenDoors()
        {
            var context = new DoorContext
            {
                Current = CurrentRoom,
                PlayerPower = PowerScore,
                ViewModeStreak = ViewModeStreak,
                EliteDoorOffered = EliteDoorOffered,
                PendingReward = Reward != null && Reward.IsChoice ? Reward.Category : RewardCategory.None,
                PendingPicks = Reward != null ? Reward.PicksAllowed : 0,
            };
            List<RoomPlan> doors = RunPlanner.PlanDoors(Content, Random, Build, context);
            for (int i = 0; i < doors.Count; i++)
            {
                EliteDoorOffered |= doors[i].Function == RoomFunction.Elite;
            }

            _doors = doors;
            _doorHistory.Add(doors);
            Phase = RunPhase.RoomCleared;
        }

        private void End(RunOutcome outcome)
        {
            Outcome = outcome;
            Phase = RunPhase.Ended;
            _doors = NoDoors;
        }
    }
}
