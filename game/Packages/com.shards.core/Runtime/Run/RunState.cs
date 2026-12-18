using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Weapons;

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
    /// 一局的状态(D13):玩家在哪个房间、眼前有哪些门、清房奖励领到哪一步,以及结算要用的统计。
    /// <para>游戏层的流程这样用它:</para>
    /// <list type="number">
    /// <item>新建战斗环境、玩家和一份全新的 <see cref="PlayerBuild"/>,调用 <see cref="Start(ContentDatabase, RunRandom, PlayerBuild)"/>:
    /// 玩家带着开局武器出现在起始房间,<see cref="Doors"/> 里是通向第一个战斗房间的那扇门。</item>
    /// <item>玩家走进一扇门:<see cref="EnterDoor"/>,得到要搭建的房间的 <see cref="RoomPlan"/>(模板、类别、敌人编组)。</item>
    /// <item>房间的最后一波敌人被击败:<see cref="CompleteRoom"/>。此时生成清房奖励 <see cref="Reward"/> 和下一次的门 <see cref="Doors"/>。</item>
    /// <item>玩家领奖(<see cref="RewardOffer"/> 上的操作)、选门,回到第 2 步。没有敌人的房间(休整)进门后立即处于"已清空"。</item>
    /// <item>末层 Boss 房间清空后这一局以通关结束;玩家死亡或放弃时以对应的结局结束。结束后 <see cref="Result"/> 是结算数据。</item>
    /// </list>
    /// 门在清房的那一刻按当时的战力生成:之后才领取的奖励不会改变已经生成的门。
    /// 每帧调用 <see cref="Tick"/> 累计用时;击败数和玩家死亡从战斗事件总线上得知。
    /// 敌人存活标记(<see cref="PlayerBuild.EnemiesAlive"/>)和清房事件仍由游戏层的房间流程维护。
    /// </summary>
    public sealed class RunState
    {
        private static readonly RoomPlan[] NoDoors = new RoomPlan[0];

        private readonly List<RoomPlan> _history = new List<RoomPlan>();
        private readonly List<IReadOnlyList<RoomPlan>> _doorHistory = new List<IReadOnlyList<RoomPlan>>();
        private IReadOnlyList<RoomPlan> _doors = NoDoors;
        private bool _restPointUsed;

        private RunState(ContentDatabase content, RunRandom random, PlayerBuild build, bool isCrossing, bool isFullJourney, bool fixedDifficulty, IReadOnlyList<string> lockedWorlds)
        {
            IsCrossing = isCrossing;
            IsFullJourney = isFullJourney;
            FixedDifficulty = fixedDifficulty;
            LockedWorlds = lockedWorlds ?? (IReadOnlyList<string>)Array.Empty<string>();
            Content = content;
            Random = random;
            Build = build;
        }

        /// <summary>是否为田园到水墨的两层样局。</summary>
        public bool IsCrossing { get; }

        /// <summary>是否为数据驱动的五层完整旅程。</summary>
        public bool IsFullJourney { get; }

        /// <summary>固定难度模式:无高难门、实敌=基准,结算标记模式。</summary>
        public bool FixedDifficulty { get; }

        /// <summary>本局冻结的被锁世界 id;被锁世界不会进入门牌、模板抽取、敌人编组与首领候选。</summary>
        public IReadOnlyList<string> LockedWorlds { get; }

        /// <summary>世界是否可用:未列入本局被锁集合即始终可用(WP-03 之前默认全部可用)。</summary>
        public bool IsWorldEligible(string world)
        {
            if (string.IsNullOrEmpty(world) || LockedWorlds.Count == 0) return true;
            for (int i = 0; i < LockedWorlds.Count; i++)
                if (string.Equals(LockedWorlds[i], world, StringComparison.Ordinal)) return false;
            return true;
        }

        /// <summary>这一局是否读写续玩断点(两层样局与五层完整旅程)。</summary>
        public bool UsesCheckpoint
        {
            get { return IsCrossing || IsFullJourney; }
        }

        /// <summary>这一局的总层数:原型单层为 1,两层样局为 2,完整旅程取 run.json 的层数。</summary>
        public int TotalLayers
        {
            get { return IsCrossing ? CrossingRoute.LastLayer : IsFullJourney ? Content.Run.Layers.Count : 1; }
        }

        /// <summary>内容数据。</summary>
        public ContentDatabase Content { get; }

        /// <summary>这一局的随机源。战斗内随机用它的 <see cref="RunRandom.Combat"/>。</summary>
        public RunRandom Random { get; }

        /// <summary>这一局的种子。结算界面显示它(文字形式见 <see cref="RunSeeds.Format"/>)。</summary>
        public ulong Seed
        {
            get { return Random.Seed; }
        }

        /// <summary>玩家的构筑。</summary>
        public PlayerBuild Build { get; }

        public RunPhase Phase { get; private set; }

        /// <summary>这一局的结局;还没结束时为 None。</summary>
        public RunOutcome Outcome { get; private set; }

        /// <summary>复活后恢复的生命比例(原地、部分生命)。</summary>
        public const float ReviveHealthFraction = 0.5f;

        /// <summary>复活后的短暂无敌时长(秒)。</summary>
        public const float ReviveInvincibilitySeconds = 2f;

        /// <summary>本局还剩几次复活(WP-05)。由特定遗物或天赋授予;0 表示没有复活。</summary>
        public int RevivesLeft { get; private set; }

        /// <summary>本局已经消耗的复活次数。</summary>
        public int RevivesUsed { get; private set; }

        /// <summary>消耗了一次复活、原地站起来时触发(游戏层显示提示、刷新断点里的已扣次数)。</summary>
        public event Action<RunState> Revived;

        public bool IsEnded
        {
            get { return Phase == RunPhase.Ended; }
        }

        /// <summary>结算数据;这一局还没结束时为 null。</summary>
        public RunResult Result { get; private set; }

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
        /// 当前房间的清房奖励;当前房间没有奖励(起始、休整、末层 Boss)或还没清空时为 null。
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

        /// <summary>到达的房间数:进过的房间里不算起始房间。在第 4 个房间死亡时是 4。</summary>
        public int RoomsReached
        {
            get { return _history.Count - 1; }
        }

        /// <summary>已经清空的战斗类房间和 Boss 房间的数量。</summary>
        public int RoomsCleared { get; private set; }

        /// <summary>这一局的用时(秒):由 <see cref="Tick"/> 累计的游戏时间,暂停时不前进。</summary>
        public float ElapsedSeconds { get; private set; }

        /// <summary>击败的敌人数。</summary>
        public int Kills { get; private set; }

        /// <summary>当前房间是休整房间且恢复点还没用过。</summary>
        public bool CanUseRestPoint
        {
            get { return !IsEnded && CurrentRoom.Function == RoomFunction.Rest && !_restPointUsed; }
        }

        /// <summary>
        /// 开始一局:把开局武器(run.json 的 startingWeapons)交给玩家,生成起始房间和通向第一个房间的门。
        /// </summary>
        /// <param name="content">已通过启动校验的内容数据。</param>
        /// <param name="random">这一局的随机源(决定种子)。</param>
        /// <param name="build">
        /// 一份全新的构筑:没有任何武器、模组、遗物、加成和主动技能。每一局都从相同的初始状态开始,
        /// 所以不接受上一局用过的构筑。
        /// </param>
        public static RunState Start(ContentDatabase content, RunRandom random, PlayerBuild build)
        {
            return StartCore(content, random, build, false, false, false, null);
        }

        /// <summary>玻璃房路由开关:游戏层按命令行/选项写入,路由与测试读写;默认关保持基线组成。</summary>
        public static bool GlassRoomsEnabled;

        public static void ValidateCrossing(ContentDatabase content) => CrossingRoute.Validate(content);

        /// <summary>按 run.json 算一整局五层路线的房间总数(每层 起始 + 常规位 + 休整 + Boss)。</summary>
        public static int TotalRoomsFor(RunConfig config)
        {
            if (config == null || config.Layers == null) return 0;
            int total = 0;
            for (int i = 0; i < config.Layers.Count; i++)
            {
                if (config.Layers[i] != null) total += config.Layers[i].CombatRooms + 3;
            }

            return total;
        }

        /// <summary>用独立样局内容开始田园、水墨两层旅程。构筑须使用同一份内容。</summary>
        public static RunState StartCrossing(ContentDatabase content, ulong seed, PlayerBuild build)
        {
            return StartCore(content, new RunRandom(seed), build, true, false, false, null);
        }

        /// <summary>
        /// 按 run.json 的层编排与 difficulty.json 的分层预算开始五层完整旅程。
        /// lockedWorlds 为空时所有世界默认可用;WP-03 接局外解锁来源后传入冻结的被锁世界集合。
        /// </summary>
        public static RunState StartJourney(ContentDatabase content, ulong seed, PlayerBuild build, bool fixedDifficulty = false, IReadOnlyCollection<string> lockedWorlds = null)
        {
            return StartCore(content, new RunRandom(seed), build, false, true, fixedDifficulty, NormalizeWorlds(lockedWorlds));
        }

        /// <summary>按给定随机源开始完整旅程(测试与复盘用)。</summary>
        public static RunState StartJourney(ContentDatabase content, RunRandom random, PlayerBuild build, bool fixedDifficulty = false, IReadOnlyCollection<string> lockedWorlds = null)
        {
            return StartCore(content, random, build, false, true, fixedDifficulty, NormalizeWorlds(lockedWorlds));
        }

        private static IReadOnlyList<string> NormalizeWorlds(IReadOnlyCollection<string> lockedWorlds)
        {
            if (lockedWorlds == null || lockedWorlds.Count == 0) return Array.Empty<string>();
            var list = new List<string>();
            foreach (string world in lockedWorlds)
                if (!string.IsNullOrWhiteSpace(world) && !list.Contains(world)) list.Add(world);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        private static RunState StartCore(ContentDatabase content, RunRandom random, PlayerBuild build, bool isCrossing, bool isFullJourney, bool fixedDifficulty, IReadOnlyList<string> lockedWorlds)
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

            if (content.Run == null)
            {
                throw new ArgumentException("内容数据里没有局编排参数(run.json 没有加载成功)。", nameof(content));
            }

            if (!IsFresh(build))
            {
                throw new ArgumentException("新的一局必须用一份全新的构筑:上一局的武器和构筑不保留。", nameof(build));
            }

            if (isCrossing)
            {
                CrossingRoute.Validate(content);
            }

            if (isFullJourney)
            {
                ValidateJourney(content, fixedDifficulty);
            }

            List<StartingWeaponDef> weapons = content.Run.StartingWeapons;
            for (int i = 0; i < weapons.Count; i++)
            {
                AcquireResult given = build.AcquireWeapon(content.Weapons.Get(weapons[i].Weapon), weapons[i].Quality);
                if (!given.Succeeded)
                {
                    throw new InvalidOperationException("开局武器 " + weapons[i].Weapon + " 放不进武器栏位(run.json 的 startingWeapons 超过了携带上限)。");
                }
            }

            var run = new RunState(content, random, build, isCrossing, isFullJourney, fixedDifficulty, lockedWorlds);
            build.Context.Bus.Subscribe<UnitKilledEvent>(run.OnUnitKilled, run);
            run.Enter(isCrossing
                ? CrossingRoute.PlanStart(random, run.PowerScore)
                : RunPlanner.PlanStart(content, random, 1, 0, run.PowerScore, isFullJourney ? run.LockedWorlds : null));
            return run;
        }

        /// <summary>完整旅程的启动校验:需要数据驱动的多层路线;具体模板、首领与难度位置在内容加载时校验。</summary>
        private static void ValidateJourney(ContentDatabase content, bool fixedDifficulty)
        {
            RunConfig config = content.Run;
            if (config == null || config.Layers == null || config.Layers.Count < 2)
            {
                throw new InvalidOperationException("完整旅程需要至少两层的 run.json 编排。");
            }

            if (config.Route != null && config.Layers.Count > config.Route.MaxLayers)
            {
                throw new InvalidOperationException("完整旅程的层数超过 route.maxLayers。");
            }
        }

        /// <summary>开始一局,用给定的种子。</summary>
        public static RunState Start(ContentDatabase content, ulong seed, PlayerBuild build)
        {
            return Start(content, new RunRandom(seed), build);
        }

        /// <summary>
        /// "再来一局":这一局已经结束,用一份全新的构筑和新的种子开始下一局。
        /// 上一局的武器和构筑不保留;新一局的初始状态和任何一局开始时都相同。
        /// </summary>
        public RunState PlayAgain(ulong seed, PlayerBuild freshBuild)
        {
            if (!IsEnded)
            {
                throw new InvalidOperationException("这一局还没有结束。");
            }

            if (ReferenceEquals(freshBuild, Build))
            {
                throw new ArgumentException("新的一局必须用一份全新的构筑:上一局的武器和构筑不保留。", nameof(freshBuild));
            }

            if (IsCrossing) return StartCrossing(Content, seed, freshBuild);
            if (IsFullJourney) return StartJourney(Content, seed, freshBuild, FixedDifficulty, LockedWorlds);
            return Start(Content, seed, freshBuild);
        }

        /// <summary>经过 dt 秒游戏时间:累计这一局的用时。暂停时游戏时间不前进,不要调用。</summary>
        public void Tick(float dt)
        {
            if (IsEnded || !(dt > 0f))
            {
                return;
            }

            ElapsedSeconds += dt;
        }

        /// <summary>
        /// 当前房间的最后一波敌人被击败:生成清房奖励和下一次的门。末层 Boss 房间清空即通关。
        /// 门按此刻的战力生成;这个房间的奖励此时还没领,不计入。
        /// </summary>
        public void CompleteRoom()
        {
            if (Phase != RunPhase.InRoom)
            {
                throw new InvalidOperationException(Phase == RunPhase.Ended ? "这一局已经结束。" : "当前房间已经清空了。");
            }

            RoomPlan room = CurrentRoom;
            RoomsCleared++;
            if (room.Function == RoomFunction.Boss && room.Layer == TotalLayers)
            {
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

        /// <summary>重掷成功后的新奖励组替换已封存的旧组；只在旧组已跳过、新组未解决时生效。</summary>
        public bool ReplaceReward(RewardOffer next)
        {
            if (IsEnded || next == null || Reward == null || !Reward.IsSkipped || next.IsResolved) return false;
            Reward = next;
            return true;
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

        /// <summary>
        /// 使用休整房间的恢复点:恢复生命上限的一部分(比例来自 run.json 的 rest.healFraction),返回实际恢复的量。
        /// 同一个恢复点只能用一次。
        /// </summary>
        public float UseRestPoint()
        {
            if (!CanUseRestPoint)
            {
                throw new InvalidOperationException("现在没有可用的恢复点(不在休整房间,或者已经用过了)。");
            }

            _restPointUsed = true;
            CombatUnit player = Build.Player;
            float healed = player.Heal(player.MaxHealth * Content.Run.Rest.HealFraction);
            Build.Context.Bus.Publish(new UnitHealedEvent(player, healed, this));
            return healed;
        }

        /// <summary>授予复活次数(特定遗物或天赋的来源;测试可直接调用)。已结束的局不改变任何状态。</summary>
        public void GrantRevive(int count = 1)
        {
            if (IsEnded || count <= 0) return;
            RevivesLeft += count;
        }

        /// <summary>
        /// 玩家死亡:先判可用复活(WP-05)。还有复活次数时消耗一次,原地以部分生命复活并短暂无敌,
        /// 本局继续;没有复活次数才以死亡结束。玩家被击杀时会从战斗事件总线上自动得知;
        /// 生命因为别的原因归零时由游戏层调用。已经结束的局不受影响。
        /// </summary>
        public void PlayerDied()
        {
            if (IsEnded) return;
            if (TryRevive()) return;
            // 复活后的短暂无敌里,同一帧重复上报的死亡不再把这一局结束(同帧多击只耗一次)。
            if (Build.Player != null && Build.Player.Invincibility.Has(InvincibilitySources.Revive)) return;
            End(RunOutcome.Death);
        }

        /// <summary>
        /// 有复活次数时消耗一次:原地以生命上限的 <see cref="ReviveHealthFraction"/> 复活,
        /// 并获得 <see cref="ReviveInvincibilitySeconds"/> 秒的短暂无敌。同帧连击由这次无敌挡住,
        /// 一次死亡只耗一次复活。返回是否发生了复活。
        /// </summary>
        public bool TryRevive()
        {
            if (IsEnded || RevivesLeft <= 0) return false;
            CombatUnit player = Build.Player;
            if (player == null || !player.IsDead) return false;
            RevivesLeft--;
            RevivesUsed++;
            player.SetHealth(Math.Max(1f, player.MaxHealth * ReviveHealthFraction));
            player.Invincibility.Add(InvincibilitySources.Revive, ReviveInvincibilitySeconds);
            Build.Context.Bus.Publish(new UnitRevivedEvent(player, RevivesLeft));
            Revived?.Invoke(this);
            return true;
        }

        /// <summary>玩家放弃本局(第一阶段:从暂停界面退出)。已经结束的局不受影响。</summary>
        public void Abandon()
        {
            if (!IsEnded)
            {
                End(RunOutcome.Abandoned);
            }
        }

        private static bool IsFresh(PlayerBuild build)
        {
            return build.Weapons.Count == 0
                && build.Weapons.DroppedInRoom.Count == 0
                && build.Mods.GetAll().Count == 0
                && build.Relics.Items.Count == 0
                && build.Boons.Items.Count == 0
                && build.Skills.GetEquipped().Count == 0;
        }

        private void OnUnitKilled(UnitKilledEvent evt)
        {
            if (IsEnded || evt.Unit == null)
            {
                return;
            }

            if (ReferenceEquals(evt.Unit, Build.Player))
            {
                PlayerDied();
            }
            else if (evt.Unit.Faction == Faction.Enemy)
            {
                Kills++;
            }
        }

        private void Enter(RoomPlan room)
        {
            if (room.Function == RoomFunction.Start)
            {
                EliteDoorOffered = false;
            }

            CurrentRoom = room;
            _history.Add(room);
            _doors = NoDoors;
            Reward = null;
            _restPointUsed = false;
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
                InkStallAllowed = IsCrossing && CurrentRoom != null && CurrentRoom.Step < 6
                    && RewardGenerator.Eligible(Build, RewardCategory.Mod).Count >= 2 * Content.Run.Rewards.Choices,
                FixedDifficulty = FixedDifficulty,
                FullJourney = IsFullJourney,
                LockedWorlds = LockedWorlds,
            };
            List<RoomPlan> doors = IsCrossing
                ? CrossingRoute.PlanDoors(Random, Build, context)
                : RunPlanner.PlanDoors(Content, Random, Build, context);
            for (int i = 0; i < doors.Count; i++)
            {
                EliteDoorOffered |= doors[i].Function == RoomFunction.Elite;
            }

            _doors = doors;
            _doorHistory.Add(doors);
            Phase = RunPhase.RoomCleared;
        }

        internal void RestoreCheckpointState(
            IReadOnlyList<RoomPlan> history,
            IReadOnlyList<IReadOnlyList<RoomPlan>> doorHistory,
            IReadOnlyList<RoomPlan> doors,
            RewardOffer reward,
            RunPhase phase,
            RunOutcome outcome,
            int roomsCleared,
            float elapsedSeconds,
            int kills,
            bool eliteDoorOffered,
            bool restPointUsed,
            bool enemiesAlive,
            RngState combatState,
            int revivesLeft = 0,
            int revivesUsed = 0)
        {
            if (history == null || history.Count == 0 || doors == null || doorHistory == null)
            {
                throw new ArgumentException("恢复快照缺少路线状态。");
            }

            if (revivesLeft < 0 || revivesUsed < 0) throw new ArgumentException("恢复快照的复活次数无效。");

            if (roomsCleared < 0 || elapsedSeconds < 0f || kills < 0 ||
                phase == RunPhase.RoomCleared && doors.Count == 0 ||
                phase == RunPhase.InRoom && doors.Count != 0 ||
                phase == RunPhase.Ended && doors.Count != 0)
            {
                throw new ArgumentException("恢复快照的房间阶段或统计无效。");
            }

            _history.Clear();
            _history.AddRange(history);
            _doorHistory.Clear();
            for (int i = 0; i < doorHistory.Count; i++) _doorHistory.Add(doorHistory[i]);
            CurrentRoom = _history[_history.Count - 1];
            _doors = new List<RoomPlan>(doors);
            Reward = reward;
            Phase = phase;
            Outcome = outcome;
            RoomsCleared = roomsCleared;
            ElapsedSeconds = elapsedSeconds;
            Kills = kills;
            EliteDoorOffered = eliteDoorOffered;
            _restPointUsed = restPointUsed;
            RevivesLeft = revivesLeft;
            RevivesUsed = revivesUsed;
            Build.EnemiesAlive = enemiesAlive;
            Random.Combat.Restore(combatState);
        }

        private void End(RunOutcome outcome)
        {
            // 结算前记下当前房是否已清空:死亡/战斗中放弃的当前房不计精英、首领已击败。
            bool lastRoomCleared = Phase == RunPhase.RoomCleared;
            Outcome = outcome;
            Phase = RunPhase.Ended;
            _doors = NoDoors;
            if (Reward != null && Reward.HasUnclaimed)
            {
                Reward.Skip();
            }

            Build.Context.Bus.UnsubscribeSource(this);
            Result = RunResult.Capture(this, lastRoomCleared);
        }
    }
}
