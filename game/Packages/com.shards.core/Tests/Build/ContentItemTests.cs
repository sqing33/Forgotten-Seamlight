using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>正式内容(仓库里的数据表)的测试环境与公用检查。</summary>
    internal static class RealContent
    {
        public const string IronBlade = "weapon.iron_blade";
        public const string Rapier = "weapon.rapier";
        public const string Rifle = "weapon.rifle";
        public const string HandCannon = "weapon.hand_cannon";

        /// <summary>
        /// 只影响表现(飞行速度、判定粗细)的数值字段。它们不是玩家需要知道的"效果",可以不出现在说明里;
        /// 其余每一个数值字段都必须在说明里写出来。
        /// </summary>
        public static readonly string[] PresentationOnlyValues =
        {
            "slashSpeed", "slashRadius", "shardSpeed", "shardRadius", "waveSpeed", "waveRadius", "bladeSpeed", "bladeRadius",
        };

        /// <summary>用正式数据建一局。</summary>
        public static BuildHarness NewHarness(ulong seed)
        {
            return new BuildHarness(TestData.RealContent().Database, CoreBehaviors.CreateRegistry(), seed);
        }

        public static Localizer NewLocalizer()
        {
            return new Localizer(TestData.RealContent().Localization);
        }

        /// <summary>
        /// 一条定义的说明是否完整:每一段都能渲染出来(没有缺失的文本或参数),
        /// 并且每一个数值字段(只影响表现的除外)都在说明里出现。
        /// </summary>
        public static void AssertDescriptionComplete(ContentDef def, IEnumerable<string> valueKeys)
        {
            Localizer localizer = NewLocalizer();
            var descriptions = new DescriptionCollector();
            def.CollectDescriptions(descriptions);
            Assert.Greater(descriptions.Items.Count, 0, def.Id + " 没有说明");

            var used = new HashSet<string>();
            foreach (DescriptionEntry entry in descriptions.Items)
            {
                LocalizedText text = localizer.GetText(entry.Key, entry.Args);
                Assert.IsFalse(text.IsMissing, def.Id + " 的说明 " + entry.Key + " 没有文本");
                string rendered = text.ToString();
                Assert.IsFalse(rendered.Contains("{"), def.Id + " 的说明有没填上的参数:" + rendered);
                Assert.Greater(rendered.Length, 0);

                string template;
                Assert.IsTrue(TestData.RealContent().Localization.TryGet(entry.Key, out template));
                foreach (string name in Shards.Core.Localization.Localizer.GetPlaceholderNames(template))
                {
                    used.Add(name);
                }
            }

            foreach (string key in valueKeys)
            {
                if (System.Array.IndexOf(PresentationOnlyValues, key) >= 0)
                {
                    continue;
                }

                Assert.IsTrue(used.Contains(key), def.Id + " 的数值 " + key + " 没有写进说明(不能有隐藏效果)");
            }
        }
    }

    /// <summary>
    /// 任务 3.6(数据部分):4 把武器、6 个模组、遗物(扩充后 8 件)、3 个标签的数据与说明。
    /// 对应 build-system 规格的"物品总量""四种构筑物品""模组按武器类别生效"的说明要求,
    /// 以及 weapons 规格的"同类型的不同武器"。
    /// </summary>
    public class ContentDataTests
    {
        private ContentDatabase _content;

        [SetUp]
        public void SetUp()
        {
            _content = TestData.RealContent().Database;
        }

        [Test]
        public void 场景_第一阶段的物品量_至少6个模组和6件遗物()
        {
            Assert.GreaterOrEqual(_content.Mods.Count, 6);
            Assert.GreaterOrEqual(_content.Relics.Count, 6);
        }

        [Test]
        public void WP07_首发武器_剑枪棍棒法杖各两把_共八把()
        {
            var counts = new Dictionary<WeaponType, int>();
            foreach (WeaponDef weapon in _content.Weapons.Items)
            {
                counts.TryGetValue(weapon.Type, out int count);
                counts[weapon.Type] = count + 1;
            }

            foreach (WeaponType type in new[] { WeaponType.Sword, WeaponType.Gun, WeaponType.Club, WeaponType.Staff })
            {
                Assert.AreEqual(2, counts.TryGetValue(type, out int count) ? count : 0, type + " 应有两把");
            }

            Assert.AreEqual(8, _content.Weapons.Count, "首发共 8 把武器");
            foreach (string id in new[] { RealContent.IronBlade, RealContent.Rapier, RealContent.Rifle, RealContent.HandCannon,
                "weapon.oak_club", "weapon.iron_mace", "weapon.ember_staff", "weapon.frost_staff" })
            {
                Assert.IsTrue(_content.Weapons.Contains(id), id);
            }
        }

        [Test]
        public void 三个标签各有两档共鸣_2件与4件激活()
        {
            Assert.AreEqual(3, _content.Tags.Count);
            foreach (TagDef tag in _content.Tags.Items)
            {
                Assert.AreEqual(2, tag.Resonances.Count, tag.Id + " 有一级和二级两档共鸣");
                Assert.AreEqual(2, tag.Resonances[0].Count, tag.Id + " 的一级共鸣在 2 件时激活");
                Assert.AreEqual(4, tag.Resonances[1].Count, tag.Id + " 的二级共鸣在 4 件时激活");
            }
        }

        [Test]
        public void 每件模组和遗物带一到两个标签_稀有度在第一阶段的三档之内()
        {
            var items = new List<ContentDef>();
            items.AddRange(_content.Mods.Items);
            items.AddRange(_content.Relics.Items);
            foreach (ContentDef item in items)
            {
                Assert.That(item.Tags.Count, Is.InRange(1, 2), item.Id);
                Assert.IsTrue(item.Rarity.HasValue, item.Id);
                Assert.AreNotEqual(Rarity.Legendary, item.Rarity.Value, item.Id + " 第一阶段不出现传说稀有度");
            }
        }

        [Test]
        public void 每个标签都有物品可以凑成共鸣()
        {
            foreach (TagDef tag in _content.Tags.Items)
            {
                int count = 0;
                foreach (ModDef mod in _content.Mods.Items)
                {
                    count += mod.Tags.Contains(tag.Id) ? 1 : 0;
                }

                foreach (RelicDef relic in _content.Relics.Items)
                {
                    count += relic.Tags.Contains(tag.Id) ? 1 : 0;
                }

                Assert.GreaterOrEqual(count, tag.Resonances[tag.Resonances.Count - 1].Count, tag.Id);
            }
        }

        [Test]
        public void 场景_物品说明完整_模组和遗物的说明列出全部效果和具体数值()
        {
            foreach (ModDef mod in _content.Mods.Items)
            {
                RealContent.AssertDescriptionComplete(mod, mod.Values.Keys);
            }

            foreach (RelicDef relic in _content.Relics.Items)
            {
                RealContent.AssertDescriptionComplete(relic, relic.Values.Keys);
            }
        }

        [Test]
        public void 标签的共鸣说明写出这一档的件数和全部数值()
        {
            Localizer localizer = RealContent.NewLocalizer();
            foreach (TagDef tag in _content.Tags.Items)
            {
                Assert.IsTrue(localizer.HasKey(tag.NameKey));
                foreach (ResonanceTierDef tier in tag.Resonances)
                {
                    string template;
                    Assert.IsTrue(TestData.RealContent().Localization.TryGet(tier.DescKey, out template));
                    List<string> used = Localizer.GetPlaceholderNames(template);
                    CollectionAssert.Contains(used, "count");
                    foreach (string key in tier.Values.Keys)
                    {
                        CollectionAssert.Contains(used, key, tag.Id + " 的共鸣数值 " + key + " 没有写进说明");
                    }

                    Assert.IsFalse(localizer.Get(tier.DescKey, tier.CreateLocArgs()).Contains("{"));
                }
            }
        }

        [Test]
        public void 场景_说明写出各类效果_每个模组分别写明装在近战_远程和施法武器上的效果()
        {
            Localizer localizer = RealContent.NewLocalizer();
            foreach (ModDef mod in _content.Mods.Items)
            {
                Assert.IsFalse(string.IsNullOrEmpty(mod.MeleeDescKey), mod.Id);
                Assert.IsFalse(string.IsNullOrEmpty(mod.RangedDescKey), mod.Id);
                Assert.IsFalse(string.IsNullOrEmpty(mod.CastingDescKey), mod.Id);
                Assert.AreNotEqual(mod.MeleeDescKey, mod.RangedDescKey, mod.Id);
                Assert.AreNotEqual(mod.MeleeDescKey, mod.CastingDescKey, mod.Id);
                Assert.AreNotEqual(mod.RangedDescKey, mod.CastingDescKey, mod.Id);

                ItemCard card = ItemCards.ForOffer(mod, null);
                Assert.AreEqual(3, card.Texts.Count, mod.Id + " 写出近战、远程和施法三类");
                Assert.AreEqual("weapon.category.melee", card.Texts[0].LabelKey);
                Assert.AreEqual("weapon.category.ranged", card.Texts[1].LabelKey);
                Assert.AreEqual("weapon.category.casting", card.Texts[2].LabelKey);
                string melee = localizer.Get(card.Texts[0].TextKey, card.Texts[0].Args);
                string ranged = localizer.Get(card.Texts[1].TextKey, card.Texts[1].Args);
                string casting = localizer.Get(card.Texts[2].TextKey, card.Texts[2].Args);
                Assert.AreNotEqual(melee, ranged, mod.Id + " 在近战和远程武器上是不同形式的效果");
                Assert.AreNotEqual(melee, casting, mod.Id + " 在近战和施法武器上是不同形式的效果");
                Assert.AreNotEqual(ranged, casting, mod.Id + " 在远程和施法武器上是不同形式的效果");
            }
        }

        [Test]
        public void 四把武器的名称和三种操作的说明都能渲染出来()
        {
            Localizer localizer = RealContent.NewLocalizer();
            foreach (WeaponDef weapon in _content.Weapons.Items)
            {
                LocArgs args = weapon.CreateLocArgs();
                foreach (string key in new[] { weapon.NameKey, weapon.DescKey, weapon.NormalDescKey, weapon.SpecialDescKey, weapon.SkillDescKey })
                {
                    LocalizedText text = localizer.GetText(key, args);
                    Assert.IsFalse(text.IsMissing, weapon.Id + " / " + key);
                    Assert.IsFalse(text.ToString().Contains("{"), weapon.Id + " / " + key + ":" + text);
                }
            }
        }

        [Test]
        public void 细剑相对铁刃_连击多一段更快单段更低_突进更长冷却更短()
        {
            BuildHarness h = RealContent.NewHarness(361UL);
            WeaponInstance blade = h.Build.Weapons.Create(RealContent.IronBlade, Rarity.Common);
            WeaponInstance rapier = h.Build.Weapons.Create(RealContent.Rapier, Rarity.Common);

            Assert.AreEqual(3, blade.Def.Combo.Stages.Count);
            Assert.AreEqual(4, rapier.Def.Combo.Stages.Count);
            Assert.Less(rapier.Def.BaseDamage * rapier.Def.Combo.Stages[0].DamageScale, blade.Def.BaseDamage * blade.Def.Combo.Stages[0].DamageScale);
            Assert.Less(rapier.Def.Combo.Stages[0].TotalDuration, blade.Def.Combo.Stages[0].TotalDuration);
            Assert.Greater(rapier.Def.Skill.Timeline.Lunge, blade.Def.Skill.Timeline.Lunge);
            Assert.Less(rapier.Def.Skill.Cooldown, blade.Def.Skill.Cooldown);

            WeaponComparison comparison = WeaponComparer.Compare(rapier, blade);
            Assert.AreEqual(StatVerdict.Higher, comparison.GetRow(WeaponStatKeys.AttackRate).Verdict);
            Assert.AreEqual(StatVerdict.Higher, comparison.GetRow(WeaponStatKeys.ComboStages).Verdict);
            Assert.AreEqual(StatVerdict.Lower, comparison.GetRow(WeaponStatKeys.Damage).Verdict);
            Assert.AreEqual(true, comparison.GetRow(WeaponStatKeys.SkillCooldown).IsBetter);
        }

        [Test]
        public void 手炮相对步枪_射速低单发高弹匣小换弹慢_蓄能弹更粗()
        {
            BuildHarness h = RealContent.NewHarness(362UL);
            WeaponInstance rifle = h.Build.Weapons.Create(RealContent.Rifle, Rarity.Common);
            WeaponInstance cannon = h.Build.Weapons.Create(RealContent.HandCannon, Rarity.Common);

            Assert.Greater(cannon.Def.Shot.TotalDuration, rifle.Def.Shot.TotalDuration);
            Assert.Greater(cannon.Def.BaseDamage, rifle.Def.BaseDamage);
            Assert.AreEqual(17, rifle.Gun.Magazine.Remaining);
            Assert.AreEqual(2f, rifle.Def.Magazine.ReloadDuration);
            Assert.AreEqual(5, cannon.Gun.Magazine.Remaining);
            Assert.AreEqual(2.5f, cannon.Def.Magazine.ReloadDuration);
            Assert.Greater(cannon.Def.Skill.Projectile.Radius, rifle.Def.Skill.Projectile.Radius);

            WeaponComparison comparison = WeaponComparer.Compare(cannon, rifle);
            Assert.AreEqual(StatVerdict.Lower, comparison.GetRow(WeaponStatKeys.AttackRate).Verdict);
            Assert.AreEqual(StatVerdict.Higher, comparison.GetRow(WeaponStatKeys.Damage).Verdict);
            Assert.AreEqual(StatVerdict.Lower, comparison.GetRow(WeaponStatKeys.MagazineCapacity).Verdict);
        }

        [Test]
        public void 蓄能弹的请求带着穿透数_足以依次穿过排成一线的三个敌人()
        {
            BuildHarness h = RealContent.NewHarness(363UL);
            WeaponInstance rifle = h.Give(RealContent.Rifle, Rarity.Common);
            List<SpawnProjectileRequest> requests = h.Capture<SpawnProjectileRequest>();

            Assert.IsTrue(h.Build.Weapons.TryUseSkill());
            Assert.AreEqual(0, requests.Count, "蓄力(起手)结束后才射出");
            h.Advance(rifle.Def.Skill.Timeline.Windup + 2f * BuildFixtures.Frame);

            Assert.AreEqual(1, requests.Count);
            SpawnProjectileRequest request = requests[0];
            Assert.AreEqual(AttackAction.WeaponSkill, request.Action);
            Assert.AreSame(rifle, request.Weapon);
            Assert.AreEqual(rifle.Def.Skill.Projectile.Pierce, request.Spec.Pierce);
            Assert.GreaterOrEqual(request.Spec.Pierce, 2, "命中第一个之后至少还能穿过两个");
            Assert.AreEqual(rifle.Def.Skill.Projectile.Radius, request.Spec.Radius, 1e-6f);

            // 同一发蓄能弹依次命中三个敌人,每个都受到伤害。
            float expected = rifle.Damage * rifle.Def.Skill.Timeline.DamageScale;
            for (int i = 0; i < 3; i++)
            {
                HitResult hit = h.Combat.Hits.Resolve(request.Projectiles[0].CreateHit(h.Enemy()));
                Assert.AreEqual(expected, hit.Damage, 1e-3f);
            }

            Assert.IsFalse(rifle.SkillCooldown.IsReady, "技能进入冷却");
        }

        [Test]
        public void 持枪瞄准时命中弱点的伤害高于不瞄准()
        {
            BuildHarness h = RealContent.NewHarness(364UL);
            WeaponInstance rifle = h.Give(RealContent.Rifle, Rarity.Common);
            h.Player.Stats.SetBase(StatIds.MoveSpeed, 5f);

            HitRequest plain = h.FireOnce().Projectiles[0].CreateHit(h.Enemy());
            plain.HitWeakPoint = true;
            float notAimed = h.Combat.Hits.Resolve(plain).Damage;

            Assert.IsTrue(h.Build.Weapons.BeginSpecial());
            Assert.AreEqual(5f * rifle.Def.Aim.MoveSpeedScale, h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f, "瞄准时移动速度降低");
            SpawnProjectileRequest aimedShot = h.FireOnce();
            Assert.AreEqual(rifle.Def.Spread * rifle.Def.Aim.SpreadScale, aimedShot.Deviation, 1e-5f, "瞄准时精度提高");
            HitRequest aimed = aimedShot.Projectiles[0].CreateHit(h.Enemy());
            aimed.HitWeakPoint = true;
            float whileAiming = h.Combat.Hits.Resolve(aimed).Damage;

            Assert.AreEqual(notAimed * rifle.Def.Aim.WeakPointDamageMultiplier, whileAiming, 1e-3f);

            h.Build.Weapons.EndSpecial();
            Assert.AreEqual(5f, h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);
        }
    }

    /// <summary>
    /// 任务 3.6(行为部分):6 个模组的行为类,近战与远程两种实现各有测试。
    /// 对应 build-system 规格的"模组按武器类别生效"与"武器模组槽"。
    /// </summary>
    public class ModBehaviorTests
    {
        private const float Frame = BuildFixtures.Frame;

        private BuildHarness _h;
        private WeaponInstance _blade;
        private WeaponInstance _rifle;
        private List<SpawnProjectileRequest> _requests;

        [SetUp]
        public void SetUp()
        {
            _h = RealContent.NewHarness(36UL);
            _blade = _h.Give(RealContent.IronBlade, Rarity.Epic);
            _rifle = _h.Give(RealContent.Rifle, Rarity.Epic);
            _requests = _h.Capture<SpawnProjectileRequest>();
        }

        private ModDef Def(string id)
        {
            return _h.Build.Content.Mods.Get(id);
        }

        /// <summary>这把枪的普攻子弹的请求(不含分裂等派生出来的)。</summary>
        private List<SpawnProjectileRequest> Derived()
        {
            var list = new List<SpawnProjectileRequest>();
            foreach (SpawnProjectileRequest request in _requests)
            {
                if (request.IsDerived)
                {
                    list.Add(request);
                }
            }

            return list;
        }

        // ---------- 分裂 ----------

        [Test]
        public void 场景_分裂模组在枪和剑上不同_枪的子弹命中后分裂_剑的挥砍额外发出两道小斩击()
        {
            ModDef def = Def("mod.split");
            _h.GiveModOn("mod.split", _rifle);
            _h.GiveModOn("mod.split", _blade);

            // 剑:挥砍进入生效窗口时额外发出两道较小的斩击。
            _h.Hold(_blade);
            HitResult slash = _h.Slash(_h.Enemy());
            List<SpawnProjectileRequest> derived = Derived();
            Assert.AreEqual(1, derived.Count);
            SpawnProjectileRequest slashes = derived[0];
            Assert.AreEqual(2, slashes.Count);
            Assert.AreEqual((int)def.GetValue("slashCount"), slashes.Count);
            Assert.AreEqual(EffectAnchor.Owner, slashes.Anchor);
            Assert.AreEqual(def.GetValue("slashFanAngle"), slashes.FanAngle, 1e-5f);
            Assert.AreEqual(def.GetValue("slashRange"), slashes.Spec.Range, 1e-5f);
            Assert.AreEqual(-slashes.FanAngle * 0.5f, slashes.GetAngleOffset(0), 1e-4f);
            Assert.AreEqual(slashes.FanAngle * 0.5f, slashes.GetAngleOffset(1), 1e-4f);
            Assert.AreSame(_blade, slashes.Weapon);
            HitResult small = _h.Combat.Hits.Resolve(slashes.Projectiles[0].CreateHit(_h.Enemy()));
            Assert.AreEqual(slash.Damage * def.GetValue("slashDamageScale"), small.Damage, 1e-3f, "较小的斩击");
            Assert.AreEqual(AttackKind.Melee, small.Hit.Kind);
            Assert.AreNotEqual(slashes.Projectiles[0].AttackId, slashes.Projectiles[1].AttackId);

            // 枪:子弹命中后从命中处分裂出额外的子弹。
            _requests.Clear();
            _h.Hold(_rifle);
            CombatUnit target = _h.Enemy();
            SpawnProjectileRequest shot = _h.FireOnce();
            Assert.AreEqual(0, Derived().Count, "还没有命中,不分裂");
            HitResult bullet = _h.Combat.Hits.Resolve(shot.Projectiles[0].CreateHit(target));

            derived = Derived();
            Assert.AreEqual(1, derived.Count);
            SpawnProjectileRequest shards = derived[0];
            Assert.AreEqual((int)def.GetValue("shardCount"), shards.Count);
            Assert.AreEqual(EffectAnchor.Unit, shards.Anchor);
            Assert.AreSame(target, shards.AnchorUnit, "从命中处分裂");
            Assert.AreSame(target, shards.IgnoreUnit, "小弹不会立刻再打到刚被命中的敌人");
            Assert.AreSame(shot.Projectiles[0], shards.AlongProjectile);
            Assert.AreEqual(1f / _rifle.Def.Magazine.Capacity, shards.Projectiles[0].MagazineSpentFraction, 1e-6f);
            Assert.AreEqual(def.GetValue("shardFanAngle"), shards.FanAngle, 1e-5f);
            Assert.AreSame(_rifle, shards.Weapon);
            HitResult shard = _h.Combat.Hits.Resolve(shards.Projectiles[0].CreateHit(_h.Enemy()));
            Assert.AreEqual(bullet.Damage * def.GetValue("shardDamageScale"), shard.Damage, 1e-3f);

            // 小弹命中后不会再次分裂。
            Assert.AreEqual(1, Derived().Count);
        }

        [Test]
        public void 分裂只作用于所在武器_没装它的武器不会分裂()
        {
            _h.GiveModOn("mod.split", _rifle);

            _h.Hold(_blade);
            _h.Slash(_h.Enemy());
            Assert.AreEqual(0, Derived().Count, "剑没有装分裂");

            _h.Build.Mods.Uninstall(_rifle.GetMod(0));
            _h.Hold(_rifle);
            _h.Shoot(_h.Enemy());
            Assert.AreEqual(0, Derived().Count, "卸下之后枪也不再分裂");
        }

        // ---------- 穿透 ----------

        [Test]
        public void 场景_模组只影响所在武器_穿透装在枪上_切换到剑攻击不带该效果()
        {
            ModDef def = Def("mod.pierce");
            _h.GiveModOn("mod.pierce", _rifle);

            // 枪:子弹和蓄能弹都多穿透一个敌人。
            _h.Hold(_rifle);
            SpawnProjectileRequest shot = _h.FireOnce();
            Assert.AreEqual(_rifle.Def.Projectile.Pierce + (int)def.GetValue("pierceBonus"), shot.Spec.Pierce);
            _requests.Clear();
            Assert.IsTrue(_h.Build.Weapons.TryUseSkill());
            _h.Advance(_rifle.Def.Skill.Timeline.TotalDuration + 2f * Frame);
            Assert.AreEqual(_rifle.Def.Skill.Projectile.Pierce + (int)def.GetValue("pierceBonus"), _requests[0].Spec.Pierce);

            // 切换到剑:剑的攻击范围和伤害都和没有这个模组时一样。
            _h.Hold(_blade);
            AttackTimelineDef stage = _blade.Def.Combo.Stages[0];
            Assert.AreSame(stage.Shape, _blade.GetHitShape(stage));
            Assert.AreEqual(1f, _blade.Stats.Get(BuildStatIds.MeleeRange), 1e-6f);
            Assert.AreEqual(0f, _blade.Stats.Get(BuildStatIds.ProjectilePierce), 1e-6f);
            Assert.AreEqual(_blade.Damage * stage.DamageScale, _h.Slash(_h.Enemy()).Damage, 1e-3f);
        }

        [Test]
        public void 穿透装在剑上_近战判定范围增大()
        {
            ModDef def = Def("mod.pierce");
            AttackTimelineDef stage = _blade.Def.Combo.Stages[0];
            AttackTimelineDef dash = _blade.Def.Skill.Timeline;
            _h.GiveModOn("mod.pierce", _blade);
            float scale = 1f + def.GetValue("meleeRangeBonus");

            HitShapeDef shape = _blade.GetHitShape(stage);
            Assert.AreEqual(stage.Shape.Radius * scale, shape.Radius, 1e-4f);
            Assert.AreEqual(stage.Shape.Angle, shape.Angle, 1e-6f);
            Assert.Greater(shape.Coverage, stage.Shape.Coverage);

            HitShapeDef dashShape = _blade.GetHitShape(dash);
            Assert.AreEqual(dash.Shape.Length * scale, dashShape.Length, 1e-4f);
            Assert.AreEqual(dash.Shape.Width * scale, dashShape.Width, 1e-4f);

            // 枪没有装它:子弹不多穿透。
            _h.Hold(_rifle);
            Assert.AreEqual(_rifle.Def.Projectile.Pierce, _h.FireOnce().Spec.Pierce);
        }

        // ---------- 灼芯 ----------

        [Test]
        public void 灼芯装在剑上_只有终结段命中时施加燃烧()
        {
            _h.GiveModOn("mod.ember_core", _blade);
            CombatUnit enemy = _h.Enemy();

            for (int stage = 0; stage < _blade.Def.Combo.FinisherIndex; stage++)
            {
                HitResult hit = _h.Slash(enemy);
                Assert.IsFalse(hit.Hit.IsFinisher);
                Assert.IsFalse(enemy.Statuses.Has(StatusIds.Burn), "第 " + (stage + 1) + " 段不施加燃烧");
            }

            HitResult finisher = _h.Slash(enemy);
            Assert.IsTrue(finisher.Hit.IsFinisher);
            Assert.IsTrue(enemy.Statuses.Has(StatusIds.Burn));
            CollectionAssert.Contains(finisher.AppliedStatuses, StatusIds.Burn);
        }

        [Test]
        public void 灼芯装在枪上_每第N发普攻子弹施加燃烧()
        {
            int every = (int)Def("mod.ember_core").GetValue("everyNthShot");
            _h.GiveModOn("mod.ember_core", _rifle);
            _h.Hold(_rifle);

            for (int shot = 1; shot <= every * 2; shot++)
            {
                HitResult hit = _h.Shoot(_h.Enemy());
                bool burning = hit.Hit.Target.Statuses.Has(StatusIds.Burn);
                Assert.AreEqual(shot % every == 0, burning, "第 " + shot + " 发");
            }
        }

        [Test]
        public void 灼芯装在枪上_蓄能弹不计入发数也不施加燃烧()
        {
            _h.GiveModOn("mod.ember_core", _rifle);
            _h.Hold(_rifle);
            _requests.Clear();

            Assert.IsTrue(_h.Build.Weapons.TryUseSkill());
            _h.Advance(_rifle.Def.Skill.Timeline.TotalDuration + 2f * Frame);
            CombatUnit enemy = _h.Enemy();
            _h.Combat.Hits.Resolve(_requests[0].Projectiles[0].CreateHit(enemy));

            Assert.IsFalse(enemy.Statuses.Has(StatusIds.Burn));
        }

        // ---------- 霜纹 ----------

        private HitResult EnemyStrikes(CombatUnit enemy)
        {
            return _h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = enemy,
                Target = _h.Player,
                BaseDamage = 10f,
                Kind = AttackKind.Melee,
                AttackId = _h.Combat.NextAttackId(),
            });
        }

        [Test]
        public void 霜纹装在剑上_手持它弹反成功时给攻击者附加冰冻()
        {
            int stacks = (int)Def("mod.frost_pattern").GetValue("parryFreezeStacks");
            _h.GiveModOn("mod.frost_pattern", _blade);
            CombatUnit enemy = _h.Enemy();

            Assert.IsTrue(_h.Build.Weapons.BeginSpecial());
            HitResult result = EnemyStrikes(enemy);

            Assert.AreEqual(HitOutcome.Parried, result.Outcome);
            Assert.AreEqual(stacks, enemy.Statuses.GetStacks(StatusIds.Freeze));
        }

        [Test]
        public void 霜纹装在没有拿在手里的剑上_弹反不附加冰冻()
        {
            // 把枪换成细剑,模组装在细剑上,但用铁刃弹反。
            WeaponInstance rapier = _h.Build.Weapons.Create(RealContent.Rapier, Rarity.Common);
            _h.Build.Weapons.PickUp(rapier).Pending.Replace(_rifle);
            _h.GiveModOn("mod.frost_pattern", rapier);
            CombatUnit enemy = _h.Enemy();
            Assert.AreSame(_blade, _h.Build.Weapons.Held);

            Assert.IsTrue(_h.Build.Weapons.BeginSpecial());
            Assert.AreEqual(HitOutcome.Parried, EnemyStrikes(enemy).Outcome);

            Assert.AreEqual(0, enemy.Statuses.GetStacks(StatusIds.Freeze));
        }

        [Test]
        public void 霜纹装在枪上_瞄准状态下命中才附加冰冻()
        {
            int stacks = (int)Def("mod.frost_pattern").GetValue("aimFreezeStacks");
            _h.GiveModOn("mod.frost_pattern", _rifle);
            _h.Hold(_rifle);

            CombatUnit hipFired = _h.Enemy();
            _h.Shoot(hipFired);
            Assert.AreEqual(0, hipFired.Statuses.GetStacks(StatusIds.Freeze), "没有瞄准");

            Assert.IsTrue(_h.Build.Weapons.BeginSpecial());
            CombatUnit aimedAt = _h.Enemy();
            HitResult hit = _h.Shoot(aimedAt);
            Assert.IsTrue(hit.Hit.IsAimed);
            Assert.AreEqual(stacks, aimedAt.Statuses.GetStacks(StatusIds.Freeze));
        }

        // ---------- 过载 ----------

        [Test]
        public void 过载装在剑上_连击段越高伤害越高()
        {
            float perStage = Def("mod.overload").GetValue("damagePerStage");
            _h.GiveModOn("mod.overload", _blade);
            CombatUnit enemy = _h.Enemy();

            for (int stage = 0; stage < _blade.Def.Combo.Stages.Count; stage++)
            {
                HitResult hit = _h.Slash(enemy);
                Assert.AreEqual(stage, hit.Hit.ComboStage);
                float plain = _blade.Damage * _blade.Def.Combo.Stages[stage].DamageScale;
                Assert.AreEqual(plain * (1f + perStage * stage), hit.Damage, 1e-3f, "第 " + (stage + 1) + " 段");
            }
        }

        [Test]
        public void 过载装在枪上_按本匣含本发的消耗比例增伤_换弹后命中仍用开火时的比例()
        {
            float atEmpty = Def("mod.overload").GetValue("damageAtEmpty");
            _h.GiveModOn("mod.overload", _rifle);
            _h.Hold(_rifle);
            float plain = _rifle.Damage * _rifle.Def.Shot.DamageScale;
            MagazineState magazine = _rifle.Gun.Magazine;
            var bullets = new List<ProjectileState>();
            for (int i = 0; i < magazine.Capacity; i++)
            {
                bullets.Add(_h.FireOnce().Projectiles[0]);
            }

            _h.Advance(magazine.Def.ReloadDuration);
            Assert.AreEqual(magazine.Capacity, magazine.Remaining);
            for (int i = 0; i < bullets.Count; i++)
            {
                float spent = (i + 1f) / magazine.Capacity;
                Assert.AreEqual(spent, bullets[i].MagazineSpentFraction, 1e-6f);
                float damage = _h.Combat.Hits.Resolve(bullets[i].CreateHit(_h.Enemy())).Damage;
                Assert.AreEqual(plain * (1f + atEmpty * spent), damage, 1e-3f);
            }
        }

        // ---------- 轻量 ----------

        [Test]
        public void 轻量装在剑上_收招缩短()
        {
            float reduction = Def("mod.lightweight").GetValue("recoveryReduction");
            AttackTimelineDef stage = _blade.Def.Combo.Stages[0];
            _h.GiveModOn("mod.lightweight", _blade);

            Assert.IsTrue(_h.Build.Weapons.PressNormal());
            int guard = 0;
            while (_blade.Combo.Runner.Phase != AttackPhase.Recovery && guard++ < 600)
            {
                _h.Advance(Frame);
            }

            Assert.AreEqual(stage.Recovery * (1f - reduction), _blade.Combo.Runner.PhaseDuration, 1e-5f);

            // 武器技能的收招同样缩短;枪没有装它,不受影响。
            guard = 0;
            while (_blade.Combo.Runner.IsRunning && guard++ < 600)
            {
                _h.Advance(Frame);
            }

            Assert.IsTrue(_h.Build.Weapons.TryUseSkill());
            guard = 0;
            while (_blade.SkillRunner.Phase != AttackPhase.Recovery && guard++ < 600)
            {
                _h.Advance(Frame);
            }

            Assert.AreEqual(_blade.Def.Skill.Timeline.Recovery * (1f - reduction), _blade.SkillRunner.PhaseDuration, 1e-5f);
            Assert.AreEqual(1f, _rifle.Stats.Get(BuildStatIds.RecoveryTime), 1e-6f);
        }

        [Test]
        public void 轻量装在枪上_按倍率加快换弹()
        {
            float bonus = Def("mod.lightweight").GetValue("reloadRateBonus");
            _h.GiveModOn("mod.lightweight", _rifle);
            _h.Hold(_rifle);
            _h.FireOnce();
            Assert.IsTrue(_h.Build.Weapons.TryReload());
            MagazineState magazine = _rifle.Gun.Magazine;
            float duration = magazine.Def.ReloadDuration / (1f + bonus);
            Assert.AreEqual(1f + bonus, magazine.ReloadRateScale, 1e-6f);
            Assert.AreEqual(duration, magazine.ReloadRemaining, 1e-6f);
            _h.Advance(duration - Frame);
            Assert.IsTrue(magazine.IsReloading);
            _h.Advance(2f * Frame);
            Assert.AreEqual(magazine.Capacity, magazine.Remaining);
            Assert.AreEqual(1f, _blade.Stats.Get(BuildStatIds.ReloadRate), 1e-6f);
        }
    }
}
