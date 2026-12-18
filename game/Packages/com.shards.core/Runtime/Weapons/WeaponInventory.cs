using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Weapons
{
    /// <summary>
    /// 玩家的武器库存:携带上限、各栏位上的武器、手持与切换、拾取与替换、被替换后掉在房间里的武器。
    /// 任一时刻只手持一把;切换只由玩家发起,库存自己不会替玩家换武。
    /// </summary>
    public sealed class WeaponInventory
    {
        private readonly PlayerBuild _build;
        private readonly List<WeaponInstance> _slots = new List<WeaponInstance>();
        private readonly List<WeaponInstance> _dropped = new List<WeaponInstance>();
        private int _nextInstanceId;
        private int _swapTarget = -1;

        internal WeaponInventory(PlayerBuild build)
        {
            _build = build;
            WeaponRulesConfig config = build.Config.Weapons;
            MaxCapacity = config.CarryLimitMax;
            SwapDuration = config.SwapDuration;
            for (int i = 0; i < config.CarryLimit; i++)
            {
                _slots.Add(null);
            }

            HeldIndex = -1;
        }

        /// <summary>武器携带上限(栏位数)。</summary>
        public int Capacity
        {
            get { return _slots.Count; }
        }

        /// <summary>携带上限经过扩容后最多到多少。</summary>
        public int MaxCapacity { get; }

        /// <summary>换武动作的时长(秒)。</summary>
        public float SwapDuration { get; }

        /// <summary>各栏位上的武器,按栏位;空栏位为 null。</summary>
        public IReadOnlyList<WeaponInstance> Slots
        {
            get { return _slots; }
        }

        /// <summary>携带的武器数。</summary>
        public int Count
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _slots.Count; i++)
                {
                    if (_slots[i] != null)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>栏位是否已满。</summary>
        public bool IsFull
        {
            get { return Count >= Capacity; }
        }

        /// <summary>携带的全部武器,按栏位顺序。</summary>
        public List<WeaponInstance> GetCarried()
        {
            var list = new List<WeaponInstance>();
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i] != null)
                {
                    list.Add(_slots[i]);
                }
            }

            return list;
        }

        /// <summary>手持武器所在的栏位;一把武器都没有时为 -1。</summary>
        public int HeldIndex { get; private set; }

        /// <summary>手持的武器;一把武器都没有时为 null。换武动作完成之前,它仍是换武前的那一把。</summary>
        public WeaponInstance Held
        {
            get { return HeldIndex >= 0 ? _slots[HeldIndex] : null; }
        }

        /// <summary>是否正在换武动作中。期间不能攻击,但可以移动和闪避。</summary>
        public bool IsSwapping
        {
            get { return SwapRemaining > 0f; }
        }

        /// <summary>换武动作还剩多久(秒)。</summary>
        public float SwapRemaining { get; private set; }

        /// <summary>换武动作完成后会拿在手里的武器;不在换武时为 null。</summary>
        public WeaponInstance SwapTarget
        {
            get { return IsSwapping && _swapTarget >= 0 ? _slots[_swapTarget] : null; }
        }

        /// <summary>此刻能否用手持的武器攻击(有武器、不在换武动作中、角色能行动)。</summary>
        public bool CanAttack
        {
            get { return Held != null && !IsSwapping && _build.Player.CanAct; }
        }

        /// <summary>普攻键是否按着。枪据此连续射击;由游戏层每帧按输入设置。</summary>
        public bool TriggerHeld { get; set; }

        /// <summary>被替换后掉在当前房间里的武器。离开房间前可以换回来,离开后不再保留。</summary>
        public IReadOnlyList<WeaponInstance> DroppedInRoom
        {
            get { return _dropped; }
        }

        /// <summary>按定义 id 和品质创建一把还没有被拾取的武器(放在房间里供拾取,或作为奖励候选)。</summary>
        public WeaponInstance Create(string weaponDefId, Rarity quality)
        {
            return Create(_build.Content.Weapons.Get(weaponDefId), quality);
        }

        /// <summary>按定义和品质创建一把还没有被拾取的武器。</summary>
        public WeaponInstance Create(WeaponDef def, Rarity quality)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            _nextInstanceId++;
            return new WeaponInstance(_build, "w" + _nextInstanceId, def, quality);
        }

        /// <summary>武器携带上限 +amount(不超过最大上限)。返回实际增加的栏位数。</summary>
        public int RaiseCapacity(int amount)
        {
            int added = 0;
            while (added < amount && _slots.Count < MaxCapacity)
            {
                _slots.Add(null);
                added++;
            }

            if (added > 0)
            {
                _build.NotifyChanged(BuildChangeKind.WeaponCapacityRaised, null);
            }

            return added;
        }

        /// <summary>
        /// 拾取一把武器。有空栏位时直接放进第一个空栏位(手持的武器不变);
        /// 栏位已满时什么都不改变,返回一个待决定的替换:由玩家选一把现有武器替换,或放弃。
        /// </summary>
        public AcquireResult PickUp(WeaponInstance weapon)
        {
            if (weapon == null)
            {
                throw new ArgumentNullException(nameof(weapon));
            }

            if (!ReferenceEquals(weapon.Build, _build))
            {
                throw new ArgumentException("这把武器不属于这份构筑。", nameof(weapon));
            }

            if (weapon.IsCarried)
            {
                return AcquireResult.Rejected(weapon.Def, AcquireRejection.AlreadyOwned);
            }

            int empty = _slots.IndexOf(null);
            if (empty < 0)
            {
                var candidates = new List<object>();
                for (int i = 0; i < _slots.Count; i++)
                {
                    candidates.Add(_slots[i]);
                }

                return AcquireResult.NeedsDecision(new PendingAcquisition(_build, ItemKind.Weapon, weapon.Def, weapon, candidates, null));
            }

            Place(weapon, empty);
            if (HeldIndex < 0)
            {
                // 手里本来没有武器:直接拿起这一把,不算替玩家换武。
                HeldIndex = empty;
                _build.Context.Bus.Publish(new HeldWeaponChangedEvent(null, weapon));
            }

            _build.NotifyChanged(BuildChangeKind.WeaponPickedUp, weapon);
            return AcquireResult.Acquired(weapon.Def, weapon);
        }

        /// <summary>
        /// 用一把新武器替换携带的一把武器。被替换的武器掉在当前房间里,它上面的模组自动卸下并回到模组储备。
        /// 返回被替换下来的那把武器。储备不足或所选丢弃项无效时返回 null，构筑不变。
        /// </summary>
        public WeaponInstance Replace(WeaponInstance existing, WeaponInstance replacement,
            IReadOnlyList<ModInstance> discards = null)
        {
            if (existing == null)
            {
                throw new ArgumentNullException(nameof(existing));
            }

            if (replacement == null)
            {
                throw new ArgumentNullException(nameof(replacement));
            }

            if (!existing.IsCarried || !ReferenceEquals(_slots[existing.SlotIndex], existing))
            {
                throw new InvalidOperationException("要替换的武器不在携带中。");
            }

            if (replacement.IsCarried || replacement.Build != _build)
            {
                throw new InvalidOperationException("新武器已经在携带中或不属于当前构筑。");
            }

            if (!_build.Mods.MakeRoom(existing, discards)) return null;

            int slot = existing.SlotIndex;
            bool wasHeld = slot == HeldIndex;

            // 模组自动卸下并回到储备,一个都不丢。
            _build.Mods.ReturnAllToReserve(existing);
            existing.OnDropped();
            _slots[slot] = null;
            _dropped.Add(existing);

            Place(replacement, slot);
            if (wasHeld)
            {
                // 同一个栏位换了一把武器:新武器直接在手里,但要经过一次换武动作才能攻击。
                _build.Context.Bus.Publish(new HeldWeaponChangedEvent(existing, replacement));
                if (!IsSwapping)
                {
                    BeginSwap(slot);
                }
            }

            _build.NotifyChanged(BuildChangeKind.WeaponReplaced, replacement);
            _build.Context.Bus.Publish(new WeaponDroppedEvent(existing, replacement));
            return existing;
        }

        /// <summary>切换到下一把携带的武器(按栏位顺序循环)。没有别的武器可换时返回 false。</summary>
        public bool SwitchNext()
        {
            return SwitchBy(1);
        }

        /// <summary>切换到上一把携带的武器(按栏位顺序循环)。</summary>
        public bool SwitchPrevious()
        {
            return SwitchBy(-1);
        }

        /// <summary>
        /// 按栏位直接选择(从 0 起)。栏位为空、越界,或已经是要拿的那一把时返回 false。
        /// 换武动作中再次切换会改换目标并重新计时;切回手里原来那一把则直接取消换武。
        /// </summary>
        public bool SwitchTo(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slots.Count || _slots[slotIndex] == null || _build.Player.IsDead)
            {
                return false;
            }

            if (IsSwapping)
            {
                if (slotIndex == _swapTarget)
                {
                    return false;
                }

                if (slotIndex == HeldIndex)
                {
                    SwapRemaining = 0f;
                    _swapTarget = -1;
                    _build.Context.Bus.Publish(new WeaponSwapCancelledEvent(Held));
                    return true;
                }
            }
            else if (slotIndex == HeldIndex)
            {
                return false;
            }

            WeaponInstance held = Held;
            if (held != null)
            {
                held.StopActions();
                if (held.Type == WeaponType.Sword && _build.Player.Guard != null)
                {
                    _build.Player.Guard.Release();
                }
            }

            BeginSwap(slotIndex);
            return true;
        }

        /// <summary>
        /// 按下普攻键。手持剑时打出(或缓冲)下一段连击;枪的普攻是按住连射,用 <see cref="TriggerHeld"/>。
        /// 这次按键立刻出了招时返回 true。
        /// </summary>
        public bool PressNormal()
        {
            if (!CanAttack || Held.Combo == null)
            {
                return false;
            }

            Held.SyncDerived();
            return Held.Combo.Press();
        }

        /// <summary>手持枪时可在射击收招期间换弹,不打断当前动作或瞄准。</summary>
        public bool TryReload()
        {
            if (!CanAttack || Held.Gun == null)
            {
                return false;
            }

            Held.SyncDerived();
            return Held.Gun.Magazine.TryReload();
        }

        /// <summary>按下专属动作键:持剑时格挡(支持弹反),持枪时进入瞄准。换武动作中无效。</summary>
        public bool BeginSpecial()
        {
            if (!CanAttack)
            {
                return false;
            }

            if (Held.Type == WeaponType.Sword || Held.Type == WeaponType.Club)
            {
                if (Held.Type == WeaponType.Club)
                {
                    return Held.BeginChargedSpecial();
                }

                return _build.Player.Guard != null && _build.Player.Guard.TryPress();
            }

            if (Held.Type == WeaponType.Staff && Held.Special != null)
            {
                return Held.BeginChargedSpecial();
            }

            return Held.SetAiming(true);
        }

        /// <summary>松开专属动作键。</summary>
        public void EndSpecial()
        {
            WeaponInstance held = Held;
            if (held == null)
            {
                return;
            }

            if (held.Type == WeaponType.Sword)
            {
                if (_build.Player.Guard != null)
                {
                    _build.Player.Guard.Release();
                }

                return;
            }

            if ((held.Type == WeaponType.Club || held.Type == WeaponType.Staff) && held.Special != null)
            {
                held.EndChargedSpecial();
                return;
            }

            held.SetAiming(false);
        }

        /// <summary>
        /// 按下武器技能键。技能不在冷却中且此刻能出招时释放并进入冷却;
        /// 冷却中会发出"仍在冷却"的事件并返回 false。
        /// </summary>
        public bool TryUseSkill()
        {
            if (!CanAttack)
            {
                return false;
            }

            WeaponInstance weapon = Held;
            CooldownBook cooldowns = _build.Cooldowns;
            if (!cooldowns.IsReady(weapon.SkillCooldownKey))
            {
                // 让冷却簿发出"被拒绝"的事件,界面据此提示仍在冷却。
                cooldowns.TryTrigger(weapon.SkillCooldownKey);
                return false;
            }

            // 正在打的普攻到了可以接下一段的时间点时,可以用武器技能取消它。
            CombatUnit player = _build.Player;
            if (player.CurrentAction != null)
            {
                AttackRunner normal = weapon.ActiveRunner;
                if (normal == null || !ReferenceEquals(player.CurrentAction, normal) || !normal.CanCancel(ActionCancelKind.Combo))
                {
                    return false;
                }

                normal.Cancel(ActionCancelKind.Combo);
            }

            weapon.SyncDerived();
            if (!weapon.SkillRunner.Start(weapon.Def.Skill.Timeline))
            {
                return false;
            }

            cooldowns.TryTrigger(weapon.SkillCooldownKey, weapon.Stats.Get(StatIds.WeaponSkillCooldown));
            _build.Context.Bus.Publish(new WeaponSkillUsedEvent(weapon));
            return true;
        }

        /// <summary>
        /// 一把武器(掉落物或候选)与当前手持武器的对比:它的类型、品质、基础数值、三种操作的说明和模组槽数,
        /// 以及逐项数值相对手持武器是更高还是更低。玩家靠近可拾取的武器或在三选一界面查看武器时显示。
        /// </summary>
        public WeaponComparison Compare(WeaponInstance candidate)
        {
            WeaponInstance held = Held;
            return WeaponComparer.Compare(candidate, ReferenceEquals(held, candidate) ? null : held);
        }

        /// <summary>按哪个状态机找到它所属的那把携带中的武器;找不到时返回 null。</summary>
        public WeaponInstance FindByRunner(AttackRunner runner)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i] != null && _slots[i].Owns(runner))
                {
                    return _slots[i];
                }
            }

            return null;
        }

        /// <summary>离开房间:掉在房间里的武器不再保留。</summary>
        public void LeaveRoom()
        {
            for (int i = 0; i < _dropped.Count; i++)
            {
                _dropped[i].OnDiscarded();
            }

            _dropped.Clear();
        }

        /// <summary>经过 dt 秒游戏时间:推进换武动作和每一把武器的状态(收起的枪继续换弹)。</summary>
        internal void Tick(float dt)
        {
            if (!(dt > 0f))
            {
                return;
            }

            if (IsSwapping)
            {
                SwapRemaining -= dt;
                if (SwapRemaining <= 0f)
                {
                    CompleteSwap();
                }
            }

            WeaponInstance held = Held;
            bool canFire = CanAttack && TriggerHeld;
            for (int i = 0; i < _slots.Count; i++)
            {
                WeaponInstance weapon = _slots[i];
                if (weapon != null)
                {
                    weapon.Tick(dt, canFire && ReferenceEquals(weapon, held));
                }
            }

            for (int i = 0; i < _dropped.Count; i++)
            {
                _dropped[i].Tick(dt, false);
            }
        }

        private bool SwitchBy(int direction)
        {
            int from = IsSwapping && _swapTarget >= 0 ? _swapTarget : HeldIndex;
            if (from < 0)
            {
                return false;
            }

            int count = _slots.Count;
            for (int step = 1; step < count; step++)
            {
                int index = ((from + direction * step) % count + count) % count;
                if (_slots[index] != null)
                {
                    return SwitchTo(index);
                }
            }

            return false;
        }

        private void Place(WeaponInstance weapon, int slot)
        {
            _slots[slot] = weapon;
            _dropped.Remove(weapon);
            weapon.OnCarried(slot);
        }

        /// <summary>断点恢复:把某个栏位替换成快照里的武器,旧对象不计入房间掉落。</summary>
        internal void RestoreSlot(int slot, WeaponInstance weapon)
        {
            if (slot < 0 || slot >= _slots.Count)
            {
                throw new InvalidOperationException("存档中的武器栏位无效。");
            }

            if (weapon == null)
            {
                throw new ArgumentNullException(nameof(weapon));
            }

            WeaponInstance old = _slots[slot];
            if (old != null && !ReferenceEquals(old, weapon))
            {
                old.OnDiscarded();
                _dropped.Remove(old);
            }

            Place(weapon, slot);
        }

        internal void RestoreHeld(int index)
        {
            if (index < 0 || index >= _slots.Count || _slots[index] == null)
            {
                throw new InvalidOperationException("存档中的手持武器栏位无效。");
            }

            HeldIndex = index;
        }

        private void BeginSwap(int target)
        {
            WeaponInstance from = Held;
            _swapTarget = target;
            SwapRemaining = SwapDuration;
            _build.Context.Bus.Publish(new WeaponSwapStartedEvent(from, _slots[target], SwapDuration));
            if (!(SwapRemaining > 0f))
            {
                CompleteSwap();
            }
        }

        private void CompleteSwap()
        {
            SwapRemaining = 0f;
            int target = _swapTarget;
            _swapTarget = -1;
            if (target < 0 || _slots[target] == null)
            {
                return;
            }

            WeaponInstance previous = Held;
            HeldIndex = target;
            WeaponInstance current = _slots[target];
            if (!ReferenceEquals(previous, current))
            {
                _build.Context.Bus.Publish(new HeldWeaponChangedEvent(previous, current));
            }

            _build.Context.Bus.Publish(new WeaponSwapCompletedEvent(current));
        }
    }

    /// <summary>换武动作开始。期间不能攻击,但可以移动和闪避。</summary>
    public sealed class WeaponSwapStartedEvent
    {
        public WeaponSwapStartedEvent(WeaponInstance from, WeaponInstance to, float duration)
        {
            From = from;
            To = to;
            Duration = duration;
        }

        /// <summary>换武前手里的武器。</summary>
        public WeaponInstance From { get; }

        /// <summary>换武完成后会拿在手里的武器。</summary>
        public WeaponInstance To { get; }

        /// <summary>换武动作的时长(秒)。</summary>
        public float Duration { get; }
    }

    /// <summary>换武动作完成,可以用新的手持武器攻击了。</summary>
    public sealed class WeaponSwapCompletedEvent
    {
        public WeaponSwapCompletedEvent(WeaponInstance held)
        {
            Held = held;
        }

        public WeaponInstance Held { get; }
    }

    /// <summary>换武动作被取消(换武途中又切回了原来那一把)。</summary>
    public sealed class WeaponSwapCancelledEvent
    {
        public WeaponSwapCancelledEvent(WeaponInstance held)
        {
            Held = held;
        }

        public WeaponInstance Held { get; }
    }

    /// <summary>手持的武器变了。界面据此更新手持武器、弹匣指示等;表现层据此更换手持模型。</summary>
    public sealed class HeldWeaponChangedEvent
    {
        public HeldWeaponChangedEvent(WeaponInstance previous, WeaponInstance current)
        {
            Previous = previous;
            Current = current;
        }

        public WeaponInstance Previous { get; }

        public WeaponInstance Current { get; }
    }

    /// <summary>一把武器被替换下来,掉在当前房间里。游戏层据此在场景里生成可以换回的掉落物。</summary>
    public sealed class WeaponDroppedEvent
    {
        public WeaponDroppedEvent(WeaponInstance dropped, WeaponInstance replacedBy)
        {
            Dropped = dropped;
            ReplacedBy = replacedBy;
        }

        public WeaponInstance Dropped { get; }

        public WeaponInstance ReplacedBy { get; }
    }

    /// <summary>释放了武器技能。</summary>
    public sealed class WeaponSkillUsedEvent
    {
        public WeaponSkillUsedEvent(WeaponInstance weapon)
        {
            Weapon = weapon;
        }

        public WeaponInstance Weapon { get; }
    }
}
