namespace Shards.Core.Combat
{
    /// <summary>
    /// 命中前。订阅者可以修改 <see cref="Hit"/> 的参数,或把 <see cref="Cancel"/> 设为 true 让这次命中不产生任何效果。
    /// </summary>
    public sealed class BeforeHitEvent
    {
        public BeforeHitEvent(HitRequest hit)
        {
            Hit = hit;
        }

        public HitRequest Hit { get; }

        public bool Cancel { get; set; }
    }

    /// <summary>
    /// 命中后。结果种类见 <see cref="HitResult.Outcome"/>:造成伤害、被弹反、因无敌穿过、被订阅者取消都会发出;
    /// 目标已死亡或友伤规则不允许时不发。
    /// </summary>
    public sealed class AfterHitEvent
    {
        public AfterHitEvent(HitResult result)
        {
            Result = result;
        }

        public HitResult Result { get; }

        public HitRequest Hit
        {
            get { return Result.Hit; }
        }
    }

    /// <summary>单位被击杀。</summary>
    public sealed class UnitKilledEvent
    {
        public UnitKilledEvent(CombatUnit unit, CombatUnit killer, HitResult result)
        {
            Unit = unit;
            Killer = killer;
            Result = result;
        }

        public CombatUnit Unit { get; }

        /// <summary>击杀者;没有攻击者的伤害致死时为 null。</summary>
        public CombatUnit Killer { get; }

        /// <summary>致死的那次命中。</summary>
        public HitResult Result { get; }
    }

    /// <summary>
    /// 伤害管线走完一个阶段。订阅者按 <see cref="Stage"/> 过滤,并可以修改 <see cref="Context"/> 里的伤害值。
    /// 同一次结算的各阶段共用同一个事件对象,不要把它留到处理方法之外。
    /// </summary>
    public sealed class DamageStageEvent
    {
        public DamageStageEvent(DamageContext context)
        {
            Context = context;
        }

        public DamageContext Context { get; }

        public DamageStage Stage
        {
            get { return Context.Stage; }
        }
    }
}
