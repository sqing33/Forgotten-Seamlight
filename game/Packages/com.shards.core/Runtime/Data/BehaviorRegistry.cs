using System;
using System.Collections.Generic;
using Shards.Core.Combat;

namespace Shards.Core.Data
{
    /// <summary>
    /// behavior 标识到行为类的注册表。数据表里的每条定义用 behavior 字段指向这里注册的一个行为类,
    /// 数值写在数据里,行为写在代码里。
    /// </summary>
    public sealed class BehaviorRegistry
    {
        private sealed class Entry
        {
            public Type Contract;
            public Func<object> Factory;
        }

        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);

        /// <summary>注册一个行为。</summary>
        /// <typeparam name="TContract">这类行为的接口(例如状态效果行为的接口)。</typeparam>
        /// <param name="id">behavior 标识,例如 status.burn。</param>
        /// <param name="factory">创建行为实例的方法。</param>
        public void Register<TContract>(string id, Func<TContract> factory) where TContract : class
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("behavior 标识不能为空。", nameof(id));
            }

            if (factory == null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            if (_entries.ContainsKey(id))
            {
                throw new InvalidOperationException("behavior 标识重复注册:" + id);
            }

            _entries.Add(id, new Entry { Contract = typeof(TContract), Factory = () => factory() });
        }

        public bool Contains(string id)
        {
            return id != null && _entries.ContainsKey(id);
        }

        /// <summary>该标识注册时声明的行为接口;未注册时为 null。</summary>
        public Type GetContract(string id)
        {
            Entry entry;
            return id != null && _entries.TryGetValue(id, out entry) ? entry.Contract : null;
        }

        public IEnumerable<string> Ids
        {
            get { return _entries.Keys; }
        }

        public bool TryCreate<TContract>(string id, out TContract behavior) where TContract : class
        {
            Entry entry;
            if (id != null && _entries.TryGetValue(id, out entry) && typeof(TContract).IsAssignableFrom(entry.Contract))
            {
                behavior = (TContract)entry.Factory();
                return true;
            }

            behavior = null;
            return false;
        }

        public TContract Create<TContract>(string id) where TContract : class
        {
            TContract behavior;
            if (!TryCreate(id, out behavior))
            {
                throw new KeyNotFoundException("没有注册种类为 " + typeof(TContract).Name + " 的 behavior:" + id);
            }

            return behavior;
        }
    }

    /// <summary>规则核心内置行为的注册入口。</summary>
    public static class CoreBehaviors
    {
        /// <summary>创建一份包含规则核心全部内置行为的注册表。</summary>
        public static BehaviorRegistry CreateRegistry()
        {
            var registry = new BehaviorRegistry();
            RegisterAll(registry);
            return registry;
        }

        /// <summary>把规则核心的全部内置行为注册进去。新增行为类时在这里加一行。</summary>
        public static void RegisterAll(BehaviorRegistry registry)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            StatusBehaviors.Register(registry);
            Shards.Core.Enemies.AffixBehaviors.Register(registry);

            // 武器与构筑(任务组 3)
            Shards.Core.Build.BuildBehaviors.Register(registry);
        }
    }
}
