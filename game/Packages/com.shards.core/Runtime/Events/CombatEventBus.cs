using System;
using System.Collections.Generic;
using Shards.Core.Stats;

namespace Shards.Core.Events
{
    /// <summary>一次事件订阅的凭据。</summary>
    public sealed class EventSubscription
    {
        internal EventSubscription(Type eventType, Delegate handler, object source, int priority)
        {
            EventType = eventType;
            Handler = handler;
            Source = source;
            Priority = priority;
            IsActive = true;
        }

        public Type EventType { get; }

        /// <summary>订阅的来源;来源被撤销时订阅一并取消。</summary>
        public object Source { get; }

        /// <summary>优先级,数值小的先收到事件;相同时按订阅先后。</summary>
        public int Priority { get; }

        /// <summary>是否仍然有效。取消后不再收到事件。</summary>
        public bool IsActive { get; internal set; }

        internal Delegate Handler { get; }
    }

    /// <summary>
    /// 战斗事件总线(D10)。模组、遗物、加成、共鸣、状态效果、世界规则通过订阅战斗事件生效;
    /// 游戏层订阅同一批事件,把它们变成画面、声音和场景物体。
    /// 事件按确切类型分发。事件对象可以带可写字段,订阅者按优先级依次修改(例如命中前事件)。
    /// </summary>
    public sealed class CombatEventBus
    {
        private readonly Dictionary<Type, List<EventSubscription>> _subscriptions = new Dictionary<Type, List<EventSubscription>>();

        /// <summary>订阅一种事件。</summary>
        /// <param name="handler">处理方法。</param>
        /// <param name="source">来源;之后可以用 <see cref="UnsubscribeSource"/> 按来源一并取消。可以为 null。</param>
        /// <param name="priority">优先级,数值小的先收到。</param>
        public EventSubscription Subscribe<T>(Action<T> handler, object source = null, int priority = 0) where T : class
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            List<EventSubscription> list;
            if (!_subscriptions.TryGetValue(typeof(T), out list))
            {
                list = new List<EventSubscription>();
                _subscriptions.Add(typeof(T), list);
            }

            var subscription = new EventSubscription(typeof(T), handler, source, priority);
            int index = list.Count;
            while (index > 0 && list[index - 1].Priority > priority)
            {
                index--;
            }

            list.Insert(index, subscription);
            return subscription;
        }

        /// <summary>取消一次订阅。</summary>
        public bool Unsubscribe(EventSubscription subscription)
        {
            if (subscription == null || !subscription.IsActive)
            {
                return false;
            }

            subscription.IsActive = false;
            List<EventSubscription> list;
            return _subscriptions.TryGetValue(subscription.EventType, out list) && list.Remove(subscription);
        }

        /// <summary>取消来自某个来源的全部订阅,返回取消的个数。</summary>
        public int UnsubscribeSource(object source)
        {
            if (source == null)
            {
                return 0;
            }

            int removed = 0;
            foreach (List<EventSubscription> list in _subscriptions.Values)
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (Equals(list[i].Source, source))
                    {
                        list[i].IsActive = false;
                        list.RemoveAt(i);
                        removed++;
                    }
                }
            }

            return removed;
        }

        /// <summary>某种事件当前的订阅数。</summary>
        public int SubscriberCount<T>() where T : class
        {
            List<EventSubscription> list;
            return _subscriptions.TryGetValue(typeof(T), out list) ? list.Count : 0;
        }

        /// <summary>
        /// 发布一个事件。处理过程中新增的订阅从下一次发布起生效;处理过程中被取消的订阅不会再被调用。
        /// </summary>
        public void Publish<T>(T evt) where T : class
        {
            if (evt == null)
            {
                throw new ArgumentNullException(nameof(evt));
            }

            List<EventSubscription> list;
            if (!_subscriptions.TryGetValue(typeof(T), out list) || list.Count == 0)
            {
                return;
            }

            EventSubscription[] snapshot = list.ToArray();
            for (int i = 0; i < snapshot.Length; i++)
            {
                EventSubscription subscription = snapshot[i];
                if (subscription.IsActive)
                {
                    ((Action<T>)subscription.Handler)(evt);
                }
            }
        }
    }

    /// <summary>
    /// 一个来源(一件模组、一件遗物、一级共鸣、一个状态效果实例、一条世界规则……)的生效范围。
    /// 通过它添加的修正器和事件订阅都记在这个来源名下,<see cref="Revoke"/> 时一并撤销。
    /// </summary>
    public sealed class EffectScope
    {
        private readonly CombatEventBus _bus;
        private readonly List<StatModifier> _modifiers = new List<StatModifier>();
        private readonly List<EventSubscription> _subscriptions = new List<EventSubscription>();

        /// <param name="source">来源对象,作为修正器和订阅的来源标记。</param>
        /// <param name="bus">事件总线;只加修正器、不订阅事件时可以为 null。</param>
        public EffectScope(object source, CombatEventBus bus)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            Source = source;
            _bus = bus;
        }

        public object Source { get; }

        public bool IsRevoked { get; private set; }

        /// <summary>以这个来源的名义给一张属性表加修正器。</summary>
        public StatModifier AddModifier(StatSheet sheet, string stat, ModifierKind kind, float value)
        {
            RequireActive();
            if (sheet == null)
            {
                throw new ArgumentNullException(nameof(sheet));
            }

            StatModifier modifier = sheet.Add(stat, kind, value, Source);
            _modifiers.Add(modifier);
            return modifier;
        }

        /// <summary>以这个来源的名义订阅一种战斗事件。</summary>
        public EventSubscription Subscribe<T>(Action<T> handler, int priority = 0) where T : class
        {
            RequireActive();
            if (_bus == null)
            {
                throw new InvalidOperationException("这个生效范围没有事件总线,不能订阅事件。");
            }

            EventSubscription subscription = _bus.Subscribe(handler, Source, priority);
            _subscriptions.Add(subscription);
            return subscription;
        }

        /// <summary>撤销通过这个范围添加的全部修正器和订阅。重复调用无副作用。</summary>
        public void Revoke()
        {
            if (IsRevoked)
            {
                return;
            }

            IsRevoked = true;
            for (int i = 0; i < _modifiers.Count; i++)
            {
                StatModifier modifier = _modifiers[i];
                if (modifier.Owner != null)
                {
                    modifier.Owner.Remove(modifier);
                }
            }

            _modifiers.Clear();
            for (int i = 0; i < _subscriptions.Count; i++)
            {
                _bus.Unsubscribe(_subscriptions[i]);
            }

            _subscriptions.Clear();
        }

        private void RequireActive()
        {
            if (IsRevoked)
            {
                throw new InvalidOperationException("这个生效范围已经撤销。");
            }
        }
    }
}
