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
    /// 任务 3.1:武器库存。对应 weapons 规格的"武器携带上限""手动切换武器""拾取与替换武器"。
    /// </summary>
    public class WeaponInventoryTests
    {
        private const float Frame = BuildFixtures.Frame;

        private BuildHarness _h;
        private WeaponInventory _weapons;

        [SetUp]
        public void SetUp()
        {
            _h = new BuildHarness(31UL);
            _weapons = _h.Build.Weapons;
        }

        [Test]
        public void 携带上限与换武时长来自数据表()
        {
            WeaponRulesConfig config = _h.Build.Config.Weapons;
            Assert.AreEqual(config.CarryLimit, _weapons.Capacity);
            Assert.AreEqual(config.CarryLimitMax, _weapons.MaxCapacity);
            Assert.AreEqual(config.SwapDuration, _weapons.SwapDuration, 1e-6f);

            // 规格的起始默认值:携带 2 把,最多 4 把,换武 0.25 秒。
            Assert.AreEqual(2, config.CarryLimit);
            Assert.AreEqual(4, config.CarryLimitMax);
            Assert.AreEqual(0.25f, config.SwapDuration, 1e-6f);
        }

        [Test]
        public void 场景_起始携带两把_无法持有第3把()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            Assert.AreEqual(2, _weapons.Count);
            Assert.IsTrue(_weapons.IsFull);

            WeaponInstance third = _weapons.Create(BuildFixtures.Rapier, Rarity.Common);
            AcquireResult result = _weapons.PickUp(third);

            Assert.AreEqual(AcquireStatus.NeedsDecision, result.Status);
            Assert.AreEqual(2, _weapons.Count);
            Assert.IsFalse(third.IsCarried);
            CollectionAssert.AreEqual(new[] { sword, gun }, _weapons.GetCarried());
        }

        [Test]
        public void 场景_扩容后多带一把()
        {
            _h.Give(BuildFixtures.Sword, Rarity.Common);
            _h.Give(BuildFixtures.Gun, Rarity.Common);

            Assert.AreEqual(1, _weapons.RaiseCapacity(1));
            WeaponInstance third = _h.Give(BuildFixtures.Rapier, Rarity.Common);

            Assert.AreEqual(3, _weapons.Count);
            Assert.AreEqual(2, third.SlotIndex);
        }

        [Test]
        public void 携带上限的扩容不超过最大值()
        {
            Assert.AreEqual(2, _weapons.RaiseCapacity(5));
            Assert.AreEqual(_weapons.MaxCapacity, _weapons.Capacity);
            Assert.AreEqual(0, _weapons.RaiseCapacity(1));
        }

        [Test]
        public void 第一把武器直接拿在手里_之后拾取进空位不改变手持()
        {
            Assert.IsNull(_weapons.Held);
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            Assert.AreSame(sword, _weapons.Held);
            Assert.IsFalse(_weapons.IsSwapping);

            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            Assert.AreSame(sword, _weapons.Held, "拾取进空位不替玩家换武");
            Assert.AreEqual(1, gun.SlotIndex);
            Assert.IsTrue(gun.IsCarried);
            Assert.IsFalse(gun.IsHeld);
        }

        [Test]
        public void 场景_顺序切换_短暂换武动作后手持枪()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            List<HeldWeaponChangedEvent> changes = _h.Capture<HeldWeaponChangedEvent>();

            Assert.IsTrue(_weapons.SwitchNext());

            Assert.IsTrue(_weapons.IsSwapping);
            Assert.AreSame(gun, _weapons.SwapTarget);
            _h.Advance(_weapons.SwapDuration - 2f * Frame);
            Assert.IsTrue(_weapons.IsSwapping, "换武动作还没做完");
            Assert.AreSame(sword, _weapons.Held);

            _h.Advance(4f * Frame);
            Assert.IsFalse(_weapons.IsSwapping);
            Assert.AreSame(gun, _weapons.Held);
            Assert.IsTrue(gun.IsHeld);
            Assert.AreEqual(1, changes.Count);
            Assert.AreSame(sword, changes[0].Previous);
            Assert.AreSame(gun, changes[0].Current);

            // 再按一次"下一把"循环回到剑;"上一把"同理。
            Assert.IsTrue(_weapons.SwitchNext());
            _h.FinishSwap();
            Assert.AreSame(sword, _weapons.Held);
            Assert.IsTrue(_weapons.SwitchPrevious());
            _h.FinishSwap();
            Assert.AreSame(gun, _weapons.Held);
        }

        [Test]
        public void 场景_按栏位直接选择_携带三把时直接切到第3栏位()
        {
            _weapons.RaiseCapacity(1);
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            _h.Give(BuildFixtures.Gun, Rarity.Common);
            WeaponInstance third = _h.Give(BuildFixtures.Rapier, Rarity.Common);
            Assert.AreSame(sword, _weapons.Held);

            Assert.IsTrue(_weapons.SwitchTo(2));
            _h.FinishSwap();

            Assert.AreSame(third, _weapons.Held, "直接到第 3 栏位,不经过第 2 栏位");
            Assert.AreEqual(2, _weapons.HeldIndex);
        }

        [Test]
        public void 按栏位选择空栏位_越界或已经在手里的武器时不切换()
        {
            _weapons.RaiseCapacity(1);
            _h.Give(BuildFixtures.Sword, Rarity.Common);
            _h.Give(BuildFixtures.Gun, Rarity.Common);

            Assert.IsFalse(_weapons.SwitchTo(2), "第 3 栏位是空的");
            Assert.IsFalse(_weapons.SwitchTo(7));
            Assert.IsFalse(_weapons.SwitchTo(-1));
            Assert.IsFalse(_weapons.SwitchTo(0), "已经拿在手里");
            Assert.IsFalse(_weapons.IsSwapping);
        }

        [Test]
        public void 只带一把武器时顺序切换无效()
        {
            _h.Give(BuildFixtures.Sword, Rarity.Common);
            Assert.IsFalse(_weapons.SwitchNext());
            Assert.IsFalse(_weapons.SwitchPrevious());
        }

        [Test]
        public void 换武期间不能攻击()
        {
            _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            _h.Hold(gun);
            List<ShotFiredEvent> shots = _h.Capture<ShotFiredEvent>();

            // 从枪换到剑的途中:普攻、专属动作、武器技能都不可用,按住普攻也不会开枪。
            Assert.IsTrue(_weapons.SwitchNext());
            _weapons.TriggerHeld = true;
            Assert.IsFalse(_weapons.CanAttack);
            Assert.IsFalse(_weapons.PressNormal());
            Assert.IsFalse(_weapons.BeginSpecial());
            Assert.IsFalse(_weapons.TryUseSkill());
            _h.Advance(_weapons.SwapDuration - 2f * Frame);
            Assert.AreEqual(0, shots.Count);
            _weapons.TriggerHeld = false;

            _h.Advance(4f * Frame);
            Assert.IsTrue(_weapons.CanAttack);
            Assert.IsTrue(_weapons.PressNormal(), "换武完成后可以用剑普攻");
        }

        [Test]
        public void 场景_换武时可以闪避_换武照常完成()
        {
            _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);

            Assert.IsTrue(_weapons.SwitchNext());
            _h.Advance(2f * Frame);
            Assert.IsTrue(_weapons.IsSwapping);

            Assert.AreEqual(DodgeResult.Started, _h.Player.Dodge.TryStart());
            Assert.IsTrue(_h.Player.Dodge.IsDodging);
            Assert.IsTrue(_weapons.IsSwapping, "闪避不打断换武");

            _h.FinishSwap();
            Assert.AreSame(gun, _weapons.Held);
        }

        [Test]
        public void 换武途中切回原来的武器会取消换武_改换目标会重新计时()
        {
            _weapons.RaiseCapacity(1);
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            _h.Give(BuildFixtures.Gun, Rarity.Common);
            WeaponInstance third = _h.Give(BuildFixtures.Rapier, Rarity.Common);

            Assert.IsTrue(_weapons.SwitchTo(1));
            _h.Advance(_weapons.SwapDuration * 0.6f);
            Assert.IsTrue(_weapons.SwitchTo(2), "改换目标");
            _h.Advance(_weapons.SwapDuration * 0.6f);
            Assert.IsTrue(_weapons.IsSwapping, "改换目标后重新计时");
            Assert.AreSame(third, _weapons.SwapTarget);

            Assert.IsTrue(_weapons.SwitchTo(0), "切回手里原来那一把");
            Assert.IsFalse(_weapons.IsSwapping);
            Assert.AreSame(sword, _weapons.Held);
            Assert.IsTrue(_weapons.CanAttack);
        }

        [Test]
        public void 换武会中止手里武器正在进行的攻击_连击从第一段重新开始()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            _h.Give(BuildFixtures.Gun, Rarity.Common);

            _h.Slash(_h.Enemy());
            Assert.AreEqual(1, sword.Combo.NextStage);
            Assert.IsTrue(_weapons.PressNormal());
            Assert.IsTrue(sword.Combo.IsAttacking);

            Assert.IsTrue(_weapons.SwitchNext());

            Assert.IsFalse(sword.Combo.Runner.IsRunning);
            Assert.IsNull(_h.Player.CurrentAction);
            Assert.AreEqual(0, sword.Combo.NextStage);
        }

        [Test]
        public void 打空自动换弹时仍手持枪_不自动换武()
        {
            _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            _h.Hold(gun);
            _weapons.TriggerHeld = true;
            _h.Advance(3f);
            Assert.IsTrue(gun.Gun.Magazine.IsReloading);
            Assert.AreSame(gun, _weapons.Held);
            Assert.IsFalse(_weapons.IsSwapping);
        }

        [Test]
        public void 收招期间可手动换弹且不退出瞄准_收起后继续换弹()
        {
            Assert.IsFalse(_weapons.TryReload());
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            Assert.IsFalse(_weapons.TryReload());
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            _h.Hold(gun);
            Assert.IsTrue(_weapons.BeginSpecial());
            _weapons.TriggerHeld = true;
            _h.Advance(Frame);
            _weapons.TriggerHeld = false;
            Assert.AreEqual(AttackPhase.Recovery, gun.Gun.Runner.Phase);
            Assert.IsTrue(_weapons.TryReload());
            Assert.IsTrue(gun.IsAiming);
            _h.Hold(sword);
            _h.Advance(gun.Def.Magazine.ReloadDuration);
            Assert.AreEqual(gun.Def.Magazine.Capacity, gun.Gun.Magazine.Remaining);
            Assert.IsFalse(gun.Gun.Magazine.IsReloading);
        }

        [Test]
        public void 换武或无法行动时不能手动换弹_收起后不自动补弹()
        {
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            _h.Give(BuildFixtures.Sword, Rarity.Common);
            _h.FireOnce();
            Assert.IsTrue(_weapons.SwitchNext());
            Assert.IsFalse(_weapons.TryReload());
            _h.Advance(gun.Def.Magazine.ReloadDuration + _weapons.SwapDuration);
            _h.Hold(gun);
            Assert.AreEqual(gun.Def.Magazine.Capacity - 1, gun.Gun.Magazine.Remaining);
            int maxStacks = _h.Combat.Content.Statuses.Get(StatusIds.Freeze).MaxStacks;
            _h.Player.Statuses.Apply(StatusIds.Freeze, maxStacks, null);
            Assert.IsFalse(_weapons.TryReload());
        }

        [Test]
        public void 换弹中可使用枪技能_不耗弹且冷却独立()
        {
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            _h.FireOnce();
            Assert.IsTrue(_weapons.TryReload());
            List<SpawnProjectileRequest> requests = _h.Capture<SpawnProjectileRequest>();
            Assert.IsTrue(_weapons.TryUseSkill());
            _h.Advance(gun.Def.Skill.Timeline.TotalDuration + 2f * Frame);
            Assert.AreEqual(1, requests.Count);
            Assert.AreEqual(0f, requests[0].Projectiles[0].MagazineSpentFraction);
            Assert.AreEqual(gun.Def.Magazine.Capacity - 1, gun.Gun.Magazine.Remaining);
            Assert.IsTrue(gun.Gun.Magazine.IsReloading);
            _h.Advance(gun.Def.Magazine.ReloadDuration);
            Assert.AreEqual(gun.Def.Magazine.Capacity, gun.Gun.Magazine.Remaining);
            Assert.IsFalse(gun.SkillCooldown.IsReady);
        }

        [Test]
        public void 场景_满栏位时替换_要求选择替换哪一把_被替换的武器掉落在房间里()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            WeaponInstance rapier = _weapons.Create(BuildFixtures.Rapier, Rarity.Rare);
            List<WeaponDroppedEvent> drops = _h.Capture<WeaponDroppedEvent>();

            AcquireResult result = _weapons.PickUp(rapier);

            // 游戏要求选择替换哪一把:候选是携带的两把武器,在选择之前什么都没有变。
            Assert.AreEqual(AcquireStatus.NeedsDecision, result.Status);
            Assert.AreEqual(ItemKind.Weapon, result.Pending.Kind);
            Assert.AreSame(rapier, result.Pending.Weapon);
            CollectionAssert.AreEqual(new object[] { sword, gun }, result.Pending.Candidates);
            Assert.AreEqual(0, _weapons.DroppedInRoom.Count);
            Assert.AreEqual(0, drops.Count);

            AcquireResult replaced = result.Pending.Replace(gun);

            Assert.AreEqual(AcquireStatus.Acquired, replaced.Status);
            Assert.AreSame(rapier, replaced.Item);
            Assert.AreSame(gun, replaced.Removed);
            CollectionAssert.AreEqual(new[] { sword, rapier }, _weapons.GetCarried());
            Assert.AreEqual(1, rapier.SlotIndex, "新武器进入被替换武器的栏位");
            Assert.IsFalse(gun.IsCarried);
            CollectionAssert.AreEqual(new[] { gun }, _weapons.DroppedInRoom);
            Assert.AreEqual(1, drops.Count);
            Assert.AreSame(gun, drops[0].Dropped);
            Assert.AreSame(sword, _weapons.Held, "替换没拿在手里的那一把,不改变手持");
        }

        [Test]
        public void 满栏位时放弃拾取_什么都不改变()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            WeaponInstance rapier = _weapons.Create(BuildFixtures.Rapier, Rarity.Common);

            PendingAcquisition pending = _weapons.PickUp(rapier).Pending;
            AcquireResult abandoned = pending.Abandon();

            Assert.AreEqual(AcquireStatus.Abandoned, abandoned.Status);
            CollectionAssert.AreEqual(new[] { sword, gun }, _weapons.GetCarried());
            Assert.AreEqual(0, _weapons.DroppedInRoom.Count);
            Assert.IsFalse(rapier.IsCarried);

            // 已经处理过的待决定项不能再用。
            Assert.AreEqual(AcquireStatus.Rejected, pending.Replace(sword).Status);
            Assert.IsTrue(sword.IsCarried);
        }

        [Test]
        public void 替换手里的武器_新武器在手里并经过一次换武动作()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            _h.Give(BuildFixtures.Gun, Rarity.Common);
            WeaponInstance rapier = _weapons.Create(BuildFixtures.Rapier, Rarity.Common);

            _weapons.PickUp(rapier).Pending.Replace(sword);

            Assert.AreSame(rapier, _weapons.Held);
            Assert.IsTrue(_weapons.IsSwapping);
            Assert.IsFalse(_weapons.CanAttack);
            _h.FinishSwap();
            Assert.AreSame(rapier, _weapons.Held);
            Assert.IsTrue(_weapons.CanAttack);
        }

        [Test]
        public void 场景_替换时保留模组_两个模组回到模组储备没有丢失()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Rare);
            _h.Give(BuildFixtures.Gun, Rarity.Common);
            ModInstance first = _h.GiveModOn(BuildFixtures.PowerMod, sword);
            ModInstance second = _h.GiveModOn(BuildFixtures.FrostMod, sword);
            Assert.AreEqual(2, sword.InstalledModCount);
            Assert.AreEqual(0, _h.Build.Mods.Reserve.Count);

            // 战斗中拾取武器也一样:模组自动卸下不算玩家的拆装操作。
            _h.Build.EnemiesAlive = true;
            WeaponInstance rapier = _weapons.Create(BuildFixtures.Rapier, Rarity.Common);
            _weapons.PickUp(rapier).Pending.Replace(sword);

            CollectionAssert.AreEquivalent(new[] { first, second }, _h.Build.Mods.Reserve);
            Assert.IsFalse(first.IsInstalled);
            Assert.IsFalse(second.IsInstalled);
            Assert.AreEqual(0, sword.InstalledModCount);
            Assert.AreEqual(2, _h.Build.Mods.GetAll().Count, "模组一个都没有丢");
            Assert.AreEqual(1f, sword.Stats.Get(StatIds.DamageDealt), 1e-6f, "卸下后模组的效果随之撤销");
        }

        [Test]
        public void 替换时回到储备的模组不会因为储备已满而丢失()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Epic);
            _h.Give(BuildFixtures.Gun, Rarity.Common);
            _h.GiveModOn(BuildFixtures.PowerMod, sword);
            _h.GiveModOn(BuildFixtures.FrostMod, sword);
            _h.GiveModOn(BuildFixtures.WindMod, sword);
            for (int i = 0; i < _h.Build.Mods.ReserveLimit - 1; i++)
            {
                _h.GiveMod(BuildFixtures.PowerMod);
            }

            WeaponInstance rapier = _weapons.Create(BuildFixtures.Rapier, Rarity.Common);
            var mods = _h.Build.Mods;
            var pending = _weapons.PickUp(rapier).Pending;
            var reserve = new System.Collections.Generic.List<ModInstance>(mods.Reserve);
            var installed = mods.GetInstalled();
            Assert.AreEqual(2, mods.RequiredDiscards(sword));
            Assert.IsFalse(pending.Replace(sword).Succeeded);
            Assert.IsFalse(pending.Replace(sword, new[] { reserve[0], reserve[0] }).Succeeded);
            Assert.IsFalse(pending.Replace(sword, new[] { reserve[1], installed[0] }).Succeeded);
            Assert.IsFalse(pending.IsResolved);
            CollectionAssert.AreEqual(reserve, mods.Reserve);
            CollectionAssert.AreEquivalent(installed, mods.GetInstalled());
            Assert.IsTrue(sword.IsCarried);
            Assert.IsEmpty(_weapons.DroppedInRoom);
            Assert.IsTrue(pending.Replace(sword, new[] { reserve[0], reserve[2] }).Succeeded);
            Assert.AreEqual(mods.ReserveLimit, mods.Reserve.Count);
            Assert.AreEqual(0, mods.ReserveOverflow);
            CollectionAssert.IsSubsetOf(installed, mods.Reserve);
            CollectionAssert.Contains(mods.Reserve, reserve[1]);
            Assert.IsTrue(_h.Build.Mods.IsReserveFull);
        }

        [Test]
        public void 场景_离开房间前可以换回_与掉落的旧武器交互把它换回来()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            WeaponInstance rapier = _weapons.Create(BuildFixtures.Rapier, Rarity.Common);
            _weapons.PickUp(rapier).Pending.Replace(sword);
            CollectionAssert.AreEqual(new[] { sword }, _weapons.DroppedInRoom);

            // 与掉落的旧武器交互:栏位仍然是满的,再选一次替换对象,把新武器换下去。
            AcquireResult result = _weapons.PickUp(sword);
            Assert.AreEqual(AcquireStatus.NeedsDecision, result.Status);
            AcquireResult back = result.Pending.Replace(rapier);

            Assert.AreEqual(AcquireStatus.Acquired, back.Status);
            CollectionAssert.AreEqual(new[] { sword, gun }, _weapons.GetCarried());
            Assert.IsTrue(sword.IsCarried);
            CollectionAssert.AreEqual(new[] { rapier }, _weapons.DroppedInRoom, "换下来的那一把现在掉在房间里");
        }

        [Test]
        public void 离开房间后掉落的武器不再保留()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            _h.Give(BuildFixtures.Gun, Rarity.Common);
            WeaponInstance rapier = _weapons.Create(BuildFixtures.Rapier, Rarity.Common);
            _weapons.PickUp(rapier).Pending.Replace(sword);
            Assert.IsTrue(_h.Build.Cooldowns.Contains(sword.SkillCooldownKey));

            _h.Build.LeaveRoom();

            Assert.AreEqual(0, _weapons.DroppedInRoom.Count);
            Assert.IsFalse(_h.Build.Cooldowns.Contains(sword.SkillCooldownKey));
            Assert.IsTrue(_h.Build.Cooldowns.Contains(rapier.SkillCooldownKey));
        }

        [Test]
        public void 已经在携带中的武器不能再拾取()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            AcquireResult result = _weapons.PickUp(sword);
            Assert.AreEqual(AcquireStatus.Rejected, result.Status);
            Assert.AreEqual(AcquireRejection.AlreadyOwned, result.Rejection);
            Assert.AreEqual(1, _weapons.Count);
        }

        [Test]
        public void 收起的武器的技能冷却继续计时()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);

            Assert.IsTrue(_weapons.TryUseSkill());
            Assert.IsFalse(sword.SkillCooldown.IsReady);
            _h.Advance(sword.Def.Skill.Timeline.TotalDuration + Frame);

            _h.Hold(gun);
            _h.Advance(sword.Def.Skill.Cooldown);
            _h.Hold(sword);

            Assert.IsTrue(sword.SkillCooldown.IsReady);
            Assert.IsTrue(_weapons.TryUseSkill());
        }

        [Test]
        public void 武器技能冷却中再按会被拒绝并发出提示事件()
        {
            _h.Give(BuildFixtures.Sword, Rarity.Common);
            List<CooldownRejectedEvent> rejected = _h.Capture<CooldownRejectedEvent>();

            Assert.IsTrue(_weapons.TryUseSkill());
            _h.Advance(1f);
            Assert.IsFalse(_weapons.TryUseSkill());

            Assert.AreEqual(1, rejected.Count);
            Assert.Greater(rejected[0].Remaining, 0f);
        }

        [Test]
        public void 专属动作随手持武器不同_持剑格挡_持枪瞄准()
        {
            _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);

            Assert.IsTrue(_weapons.BeginSpecial());
            Assert.IsTrue(_h.Player.Guard.IsGuarding);
            Assert.IsFalse(gun.IsAiming);
            _weapons.EndSpecial();
            Assert.IsFalse(_h.Player.Guard.IsGuarding);

            _h.Advance(_h.Player.Guard.Config.WhiffCooldown + Frame);
            _h.Hold(gun);
            Assert.IsTrue(_weapons.BeginSpecial());
            Assert.IsTrue(gun.IsAiming);
            Assert.IsFalse(_h.Player.Guard.IsGuarding);
            _weapons.EndSpecial();
            Assert.IsFalse(gun.IsAiming);
        }
    }
}
