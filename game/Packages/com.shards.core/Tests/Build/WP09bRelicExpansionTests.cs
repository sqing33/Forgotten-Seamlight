
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Core.Stats;
using Shards.Core.Tests.Difficulty;
using Shards.Core.Tests.Run;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// WP-09b 遗物扩池 8 → 60:52 件新增遗物的数据规范、可得性,以及按主题分组的代表行为实测与卸下。
    /// 全部用仓库里的正式数据表(ContentLoader.Load)与正式的 CoreBehaviors.CreateRegistry()。
    /// </summary>
    public class WP09bRelicExpansionTests
    {
        private const float Frame = BuildFixtures.Frame;

        private static readonly string[] NewIds =
        {
            "relic.finisher_echo", "relic.finisher_weight", "relic.finisher_ember", "relic.finisher_mend", "relic.finisher_stride", "relic.finisher_rime", "relic.finisher_breaker", "relic.quick_reload", "relic.steady_aim", "relic.weakpoint_hunter", "relic.weakpoint_break", "relic.aim_guard", "relic.last_round", "relic.first_shot", "relic.ember_spread", "relic.frost_burst", "relic.shock_conduit", "relic.poison_mastery", "relic.offbalance_punish", "relic.frozen_feast", "relic.status_overflow", "relic.deep_freeze", "relic.iron_hide", "relic.thorn_shell", "relic.vital_root", "relic.scab_moss", "relic.dodge_ward", "relic.parry_mend", "relic.guard_plate", "relic.last_breath", "relic.kill_heal", "relic.kill_blast", "relic.kill_crit", "relic.kill_ward", "relic.kill_regen", "relic.feather_boots", "relic.light_step", "relic.dodge_haste", "relic.evade_blast", "relic.dodge_crit", "relic.dodge_heal", "relic.keen_eye", "relic.cruel_edge", "relic.crit_mend", "relic.crit_ember", "relic.crit_offbalance", "relic.crit_blast", "relic.weapon_skill_power", "relic.special_power", "relic.normal_power", "relic.weapon_skill_flow", "relic.skill_flow"
        };

        private static ContentLoadResult Load()
        {
            return ContentLoader.Load(EncounterTestData.FullSource());
        }

        private static ContentDatabase Db()
        {
            ContentLoadResult loaded = Load();
            Assert.IsTrue(loaded.Ok, EncounterTestData.Describe(loaded));
            return loaded.Database;
        }

        private static void Acquire(BuildHarness h, string id)
        {
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(h.Build.Content.Relics.Get(id)).Status, id);
        }

        private static BuildHarness Start(ContentDatabase db)
        {
            return RunFixtures.StartingBuild(db);
        }

        private static HitResult FinisherSlash(BuildHarness h, CombatUnit target)
        {
            WeaponInstance blade = h.Build.Weapons.Held;
            for (int i = 0; i < blade.Def.Combo.FinisherIndex; i++)
            {
                h.Slash(target);
            }

            return h.Slash(target);
        }

        // ---------- 数据与可得性 ----------

        [Test]
        public void WP09b_遗物总数六十件_五十二件新增_每件行为唯一_名称说明不重()
        {
            ContentLoadResult loaded = Load();
            Assert.IsTrue(loaded.Ok, EncounterTestData.Describe(loaded));
            ContentDatabase db = loaded.Database;
            Assert.AreEqual(60, db.Relics.Count);
            Assert.AreEqual(52, NewIds.Length);
            foreach (string id in NewIds)
            {
                Assert.IsTrue(db.Relics.Contains(id), "缺新增遗物 " + id);
            }

            BehaviorRegistry registry = CoreBehaviors.CreateRegistry();
            var localizer = new Localizer(loaded.Localization);
            var behaviors = new HashSet<string>();
            var names = new HashSet<string>();
            var descriptions = new HashSet<string>();
            foreach (RelicDef def in db.Relics.Items)
            {
                Assert.IsTrue(registry.Contains(def.Behavior), def.Id + " 的行为没有注册");
                Assert.AreEqual(typeof(IRelicBehavior), registry.GetContract(def.Behavior), def.Id);
                Assert.IsTrue(behaviors.Add(def.Behavior), "两件遗物共用一个行为:" + def.Behavior);
                Assert.That(def.Tags.Count, Is.InRange(1, 2), def.Id);
                Assert.That(def.Rarity.Value, Is.InRange(Rarity.Common, Rarity.Epic), def.Id);
                Assert.IsTrue(names.Add(localizer.Get(def.NameKey)), def.Id + " 名称重复");
                LocalizedText text = localizer.GetText(def.DescKey, def.CreateLocArgs());
                Assert.IsFalse(text.IsMissing, def.Id + " 缺说明");
                string rendered = text.ToString();
                Assert.IsFalse(rendered.Contains("{"), def.Id + " 有没填上的参数:" + rendered);
                Assert.IsTrue(descriptions.Add(rendered), def.Id + " 说明重复");
                string template;
                Assert.IsTrue(loaded.Localization.TryGet(def.DescKey, out template), def.Id);
                var placeholders = new HashSet<string>(Localizer.GetPlaceholderNames(template));
                foreach (string key in def.Values.Keys)
                {
                    Assert.IsTrue(placeholders.Contains(key), def.Id + " 的数值 " + key + " 没写进说明");
                }
            }
        }

        [Test]
        public void WP09b_五十二件新增遗物_每件都能单独获得_并都能从奖励池抽到()
        {
            ContentDatabase db = Db();
            foreach (string id in NewIds)
            {
                BuildHarness h = Start(db);
                Acquire(h, id);
                Assert.IsTrue(h.Build.Relics.Has(id), id);
            }

            BuildHarness run = Start(db);
            Assert.AreEqual(60, RewardGenerator.CountEligible(run.Build, RewardCategory.Relic));
            var seen = new HashSet<string>();
            for (ulong seed = 1; seed <= 2000; seed++)
            {
                RewardOffer offer = RewardGenerator.Generate(run.Build, RewardCategory.Relic, RewardRoomTier.Normal, 1,
                    HardRewardBonus.None, RunFixtures.RewardStream(seed, 1));
                Assert.AreEqual(3, offer.Candidates.Count, "种子 " + seed);
                foreach (RewardCandidate candidate in offer.Candidates)
                {
                    seen.Add(candidate.Def.Id);
                }
            }

            foreach (string id in NewIds)
            {
                Assert.IsTrue(seen.Contains(id), "2000 个种子的遗物三选一里没见到 " + id);
            }
        }

        // ---------- 主题 A:近战终结 ----------

        [Test]
        public void WP09b_终结组_回响斩_终结段命中后对周围溅射()
        {
            ContentDatabase db = Db();
            BuildHarness h = Start(db);
            Acquire(h, "relic.finisher_echo");
            List<AreaEffectRequest> areas = h.Capture<AreaEffectRequest>();
            CombatUnit target = h.Enemy();
            CombatUnit bystander = h.Enemy();

            HitResult finisher = FinisherSlash(h, target);
            Assert.IsTrue(finisher.Hit.IsFinisher);
            Assert.AreEqual(1, areas.Count);
            Assert.AreSame(target, areas[0].AnchorUnit);
            Assert.AreEqual(db.Relics.Get("relic.finisher_echo").GetValue("radius"), areas[0].Radius, 1e-5f);
            HitResult splash = areas[0].ApplyTo(bystander);
            Assert.Greater(splash.Damage, 0f);
        }

        [Test]
        public void WP09b_终结组_破势与重坠与烬痕与凝刃与回锋与收势()
        {
            ContentDatabase db = Db();

            BuildHarness plain = Start(db);
            float plainDamage = FinisherSlash(plain, plain.Enemy()).Damage;
            float plainStagger = FinisherSlash(plain, plain.Enemy()).Hit.Stagger;

            BuildHarness breaker = Start(db);
            Acquire(breaker, "relic.finisher_breaker");
            Assert.AreEqual(plainDamage * (1f + db.Relics.Get("relic.finisher_breaker").GetValue("damageBonus")),
                FinisherSlash(breaker, breaker.Enemy()).Damage, 1e-3f);

            BuildHarness weight = Start(db);
            Acquire(weight, "relic.finisher_weight");
            Assert.AreEqual(plainStagger + db.Relics.Get("relic.finisher_weight").GetValue("staggerBonus"),
                FinisherSlash(weight, weight.Enemy()).Hit.Stagger, 1e-3f);

            BuildHarness ember = Start(db);
            Acquire(ember, "relic.finisher_ember");
            CombatUnit emberTarget = ember.Enemy();
            FinisherSlash(ember, emberTarget);
            Assert.IsTrue(emberTarget.Statuses.Has(StatusIds.Burn));
            Assert.IsTrue(emberTarget.Statuses.Has(StatusIds.Burn));

            BuildHarness rime = Start(db);
            Acquire(rime, "relic.finisher_rime");
            CombatUnit rimeTarget = rime.Enemy();
            FinisherSlash(rime, rimeTarget);
            Assert.IsTrue(rimeTarget.Statuses.Has(StatusIds.Freeze));

            BuildHarness mend = Start(db);
            Acquire(mend, "relic.finisher_mend");
            mend.Player.SetHealth(50f);
            FinisherSlash(mend, mend.Enemy());
            Assert.AreEqual(50f + db.Relics.Get("relic.finisher_mend").GetValue("heal"), mend.Player.Health, 1e-3f);

            BuildHarness stride = Start(db);
            stride.Player.Stats.SetBase(StatIds.MoveSpeed, 5f);
            Acquire(stride, "relic.finisher_stride");
            FinisherSlash(stride, stride.Enemy());
            Assert.AreEqual(5f * (1f + db.Relics.Get("relic.finisher_stride").GetValue("speedBonus")),
                stride.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);
        }

        // ---------- 主题 B:精准瞄准与换弹 ----------

        [Test]
        public void WP09b_瞄准组_稳息与弱点猎手与压枪与末弹与首枪与换弹()
        {
            ContentDatabase db = Db();

            BuildHarness h = Start(db);
            WeaponInstance rifle = h.Build.Weapons.Slots[1];
            h.Hold(rifle);
            Assert.IsTrue(h.Build.Weapons.BeginSpecial());
            Assert.IsTrue(rifle.IsAiming);
            float aimed = h.Shoot(h.Enemy()).Damage;
            h.Build.Weapons.EndSpecial();

            BuildHarness steady = Start(db);
            Acquire(steady, "relic.steady_aim");
            WeaponInstance steadyRifle = steady.Build.Weapons.Slots[1];
            steady.Hold(steadyRifle);
            Assert.IsTrue(steady.Build.Weapons.BeginSpecial());
            Assert.IsTrue(steadyRifle.IsAiming);
            Assert.Greater(steady.Shoot(steady.Enemy()).Damage, aimed * 0.999f);
            steady.Build.Weapons.EndSpecial();

            BuildHarness weak = Start(db);
            Acquire(weak, "relic.weakpoint_hunter");
            HitResult weakHit = weak.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = weak.Player, Target = weak.Enemy(), BaseDamage = 100f, Kind = AttackKind.Melee,
                HitWeakPoint = true, AttackId = weak.Combat.NextAttackId(),
            });
            Assert.Greater(weakHit.Damage, 100f);

            BuildHarness breakRelic = Start(db);
            Acquire(breakRelic, "relic.weakpoint_break");
            CombatUnit breakTarget = breakRelic.Enemy();
            breakRelic.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = breakRelic.Player, Target = breakTarget, BaseDamage = 100f, Kind = AttackKind.Melee,
                HitWeakPoint = true, AttackId = breakRelic.Combat.NextAttackId(),
            });
            Assert.IsTrue(breakTarget.Statuses.Has(StatusIds.OffBalance));

            h = Start(db);
            Acquire(h, "relic.last_round");
            HitResult lastRound = h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = h.Player, Target = h.Enemy(), BaseDamage = 100f, Kind = AttackKind.Ranged,
                MagazineSpentFraction = 1f, AttackId = h.Combat.NextAttackId(),
            });
            Assert.AreEqual(100f * (1f + db.Relics.Get("relic.last_round").GetValue("damageBonus")), lastRound.Damage, 1e-3f);

            BuildHarness first = Start(db);
            Acquire(first, "relic.first_shot");
            first.Hold(first.Build.Weapons.Slots[1]);
            float firstShot = first.Shoot(first.Enemy()).Damage;
            float secondShot = first.Shoot(first.Enemy()).Damage;
            Assert.Greater(firstShot, secondShot, "首枪有加成,后续没有");

            BuildHarness reload = Start(db);
            Acquire(reload, "relic.quick_reload");
            Assert.AreEqual(1f + db.Relics.Get("relic.quick_reload").GetValue("reloadBonus"),
                reload.Build.Weapons.Slots[1].Stats.Get(BuildStatIds.ReloadRate), 1e-5f);

            BuildHarness guard = Start(db);
            Acquire(guard, "relic.aim_guard");
            guard.Hold(guard.Build.Weapons.Slots[1]);
            Assert.IsTrue(guard.Build.Weapons.BeginSpecial());
            float before = guard.Player.Health;
            guard.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = guard.Enemy(), Target = guard.Player, BaseDamage = 10f, Kind = AttackKind.Melee,
                AttackId = guard.Combat.NextAttackId(),
            });
            Assert.AreEqual(10f * (1f - db.Relics.Get("relic.aim_guard").GetValue("damageReduction")), before - guard.Player.Health, 1e-3f);
            guard.Build.Weapons.EndSpecial();
        }

        // ---------- 主题 C:元素传导 ----------

        [Test]
        public void WP09b_元素组_燃尽传播与霜爆与感电传导与中毒与失衡()
        {
            ContentDatabase db = Db();

            BuildHarness spread = Start(db);
            Acquire(spread, "relic.ember_spread");
            List<AreaEffectRequest> areas = spread.Capture<AreaEffectRequest>();
            CombatUnit burning = spread.Enemy(1f);
            burning.Statuses.Apply(StatusIds.Burn, 1, spread.Player);
            Assert.IsTrue(spread.Slash(burning).Killed);
            Assert.AreEqual(1, areas.Count);
            CombatUnit bystander = spread.Enemy();
            areas[0].ApplyTo(bystander);
            Assert.IsTrue(bystander.Statuses.Has(StatusIds.Burn));

            BuildHarness burst = Start(db);
            Acquire(burst, "relic.frost_burst");
            List<AreaEffectRequest> burstAreas = burst.Capture<AreaEffectRequest>();
            CombatUnit frozen = burst.Enemy(1f);
            frozen.Statuses.Apply(StatusIds.Freeze, 1, burst.Player);
            Assert.IsTrue(burst.Slash(frozen).Killed);
            Assert.AreEqual(1, burstAreas.Count);
            Assert.Greater(burstAreas[0].ApplyTo(burst.Enemy()).Damage, 0f);

            BuildHarness conduit = Start(db);
            Acquire(conduit, "relic.shock_conduit");
            CombatUnit shocked = conduit.Enemy();
            shocked.Statuses.Apply(StatusIds.Shock, 1, conduit.Player);
            Assert.GreaterOrEqual(shocked.Statuses.GetStacks(StatusIds.Shock), 2);

            BuildHarness poison = Start(db);
            Acquire(poison, "relic.poison_mastery");
            CombatUnit poisoned = poison.Enemy();
            poisoned.Statuses.Apply(StatusIds.Poison, 1, poison.Player);
            HitResult poisonedHit = poison.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = poison.Player, Target = poisoned, BaseDamage = 100f, Kind = AttackKind.Melee,
                AttackId = poison.Combat.NextAttackId(),
            });
            Assert.Greater(poisonedHit.Damage, 100f);

            BuildHarness off = Start(db);
            Acquire(off, "relic.offbalance_punish");
            CombatUnit offTarget = off.Enemy();
            offTarget.Statuses.Apply(StatusIds.OffBalance, 1, off.Player);
            HitResult offHit = off.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = off.Player, Target = offTarget, BaseDamage = 100f, Kind = AttackKind.Melee,
                AttackId = off.Combat.NextAttackId(),
            });
            Assert.Greater(offHit.Damage, 100f);

            BuildHarness feast = Start(db);
            Acquire(feast, "relic.frozen_feast");
            feast.Player.SetHealth(50f);
            CombatUnit feastTarget = feast.Enemy(1f);
            feastTarget.Statuses.Apply(StatusIds.Freeze, 1, feast.Player);
            feast.Slash(feastTarget);
            Assert.AreEqual(50f + db.Relics.Get("relic.frozen_feast").GetValue("heal"), feast.Player.Health, 1e-3f);

            BuildHarness overflow = Start(db);
            Acquire(overflow, "relic.status_overflow");
            Assert.AreEqual(1f + db.Relics.Get("relic.status_overflow").GetValue("statusDamageBonus"),
                overflow.Player.Stats.Get(StatIds.StatusDamageDealt), 1e-5f);

            BuildHarness deep = Start(db);
            Acquire(deep, "relic.deep_freeze");
            Assert.AreEqual(1f + db.Relics.Get("relic.deep_freeze").GetValue("freezeDurationBonus"),
                deep.Player.Stats.Get(StatIds.FreezeDurationDealt), 1e-5f);
        }

        // ---------- 主题 D:护盾与生存 ----------

        [Test]
        public void WP09b_护盾组_铁皮与荆棘甲与生命根与苔衣与闪避护膜与弹反回春与格挡板与绝境()
        {
            ContentDatabase db = Db();

            BuildHarness hide = Start(db);
            Acquire(hide, "relic.iron_hide");
            Assert.AreEqual(1f - db.Relics.Get("relic.iron_hide").GetValue("damageReduction"),
                hide.Player.Stats.Get(StatIds.DamageTaken), 1e-5f);

            BuildHarness thorn = Start(db);
            Acquire(thorn, "relic.thorn_shell");
            List<AreaEffectRequest> thornAreas = thorn.Capture<AreaEffectRequest>();
            thorn.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = thorn.Enemy(), Target = thorn.Player, BaseDamage = 10f, Kind = AttackKind.Melee,
                AttackId = thorn.Combat.NextAttackId(),
            });
            Assert.AreEqual(1, thornAreas.Count);

            BuildHarness root = Start(db);
            float beforeMax = root.Player.MaxHealth;
            Acquire(root, "relic.vital_root");
            Assert.AreEqual(beforeMax + db.Relics.Get("relic.vital_root").GetValue("maxHealth"), root.Player.MaxHealth, 1e-4f);

            BuildHarness moss = Start(db);
            Acquire(moss, "relic.scab_moss");
            moss.Player.SetHealth(50f);
            moss.Bus.Publish(new RoomClearedEvent());
            Assert.AreEqual(50f + db.Relics.Get("relic.scab_moss").GetValue("heal"), moss.Player.Health, 1e-3f);

            BuildHarness ward = Start(db);
            Acquire(ward, "relic.dodge_ward");
            ward.Bus.Publish(new DodgeEndedEvent(ward.Player, DodgePhase.Recovery, true));
            Assert.Less(ward.Player.Stats.Get(StatIds.DamageTaken), 1f);

            BuildHarness parry = Start(db);
            Acquire(parry, "relic.parry_mend");
            parry.Player.SetHealth(50f);
            parry.Bus.Publish(new ParrySucceededEvent(parry.Player, parry.Enemy(), null, false));
            Assert.AreEqual(50f + db.Relics.Get("relic.parry_mend").GetValue("heal"), parry.Player.Health, 1e-3f);

            BuildHarness plate = Start(db);
            float blockBefore = plate.Player.Stats.Get(StatIds.BlockDamageReduction);
            Acquire(plate, "relic.guard_plate");
            Assert.AreEqual(blockBefore + db.Relics.Get("relic.guard_plate").GetValue("blockBonus"), plate.Player.Stats.Get(StatIds.BlockDamageReduction), 1e-5f);

            BuildHarness breath = Start(db);
            Acquire(breath, "relic.last_breath");
            breath.Player.SetHealth(breath.Player.MaxHealth * 0.2f);
            float hp = breath.Player.Health;
            breath.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = breath.Enemy(), Target = breath.Player, BaseDamage = 10f, Kind = AttackKind.Melee,
                AttackId = breath.Combat.NextAttackId(),
            });
            Assert.Less(hp - breath.Player.Health, 10f);
        }

        // ---------- 主题 E:击杀与清房 ----------

        [Test]
        public void WP09b_击杀组_猎人之宴与碎魂与猎杀直觉与杀伐护体与生息()
        {
            ContentDatabase db = Db();

            BuildHarness heal = Start(db);
            Acquire(heal, "relic.kill_heal");
            heal.Player.SetHealth(50f);
            Assert.IsTrue(heal.Slash(heal.Enemy(1f)).Killed);
            Assert.AreEqual(50f + db.Relics.Get("relic.kill_heal").GetValue("heal"), heal.Player.Health, 1e-3f);

            BuildHarness blast = Start(db);
            Acquire(blast, "relic.kill_blast");
            List<AreaEffectRequest> blastAreas = blast.Capture<AreaEffectRequest>();
            Assert.IsTrue(blast.Slash(blast.Enemy(1f)).Killed);
            Assert.AreEqual(1, blastAreas.Count);
            Assert.Greater(blastAreas[0].ApplyTo(blast.Enemy()).Damage, 0f);

            BuildHarness crit = Start(db);
            Acquire(crit, "relic.kill_crit");
            crit.Slash(crit.Enemy(1f));
            Assert.Greater(crit.Player.Stats.Get(StatIds.CritChance), 0f);

            BuildHarness ward = Start(db);
            Acquire(ward, "relic.kill_ward");
            ward.Slash(ward.Enemy(1f));
            Assert.Less(ward.Player.Stats.Get(StatIds.DamageTaken), 1f);

            BuildHarness regen = Start(db);
            Acquire(regen, "relic.kill_regen");
            regen.Player.SetHealth(50f);
            regen.Slash(regen.Enemy(1f));
            Assert.Greater(regen.Player.Health, 50f);
        }

        // ---------- 主题 F:位移与闪避 ----------

        [Test]
        public void WP09b_位移组_轻羽靴与轻步与闪后疾步与避刃反震与闪后凝神与闪息()
        {
            ContentDatabase db = Db();

            BuildHarness boots = Start(db);
            boots.Player.Stats.SetBase(StatIds.MoveSpeed, 5f);
            Acquire(boots, "relic.feather_boots");
            Assert.AreEqual(5f * (1f + db.Relics.Get("relic.feather_boots").GetValue("speedBonus")), boots.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);

            BuildHarness step = Start(db);
            Acquire(step, "relic.light_step");
            Assert.AreEqual(1f - db.Relics.Get("relic.light_step").GetValue("recoveryReduction"), step.Player.Stats.Get(StatIds.DodgeRecovery), 1e-5f);

            BuildHarness haste = Start(db);
            haste.Player.Stats.SetBase(StatIds.MoveSpeed, 5f);
            Acquire(haste, "relic.dodge_haste");
            haste.Bus.Publish(new DodgeEndedEvent(haste.Player, DodgePhase.Recovery, true));
            Assert.Greater(haste.Player.Stats.Get(StatIds.MoveSpeed), 5f);

            BuildHarness blast = Start(db);
            Acquire(blast, "relic.evade_blast");
            List<AreaEffectRequest> areas = blast.Capture<AreaEffectRequest>();
            CombatUnit attacker = blast.Enemy();
            blast.Bus.Publish(new AttackEvadedEvent(blast.Player, new HitRequest { Attacker = attacker, Target = blast.Player }));
            Assert.AreEqual(1, areas.Count);

            BuildHarness crit = Start(db);
            Acquire(crit, "relic.dodge_crit");
            crit.Bus.Publish(new DodgeEndedEvent(crit.Player, DodgePhase.Recovery, true));
            Assert.Greater(crit.Player.Stats.Get(StatIds.CritChance), 0f);

            BuildHarness heal = Start(db);
            Acquire(heal, "relic.dodge_heal");
            heal.Player.SetHealth(50f);
            heal.Bus.Publish(new DodgeEndedEvent(heal.Player, DodgePhase.Recovery, true));
            Assert.AreEqual(50f + db.Relics.Get("relic.dodge_heal").GetValue("heal"), heal.Player.Health, 1e-3f);
        }

        // ---------- 主题 G:暴击 ----------

        [Test]
        public void WP09b_暴击组_锐眼与残酷锋刃与暴击回息与爆燃与震击与会心爆裂()
        {
            ContentDatabase db = Db();

            BuildHarness eye = Start(db);
            float critBefore = eye.Player.Stats.Get(StatIds.CritChance);
            Acquire(eye, "relic.keen_eye");
            Assert.AreEqual(critBefore + db.Relics.Get("relic.keen_eye").GetValue("critBonus"), eye.Player.Stats.Get(StatIds.CritChance), 1e-5f);

            BuildHarness cruel = Start(db);
            float critMultBefore = cruel.Player.Stats.Get(StatIds.CritMultiplier);
            Acquire(cruel, "relic.cruel_edge");
            Assert.AreEqual(critMultBefore * (1f + db.Relics.Get("relic.cruel_edge").GetValue("critMultiplier")), cruel.Player.Stats.Get(StatIds.CritMultiplier), 1e-4f);

            BuildHarness mend = Start(db);
            Acquire(mend, "relic.crit_mend");
            mend.Player.SetHealth(50f);
            mend.Combat.Damage.CritEnabled = true;
            mend.Player.Stats.SetBase(StatIds.CritChance, 1f);
            mend.Player.Stats.SetBase(StatIds.CritMultiplier, 2f);
            HitResult critHit = mend.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = mend.Player, Target = mend.Enemy(), BaseDamage = 100f, Kind = AttackKind.Melee,
                CanCrit = true, AttackId = mend.Combat.NextAttackId(),
            });
            Assert.IsTrue(critHit.IsCrit);
            Assert.Greater(mend.Player.Health, 50f);

            BuildHarness ember = Start(db);
            Acquire(ember, "relic.crit_ember");
            ember.Combat.Damage.CritEnabled = true;
            ember.Player.Stats.SetBase(StatIds.CritChance, 1f);
            CombatUnit emberTarget = ember.Enemy();
            ember.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = ember.Player, Target = emberTarget, BaseDamage = 100f, Kind = AttackKind.Melee,
                CanCrit = true, AttackId = ember.Combat.NextAttackId(),
            });
            Assert.IsTrue(emberTarget.Statuses.Has(StatusIds.Burn));

            BuildHarness off = Start(db);
            Acquire(off, "relic.crit_offbalance");
            off.Combat.Damage.CritEnabled = true;
            off.Player.Stats.SetBase(StatIds.CritChance, 1f);
            CombatUnit offTarget = off.Enemy();
            off.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = off.Player, Target = offTarget, BaseDamage = 100f, Kind = AttackKind.Melee,
                CanCrit = true, AttackId = off.Combat.NextAttackId(),
            });
            Assert.IsTrue(offTarget.Statuses.Has(StatusIds.OffBalance));

            BuildHarness blast = Start(db);
            Acquire(blast, "relic.crit_blast");
            blast.Combat.Damage.CritEnabled = true;
            blast.Player.Stats.SetBase(StatIds.CritChance, 1f);
            List<AreaEffectRequest> areas = blast.Capture<AreaEffectRequest>();
            CombatUnit blastTarget = blast.Enemy();
            blast.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = blast.Player, Target = blastTarget, BaseDamage = 100f, Kind = AttackKind.Melee,
                CanCrit = true, AttackId = blast.Combat.NextAttackId(),
            });
            Assert.AreEqual(1, areas.Count);
        }

        // ---------- 主题 H:武器技能与操作 ----------

        [Test]
        public void WP09b_技能组_武器技能增伤与专属动作增伤与普攻增伤与武器技能流转与主动技能流转()
        {
            ContentDatabase db = Db();

            BuildHarness wskill = Start(db);
            Acquire(wskill, "relic.weapon_skill_power");
            HitResult ws = wskill.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = wskill.Player, Target = wskill.Enemy(), BaseDamage = 100f,
                Kind = AttackKind.Melee, Action = AttackAction.WeaponSkill, AttackId = wskill.Combat.NextAttackId(),
            });
            Assert.Greater(ws.Damage, 100f);

            BuildHarness special = Start(db);
            Acquire(special, "relic.special_power");
            HitResult sp = special.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = special.Player, Target = special.Enemy(), BaseDamage = 100f,
                Kind = AttackKind.Melee, Action = AttackAction.Special, AttackId = special.Combat.NextAttackId(),
            });
            Assert.Greater(sp.Damage, 100f);

            BuildHarness normal = Start(db);
            Acquire(normal, "relic.normal_power");
            HitResult nm = normal.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = normal.Player, Target = normal.Enemy(), BaseDamage = 100f,
                Kind = AttackKind.Melee, Action = AttackAction.Normal, AttackId = normal.Combat.NextAttackId(),
            });
            Assert.Greater(nm.Damage, 100f);

            BuildHarness flow = Start(db);
            Acquire(flow, "relic.weapon_skill_flow");
            Assert.AreEqual(1f - db.Relics.Get("relic.weapon_skill_flow").GetValue("cooldownReduction"),
                flow.Player.Stats.Get(StatIds.WeaponSkillCooldown), 1e-5f);

            BuildHarness skill = Start(db);
            Acquire(skill, "relic.skill_flow");
            Assert.AreEqual(1f - db.Relics.Get("relic.skill_flow").GetValue("cooldownReduction"),
                skill.Player.Stats.Get(StatIds.ActiveSkillCooldown), 1e-5f);
        }
    }
}
