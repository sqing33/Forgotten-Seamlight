using System;
using Newtonsoft.Json;
using Shards.Core.Combat;
using Shards.Core.Localization;

namespace Shards.Core.Data
{
    /// <summary>
    /// 状态效果的定义(statuses.json)。持续时间与层数上限是通用字段,
    /// 各状态自己的数值(每跳伤害、每层减速等)写在 values 里,由对应的行为类读取。
    /// </summary>
    public sealed class StatusDef : ContentDef
    {
        /// <summary>持续时间(秒)。每次重新施加时刷新。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Duration { get; set; }

        /// <summary>层数上限。</summary>
        [JsonProperty(Required = Required.Always)]
        public int MaxStacks { get; set; }

        public override Type BehaviorContract
        {
            get { return typeof(IStatusBehavior); }
        }

        public override bool BehaviorRequired
        {
            get { return true; }
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            issues.RequirePositive("duration", Duration);
            if (MaxStacks < 1)
            {
                issues.Invalid("maxStacks", "层数上限至少为 1,当前为 " + MaxStacks);
            }

            if (string.IsNullOrEmpty(DescKey))
            {
                issues.Invalid("descKey", "状态效果必须有说明");
            }
        }

        public override LocArgs CreateLocArgs()
        {
            LocArgs args = base.CreateLocArgs();
            args["duration"] = Duration;
            args["maxStacks"] = MaxStacks;
            return args;
        }
    }
}
