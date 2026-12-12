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
    /// 任务 3.4:遗物、加成、主动技能槽。对应 build-system 规格的"被动遗物""三选一加成""加成可以升级"
    /// "角色主动技能""主动技能与武器无关",以及 hud-and-menus 规格"替换确认"需要的数据。
    /// </summary>
    public class RelicBoonSkillTests
    {
        private const float Frame = BuildFixtures.Frame;
        private const float BaseMoveSpeed = 5f;

        private BuildHarness _h;
        private PlayerBuild _build;
        private WeaponInstance _sword;
        private WeaponInstance _gun;

        [SetUp]
        public void SetUp()
        {
            _h = new BuildHarness(34UL);
            _build = _h.Build;
            _h.Player.Stats.SetBase(StatIds.MoveSpeed, BaseMoveSpeed);
            _sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            _gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
        }

        private void KillOneEnemy()
        {
            _h.Hold(_sword);
            HitResult hit = _h.Slash(_h.Enemy(1f));
            Assert.IsTrue(hit.Killed);
        }

        private void FillRelics()
        {
            for (int i = 1; i <= _build.Relics.Limit; i++)
            {
                Assert.AreEqual(AcquireStatus.Acquired, _h.Acquire(BuildFixtures.PlainRelicPrefix + i).Status);
            }

            Assert.IsTrue(_build.Relics.IsFull);
        }

        // ---------- 遗物 ----------

        [Test]
        public void 场景_遗物立即生效_之后每次击杀都触发无需任何装配操作()
        {
            AcquireResult result = _h.Acquire(BuildFixtures.HasteRelic);
            Assert.AreEqual(AcquireStatus.Acquired, result.Status);
            Assert.IsTrue(_build.Relics.Has(BuildFixtures.HasteRelic));
            Assert.AreEqual(BaseMoveSpeed, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f, "还没有击杀");

            // 没有做任何装配:第一次击杀就触发。
            KillOneEnemy();
            Assert.AreEqual(BaseMoveSpeed * (1f + BuildFixtures.HasteBonus), _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-3f);

            // 短暂:过了持续时间恢复原速。
            _h.Advance(BuildFixtures.HasteDuration + 2f * Frame);
            Assert.AreEqual(BaseMoveSpeed, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);

            // 之后每次击杀都触发,换一把武器击杀也一样(遗物作用于角色)。
            KillOneEnemy();
            Assert.AreEqual(BaseMoveSpeed * (1f + BuildFixtures.HasteBonus), _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-3f);
            _h.Advance(BuildFixtures.HasteDuration + 2f * Frame);
            _h.Hold(_gun);
            Assert.IsTrue(_h.Shoot(_h.Enemy(1f)).Killed);
            Assert.AreEqual(BaseMoveSpeed * (1f + BuildFixtures.HasteBonus), _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-3f);
        }

        [Test]
        public void 遗物携带上限来自数据表_起始默认值为8()
        {
            Assert.AreEqual(_build.Config.Relics.CarryLimit, _build.Relics.Limit);
            Assert.AreEqual(8, _build.Relics.Limit);
        }

        [Test]
        public void 场景_遗物达到上限_要求选择一件现有遗物替换或放弃新遗物()
        {
            FillRelics();
            var before = new List<RelicInstance>(_build.Relics.Items);
            float healthBefore = _h.Player.MaxHealth;

            AcquireResult result = _h.Acquire(BuildFixtures.HasteRelic);

            // 界面要并列展示新遗物和现有的全部遗物;在玩家选定之前什么都没有变。
            Assert.AreEqual(AcquireStatus.NeedsDecision, result.Status);
            Assert.AreEqual(ItemKind.Relic, result.Pending.Kind);
            Assert.AreEqual(BuildFixtures.HasteRelic, result.Pending.Def.Id);
            CollectionAssert.AreEqual(before, result.Pending.Candidates);
            CollectionAssert.AreEqual(before, _build.Relics.Items);
            Assert.IsFalse(_build.Relics.Has(BuildFixtures.HasteRelic));
            Assert.AreEqual(healthBefore, _h.Player.MaxHealth, 1e-4f);
        }

        [Test]
        public void 遗物达到上限_选定一件替换_旧遗物失效新遗物立即生效()
        {
            FillRelics();
            float healthBefore = _h.Player.MaxHealth;
            RelicInstance replaced = _build.Relics.Items[3];
            PendingAcquisition pending = _h.Acquire(BuildFixtures.HasteRelic).Pending;

            AcquireResult result = pending.Replace(replaced);

            Assert.AreEqual(AcquireStatus.Acquired, result.Status);
            Assert.AreSame(replaced, result.Removed);
            Assert.AreEqual(_build.Relics.Limit, _build.Relics.Items.Count);
            CollectionAssert.DoesNotContain(_build.Relics.Items, replaced);
            Assert.AreSame(result.Item, _build.Relics.Items[3], "新遗物进入被替换遗物的位置");
            Assert.AreEqual(healthBefore - replaced.Def.GetValue("health"), _h.Player.MaxHealth, 1e-4f, "被替换的遗物立即失效");

            KillOneEnemy();
            Assert.AreEqual(BaseMoveSpeed * (1f + BuildFixtures.HasteBonus), _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-3f, "新遗物立即生效");
        }

        [Test]
        public void 遗物达到上限_放弃新遗物_构筑保持原样()
        {
            FillRelics();
            var before = new List<RelicInstance>(_build.Relics.Items);
            PendingAcquisition pending = _h.Acquire(BuildFixtures.HasteRelic).Pending;

            Assert.AreEqual(AcquireStatus.Abandoned, pending.Abandon().Status);

            CollectionAssert.AreEqual(before, _build.Relics.Items);
            Assert.AreEqual(AcquireStatus.Rejected, pending.Replace(before[0]).Status, "放弃之后不能再用同一个待决定项替换");
            CollectionAssert.AreEqual(before, _build.Relics.Items);
        }

        [Test]
        public void 被替换掉的遗物_它的订阅和正在生效的限时效果一并撤销()
        {
            _h.Acquire(BuildFixtures.HasteRelic);
            for (int i = 1; i < _build.Relics.Limit; i++)
            {
                _h.Acquire(BuildFixtures.PlainRelicPrefix + i);
            }

            KillOneEnemy();
            Assert.Greater(_h.Player.Stats.Get(StatIds.MoveSpeed), BaseMoveSpeed);
            RelicInstance haste = _build.Relics.Find(BuildFixtures.HasteRelic);

            _h.Acquire(BuildFixtures.PlainRelicPrefix + 9).Pending.Replace(haste);

            Assert.AreEqual(BaseMoveSpeed, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f, "正在生效的加速随遗物一起消失");
            KillOneEnemy();
            Assert.AreEqual(BaseMoveSpeed, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f, "之后的击杀不再触发");
        }

        [Test]
        public void 已经携带的遗物不能重复获得()
        {
            _h.Acquire(BuildFixtures.HasteRelic);
            ContentDef def = _build.Content.Find(BuildFixtures.HasteRelic);

            Assert.IsFalse(_build.CanAcquire(def));
            AcquireResult result = _build.Acquire(def);

            Assert.AreEqual(AcquireStatus.Rejected, result.Status);
            Assert.AreEqual(AcquireRejection.AlreadyOwned, result.Rejection);
            Assert.AreEqual(1, _build.Relics.Items.Count);
        }

        // ---------- 加成 ----------

        [Test]
        public void 场景_加成对所有武器生效_剑和枪的普攻都能附加燃烧()
        {
            Assert.AreEqual(AcquireStatus.Acquired, _h.Acquire(BuildFixtures.BurnBoon).Status);

            _h.Hold(_sword);
            CombatUnit slashed = _h.Enemy();
            _h.Slash(slashed);
            Assert.IsTrue(slashed.Statuses.Has(StatusIds.Burn), "剑的普攻附加了燃烧");

            // 换成当时没有拿在手里的枪:同样生效。
            _h.Hold(_gun);
            CombatUnit shot = _h.Enemy();
            _h.Shoot(shot);
            Assert.IsTrue(shot.Statuses.Has(StatusIds.Burn), "枪的普攻附加了燃烧");
        }

        [Test]
        public void 加成对之后才拾取的武器同样生效()
        {
            _h.Acquire(BuildFixtures.DamageBoon);
            WeaponInstance rapier = _build.Weapons.Create(BuildFixtures.Rapier, Rarity.Common);
            _build.Weapons.PickUp(rapier).Pending.Replace(_gun);

            float expected = 1f + _build.Content.Boons.Get(BuildFixtures.DamageBoon).GetLevelValue(1, "bonus");
            Assert.AreEqual(expected, rapier.Stats.Get(StatIds.DamageDealt), 1e-6f);
            Assert.AreEqual(expected, _sword.Stats.Get(StatIds.DamageDealt), 1e-6f);
        }

        [Test]
        public void 加成没有携带上限()
        {
            Assert.AreEqual(AcquireStatus.Acquired, _h.Acquire(BuildFixtures.BurnBoon).Status);
            Assert.AreEqual(AcquireStatus.Acquired, _h.Acquire(BuildFixtures.DamageBoon).Status);
            Assert.AreEqual(2, _build.Boons.Items.Count);
        }

        [Test]
        public void 场景_重复选择升级_从1级升到2级效果增强()
        {
            BoonDef def = _build.Content.Boons.Get(BuildFixtures.DamageBoon);

            AcquireResult first = _build.Acquire(def);
            Assert.AreEqual(AcquireStatus.Acquired, first.Status);
            Assert.AreEqual(1, _build.Boons.LevelOf(def.Id));
            float level1 = _h.Player.Stats.Get(StatIds.DamageDealt);
            Assert.AreEqual(1f + def.GetLevelValue(1, "bonus"), level1, 1e-6f);

            AcquireResult second = _build.Acquire(def);

            Assert.AreEqual(AcquireStatus.Upgraded, second.Status);
            Assert.AreSame(first.Item, second.Item, "是同一个加成升级,而不是多了一个");
            Assert.AreEqual(1, _build.Boons.Items.Count);
            Assert.AreEqual(2, _build.Boons.LevelOf(def.Id));
            float level2 = _h.Player.Stats.Get(StatIds.DamageDealt);
            Assert.Greater(level2, level1);
            Assert.AreEqual(1f + def.GetLevelValue(2, "bonus"), level2, 1e-6f, "新等级取代旧等级,不是两级叠加");

            // 效果体现在两把武器的实际伤害上。
            _h.Hold(_sword);
            Assert.AreEqual(_sword.Damage * _sword.Def.Combo.Stages[0].DamageScale * level2, _h.Slash(_h.Enemy()).Damage, 1e-3f);
        }

        [Test]
        public void 场景_满级不再出现_3级的加成不能再获得()
        {
            BoonDef def = _build.Content.Boons.Get(BuildFixtures.DamageBoon);
            Assert.AreEqual(3, def.MaxLevel);
            _build.Acquire(def);
            _build.Acquire(def);
            Assert.IsTrue(_build.CanAcquire(def));
            Assert.AreEqual(AcquireStatus.Upgraded, _build.Acquire(def).Status);
            Assert.AreEqual(3, _build.Boons.LevelOf(def.Id));

            // 候选生成用它排除满级的加成。
            Assert.IsFalse(_build.CanAcquire(def));
            Assert.IsFalse(ItemCards.ForOffer(def, _build).CanAcquire);

            AcquireResult result = _build.Acquire(def);
            Assert.AreEqual(AcquireStatus.Rejected, result.Status);
            Assert.AreEqual(AcquireRejection.MaxLevel, result.Rejection);
            Assert.AreEqual(3, _build.Boons.LevelOf(def.Id));
            Assert.AreEqual(1f + def.GetLevelValue(3, "bonus"), _h.Player.Stats.Get(StatIds.DamageDealt), 1e-6f);
        }

        [Test]
        public void 加成卡片标出可升级_并展示选了之后那一级的数值()
        {
            BoonDef def = _build.Content.Boons.Get(BuildFixtures.DamageBoon);

            ItemCard fresh = ItemCards.ForOffer(def, _build);
            Assert.IsFalse(fresh.IsUpgrade);
            Assert.AreEqual(0, fresh.CurrentLevel);
            Assert.AreEqual(1, fresh.ShownLevel);
            Assert.AreEqual(3, fresh.MaxLevel);
            Assert.AreEqual("boon.target.general", fresh.Texts[0].LabelKey);
            Assert.AreEqual(def.GetLevelValue(1, "bonus"), (float)fresh.Texts[0].Args["bonus"], 1e-6f);

            _build.Acquire(def);
            ItemCard upgrade = ItemCards.ForOffer(def, _build);
            Assert.IsTrue(upgrade.IsUpgrade, "已拥有且未满级:可升级");
            Assert.AreEqual(1, upgrade.CurrentLevel);
            Assert.AreEqual(2, upgrade.ShownLevel);
            Assert.AreEqual(def.GetLevelValue(2, "bonus"), (float)upgrade.Texts[0].Args["bonus"], 1e-6f);

            ItemCard owned = ItemCards.ForOwned(_build.Boons.Find(def.Id), _build);
            Assert.AreEqual(1, owned.ShownLevel);
            Assert.AreEqual(def.GetLevelValue(1, "bonus"), (float)owned.Texts[0].Args["bonus"], 1e-6f);
        }

        // ---------- 主动技能 ----------

        [Test]
        public void 主动技能槽的数量来自数据表_起始为1个()
        {
            Assert.AreEqual(_build.Config.Skills.Slots, _build.Skills.SlotCount);
            Assert.AreEqual(1, _build.Skills.SlotCount);
            Assert.AreEqual(2, _build.Config.Skills.SlotsMax);
        }

        [Test]
        public void 场景_释放主动技能_不在冷却中时技能释放并进入冷却()
        {
            AcquireResult acquired = _h.Acquire(BuildFixtures.PulseSkill);
            Assert.AreEqual(AcquireStatus.Acquired, acquired.Status);
            SkillInstance skill = _build.Skills.Get(0);
            Assert.AreSame(acquired.Item, skill);
            List<AreaEffectRequest> requests = _h.Capture<AreaEffectRequest>();
            List<CooldownRejectedEvent> rejected = _h.Capture<CooldownRejectedEvent>();
            Cooldown cooldown = _build.Skills.CooldownOf(0);
            Assert.IsTrue(cooldown.IsReady);

            Assert.IsTrue(_build.Skills.TryUse(0));

            Assert.AreEqual(1, requests.Count, "技能释放");
            Assert.IsFalse(cooldown.IsReady, "进入冷却");
            Assert.AreEqual(skill.Def.Cooldown, cooldown.Remaining, 1e-4f);

            // 冷却中再按:不释放,并发出"仍在冷却"的事件。
            _h.Advance(1f);
            Assert.IsFalse(_build.Skills.TryUse(0));
            Assert.AreEqual(1, requests.Count);
            Assert.AreEqual(1, rejected.Count);

            // 冷却结束后可以再次释放。
            _h.Advance(skill.Def.Cooldown);
            Assert.IsTrue(cooldown.IsReady);
            Assert.IsTrue(_build.Skills.TryUse(0));
            Assert.AreEqual(2, requests.Count);
        }

        [Test]
        public void 空的技能槽和不能行动的角色不能释放技能()
        {
            Assert.IsFalse(_build.Skills.TryUse(0), "槽里没有技能");
            _h.Acquire(BuildFixtures.PulseSkill);
            Assert.IsFalse(_build.Skills.TryUse(1), "没有这个槽");

            _h.Player.SetHealth(0f);
            Assert.IsFalse(_build.Skills.TryUse(0));
            Assert.IsTrue(_build.Skills.CooldownOf(0).IsReady, "没有释放就不进入冷却");
        }

        [Test]
        public void 场景_没有空槽时替换_要求替换现有技能或放弃新技能()
        {
            _h.Acquire(BuildFixtures.PulseSkill);
            SkillInstance existing = _build.Skills.Get(0);

            AcquireResult result = _h.Acquire(BuildFixtures.OtherSkill);

            Assert.AreEqual(AcquireStatus.NeedsDecision, result.Status);
            Assert.AreEqual(ItemKind.Skill, result.Pending.Kind);
            CollectionAssert.AreEqual(new object[] { existing }, result.Pending.Candidates);
            Assert.AreSame(existing, _build.Skills.Get(0), "在玩家决定之前技能没有变");

            // 放弃:保持原样。
            Assert.AreEqual(AcquireStatus.Abandoned, result.Pending.Abandon().Status);
            Assert.AreSame(existing, _build.Skills.Get(0));

            // 再选一次并替换。
            AcquireResult replaced = _h.Acquire(BuildFixtures.OtherSkill).Pending.Replace(existing);
            Assert.AreEqual(AcquireStatus.Acquired, replaced.Status);
            Assert.AreSame(existing, replaced.Removed);
            Assert.AreEqual(BuildFixtures.OtherSkill, _build.Skills.Get(0).Def.Id);
            Assert.IsFalse(_build.Skills.Has(BuildFixtures.PulseSkill));
            Assert.AreEqual(_build.Skills.Get(0).Def.Cooldown, _build.Skills.CooldownOf(0).Duration, 1e-6f, "冷却时长换成新技能的");
        }

        [Test]
        public void 已经装着的主动技能不能重复获得()
        {
            _h.Acquire(BuildFixtures.PulseSkill);
            ContentDef def = _build.Content.Find(BuildFixtures.PulseSkill);

            Assert.IsFalse(_build.CanAcquire(def));
            Assert.AreEqual(AcquireRejection.AlreadyOwned, _build.Acquire(def).Rejection);
        }

        [Test]
        public void 场景_换武不影响主动技能_冷却继续计时不重置也不暂停()
        {
            _h.Acquire(BuildFixtures.PulseSkill);
            Cooldown cooldown = _build.Skills.CooldownOf(0);
            float total = _build.Skills.Get(0).Def.Cooldown;

            Assert.IsTrue(_build.Skills.TryUse(0));
            _h.Advance(1f);
            float beforeSwitch = cooldown.Remaining;
            Assert.AreEqual(total - 1f, beforeSwitch, 1e-3f);

            // 切换武器:剩余冷却既不重置,也不清零。
            Assert.IsTrue(_build.Weapons.SwitchNext());
            Assert.AreEqual(beforeSwitch, cooldown.Remaining, 1e-6f);

            // 换武动作期间和之后,冷却都照常前进(没有暂停)。
            float swap = _build.Weapons.SwapDuration + 2f * Frame;
            _h.Advance(_build.Weapons.SwapDuration * 0.5f);
            Assert.IsTrue(_build.Weapons.IsSwapping);
            Assert.AreEqual(beforeSwitch - _build.Weapons.SwapDuration * 0.5f, cooldown.Remaining, 2f * Frame);
            _h.Advance(swap - _build.Weapons.SwapDuration * 0.5f);
            Assert.AreSame(_gun, _build.Weapons.Held);
            Assert.AreEqual(beforeSwitch - swap, cooldown.Remaining, 2f * Frame);
            _h.Advance(2f);
            Assert.AreEqual(beforeSwitch - swap - 2f, cooldown.Remaining, 2f * Frame);

            _h.Advance(total);
            Assert.IsTrue(cooldown.IsReady);
        }

        [Test]
        public void 主动技能的效果不依赖手持的武器_也不受装在武器上的模组影响()
        {
            _h.Acquire(BuildFixtures.PulseSkill);
            _h.GiveModOn(BuildFixtures.PowerMod, _sword);
            List<AreaEffectRequest> requests = _h.Capture<AreaEffectRequest>();
            float cooldown = _build.Skills.Get(0).Def.Cooldown;

            _h.Hold(_sword);
            Assert.IsTrue(_build.Skills.TryUse(0));
            float withSword = requests[0].ApplyTo(_h.Enemy()).Damage;

            _h.Advance(cooldown + Frame);
            _h.Hold(_gun);
            Assert.IsTrue(_build.Skills.TryUse(0));
            float withGun = requests[1].ApplyTo(_h.Enemy()).Damage;

            Assert.AreEqual(_build.Skills.Get(0).Def.GetValue("damage"), withSword, 1e-4f);
            Assert.AreEqual(withSword, withGun, 1e-4f);
        }

        [Test]
        public void 主动技能的冷却受角色的主动技能冷却属性影响()
        {
            _h.Acquire(BuildFixtures.PulseSkill);
            _h.Player.Stats.Add(StatIds.ActiveSkillCooldown, ModifierKind.Multiply, 0.5f, this);

            Assert.IsTrue(_build.Skills.TryUse(0));

            Assert.AreEqual(_build.Skills.Get(0).Def.Cooldown * 0.5f, _build.Skills.CooldownOf(0).Remaining, 1e-4f);
        }

        [Test]
        public void 范围效果请求_同一个单位只结算一次_不伤到发起者一方()
        {
            _h.Acquire(BuildFixtures.PulseSkill);
            List<AreaEffectRequest> requests = _h.Capture<AreaEffectRequest>();
            _build.Skills.TryUse(0);
            AreaEffectRequest request = requests[0];
            CombatUnit enemy = _h.Enemy();

            HitResult first = request.ApplyTo(enemy);
            Assert.AreEqual(HitOutcome.Damaged, first.Outcome);
            Assert.AreEqual(AttackKind.Skill, first.Hit.Kind);
            Assert.AreEqual(AttackAction.ActiveSkill, first.Hit.Action);
            Assert.IsNull(request.ApplyTo(enemy), "同一个单位只结算一次");

            HitResult self = request.ApplyTo(_h.Player);
            Assert.AreEqual(HitOutcome.IgnoredFriendly, self.Outcome);
            Assert.AreEqual(BuildHarness.PlayerHealth, _h.Player.Health, 1e-4f);
        }
    }
}
