using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Shards.Core.Localization;

namespace Shards.Core.Data
{
    /// <summary>
    /// 一条内容定义(D4)。每条定义有稳定的字符串 id、数值字段、稀有度、标签、本地化键和一个 behavior 标识。
    /// 具体的表在此基础上加自己的字段。
    /// </summary>
    public abstract class ContentDef
    {
        /// <summary>稳定的字符串 id,全部表共用一个 id 空间,例如 mod.split。</summary>
        [JsonProperty(Required = Required.Always)]
        public string Id { get; set; }

        /// <summary>名称的本地化键。</summary>
        [JsonProperty(Required = Required.Always)]
        public string NameKey { get; set; }

        /// <summary>说明的本地化键。</summary>
        public string DescKey { get; set; }

        public Rarity? Rarity { get; set; }

        /// <summary>标签 id 列表,引用 tags 表。</summary>
        public List<string> Tags { get; set; } = new List<string>();

        /// <summary>行为标识,对应 <see cref="BehaviorRegistry"/> 里注册的一个行为类。</summary>
        public string Behavior { get; set; }

        /// <summary>数值字段。行为类按名字从这里读数值。</summary>
        public Dictionary<string, float> Values { get; set; } = new Dictionary<string, float>();

        public bool HasValue(string key)
        {
            return Values != null && Values.ContainsKey(key);
        }

        /// <summary>读取一个数值字段;不存在时抛出带定义 id 的异常。</summary>
        public float GetValue(string key)
        {
            float value;
            if (Values == null || !Values.TryGetValue(key, out value))
            {
                throw new KeyNotFoundException("定义 " + Id + " 缺少数值字段 " + key);
            }

            return value;
        }

        /// <summary>读取一个数值字段;不存在时返回给定的缺省值。</summary>
        public float GetValue(string key, float fallback)
        {
            float value;
            return Values != null && Values.TryGetValue(key, out value) ? value : fallback;
        }

        /// <summary>这类定义的 behavior 必须实现的接口;不限制时为 null。</summary>
        [JsonIgnore]
        public virtual Type BehaviorContract
        {
            get { return null; }
        }

        /// <summary>这类定义是否必须填写 behavior。</summary>
        [JsonIgnore]
        public virtual bool BehaviorRequired
        {
            get { return false; }
        }

        /// <summary>列出这条定义对其他定义的全部引用,供校验"引用存在"。</summary>
        public virtual void CollectReferences(ContentReferenceCollector references)
        {
            if (Tags == null)
            {
                return;
            }

            for (int i = 0; i < Tags.Count; i++)
            {
                references.Add(ContentTables.Tags, Tags[i], "tags[" + i + "]");
            }
        }

        /// <summary>列出这条定义用到的全部本地化键,供校验"本地化键存在"。</summary>
        public virtual void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
            keys.Add(NameKey, "nameKey");
            keys.Add(DescKey, "descKey");
            if (Rarity.HasValue)
            {
                keys.Add(Rarities.NameKey(Rarity.Value), "rarity");
            }
        }

        /// <summary>这类定义自己的取值规则。</summary>
        public virtual void Validate(ContentIssueReporter issues)
        {
        }

        /// <summary>
        /// 说明文本可以引用的参数:全部数值字段,键就是字段名。界面显示说明时把它传给本地化查表,
        /// 这样说明里的数字始终来自数据。启动校验会检查说明里的每个占位符都能在这里找到。
        /// </summary>
        public virtual LocArgs CreateLocArgs()
        {
            var args = new LocArgs();
            if (Values != null)
            {
                foreach (KeyValuePair<string, float> pair in Values)
                {
                    args[pair.Key] = pair.Value;
                }
            }

            return args;
        }

        /// <summary>
        /// 列出这条定义的全部说明文本,以及每一段可以引用的参数,供校验"说明里的每个占位符都有数据"。
        /// 缺省只有 descKey;有多段说明的定义(模组按武器类别、加成按等级、标签按共鸣档)重写它。
        /// </summary>
        public virtual void CollectDescriptions(DescriptionCollector descriptions)
        {
            descriptions.Add(DescKey, "descKey", CreateLocArgs());
        }
    }

    /// <summary>一段说明文本:本地化键、发出它的字段、它可以引用的参数。</summary>
    public readonly struct DescriptionEntry
    {
        public DescriptionEntry(string key, string field, LocArgs args)
        {
            Key = key;
            Field = field;
            Args = args;
        }

        public string Key { get; }

        public string Field { get; }

        public LocArgs Args { get; }
    }

    public sealed class DescriptionCollector
    {
        private readonly List<DescriptionEntry> _items = new List<DescriptionEntry>();

        public IReadOnlyList<DescriptionEntry> Items
        {
            get { return _items; }
        }

        /// <summary>登记一段说明。键为空表示该字段没填,不登记。</summary>
        public void Add(string key, string field, LocArgs args)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            _items.Add(new DescriptionEntry(key, field, args ?? new LocArgs()));
        }
    }

    /// <summary>
    /// 行为类对自己所用定义的检查(例如需要哪些数值字段)。实现了它的行为会在启动校验时被调用,
    /// 缺数值的问题在启动时报出,而不是等到战斗中第一次触发才暴露。
    /// </summary>
    public interface IBehaviorValidation
    {
        void ValidateDef(ContentDef def, ContentIssueReporter issues);
    }

    /// <summary>
    /// 单例的参数文件(例如战斗调优参数)。文件内容是一个对象而不是定义数组,
    /// 但同样参加"引用存在、本地化键存在、取值合规"的启动校验。
    /// </summary>
    public interface IContentConfig
    {
        void CollectReferences(ContentReferenceCollector references);

        void CollectLocalizationKeys(LocalizationKeyCollector keys);

        void Validate(ContentIssueReporter issues);
    }

    /// <summary>对另一条定义的引用。</summary>
    public readonly struct ContentReference
    {
        public ContentReference(string targetTable, string targetId, string field)
        {
            TargetTable = targetTable;
            TargetId = targetId;
            Field = field;
        }

        /// <summary>被引用的表名,见 <see cref="ContentTables"/>。</summary>
        public string TargetTable { get; }

        public string TargetId { get; }

        /// <summary>发出引用的字段,用于报错。</summary>
        public string Field { get; }
    }

    public sealed class ContentReferenceCollector
    {
        private readonly List<ContentReference> _items = new List<ContentReference>();

        public IReadOnlyList<ContentReference> Items
        {
            get { return _items; }
        }

        /// <summary>登记一条引用。id 为空表示该字段没填,不算引用。</summary>
        public void Add(string targetTable, string targetId, string field)
        {
            if (string.IsNullOrEmpty(targetId))
            {
                return;
            }

            _items.Add(new ContentReference(targetTable, targetId, field));
        }
    }

    public sealed class LocalizationKeyCollector
    {
        private readonly List<KeyValuePair<string, string>> _items = new List<KeyValuePair<string, string>>();

        /// <summary>键与发出它的字段名。</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Items
        {
            get { return _items; }
        }

        /// <summary>登记一个本地化键。键为空表示该字段没填,不登记。</summary>
        public void Add(string key, string field)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            _items.Add(new KeyValuePair<string, string>(key, field));
        }
    }

    /// <summary>定义在自检时用它报告问题,表名和 id 已经带好。</summary>
    public sealed class ContentIssueReporter
    {
        private readonly List<ContentIssue> _issues;
        private readonly string _table;
        private readonly string _id;

        public ContentIssueReporter(List<ContentIssue> issues, string table, string id)
        {
            _issues = issues;
            _table = table;
            _id = id;
        }

        public void Invalid(string field, string message)
        {
            _issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, _table, _id, field, message));
        }

        /// <summary>要求数值大于 0。</summary>
        public void RequirePositive(string field, float value)
        {
            if (!(value > 0f))
            {
                Invalid(field, "必须大于 0,当前为 " + Format(value));
            }
        }

        /// <summary>要求数值不小于 0。</summary>
        public void RequireNonNegative(string field, float value)
        {
            if (!(value >= 0f))
            {
                Invalid(field, "不能为负,当前为 " + Format(value));
            }
        }

        /// <summary>要求数值落在闭区间内。</summary>
        public void RequireRange(string field, float value, float min, float max)
        {
            if (!(value >= min && value <= max))
            {
                Invalid(field, "必须在 " + Format(min) + " 到 " + Format(max) + " 之间,当前为 " + Format(value));
            }
        }

        private static string Format(float value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
