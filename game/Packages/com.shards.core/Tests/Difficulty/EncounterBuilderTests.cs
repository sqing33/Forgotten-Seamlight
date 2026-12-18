using System;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Enemies;
using Shards.Core.Randomness;

namespace Shards.Core.Tests.Difficulty
{
    /// <summary>
    /// 任务 4.3(编组部分):D14 的预算式编组器。
    /// 对应 dynamic-difficulty 规格的"四种调节手段""数值调节的上限""Boss 的难度调节",
    /// 以及"高难门"里"至少含一个带词缀的精英"。不变量用多个种子做性质检查。
    /// </summary>
    public class EncounterBuilderTests
    {
        private const int SeedCount = 150;
        private const string Scarecrow = "enemy.boss.scarecrow";

        private static readonly RoomFunction[] CombatFunctions = { RoomFunction.Combat, RoomFunction.Elite, RoomFunction.Hard };

        private static ContentDatabase Db()
        {
            return TestData.RealContent().Database;
        }

        private static DifficultyConfig Config()
        {
            return Db().Difficulty;
        }

        private static int RoomCount()
        {
            return Config().FindLayer(1).Rooms.Count;
        }

        private static float ExpectedPower(int room)
        {
            return Config().FindLayer(1).Rooms[room - 1].ExpectedPower;
        }

        /// <summary>这个房间的敌人编组子流:和局编排器的用法一样,按种子、用途和房间位置派生。</summary>
        private static Rng Stream(ulong seed, int room)
        {
            return new RunRandom(seed).CreateStream(SeedPurposes.Enemies, room);
        }

        /// <summary>田园世界的房间:战力是预期战力的 powerRatio 倍。</summary>
        private static EncounterPlan Plan(RoomFunction function, int room, float powerRatio, ulong seed, ViewMode mode)
        {
            var request = new EncounterRequest
            {
                PlayerPower = ExpectedPower(room) * powerRatio,
                Position = RoomPosition.Combat(1, room),
                Function = function,
                WorldId = EncounterTestData.Pastoral,
                ViewMode = mode,
            };
            return EncounterPlanner.Plan(Db(), request, Stream(seed, room));
        }

        private static EncounterPlan Plan(RoomFunction function, int room, float powerRatio, ulong seed)
        {
            return Plan(function, room, powerRatio, seed, ViewMode.OverShoulder);
        }

        private static EncounterPlan BossPlan(float powerRatio)
        {
            var request = new EncounterRequest
            {
                PlayerPower = Config().FindLayer(1).Boss.ExpectedPower * powerRatio,
                Position = RoomPosition.Boss(1),
                Function = RoomFunction.Boss,
                WorldId = EncounterTestData.Pastoral,
                ViewMode = ViewMode.OverShoulder,
                BossId = Scarecrow,
            };
            return EncounterPlanner.Plan(Db(), request, new Rng(1));
        }

        private static List<EncounterEnemy> All(EncounterPlan plan)
        {
            var all = new List<EncounterEnemy>();
            foreach (EncounterWave wave in plan.Waves)
            {
                all.AddRange(wave.Enemies);
            }

            return all;
        }

        /// <summary>每种"敌人种类 + 是否精英"各有多少个。</summary>
        private static Dictionary<string, int> Census(EncounterPlan plan)
        {
            var census = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (EncounterEnemy enemy in All(plan))
            {
                string key = enemy.EnemyId + (enemy.IsElite ? "|elite" : string.Empty);
                int count;
                census.TryGetValue(key, out count);
                census[key] = count + 1;
            }

            return census;
        }

        /// <summary>这个敌人池里不受房间上限限制的最便宜的一笔(一个敌人或最小的一群)。</summary>
        private static float CheapestUncappedAdd(IEnumerable<EnemyDef> pool)
        {
            float cheapest = float.MaxValue;
            foreach (EnemyDef def in pool)
            {
                if (def.MaxPerRoom == 0)
                {
                    cheapest = Math.Min(cheapest, def.Cost * def.GroupMin);
                }
            }

            return cheapest;
        }

        /// <summary>使难度倍率恰好为 multiplier 的战力比例(倍率在范围之内时)。</summary>
        private static float PowerRatioFor(float multiplier)
        {
            return 1f + (multiplier - 1f) / Config().FollowCoefficient;
        }

        // ---------------------------------------------------------------- 四种调节手段

        [Test]
        public void 场景_难度上调先增加数量和精英()
        {
            float ratio = PowerRatioFor(1.2f);
            foreach (RoomFunction function in new[] { RoomFunction.Combat, RoomFunction.Elite })
            {
                for (int room = 1; room <= RoomCount(); room++)
                {
                    for (ulong seed = 0; seed < SeedCount; seed++)
                    {
                        // 同一个房间:基准配置,和难度被上调 20% 之后的配置。
                        EncounterPlan baseline = Plan(function, room, 1f, seed);
                        EncounterPlan raised = Plan(function, room, ratio, seed);
                        string context = function + " 房间 " + room + " 种子 " + seed + "\n基准:" + baseline + "\n上调:" + raised;

                        Assert.AreEqual(baseline.Budget * 1.2f, raised.Budget, 1e-2f, context);

                        // 敌人数量或精英数量增加,而不只是敌人生命提高。
                        Assert.IsTrue(raised.EnemyCount > baseline.EnemyCount || raised.EliteCount > baseline.EliteCount, context);
                        Assert.That(raised.CompositionCost, Is.GreaterThan(baseline.CompositionCost), context);
                    }
                }
            }
        }

        [Test]
        public void 难度上调时在基准配置之上追加_基准配置里的敌人一个不少()
        {
            foreach (float multiplier in new[] { 1.1f, 1.2f, 1.35f, 1.5f })
            {
                for (int room = 1; room <= RoomCount(); room++)
                {
                    for (ulong seed = 0; seed < 60; seed++)
                    {
                        EncounterPlan baseline = Plan(RoomFunction.Combat, room, 1f, seed);
                        EncounterPlan raised = Plan(RoomFunction.Combat, room, PowerRatioFor(multiplier), seed);
                        Dictionary<string, int> after = Census(raised);
                        foreach (KeyValuePair<string, int> pair in Census(baseline))
                        {
                            int count;
                            after.TryGetValue(pair.Key, out count);
                            Assert.That(count, Is.GreaterThanOrEqualTo(pair.Value), pair.Key + "\n基准:" + baseline + "\n上调:" + raised);
                        }

                        Assert.That(raised.AffixCount, Is.GreaterThanOrEqualTo(baseline.AffixCount));
                    }
                }
            }
        }

        [Test]
        public void 四种调节手段都被用到_数量与波次_种类与精英_词缀数量_生命与伤害()
        {
            int minCount = int.MaxValue, maxCount = 0, minWaves = int.MaxValue, maxWaves = 0, minKinds = int.MaxValue, maxKinds = 0;
            int maxElites = 0, maxAffixesOnOneElite = 0;
            bool combatRoomWithElite = false, combatRoomWithoutElite = false, healthRaised = false, damageRaised = false;

            foreach (RoomFunction function in CombatFunctions)
            {
                for (int room = 1; room <= RoomCount(); room++)
                {
                    foreach (float ratio in new[] { 0.3f, 1f, 2.5f })
                    {
                        for (ulong seed = 0; seed < 80; seed++)
                        {
                            EncounterPlan plan = Plan(function, room, ratio, seed);
                            minCount = Math.Min(minCount, plan.EnemyCount);
                            maxCount = Math.Max(maxCount, plan.EnemyCount);
                            minWaves = Math.Min(minWaves, plan.Waves.Count);
                            maxWaves = Math.Max(maxWaves, plan.Waves.Count);
                            minKinds = Math.Min(minKinds, plan.KindCount);
                            maxKinds = Math.Max(maxKinds, plan.KindCount);
                            maxElites = Math.Max(maxElites, plan.EliteCount);
                            healthRaised |= plan.HealthMultiplier > 1.001f;
                            damageRaised |= plan.DamageMultiplier > 1.001f;
                            foreach (EncounterEnemy enemy in All(plan))
                            {
                                maxAffixesOnOneElite = Math.Max(maxAffixesOnOneElite, enemy.Affixes.Count);
                            }

                            if (function == RoomFunction.Combat)
                            {
                                combatRoomWithElite |= plan.EliteCount > 0;
                                combatRoomWithoutElite |= plan.EliteCount == 0;
                            }
                        }
                    }
                }
            }

            // 敌人的数量与波次
            Assert.That(maxCount, Is.GreaterThan(minCount + 3));
            Assert.AreEqual(1, minWaves);
            Assert.That(maxWaves, Is.GreaterThanOrEqualTo(3));

            // 精英比例与敌人种类
            Assert.That(maxKinds, Is.GreaterThan(minKinds));
            Assert.AreEqual(8, maxKinds, "通用 7 种 + 絮团");
            Assert.IsTrue(combatRoomWithElite);
            Assert.IsTrue(combatRoomWithoutElite);
            Assert.That(maxElites, Is.GreaterThanOrEqualTo(2));

            // 精英词缀的数量
            Assert.AreEqual(Config().Encounter.MaxAffixesPerElite, maxAffixesOnOneElite);

            // 敌人的生命与伤害
            Assert.IsTrue(healthRaised);
            Assert.IsTrue(damageRaised);
        }

        [Test]
        public void 优先用数量种类和词缀_生命与伤害只承担花不掉的零头()
        {
            float worstHealth = 1f;
            foreach (ViewMode mode in EncounterTestData.Phase1Modes)
            {
                float cheapest = CheapestUncappedAdd(EnemyPool.For(Db(), EncounterTestData.Pastoral, mode));
                foreach (RoomFunction function in CombatFunctions)
                {
                    for (int room = 1; room <= RoomCount(); room++)
                    {
                        foreach (float ratio in new[] { 0.2f, 0.8f, 1f, 1.4f, 4f })
                        {
                            for (ulong seed = 0; seed < 40; seed++)
                            {
                                EncounterPlan plan = Plan(function, room, ratio, seed, mode);
                                string context = function + " 房间 " + room + " 战力 ×" + ratio + " 种子 " + seed + ":" + plan;

                                // 剩下的零头连最便宜的一个敌人都买不起,才轮到数值倍率。
                                Assert.That(plan.Remainder, Is.GreaterThanOrEqualTo(-1e-3f), context);
                                Assert.That(plan.Remainder, Is.LessThan(cheapest), context);
                                Assert.That(plan.EnemyCount, Is.LessThan(Config().Encounter.MaxEnemies), context);

                                // 倍率正是零头折算出来的。
                                float scale = plan.Budget / plan.CompositionCost;
                                Assert.AreEqual(Config().StatScaling.HealthMultiplier(scale), plan.HealthMultiplier, 1e-5f, context);
                                Assert.AreEqual(Config().StatScaling.DamageMultiplier(scale), plan.DamageMultiplier, 1e-5f, context);
                                worstHealth = Math.Max(worstHealth, plan.HealthMultiplier);
                            }
                        }
                    }
                }
            }

            // 正式数据下,数值倍率始终是小幅的,远没有碰到上限。
            Assert.That(worstHealth, Is.LessThan(1.35f));
        }

        // ---------------------------------------------------------------- 数值调节的上限

        [Test]
        public void 场景_生命倍率封顶()
        {
            // 玩家战力远超预期,房间难度达到上限。
            foreach (RoomFunction function in CombatFunctions)
            {
                for (int room = 1; room <= RoomCount(); room++)
                {
                    for (ulong seed = 0; seed < SeedCount; seed++)
                    {
                        EncounterPlan plan = Plan(function, room, 20f, seed);
                        EncounterPlan baseline = Plan(function, room, 1f, seed);
                        foreach (EncounterEnemy enemy in All(plan))
                        {
                            Assert.That(enemy.HealthMultiplier, Is.LessThanOrEqualTo(1.5f), plan.ToString());
                            Assert.That(enemy.DamageMultiplier, Is.LessThanOrEqualTo(1.25f), plan.ToString());

                            // 敌人的生命不超过基准值的 1.5 倍(精英的生命加成属于"精英"这一手段,基准值按同种敌人的同一版本算)。
                            EnemyDef def = Db().Enemies.Get(enemy.EnemyId);
                            float baseHealth = EnemyRules.Resolve(def, enemy.IsElite, enemy.Affixes, 1f, 1f).MaxHealth;
                            Assert.That(enemy.Resolve(Db()).MaxHealth, Is.LessThanOrEqualTo(baseHealth * 1.5f + 1e-3f), plan.ToString());
                        }

                        // 超出的难度由数量、种类和词缀承担。
                        if (function != RoomFunction.Hard)
                        {
                            Assert.That(plan.EnemyCount + plan.EliteCount, Is.GreaterThan(baseline.EnemyCount + baseline.EliteCount), plan.ToString());
                        }
                    }
                }
            }

            Assert.That(BossPlan(50f).HealthMultiplier, Is.LessThanOrEqualTo(1.5f));
            Assert.That(BossPlan(50f).DamageMultiplier, Is.LessThanOrEqualTo(1.25f));
        }

        [Test]
        public void 数量和词缀都加不动时_生命倍率停在1点5_伤害倍率停在1点25()
        {
            // 把房间容量压到只有两个敌人、不允许精英,再给一笔远超所需的预算。
            DifficultyConfig tiny = EncounterTestData.EditedConfig(root =>
            {
                root["encounter"]["maxWaves"] = 1;
                root["encounter"]["maxEnemiesPerWave"] = 2;
                root["encounter"]["targetEnemiesPerWave"] = 2;
                root["encounter"]["combat"]["maxElites"] = 0;
            });
            List<EnemyDef> pool = EnemyPool.For(Db(), EncounterTestData.OtherWorld, ViewMode.OverShoulder);

            for (ulong seed = 0; seed < 50; seed++)
            {
                EncounterPlan plan = EncounterBuilder.Build(tiny, RoomFunction.Combat, 5000f, new Rng(seed), pool, Db().Affixes.Items);

                Assert.AreEqual(2, plan.EnemyCount);
                Assert.AreEqual(1.5f, plan.HealthMultiplier, 1e-6f);
                Assert.AreEqual(1.25f, plan.DamageMultiplier, 1e-6f);
                foreach (EncounterEnemy enemy in All(plan))
                {
                    Assert.AreEqual(1.5f, enemy.HealthMultiplier, 1e-6f);
                    Assert.AreEqual(1.25f, enemy.DamageMultiplier, 1e-6f);
                }
            }
        }

        [Test]
        public void 下调时生命与伤害倍率都不低于0点75()
        {
            List<EnemyDef> pool = EnemyPool.For(Db(), EncounterTestData.Pastoral, ViewMode.OverShoulder);

            // 预算连精英房间的必备内容都买不起:必备内容照样编入,数值下调,但到 0.75 为止。
            foreach (RoomFunction function in CombatFunctions)
            {
                for (ulong seed = 0; seed < 50; seed++)
                {
                    EncounterPlan plan = EncounterBuilder.Build(Config(), function, 1f, new Rng(seed), pool, Db().Affixes.Items);

                    Assert.That(plan.Remainder, Is.LessThan(0f));
                    Assert.AreEqual(0.75f, plan.HealthMultiplier, 1e-6f);
                    Assert.AreEqual(0.75f, plan.DamageMultiplier, 1e-6f);
                    Assert.That(plan.EnemyCount, Is.GreaterThanOrEqualTo(Config().Encounter.MinEnemies));
                    Assert.That(plan.EliteCount, Is.GreaterThanOrEqualTo(Config().Encounter.For(function).MinElites));
                }
            }

            // 正式数据在最低难度下也不会低于 0.75;Boss 同样。
            for (int room = 1; room <= RoomCount(); room++)
            {
                for (ulong seed = 0; seed < 50; seed++)
                {
                    EncounterPlan plan = Plan(RoomFunction.Elite, room, 0f, seed);
                    Assert.That(plan.HealthMultiplier, Is.GreaterThanOrEqualTo(0.75f));
                    Assert.That(plan.DamageMultiplier, Is.GreaterThanOrEqualTo(0.75f));
                }
            }

            Assert.AreEqual(0.75f, BossPlan(0f).HealthMultiplier, 1e-6f);
            Assert.That(BossPlan(0f).DamageMultiplier, Is.GreaterThanOrEqualTo(0.75f));
        }

        [Test]
        public void 数值倍率的上下限来自数据表_正式数据等于规格的数值()
        {
            StatScalingConfig scaling = Config().StatScaling;
            Assert.AreEqual(1.5f, scaling.MaxHealthMultiplier, 1e-6f);
            Assert.AreEqual(1.25f, scaling.MaxDamageMultiplier, 1e-6f);
            Assert.AreEqual(0.75f, scaling.MinMultiplier, 1e-6f);

            DifficultyConfig edited = EncounterTestData.EditedConfig(root =>
            {
                root["statScaling"]["maxHealthMultiplier"] = 1.2;
                root["statScaling"]["maxDamageMultiplier"] = 1.1;
                root["statScaling"]["minMultiplier"] = 0.9;
            });
            EnemyDef boss = Db().Enemies.Get(Scarecrow);

            Assert.AreEqual(1.2f, EncounterBuilder.BuildBoss(edited, boss, 1.5f).HealthMultiplier, 1e-6f);
            Assert.AreEqual(1.1f, EncounterBuilder.BuildBoss(edited, boss, 1.5f).DamageMultiplier, 1e-6f);
            Assert.AreEqual(0.9f, EncounterBuilder.BuildBoss(edited, boss, 0.75f).HealthMultiplier, 1e-6f);
        }

        // ---------------------------------------------------------------- 性质检查:多个种子

        [Test]
        public void 性质_预算从不超支()
        {
            foreach (ViewMode mode in EncounterTestData.Phase1Modes)
            {
                foreach (RoomFunction function in CombatFunctions)
                {
                    for (int room = 1; room <= RoomCount(); room++)
                    {
                        foreach (float ratio in new[] { 0f, 0.6f, 1f, 1.7f, 10f })
                        {
                            for (ulong seed = 0; seed < 40; seed++)
                            {
                                EncounterPlan plan = Plan(function, room, ratio, seed, mode);
                                Assert.That(plan.CompositionCost, Is.LessThanOrEqualTo(plan.Budget + 1e-3f), plan.ToString());
                                Assert.That(plan.CompositionCost, Is.GreaterThan(0f), plan.ToString());
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void 性质_编组成本等于各项成本之和()
        {
            for (int room = 1; room <= RoomCount(); room++)
            {
                for (ulong seed = 0; seed < SeedCount; seed++)
                {
                    EncounterPlan plan = Plan(RoomFunction.Hard, room, 1f, seed);
                    float cost = 0f;
                    foreach (EncounterEnemy enemy in All(plan))
                    {
                        EnemyDef def = Db().Enemies.Get(enemy.EnemyId);
                        cost += def.Cost + (enemy.IsElite ? def.Elite.Cost : 0f);
                        foreach (string affix in enemy.Affixes)
                        {
                            cost += Db().Affixes.Get(affix).Cost;
                        }
                    }

                    Assert.AreEqual(cost, plan.CompositionCost, 1e-2f, plan.ToString());
                }
            }
        }

        [Test]
        public void 性质_高难房间至少有一个带词缀的精英()
        {
            foreach (ViewMode mode in EncounterTestData.Phase1Modes)
            {
                for (int room = 1; room <= RoomCount(); room++)
                {
                    foreach (float ratio in new[] { 0.1f, 1f, 5f })
                    {
                        for (ulong seed = 0; seed < SeedCount; seed++)
                        {
                            EncounterPlan plan = Plan(RoomFunction.Hard, room, ratio, seed, mode);
                            bool found = false;
                            foreach (EncounterEnemy enemy in All(plan))
                            {
                                found |= enemy.IsElite && enemy.Affixes.Count >= 1;
                            }

                            Assert.IsTrue(found, plan.ToString());
                            Assert.AreEqual(RoomFunction.Hard, plan.Function);
                        }
                    }
                }
            }
        }

        [Test]
        public void 高难房间明显难于同位置的普通房间()
        {
            for (int room = 1; room <= RoomCount(); room++)
            {
                for (ulong seed = 0; seed < SeedCount; seed++)
                {
                    EncounterPlan hard = Plan(RoomFunction.Hard, room, 1f, seed);
                    EncounterPlan normal = Plan(RoomFunction.Combat, room, 1f, seed);

                    Assert.AreEqual(normal.Budget * 1.6f, hard.Budget, 1e-2f);
                    Assert.That(hard.CompositionCost, Is.GreaterThan(normal.CompositionCost * 1.3f), hard + "\n" + normal);
                }
            }
        }

        [Test]
        public void 性质_精英房间至少有一个精英_每个精英带一到多个互不相同的词缀_普通敌人不带词缀()
        {
            int maxAffixes = Config().Encounter.MaxAffixesPerElite;
            foreach (RoomFunction function in CombatFunctions)
            {
                RoomEncounterConfig room = Config().Encounter.For(function);
                for (int position = 1; position <= RoomCount(); position++)
                {
                    foreach (float ratio in new[] { 0.3f, 1f, 3f })
                    {
                        for (ulong seed = 0; seed < 60; seed++)
                        {
                            EncounterPlan plan = Plan(function, position, ratio, seed);
                            Assert.That(plan.EliteCount, Is.GreaterThanOrEqualTo(room.MinElites), plan.ToString());
                            Assert.That(plan.EliteCount, Is.LessThanOrEqualTo(room.MaxElites), plan.ToString());
                            if (function == RoomFunction.Elite)
                            {
                                Assert.That(plan.EliteCount, Is.GreaterThanOrEqualTo(1), plan.ToString());
                            }

                            foreach (EncounterEnemy enemy in All(plan))
                            {
                                if (!enemy.IsElite)
                                {
                                    Assert.AreEqual(0, enemy.Affixes.Count, plan.ToString());
                                    continue;
                                }

                                Assert.That(enemy.Affixes.Count, Is.InRange(1, maxAffixes), plan.ToString());
                                Assert.AreEqual(enemy.Affixes.Count, new HashSet<string>(enemy.Affixes).Count, plan.ToString());
                                Assert.IsTrue(Db().Enemies.Get(enemy.EnemyId).CanBeElite, plan.ToString());
                                foreach (string affix in enemy.Affixes)
                                {
                                    Assert.IsTrue(Db().Affixes.Contains(affix), affix);
                                }
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void 性质_波次与成群的约束()
        {
            EncounterConfig encounter = Config().Encounter;
            foreach (RoomFunction function in CombatFunctions)
            {
                for (int room = 1; room <= RoomCount(); room++)
                {
                    foreach (float ratio in new[] { 0.3f, 1f, 3f })
                    {
                        for (ulong seed = 0; seed < 60; seed++)
                        {
                            EncounterPlan plan = Plan(function, room, ratio, seed);
                            Assert.That(plan.Waves.Count, Is.InRange(1, encounter.MaxWaves), plan.ToString());
                            Assert.That(plan.EnemyCount, Is.GreaterThanOrEqualTo(encounter.MinEnemies), plan.ToString());

                            var packWave = new Dictionary<int, int>();
                            var packSize = new Dictionary<int, int>();
                            var packKind = new Dictionary<int, string>();
                            var perKind = new Dictionary<string, int>(StringComparer.Ordinal);
                            for (int w = 0; w < plan.Waves.Count; w++)
                            {
                                IReadOnlyList<EncounterEnemy> enemies = plan.Waves[w].Enemies;
                                Assert.That(enemies.Count, Is.InRange(1, encounter.MaxEnemiesPerWave), plan.ToString());
                                foreach (EncounterEnemy enemy in enemies)
                                {
                                    EnemyDef def = Db().Enemies.Get(enemy.EnemyId);
                                    int kindCount;
                                    perKind.TryGetValue(enemy.EnemyId, out kindCount);
                                    perKind[enemy.EnemyId] = kindCount + 1;

                                    if (def.GroupMax == 1 || enemy.IsElite)
                                    {
                                        Assert.AreEqual(-1, enemy.PackId, plan.ToString());
                                        continue;
                                    }

                                    // 成群的敌人:同一群的个体在同一波。
                                    Assert.That(enemy.PackId, Is.GreaterThanOrEqualTo(0), plan.ToString());
                                    int wave;
                                    if (packWave.TryGetValue(enemy.PackId, out wave))
                                    {
                                        Assert.AreEqual(wave, w, plan.ToString());
                                        Assert.AreEqual(packKind[enemy.PackId], enemy.EnemyId, plan.ToString());
                                        packSize[enemy.PackId]++;
                                    }
                                    else
                                    {
                                        packWave[enemy.PackId] = w;
                                        packKind[enemy.PackId] = enemy.EnemyId;
                                        packSize[enemy.PackId] = 1;
                                    }
                                }
                            }

                            foreach (KeyValuePair<int, int> pack in packSize)
                            {
                                EnemyDef def = Db().Enemies.Get(packKind[pack.Key]);
                                Assert.That(pack.Value, Is.InRange(def.GroupMin, def.GroupMax), plan.ToString());
                            }

                            foreach (KeyValuePair<string, int> kind in perKind)
                            {
                                int limit = Db().Enemies.Get(kind.Key).MaxPerRoom;
                                if (limit > 0)
                                {
                                    Assert.That(kind.Value, Is.LessThanOrEqualTo(limit), plan.ToString());
                                }
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void 性质_只使用敌人池里的敌人_非田园世界的房间里没有絮团_任何房间都不编入Boss()
        {
            foreach (string world in new[] { EncounterTestData.Pastoral, EncounterTestData.OtherWorld })
            {
                foreach (ViewMode mode in EncounterTestData.Phase1Modes)
                {
                    List<EnemyDef> pool = EnemyPool.For(Db(), world, mode);
                    var allowed = new HashSet<string>(StringComparer.Ordinal);
                    foreach (EnemyDef def in pool)
                    {
                        allowed.Add(def.Id);
                    }

                    bool sawFluff = false;
                    foreach (RoomFunction function in CombatFunctions)
                    {
                        for (ulong seed = 0; seed < SeedCount; seed++)
                        {
                            var request = new EncounterRequest
                            {
                                PlayerPower = ExpectedPower(3),
                                Position = RoomPosition.Combat(1, 3),
                                Function = function,
                                WorldId = world,
                                ViewMode = mode,
                            };
                            EncounterPlan plan = EncounterPlanner.Plan(Db(), request, Stream(seed, 3));
                            foreach (EncounterEnemy enemy in All(plan))
                            {
                                Assert.IsTrue(allowed.Contains(enemy.EnemyId), plan.ToString());
                                Assert.IsFalse(Db().Enemies.Get(enemy.EnemyId).IsBoss, plan.ToString());
                                sawFluff |= enemy.EnemyId == "enemy.fluff";
                            }
                        }
                    }

                    Assert.AreEqual(world == EncounterTestData.Pastoral, sawFluff, world + " / " + mode);
                }
            }
        }

        [Test]
        public void 性质_相同的种子和输入得到相同的编组()
        {
            foreach (RoomFunction function in CombatFunctions)
            {
                for (int room = 1; room <= RoomCount(); room++)
                {
                    foreach (float ratio in new[] { 0.5f, 1f, 1.8f })
                    {
                        var distinct = new HashSet<string>(StringComparer.Ordinal);
                        for (ulong seed = 0; seed < 60; seed++)
                        {
                            string first = Plan(function, room, ratio, seed).ToString();
                            string second = Plan(function, room, ratio, seed).ToString();
                            Assert.AreEqual(first, second);
                            distinct.Add(first);
                        }

                        // 同样的位置和难度下,不同的种子确实给出不同的编组。
                        // (预算被下调到只够买必备内容时可选的组合本来就少,所以门槛放低。)
                        Assert.That(distinct.Count, Is.GreaterThan(ratio < 1f ? 3 : 10), function + " 房间 " + room + " 战力 ×" + ratio);
                    }
                }
            }
        }

        [Test]
        public void 编组与敌人池给出的顺序无关_也不受战斗随机流消耗的影响()
        {
            List<EnemyDef> pool = EnemyPool.For(Db(), EncounterTestData.Pastoral, ViewMode.TopDown2D);
            var reversed = new List<EnemyDef>(pool);
            reversed.Reverse();
            var affixes = new List<AffixDef>(Db().Affixes.Items);
            var reversedAffixes = new List<AffixDef>(affixes);
            reversedAffixes.Reverse();

            for (ulong seed = 0; seed < 50; seed++)
            {
                var quiet = new RunRandom(seed);
                var busy = new RunRandom(seed);
                for (int i = 0; i < 1000; i++)
                {
                    busy.Combat.NextFloat();
                }

                EncounterPlan a = EncounterBuilder.Build(Config(), RoomFunction.Hard, 70f, 112f, quiet.CreateStream(SeedPurposes.Enemies, 4), pool, affixes);
                EncounterPlan b = EncounterBuilder.Build(Config(), RoomFunction.Hard, 70f, 112f, busy.CreateStream(SeedPurposes.Enemies, 4), reversed, reversedAffixes);

                Assert.AreEqual(a.ToString(), b.ToString());
            }
        }

        [Test]
        public void 编组定稿之后不可改动()
        {
            EncounterPlan plan = Plan(RoomFunction.Hard, 6, 1f, 3);

            Assert.Throws<NotSupportedException>(() => ((IList<EncounterWave>)plan.Waves).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<EncounterEnemy>)plan.Waves[0].Enemies).RemoveAt(0));
            foreach (EncounterEnemy enemy in All(plan))
            {
                if (enemy.IsElite)
                {
                    Assert.Throws<NotSupportedException>(() => ((IList<string>)enemy.Affixes).Add("affix.shield"));
                }
            }
        }

        [Test]
        public void 编组参数来自数据表_改表后编组随之变化()
        {
            List<EnemyDef> pool = EnemyPool.For(Db(), EncounterTestData.Pastoral, ViewMode.OverShoulder);
            DifficultyConfig noElites = EncounterTestData.EditedConfig(root =>
            {
                root["encounter"]["combat"]["maxElites"] = 0;
                root["encounter"]["maxWaves"] = 2;
                root["encounter"]["maxEnemiesPerWave"] = 3;
                root["encounter"]["targetEnemiesPerWave"] = 3;
            });

            bool realHasElite = false;
            for (ulong seed = 0; seed < SeedCount; seed++)
            {
                EncounterPlan real = EncounterBuilder.Build(Config(), RoomFunction.Combat, 120f, new Rng(seed), pool, Db().Affixes.Items);
                EncounterPlan edited = EncounterBuilder.Build(noElites, RoomFunction.Combat, 120f, new Rng(seed), pool, Db().Affixes.Items);

                realHasElite |= real.EliteCount > 0;
                Assert.AreEqual(0, edited.EliteCount);
                Assert.That(edited.EnemyCount, Is.LessThanOrEqualTo(6));
                Assert.That(edited.Waves.Count, Is.LessThanOrEqualTo(2));
            }

            Assert.IsTrue(realHasElite);
        }

        // ---------------------------------------------------------------- Boss

        [Test]
        public void 场景_Boss攻击方式不变()
        {
            // 战力很高和战力很低的两名玩家分别挑战同一个 Boss。
            EncounterPlan strong = BossPlan(3f);
            EncounterPlan weak = BossPlan(0.4f);
            EnemyDef boss = Db().Enemies.Get(Scarecrow);

            foreach (EncounterPlan plan in new[] { strong, weak })
            {
                Assert.AreEqual(RoomFunction.Boss, plan.Function);
                Assert.AreEqual(1, plan.Waves.Count);
                Assert.AreEqual(1, plan.EnemyCount);
                EncounterEnemy entry = plan.Waves[0].Enemies[0];
                Assert.AreEqual(Scarecrow, entry.EnemyId);
                Assert.IsFalse(entry.IsElite);
                Assert.AreEqual(0, entry.Affixes.Count);
                Assert.AreEqual(0f, plan.CompositionCost, 0f);

                // 编组里只有倍率;攻击方式和阶段数量取自 Boss 的定义,两场战斗读到的是同一份。
                Assert.AreSame(boss, Db().Enemies.Get(entry.EnemyId));
            }

            Assert.AreEqual(2, boss.Boss.PhaseCount);
            Assert.AreEqual(4, boss.Attacks.Count);

            // 只有生命和伤害不同。
            Assert.That(strong.HealthMultiplier, Is.GreaterThan(weak.HealthMultiplier));
            Assert.That(strong.DamageMultiplier, Is.GreaterThan(weak.DamageMultiplier));
            Assert.That(strong.Waves[0].Enemies[0].Resolve(Db()).MaxHealth, Is.GreaterThan(weak.Waves[0].Enemies[0].Resolve(Db()).MaxHealth));
        }

        [Test]
        public void Boss的难度只折算成生命与伤害_并且跟随得更少()
        {
            StatScalingConfig scaling = Config().StatScaling;

            // 战力领先 50%:普通房间约 +30%,Boss 只有 +15%。
            EncounterPlan ahead = BossPlan(1.5f);
            Assert.AreEqual(scaling.HealthMultiplier(1.15f), ahead.HealthMultiplier, 1e-4f);
            Assert.AreEqual(scaling.DamageMultiplier(1.15f), ahead.DamageMultiplier, 1e-4f);
            Assert.AreEqual(1.15f, ahead.HealthMultiplier, 1e-4f);

            EncounterPlan even = BossPlan(1f);
            Assert.AreEqual(1f, even.HealthMultiplier, 1e-6f);
            Assert.AreEqual(1f, even.DamageMultiplier, 1e-6f);

            EncounterPlan behind = BossPlan(0.7f);
            Assert.That(behind.HealthMultiplier, Is.LessThan(1f));
            Assert.AreEqual(scaling.HealthMultiplier(1f - 0.3f * 0.3f), behind.HealthMultiplier, 1e-4f);

            // 随机流不参与 Boss 的编组:结果只取决于战力。
            Assert.AreEqual(BossPlan(1.5f).ToString(), ahead.ToString());
        }

        // ---------------------------------------------------------------- 入口与出错

        [Test]
        public void 一站式入口等价于先算难度再编组()
        {
            for (ulong seed = 0; seed < 30; seed++)
            {
                RoomPosition position = RoomPosition.Combat(1, 5);
                float power = ExpectedPower(5) * 1.3f;
                RoomDifficulty difficulty = DifficultyCalculator.Evaluate(Config(), power, position, DifficultyTier.Hard);
                List<EnemyDef> pool = EnemyPool.For(Db(), EncounterTestData.Pastoral, ViewMode.FirstPerson);
                EncounterPlan manual = EncounterBuilder.Build(Config(), RoomFunction.Hard, difficulty, Stream(seed, 5), pool, Db().Affixes.Items);

                var request = new EncounterRequest
                {
                    PlayerPower = power,
                    Position = position,
                    Function = RoomFunction.Hard,
                    WorldId = EncounterTestData.Pastoral,
                    ViewMode = ViewMode.FirstPerson,
                };
                EncounterPlan planned = EncounterPlanner.Plan(Db(), request, Stream(seed, 5));

                Assert.AreEqual(manual.ToString(), planned.ToString());
                Assert.AreEqual(difficulty.Budget, planned.Budget, 0f);
                Assert.AreEqual(difficulty.BaseBudget, planned.BaseBudget, 0f);
            }
        }

        [Test]
        public void 不合法的输入报出明确的错误()
        {
            List<EnemyDef> pool = EnemyPool.For(Db(), EncounterTestData.Pastoral, ViewMode.OverShoulder);
            IReadOnlyList<AffixDef> affixes = Db().Affixes.Items;
            var fluffOnly = new List<EnemyDef> { Db().Enemies.Get("enemy.fluff") };
            var bossOnly = new List<EnemyDef> { Db().Enemies.Get(Scarecrow) };

            Assert.Throws<ArgumentException>(() => EncounterBuilder.Build(Config(), RoomFunction.Boss, 50f, new Rng(1), pool, affixes));
            Assert.Throws<ArgumentException>(() => EncounterBuilder.Build(Config(), RoomFunction.Rest, 50f, new Rng(1), pool, affixes));
            Assert.Throws<ArgumentOutOfRangeException>(() => EncounterBuilder.Build(Config(), RoomFunction.Combat, 0f, new Rng(1), pool, affixes));
            Assert.Throws<ArgumentException>(() => EncounterBuilder.Build(Config(), RoomFunction.Combat, 50f, new Rng(1), bossOnly, affixes));
            Assert.Throws<ArgumentException>(() => EncounterBuilder.Build(Config(), RoomFunction.Combat, 50f, new Rng(1), new List<EnemyDef>(), affixes));

            // 高难和精英房间必须凑得出带词缀的精英。
            Assert.Throws<InvalidOperationException>(() => EncounterBuilder.Build(Config(), RoomFunction.Hard, 90f, new Rng(1), fluffOnly, affixes));
            Assert.Throws<InvalidOperationException>(() => EncounterBuilder.Build(Config(), RoomFunction.Elite, 90f, new Rng(1), pool, new List<AffixDef>()));

            // 没有词缀时战斗房间照样能编组,只是没有精英。
            EncounterPlan noAffixes = EncounterBuilder.Build(Config(), RoomFunction.Combat, 90f, new Rng(1), pool, null);
            Assert.AreEqual(0, noAffixes.EliteCount);

            Assert.Throws<ArgumentException>(() => EncounterBuilder.BuildBoss(Config(), Db().Enemies.Get("enemy.chaser"), 1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => EncounterBuilder.BuildBoss(Config(), Db().Enemies.Get(Scarecrow), 0f));

            var request = new EncounterRequest { PlayerPower = 100f, Position = RoomPosition.Combat(1, 1), Function = RoomFunction.Rest, WorldId = EncounterTestData.Pastoral, ViewMode = ViewMode.OverShoulder };
            Assert.Throws<ArgumentException>(() => EncounterPlanner.Plan(Db(), request, new Rng(1)));

            request.Function = RoomFunction.Boss;
            Assert.Throws<ArgumentException>(() => EncounterPlanner.Plan(Db(), request, new Rng(1)));

            request.Position = RoomPosition.Boss(1);
            request.ViewMode = ViewMode.TopDown2D;
            Assert.Throws<InvalidOperationException>(() => EncounterPlanner.Plan(Db(), request, new Rng(1)));

            request.BossId = Scarecrow;
            Assert.Throws<ArgumentException>(() => EncounterPlanner.Plan(Db(), request, new Rng(1)));

            request.ViewMode = ViewMode.OverShoulder;
            Assert.AreEqual(Scarecrow, EncounterPlanner.Plan(Db(), request, new Rng(1)).Waves[0].Enemies[0].EnemyId);

            request.Function = RoomFunction.Combat;
            request.Position = RoomPosition.Combat(1, 1);
            request.ViewMode = (ViewMode)999;
            Assert.Throws<InvalidOperationException>(() => EncounterPlanner.Plan(Db(), request, new Rng(1)));
        }

        [Test]
        public void 编组参数取值不合规时被启动校验拒绝()
        {
            ContentLoadResult hardWithoutElite = EncounterTestData.LoadWithDifficulty(root => root["encounter"]["hard"]["minElites"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(hardWithoutElite, null, "encounter.hard.minElites"), EncounterTestData.Describe(hardWithoutElite));

            ContentLoadResult eliteWithoutElite = EncounterTestData.LoadWithDifficulty(root => root["encounter"]["elite"]["minElites"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(eliteWithoutElite, null, "encounter.elite.minElites"), EncounterTestData.Describe(eliteWithoutElite));

            ContentLoadResult noWaves = EncounterTestData.LoadWithDifficulty(root => root["encounter"]["maxWaves"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(noWaves, null, "encounter.maxWaves"), EncounterTestData.Describe(noWaves));

            ContentLoadResult badTarget = EncounterTestData.LoadWithDifficulty(root => root["encounter"]["targetEnemiesPerWave"] = 99);
            Assert.IsTrue(EncounterTestData.HasInvalid(badTarget, null, "encounter.targetEnemiesPerWave"), EncounterTestData.Describe(badTarget));

            ContentLoadResult badCap = EncounterTestData.LoadWithDifficulty(root => root["statScaling"]["maxHealthMultiplier"] = 0.9);
            Assert.IsTrue(EncounterTestData.HasInvalid(badCap, null, "statScaling.maxHealthMultiplier"), EncounterTestData.Describe(badCap));

            ContentLoadResult badFloor = EncounterTestData.LoadWithDifficulty(root => root["statScaling"]["minMultiplier"] = 1.1);
            Assert.IsTrue(EncounterTestData.HasInvalid(badFloor, null, "statScaling.minMultiplier"), EncounterTestData.Describe(badFloor));

            ContentLoadResult noWarning = EncounterTestData.LoadWithDifficulty(root => root["enemyRules"]["minWarning"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(noWarning, null, "enemyRules.minWarning"), EncounterTestData.Describe(noWarning));
        }
    }
}
