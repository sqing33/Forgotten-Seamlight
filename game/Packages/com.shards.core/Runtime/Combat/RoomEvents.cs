namespace Shards.Core.Combat
{
    /// <summary>
    /// 当前房间被清空(最后一波敌人全部被击败)。由游戏层的房间流程发到战斗事件总线上;
    /// "清房时"触发的物品订阅它。
    /// </summary>
    public sealed class RoomClearedEvent
    {
    }

    /// <summary>单位恢复了生命(治疗奖励、休整、提供恢复的物品)。</summary>
    public sealed class UnitHealedEvent
    {
        public UnitHealedEvent(CombatUnit unit, float amount, object source)
        {
            Unit = unit;
            Amount = amount;
            Source = source;
        }

        public CombatUnit Unit { get; }

        /// <summary>实际恢复的量(不超过生命上限)。</summary>
        public float Amount { get; }

        /// <summary>来源(物品的定义等);没有时为 null。</summary>
        public object Source { get; }
    }

    /// <summary>单位消耗一次复活,在原地以部分生命站起来(WP-05)。</summary>
    public sealed class UnitRevivedEvent
    {
        public UnitRevivedEvent(CombatUnit unit, int revivesLeft)
        {
            Unit = unit;
            RevivesLeft = revivesLeft;
        }

        public CombatUnit Unit { get; }

        /// <summary>复活后还剩的复活次数。</summary>
        public int RevivesLeft { get; }
    }
}
