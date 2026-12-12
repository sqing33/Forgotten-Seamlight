using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Enemies;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 9.4:出手令牌管理器——同一时刻出手的敌人有上限,越肩与第一人称下视野外近战另有更小的令牌池。
    /// 对应 enemies 规格"同时进攻的数量上限"。
    /// </summary>
    public sealed class EnemyActionTokenTests : EnemyTestBase
    {
        private float Floor => Arena.FloorHeight;

        /// <summary>
        /// 任务 9.4 的验收:八个追击者包围玩家,任一时刻处于起手或攻击状态的敌人数量不超过上限。
        /// 令牌上限读自 difficulty.json 的 enemyRules.simultaneousAttacks。
        /// </summary>
        [UnityTest]
        public IEnumerator EightChasersSurroundingThePlayer_NeverMoreThanTheCapAttackAtOnce()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Floor);
            yield return WaitUntilGrounded();
            MakePlayerInvincible();

            var cap = Enemies.Tokens.Cap;
            var dataCap = Combat.Content.Difficulty.EnemyRules.SimultaneousAttacks;
            Assert.That(cap, Is.EqualTo(dataCap), "令牌上限来自数据。");

            var begins = 0;
            for (var i = 0; i < 8; i++)
            {
                var direction = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                var position = Player.Position + direction * 3.2f;
                var enemy = Enemies.Spawn("enemy.chaser", new Vector3(position.x, Floor, position.z));
                enemy.AttackBegan += (_, __) => begins++;
            }

            var peak = 0;
            var frames = 0;
            var until = Time.time + 8f;
            while (Time.time < until)
            {
                var committed = Enemies.Enemies.Count(enemy => enemy != null && enemy.IsCommitted);
                peak = Mathf.Max(peak, committed);
                Assert.That(committed, Is.LessThanOrEqualTo(cap),
                    $"第 {frames} 帧有 {committed} 个敌人同时处于起手或攻击,超过上限 {cap}。");
                frames++;
                yield return null;
            }

            Assert.That(frames, Is.GreaterThan(300), "前提:观察了足够多帧。");
            Assert.That(begins, Is.GreaterThanOrEqualTo(2), "前提:八个追击者确实轮流出手了。");
            Assert.That(peak, Is.GreaterThanOrEqualTo(1), "上限没有被浪费:至少有一个敌人出手。");
            Assert.That(Enemies.Tokens.PeakActive, Is.LessThanOrEqualTo(cap));
        }

        /// <summary>任务 9.4:视野外近战的令牌池比同时出手的总数更小,并且各自的上限都成立。</summary>
        [UnityTest]
        public IEnumerator OffscreenMeleeAttackers_UseTheSmallerPool()
        {
            yield return null;
            var tokens = Enemies.Tokens;
            var data = Combat.Content.Difficulty.EnemyRules;
            Assert.That(tokens.Cap, Is.EqualTo(data.SimultaneousAttacks));
            Assert.That(tokens.OffscreenCap, Is.EqualTo(data.OffscreenMeleeAttacks));
            Assert.That(tokens.OffscreenCap, Is.LessThan(tokens.Cap), "视野外的近战令牌池更小。");

            // 全部按"视野外近战"申请:只有更小的那个池的上限能拿到。
            var holders = Enumerable.Range(0, tokens.Cap + 2).Select(index => (object)index).ToArray();
            var offscreenGranted = holders.Count(holder => tokens.TryAcquire(holder, true));
            Assert.That(offscreenGranted, Is.EqualTo(tokens.OffscreenCap));
            Assert.That(tokens.OffscreenActiveCount, Is.EqualTo(tokens.OffscreenCap));
            Assert.That(tokens.ActiveCount, Is.EqualTo(tokens.OffscreenCap));

            // 换成普通的申请:总数才是上限。已经拿着的先还回去。
            tokens.Reset();
            var total = holders.Count(holder => tokens.TryAcquire(holder, false));
            Assert.That(total, Is.EqualTo(tokens.Cap));
            Assert.That(tokens.OffscreenActiveCount, Is.Zero);

            // 把令牌还掉之后可以再次申请。
            foreach (var holder in holders)
            {
                tokens.Release(holder);
            }

            Assert.That(tokens.ActiveCount, Is.Zero);
            Assert.That(tokens.TryAcquire(holders[0], true), Is.True);
            tokens.Reset();
        }
    }
}
