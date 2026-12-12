using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Events;
using Shards.Core.Stats;

namespace Shards.Core.Tests.Stats
{
    /// <summary>任务 2.1:D10 的属性、带来源的修正器与战斗事件总线。</summary>
    public class StatsAndEventsTests
    {
        private const string Power = "power";

        private sealed class Ping
        {
            public int Value;
        }

        private sealed class Pong
        {
        }

        [Test]
        public void 叠加顺序_先加算后乘算_与添加先后无关()
        {
            var addFirst = new StatSheet();
            addFirst.SetBase(Power, 10f);
            addFirst.Add(Power, ModifierKind.Add, 5f, "加成");
            addFirst.Add(Power, ModifierKind.Multiply, 2f, "模组");

            var multiplyFirst = new StatSheet();
            multiplyFirst.SetBase(Power, 10f);
            multiplyFirst.Add(Power, ModifierKind.Multiply, 2f, "模组");
            multiplyFirst.Add(Power, ModifierKind.Add, 5f, "加成");

            // (10 + 5) × 2,而不是 10 × 2 + 5。
            Assert.AreEqual(30f, addFirst.Get(Power), 1e-5f);
            Assert.AreEqual(30f, multiplyFirst.Get(Power), 1e-5f);
        }

        [Test]
        public void 叠加顺序_多条加算相加_多条乘算相乘()
        {
            var sheet = new StatSheet();
            sheet.SetBase(Power, 100f);
            sheet.Add(Power, ModifierKind.Add, 20f, "a");
            sheet.Add(Power, ModifierKind.Add, -10f, "b");
            sheet.Add(Power, ModifierKind.Multiply, 1.5f, "c");
            sheet.Add(Power, ModifierKind.Multiply, 0.5f, "d");

            Assert.AreEqual((100f + 20f - 10f) * 1.5f * 0.5f, sheet.Get(Power), 1e-4f);
            Assert.AreEqual(100f, sheet.GetBase(Power), 1e-5f, "修正器不改变基础值");
        }

        [Test]
        public void 没有设置基础值时_倍率类属性为一_其余为零()
        {
            var sheet = new StatSheet();
            Assert.AreEqual(1f, sheet.Get(StatIds.DamageDealt), 1e-6f);
            Assert.AreEqual(1f, sheet.Get(StatIds.DamageTaken), 1e-6f);
            Assert.AreEqual(0f, sheet.Get(StatIds.CritChance), 1e-6f);
            Assert.AreEqual(0f, sheet.Get("某个物品自己的属性"), 1e-6f);
        }

        [Test]
        public void 撤销来源后数值恢复()
        {
            var sheet = new StatSheet();
            sheet.SetBase(StatIds.MoveSpeed, 6f);
            object relic = new object();
            object resonance = new object();
            sheet.Add(StatIds.MoveSpeed, ModifierKind.Multiply, 1.2f, relic);
            sheet.Add(StatIds.DamageDealt, ModifierKind.Add, 0.3f, relic);
            sheet.Add(StatIds.MoveSpeed, ModifierKind.Add, 1f, resonance);

            Assert.AreEqual((6f + 1f) * 1.2f, sheet.Get(StatIds.MoveSpeed), 1e-5f);
            Assert.AreEqual(1.3f, sheet.Get(StatIds.DamageDealt), 1e-5f);

            Assert.AreEqual(2, sheet.RemoveSource(relic), "这个来源的两条修正器都被移除");

            Assert.AreEqual(7f, sheet.Get(StatIds.MoveSpeed), 1e-5f, "另一个来源的修正器还在");
            Assert.AreEqual(1f, sheet.Get(StatIds.DamageDealt), 1e-5f);

            Assert.AreEqual(1, sheet.RemoveSource(resonance));
            Assert.AreEqual(6f, sheet.Get(StatIds.MoveSpeed), 1e-5f, "全部撤销后回到基础值");
            Assert.AreEqual(0, sheet.RemoveSource(relic), "重复撤销没有副作用");
        }

        [Test]
        public void 武器层的修正器只影响这把武器_角色层的对所有武器生效()
        {
            var character = new StatSheet();
            var sword = new StatSheet(character);
            var gun = new StatSheet(character);

            character.Add(StatIds.DamageDealt, ModifierKind.Multiply, 1.5f, "加成:普攻伤害");
            sword.Add(StatIds.DamageDealt, ModifierKind.Add, 0.2f, "模组:装在剑上");

            Assert.AreEqual((1f + 0.2f) * 1.5f, sword.Get(StatIds.DamageDealt), 1e-5f);
            Assert.AreEqual(1.5f, gun.Get(StatIds.DamageDealt), 1e-5f, "枪不带剑上模组的效果");
            Assert.AreEqual(1.5f, character.Get(StatIds.DamageDealt), 1e-5f);

            character.SetBase(StatIds.CritChance, 0.1f);
            Assert.AreEqual(0.1f, gun.Get(StatIds.CritChance), 1e-6f, "没有自己的基础值时沿用角色的");
            gun.SetBase(StatIds.CritChance, 0.25f);
            Assert.AreEqual(0.25f, gun.Get(StatIds.CritChance), 1e-6f);
        }

        [Test]
        public void 属性变化时发出通知()
        {
            var sheet = new StatSheet();
            var changed = new List<string>();
            sheet.Changed += changed.Add;

            sheet.SetBase(Power, 1f);
            StatModifier modifier = sheet.Add(Power, ModifierKind.Add, 1f, "x");
            sheet.Remove(modifier);

            CollectionAssert.AreEqual(new[] { Power, Power, Power }, changed);
            Assert.IsNull(modifier.Owner);
            Assert.IsFalse(sheet.Remove(modifier));
        }

        [Test]
        public void 事件按优先级和订阅先后送达_只送给订阅了该类型的处理方法()
        {
            var bus = new CombatEventBus();
            var order = new List<string>();
            bus.Subscribe<Ping>(e => order.Add("普通-先"));
            bus.Subscribe<Ping>(e => order.Add("靠后"), null, 10);
            bus.Subscribe<Ping>(e => order.Add("靠前"), null, -10);
            bus.Subscribe<Ping>(e => order.Add("普通-后"));
            bus.Subscribe<Pong>(e => order.Add("不该出现"));

            bus.Publish(new Ping());

            CollectionAssert.AreEqual(new[] { "靠前", "普通-先", "普通-后", "靠后" }, order);
        }

        [Test]
        public void 订阅者可以依次修改事件对象()
        {
            var bus = new CombatEventBus();
            bus.Subscribe<Ping>(e => e.Value += 5);
            bus.Subscribe<Ping>(e => e.Value *= 2);

            var ping = new Ping { Value = 1 };
            bus.Publish(ping);

            Assert.AreEqual(12, ping.Value);
        }

        [Test]
        public void 订阅随来源撤销()
        {
            var bus = new CombatEventBus();
            object mod = new object();
            object relic = new object();
            int fromMod = 0;
            int fromRelic = 0;
            bus.Subscribe<Ping>(e => fromMod++, mod);
            bus.Subscribe<Pong>(e => fromMod++, mod);
            bus.Subscribe<Ping>(e => fromRelic++, relic);

            bus.Publish(new Ping());
            bus.Publish(new Pong());
            Assert.AreEqual(2, fromMod);
            Assert.AreEqual(1, fromRelic);

            Assert.AreEqual(2, bus.UnsubscribeSource(mod), "卸下模组:它的两个订阅一并取消");

            bus.Publish(new Ping());
            bus.Publish(new Pong());
            Assert.AreEqual(2, fromMod, "来源撤销后不再收到事件");
            Assert.AreEqual(2, fromRelic, "其他来源不受影响");
            Assert.AreEqual(1, bus.SubscriberCount<Ping>());
            Assert.AreEqual(0, bus.SubscriberCount<Pong>());
        }

        [Test]
        public void 处理过程中取消的订阅不再被调用_新增的订阅下次才生效()
        {
            var bus = new CombatEventBus();
            var order = new List<string>();
            EventSubscription second = null;
            bus.Subscribe<Ping>(e =>
            {
                order.Add("第一个");
                bus.Unsubscribe(second);
                bus.Subscribe<Ping>(x => order.Add("新增的"));
            });
            second = bus.Subscribe<Ping>(e => order.Add("第二个"));

            bus.Publish(new Ping());
            CollectionAssert.AreEqual(new[] { "第一个" }, order);

            order.Clear();
            bus.Publish(new Ping());
            CollectionAssert.AreEqual(new[] { "第一个", "新增的" }, order);
        }

        [Test]
        public void 生效范围撤销时_修正器和订阅一并撤销()
        {
            var bus = new CombatEventBus();
            var character = new StatSheet();
            var weapon = new StatSheet(character);
            int hits = 0;

            var scope = new EffectScope("遗物:顺风符", bus);
            scope.AddModifier(character, StatIds.MoveSpeed, ModifierKind.Add, 2f);
            scope.AddModifier(weapon, StatIds.DamageDealt, ModifierKind.Multiply, 1.25f);
            scope.Subscribe<Ping>(e => hits++);

            bus.Publish(new Ping());
            Assert.AreEqual(1, hits);
            Assert.AreEqual(2f, character.Get(StatIds.MoveSpeed), 1e-6f);
            Assert.AreEqual(1.25f, weapon.Get(StatIds.DamageDealt), 1e-6f);

            scope.Revoke();
            scope.Revoke();

            bus.Publish(new Ping());
            Assert.AreEqual(1, hits, "订阅随来源撤销");
            Assert.AreEqual(0f, character.Get(StatIds.MoveSpeed), 1e-6f, "修正器随来源撤销");
            Assert.AreEqual(1f, weapon.Get(StatIds.DamageDealt), 1e-6f);
            Assert.IsTrue(scope.IsRevoked);
            Assert.Throws<System.InvalidOperationException>(() => scope.AddModifier(character, StatIds.MoveSpeed, ModifierKind.Add, 1f));
        }
    }
}
