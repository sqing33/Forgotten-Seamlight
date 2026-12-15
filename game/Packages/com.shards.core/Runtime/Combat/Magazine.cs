using System;
using Newtonsoft.Json;
using Shards.Core.Data;

namespace Shards.Core.Combat
{
    /// <summary>枪的普攻弹匣。备弹无限。</summary>
    public sealed class MagazineDef
    {
        [JsonProperty(Required = Required.Always)]
        public int Capacity { get; set; }

        /// <summary>基础换弹时长(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ReloadDuration { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequirePositive(prefix + ".capacity", Capacity);
            issues.RequirePositive(prefix + ".reloadDuration", ReloadDuration);
        }
    }

    /// <summary>每把枪独立持有弹匣。只有换弹完成时才补满,收起后仍推进已开始的换弹。</summary>
    public sealed class MagazineState
    {
        // 按基础速度记录剩余进度,换弹途中改变倍率也不丢失进度。
        private double _reloadWork;

        public MagazineState(MagazineDef def)
        {
            Def = def ?? throw new ArgumentNullException(nameof(def));
            Remaining = Capacity;
        }

        public MagazineDef Def { get; }
        public int Capacity => Def.Capacity;
        public int Remaining { get; private set; }
        public bool IsReloading => _reloadWork > 0;
        public bool CanFire => !IsReloading && Remaining > 0;

        /// <summary>按当前速度完成换弹还需要的游戏时间(秒)。</summary>
        public float ReloadRemaining => IsReloading ? (float)(_reloadWork / ReloadRateScale) : 0f;
        public float ReloadRateScale { get; set; } = 1f;

        internal double ReloadWork => _reloadWork;

        internal void Restore(int remaining, double reloadWork)
        {
            if (remaining < 0 || remaining > Capacity || !(reloadWork >= 0 && reloadWork <= Def.ReloadDuration) ||
                (remaining == 0 && reloadWork == 0) || (remaining == Capacity && reloadWork > 0))
            {
                throw new InvalidOperationException("弹匣余量或换弹进度与配置不符。");
            }

            Remaining = remaining;
            _reloadWork = reloadWork;
        }

        public bool TryFire()
        {
            if (!CanFire)
            {
                return false;
            }

            Remaining--;
            if (Remaining == 0)
            {
                TryReload();
            }

            return true;
        }

        public bool TryReload()
        {
            if (IsReloading || Remaining == Capacity)
            {
                return false;
            }

            _reloadWork = Def.ReloadDuration;
            return true;
        }

        public void Tick(float dt)
        {
            if (!IsReloading || !(dt > 0f))
            {
                return;
            }

            _reloadWork -= dt * ReloadRateScale;
            // 例如 100 次 0.02f 会略小于 2 秒,避免续射推迟一帧。
            if (_reloadWork <= 1e-7 * Def.ReloadDuration)
            {
                _reloadWork = 0;
                Remaining = Capacity;
            }
        }
    }

    /// <summary>枪的普攻按住连续射击,每一枪的时间轴决定射速。</summary>
    public sealed class GunFireController
    {
        public GunFireController(CombatUnit owner, AttackTimelineDef shot, MagazineDef magazine)
        {
            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Shot = shot ?? throw new ArgumentNullException(nameof(shot));
            Magazine = new MagazineState(magazine);
            Runner = new AttackRunner(owner);
        }

        public CombatUnit Owner { get; }
        public AttackTimelineDef Shot { get; }
        public MagazineState Magazine { get; }
        public AttackRunner Runner { get; }

        /// <summary>收起时传入 false。换弹完成后仍按着普攻键就继续射击。</summary>
        public bool Tick(float dt, bool triggerHeld)
        {
            if (!(dt > 0f))
            {
                return false;
            }

            Magazine.Tick(dt);
            Runner.Tick(dt);
            if (!triggerHeld || !Magazine.CanFire || !Runner.Start(Shot))
            {
                return false;
            }

            Magazine.TryFire();
            Owner.Context.Bus.Publish(new ShotFiredEvent(this, Runner.AttackId));
            return true;
        }
    }

    /// <summary>开了一枪。游戏层据此生成投射物。</summary>
    public sealed class ShotFiredEvent
    {
        public ShotFiredEvent(GunFireController gun, long attackId)
        {
            Gun = gun;
            AttackId = attackId;
            MagazineSpentFraction = (float)(gun.Magazine.Capacity - gun.Magazine.Remaining) / gun.Magazine.Capacity;
        }

        public GunFireController Gun { get; }
        public long AttackId { get; }

        /// <summary>本匣已消耗的比例,包含这一发。</summary>
        public float MagazineSpentFraction { get; }
    }
}
