using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Weapons;

namespace Shards.Core.Build
{
    /// <summary>
    /// 一局里玩家的全部携带物:武器库存、模组、遗物、加成、主动技能,以及由它们激活的共鸣。
    /// 它绑定一个战斗环境和玩家的战斗单位,一局用一份;"再来一局"时新建。
    /// <para>
    /// 作用范围统一用"带来源的效果"表达:模组的效果加在它所在武器的那一层(只影响这一把),
    /// 加成和遗物的效果加在角色这一层(对携带的所有武器生效),共鸣的效果跟着标签件数生灭。
    /// 物品被卸下、替换、失效时,它名下的修正器和订阅一并撤销。
    /// </para>
    /// <para>
    /// 游戏层每帧在 <c>player.Tick(dt)</c> 之后调用 <see cref="Tick"/>;进出房间时维护 <see cref="EnemiesAlive"/>
    /// 并在离开房间时调用 <see cref="LeaveRoom"/>。
    /// </para>
    /// </summary>
    public sealed class PlayerBuild
    {
        public PlayerBuild(CombatContext context, CombatUnit player)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (player == null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (context.Content.Build == null)
            {
                throw new ArgumentException("内容数据里没有武器与构筑的规则参数(build.json 没有加载成功)。", nameof(context));
            }

            Context = context;
            Player = player;
            Config = context.Content.Build;
            Cooldowns = new CooldownBook(player, context.Bus);
            Weapons = new WeaponInventory(this);
            Mods = new ModLoadout(this);
            Relics = new RelicCollection(this);
            Boons = new BoonCollection(this);
            Skills = new SkillLoadout(this);
            Resonances = new ResonanceTracker(this);
            Combinations = new CombinationTracker(this);
        }

        public CombatContext Context { get; }

        /// <summary>玩家角色的战斗单位。</summary>
        public CombatUnit Player { get; }

        public ContentDatabase Content
        {
            get { return Context.Content; }
        }

        /// <summary>武器与构筑的规则参数(build.json)。</summary>
        public BuildConfig Config { get; }

        /// <summary>武器技能和主动技能的冷却。不论武器是否拿在手里,全部照常计时。</summary>
        public CooldownBook Cooldowns { get; }

        /// <summary>武器库存。</summary>
        public WeaponInventory Weapons { get; }

        /// <summary>模组(装在武器上的和储备里的)。</summary>
        public ModLoadout Mods { get; }

        /// <summary>遗物。</summary>
        public RelicCollection Relics { get; }

        /// <summary>加成。</summary>
        public BoonCollection Boons { get; }

        /// <summary>主动技能槽。</summary>
        public SkillLoadout Skills { get; }

        /// <summary>标签与共鸣。</summary>
        public ResonanceTracker Resonances { get; }

        /// <summary>指定组合(两到三件模组或遗物)。</summary>
        public CombinationTracker Combinations { get; }

        /// <summary>局外解锁过滤:返回 false 的物品不会进入奖励池与交易候选;为空表示全部可用(旧样局/测试默认)。</summary>
        public Func<ContentDef, bool> UnlockedFilter { get; set; }

        /// <summary>角色专属被动的生效范围(WP-13):每份构筑只挂一次,新局新建构筑时自然清空。</summary>
        public EffectScope CharacterPassiveScope { get; set; }

        /// <summary>这件内容是否已被本局的局外解锁集开放。</summary>
        public bool IsUnlocked(ContentDef def)
        {
            return def == null || UnlockedFilter == null || UnlockedFilter(def);
        }

        /// <summary>
        /// 当前房间里是否还有存活的敌人。由游戏层在敌人出现和清房时设置;为 true 时不能拆装模组。
        /// </summary>
        public bool EnemiesAlive { get; set; }

        /// <summary>经过 dt 秒游戏时间:推进冷却、换武动作、各把武器的状态和有时限的物品效果。</summary>
        public void Tick(float dt)
        {
            if (!(dt > 0f))
            {
                return;
            }

            Cooldowns.Tick(dt);
            Weapons.Tick(dt);
            Mods.Tick(dt);
            Relics.Tick(dt);
            Boons.Tick(dt);
            Resonances.Tick(dt);
            Combinations.Tick(dt);
        }

        /// <summary>离开当前房间:掉在房间里的武器不再保留。</summary>
        public void LeaveRoom()
        {
            Weapons.LeaveRoom();
        }

        /// <summary>
        /// 玩家还能不能再获得这件物品。已满级的加成、已携带的遗物、已装着的主动技能不能;
        /// 模组和武器总是可以。奖励候选据此排除不该出现的物品。
        /// </summary>
        public bool CanAcquire(ContentDef def)
        {
            if (def == null)
            {
                return false;
            }

            var boon = def as BoonDef;
            if (boon != null)
            {
                return Boons.LevelOf(boon.Id) < boon.MaxLevel;
            }

            if (def is RelicDef)
            {
                return !Relics.Has(def.Id);
            }

            if (def is SkillDef)
            {
                return !Skills.Has(def.Id);
            }

            return def is ModDef || def is WeaponDef;
        }

        /// <summary>
        /// 获得一件构筑物品(模组、遗物、加成或主动技能),按它的种类处理。
        /// 武器带品质,用 <see cref="AcquireWeapon"/> 或 <see cref="WeaponInventory.PickUp"/>。
        /// </summary>
        public AcquireResult Acquire(ContentDef def)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            var mod = def as ModDef;
            if (mod != null)
            {
                return AcquireMod(mod);
            }

            var relic = def as RelicDef;
            if (relic != null)
            {
                return AcquireRelic(relic);
            }

            var boon = def as BoonDef;
            if (boon != null)
            {
                return AcquireBoon(boon);
            }

            var skill = def as SkillDef;
            if (skill != null)
            {
                return AcquireSkill(skill);
            }

            throw new ArgumentException("这条定义不是可以直接获得的构筑物品:" + def.Id, nameof(def));
        }

        /// <summary>按定义和品质创建一把武器并拾取。</summary>
        public AcquireResult AcquireWeapon(WeaponDef def, Rarity quality)
        {
            return Weapons.PickUp(Weapons.Create(def, quality));
        }

        /// <summary>
        /// 获得一个模组。储备有空位时进入储备;储备已满时需要玩家决定:
        /// 有空的模组槽可以直接装进去,否则只能丢弃一个现有模组或放弃新模组。
        /// </summary>
        public AcquireResult AcquireMod(ModDef def)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            if (!Mods.IsReserveFull)
            {
                ModInstance mod = Mods.AddToReserve(def);
                OnItemsChanged(BuildChangeKind.ModAcquired, mod);
                return AcquireResult.Acquired(def, mod);
            }

            // 战斗中不能装模组,所以此时既没有可用的空槽,也不能丢弃装在武器上的模组来腾位置。
            var candidates = new List<object>();
            List<ModSlotRef> emptySlots = null;
            if (Mods.CanEdit)
            {
                emptySlots = Mods.GetEmptySlotsFor(def);
                List<ModInstance> installed = Mods.GetInstalled();
                for (int i = 0; i < installed.Count; i++)
                {
                    if (CanTakeSlotOf(def, installed[i]))
                    {
                        candidates.Add(installed[i]);
                    }
                }
            }

            for (int i = 0; i < Mods.Reserve.Count; i++)
            {
                candidates.Add(Mods.Reserve[i]);
            }

            return AcquireResult.NeedsDecision(new PendingAcquisition(this, ItemKind.Mod, def, null, candidates, emptySlots));
        }

        /// <summary>获得一件遗物,立即生效。已达携带上限时需要玩家选一件现有遗物替换,或放弃。</summary>
        public AcquireResult AcquireRelic(RelicDef def)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            if (Relics.Has(def.Id))
            {
                return AcquireResult.Rejected(def, AcquireRejection.AlreadyOwned);
            }

            if (Relics.IsFull)
            {
                var candidates = new List<object>();
                for (int i = 0; i < Relics.Items.Count; i++)
                {
                    candidates.Add(Relics.Items[i]);
                }

                return AcquireResult.NeedsDecision(new PendingAcquisition(this, ItemKind.Relic, def, null, candidates, null));
            }

            RelicInstance relic = Relics.Add(def, -1);
            OnItemsChanged(BuildChangeKind.RelicAcquired, relic);
            return AcquireResult.Acquired(def, relic);
        }

        /// <summary>获得一个加成;已拥有时升一级。已满级时不能再获得。</summary>
        public AcquireResult AcquireBoon(BoonDef def)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            BoonInstance boon = Boons.AddOrUpgrade(def);
            if (boon == null)
            {
                return AcquireResult.Rejected(def, AcquireRejection.MaxLevel);
            }

            if (boon.Level > 1)
            {
                NotifyChanged(BuildChangeKind.BoonUpgraded, boon);
                return AcquireResult.Upgraded(def, boon);
            }

            NotifyChanged(BuildChangeKind.BoonAcquired, boon);
            return AcquireResult.Acquired(def, boon);
        }

        /// <summary>获得一个主动技能。有空槽时装进去;没有空槽时需要玩家选一个现有技能替换,或放弃。</summary>
        public AcquireResult AcquireSkill(SkillDef def)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            if (Skills.Has(def.Id))
            {
                return AcquireResult.Rejected(def, AcquireRejection.AlreadyOwned);
            }

            int slot = Skills.FirstEmptySlot();
            if (slot < 0)
            {
                var candidates = new List<object>();
                List<SkillInstance> equipped = Skills.GetEquipped();
                for (int i = 0; i < equipped.Count; i++)
                {
                    candidates.Add(equipped[i]);
                }

                return AcquireResult.NeedsDecision(new PendingAcquisition(this, ItemKind.Skill, def, null, candidates, null));
            }

            SkillInstance skill = Skills.Equip(def, slot);
            NotifyChanged(BuildChangeKind.SkillEquipped, skill);
            return AcquireResult.Acquired(def, skill);
        }

        /// <summary>玩家在待决定项里选了一件现有物品来替换。</summary>
        internal AcquireResult ResolveReplace(PendingAcquisition pending, object existing, IReadOnlyList<ModInstance> discards)
        {
            switch (pending.Kind)
            {
                case ItemKind.Weapon:
                {
                    var weapon = existing as WeaponInstance;
                    if (weapon == null || !weapon.IsCarried || pending.Weapon.IsCarried)
                    {
                        return AcquireResult.Rejected(pending.Def, AcquireRejection.InvalidChoice);
                    }

                    if (Weapons.Replace(weapon, pending.Weapon, discards) == null)
                        return AcquireResult.Rejected(pending.Def, AcquireRejection.InvalidChoice);
                    return AcquireResult.Replaced(pending.Def, pending.Weapon, weapon);
                }

                case ItemKind.Relic:
                {
                    var relic = existing as RelicInstance;
                    var def = (RelicDef)pending.Def;
                    if (relic == null || Relics.Has(def.Id))
                    {
                        return AcquireResult.Rejected(pending.Def, AcquireRejection.InvalidChoice);
                    }

                    int index = Relics.Remove(relic);
                    if (index < 0)
                    {
                        return AcquireResult.Rejected(pending.Def, AcquireRejection.InvalidChoice);
                    }

                    RelicInstance added = Relics.Add(def, index);
                    NotifyChanged(BuildChangeKind.RelicRemoved, relic);
                    NotifyChanged(BuildChangeKind.RelicAcquired, added);
                    return AcquireResult.Replaced(pending.Def, added, relic);
                }

                case ItemKind.Skill:
                {
                    var skill = existing as SkillInstance;
                    var def = (SkillDef)pending.Def;
                    if (skill == null || !ReferenceEquals(Skills.Get(skill.Slot), skill) || Skills.Has(def.Id))
                    {
                        return AcquireResult.Rejected(pending.Def, AcquireRejection.InvalidChoice);
                    }

                    NotifyChanged(BuildChangeKind.SkillRemoved, skill);
                    SkillInstance equipped = Skills.Equip(def, skill.Slot);
                    NotifyChanged(BuildChangeKind.SkillEquipped, equipped);
                    return AcquireResult.Replaced(pending.Def, equipped, skill);
                }

                case ItemKind.Mod:
                {
                    var mod = existing as ModInstance;
                    var def = (ModDef)pending.Def;
                    if (mod == null || !Mods.Owns(mod))
                    {
                        return AcquireResult.Rejected(pending.Def, AcquireRejection.InvalidChoice);
                    }

                    ModInstance added;
                    if (mod.IsInstalled)
                    {
                        // 丢弃装在武器上的模组、把新模组装进它的槽,是一次拆装:战斗中不允许,也不能造成同武器重复。
                        if (!Mods.CanEdit || !CanTakeSlotOf(def, mod))
                        {
                            return AcquireResult.Rejected(pending.Def, AcquireRejection.InvalidChoice);
                        }

                        WeaponInstance weapon = mod.InstalledOn;
                        int slot = mod.SlotIndex;
                        Mods.Discard(mod);
                        added = Mods.AddToSlot(def, weapon, slot);
                    }
                    else
                    {
                        Mods.Discard(mod);
                        added = Mods.AddToReserve(def);
                    }

                    // 先让标签件数与新的持有情况一致,再通知;这样订阅者看到的共鸣与组合状态已经是最终的。
                    NotifyChanged(BuildChangeKind.ModDiscarded, mod);
                    NotifyChanged(BuildChangeKind.ModAcquired, added);
                    return AcquireResult.Replaced(pending.Def, added, mod);
                }

                default:
                    return AcquireResult.Rejected(pending.Def, AcquireRejection.InvalidChoice);
            }
        }

        /// <summary>玩家在待决定项里选择把新模组直接装进一个空槽。</summary>
        internal AcquireResult ResolvePlace(PendingAcquisition pending, WeaponInstance weapon, int slot)
        {
            var def = (ModDef)pending.Def;
            if (weapon == null || !weapon.IsCarried || !ReferenceEquals(weapon.Build, this)
                || slot < 0 || slot >= weapon.ModSlotCount || weapon.GetMod(slot) != null
                || weapon.HasMod(def.Id) || !Mods.CanEdit)
            {
                return AcquireResult.Rejected(pending.Def, AcquireRejection.InvalidChoice);
            }

            ModInstance added = Mods.AddToSlot(def, weapon, slot);
            OnItemsChanged(BuildChangeKind.ModAcquired, added);
            return AcquireResult.Acquired(pending.Def, added);
        }

        /// <summary>
        /// 重新清点标签共鸣与指定组合,再发出"构筑变了"的事件。所有会改变持有物的路径
        /// (获得、替换、丢弃、换下武器时退回或丢弃储备模组)都经过这里,订阅者看到的总是最终状态。
        /// </summary>
        internal void NotifyChanged(BuildChangeKind kind, object item)
        {
            Resonances.Refresh();
            Combinations.Refresh();
            Context.Bus.Publish(new BuildChangedEvent(this, kind, item));
        }

        /// <summary>持有的模组或遗物变了:发出"构筑变了"的事件(内部先刷新共鸣与组合)。</summary>
        private void OnItemsChanged(BuildChangeKind kind, object item)
        {
            NotifyChanged(kind, item);
        }

        /// <summary>新模组能否顶替一个装在武器上的模组的位置(不会造成同一把武器上重复)。</summary>
        private static bool CanTakeSlotOf(ModDef incoming, ModInstance installed)
        {
            if (string.Equals(installed.Def.Id, incoming.Id, StringComparison.Ordinal))
            {
                return true;
            }

            return !installed.InstalledOn.HasMod(incoming.Id);
        }
    }
}
