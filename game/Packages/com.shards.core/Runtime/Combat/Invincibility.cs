using System;
using System.Collections.Generic;

namespace Shards.Core.Combat
{
    /// <summary>无敌标记的来源名。</summary>
    public static class InvincibilitySources
    {
        /// <summary>闪避的无敌时间。</summary>
        public const string Dodge = "dodge";

        /// <summary>受击保护。</summary>
        public const string HurtProtection = "hurtProtection";

        /// <summary>换房间的视角过渡。</summary>
        public const string Transition = "transition";

        /// <summary>Boss 转阶段演出。</summary>
        public const string PhaseChange = "phaseChange";

        /// <summary>复活后的短暂无敌(WP-05)。</summary>
        public const string Revive = "revive";
    }

    /// <summary>
    /// 一个单位的无敌标记。可以同时有多个来源,任何一个还在就处于无敌状态。
    /// 无敌的单位不受伤害、不被硬直或击退,攻击穿过它而不消失。
    /// </summary>
    public sealed class InvincibilityState
    {
        private sealed class Entry
        {
            public string Source;
            public bool Timed;
            public float Remaining;
        }

        private readonly List<Entry> _entries = new List<Entry>();

        /// <summary>当前是否无敌。</summary>
        public bool IsActive
        {
            get { return _entries.Count > 0; }
        }

        /// <summary>某个来源的无敌标记是否还在。</summary>
        public bool Has(string source)
        {
            return Find(source) != null;
        }

        /// <summary>加一个不限时的无敌标记,直到调用 <see cref="Remove"/>。</summary>
        public void Add(string source)
        {
            Entry entry = FindOrCreate(source);
            entry.Timed = false;
            entry.Remaining = 0f;
        }

        /// <summary>
        /// 加一个限时的无敌标记。同一来源已有限时标记时取较长的剩余时间;已有不限时标记时保持不限时。
        /// </summary>
        public void Add(string source, float duration)
        {
            if (!(duration > 0f))
            {
                return;
            }

            Entry existing = Find(source);
            if (existing == null)
            {
                Entry entry = FindOrCreate(source);
                entry.Timed = true;
                entry.Remaining = duration;
            }
            else if (existing.Timed)
            {
                existing.Remaining = Math.Max(existing.Remaining, duration);
            }
        }

        /// <summary>移除某个来源的无敌标记。</summary>
        public bool Remove(string source)
        {
            Entry entry = Find(source);
            return entry != null && _entries.Remove(entry);
        }

        /// <summary>某个来源的限时标记还剩多久(秒);没有或不限时时为 0。</summary>
        public float Remaining(string source)
        {
            Entry entry = Find(source);
            return entry != null && entry.Timed ? entry.Remaining : 0f;
        }

        internal void Tick(float dt)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                if (!entry.Timed)
                {
                    continue;
                }

                entry.Remaining -= dt;
                if (entry.Remaining <= 0f)
                {
                    _entries.RemoveAt(i);
                }
            }
        }

        private Entry Find(string source)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].Source, source, StringComparison.Ordinal))
                {
                    return _entries[i];
                }
            }

            return null;
        }

        private Entry FindOrCreate(string source)
        {
            if (string.IsNullOrEmpty(source))
            {
                throw new ArgumentException("无敌标记必须带来源名。", nameof(source));
            }

            Entry entry = Find(source);
            if (entry == null)
            {
                entry = new Entry { Source = source };
                _entries.Add(entry);
            }

            return entry;
        }
    }
}
