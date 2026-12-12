using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Data;

namespace Shards.Core.Combat
{
    /// <summary>
    /// 剑的普攻连击:依次打出的各段时间轴,最后一段是终结段。两次按键间隔过长时从第一段重新开始。
    /// </summary>
    public sealed class ComboDef
    {
        /// <summary>各段的时间轴,按顺序;最后一段是终结段。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<AttackTimelineDef> Stages { get; set; }

        /// <summary>连击间隔(秒):上一段结束后超过这么久没有再按普攻,连击重置。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ResetInterval { get; set; }

        /// <summary>按键缓冲(秒):上一段还不能接下一段时按下的普攻,在这段时间内会被记住并在可以接的时候打出。</summary>
        [JsonProperty(Required = Required.Always)]
        public float InputBuffer { get; set; }

        /// <summary>终结段的序号。</summary>
        [JsonIgnore]
        public int FinisherIndex
        {
            get { return Stages.Count - 1; }
        }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".resetInterval", ResetInterval);
            issues.RequireNonNegative(prefix + ".inputBuffer", InputBuffer);
            if (Stages == null || Stages.Count < 2)
            {
                issues.Invalid(prefix + ".stages", "连击至少要有两段");
                return;
            }

            for (int i = 0; i < Stages.Count; i++)
            {
                if (Stages[i] == null)
                {
                    issues.Invalid(prefix + ".stages[" + i + "]", "不能为空");
                    return;
                }

                Stages[i].Validate(issues, prefix + ".stages[" + i + "]");
            }

            // 终结段的范围和硬直必须大于前面每一段。
            AttackTimelineDef finisher = Stages[FinisherIndex];
            for (int i = 0; i < FinisherIndex; i++)
            {
                if (!(finisher.Shape.Coverage > Stages[i].Shape.Coverage))
                {
                    issues.Invalid(prefix + ".stages[" + FinisherIndex + "].shape", "终结段的判定范围必须大于第 " + (i + 1) + " 段");
                }

                if (!(finisher.Stagger > Stages[i].Stagger))
                {
                    issues.Invalid(prefix + ".stages[" + FinisherIndex + "].stagger", "终结段的硬直值必须大于第 " + (i + 1) + " 段");
                }
            }
        }
    }

    /// <summary>
    /// 连击状态机:把一次次普攻按键变成依次打出的连击段。
    /// 上一段进行中按下的普攻会被缓冲,到了可以接的时间点自动打出;
    /// 上一段结束后超过连击间隔没有再按,下一次从第一段开始;被硬直打断也从第一段开始。
    /// </summary>
    public sealed class ComboController
    {
        private float _buffer;
        private float _idle;
        private bool _wasRunning;

        public ComboController(CombatUnit owner, ComboDef def)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            if (def.Stages == null || def.Stages.Count == 0)
            {
                throw new ArgumentException("连击至少要有一段。", nameof(def));
            }

            Owner = owner;
            Def = def;
            Runner = new AttackRunner(owner);
            CurrentStage = -1;
        }

        public CombatUnit Owner { get; }

        public ComboDef Def { get; }

        /// <summary>推进当前这一段的时间轴状态机。</summary>
        public AttackRunner Runner { get; }

        /// <summary>正在打的是第几段(从 0 起);没有在攻击时为 -1。</summary>
        public int CurrentStage { get; private set; }

        /// <summary>下一次普攻会打出第几段(从 0 起)。</summary>
        public int NextStage { get; private set; }

        /// <summary>是否正在打某一段。</summary>
        public bool IsAttacking
        {
            get { return Runner.IsRunning; }
        }

        /// <summary>正在打的是否是终结段。</summary>
        public bool IsFinisher
        {
            get { return IsAttacking && CurrentStage == Def.FinisherIndex; }
        }

        /// <summary>
        /// 按下普攻键。能立刻出招时出招并返回 true;上一段还不能接时记入缓冲并返回 false。
        /// </summary>
        public bool Press()
        {
            if (!Owner.CanAct)
            {
                return false;
            }

            if (TryStartNext())
            {
                return true;
            }

            if (Runner.IsRunning)
            {
                _buffer = Def.InputBuffer;
            }

            return false;
        }

        /// <summary>经过 dt 秒游戏时间。</summary>
        public void Tick(float dt)
        {
            if (!(dt > 0f))
            {
                return;
            }

            Runner.Tick(dt);

            if (_wasRunning && !Runner.IsRunning)
            {
                _wasRunning = false;
                CurrentStage = -1;
                _idle = 0f;
                if (Runner.LastEndReason == AttackEndReason.Interrupted)
                {
                    Reset();
                }
            }

            if (_buffer > 0f)
            {
                if (TryStartNext())
                {
                    return;
                }

                _buffer -= dt;
            }

            if (!Runner.IsRunning && NextStage != 0)
            {
                _idle += dt;
                if (_idle > Def.ResetInterval)
                {
                    Reset();
                }
            }
        }

        /// <summary>连击回到第一段,清掉缓冲的按键。不打断正在进行的这一段。</summary>
        public void Reset()
        {
            bool changed = NextStage != 0;
            NextStage = 0;
            _buffer = 0f;
            _idle = 0f;
            if (changed)
            {
                Owner.Context.Bus.Publish(new ComboResetEvent(this));
            }
        }

        private bool TryStartNext()
        {
            if (!Owner.CanAct)
            {
                return false;
            }

            if (Runner.IsRunning)
            {
                if (!Runner.CanCancel(ActionCancelKind.Combo))
                {
                    return false;
                }

                Runner.Cancel(ActionCancelKind.Combo);
            }

            int stage = NextStage;
            if (!Runner.Start(Def.Stages[stage]))
            {
                return false;
            }

            CurrentStage = stage;
            NextStage = stage >= Def.FinisherIndex ? 0 : stage + 1;
            _buffer = 0f;
            _idle = 0f;
            _wasRunning = true;
            Owner.Context.Bus.Publish(new ComboStageStartedEvent(this, stage, stage == Def.FinisherIndex));
            return true;
        }
    }

    /// <summary>打出了连击的一段。</summary>
    public sealed class ComboStageStartedEvent
    {
        public ComboStageStartedEvent(ComboController combo, int stage, bool isFinisher)
        {
            Combo = combo;
            Stage = stage;
            IsFinisher = isFinisher;
        }

        public ComboController Combo { get; }

        /// <summary>第几段,从 0 起。</summary>
        public int Stage { get; }

        /// <summary>是否是终结段。</summary>
        public bool IsFinisher { get; }

        /// <summary>这一段的时间轴。</summary>
        public AttackTimelineDef Timeline
        {
            get { return Combo.Def.Stages[Stage]; }
        }
    }

    /// <summary>连击重置:下一次普攻从第一段开始。</summary>
    public sealed class ComboResetEvent
    {
        public ComboResetEvent(ComboController combo)
        {
            Combo = combo;
        }

        public ComboController Combo { get; }
    }
}
