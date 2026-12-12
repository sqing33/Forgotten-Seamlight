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
    /// 一个战斗单位的规则状态:阵营、属性、生命。
    /// 它不知道自己在场景里的位置和朝向;空间上的事情由游戏层判断后以参数传入。
    /// </summary>
    public sealed class CombatUnit
    {
        public CombatUnit(string id, Faction faction, float maxHealth)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("单位 id 不能为空。", nameof(id));
            }

            if (!(maxHealth > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(maxHealth), "生命上限必须大于 0。");
            }

            Id = id;
            Faction = faction;
            Stats = new StatSheet();
            Stats.SetBase(StatIds.MaxHealth, maxHealth);
            Health = maxHealth;
        }

        /// <summary>这一场战斗里的单位标识,用于日志和调试。</summary>
        public string Id { get; }

        public Faction Faction { get; }

        /// <summary>角色层的属性表。</summary>
        public StatSheet Stats { get; }

        /// <summary>游戏层挂在这个单位上的对象(例如场景里的实体),规则核心不读它。</summary>
        public object UserData { get; set; }

        public float Health { get; private set; }

        public float MaxHealth
        {
            get { return Stats.Get(StatIds.MaxHealth); }
        }

        public bool IsDead { get; private set; }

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
    }
}
