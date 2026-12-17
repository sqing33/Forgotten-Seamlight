using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Shards.Core.Data;
using Shards.Core.Difficulty;

namespace Shards.Core.Run
{
    /// <summary>
    /// 一个房间的计划(D13):在生成通向它的门时定稿,之后不可变。
    /// 门上显示的信息(奖励类别或功能类型、碎片世界、视角档位、难度档、高难门的额外回报)
    /// 和进房后发生的事(用哪个模板、出哪些敌人、清房后发什么奖励)都读这同一份数据,
    /// 所以"奖励与门一致""难度在进门前确定""进房后难度不变"自然成立。
    /// </summary>
    public sealed class RoomPlan
    {
        [Newtonsoft.Json.JsonConstructor]
        internal RoomPlan(int layer, int step, int roomIndex, int doorIndex, RoomFunction function, RoomCategory category, string templateId,
            RewardCategory reward, HardRewardBonus bonus, float playerPower, float expectedPower, EncounterPlan encounter, ulong seed)
        {
            Layer = layer;
            Step = step;
            RoomIndex = roomIndex;
            DoorIndex = doorIndex;
            Function = function;
            Category = category;
            TemplateId = templateId;
            Reward = reward;
            Bonus = bonus;
            PlayerPower = playerPower;
            ExpectedPower = expectedPower;
            Encounter = encounter;
            Seed = seed;
        }

        /// <summary>层数,从 1 起。</summary>
        public int Layer { get; }

        /// <summary>
        /// 在这一层里的位置,从 0 起:0 是起始房间,1 到 N 是战斗类房间(N 是这一层的战斗类房间数),
        /// N+1 是休整房间,N+2 是 Boss 房间。
        /// </summary>
        public int Step { get; }

        /// <summary>一局里的第几个房间,从 0 起(起始房间是 0)。这个房间的各条随机子流按它派生。</summary>
        public int RoomIndex { get; }

        /// <summary>通向它的那扇门在那一次提供的门里的序号,从 0 起;起始房间为 0。</summary>
        public int DoorIndex { get; }

        /// <summary>功能类型。</summary>
        public RoomFunction Function { get; }

        /// <summary>难度档:只有高难房间是高难档。</summary>
        public DifficultyTier Tier
        {
            get { return RoomFunctions.TierOf(Function); }
        }

        /// <summary>房间类别:碎片世界 × 视角档位。</summary>
        public RoomCategory Category { get; }

        /// <summary>碎片世界,worlds 表里的 id。</summary>
        public string WorldId
        {
            get { return Category.WorldId; }
        }

        /// <summary>视角档位。</summary>
        public ViewMode ViewMode
        {
            get { return Category.ViewMode; }
        }

        /// <summary>房间模板,room_templates 表里的 id;游戏层按它取布局。</summary>
        public string TemplateId { get; }

        /// <summary>清房奖励的类别;起始、休整、Boss 房间为 None。</summary>
        public RewardCategory Reward { get; }

        /// <summary>高难房间额外回报的形式;其他房间为 None。</summary>
        public HardRewardBonus Bonus { get; }

        /// <summary>奖励所在房间的难度档(决定稀有度权重)。</summary>
        public RewardRoomTier RewardTier
        {
            get
            {
                switch (Function)
                {
                    case RoomFunction.Elite: return RewardRoomTier.Elite;
                    case RoomFunction.Hard: return RewardRoomTier.Hard;
                    default: return RewardRoomTier.Normal;
                }
            }
        }

        /// <summary>这个房间里有没有敌人。</summary>
        public bool HasEnemies
        {
            get { return RoomFunctions.HasEnemies(Function); }
        }

        /// <summary>是不是战斗类房间(战斗、精英、高难)。</summary>
        public bool IsCombatType
        {
            get { return RoomFunctions.IsCombatType(Function); }
        }

        /// <summary>生成门时玩家的战力评分。</summary>
        public float PlayerPower { get; }

        /// <summary>这个房间位置的预期战力;没有敌人的房间为 0。</summary>
        public float ExpectedPower { get; }

        /// <summary>已经按生成门时的战力定稿的敌人编组;没有敌人的房间为 null。</summary>
        public EncounterPlan Encounter { get; }

        /// <summary>
        /// 这个房间的子种子。游戏层在房间内需要可复现的随机(出现点的选择、风向的初值等)时用它建自己的流。
        /// </summary>
        public ulong Seed { get; }

        /// <summary>
        /// 这份计划的完整文字描述。内容相同的两份计划得到相同的字符串,可以用来比较或记录。
        /// </summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append('#').Append(RoomIndex.ToString(CultureInfo.InvariantCulture))
                .Append('/').Append(DoorIndex.ToString(CultureInfo.InvariantCulture))
                .Append(" L").Append(Layer.ToString(CultureInfo.InvariantCulture))
                .Append(' ').Append(Function)
                .Append(' ').Append(WorldId).Append('×').Append(ViewMode)
                .Append(' ').Append(TemplateId)
                .Append(" reward=").Append(Reward);
            if (Bonus != HardRewardBonus.None)
            {
                sb.Append('+').Append(Bonus);
            }

            sb.Append(" power=").Append(PlayerPower.ToString("0.###", CultureInfo.InvariantCulture))
                .Append(" seed=").Append(Seed.ToString("X16", CultureInfo.InvariantCulture));
            if (Encounter != null)
            {
                sb.Append(" [").Append(Encounter).Append(']');
            }

            return sb.ToString();
        }
    }

    /// <summary>生成一次门所需的局面。由 <see cref="RunState"/> 填写;测试也可以直接构造。</summary>
    public sealed class DoorContext
    {
        /// <summary>玩家所在的房间:门从这里通向下一个房间。</summary>
        public RoomPlan Current { get; set; }

        /// <summary>生成门时玩家的战力评分。</summary>
        public float PlayerPower { get; set; }

        /// <summary>包括当前房间在内,玩家已经连续经过了几个与当前房间同一视角档位的房间(至少为 1)。</summary>
        public int ViewModeStreak { get; set; } = 1;

        /// <summary>这一层到目前为止有没有提供过精英门。</summary>
        public bool EliteDoorOffered { get; set; }

        /// <summary>固定难度模式:不生成高难门,房间的实敌倍率锁在基准 1.0。</summary>
        public bool FixedDifficulty { get; set; }

        /// <summary>五层完整旅程:非末层 Boss 之后继续下一层起点,并发放该层配置的首领奖励。</summary>
        public bool FullJourney { get; set; }

        /// <summary>本局冻结的被锁世界 id(由调用方的解锁来源给出);为空表示全部世界可用。</summary>
        public IReadOnlyCollection<string> LockedWorlds { get; set; }

        /// <summary>
        /// 当前房间还没领取的清房奖励的类别(没有时为 None)和最多可以选走几件。
        /// 门在清房时生成,那时奖励还没领;算"下一个房间还能发什么奖励"时要把它扣掉,
        /// 这样门上标明的类别到领取时一定还有候选。
        /// </summary>
        public RewardCategory PendingReward { get; set; }

        public int PendingPicks { get; set; }

        /// <summary>洗字摊允许生成：当前合法模组池足以支撑一次完整新组，且之后仍有模组三选一。</summary>
        public bool InkStallAllowed { get; set; } = true;
    }
}
