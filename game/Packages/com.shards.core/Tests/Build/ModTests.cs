using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// 任务 3.3:模组。对应 build-system 规格的"武器模组槽""模组的拆装""模组储备上限",
    /// 以及"模组按武器类别生效"里按类别选用实现的部分。
    /// </summary>
    public class ModTests
    {
        private BuildHarness _h;
        private ModLoadout _mods;
        private WeaponInstance _sword;
        private WeaponInstance _gun;

        [SetUp]
        public void SetUp()
        {
            _h = new BuildHarness(33UL);
            _mods = _h.Build.Mods;
            _sword = _h.Give(BuildFixtures.Sword, Rarity.Rare);
            _gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
        }

        private float SwordHitDamage()
        {
            _h.Hold(_sword);

            // 每次都从连击第一段量起,各次结果才可比。
            _sword.Combo.Reset();
            return _h.Slash(_h.Enemy()).Damage;
        }

        private float GunHitDamage()
        {
            _h.Hold(_gun);
            return _h.Shoot(_h.Enemy()).Damage;
        }

        /// <summary>把储备塞满,并把两把武器的槽全部占上。</summary>
        private void FillEverything()
        {
            _h.GiveModOn(BuildFixtures.PowerMod, _sword);
            _h.GiveModOn(BuildFixtures.FrostMod, _sword);
            _h.GiveModOn(BuildFixtures.PowerMod, _gun);
            for (int i = 0; i < _mods.ReserveLimit; i++)
            {
                _h.GiveMod(BuildFixtures.WindMod);
            }

            Assert.IsTrue(_mods.IsReserveFull);
            Assert.AreEqual(0, _mods.GetEmptySlotsFor(null).Count);
        }

        [Test]
        public void 模组装入槽位才生效_放在储备里没有效果()
        {
            float before = SwordHitDamage();

            ModInstance mod = _h.GiveMod(BuildFixtures.PowerMod);
            Assert.IsFalse(mod.IsInstalled);
            CollectionAssert.Contains(_mods.Reserve, mod);
            Assert.AreEqual(before, SwordHitDamage(), 1e-4f, "储备里的模组不生效");

            Assert.AreEqual(ModChangeResult.Ok, _mods.Install(mod, _sword, 0));
            Assert.IsTrue(mod.IsInstalled);
            Assert.AreSame(_sword, mod.InstalledOn);
            Assert.AreEqual(0, mod.SlotIndex);
            Assert.AreSame(mod, _sword.GetMod(0));
            CollectionAssert.DoesNotContain(_mods.Reserve, mod);
            Assert.AreEqual(before * (1f + BuildFixtures.MeleeBonus), SwordHitDamage(), 1e-3f);
        }

        [Test]
        public void 场景_模组只影响所在武器_装在枪上的模组不影响剑的攻击()
        {
            float swordBefore = SwordHitDamage();
            float gunBefore = GunHitDamage();

            _h.GiveModOn(BuildFixtures.PowerMod, _gun);

            // 切换到剑攻击:剑的攻击不带有该模组的效果。
            Assert.AreEqual(swordBefore, SwordHitDamage(), 1e-4f);
            Assert.AreEqual(1f, _sword.Stats.Get(StatIds.DamageDealt), 1e-6f);
            Assert.AreEqual(0f, _sword.Stats.Get(BuildStatIds.ProjectilePierce), 1e-6f);
            Assert.AreEqual(1f, _h.Player.Stats.Get(StatIds.DamageDealt), 1e-6f, "模组的修正器不加在角色这一层");

            // 枪自己的攻击带有它。
            Assert.AreEqual(gunBefore * (1f + BuildFixtures.RangedBonus), GunHitDamage(), 1e-3f);
            Assert.AreEqual(1f, _gun.Stats.Get(BuildStatIds.ProjectilePierce), 1e-6f);
        }

        [Test]
        public void 同一个模组按武器类别选用近战或远程的实现()
        {
            ModInstance onSword = _h.GiveModOn(BuildFixtures.PowerMod, _sword);
            ModInstance onGun = _h.GiveModOn(BuildFixtures.PowerMod, _gun);
            Assert.AreSame(onSword.Def, onGun.Def);

            // 近战实现:伤害 +50%,没有穿透。远程实现:伤害 +20%,穿透 +1。
            Assert.AreEqual(1f + BuildFixtures.MeleeBonus, _sword.Stats.Get(StatIds.DamageDealt), 1e-6f);
            Assert.AreEqual(0f, _sword.Stats.Get(BuildStatIds.ProjectilePierce), 1e-6f);
            Assert.AreEqual(1f + BuildFixtures.RangedBonus, _gun.Stats.Get(StatIds.DamageDealt), 1e-6f);
            Assert.AreEqual(1f, _gun.Stats.Get(BuildStatIds.ProjectilePierce), 1e-6f);

            _h.Hold(_gun);
            SpawnProjectileRequest shot = _h.FireOnce();
            Assert.AreEqual(_gun.Def.Projectile.Pierce + 1, shot.Spec.Pierce, "远程实现让这把枪的子弹多穿透一个敌人");
        }

        [Test]
        public void 槽数由武器品质决定_一个槽只能装一个模组()
        {
            Assert.AreEqual(2, _sword.ModSlotCount);
            Assert.AreEqual(1, _gun.ModSlotCount);

            ModInstance first = _h.GiveModOn(BuildFixtures.PowerMod, _gun);
            ModInstance second = _h.GiveMod(BuildFixtures.FrostMod);

            Assert.AreEqual(ModChangeResult.SlotOccupied, _mods.Install(second, _gun, 0));
            Assert.AreEqual(ModChangeResult.InvalidSlot, _mods.Install(second, _gun, 1), "普通品质只有 1 个槽");
            Assert.AreSame(first, _gun.GetMod(0));
            Assert.IsFalse(second.IsInstalled);
        }

        [Test]
        public void 场景_槽满不能再装_要求先卸下或替换其中一个()
        {
            ModInstance first = _h.GiveModOn(BuildFixtures.PowerMod, _gun);
            ModInstance second = _h.GiveMod(BuildFixtures.FrostMod);
            Assert.AreEqual(-1, _gun.FirstEmptySlot(), "所有槽都已占用");

            // 再装一个:被拒绝,两个模组都留在原处。
            Assert.AreEqual(ModChangeResult.SlotOccupied, _mods.Install(second, _gun, 0));
            Assert.AreSame(first, _gun.GetMod(0));
            CollectionAssert.Contains(_mods.Reserve, second);

            // 做法一:先卸下再装。
            Assert.AreEqual(ModChangeResult.Ok, _mods.Uninstall(first));
            Assert.AreEqual(ModChangeResult.Ok, _mods.Install(second, _gun, 0));
            Assert.AreSame(second, _gun.GetMod(0));
            CollectionAssert.Contains(_mods.Reserve, first);

            // 做法二:直接替换,原来槽里的模组回到新模组原来的位置。
            Assert.AreEqual(ModChangeResult.Ok, _mods.Swap(first, _gun, 0));
            Assert.AreSame(first, _gun.GetMod(0));
            CollectionAssert.Contains(_mods.Reserve, second);
            Assert.IsFalse(second.IsInstalled);
        }

        [Test]
        public void 同一个模组在同一把武器上不能重复装配()
        {
            _h.GiveModOn(BuildFixtures.PowerMod, _sword);
            ModInstance duplicate = _h.GiveMod(BuildFixtures.PowerMod);

            Assert.AreEqual(ModChangeResult.DuplicateOnWeapon, _mods.Install(duplicate, _sword, 1));
            Assert.IsNull(_sword.GetMod(1));
            Assert.AreEqual(1f + BuildFixtures.MeleeBonus, _sword.Stats.Get(StatIds.DamageDealt), 1e-6f, "效果没有叠成两份");

            // 装到另一把武器上不算重复。
            Assert.AreEqual(ModChangeResult.Ok, _mods.Install(duplicate, _gun, 0));
        }

        [Test]
        public void 用替换的方式也不能造成同武器重复()
        {
            _h.GiveModOn(BuildFixtures.PowerMod, _sword);
            ModInstance frost = _h.GiveModOn(BuildFixtures.FrostMod, _sword);
            ModInstance duplicate = _h.GiveMod(BuildFixtures.PowerMod);

            Assert.AreEqual(ModChangeResult.DuplicateOnWeapon, _mods.Swap(duplicate, _sword, frost.SlotIndex));
            Assert.AreSame(frost, _sword.GetMod(frost.SlotIndex));
        }

        [Test]
        public void 场景_清房后调整模组_把模组从剑移到枪立即生效且没有损耗()
        {
            ModInstance mod = _h.GiveModOn(BuildFixtures.PowerMod, _sword);
            _h.Build.EnemiesAlive = false;
            int total = _mods.GetAll().Count;

            Assert.AreEqual(ModChangeResult.Ok, _mods.Install(mod, _gun, 0));

            Assert.AreSame(_gun, mod.InstalledOn);
            Assert.IsNull(_sword.GetMod(0));
            Assert.AreSame(mod, _gun.GetMod(0));
            Assert.AreEqual(total, _mods.GetAll().Count, "模组没有损耗");
            Assert.AreEqual(0, _mods.Reserve.Count, "直接移动,不经过储备");

            // 立即生效:剑上的效果撤销,枪上按远程实现生效。
            Assert.AreEqual(1f, _sword.Stats.Get(StatIds.DamageDealt), 1e-6f);
            Assert.AreEqual(1f + BuildFixtures.RangedBonus, _gun.Stats.Get(StatIds.DamageDealt), 1e-6f);
        }

        [Test]
        public void 两把武器上的模组可以互换位置()
        {
            ModInstance onSword = _h.GiveModOn(BuildFixtures.PowerMod, _sword);
            ModInstance onGun = _h.GiveModOn(BuildFixtures.FrostMod, _gun);

            Assert.AreEqual(ModChangeResult.Ok, _mods.Swap(onSword, _gun, 0));

            Assert.AreSame(onSword, _gun.GetMod(0));
            Assert.AreSame(onGun, _sword.GetMod(0));
            Assert.AreSame(_sword, onGun.InstalledOn);
            Assert.AreEqual(0, _mods.Reserve.Count);
        }

        [Test]
        public void 卸下的模组回到储备_效果随之撤销()
        {
            ModInstance mod = _h.GiveModOn(BuildFixtures.PowerMod, _sword);

            Assert.AreEqual(ModChangeResult.Ok, _mods.Uninstall(mod));

            Assert.IsFalse(mod.IsInstalled);
            Assert.AreEqual(-1, mod.SlotIndex);
            CollectionAssert.AreEqual(new[] { mod }, _mods.Reserve);
            Assert.AreEqual(1f, _sword.Stats.Get(StatIds.DamageDealt), 1e-6f);
            Assert.AreEqual(0, _sword.Stats.Modifiers.Count);
        }

        [Test]
        public void 场景_战斗中不能拆装_房间里还有存活的敌人时拆装操作不可用()
        {
            ModInstance installed = _h.GiveModOn(BuildFixtures.PowerMod, _sword);
            ModInstance reserved = _h.GiveMod(BuildFixtures.FrostMod);

            _h.Build.EnemiesAlive = true;

            Assert.IsFalse(_mods.CanEdit);
            Assert.AreEqual(ModChangeResult.InCombat, _mods.Install(reserved, _sword, 1));
            Assert.AreEqual(ModChangeResult.InCombat, _mods.Uninstall(installed));
            Assert.AreEqual(ModChangeResult.InCombat, _mods.Install(installed, _gun, 0));
            Assert.AreEqual(ModChangeResult.InCombat, _mods.Swap(reserved, _sword, 0));
            Assert.AreSame(installed, _sword.GetMod(0));
            Assert.IsNull(_sword.GetMod(1));
            CollectionAssert.AreEqual(new[] { reserved }, _mods.Reserve);

            // 清房之后恢复可用。
            _h.Build.EnemiesAlive = false;
            Assert.IsTrue(_mods.CanEdit);
            Assert.AreEqual(ModChangeResult.Ok, _mods.Install(reserved, _sword, 1));
        }

        [Test]
        public void 模组储备上限来自数据表_起始默认值为4()
        {
            Assert.AreEqual(_h.Build.Config.Mods.ReserveLimit, _mods.ReserveLimit);
            Assert.AreEqual(4, _mods.ReserveLimit);
        }

        [Test]
        public void 新获得的模组进入储备_储备未满时不需要取舍()
        {
            for (int i = 0; i < _mods.ReserveLimit; i++)
            {
                AcquireResult result = _h.Acquire(BuildFixtures.PowerMod);
                Assert.AreEqual(AcquireStatus.Acquired, result.Status);
                Assert.IsFalse(((ModInstance)result.Item).IsInstalled);
            }

            Assert.AreEqual(_mods.ReserveLimit, _mods.Reserve.Count);
            Assert.IsTrue(_mods.IsReserveFull);
        }

        [Test]
        public void 场景_储备已满时取舍_要求丢弃一个现有模组或放弃新模组()
        {
            FillEverything();
            List<ModInstance> before = _mods.GetAll();

            AcquireResult result = _h.Acquire(BuildFixtures.DualMod);

            // 游戏要求玩家取舍;在玩家决定之前什么都没有变,新模组也没有被悄悄装上或丢掉。
            Assert.AreEqual(AcquireStatus.NeedsDecision, result.Status);
            Assert.AreEqual(ItemKind.Mod, result.Pending.Kind);
            Assert.AreEqual(BuildFixtures.DualMod, result.Pending.Def.Id);
            Assert.AreEqual(0, result.Pending.EmptySlots.Count);
            CollectionAssert.AreEquivalent(before, result.Pending.Candidates, "现有的每一个模组都可以被选来丢弃");
            CollectionAssert.AreEqual(before, _mods.GetAll());
        }

        [Test]
        public void 储备已满时取舍_丢弃储备里的一个_新模组进入储备()
        {
            FillEverything();
            PendingAcquisition pending = _h.Acquire(BuildFixtures.DualMod).Pending;
            ModInstance discarded = _mods.Reserve[1];

            AcquireResult result = pending.Replace(discarded);

            Assert.AreEqual(AcquireStatus.Acquired, result.Status);
            Assert.AreSame(discarded, result.Removed);
            var added = (ModInstance)result.Item;
            Assert.AreEqual(BuildFixtures.DualMod, added.Def.Id);
            CollectionAssert.Contains(_mods.Reserve, added);
            CollectionAssert.DoesNotContain(_mods.GetAll(), discarded);
            Assert.AreEqual(_mods.ReserveLimit, _mods.Reserve.Count);
            Assert.IsTrue(pending.IsResolved);
        }

        [Test]
        public void 储备已满时取舍_丢弃装在武器上的一个_新模组装进它的槽()
        {
            FillEverything();
            PendingAcquisition pending = _h.Acquire(BuildFixtures.DualMod).Pending;
            ModInstance discarded = _gun.GetMod(0);

            AcquireResult result = pending.Replace(discarded);

            Assert.AreEqual(AcquireStatus.Acquired, result.Status);
            var added = (ModInstance)result.Item;
            Assert.AreSame(added, _gun.GetMod(0));
            Assert.AreSame(_gun, added.InstalledOn);
            CollectionAssert.DoesNotContain(_mods.GetAll(), discarded);
            Assert.AreEqual(1f + BuildFixtures.RangedBonus, _gun.Stats.Get(StatIds.DamageDealt), 1e-6f, "旧模组的效果撤销,新模组的效果生效,没有叠加");
        }

        [Test]
        public void 储备已满时取舍_放弃新模组_构筑保持原样()
        {
            FillEverything();
            List<ModInstance> before = _mods.GetAll();
            PendingAcquisition pending = _h.Acquire(BuildFixtures.DualMod).Pending;

            AcquireResult result = pending.Abandon();

            Assert.AreEqual(AcquireStatus.Abandoned, result.Status);
            CollectionAssert.AreEqual(before, _mods.GetAll());
        }

        [Test]
        public void 储备已满但还有空槽时_可以把新模组直接装进空槽而不用丢弃()
        {
            for (int i = 0; i < _mods.ReserveLimit; i++)
            {
                _h.GiveMod(BuildFixtures.WindMod);
            }

            AcquireResult result = _h.Acquire(BuildFixtures.PowerMod);

            Assert.AreEqual(AcquireStatus.NeedsDecision, result.Status);
            Assert.AreEqual(3, result.Pending.EmptySlots.Count, "剑的两个槽和枪的一个槽都是空的");

            AcquireResult placed = result.Pending.PlaceInSlot(_gun, 0);

            Assert.AreEqual(AcquireStatus.Acquired, placed.Status);
            Assert.AreSame(placed.Item, _gun.GetMod(0));
            Assert.AreEqual(_mods.ReserveLimit, _mods.Reserve.Count, "储备里的模组一个都没少");
            Assert.AreEqual(_mods.ReserveLimit + 1, _mods.GetAll().Count);
        }

        [Test]
        public void 储备已满且战斗中_不能装进空槽_只能丢弃储备里的模组或放弃()
        {
            ModInstance installed = _h.GiveModOn(BuildFixtures.FrostMod, _sword);
            for (int i = 0; i < _mods.ReserveLimit; i++)
            {
                _h.GiveMod(BuildFixtures.WindMod);
            }

            _h.Build.EnemiesAlive = true;
            AcquireResult result = _h.Acquire(BuildFixtures.PowerMod);

            Assert.AreEqual(AcquireStatus.NeedsDecision, result.Status);
            Assert.AreEqual(0, result.Pending.EmptySlots.Count, "战斗中不能装模组,空槽不可用");
            CollectionAssert.AreEquivalent(_mods.Reserve, result.Pending.Candidates);
            CollectionAssert.DoesNotContain(result.Pending.Candidates, installed);

            // 即使绕过候选列表直接指定,也不会在战斗中改动武器上的模组。
            Assert.AreEqual(AcquireStatus.Rejected, result.Pending.PlaceInSlot(_gun, 0).Status);
            Assert.AreEqual(AcquireStatus.Rejected, result.Pending.Replace(installed).Status);
            Assert.IsNull(_gun.GetMod(0));
            Assert.AreSame(installed, _sword.GetMod(0));
            Assert.IsFalse(result.Pending.IsResolved);
        }

        [Test]
        public void 储备已满时不能把模组卸到储备里()
        {
            ModInstance installed = _h.GiveModOn(BuildFixtures.PowerMod, _sword);
            for (int i = 0; i < _mods.ReserveLimit; i++)
            {
                _h.GiveMod(BuildFixtures.WindMod);
            }

            Assert.AreEqual(ModChangeResult.ReserveFull, _mods.Uninstall(installed));
            Assert.AreSame(installed, _sword.GetMod(0));

            // 但仍然可以直接移到别的武器上,或者与储备里的模组互换。
            Assert.AreEqual(ModChangeResult.Ok, _mods.Swap(_mods.Reserve[0], _sword, 0));
            Assert.AreEqual(_mods.ReserveLimit, _mods.Reserve.Count);
        }

        [Test]
        public void 不属于玩家的模组不能拆装()
        {
            ModInstance mod = _h.GiveMod(BuildFixtures.PowerMod);
            PendingAcquisition pending = null;
            for (int i = 0; i < _mods.ReserveLimit; i++)
            {
                pending = _h.Acquire(BuildFixtures.WindMod).Pending ?? pending;
            }

            // 储备满后丢弃 mod,它就不再属于玩家。
            Assert.IsNotNull(pending);
            Assert.AreEqual(AcquireStatus.Acquired, pending.Replace(mod).Status);
            Assert.AreEqual(ModChangeResult.NotOwned, _mods.Install(mod, _sword, 0));
            Assert.AreEqual(ModChangeResult.NotOwned, _mods.Uninstall(mod));
        }

        [Test]
        public void 模组卡片分别写出它在近战_远程和施法武器上的效果()
        {
            ModDef def = _h.Build.Content.Mods.Get(BuildFixtures.PowerMod);

            ItemCard card = ItemCards.ForOffer(def, _h.Build);

            Assert.AreEqual(ItemKind.Mod, card.Kind);
            Assert.AreEqual(Rarity.Rare, card.Rarity);
            Assert.AreEqual(1, card.Tags.Count);
            Assert.AreEqual(BuildFixtures.FireTag, card.Tags[0].Id);
            Assert.AreEqual(3, card.Texts.Count);
            Assert.AreEqual("weapon.category.melee", card.Texts[0].LabelKey);
            Assert.AreEqual(def.MeleeDescKey, card.Texts[0].TextKey);
            Assert.AreEqual("weapon.category.ranged", card.Texts[1].LabelKey);
            Assert.AreEqual(def.RangedDescKey, card.Texts[1].TextKey);
            Assert.AreEqual("weapon.category.casting", card.Texts[2].LabelKey);
            Assert.AreEqual(def.CastingDescKey, card.Texts[2].TextKey);
            Assert.AreEqual(BuildFixtures.MeleeBonus, (float)card.Texts[0].Args["meleeBonus"], 1e-6f);
            Assert.AreEqual(BuildFixtures.RangedBonus, (float)card.Texts[1].Args["rangedBonus"], 1e-6f);
        }
    }
}
