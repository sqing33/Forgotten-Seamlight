using System;
using System.Collections.Generic;
using Shards.Core.Events;

namespace Shards.Core.Combat
{
    /// <summary>
    /// 一个动作的冷却(统一的冷却规则)。从动作释放的那一刻开始计时;冷却中再次触发会被拒绝。
    /// 冷却只在 <see cref="Tick"/> 传入的游戏时间里前进,所以暂停(dt 为 0)时不前进。
    /// </summary>
    public sealed class Cooldown
    {
        public Cooldown(string key, float duration)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("冷却的键不能为空。", nameof(key));
            }

            if (duration < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(duration), "冷却时长不能为负。");
            }

            Key = key;
            Duration = duration;
        }

        public string Key { get; }

        /// <summary>基础冷却时长(秒),来自数据。</summary>
        public float Duration { get; set; }

        /// <summary>本次冷却的总时长(基础时长 × 触发时的倍率);不在冷却中时为 0。</summary>
        public float CurrentDuration { get; private set; }

        /// <summary>剩余冷却时间(秒)。</summary>
        public float Remaining { get; private set; }

        public bool IsReady
        {
            get { return Remaining <= 0f; }
        }

        /// <summary>冷却进度,0 表示刚释放,1 表示已就绪。</summary>
        public float Progress
        {
            get
            {
                if (IsReady || CurrentDuration <= 0f)
                {
                    return 1f;
                }

                return 1f - Remaining / CurrentDuration;
            }
        }

        /// <summary>
        /// 尝试触发动作。就绪时开始冷却并返回 true;冷却中返回 false,动作不得释放。
        /// </summary>
        /// <param name="durationScale">冷却时长倍率(来自属性,例如"武器技能冷却"的加成),1 表示不变。</param>
        public bool TryTrigger(float durationScale = 1f)
        {
            if (!IsReady)
            {
                return false;
            }

            Start(durationScale);
            return true;
        }

        /// <summary>无条件重新开始冷却。</summary>
        public void Start(float durationScale = 1f)
        {
            CurrentDuration = Math.Max(0f, Duration * durationScale);
            Remaining = CurrentDuration;
        }

        internal void Restore(float currentDuration, float remaining)
        {
            if (currentDuration < 0f || remaining < 0f || remaining > currentDuration)
            {
                throw new InvalidOperationException("冷却快照的时长无效。");
            }

            CurrentDuration = currentDuration;
            Remaining = remaining;
        }

        /// <summary>立即就绪。</summary>
        public void Reset()
        {
            Remaining = 0f;
            CurrentDuration = 0f;
        }

        /// <summary>经过 dt 秒游戏时间。本次调用使冷却从未就绪变为就绪时返回 true。</summary>
        public bool Tick(float dt)
        {
            if (IsReady || !(dt > 0f))
            {
                return false;
            }

            Remaining -= dt;
            if (Remaining <= 0f)
            {
                Remaining = 0f;
                CurrentDuration = 0f;
                return true;
            }

            return false;
        }
    }

    /// <summary>冷却的键的统一写法。</summary>
    public static class CooldownKeys
    {
        /// <summary>格挡落空。</summary>
        public const string GuardWhiff = "guard.whiff";

        /// <summary>某一把武器的武器技能。每把武器各有一条,不随手持与否变化。</summary>
        public static string WeaponSkill(string weaponInstanceId)
        {
            return "weapon." + weaponInstanceId + ".skill";
        }

        /// <summary>某个主动技能槽。</summary>
        public static string ActiveSkill(int slot)
        {
            return "skill." + slot;
        }
    }

    /// <summary>
    /// 一个单位名下的全部冷却。武器技能、主动技能、格挡落空都登记在这里,
    /// 每次 <see cref="Tick"/> 一起前进:没有"当前手持"的概念,所以收起的武器的技能冷却照常计时。
    /// </summary>
    public sealed class CooldownBook
    {
        private readonly Dictionary<string, Cooldown> _cooldowns = new Dictionary<string, Cooldown>(StringComparer.Ordinal);
        private readonly List<Cooldown> _ordered = new List<Cooldown>();
        private readonly CombatEventBus _bus;

        /// <param name="owner">这些冷却属于谁,写进事件里。</param>
        /// <param name="bus">事件总线;为 null 时不发事件。</param>
        public CooldownBook(CombatUnit owner, CombatEventBus bus)
        {
            Owner = owner;
            _bus = bus;
        }

        public CombatUnit Owner { get; }

        /// <summary>全部冷却,按登记顺序。</summary>
        public IReadOnlyList<Cooldown> All
        {
            get { return _ordered; }
        }

        /// <summary>登记一条冷却。键已存在时只更新它的基础时长,保留正在进行的计时。</summary>
        public Cooldown Register(string key, float duration)
        {
            Cooldown existing;
            if (_cooldowns.TryGetValue(key, out existing))
            {
                existing.Duration = duration;
                return existing;
            }

            var cooldown = new Cooldown(key, duration);
            _cooldowns.Add(key, cooldown);
            _ordered.Add(cooldown);
            return cooldown;
        }

        public bool Contains(string key)
        {
            return key != null && _cooldowns.ContainsKey(key);
        }

        public Cooldown Get(string key)
        {
            Cooldown cooldown;
            if (key == null || !_cooldowns.TryGetValue(key, out cooldown))
            {
                throw new KeyNotFoundException("没有登记过冷却:" + key);
            }

            return cooldown;
        }

        /// <summary>移除一条冷却(例如武器被替换掉)。</summary>
        public bool Remove(string key)
        {
            Cooldown cooldown;
            if (key == null || !_cooldowns.TryGetValue(key, out cooldown))
            {
                return false;
            }

            _cooldowns.Remove(key);
            _ordered.Remove(cooldown);
            return true;
        }

        public bool IsReady(string key)
        {
            return Get(key).IsReady;
        }

        public float Remaining(string key)
        {
            return Get(key).Remaining;
        }

        /// <summary>
        /// 尝试触发一个动作。就绪时开始冷却、发出 <see cref="CooldownStartedEvent"/> 并返回 true;
        /// 冷却中发出 <see cref="CooldownRejectedEvent"/>(界面据此提示仍在冷却)并返回 false。
        /// </summary>
        public bool TryTrigger(string key, float durationScale = 1f)
        {
            Cooldown cooldown = Get(key);
            if (cooldown.TryTrigger(durationScale))
            {
                if (_bus != null)
                {
                    _bus.Publish(new CooldownStartedEvent(Owner, cooldown));
                }

                return true;
            }

            if (_bus != null)
            {
                _bus.Publish(new CooldownRejectedEvent(Owner, cooldown));
            }

            return false;
        }

        /// <summary>经过 dt 秒游戏时间。刚就绪的冷却各发一次 <see cref="CooldownReadyEvent"/>。</summary>
        public void Tick(float dt)
        {
            for (int i = 0; i < _ordered.Count; i++)
            {
                Cooldown cooldown = _ordered[i];
                if (cooldown.Tick(dt) && _bus != null)
                {
                    _bus.Publish(new CooldownReadyEvent(Owner, cooldown));
                }
            }
        }
    }

    /// <summary>一个动作释放成功,冷却开始。</summary>
    public sealed class CooldownStartedEvent
    {
        public CooldownStartedEvent(CombatUnit owner, Cooldown cooldown)
        {
            Owner = owner;
            Cooldown = cooldown;
        }

        public CombatUnit Owner { get; }

        public Cooldown Cooldown { get; }
    }

    /// <summary>在冷却中尝试触发动作而被拒绝。界面据此提示仍在冷却。</summary>
    public sealed class CooldownRejectedEvent
    {
        public CooldownRejectedEvent(CombatUnit owner, Cooldown cooldown)
        {
            Owner = owner;
            Cooldown = cooldown;
            Remaining = cooldown.Remaining;
        }

        public CombatUnit Owner { get; }

        public Cooldown Cooldown { get; }

        /// <summary>被拒绝时的剩余冷却时间(秒)。</summary>
        public float Remaining { get; }
    }

    /// <summary>冷却结束,动作重新可用。界面据此给出就绪提示。</summary>
    public sealed class CooldownReadyEvent
    {
        public CooldownReadyEvent(CombatUnit owner, Cooldown cooldown)
        {
            Owner = owner;
            Cooldown = cooldown;
        }

        public CombatUnit Owner { get; }

        public Cooldown Cooldown { get; }
    }
}
