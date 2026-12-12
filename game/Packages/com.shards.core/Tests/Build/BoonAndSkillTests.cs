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
    /// 任务 3.7(数据部分):9 个加成与 2 个主动技能的数据与说明,以及四类物品的总量。
    /// 对应 build-system 规格的"物品总量""加成可以升级""近战加成的典型形态""四种构筑物品"。
    /// </summary>
    public class BoonAndSkillDataTests
    {
        private ContentDatabase _content;

        [SetUp]
        public void SetUp()
        {
            _content = TestData.RealContent().Database;
        }

        [Test]
        public void 场景_第一阶段的物品量_至少6个模组6件遗物9个加成和2个主动技能()
        {
            Assert.GreaterOrEqual(_content.Mods.Count, 6);
            Assert.GreaterOrEqual(_content.Relics.Count, 6);
            Assert.GreaterOrEqual(_content.Boons.Count, 9);
            Assert.GreaterOrEqual(_content.Skills.Count, 2);
        }

        [Test]
        public void 加成池包含剑气_火焰附魔和冰霜附魔()
        {
            Assert.AreEqual(SwordWaveBoonBehavior.BehaviorId, _content.Boons.Get("boon.sword_wave").Behavior);
            Assert.AreEqual(EnchantBoonBehavior.FireBehaviorId, _content.Boons.Get("boon.fire_enchant").Behavior);
            Assert.AreEqual(EnchantBoonBehavior.FrostBehaviorId, _content.Boons.Get("boon.frost_enchant").Behavior);
        }

        [Test]
        public void 加成覆盖普攻_专属动作_武器技能_闪避_主动技能和通用属性()
        {
            var targets = new HashSet<BoonTarget>();
            foreach (BoonDef boon in _content.Boons.Items)
            {
                targets.Add(boon.Target);
            }

            foreach (BoonTarget target in BoonTargets.All)
            {
                Assert.IsTrue(targets.Contains(target), "没有强化 " + target + " 的加成");
            }
        }

        [Test]
        public void 每个加成有3级_每升一级各项数值都增强()
        {
            foreach (BoonDef boon in _content.Boons.Items)
            {
                Assert.AreEqual(3, boon.MaxLevel, boon.Id);
                Assert.Greater(boon.Levels[0].Count, 0, boon.Id + " 没有随等级变化的数值");
                foreach (string key in boon.Levels[0].Keys)
                {
                    for (int level = 2; level <= boon.MaxLevel; level++)
                    {
                        Assert.Greater(boon.GetLevelValue(level, key), boon.GetLevelValue(level - 1, key), boon.Id + " 的 " + key + " 在 " + level + " 级没有增强");
                    }
                }
            }
        }

        [Test]
        public void 加成和主动技能的稀有度在第一阶段的三档之内()
        {
            var items = new List<ContentDef>();
            items.AddRange(_content.Boons.Items);
            items.AddRange(_content.Skills.Items);
            foreach (ContentDef item in items)
            {
                Assert.IsTrue(item.Rarity.HasValue, item.Id);
                Assert.AreNotEqual(Rarity.Legendary, item.Rarity.Value, item.Id);
            }
        }

        [Test]
        public void 场景_物品说明完整_加成和主动技能的说明列出全部效果和具体数值()
        {
            foreach (BoonDef boon in _content.Boons.Items)
            {
                var keys = new List<string>(boon.Values.Keys);
                keys.AddRange(boon.Levels[0].Keys);
                RealContent.AssertDescriptionComplete(boon, keys);
            }

            foreach (SkillDef skill in _content.Skills.Items)
            {
                var keys = new List<string>(skill.Values.Keys);
                keys.Add("cooldown");
                RealContent.AssertDescriptionComplete(skill, keys);
            }
        }

        [Test]
        public void 闪避后摇叠满所有缩短效果之后仍然留有后摇()
        {
            DodgeConfig dodge = _content.Combat.Dodge;
            BoonDef boon = _content.Boons.Get("boon.dodge_recovery");
            float recovery = dodge.Recovery * (1f - boon.GetLevelValue(boon.MaxLevel, "recoveryReduction"));
            recovery *= 1f - _content.Tags.Get("tag.wind").Resonances[0].GetValue("dodgeRecoveryReduction");

            Assert.Greater(recovery, 0f, "后摇不会被缩没:闪避始终是带后摇的完整动作");
            Assert.Less(recovery, dodge.Recovery);
        }

        [Test]
        public void 格挡减伤叠满加成之后不超过百分之百()
        {
            BoonDef boon = _content.Boons.Get("boon.special_mastery");
            float reduction = _content.Combat.Guard.BlockDamageReduction + boon.GetLevelValue(boon.MaxLevel, "blockBonus");
            Assert.Less(reduction, 1f);
        }
    }

    /// <summary>
    /// 任务 3.7(行为部分):9 个加成与 2 个主动技能的行为类。
    /// 对应 build-system 规格的"三选一加成""近战加成的典型形态""角色主动技能""主动技能与武器无关",
    /// 以及 combat-core 规格"附魔"里由加成获得附魔的部分。
    /// </summary>
    public class BoonAndSkillBehaviorTests
    {
        private const float Frame = BuildFixtures.Frame;

        private BuildHarness _h;
        private WeaponInstance _blade;
        private WeaponInstance _rifle;
        private List<SpawnProjectileRequest> _projectiles;
        private List<AreaEffectRequest> _areas;

        [SetUp]
        public void SetUp()
        {
            _h = RealContent.NewHarness(38UL);
            _blade = _h.Give(RealContent.IronBlade, Rarity.Common);
            _rifle = _h.Give(RealContent.Rifle, Rarity.Common);
            _projectiles = _h.Capture<SpawnProjectileRequest>();
            _areas = _h.Capture<AreaEffectRequest>();
        }

        private BoonDef Boon(string id)
        {
            return _h.Build.Content.Boons.Get(id);
        }

        /// <summary>把一个加成升到指定等级。</summary>
        private BoonDef AcquireBoon(string id, int level)
        {
            BoonDef def = Boon(id);
            while (_h.Build.Boons.LevelOf(id) < level)
            {
                Assert.IsTrue(_h.Build.Acquire(def).Succeeded);
            }

            return def;
        }

        private List<SpawnProjectileRequest> Waves()
        {
            var waves = new List<SpawnProjectileRequest>();
            foreach (SpawnProjectileRequest request in _projectiles)
            {
                if (request.Spec.Visual == EffectVisuals.SwordWave)
                {
                    waves.Add(request);
                }
            }

            return waves;
        }

        /// <summary>用手持的剑打完一整套连击(最后一下是终结段)。</summary>
        private void FullCombo(WeaponInstance sword, CombatUnit target)
        {
            sword.Combo.Reset();
            for (int stage = 0; stage < sword.Def.Combo.Stages.Count; stage++)
            {
                _h.Slash(target);
            }
        }

        /// <summary>用手持的剑释放武器技能并命中一个目标。</summary>
        private HitResult DashHit(WeaponInstance sword, CombatUnit target)
        {
            Assert.IsTrue(_h.Build.Weapons.TryUseSkill());
            int guard = 0;
            while (!sword.SkillRunner.IsActiveWindow && guard++ < 600)
            {
                _h.Advance(Frame);
            }

            HitResult result = _h.Combat.Hits.Resolve(sword.CreateHit(target));
            guard = 0;
            while (sword.SkillRunner.IsRunning && guard++ < 600)
            {
                _h.Advance(Frame);
            }

            return result;
        }

        /// <summary>连续结算很多次武器命中,统计附带施加了某个状态的比例。</summary>
        private float StatusRate(WeaponInstance weapon, AttackKind kind, string statusId, int samples)
        {
            int applied = 0;
            for (int i = 0; i < samples; i++)
            {
                HitResult hit = _h.Combat.Hits.Resolve(new HitRequest
                {
                    Attacker = _h.Player,
                    Target = _h.Enemy(),
                    BaseDamage = 1f,
                    Kind = kind,
                    Action = AttackAction.Normal,
                    AttackerStats = weapon.Stats,
                    Weapon = weapon,
                });
                foreach (string status in hit.AppliedStatuses)
                {
                    applied += status == statusId ? 1 : 0;
                }
            }

            return applied / (float)samples;
        }

        // ---------- 剑气 ----------

        [Test]
        public void 场景_剑气_打出剑的终结段时一道斩击沿瞄准方向飞出并伤害路径上的敌人()
        {
            BoonDef def = AcquireBoon("boon.sword_wave", 1);
            CombatUnit enemy = _h.Enemy();

            // 前几段不发剑气。
            for (int stage = 0; stage < _blade.Def.Combo.FinisherIndex; stage++)
            {
                _h.Slash(enemy);
                Assert.AreEqual(0, Waves().Count, "第 " + (stage + 1) + " 段不是终结段");
            }

            HitResult finisher = _h.Slash(enemy);
            Assert.IsTrue(finisher.Hit.IsFinisher);

            Assert.AreEqual(1, Waves().Count);
            SpawnProjectileRequest wave = Waves()[0];
            Assert.AreEqual(1, wave.Count, "一道斩击");
            Assert.AreEqual(EffectAnchor.Owner, wave.Anchor, "从角色出发,沿当前档位的瞄准方向");
            Assert.IsNull(wave.AlongProjectile);
            Assert.AreEqual(ProjectileMotion.Straight, wave.Spec.Motion);
            Assert.AreEqual(ProjectileSpec.PierceAll, wave.Spec.Pierce, "穿过路径上的敌人");
            Assert.AreEqual(def.GetValue("waveRange"), wave.Spec.Range, 1e-5f);
            Assert.AreEqual(def.GetValue("waveSpeed"), wave.Spec.Speed, 1e-5f);
            Assert.AreSame(_blade, wave.Weapon);

            // 路径上的每个敌人都受到伤害:武器基础伤害 × 这一级的系数。
            float expected = _blade.Damage * def.GetLevelValue(1, "waveDamageScale");
            for (int i = 0; i < 3; i++)
            {
                HitResult hit = _h.Combat.Hits.Resolve(wave.Projectiles[0].CreateHit(_h.Enemy()));
                Assert.AreEqual(expected, hit.Damage, 1e-3f);
                Assert.AreEqual(AttackKind.Melee, hit.Hit.Kind);
                Assert.AreEqual(AttackAction.Normal, hit.Hit.Action);
            }
        }

        [Test]
        public void 剑气的请求不含视角档位信息_在哪个档位下飞出由游戏层按瞄准方向和活动空间约束决定()
        {
            AcquireBoon("boon.sword_wave", 1);
            FullCombo(_blade, _h.Enemy());

            // 规则核心只说"从发起者出发、沿瞄准方向";2D 俯视下"在平面内飞出"由游戏层的瞄准解算和水平面约束保证。
            SpawnProjectileRequest wave = Waves()[0];
            Assert.AreEqual(EffectAnchor.Owner, wave.Anchor);
            Assert.IsNull(wave.AnchorUnit);
            Assert.AreEqual(0f, wave.FanAngle, 1e-6f);
            Assert.AreEqual(0f, wave.GetAngleOffset(0), 1e-6f);
        }

        [Test]
        public void 剑气对携带的每一把近战武器生效_升级后伤害更高_枪不会发出剑气()
        {
            AcquireBoon("boon.sword_wave", 2);
            BoonDef def = Boon("boon.sword_wave");

            // 枪的普攻不发剑气。
            _h.Hold(_rifle);
            _h.Shoot(_h.Enemy());
            Assert.AreEqual(0, Waves().Count);

            // 把枪换成细剑:获得加成之后才拿到的近战武器同样生效。
            WeaponInstance rapier = _h.Build.Weapons.Create(RealContent.Rapier, Rarity.Common);
            _h.Build.Weapons.PickUp(rapier).Pending.Replace(_rifle);
            _h.FinishSwap();
            Assert.AreSame(rapier, _h.Build.Weapons.Held);
            FullCombo(rapier, _h.Enemy());

            Assert.AreEqual(1, Waves().Count);
            Assert.AreSame(rapier, Waves()[0].Weapon);
            float damage = _h.Combat.Hits.Resolve(Waves()[0].Projectiles[0].CreateHit(_h.Enemy())).Damage;
            Assert.AreEqual(rapier.Damage * def.GetLevelValue(2, "waveDamageScale"), damage, 1e-3f);
            Assert.Greater(def.GetLevelValue(2, "waveDamageScale"), def.GetLevelValue(1, "waveDamageScale"));
        }

        // ---------- 附魔 ----------

        [Test]
        public void 火焰附魔_剑和枪命中时都有几率施加燃烧_几率随等级提高()
        {
            BoonDef def = AcquireBoon("boon.fire_enchant", 1);
            float chance = def.GetLevelValue(1, "chance");

            // 附魔加在角色身上,表现层据此更换攻击轨迹的外观。
            Assert.IsTrue(_h.Player.Enchants.HasElement(Elements.Fire));
            Assert.AreEqual(1, _h.Player.Enchants.Items.Count);
            Assert.AreEqual(StatusIds.Burn, _h.Player.Enchants.Items[0].StatusId);
            Assert.AreEqual(chance, _h.Player.Enchants.Items[0].Chance, 1e-6f);

            Assert.AreEqual(chance, StatusRate(_blade, AttackKind.Melee, StatusIds.Burn, 600), 0.07f, "剑");
            Assert.AreEqual(chance, StatusRate(_rifle, AttackKind.Ranged, StatusIds.Burn, 600), 0.07f, "枪");

            // 升到 3 级:旧等级的附魔被取代,而不是多出一条。
            AcquireBoon("boon.fire_enchant", 3);
            float top = def.GetLevelValue(3, "chance");
            Assert.AreEqual(1, _h.Player.Enchants.Items.Count);
            Assert.AreEqual(top, _h.Player.Enchants.Items[0].Chance, 1e-6f);
            Assert.AreEqual(top, StatusRate(_blade, AttackKind.Melee, StatusIds.Burn, 600), 0.07f);
        }

        [Test]
        public void 冰霜附魔_剑和枪命中时都有几率附加冰冻层()
        {
            BoonDef def = AcquireBoon("boon.frost_enchant", 2);
            float chance = def.GetLevelValue(2, "chance");

            Assert.IsTrue(_h.Player.Enchants.HasElement(Elements.Frost));
            Assert.AreEqual(StatusIds.Freeze, _h.Player.Enchants.Items[0].StatusId);
            Assert.AreEqual((int)def.GetValue("stacks"), _h.Player.Enchants.Items[0].Stacks);

            Assert.AreEqual(chance, StatusRate(_rifle, AttackKind.Ranged, StatusIds.Freeze, 600), 0.07f, "枪");
            Assert.AreEqual(chance, StatusRate(_blade, AttackKind.Melee, StatusIds.Freeze, 600), 0.07f, "剑");
        }

        [Test]
        public void 附魔只对武器攻击生效_主动技能不附带()
        {
            AcquireBoon("boon.fire_enchant", 3);
            _h.Acquire("skill.shockwave");
            int burned = 0;
            for (int i = 0; i < 40; i++)
            {
                _areas.Clear();
                Assert.IsTrue(_h.Build.Skills.TryUse(0));
                CombatUnit enemy = _h.Enemy();
                _areas[0].ApplyTo(enemy);
                burned += enemy.Statuses.Has(StatusIds.Burn) ? 1 : 0;
                _h.Build.Skills.CooldownOf(0).Reset();
            }

            Assert.AreEqual(0, burned);
        }

        // ---------- 普攻伤害 ----------

        [Test]
        public void 普攻伤害_剑和枪的普攻都提高_武器技能和主动技能不提高()
        {
            BoonDef def = AcquireBoon("boon.normal_damage", 1);
            float bonus = def.GetLevelValue(1, "damageBonus");

            _blade.Combo.Reset();
            Assert.AreEqual(_blade.Damage * _blade.Def.Combo.Stages[0].DamageScale * (1f + bonus), _h.Slash(_h.Enemy()).Damage, 1e-3f);

            HitResult dash = DashHit(_blade, _h.Enemy());
            Assert.AreEqual(AttackAction.WeaponSkill, dash.Hit.Action);
            Assert.AreEqual(_blade.Damage * _blade.Def.Skill.Timeline.DamageScale, dash.Damage, 1e-3f, "武器技能不是普攻");

            _h.Hold(_rifle);
            Assert.AreEqual(_rifle.Damage * _rifle.Def.Shot.DamageScale * (1f + bonus), _h.Shoot(_h.Enemy()).Damage, 1e-3f);

            SkillDef shockwave = _h.Build.Content.Skills.Get("skill.shockwave");
            _h.Build.Acquire(shockwave);
            Assert.IsTrue(_h.Build.Skills.TryUse(0));
            Assert.AreEqual(shockwave.GetValue("damage"), _areas[0].ApplyTo(_h.Enemy()).Damage, 1e-3f, "主动技能不是普攻");

            // 再升一级,幅度按新等级算。
            AcquireBoon("boon.normal_damage", 2);
            Assert.AreEqual(_rifle.Damage * _rifle.Def.Shot.DamageScale * (1f + def.GetLevelValue(2, "damageBonus")), _h.Shoot(_h.Enemy()).Damage, 1e-3f);
        }

        // ---------- 专属动作强化 ----------

        [Test]
        public void 专属动作强化_格挡时正面伤害的减免提高()
        {
            GuardConfig guard = _h.Combat.Config.Guard;
            BoonDef def = AcquireBoon("boon.special_mastery", 1);
            float reduction = guard.BlockDamageReduction + def.GetLevelValue(1, "blockBonus");
            Assert.AreEqual(reduction, _h.Player.Stats.Get(StatIds.BlockDamageReduction), 1e-6f);

            // 弹反窗口过后继续按住:普通格挡。
            Assert.IsTrue(_h.Build.Weapons.BeginSpecial());
            _h.Advance(guard.ParryWindow + 3f * Frame);
            HitResult hit = _h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = _h.Enemy(),
                Target = _h.Player,
                BaseDamage = 20f,
                Kind = AttackKind.Melee,
                FromFront = true,
            });

            Assert.IsTrue(hit.Blocked);
            Assert.AreEqual(20f * (1f - reduction), hit.Damage, 1e-3f);
        }

        [Test]
        public void 专属动作强化_瞄准状态下命中弱点的伤害再提高()
        {
            BoonDef def = AcquireBoon("boon.special_mastery", 2);
            float bonus = def.GetLevelValue(2, "aimWeakPointBonus");
            _h.Hold(_rifle);
            float shot = _rifle.Damage * _rifle.Def.Shot.DamageScale;
            float weakPoint = _h.Combat.Config.Damage.WeakPointMultiplier;

            // 不瞄准:只有敌人自己的弱点倍率。
            HitRequest plain = _h.FireOnce().Projectiles[0].CreateHit(_h.Enemy());
            plain.HitWeakPoint = true;
            Assert.AreEqual(shot * weakPoint, _h.Combat.Hits.Resolve(plain).Damage, 1e-3f);

            // 瞄准:武器自己的瞄准倍率之上,再乘加成的幅度。
            Assert.IsTrue(_h.Build.Weapons.BeginSpecial());
            HitRequest aimed = _h.FireOnce().Projectiles[0].CreateHit(_h.Enemy());
            aimed.HitWeakPoint = true;
            Assert.AreEqual(shot * weakPoint * _rifle.Def.Aim.WeakPointDamageMultiplier * (1f + bonus), _h.Combat.Hits.Resolve(aimed).Damage, 1e-2f);

            // 瞄准但没有打中弱点:不提高。
            HitRequest body = _h.FireOnce().Projectiles[0].CreateHit(_h.Enemy());
            Assert.AreEqual(shot, _h.Combat.Hits.Resolve(body).Damage, 1e-3f);
        }

        // ---------- 冷却类 ----------

        [Test]
        public void 武器技能冷却_对携带的所有武器生效()
        {
            BoonDef def = AcquireBoon("boon.skill_cooldown", 3);
            float scale = 1f - def.GetLevelValue(3, "cooldownReduction");

            Assert.IsTrue(_h.Build.Weapons.TryUseSkill());
            Assert.AreEqual(_blade.Def.Skill.Cooldown * scale, _blade.SkillCooldown.CurrentDuration, 1e-4f);
            _h.Advance(_blade.Def.Skill.Timeline.TotalDuration + 2f * Frame);

            _h.Hold(_rifle);
            Assert.IsTrue(_h.Build.Weapons.TryUseSkill());
            Assert.AreEqual(_rifle.Def.Skill.Cooldown * scale, _rifle.SkillCooldown.CurrentDuration, 1e-4f);
        }

        [Test]
        public void 闪避后摇缩短_缩短闪避的后摇_前摇与无敌位移不变()
        {
            BoonDef def = AcquireBoon("boon.dodge_recovery", 2);
            DodgeConfig dodge = _h.Combat.Config.Dodge;

            Assert.AreEqual(DodgeResult.Started, _h.Player.Dodge.TryStart());

            float expected = dodge.Recovery * (1f - def.GetLevelValue(2, "recoveryReduction"));
            Assert.AreEqual(expected, _h.Player.Dodge.RecoveryDuration, 1e-4f);
            Assert.AreEqual(dodge.Windup + dodge.Active + expected, _h.Player.Dodge.TotalDuration, 1e-4f);
        }

        [Test]
        public void 主动技能冷却_缩短主动技能的冷却_不影响武器技能()
        {
            BoonDef def = AcquireBoon("boon.active_cooldown", 1);
            SkillDef skill = _h.Build.Content.Skills.Get("skill.flying_blade");
            _h.Build.Acquire(skill);

            Assert.IsTrue(_h.Build.Skills.TryUse(0));
            Assert.AreEqual(skill.Cooldown * (1f - def.GetLevelValue(1, "cooldownReduction")), _h.Build.Skills.CooldownOf(0).CurrentDuration, 1e-4f);

            Assert.IsTrue(_h.Build.Weapons.TryUseSkill());
            Assert.AreEqual(_blade.Def.Skill.Cooldown, _blade.SkillCooldown.CurrentDuration, 1e-4f);
        }

        // ---------- 生命上限 ----------

        [Test]
        public void 生命上限_提高上限并立即恢复这次新增的生命()
        {
            BoonDef def = Boon("boon.max_health");
            float baseMax = _h.Player.MaxHealth;
            _h.Player.SetHealth(50f);
            List<UnitHealedEvent> healed = _h.Capture<UnitHealedEvent>();

            _h.Build.Acquire(def);
            float level1 = def.GetLevelValue(1, "maxHealthBonus");
            Assert.AreEqual(baseMax + level1, _h.Player.MaxHealth, 1e-4f);
            Assert.AreEqual(50f + level1, _h.Player.Health, 1e-4f);

            _h.Build.Acquire(def);
            float level2 = def.GetLevelValue(2, "maxHealthBonus");
            Assert.AreEqual(baseMax + level2, _h.Player.MaxHealth, 1e-4f, "2 级取代 1 级,不是两级相加");
            Assert.AreEqual(50f + level2, _h.Player.Health, 1e-4f, "升级只恢复新增的那一部分");
            Assert.AreEqual(2, healed.Count);
            Assert.AreEqual(level2 - level1, healed[1].Amount, 1e-4f);
        }

        // ---------- 主动技能 ----------

        [Test]
        public void 震荡_以自身为中心造成伤害_硬直并击退()
        {
            SkillDef def = _h.Build.Content.Skills.Get("skill.shockwave");
            Assert.AreEqual(AcquireStatus.Acquired, _h.Build.Acquire(def).Status);

            Assert.IsTrue(_h.Build.Skills.TryUse(0));

            Assert.AreEqual(0, _projectiles.Count);
            Assert.AreEqual(1, _areas.Count);
            AreaEffectRequest wave = _areas[0];
            Assert.AreEqual(EffectAnchor.Owner, wave.Anchor, "以自身为中心");
            Assert.AreEqual(def.GetValue("radius"), wave.Radius, 1e-6f);
            Assert.AreEqual(EffectVisuals.Shockwave, wave.Visual);

            var poise = new PoiseDef { Toughness = def.GetValue("stagger") * 0.5f, StaggerDuration = 0.5f, StaggerImmunity = 0f, RecoveryDelay = 2f, RecoveryPerSecond = 10f };
            CombatUnit enemy = _h.Combat.CreateUnit("grunt", Faction.Enemy, 1000f, poise);
            HitResult hit = wave.ApplyTo(enemy);
            Assert.AreEqual(def.GetValue("damage"), hit.Damage, 1e-4f);
            Assert.IsTrue(hit.Staggered, "造成硬直");
            Assert.AreEqual(def.GetValue("knockback"), hit.Knockback, 1e-4f, "击退");
            Assert.AreEqual(AttackKind.Skill, hit.Hit.Kind);
            Assert.AreEqual(AttackAction.ActiveSkill, hit.Hit.Action);

            Assert.AreEqual(def.Cooldown, _h.Build.Skills.CooldownOf(0).Remaining, 1e-4f, "进入冷却");
            Assert.IsFalse(_h.Build.Skills.TryUse(0));
        }

        [Test]
        public void 飞刃_沿瞄准方向掷出会返回的刃_以请求事件的形式交给游戏层()
        {
            SkillDef def = _h.Build.Content.Skills.Get("skill.flying_blade");
            _h.Build.Acquire(def);

            Assert.IsTrue(_h.Build.Skills.TryUse(0));

            Assert.AreEqual(0, _areas.Count);
            Assert.AreEqual(1, _projectiles.Count);
            SpawnProjectileRequest blade = _projectiles[0];
            Assert.AreEqual(1, blade.Count);
            Assert.AreEqual(EffectAnchor.Owner, blade.Anchor, "沿当前档位的瞄准方向掷出");
            Assert.AreEqual(ProjectileMotion.Returning, blade.Spec.Motion, "会返回");
            Assert.AreEqual(ProjectileSpec.PierceAll, blade.Spec.Pierce);
            Assert.AreEqual(def.GetValue("range"), blade.Spec.Range, 1e-6f);
            Assert.AreEqual(def.GetValue("bladeSpeed"), blade.Spec.Speed, 1e-6f);
            Assert.AreEqual(EffectVisuals.FlyingBlade, blade.Spec.Visual);
            Assert.IsNull(blade.Weapon, "不属于任何武器");

            // 去程和回程各命中同一个敌人一次。
            CombatUnit enemy = _h.Enemy();
            HitResult outbound = _h.Combat.Hits.Resolve(blade.Projectiles[0].CreateHit(enemy));
            HitResult inbound = _h.Combat.Hits.Resolve(blade.Projectiles[0].CreateHit(enemy));
            Assert.AreEqual(def.GetValue("damage"), outbound.Damage, 1e-4f);
            Assert.AreEqual(def.GetValue("damage"), inbound.Damage, 1e-4f);
            Assert.AreEqual(AttackKind.Skill, outbound.Hit.Kind);
            Assert.AreEqual(AttackAction.ActiveSkill, outbound.Hit.Action);
        }

        [Test]
        public void 主动技能的伤害与手持哪把武器无关_也不受模组和普攻加成影响()
        {
            SkillDef def = _h.Build.Content.Skills.Get("skill.flying_blade");
            _h.Build.Acquire(def);
            _h.GiveModOn("mod.overload", _blade);
            AcquireBoon("boon.normal_damage", 3);

            Assert.IsTrue(_h.Build.Skills.TryUse(0));
            float withBlade = _h.Combat.Hits.Resolve(_projectiles[0].Projectiles[0].CreateHit(_h.Enemy())).Damage;

            _h.Build.Skills.CooldownOf(0).Reset();
            _h.Hold(_rifle);
            _projectiles.Clear();
            Assert.IsTrue(_h.Build.Skills.TryUse(0));
            float withRifle = _h.Combat.Hits.Resolve(_projectiles[0].Projectiles[0].CreateHit(_h.Enemy())).Damage;

            Assert.AreEqual(def.GetValue("damage"), withBlade, 1e-4f);
            Assert.AreEqual(withBlade, withRifle, 1e-4f);
        }
    }
}
