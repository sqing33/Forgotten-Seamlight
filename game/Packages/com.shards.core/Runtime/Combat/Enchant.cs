using System;
using System.Collections.Generic;

namespace Shards.Core.Combat
{
    /// <summary>元素标识。附魔用它告诉表现层该换哪一种轨迹外观。</summary>
    public static class Elements
    {
        public const string Fire = "fire";
        public const string Frost = "frost";
    }

    /// <summary>命中时附带施加的一个状态。</summary>
    public readonly struct StatusApplication
    {
        public StatusApplication(string statusId, int stacks, float chance)
        {
            StatusId = statusId;
            Stacks = stacks;
            Chance = chance;
        }

        public StatusApplication(string statusId, int stacks) : this(statusId, stacks, 1f)
        {
        }

        public string StatusId { get; }

        public int Stacks { get; }

        /// <summary>施加的概率,0 到 1;1 表示必定施加。</summary>
        public float Chance { get; }
    }

    /// <summary>
    /// 一条元素附魔:带着它的单位用武器攻击命中时,给目标施加对应的状态效果。
    /// 对近战和远程武器同样生效。
    /// </summary>
    public sealed class Enchant
    {
        /// <param name="element">元素标识,见 <see cref="Elements"/>。</param>
        /// <param name="statusId">命中时施加的状态。</param>
        /// <param name="stacks">每次命中施加的层数。</param>
        /// <param name="chance">施加概率,0 到 1。</param>
        /// <param name="source">来源(加成、模组、遗物);来源被撤销时附魔一并移除。</param>
        public Enchant(string element, string statusId, int stacks, float chance, object source)
        {
            if (string.IsNullOrEmpty(element))
            {
                throw new ArgumentException("元素标识不能为空。", nameof(element));
            }

            if (string.IsNullOrEmpty(statusId))
            {
                throw new ArgumentException("状态 id 不能为空。", nameof(statusId));
            }

            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            Element = element;
            StatusId = statusId;
            Stacks = stacks;
            Chance = chance;
            Source = source;
        }

        public string Element { get; }

        public string StatusId { get; }

        public int Stacks { get; }

        public float Chance { get; }

        public object Source { get; }
    }

    /// <summary>一个单位(或一把武器)当前带有的全部附魔。</summary>
    public sealed class EnchantSet
    {
        private readonly List<Enchant> _items = new List<Enchant>();

        public IReadOnlyList<Enchant> Items
        {
            get { return _items; }
        }

        /// <summary>附魔发生变化时触发。表现层据此更换攻击轨迹的外观。</summary>
        public event Action Changed;

        public void Add(Enchant enchant)
        {
            if (enchant == null)
            {
                throw new ArgumentNullException(nameof(enchant));
            }

            _items.Add(enchant);
            RaiseChanged();
        }

        /// <summary>移除来自某个来源的全部附魔,返回移除的条数。</summary>
        public int RemoveSource(object source)
        {
            int removed = _items.RemoveAll(e => Equals(e.Source, source));
            if (removed > 0)
            {
                RaiseChanged();
            }

            return removed;
        }

        /// <summary>当前是否带有某种元素的附魔。</summary>
        public bool HasElement(string element)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Element, element, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>当前带有的元素,去重,按获得先后。</summary>
        public List<string> GetElements()
        {
            var elements = new List<string>();
            for (int i = 0; i < _items.Count; i++)
            {
                if (!elements.Contains(_items[i].Element))
                {
                    elements.Add(_items[i].Element);
                }
            }

            return elements;
        }

        private void RaiseChanged()
        {
            Action handler = Changed;
            if (handler != null)
            {
                handler();
            }
        }
    }
}
