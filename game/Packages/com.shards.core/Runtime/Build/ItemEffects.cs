using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Core.Stats;

namespace Shards.Core.Build
{
    /// <summary>
    /// 武器与构筑用到的属性标识(在 <see cref="StatIds"/> 之外)。这些属性都从武器的属性表读取:
    /// 武器的属性表挂在角色的属性表下,所以加在武器那一层的修正器只影响这一把武器,
    /// 加在角色那一层的对携带的所有武器生效。
    /// </summary>
    public static class BuildStatIds
    {
        /// <summary>武器的基础伤害(已含品质倍率)。各段攻击的伤害 = 它 × 该段的伤害系数。</summary>
        public const string WeaponDamage = "weaponDamage";

        /// <summary>近战判定范围的倍率,基础值 1。</summary>
        public const string MeleeRange = "meleeRange";

        /// <summary>收招时长的倍率,基础值 1;小于 1 表示收招更短。</summary>
        public const string RecoveryTime = "recoveryTime";

        /// <summary>换弹速度的倍率,基础值 1。</summary>
        public const string ReloadRate = "reloadRate";

        /// <summary>投射物额外的穿透数(加算),基础值 0。</summary>
        public const string ProjectilePierce = "projectilePierce";

        /// <summary>施法投射物的射程倍率,基础值 1;只对施法类武器生效。</summary>
        public const string SpellRange = "spellRange";
    }

    /// <summary>订阅优先级的约定。</summary>
    public static class BuildPriorities
    {
        /// <summary>
        /// 物品修改"请求事件"(例如给即将生成的投射物加上状态)时使用的优先级。
        /// 它早于缺省优先级 0,所以游戏层按缺省优先级订阅请求事件时,看到的已经是修改完的请求。
        /// </summary>
        public const int ModifyRequest = -100;
    }

    /// <summary>
    /// 一个有时限的修正器:开始后生效一段时间,到时自动移除;再次开始会刷新时长。
    /// 通过 <see cref="ItemEffects.AddTimedModifier"/> 创建,所属物品被移除时一并撤销。
    /// </summary>
    public sealed class TimedModifier
    {
        private readonly StatSheet _sheet;
        private readonly string _stat;
        private readonly ModifierKind _kind;
        private readonly float _value;
        private readonly object _source;
        private StatModifier _modifier;

        internal TimedModifier(StatSheet sheet, string stat, ModifierKind kind, float value, object source)
        {
            _sheet = sheet;
            _stat = stat;
            _kind = kind;
            _value = value;
            _source = source;
        }

        public bool IsActive
        {
            get { return _modifier != null; }
        }

        /// <summary>还剩多久(秒);没有生效时为 0。</summary>
        public float Remaining { get; private set; }

        /// <summary>到时结束时触发(被主动停止或随物品撤销时不触发)。</summary>
        public event Action Expired;

        /// <summary>开始生效,持续 duration 秒;已经在生效时只刷新时长。</summary>
        public void Start(float duration)
        {
            if (!(duration > 0f))
            {
                return;
            }

            Remaining = duration;
            if (_modifier == null)
            {
                _modifier = _sheet.Add(_stat, _kind, _value, _source);
            }
        }

        /// <summary>立即结束。</summary>
        public void Stop()
        {
            Remaining = 0f;
            if (_modifier != null)
            {
                _sheet.Remove(_modifier);
                _modifier = null;
            }
        }

        internal void Tick(float dt)
        {
            if (_modifier == null || !(dt > 0f))
            {
                return;
            }

            Remaining -= dt;
            if (Remaining <= 0f)
            {
                Stop();
                Action handler = Expired;
                if (handler != null)
                {
                    handler();
                }
            }
        }
    }

    /// <summary>
    /// 一件物品(一个装在武器上的模组、一件遗物、一个加成、一档共鸣)当前生效的全部效果。
    /// 行为类只通过它添加修正器、订阅事件、添加附魔;物品被卸下、替换或失效时调用 <see cref="Revoke"/>,
    /// 这些效果一并撤销,不需要行为类自己记账。
    /// </summary>
    public sealed class ItemEffects
    {
        private readonly EffectScope _scope;
        private List<EnchantSet> _enchantSets;
        private List<TimedModifier> _timed;

        /// <param name="source">来源对象,作为修正器、订阅和附魔的来源标记。</param>
        /// <param name="bus">事件总线。</param>
        public ItemEffects(object source, CombatEventBus bus)
        {
            _scope = new EffectScope(source, bus);
        }

        public object Source
        {
            get { return _scope.Source; }
        }

        public bool IsRevoked
        {
            get { return _scope.IsRevoked; }
        }

        /// <summary>给一张属性表加修正器。</summary>
        public StatModifier AddModifier(StatSheet sheet, string stat, ModifierKind kind, float value)
        {
            return _scope.AddModifier(sheet, stat, kind, value);
        }

        /// <summary>订阅一种战斗事件。</summary>
        public EventSubscription Subscribe<T>(Action<T> handler, int priority = 0) where T : class
        {
            return _scope.Subscribe(handler, priority);
        }

        /// <summary>给一个单位(或一把武器)加一条元素附魔。</summary>
        public Enchant AddEnchant(EnchantSet set, string element, string statusId, int stacks, float chance)
        {
            RequireActive();
            if (set == null)
            {
                throw new ArgumentNullException(nameof(set));
            }

            var enchant = new Enchant(element, statusId, stacks, chance, Source);
            set.Add(enchant);
            if (_enchantSets == null)
            {
                _enchantSets = new List<EnchantSet>();
            }

            if (!_enchantSets.Contains(set))
            {
                _enchantSets.Add(set);
            }

            return enchant;
        }

        /// <summary>准备一个有时限的修正器;调用它的 <see cref="TimedModifier.Start"/> 才开始生效。</summary>
        public TimedModifier AddTimedModifier(StatSheet sheet, string stat, ModifierKind kind, float value)
        {
            RequireActive();
            if (sheet == null)
            {
                throw new ArgumentNullException(nameof(sheet));
            }

            var timed = new TimedModifier(sheet, stat, kind, value, Source);
            if (_timed == null)
            {
                _timed = new List<TimedModifier>();
            }

            _timed.Add(timed);
            return timed;
        }

        /// <summary>经过 dt 秒游戏时间:推进有时限的修正器。</summary>
        public void Tick(float dt)
        {
            if (_timed == null)
            {
                return;
            }

            for (int i = 0; i < _timed.Count; i++)
            {
                _timed[i].Tick(dt);
            }
        }

        /// <summary>撤销全部效果。重复调用无副作用。</summary>
        public void Revoke()
        {
            if (_scope.IsRevoked)
            {
                return;
            }

            _scope.Revoke();
            if (_enchantSets != null)
            {
                for (int i = 0; i < _enchantSets.Count; i++)
                {
                    _enchantSets[i].RemoveSource(Source);
                }

                _enchantSets = null;
            }

            if (_timed != null)
            {
                for (int i = 0; i < _timed.Count; i++)
                {
                    _timed[i].Stop();
                }

                _timed = null;
            }
        }

        private void RequireActive()
        {
            if (_scope.IsRevoked)
            {
                throw new InvalidOperationException("这件物品的效果已经撤销。");
            }
        }
    }
}
