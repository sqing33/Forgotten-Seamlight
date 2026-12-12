using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// 任务 3.5:标签与共鸣。对应 build-system 规格的"标签与共鸣",以及 hud-and-menus 规格
    /// 三选一界面"会激活共鸣"标示需要的数据。测试数据里火焰标签有 2 件和 4 件两档,用来验证"距下一档的差距"。
    /// </summary>
    public class ResonanceTests
    {
        private BuildHarness _h;
        private PlayerBuild _build;
        private ResonanceTracker _resonances;
        private WeaponInstance _sword;

        [SetUp]
        public void SetUp()
        {
            _h = new BuildHarness(35UL);
            _build = _h.Build;
            _resonances = _build.Resonances;
            _sword = _h.Give(BuildFixtures.Sword, Rarity.Epic);
            _h.Give(BuildFixtures.Gun, Rarity.Common);
        }

        private ResonanceStatus Fire
        {
            get { return _resonances.Get(BuildFixtures.FireTag); }
        }

        private float FireTierHealth(int tier)
        {
            return Fire.Tag.Resonances[tier - 1].GetValue("health");
        }

        [Test]
        public void 场景_凑齐两件激活共鸣_持有数从1件变为2件时效果立即生效并可在面板中显示()
        {
            List<ResonanceChangedEvent> changes = _h.Capture<ResonanceChangedEvent>();
            _h.GiveMod(BuildFixtures.PowerMod);
            Assert.AreEqual(1, Fire.Count);
            Assert.IsFalse(Fire.IsActive);
            Assert.AreEqual(0, changes.Count);
            float healthBefore = _h.Player.MaxHealth;

            // 第 2 件火焰物品(这次是一件遗物,它自己加 10 点生命上限)。
            _h.Acquire(BuildFixtures.PlainRelicPrefix + 1);

            Assert.AreEqual(2, Fire.Count);
            Assert.IsTrue(Fire.IsActive);
            Assert.AreEqual(1, Fire.Tier);
            Assert.AreEqual(healthBefore + 10f + FireTierHealth(1), _h.Player.MaxHealth, 1e-4f, "共鸣效果立即生效");

            // 构筑面板读到的数据:已激活的共鸣、它的说明和数值。
            CollectionAssert.AreEqual(new[] { Fire }, _resonances.GetActive());
            Assert.AreSame(Fire.Tag.Resonances[0], Fire.ActiveTier);
            Assert.IsFalse(string.IsNullOrEmpty(Fire.ActiveTier.DescKey));
            Assert.AreEqual(1, changes.Count);
            Assert.AreSame(Fire, changes[0].Status);
            Assert.AreEqual(0, changes[0].PreviousTier);
            Assert.IsTrue(changes[0].Activated);
        }

        [Test]
        public void 场景_失去物品共鸣失效_替换掉一件物品使持有数低于门槛时效果消失()
        {
            // 两件火焰遗物凑成共鸣,再用别的遗物把遗物栏装满。
            for (int i = 1; i <= _build.Relics.Limit; i++)
            {
                _h.Acquire(BuildFixtures.PlainRelicPrefix + i);
            }

            Assert.IsTrue(Fire.IsActive);
            float healthWithResonance = _h.Player.MaxHealth;
            List<ResonanceChangedEvent> changes = _h.Capture<ResonanceChangedEvent>();
            RelicInstance fireRelic = _build.Relics.Find(BuildFixtures.PlainRelicPrefix + 1);

            // 用一件不带火焰标签的遗物(同样加 10 点生命上限)替换掉其中一件火焰遗物。
            _h.Acquire(BuildFixtures.PlainRelicPrefix + 9).Pending.Replace(fireRelic);

            Assert.AreEqual(1, Fire.Count);
            Assert.IsFalse(Fire.IsActive);
            Assert.AreEqual(0, Fire.Tier);
            Assert.IsNull(Fire.ActiveTier);
            Assert.AreEqual(healthWithResonance - FireTierHealth(1), _h.Player.MaxHealth, 1e-4f, "共鸣效果随之失效");
            Assert.AreEqual(1, changes.Count);
            Assert.AreSame(Fire, changes[0].Status);
            Assert.AreEqual(1, changes[0].PreviousTier);
            Assert.IsFalse(changes[0].Activated);
        }

        [Test]
        public void 丢弃模组使持有数低于门槛时共鸣同样失效()
        {
            _h.GiveMod(BuildFixtures.PowerMod);
            ModInstance second = _h.GiveMod(BuildFixtures.PowerMod);
            _h.GiveMod(BuildFixtures.FrostMod);
            _h.GiveMod(BuildFixtures.FrostMod);
            Assert.IsTrue(Fire.IsActive);
            float health = _h.Player.MaxHealth;

            // 储备已满:获得一个疾风模组时丢弃一个火焰模组。
            _h.Build.EnemiesAlive = true;
            _h.Acquire(BuildFixtures.WindMod).Pending.Replace(second);

            Assert.AreEqual(1, Fire.Count);
            Assert.IsFalse(Fire.IsActive);
            Assert.AreEqual(health - FireTierHealth(1), _h.Player.MaxHealth, 1e-4f);
        }

        [Test]
        public void 距离下一档的差距随持有数变化()
        {
            Assert.AreEqual(0, Fire.Count);
            Assert.AreEqual(2, Fire.NextThreshold);
            Assert.AreEqual(2, Fire.MissingForNext);

            _h.GiveMod(BuildFixtures.PowerMod);
            Assert.AreEqual(1, Fire.MissingForNext);

            _h.GiveMod(BuildFixtures.PowerMod);
            Assert.AreEqual(1, Fire.Tier);
            Assert.AreEqual(4, Fire.NextThreshold, "一级已激活,下一档是 4 件");
            Assert.AreEqual(2, Fire.MissingForNext);

            _h.GiveMod(BuildFixtures.PowerMod);
            Assert.AreEqual(1, Fire.Tier);
            Assert.AreEqual(1, Fire.MissingForNext);
        }

        [Test]
        public void 升到更高一档时_高档的效果取代低档而不是叠加()
        {
            float before = _h.Player.MaxHealth;
            for (int i = 0; i < 4; i++)
            {
                _h.GiveMod(BuildFixtures.PowerMod);
            }

            Assert.AreEqual(2, Fire.Tier);
            Assert.AreEqual(before + FireTierHealth(2), _h.Player.MaxHealth, 1e-4f);
            Assert.IsNull(Fire.NextTier);
            Assert.IsNull(Fire.NextThreshold);
            Assert.IsNull(Fire.MissingForNext, "已经是最高一档");
        }

        [Test]
        public void 只有一档共鸣的标签_激活后没有下一档()
        {
            ResonanceStatus frost = _resonances.Get(BuildFixtures.FrostTag);
            Assert.AreEqual(2, frost.MissingForNext);

            _h.GiveMod(BuildFixtures.FrostMod);
            _h.GiveMod(BuildFixtures.FrostMod);

            Assert.IsTrue(frost.IsActive);
            Assert.IsNull(frost.MissingForNext);
        }

        [Test]
        public void 模组不论是否装在武器上都计入标签_拆装不改变共鸣()
        {
            ModInstance first = _h.GiveMod(BuildFixtures.PowerMod);
            ModInstance second = _h.GiveMod(BuildFixtures.DualMod);
            Assert.IsTrue(Fire.IsActive, "两个模组都在储备里也算持有");
            List<ResonanceChangedEvent> changes = _h.Capture<ResonanceChangedEvent>();

            Assert.AreEqual(ModChangeResult.Ok, _build.Mods.Install(first, _sword, 0));
            Assert.AreEqual(ModChangeResult.Ok, _build.Mods.Install(second, _sword, 1));
            Assert.AreEqual(ModChangeResult.Ok, _build.Mods.Uninstall(first));

            Assert.AreEqual(2, Fire.Count);
            Assert.IsTrue(Fire.IsActive);
            Assert.AreEqual(0, changes.Count);
        }

        [Test]
        public void 带两个标签的物品同时计入两个标签()
        {
            _h.GiveMod(BuildFixtures.DualMod);
            Assert.AreEqual(1, _resonances.CountOf(BuildFixtures.FireTag));
            Assert.AreEqual(1, _resonances.CountOf(BuildFixtures.WindTag));
            Assert.AreEqual(0, _resonances.CountOf(BuildFixtures.FrostTag));

            _h.GiveMod(BuildFixtures.WindMod);
            Assert.IsTrue(_resonances.IsActive(BuildFixtures.WindTag));
            Assert.IsFalse(_resonances.IsActive(BuildFixtures.FireTag));
        }

        [Test]
        public void 替换武器时模组回到储备_共鸣不受影响()
        {
            _h.GiveModOn(BuildFixtures.PowerMod, _sword);
            _h.GiveModOn(BuildFixtures.DualMod, _sword);
            Assert.IsTrue(Fire.IsActive);
            float health = _h.Player.MaxHealth;

            WeaponInstance rapier = _build.Weapons.Create(BuildFixtures.Rapier, Rarity.Common);
            _build.Weapons.PickUp(rapier).Pending.Replace(_sword);

            Assert.AreEqual(2, Fire.Count);
            Assert.IsTrue(Fire.IsActive);
            Assert.AreEqual(health, _h.Player.MaxHealth, 1e-4f);
        }

        [Test]
        public void 加成和主动技能不计入标签()
        {
            _h.Acquire(BuildFixtures.BurnBoon);
            _h.Acquire(BuildFixtures.DamageBoon);
            _h.Acquire(BuildFixtures.PulseSkill);

            foreach (ResonanceStatus status in _resonances.Statuses)
            {
                Assert.AreEqual(0, status.Count);
            }

            Assert.AreEqual(0, _resonances.Preview(_build.Content.Find(BuildFixtures.BurnBoon)).Count);
        }

        [Test]
        public void 候选物品会让持有数达到共鸣门槛时_卡片上有会激活共鸣的标示()
        {
            ContentDef fireMod = _build.Content.Find(BuildFixtures.PowerMod);
            ContentDef dualMod = _build.Content.Find(BuildFixtures.DualMod);
            ContentDef frostMod = _build.Content.Find(BuildFixtures.FrostMod);

            // 一件火焰物品都没有:再拿一件还不够。
            Assert.AreEqual(0, ItemCards.ForOffer(fireMod, _build).ActivatesResonances.Count);

            _h.GiveMod(BuildFixtures.PowerMod);

            // 已有 1 件:带火焰标签的候选会凑成一级共鸣。
            ItemCard card = ItemCards.ForOffer(fireMod, _build);
            Assert.AreEqual(1, card.ActivatesResonances.Count);
            Assert.AreEqual(BuildFixtures.FireTag, card.ActivatesResonances[0].Tag.Id);
            Assert.AreEqual(1, card.ActivatesResonances[0].Tier);
            Assert.AreSame(Fire.Tag.Resonances[0], card.ActivatesResonances[0].TierDef);

            // 双标签候选:只标出真正会激活的那个标签。
            ItemCard dual = ItemCards.ForOffer(dualMod, _build);
            Assert.AreEqual(1, dual.ActivatesResonances.Count);
            Assert.AreEqual(BuildFixtures.FireTag, dual.ActivatesResonances[0].Tag.Id);
            Assert.AreEqual(0, ItemCards.ForOffer(frostMod, _build).ActivatesResonances.Count);

            // 遗物同样会被标出。
            Assert.AreEqual(1, ItemCards.ForOffer(_build.Content.Find(BuildFixtures.PlainRelicPrefix + 1), _build).ActivatesResonances.Count);

            // 已经激活一级、离下一档还差 2 件:再拿一件不会有新的激活。
            _h.GiveMod(BuildFixtures.PowerMod);
            Assert.AreEqual(0, ItemCards.ForOffer(fireMod, _build).ActivatesResonances.Count);

            // 差 1 件到下一档:标出会激活第 2 档。
            _h.GiveMod(BuildFixtures.PowerMod);
            card = ItemCards.ForOffer(fireMod, _build);
            Assert.AreEqual(1, card.ActivatesResonances.Count);
            Assert.AreEqual(2, card.ActivatesResonances[0].Tier);
        }

        [Test]
        public void 标签定义的校验_各档件数必须递增且有共鸣的标签必须有行为类()
        {
            string tags = BuildFixtures.Source().ReadText("tags.json");

            string descending = BuildFixtures.Mutate(tags, root => BuildFixtures.Entry(root, BuildFixtures.FireTag)["resonances"][1]["count"] = 2);
            ContentLoadResult result = ContentLoader.Load(BuildFixtures.Source().Set("tags.json", descending), BuildFixtures.Registry());
            Assert.IsTrue(HasIssue(result, ContentIssueCode.InvalidValue, "resonances[1].count"));

            string single = BuildFixtures.Mutate(tags, root => BuildFixtures.Entry(root, BuildFixtures.FrostTag)["resonances"][0]["count"] = 1);
            result = ContentLoader.Load(BuildFixtures.Source().Set("tags.json", single), BuildFixtures.Registry());
            Assert.IsTrue(HasIssue(result, ContentIssueCode.InvalidValue, "resonances[0].count"), "共鸣至少要 2 件");

            string withoutBehavior = BuildFixtures.Mutate(tags, root => BuildFixtures.Entry(root, BuildFixtures.WindTag).Remove("behavior"));
            result = ContentLoader.Load(BuildFixtures.Source().Set("tags.json", withoutBehavior), BuildFixtures.Registry());
            Assert.IsTrue(HasIssue(result, ContentIssueCode.UnknownBehavior, "behavior"));

            string missingValue = BuildFixtures.Mutate(tags, root => ((Newtonsoft.Json.Linq.JObject)BuildFixtures.Entry(root, BuildFixtures.WindTag)["resonances"][0]["values"]).Remove("health"));
            result = ContentLoader.Load(BuildFixtures.Source().Set("tags.json", missingValue), BuildFixtures.Registry());
            Assert.IsTrue(HasIssue(result, ContentIssueCode.InvalidValue, "resonances[0].descKey"), "说明里的数字必须来自这一档的数值");
        }

        private static bool HasIssue(ContentLoadResult result, ContentIssueCode code, string field)
        {
            foreach (ContentIssue issue in result.Issues)
            {
                if (issue.Code == code && issue.Field == field)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
