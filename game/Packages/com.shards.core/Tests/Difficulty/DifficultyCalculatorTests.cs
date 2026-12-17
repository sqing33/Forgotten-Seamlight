using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;

namespace Shards.Core.Tests.Difficulty
{
    /// <summary>
    /// 任务 4.2:预期战力曲线、基准难度与难度倍率公式(D14)。
    /// 对应 dynamic-difficulty 规格的"预期战力曲线"与"难度部分跟随战力"。战力评分在这里是输入。
    /// </summary>
    public class DifficultyCalculatorTests
    {
        private static DifficultyConfig Real()
        {
            return TestData.RealContent().Database.Difficulty;
        }

        /// <summary>在正式的 difficulty.json 上做改动后重新加载。</summary>
        private static ContentLoadResult LoadEdited(Action<JObject> edit)
        {
            JObject root = JObject.Parse(TestData.RealSource().ReadText(DifficultyConfig.FileName));
            edit(root);
            return ContentLoader.Load(TestData.EmptySource().Set(DifficultyConfig.FileName, root.ToString()));
        }

        private static string Describe(ContentLoadResult result)
        {
            var lines = new List<string>();
            foreach (ContentIssue issue in result.Issues)
            {
                lines.Add(issue.ToString());
            }

            return string.Join("\n", lines.ToArray());
        }

        private static JObject Room(float expectedPower, float baseBudget)
        {
            return new JObject { ["expectedPower"] = expectedPower, ["baseBudget"] = baseBudget };
        }

        private static JObject Layer(int layer, float firstPower, float firstBudget, float bossPower)
        {
            return new JObject
            {
                ["layer"] = layer,
                // 六个房间位置:和 run.json 里一层的战斗类房间数一致(启动校验会核对)。
                ["rooms"] = new JArray
                {
                    Room(firstPower, firstBudget),
                    Room(firstPower + 10f, firstBudget + 3f),
                    Room(firstPower + 20f, firstBudget + 6f),
                    Room(firstPower + 30f, firstBudget + 9f),
                    Room(firstPower + 40f, firstBudget + 12f),
                    Room(firstPower + 50f, firstBudget + 15f),
                },
                ["boss"] = new JObject { ["expectedPower"] = bossPower },
            };
        }

        /// <summary>一份与 run.json 五层路线一致的难度表,用来验证跨层增长与跨层校验。</summary>
        private static void UseFiveLayers(JObject root)
        {
            root["layers"] = new JArray
            {
                Layer(1, 100f, 50f, 180f),
                Layer(2, 200f, 80f, 290f),
                Layer(3, 320f, 110f, 420f),
                Layer(4, 460f, 140f, 570f),
                Layer(5, 620f, 170f, 740f),
            };
        }

        [Test]
        public void 正式数据里的参数是规格给出的起始默认值()
        {
            DifficultyConfig config = Real();

            Assert.AreEqual(0.6f, config.FollowCoefficient, 1e-6f);
            Assert.AreEqual(0.75f, config.MinMultiplier, 1e-6f);
            Assert.AreEqual(1.5f, config.MaxMultiplier, 1e-6f);
            Assert.AreEqual(0.3f, config.BossFollowCoefficient, 1e-6f);
            Assert.AreEqual(1.6f, config.HardMultiplier, 1e-6f);
        }

        [Test]
        public void 正式数据的五层路线每层有六个战斗类房间位置和一个Boss位置()
        {
            DifficultyConfig config = Real();

            Assert.AreEqual(5, config.Layers.Count);
            for (int layer = 1; layer <= 5; layer++)
            {
                Assert.AreEqual(6, config.FindLayer(layer).Rooms.Count, "第 " + layer + " 层");
                Assert.That(config.FindLayer(layer).Boss.ExpectedPower, Is.GreaterThan(0f), "第 " + layer + " 层 Boss");
            }
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        public void 场景_战力领先时难度上调但不追平(int room)
        {
            DifficultyConfig config = Real();
            RoomPosition position = RoomPosition.Combat(1, room);
            float expected = config.FindLayer(1).Rooms[room - 1].ExpectedPower;
            float baseBudget = config.FindLayer(1).Rooms[room - 1].BaseBudget;

            // 玩家战力比预期战力高 50%。
            RoomDifficulty difficulty = DifficultyCalculator.Evaluate(config, expected * 1.5f, position, DifficultyTier.Normal);

            // 难度约比基准高 30%……
            Assert.AreEqual(1.3f, difficulty.Multiplier, 1e-4f);
            Assert.AreEqual(baseBudget * 1.3f, difficulty.Budget, 1e-2f);
            Assert.AreEqual(baseBudget, difficulty.BaseBudget, 1e-6f);

            // ……但没有追平:难度的涨幅小于战力的涨幅,玩家相对敌人仍然比正常进度更强。
            Assert.That(difficulty.Multiplier, Is.LessThan(difficulty.PlayerPower / difficulty.ExpectedPower));
        }

        [TestCase(1)]
        [TestCase(4)]
        [TestCase(6)]
        public void 场景_战力落后时难度下调(int room)
        {
            DifficultyConfig config = Real();
            RoomPosition position = RoomPosition.Combat(1, room);
            float expected = config.FindLayer(1).Rooms[room - 1].ExpectedPower;

            // 玩家战力比预期战力低 30%。
            RoomDifficulty difficulty = DifficultyCalculator.Evaluate(config, expected * 0.7f, position, DifficultyTier.Normal);

            Assert.That(difficulty.Multiplier, Is.LessThan(1f));
            Assert.That(difficulty.Budget, Is.LessThan(difficulty.BaseBudget));
            Assert.AreEqual(1f - 0.6f * 0.3f, difficulty.Multiplier, 1e-4f);
        }

        [TestCase(1)]
        [TestCase(4)]
        [TestCase(6)]
        public void 场景_调整有上限(int room)
        {
            DifficultyConfig config = Real();
            RoomPosition position = RoomPosition.Combat(1, room);
            float expected = config.FindLayer(1).Rooms[room - 1].ExpectedPower;

            // 玩家战力达到预期战力的三倍。
            RoomDifficulty difficulty = DifficultyCalculator.Evaluate(config, expected * 3f, position, DifficultyTier.Normal);

            Assert.That(difficulty.Multiplier, Is.LessThanOrEqualTo(1.5f));
            Assert.That(difficulty.Budget, Is.LessThanOrEqualTo(difficulty.BaseBudget * 1.5f + 1e-3f));
            Assert.AreEqual(config.MaxMultiplier, difficulty.Multiplier, 1e-6f);
        }

        [Test]
        public void 战力再低_难度也不低于倍率下限()
        {
            DifficultyConfig config = Real();
            float expected = config.FindLayer(1).Rooms[2].ExpectedPower;

            foreach (float power in new[] { 0f, expected * 0.05f, expected * 0.5f })
            {
                RoomDifficulty difficulty = DifficultyCalculator.Evaluate(config, power, RoomPosition.Combat(1, 3), DifficultyTier.Normal);
                Assert.That(difficulty.Multiplier, Is.GreaterThanOrEqualTo(0.75f));
                Assert.AreEqual(config.MinMultiplier, difficulty.Multiplier, 1e-6f);
            }
        }

        [Test]
        public void 战力等于预期战力时难度等于基准()
        {
            DifficultyConfig config = Real();
            for (int room = 1; room <= config.FindLayer(1).Rooms.Count; room++)
            {
                RoomDifficultyDef def = config.FindLayer(1).Rooms[room - 1];
                RoomDifficulty difficulty = DifficultyCalculator.Evaluate(config, def.ExpectedPower, RoomPosition.Combat(1, room), DifficultyTier.Normal);
                Assert.AreEqual(1f, difficulty.Multiplier, 1e-6f);
                Assert.AreEqual(def.BaseBudget, difficulty.Budget, 1e-4f);
            }
        }

        [Test]
        public void 难度倍率随战力单调不减()
        {
            DifficultyConfig config = Real();
            float expected = config.FindLayer(1).Rooms[0].ExpectedPower;
            float previous = 0f;
            for (int i = 0; i <= 80; i++)
            {
                float power = expected * i * 0.05f;
                float multiplier = DifficultyCalculator.Evaluate(config, power, RoomPosition.Combat(1, 1), DifficultyTier.Normal).Multiplier;
                Assert.That(multiplier, Is.GreaterThanOrEqualTo(previous));
                previous = multiplier;
            }
        }

        [Test]
        public void 场景_预期战力随进度增长()
        {
            ContentLoadResult result = LoadEdited(UseFiveLayers);
            Assert.IsTrue(result.Ok, Describe(result));
            DifficultyConfig config = result.Database.Difficulty;

            // 比较第 1 层第 2 个房间和第 3 层第 2 个房间:后者的预期战力和基准难度都更高。
            RoomDifficulty early = DifficultyCalculator.Evaluate(config, 100f, RoomPosition.Combat(1, 2), DifficultyTier.Normal);
            RoomDifficulty late = DifficultyCalculator.Evaluate(config, 100f, RoomPosition.Combat(3, 2), DifficultyTier.Normal);

            Assert.That(late.ExpectedPower, Is.GreaterThan(early.ExpectedPower));
            Assert.That(late.BaseBudget, Is.GreaterThan(early.BaseBudget));
        }

        [Test]
        public void 正式数据的预期战力和基准难度随房间序号增长()
        {
            DifficultyConfig config = Real();
            foreach (LayerDifficultyDef layer in config.Layers)
            {
                for (int r = 1; r < layer.Rooms.Count; r++)
                {
                    Assert.That(layer.Rooms[r].ExpectedPower, Is.GreaterThan(layer.Rooms[r - 1].ExpectedPower), "第 " + (r + 1) + " 个房间的预期战力");
                    Assert.That(layer.Rooms[r].BaseBudget, Is.GreaterThan(layer.Rooms[r - 1].BaseBudget), "第 " + (r + 1) + " 个房间的基准预算");
                }

                Assert.That(layer.Boss.ExpectedPower, Is.GreaterThan(layer.Rooms[layer.Rooms.Count - 1].ExpectedPower));
            }
        }

        [Test]
        public void 基准难度只取决于层数和房间序号_与战力无关()
        {
            DifficultyConfig config = Real();
            RoomPosition position = RoomPosition.Combat(1, 4);

            float weak = DifficultyCalculator.Evaluate(config, 10f, position, DifficultyTier.Normal).BaseBudget;
            float strong = DifficultyCalculator.Evaluate(config, 10000f, position, DifficultyTier.Normal).BaseBudget;

            Assert.AreEqual(weak, strong, 0f);
        }

        [TestCase("expectedPower")]
        [TestCase("baseBudget")]
        public void 同一层里不随房间序号增长的难度表被校验拒绝(string field)
        {
            ContentLoadResult result = LoadEdited(root =>
            {
                JArray rooms = (JArray)root["layers"][0]["rooms"];
                rooms[2][field] = rooms[1][field];
            });

            Assert.IsFalse(result.Ok);
            StringAssert.Contains("layers[0].rooms[2]." + field, Describe(result));
            StringAssert.Contains("房间序号", Describe(result));
        }

        [TestCase("expectedPower")]
        [TestCase("baseBudget")]
        public void 不随层数增长的难度表被校验拒绝(string field)
        {
            ContentLoadResult result = LoadEdited(root =>
            {
                UseFiveLayers(root);
                root["layers"][2]["rooms"][1][field] = root["layers"][1]["rooms"][1][field];
            });

            Assert.IsFalse(result.Ok);
            StringAssert.Contains("layers[2].rooms[1]." + field, Describe(result));
            StringAssert.Contains("层数", Describe(result));
        }

        [Test]
        public void 层数不连续或缺少房间位置时校验报错()
        {
            ContentLoadResult skipped = LoadEdited(root =>
            {
                UseFiveLayers(root);
                root["layers"][1]["layer"] = 5;
            });
            StringAssert.Contains("layers[1].layer", Describe(skipped));

            ContentLoadResult empty = LoadEdited(root => root["layers"][0]["rooms"] = new JArray());
            StringAssert.Contains("layers[0].rooms", Describe(empty));

            ContentLoadResult none = LoadEdited(root => root["layers"] = new JArray());
            StringAssert.Contains("layers", Describe(none));
            Assert.IsFalse(none.Ok);
        }

        [Test]
        public void 难度参数全部来自数据表_改表后结果随之变化()
        {
            DifficultyConfig real = Real();
            float expected = real.FindLayer(1).Rooms[0].ExpectedPower;
            RoomPosition position = RoomPosition.Combat(1, 1);

            ContentLoadResult result = LoadEdited(root =>
            {
                root["followCoefficient"] = 0.4;
                root["bossFollowCoefficient"] = 0.2;
                root["minMultiplier"] = 0.9;
                root["maxMultiplier"] = 1.2;
                root["hardMultiplier"] = 2.0;
                root["layers"][0]["rooms"][0]["baseBudget"] = 30;
            });
            Assert.IsTrue(result.Ok, Describe(result));
            DifficultyConfig edited = result.Database.Difficulty;

            // 跟随系数
            Assert.AreEqual(1.3f, DifficultyCalculator.Evaluate(real, expected * 1.5f, position, DifficultyTier.Normal).Multiplier, 1e-4f);
            Assert.AreEqual(1.2f, DifficultyCalculator.Evaluate(edited, expected * 1.5f, position, DifficultyTier.Normal).Multiplier, 1e-4f);

            // 倍率范围
            Assert.AreEqual(1.2f, DifficultyCalculator.Evaluate(edited, expected * 9f, position, DifficultyTier.Normal).Multiplier, 1e-6f);
            Assert.AreEqual(0.9f, DifficultyCalculator.Evaluate(edited, 0f, position, DifficultyTier.Normal).Multiplier, 1e-6f);

            // 高难倍率与基准预算
            RoomDifficulty hard = DifficultyCalculator.Evaluate(edited, expected, position, DifficultyTier.Hard);
            Assert.AreEqual(2f, hard.Multiplier, 1e-6f);
            Assert.AreEqual(60f, hard.Budget, 1e-4f);

            // Boss 的跟随系数
            float bossExpected = edited.FindLayer(1).Boss.ExpectedPower;
            Assert.AreEqual(1.1f, DifficultyCalculator.Evaluate(edited, bossExpected * 1.5f, RoomPosition.Boss(1), DifficultyTier.Normal).Multiplier, 1e-4f);
        }

        [Test]
        public void 高难档是基准的固定倍数_不随战力变化()
        {
            DifficultyConfig config = Real();
            for (int room = 1; room <= 6; room++)
            {
                RoomPosition position = RoomPosition.Combat(1, room);
                float baseBudget = config.FindLayer(1).Rooms[room - 1].BaseBudget;
                foreach (float power in new[] { 1f, 150f, 5000f })
                {
                    RoomDifficulty hard = DifficultyCalculator.Evaluate(config, power, position, DifficultyTier.Hard);
                    RoomDifficulty normal = DifficultyCalculator.Evaluate(config, power, position, DifficultyTier.Normal);

                    Assert.AreEqual(1.6f, hard.Multiplier, 1e-6f);
                    Assert.AreEqual(baseBudget * 1.6f, hard.Budget, 1e-3f);

                    // 高难房间总是明显高于同位置的普通房间,哪怕普通房间已经调到上限。
                    Assert.That(hard.Budget, Is.GreaterThan(normal.Budget));
                }
            }
        }

        [Test]
        public void Boss房间同样部分跟随战力_但跟随系数低于普通房间()
        {
            DifficultyConfig config = Real();
            float bossExpected = config.FindLayer(1).Boss.ExpectedPower;
            float roomExpected = config.FindLayer(1).Rooms[5].ExpectedPower;

            RoomDifficulty boss = DifficultyCalculator.Evaluate(config, bossExpected * 1.5f, RoomPosition.Boss(1), DifficultyTier.Normal);
            RoomDifficulty room = DifficultyCalculator.Evaluate(config, roomExpected * 1.5f, RoomPosition.Combat(1, 6), DifficultyTier.Normal);

            Assert.AreEqual(1f + 0.3f * 0.5f, boss.Multiplier, 1e-4f);
            Assert.That(boss.Multiplier, Is.GreaterThan(1f));
            Assert.That(boss.Multiplier, Is.LessThan(room.Multiplier));

            RoomDifficulty weak = DifficultyCalculator.Evaluate(config, bossExpected * 0.7f, RoomPosition.Boss(1), DifficultyTier.Normal);
            Assert.AreEqual(1f - 0.3f * 0.3f, weak.Multiplier, 1e-4f);

            // Boss 的倍率同样受范围限制;Boss 房间没有预算。
            RoomDifficulty huge = DifficultyCalculator.Evaluate(config, bossExpected * 20f, RoomPosition.Boss(1), DifficultyTier.Normal);
            Assert.AreEqual(config.MaxMultiplier, huge.Multiplier, 1e-6f);
            Assert.AreEqual(0f, huge.Budget, 0f);
            Assert.IsTrue(huge.Position.IsBoss);
        }

        [Test]
        public void 难度表里没有的位置和不合法的输入报错而不是外推()
        {
            DifficultyConfig config = Real();

            Assert.Throws<ArgumentOutOfRangeException>(() => DifficultyCalculator.Evaluate(config, 100f, RoomPosition.Combat(1, 7), DifficultyTier.Normal));
            Assert.Throws<ArgumentOutOfRangeException>(() => DifficultyCalculator.Evaluate(config, 100f, RoomPosition.Combat(6, 1), DifficultyTier.Normal));
            Assert.Throws<ArgumentOutOfRangeException>(() => DifficultyCalculator.Evaluate(config, 100f, RoomPosition.Boss(6), DifficultyTier.Normal));
            Assert.Throws<ArgumentException>(() => DifficultyCalculator.EvaluateFixed(config, 100f, RoomPosition.Combat(1, 1), DifficultyTier.Hard));
            Assert.Throws<ArgumentOutOfRangeException>(() => DifficultyCalculator.Evaluate(config, -1f, RoomPosition.Combat(1, 1), DifficultyTier.Normal));
            Assert.Throws<ArgumentOutOfRangeException>(() => DifficultyCalculator.Evaluate(config, float.NaN, RoomPosition.Combat(1, 1), DifficultyTier.Hard));
            Assert.Throws<ArgumentException>(() => DifficultyCalculator.Evaluate(config, 100f, RoomPosition.Boss(1), DifficultyTier.Hard));
            Assert.Throws<ArgumentOutOfRangeException>(() => RoomPosition.Combat(0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => RoomPosition.Combat(1, 0));
        }

        [TestCase("followCoefficient", 0.0)]
        [TestCase("followCoefficient", 1.0)]
        [TestCase("bossFollowCoefficient", 0.6)]
        [TestCase("bossFollowCoefficient", 0.0)]
        [TestCase("minMultiplier", 1.2)]
        [TestCase("minMultiplier", 0.0)]
        [TestCase("maxMultiplier", 0.9)]
        [TestCase("hardMultiplier", 1.5)]
        public void 取值不合规的难度参数被校验拒绝(string field, double value)
        {
            ContentLoadResult result = LoadEdited(root => root[field] = value);

            Assert.IsFalse(result.Ok);
            bool found = false;
            foreach (ContentIssue issue in result.Issues)
            {
                if (issue.Code == ContentIssueCode.InvalidValue && issue.Table == DifficultyConfig.FileName && issue.Field == field)
                {
                    found = true;
                }
            }

            Assert.IsTrue(found, Describe(result));
        }

        [Test]
        public void 缺少难度参数文件或缺少字段时启动校验报错()
        {
            InMemoryContentSource source = TestData.EmptySource();
            source.Remove(DifficultyConfig.FileName);
            ContentLoadResult missing = ContentLoader.Load(source);
            Assert.IsFalse(missing.Ok);
            StringAssert.Contains(DifficultyConfig.FileName, Describe(missing));

            ContentLoadResult incomplete = LoadEdited(root => root.Remove("hardMultiplier"));
            Assert.IsFalse(incomplete.Ok);
            StringAssert.Contains("hardMultiplier", Describe(incomplete));
        }
    }
}
