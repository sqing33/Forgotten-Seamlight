using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Stats;

namespace Shards.Core.Weapons
{
    /// <summary>
    /// 玩家手里(或掉在房间里)的一把具体武器:定义、品质、属性表、模组槽,以及推进它各种攻击的状态机。
    /// 属性表挂在角色的属性表下:加在这一层的修正器只影响这一把武器。
    /// 通过 <see cref="WeaponInventory.Create(string, Rarity)"/> 创建。
    /// </summary>
    public sealed class WeaponInstance
    {
        private readonly ModInstance[] _slots;
        private EffectScope _carriedScope;
        private EffectScope _aimScope;

        internal WeaponInstance(PlayerBuild build, string instanceId, WeaponDef def, Rarity quality)
        {
            WeaponQualityDef qualityDef = build.Config.Weapons.Qualities.Get(quality);
            if (qualityDef == null)
            {
                throw new ArgumentException("build.json 里没有配置品质 " + quality + "。", nameof(quality));
            }

            Build = build;
            InstanceId = instanceId;
            Def = def;
            Quality = quality;
            QualityDef = qualityDef;
            SlotIndex = -1;
            _slots = new ModInstance[qualityDef.ModSlots];

            CombatUnit player = build.Player;
            Stats = new StatSheet(player.Stats);
            Stats.SetBase(BuildStatIds.WeaponDamage, def.BaseDamage * qualityDef.DamageScale);
            Stats.SetBase(BuildStatIds.MeleeRange, 1f);
            Stats.SetBase(BuildStatIds.RecoveryTime, 1f);
            Stats.SetBase(BuildStatIds.ReloadRate, 1f);
            Stats.SetBase(BuildStatIds.ProjectilePierce, 0f);
            Stats.SetBase(BuildStatIds.SpellRange, 1f);

            SkillRunner = new AttackRunner(player);
            if (def.Type == WeaponType.Sword)
            {
                Combo = new ComboController(player, def.Combo);
            }
            else
            {
                Gun = new GunFireController(player, def.Shot, def.Magazine);
            }
        }

        public PlayerBuild Build { get; }

        /// <summary>这一局里这把武器的标识,冷却的键用它区分各把武器。</summary>
        public string InstanceId { get; }

        public WeaponDef Def { get; }

        /// <summary>品质。</summary>
        public Rarity Quality { get; }

        /// <summary>这一档品质的参数。</summary>
        public WeaponQualityDef QualityDef { get; }

        public WeaponType Type
        {
            get { return Def.Type; }
        }

        /// <summary>武器类别,模组按它选用近战或远程的实现。</summary>
        public WeaponCategory Category
        {
            get { return Def.Category; }
        }

        /// <summary>这把武器的属性表(上级是角色的属性表)。武器攻击用它结算。</summary>
        public StatSheet Stats { get; }

        /// <summary>模组槽,按槽位;空槽为 null。槽数由品质决定。</summary>
        public IReadOnlyList<ModInstance> Slots
        {
            get { return _slots; }
        }

        /// <summary>模组槽数。</summary>
        public int ModSlotCount
        {
            get { return _slots.Length; }
        }

        /// <summary>剑的普攻连击;不是剑时为 null。</summary>
        public ComboController Combo { get; }

        /// <summary>枪的普攻连射与弹匣;不是枪时为 null。</summary>
        public GunFireController Gun { get; }

        /// <summary>推进武器技能时间轴的状态机。</summary>
        public AttackRunner SkillRunner { get; }

        /// <summary>是否在携带中(占着一个武器栏位)。</summary>
        public bool IsCarried
        {
            get { return SlotIndex >= 0; }
        }

        /// <summary>所在的武器栏位(从 0 起);不在携带中时为 -1。</summary>
        public int SlotIndex { get; private set; }

        /// <summary>是否正拿在手里。</summary>
        public bool IsHeld
        {
            get { return IsCarried && ReferenceEquals(Build.Weapons.Held, this); }
        }

        /// <summary>是否处于瞄准状态(枪)。</summary>
        public bool IsAiming { get; private set; }

        /// <summary>当前的基础伤害(已含品质倍率和修正器)。</summary>
        public float Damage
        {
            get { return Stats.Get(BuildStatIds.WeaponDamage); }
        }

        /// <summary>武器技能冷却的键。</summary>
        public string SkillCooldownKey
        {
            get { return CooldownKeys.WeaponSkill(InstanceId); }
        }

        /// <summary>武器技能的冷却。不论这把武器是否拿在手里都照常计时。</summary>
        public Cooldown SkillCooldown
        {
            get { return Build.Cooldowns.Get(SkillCooldownKey); }
        }

        /// <summary>当前的散布角(度):瞄准时按瞄准参数缩小。不是枪时为 0。</summary>
        public float CurrentSpread
        {
            get
            {
                if (Def.Aim == null)
                {
                    return Def.Spread;
                }

                return IsAiming ? Def.Spread * Def.Aim.SpreadScale : Def.Spread;
            }
        }

        /// <summary>正在进行的那次攻击的状态机;没有攻击在进行时为 null。</summary>
        public AttackRunner ActiveRunner
        {
            get
            {
                if (SkillRunner.IsRunning)
                {
                    return SkillRunner;
                }

                if (Combo != null && Combo.Runner.IsRunning)
                {
                    return Combo.Runner;
                }

                if (Gun != null && Gun.Runner.IsRunning)
                {
                    return Gun.Runner;
                }

                return null;
            }
        }

        /// <summary>某个状态机是否属于这把武器。</summary>
        public bool Owns(AttackRunner runner)
        {
            if (runner == null)
            {
                return false;
            }

            return ReferenceEquals(runner, SkillRunner)
                || (Combo != null && ReferenceEquals(runner, Combo.Runner))
                || (Gun != null && ReferenceEquals(runner, Gun.Runner));
        }

        /// <summary>某个槽位上的模组;空槽返回 null。</summary>
        public ModInstance GetMod(int slot)
        {
            return slot >= 0 && slot < _slots.Length ? _slots[slot] : null;
        }

        /// <summary>这把武器上是否装着某个模组(按定义 id)。</summary>
        public bool HasMod(string modDefId)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] != null && string.Equals(_slots[i].Def.Id, modDefId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>第一个空槽的序号;没有空槽时为 -1。</summary>
        public int FirstEmptySlot()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] == null)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>已装的模组数。</summary>
        public int InstalledModCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (_slots[i] != null)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>
        /// 一条时间轴在这把武器上实际使用的判定形状:近战武器按"近战判定范围"属性放大。
        /// 游戏层在生效窗口里用它做重叠查询。
        /// </summary>
        public HitShapeDef GetHitShape(AttackTimelineDef timeline)
        {
            if (timeline == null)
            {
                throw new ArgumentNullException(nameof(timeline));
            }

            HitShapeDef shape = timeline.Shape;
            if (Category != WeaponCategory.Melee)
            {
                return shape;
            }

            float scale = Stats.Get(BuildStatIds.MeleeRange);
            if (scale == 1f)
            {
                return shape;
            }

            return new HitShapeDef
            {
                Kind = shape.Kind,
                Radius = shape.Radius * scale,
                Angle = shape.Angle,
                Length = shape.Length * scale,
                Width = shape.Width * scale,
                Height = shape.Height,
                Offset = shape.Offset,
            };
        }

        /// <summary>
        /// 为正在进行的这次近战攻击(连击的某一段或武器技能)生成对一个目标的命中参数:
        /// 用这把武器的属性表结算,并带上连击段、是否终结段等信息。没有攻击在进行时抛出异常。
        /// </summary>
        public HitRequest CreateHit(CombatUnit target)
        {
            AttackRunner runner = ActiveRunner;
            if (runner == null)
            {
                throw new InvalidOperationException("这把武器当前没有正在进行的攻击。");
            }

            bool skill = ReferenceEquals(runner, SkillRunner);
            AttackKind kind = Category == WeaponCategory.Melee ? AttackKind.Melee : AttackKind.Ranged;
            HitRequest hit = runner.CreateHit(target, Damage, kind, skill ? AttackAction.WeaponSkill : AttackAction.Normal);
            hit.AttackerStats = Stats;
            hit.Weapon = this;
            hit.IsAimed = IsAiming;
            if (!skill && Combo != null)
            {
                hit.ComboStage = Combo.CurrentStage;
                hit.IsFinisher = Combo.IsFinisher;
            }

            return hit;
        }

        /// <summary>
        /// 生成这把武器打出的一发投射物的规则部分:伤害 = 基础伤害 × damageScale,用这把武器的属性表结算。
        /// </summary>
        public ProjectileState CreateProjectile(long attackId, float damageScale, AttackAction action)
        {
            return new ProjectileState(Build.Player, attackId)
            {
                BaseDamage = Damage * damageScale,
                Action = action,
                AttackerStats = Stats,
                Weapon = this,
                IsAimed = IsAiming,
            };
        }

        /// <summary>
        /// 进入或退出瞄准(枪)。瞄准时精度提高、移动速度降低;瞄准状态下打出的攻击命中弱点时伤害更高
        /// (按开火那一刻是否在瞄准算,见 <see cref="OnDamageStage"/>)。不是枪时返回 false。
        /// </summary>
        internal bool SetAiming(bool aiming)
        {
            if (Def.Aim == null)
            {
                return false;
            }

            if (aiming == IsAiming)
            {
                return true;
            }

            IsAiming = aiming;
            if (aiming)
            {
                _aimScope = new EffectScope(new object(), Build.Context.Bus);
                _aimScope.AddModifier(Build.Player.Stats, StatIds.MoveSpeed, ModifierKind.Multiply, Def.Aim.MoveSpeedScale);
            }
            else if (_aimScope != null)
            {
                _aimScope.Revoke();
                _aimScope = null;
            }

            Build.Context.Bus.Publish(new AimChangedEvent(this, aiming));
            return true;
        }

        /// <summary>把收招时长、换弹速度这些由属性决定的参数同步到状态机上。</summary>
        internal void SyncDerived()
        {
            float recovery = Stats.Get(BuildStatIds.RecoveryTime);
            SkillRunner.RecoveryScale = recovery;
            if (Combo != null)
            {
                Combo.Runner.RecoveryScale = recovery;
            }

            if (Gun != null)
            {
                Gun.Runner.RecoveryScale = recovery;
                Gun.Magazine.ReloadRateScale = Stats.Get(BuildStatIds.ReloadRate);
            }
        }

        /// <summary>经过 dt 秒游戏时间。triggerHeld 表示这把武器正拿在手里且普攻键按着。</summary>
        internal void Tick(float dt, bool triggerHeld)
        {
            SyncDerived();
            SkillRunner.Tick(dt);
            if (Combo != null)
            {
                Combo.Tick(dt);
            }

            if (Gun != null)
            {
                Gun.Tick(dt, triggerHeld);
            }
        }

        /// <summary>停下这把武器正在做的事(换武、被替换时):退出瞄准、取消进行中的攻击、连击回到第一段。</summary>
        internal void StopActions()
        {
            SetAiming(false);
            AttackRunner runner = ActiveRunner;
            if (runner != null)
            {
                runner.Cancel(ActionCancelKind.Combo);
            }

            if (Combo != null)
            {
                Combo.Reset();
            }
        }

        internal void SetMod(int slot, ModInstance mod)
        {
            _slots[slot] = mod;
        }

        /// <summary>进入武器栏位:登记技能冷却,开始监听自己的攻击事件。</summary>
        internal void OnCarried(int slotIndex)
        {
            SlotIndex = slotIndex;
            Build.Cooldowns.Register(SkillCooldownKey, Def.Skill.Cooldown);
            if (_carriedScope == null)
            {
                _carriedScope = new EffectScope(this, Build.Context.Bus);
                if (Gun != null)
                {
                    _carriedScope.Subscribe<ShotFiredEvent>(OnShotFired);
                }

                if (Def.Aim != null)
                {
                    _carriedScope.Subscribe<DamageStageEvent>(OnDamageStage);
                }

                if (Def.Skill.Projectile != null)
                {
                    _carriedScope.Subscribe<AttackPhaseChangedEvent>(OnPhaseChanged);
                }
            }
        }

        /// <summary>换到另一个栏位(携带上限变化时)。</summary>
        internal void MoveToSlot(int slotIndex)
        {
            SlotIndex = slotIndex;
        }

        /// <summary>离开武器栏位(被替换而掉在房间里)。技能冷却保留并继续计时,直到离开房间。</summary>
        internal void OnDropped()
        {
            StopActions();
            SlotIndex = -1;
            if (_carriedScope != null)
            {
                _carriedScope.Revoke();
                _carriedScope = null;
            }
        }

        /// <summary>彻底失去这把武器(离开房间后掉落的武器不再保留)。</summary>
        internal void OnDiscarded()
        {
            Build.Cooldowns.Remove(SkillCooldownKey);
        }

        /// <summary>瞄准状态下打出的攻击命中弱点时,伤害按瞄准参数提高。</summary>
        private void OnDamageStage(DamageStageEvent evt)
        {
            HitRequest hit = evt.Context.Hit;
            if (evt.Stage == DamageStage.Target && hit.IsAimed && hit.HitWeakPoint && ReferenceEquals(hit.Weapon, this))
            {
                evt.Context.Amount *= Def.Aim.WeakPointDamageMultiplier;
            }
        }

        /// <summary>开了一枪:请求生成这一发子弹。</summary>
        private void OnShotFired(ShotFiredEvent evt)
        {
            if (!ReferenceEquals(evt.Gun, Gun))
            {
                return;
            }

            ProjectileState projectile = CreateProjectile(evt.AttackId, Def.Shot.DamageScale, AttackAction.Normal);
            projectile.MagazineSpentFraction = evt.MagazineSpentFraction;
            projectile.Stagger = Def.Shot.Stagger;
            projectile.Knockback = Def.Shot.Knockback;
            Publish(projectile, Def.Projectile);
        }

        /// <summary>武器技能进入生效窗口:请求生成蓄能弹。</summary>
        private void OnPhaseChanged(AttackPhaseChangedEvent evt)
        {
            if (!ReferenceEquals(evt.Attack, SkillRunner) || evt.Current != AttackPhase.Active)
            {
                return;
            }

            AttackTimelineDef timeline = Def.Skill.Timeline;
            ProjectileState projectile = CreateProjectile(SkillRunner.AttackId, timeline.DamageScale, AttackAction.WeaponSkill);
            projectile.Stagger = timeline.Stagger;
            projectile.Knockback = timeline.Knockback;
            Publish(projectile, Def.Skill.Projectile);
        }

        private void Publish(ProjectileState projectile, ProjectileDef def)
        {
            int extraPierce = (int)Math.Round(Stats.Get(BuildStatIds.ProjectilePierce));
            ProjectileSpec spec = ProjectileSpec.From(def, extraPierce);
            if (Category == WeaponCategory.Casting)
            {
                spec.Range *= Stats.Get(BuildStatIds.SpellRange);
            }

            var request = new SpawnProjectileRequest(Build.Player, spec, new[] { projectile })
            {
                Anchor = EffectAnchor.Owner,
                Deviation = CurrentSpread,
            };
            Build.Context.Bus.Publish(request);
        }
    }

    /// <summary>进入或退出瞄准。</summary>
    public sealed class AimChangedEvent
    {
        public AimChangedEvent(WeaponInstance weapon, bool isAiming)
        {
            Weapon = weapon;
            IsAiming = isAiming;
        }

        public WeaponInstance Weapon { get; }

        public bool IsAiming { get; }
    }
}
