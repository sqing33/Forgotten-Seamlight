using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Weapons;

namespace Shards.Core.Build
{
    /// <summary>
    /// 模组的行为。一个模组行为类为近战、远程各提供一个实现(施法类留给后续阶段),
    /// 装到武器上时按武器类别选用。实现里只通过 <see cref="ModContext.Effects"/> 添加修正器和订阅,
    /// 并且只作用于 <see cref="ModContext.Weapon"/> 这一把武器;模组被卸下时这些效果自动撤销。
    /// </summary>
    public interface IModBehavior : IBehaviorValidation
    {
        /// <summary>模组装到了一把武器上。</summary>
        void Install(ModContext context);
    }

    /// <summary>模组行为类的基类:按武器类别分发到近战、远程或施法的实现。</summary>
    public abstract class ModBehavior : IModBehavior
    {
        public void Install(ModContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            switch (context.Weapon.Category)
            {
                case WeaponCategory.Melee:
                    InstallMelee(context);
                    break;
                case WeaponCategory.Ranged:
                    InstallRanged(context);
                    break;
                default:
                    InstallCasting(context);
                    break;
            }
        }

        public virtual void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
        }

        /// <summary>装在近战武器上的实现。</summary>
        protected abstract void InstallMelee(ModContext context);

        /// <summary>装在远程武器上的实现。</summary>
        protected abstract void InstallRanged(ModContext context);

        /// <summary>装在施法武器上的实现。第一阶段没有施法武器,缺省什么都不做;后续阶段在各模组里重写它。</summary>
        protected virtual void InstallCasting(ModContext context)
        {
        }
    }

    /// <summary>行为类拿到的环境的公共部分。</summary>
    public abstract class ItemContext
    {
        protected ItemContext(PlayerBuild build, ItemEffects effects)
        {
            Build = build;
            Effects = effects;
        }

        public PlayerBuild Build { get; }

        /// <summary>这件物品名下的效果。只通过它添加修正器、订阅和附魔。</summary>
        public ItemEffects Effects { get; }

        public CombatContext Combat
        {
            get { return Build.Context; }
        }

        public CombatEventBus Bus
        {
            get { return Build.Context.Bus; }
        }

        /// <summary>玩家角色。</summary>
        public CombatUnit Player
        {
            get { return Build.Player; }
        }

        /// <summary>读取这件物品的一个数值字段。</summary>
        public abstract float Value(string key);
    }

    /// <summary>
    /// 品质固有行为(目前用于传说品质):装在一把武器实例上的效果,随这把武器进入构筑时生效,
    /// 武器离开构筑(被替换、丢弃)时随 <see cref="ItemEffects.Revoke"/> 一并撤销,不作用到角色或别的武器。
    /// </summary>
    public interface IWeaponIntrinsicBehavior : IBehaviorValidation
    {
        void Install(WeaponIntrinsicContext context);
    }

    /// <summary>武器固有行为类拿到的环境。</summary>
    public sealed class WeaponIntrinsicContext : ItemContext
    {
        internal WeaponIntrinsicContext(PlayerBuild build, WeaponInstance weapon, WeaponIntrinsicDef intrinsic, ItemEffects effects)
            : base(build, effects)
        {
            Weapon = weapon;
            Intrinsic = intrinsic;
        }

        /// <summary>固有效果所在的武器实例。</summary>
        public WeaponInstance Weapon { get; }

        /// <summary>这一档品质的固有效果定义。</summary>
        public WeaponIntrinsicDef Intrinsic { get; }

        public override float Value(string key)
        {
            return Intrinsic.GetValue(key);
        }
    }

    /// <summary>模组行为类拿到的环境。</summary>
    public sealed class ModContext : ItemContext
    {
        internal ModContext(PlayerBuild build, ModInstance mod, WeaponInstance weapon, ItemEffects effects) : base(build, effects)
        {
            Mod = mod;
            Weapon = weapon;
        }

        public ModInstance Mod { get; }

        public ModDef Def
        {
            get { return Mod.Def; }
        }

        /// <summary>模组所在的武器。模组只影响这一把。</summary>
        public WeaponInstance Weapon { get; }

        public override float Value(string key)
        {
            return Mod.Def.GetValue(key);
        }
    }

    /// <summary>玩家持有的一个模组:装在某把武器的某个槽里,或者放在储备里。</summary>
    public sealed class ModInstance
    {
        internal ModInstance(ModDef def)
        {
            Def = def;
            SlotIndex = -1;
        }

        public ModDef Def { get; }

        /// <summary>所在的武器;在储备里时为 null。</summary>
        public WeaponInstance InstalledOn { get; internal set; }

        /// <summary>所在的槽位;在储备里时为 -1。</summary>
        public int SlotIndex { get; internal set; }

        public bool IsInstalled
        {
            get { return InstalledOn != null; }
        }

        /// <summary>装在武器上时生效的效果;在储备里时为 null。</summary>
        internal ItemEffects Effects { get; set; }
    }

    /// <summary>一个可以装模组的位置。</summary>
    public readonly struct ModSlotRef
    {
        public ModSlotRef(WeaponInstance weapon, int slot)
        {
            Weapon = weapon;
            Slot = slot;
        }

        public WeaponInstance Weapon { get; }

        public int Slot { get; }
    }

    /// <summary>一次模组拆装操作的结果。</summary>
    public enum ModChangeResult
    {
        Ok = 0,

        /// <summary>房间里还有存活的敌人,战斗中不能拆装模组。</summary>
        InCombat = 1,

        /// <summary>目标槽位已经装着模组:先卸下它,或者用替换。</summary>
        SlotOccupied = 2,

        /// <summary>这把武器上已经装着同一个模组。</summary>
        DuplicateOnWeapon = 3,

        /// <summary>模组储备已满,放不下卸下来的模组。</summary>
        ReserveFull = 4,

        /// <summary>槽位不存在。</summary>
        InvalidSlot = 5,

        /// <summary>这个模组不在玩家手里。</summary>
        NotOwned = 6,

        /// <summary>这把武器不在携带中。</summary>
        WeaponNotCarried = 7,
    }

    /// <summary>
    /// 玩家持有的全部模组:装在武器上的和放在储备里的,以及装上、卸下、在武器之间移动这些操作。
    /// 当前房间有存活的敌人时不能拆装;同一个模组在同一把武器上不能重复装。
    /// </summary>
    public sealed class ModLoadout
    {
        private readonly PlayerBuild _build;
        private readonly List<ModInstance> _reserve = new List<ModInstance>();

        internal ModLoadout(PlayerBuild build)
        {
            _build = build;
            ReserveLimit = build.Config.Mods.ReserveLimit;
        }

        /// <summary>模组储备的容量上限。</summary>
        public int ReserveLimit { get; }

        /// <summary>储备里的模组(没有装在武器上的)。</summary>
        public IReadOnlyList<ModInstance> Reserve
        {
            get { return _reserve; }
        }

        /// <summary>储备是否已满。</summary>
        public bool IsReserveFull
        {
            get { return _reserve.Count >= ReserveLimit; }
        }

        /// <summary>换下武器时，必须先由玩家明确选择腾出的储备位数。</summary>
        public int RequiredDiscards(WeaponInstance weapon)
        {
            return Math.Max(0, _reserve.Count + weapon.InstalledModCount - ReserveLimit);
        }

        internal bool MakeRoom(WeaponInstance weapon, IReadOnlyList<ModInstance> discards)
        {
            int required = RequiredDiscards(weapon);
            if ((discards?.Count ?? 0) != required) return false;
            if (required == 0) return true;

            // 先校验全部实例再修改。重复、过期及已安装的选择都不能造成部分丢失。
            var selected = new HashSet<ModInstance>();
            foreach (var mod in discards)
            {
                if (!_reserve.Contains(mod) || !selected.Add(mod)) return false;
            }
            _reserve.RemoveAll(selected.Contains);
            return true;
        }

        /// <summary>储备中超出容量的个数。</summary>
        public int ReserveOverflow
        {
            get { return Math.Max(0, _reserve.Count - ReserveLimit); }
        }

        /// <summary>现在能否拆装模组(当前房间没有存活的敌人)。</summary>
        public bool CanEdit
        {
            get { return !_build.EnemiesAlive; }
        }

        /// <summary>玩家持有的全部模组:先是各把携带武器上装着的(按栏位、槽位顺序),再是储备里的。</summary>
        public List<ModInstance> GetAll()
        {
            List<ModInstance> all = GetInstalled();
            all.AddRange(_reserve);
            return all;
        }

        /// <summary>装在携带武器上的全部模组。</summary>
        public List<ModInstance> GetInstalled()
        {
            var installed = new List<ModInstance>();
            IReadOnlyList<WeaponInstance> weapons = _build.Weapons.Slots;
            for (int w = 0; w < weapons.Count; w++)
            {
                if (weapons[w] == null)
                {
                    continue;
                }

                for (int s = 0; s < weapons[w].ModSlotCount; s++)
                {
                    ModInstance mod = weapons[w].GetMod(s);
                    if (mod != null)
                    {
                        installed.Add(mod);
                    }
                }
            }

            return installed;
        }

        /// <summary>玩家是否持有这个模组实例。</summary>
        public bool Owns(ModInstance mod)
        {
            if (mod == null)
            {
                return false;
            }

            if (mod.IsInstalled)
            {
                return mod.InstalledOn.IsCarried && ReferenceEquals(mod.InstalledOn.GetMod(mod.SlotIndex), mod);
            }

            return _reserve.Contains(mod);
        }

        /// <summary>全部携带武器上的空槽里,能装下某个模组的那些(同一把武器上已经有这个模组的不算)。</summary>
        public List<ModSlotRef> GetEmptySlotsFor(ModDef def)
        {
            var slots = new List<ModSlotRef>();
            IReadOnlyList<WeaponInstance> weapons = _build.Weapons.Slots;
            for (int w = 0; w < weapons.Count; w++)
            {
                WeaponInstance weapon = weapons[w];
                if (weapon == null || (def != null && weapon.HasMod(def.Id)))
                {
                    continue;
                }

                for (int s = 0; s < weapon.ModSlotCount; s++)
                {
                    if (weapon.GetMod(s) == null)
                    {
                        slots.Add(new ModSlotRef(weapon, s));
                    }
                }
            }

            return slots;
        }

        /// <summary>
        /// 把一个模组装进一把武器的空槽。模组可以来自储备,也可以来自另一把武器(或同一把武器的另一个槽),
        /// 后者就是"移动":立即生效,没有损耗。
        /// </summary>
        public ModChangeResult Install(ModInstance mod, WeaponInstance weapon, int slot)
        {
            ModChangeResult check = CheckTarget(mod, weapon, slot);
            if (check != ModChangeResult.Ok)
            {
                return check;
            }

            if (weapon.GetMod(slot) != null)
            {
                return ReferenceEquals(weapon.GetMod(slot), mod) ? ModChangeResult.Ok : ModChangeResult.SlotOccupied;
            }

            if (!ReferenceEquals(mod.InstalledOn, weapon) && weapon.HasMod(mod.Def.Id))
            {
                return ModChangeResult.DuplicateOnWeapon;
            }

            Detach(mod);
            Attach(mod, weapon, slot);
            _build.NotifyChanged(BuildChangeKind.ModInstalled, mod);
            return ModChangeResult.Ok;
        }

        /// <summary>把一个模组从武器上卸下,放回储备。储备已满时不能卸下(可以改为直接移到别的槽,或用替换)。</summary>
        public ModChangeResult Uninstall(ModInstance mod)
        {
            if (!Owns(mod))
            {
                return ModChangeResult.NotOwned;
            }

            if (!CanEdit)
            {
                return ModChangeResult.InCombat;
            }

            if (!mod.IsInstalled)
            {
                return ModChangeResult.Ok;
            }

            if (IsReserveFull)
            {
                return ModChangeResult.ReserveFull;
            }

            Detach(mod);
            _reserve.Add(mod);
            _build.NotifyChanged(BuildChangeKind.ModUninstalled, mod);
            return ModChangeResult.Ok;
        }

        /// <summary>
        /// 把一个模组装进一个已经有模组的槽,两者互换位置:原来在槽里的模组去到新模组原来的位置
        /// (储备,或另一把武器的那个槽)。
        /// </summary>
        public ModChangeResult Swap(ModInstance mod, WeaponInstance weapon, int slot)
        {
            ModChangeResult check = CheckTarget(mod, weapon, slot);
            if (check != ModChangeResult.Ok)
            {
                return check;
            }

            ModInstance occupant = weapon.GetMod(slot);
            if (occupant == null)
            {
                return Install(mod, weapon, slot);
            }

            if (ReferenceEquals(occupant, mod))
            {
                return ModChangeResult.Ok;
            }

            WeaponInstance fromWeapon = mod.InstalledOn;
            int fromSlot = mod.SlotIndex;
            bool sameWeapon = ReferenceEquals(fromWeapon, weapon);

            // 新模组不能和目标武器上别的槽里的模组重复(被换下的那个除外)。
            if (!sameWeapon && !string.Equals(occupant.Def.Id, mod.Def.Id, StringComparison.Ordinal) && weapon.HasMod(mod.Def.Id))
            {
                return ModChangeResult.DuplicateOnWeapon;
            }

            // 被换下的模组去到另一把武器上时,同样不能和那把武器上别的模组重复。
            if (fromWeapon != null && !sameWeapon && !string.Equals(occupant.Def.Id, mod.Def.Id, StringComparison.Ordinal) && fromWeapon.HasMod(occupant.Def.Id))
            {
                return ModChangeResult.DuplicateOnWeapon;
            }

            Detach(mod);
            Detach(occupant);
            Attach(mod, weapon, slot);
            if (fromWeapon != null)
            {
                Attach(occupant, fromWeapon, fromSlot);
            }
            else
            {
                _reserve.Add(occupant);
            }

            _build.NotifyChanged(BuildChangeKind.ModInstalled, mod);
            return ModChangeResult.Ok;
        }

        /// <summary>新获得的模组进入储备。</summary>
        internal ModInstance AddToReserve(ModDef def)
        {
            var mod = new ModInstance(def);
            _reserve.Add(mod);
            return mod;
        }

        /// <summary>新获得的模组直接装进一个空槽。</summary>
        internal ModInstance AddToSlot(ModDef def, WeaponInstance weapon, int slot)
        {
            var mod = new ModInstance(def);
            Attach(mod, weapon, slot);
            return mod;
        }

        /// <summary>丢弃一个模组。</summary>
        internal void Discard(ModInstance mod)
        {
            Detach(mod);
        }

        /// <summary>
        /// 一把武器被替换时,它上面的模组全部自动卸下并回到储备。这是规则规定的自动卸下,
        /// 不受"战斗中不能拆装"限制,也不会因为储备已满而丢失模组。
        /// </summary>
        internal void ReturnAllToReserve(WeaponInstance weapon)
        {
            for (int s = 0; s < weapon.ModSlotCount; s++)
            {
                ModInstance mod = weapon.GetMod(s);
                if (mod != null)
                {
                    Detach(mod);
                    _reserve.Add(mod);
                }
            }
        }

        /// <summary>经过 dt 秒游戏时间。</summary>
        internal void Tick(float dt)
        {
            // 每帧调用:直接遍历各把武器的槽,不分配临时列表。
            IReadOnlyList<WeaponInstance> weapons = _build.Weapons.Slots;
            for (int w = 0; w < weapons.Count; w++)
            {
                WeaponInstance weapon = weapons[w];
                if (weapon == null)
                {
                    continue;
                }

                for (int s = 0; s < weapon.ModSlotCount; s++)
                {
                    ModInstance mod = weapon.GetMod(s);
                    if (mod != null && mod.Effects != null)
                    {
                        mod.Effects.Tick(dt);
                    }
                }
            }
        }

        private ModChangeResult CheckTarget(ModInstance mod, WeaponInstance weapon, int slot)
        {
            if (weapon == null)
            {
                throw new ArgumentNullException(nameof(weapon));
            }

            if (!Owns(mod))
            {
                return ModChangeResult.NotOwned;
            }

            if (!CanEdit)
            {
                return ModChangeResult.InCombat;
            }

            if (!weapon.IsCarried || !ReferenceEquals(weapon.Build, _build))
            {
                return ModChangeResult.WeaponNotCarried;
            }

            if (slot < 0 || slot >= weapon.ModSlotCount)
            {
                return ModChangeResult.InvalidSlot;
            }

            return ModChangeResult.Ok;
        }

        /// <summary>把模组从它现在的位置拿下来(武器槽或储备),撤销它的效果。</summary>
        private void Detach(ModInstance mod)
        {
            if (mod.IsInstalled)
            {
                mod.InstalledOn.SetMod(mod.SlotIndex, null);
                mod.InstalledOn = null;
                mod.SlotIndex = -1;
                if (mod.Effects != null)
                {
                    mod.Effects.Revoke();
                    mod.Effects = null;
                }
            }
            else
            {
                _reserve.Remove(mod);
            }
        }

        /// <summary>把模组装进武器的槽,按武器类别启用它的效果。</summary>
        private void Attach(ModInstance mod, WeaponInstance weapon, int slot)
        {
            weapon.SetMod(slot, mod);
            mod.InstalledOn = weapon;
            mod.SlotIndex = slot;
            mod.Effects = new ItemEffects(mod, _build.Context.Bus);
            var behavior = _build.Context.Behaviors.Create<IModBehavior>(mod.Def.Behavior);
            behavior.Install(new ModContext(_build, mod, weapon, mod.Effects));
        }
    }
}
