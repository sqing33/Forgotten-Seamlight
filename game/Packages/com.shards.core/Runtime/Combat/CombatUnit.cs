using System;
using Shards.Core.Stats;

namespace Shards.Core.Combat
{
    /// <summary>阵营。友伤规则按攻击的阵营与目标的阵营判定。</summary>
    public enum Faction
    {
        Player = 0,
        Enemy = 1,

        /// <summary>中立(场景机关等)。中立攻击对双方都有效。</summary>
        Neutral = 2,
    }

    /// <summary>
    /// 一个战斗单位的规则状态:阵营、属性、生命、状态效果、附魔。
    /// 它不知道自己在场景里的位置和朝向;空间上的事情由游戏层判断后以参数传入。
    /// 通过 <see cref="CombatContext.CreateUnit"/> 或 <see cref="CombatContext.CreatePlayer"/> 创建。
    /// </summary>
    public sealed class CombatUnit
    {
        internal CombatUnit(CombatContext context, string id, Faction faction, float maxHealth)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("单位 id 不能为空。", nameof(id));
            }

            if (!(maxHealth > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(maxHealth), "生命上限必须大于 0。");
            }

            Context = context;
            Id = id;
            Faction = faction;
            Stats = new StatSheet();
            Stats.SetBase(StatIds.MaxHealth, maxHealth);
            Health = maxHealth;
            Statuses = new StatusController(this, context);
            Enchants = new EnchantSet();
        }

        /// <summary>所属的战斗环境。</summary>
        public CombatContext Context { get; }

        /// <summary>这一场战斗里的单位标识,用于日志和调试。</summary>
        public string Id { get; }

        public Faction Faction { get; }

        /// <summary>角色层的属性表。</summary>
        public StatSheet Stats { get; }

        /// <summary>身上的状态效果。</summary>
        public StatusController Statuses { get; }

        /// <summary>对这个单位的所有武器攻击都生效的附魔(例如附魔类加成)。</summary>
        public EnchantSet Enchants { get; }

        /// <summary>游戏层挂在这个单位上的对象(例如场景里的实体),规则核心不读它。</summary>
        public object UserData { get; set; }

        public float Health { get; private set; }

        public float MaxHealth
        {
            get { return Stats.Get(StatIds.MaxHealth); }
        }

        public bool IsDead { get; private set; }

        /// <summary>是否处于冻结中。</summary>
        public bool IsFrozen { get; private set; }

        /// <summary>当前能否行动(移动、出招)。死亡或冻结时不能。</summary>
        public bool CanAct
        {
            get { return !IsDead && !IsFrozen; }
        }

        /// <summary>经过 dt 秒游戏时间:推进这个单位身上所有随时间变化的规则状态。</summary>
        public void Tick(float dt)
        {
            if (IsDead || !(dt > 0f))
            {
                return;
            }

            Statuses.Tick(dt);
        }

        /// <summary>恢复生命,不超过生命上限,返回实际恢复的量。已死亡的单位不能被治疗。</summary>
        public float Heal(float amount)
        {
            if (IsDead || !(amount > 0f))
            {
                return 0f;
            }

            float before = Health;
            Health = Math.Min(MaxHealth, Health + amount);
            return Health - before;
        }

        /// <summary>直接设置当前生命(开局、调试、测试用),夹在 0 到生命上限之间;设为 0 即死亡。</summary>
        public void SetHealth(float value)
        {
            Health = Math.Max(0f, Math.Min(MaxHealth, value));
            IsDead = Health <= 0f;
        }

        /// <summary>扣除生命,返回实际扣掉的量。生命降到零时单位死亡。由命中结算调用。</summary>
        internal float TakeDamage(float amount)
        {
            if (IsDead || !(amount > 0f))
            {
                return 0f;
            }

            float dealt = Math.Min(amount, Health);
            Health -= dealt;
            if (Health <= 0f)
            {
                Health = 0f;
                IsDead = true;
            }

            return dealt;
        }

        /// <summary>由冰冻状态调用。</summary>
        internal void SetFrozen(bool frozen)
        {
            IsFrozen = frozen;
        }

        /// <summary>死亡后的收尾:清掉身上的状态。在击杀事件发出之后调用,订阅者还能看到死亡瞬间的状态。</summary>
        internal void CleanUpAfterDeath()
        {
            Statuses.Clear(StatusRemoveReason.OwnerDied);
        }
    }
}
