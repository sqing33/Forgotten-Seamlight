using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Tests.Difficulty;

namespace Shards.Core.Tests.Enemies
{
    /// <summary>
    /// 任务 9.4(数据部分):出手令牌的数量来自 difficulty.json 的 enemyRules。
    /// 同时出手的总上限与"视野外近战"的更小令牌池都在数据里,启动校验保证它们说得通。
    /// </summary>
    public class EnemyTokenConfigTests
    {
        private static EnemyRulesConfig Rules()
        {
            return TestData.RealContent().Database.Difficulty.EnemyRules;
        }

        [Test]
        public void 出手令牌的上限来自数据表_视野外的池更小()
        {
            EnemyRulesConfig rules = Rules();
            Assert.That(rules.SimultaneousAttacks, Is.GreaterThanOrEqualTo(1));
            Assert.That(rules.OffscreenMeleeAttacks, Is.GreaterThanOrEqualTo(1));
            Assert.That(rules.OffscreenMeleeAttacks, Is.LessThan(rules.SimultaneousAttacks),
                "视野外的近战令牌池必须严格小于同时出手的总数(design.md D11)。");
        }

        [Test]
        public void 视野外的令牌池大于总数时被启动校验拒绝()
        {
            ContentLoadResult result = EncounterTestData.LoadWithDifficulty(root =>
            {
                root["enemyRules"]["simultaneousAttacks"] = 1;
                root["enemyRules"]["offscreenMeleeAttacks"] = 2;
            });

            Assert.IsFalse(result.Ok);
            Assert.IsTrue(
                EncounterTestData.HasInvalid(result, null, "enemyRules.offscreenMeleeAttacks"),
                EncounterTestData.Describe(result));
        }

        [Test]
        public void 为零的出手上限被启动校验拒绝()
        {
            ContentLoadResult result = EncounterTestData.LoadWithDifficulty(root => root["enemyRules"]["simultaneousAttacks"] = 0);

            Assert.IsFalse(result.Ok);
            Assert.IsTrue(
                EncounterTestData.HasInvalid(result, null, "enemyRules.simultaneousAttacks"),
                EncounterTestData.Describe(result));
        }
    }
}
