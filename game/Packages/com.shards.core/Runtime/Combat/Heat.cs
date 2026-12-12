using System;
using Newtonsoft.Json;
using Shards.Core.Data;

namespace Shards.Core.Combat
{
    /// <summary>
    /// 枪的热量参数。枪没有弹药数量:连续射击累积热量,热量满后进入强制冷却,停止射击时热量自行消退。
    /// </summary>
    public sealed class HeatDef
    {
        /// <summary>热量上限。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MaxHeat { get; set; }

        /// <summary>每开一枪增加的热量。</summary>
        [JsonProperty(Required = Required.Always)]
        public float HeatPerShot { get; set; }

        /// <summary>停止射击多久之后热量开始消退(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float CoolDelay { get; set; }

        /// <summary>热量每秒消退多少。</summary>
        [JsonProperty(Required = Required.Always)]
        public float CoolPerSecond { get; set; }

        /// <summary>过热后的强制冷却时长(秒),期间不能射击。</summary>
        [JsonProperty(Required = Required.Always)]
        public float OverheatDuration { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".maxHeat", MaxHeat);
            issues.RequirePositive(prefix + ".heatPerShot", HeatPerShot);
            issues.RequireNonNegative(prefix + ".coolDelay", CoolDelay);
            issues.RequirePositive(prefix + ".coolPerSecond", CoolPerSecond);
            issues.RequirePositive(prefix + ".overheatDuration", OverheatDuration);
        }
    }

    /// <summary>
    /// 一把枪的热量状态。不论这把枪是否拿在手里,都要每帧调用 <see cref="Tick"/>,收起的枪照常散热。
    /// </summary>
    public sealed class HeatState
    {
        private readonly CombatUnit _owner;
        private float _sinceLastShot;

        /// <param name="def">热量参数。</param>
        /// <param name="owner">持枪的单位,写进事件里;可以为 null(此时不发事件)。</param>
        public HeatState(HeatDef def, CombatUnit owner)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            Def = def;
            _owner = owner;
        }

        public HeatDef Def { get; }

        /// <summary>当前热量。</summary>
        public float Heat { get; private set; }

        /// <summary>当前热量占上限的比例,0 到 1。界面据此显示热量条。</summary>
        public float Fraction
        {
            get { return Def.MaxHeat > 0f ? Math.Min(1f, Heat / Def.MaxHeat) : 0f; }
        }

        /// <summary>是否处于过热后的强制冷却中。</summary>
        public bool IsOverheated { get; private set; }

        /// <summary>强制冷却还剩多久(秒)。</summary>
        public float OverheatRemaining { get; private set; }

        /// <summary>此刻能否射击。</summary>
        public bool CanFire
        {
            get { return !IsOverheated; }
        }

        /// <summary>散热速度的倍率,1 表示不变。</summary>
        public float CoolRateScale { get; set; } = 1f;

        /// <summary>
        /// 开一枪:增加热量并返回 true。强制冷却中返回 false,这一枪不得射出。
        /// 这一枪让热量达到上限时,枪在射出之后进入强制冷却。
        /// </summary>
        /// <param name="heatScale">这一枪的热量倍率,1 表示不变。</param>
        public bool TryAddShot(float heatScale = 1f)
        {
            if (IsOverheated)
            {
                return false;
            }

            Heat += Def.HeatPerShot * Math.Max(0f, heatScale);
            _sinceLastShot = 0f;
            if (Heat >= Def.MaxHeat)
            {
                Heat = Def.MaxHeat;
                IsOverheated = true;
                OverheatRemaining = Def.OverheatDuration;
                Publish(new GunOverheatedEvent(_owner, this));
            }

            return true;
        }

        /// <summary>经过 dt 秒游戏时间。</summary>
        public void Tick(float dt)
        {
            if (!(dt > 0f))
            {
                return;
            }

            if (IsOverheated)
            {
                // 强制冷却期间热量匀速降到零,结束时恢复射击。
                OverheatRemaining -= dt;
                if (OverheatRemaining <= 0f)
                {
                    OverheatRemaining = 0f;
                    IsOverheated = false;
                    Heat = 0f;
                    _sinceLastShot = 0f;
                    Publish(new GunCooledEvent(_owner, this));
                }
                else
                {
                    Heat = Def.MaxHeat * (OverheatRemaining / Def.OverheatDuration);
                }

                return;
            }

            if (Heat <= 0f)
            {
                return;
            }

            _sinceLastShot += dt;
            if (_sinceLastShot >= Def.CoolDelay)
            {
                Heat = Math.Max(0f, Heat - Def.CoolPerSecond * Math.Max(0f, CoolRateScale) * dt);
            }
        }

        private void Publish<T>(T evt) where T : class
        {
            if (_owner != null)
            {
                _owner.Context.Bus.Publish(evt);
            }
        }
    }

    /// <summary>
    /// 枪的普攻:按住连续射击。每一枪是一条时间轴(射速由它的总时长决定),每开一枪累积热量。
    /// </summary>
    public sealed class GunFireController
    {
        public GunFireController(CombatUnit owner, AttackTimelineDef shot, HeatDef heat)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            if (shot == null)
            {
                throw new ArgumentNullException(nameof(shot));
            }

            Owner = owner;
            Shot = shot;
            Heat = new HeatState(heat, owner);
            Runner = new AttackRunner(owner);
        }

        public CombatUnit Owner { get; }

        /// <summary>一枪的时间轴。</summary>
        public AttackTimelineDef Shot { get; }

        public HeatState Heat { get; }

        public AttackRunner Runner { get; }

        /// <summary>
        /// 经过 dt 秒游戏时间。triggerHeld 表示普攻键是否按着(枪没有拿在手里时传 false,热量照常消退)。
        /// 这一步里开了枪时返回 true,同时发出 <see cref="ShotFiredEvent"/>,由游戏层据此生成投射物。
        /// </summary>
        public bool Tick(float dt, bool triggerHeld)
        {
            Heat.Tick(dt);
            Runner.Tick(dt);

            if (!triggerHeld || Runner.IsRunning || !Heat.CanFire || !Owner.CanAct || Owner.CurrentAction != null)
            {
                return false;
            }

            float heatBefore = Heat.Fraction;
            if (!Runner.Start(Shot))
            {
                return false;
            }

            Heat.TryAddShot();
            Owner.Context.Bus.Publish(new ShotFiredEvent(this, Runner.AttackId, heatBefore));
            return true;
        }
    }

    /// <summary>开了一枪。游戏层据此生成投射物。</summary>
    public sealed class ShotFiredEvent
    {
        public ShotFiredEvent(GunFireController gun, long attackId, float heatFractionBefore)
        {
            Gun = gun;
            AttackId = attackId;
            HeatFractionBefore = heatFractionBefore;
        }

        public GunFireController Gun { get; }

        /// <summary>这一枪的攻击编号。</summary>
        public long AttackId { get; }

        /// <summary>开这一枪之前热量占上限的比例。</summary>
        public float HeatFractionBefore { get; }
    }

    /// <summary>枪过热,进入强制冷却。</summary>
    public sealed class GunOverheatedEvent
    {
        public GunOverheatedEvent(CombatUnit unit, HeatState heat)
        {
            Unit = unit;
            Heat = heat;
        }

        public CombatUnit Unit { get; }

        public HeatState Heat { get; }
    }

    /// <summary>强制冷却结束,枪可以再次射击。</summary>
    public sealed class GunCooledEvent
    {
        public GunCooledEvent(CombatUnit unit, HeatState heat)
        {
            Unit = unit;
            Heat = heat;
        }

        public CombatUnit Unit { get; }

        public HeatState Heat { get; }
    }
}
