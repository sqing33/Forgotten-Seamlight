using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Events;

namespace Shards.Core.Tests.Combat
{
    /// <summary>任务 2.3:统一冷却。场景出自 combat-core 规格"统一的冷却规则"。</summary>
    public class CooldownTests
    {
        private const float SkillCooldown = 6f;
        private const float Frame = 1f / 60f;

        private CombatEventBus _bus;
        private CooldownBook _book;
        private string _swordSkill;
        private string _gunSkill;

        [SetUp]
        public void SetUp()
        {
            _bus = new CombatEventBus();
            _book = new CooldownBook(null, _bus);
            _swordSkill = CooldownKeys.WeaponSkill("sword-1");
            _gunSkill = CooldownKeys.WeaponSkill("gun-1");
            _book.Register(_swordSkill, SkillCooldown);
            _book.Register(_gunSkill, 4f);
        }

        private void Advance(float seconds)
        {
            int frames = (int)System.Math.Ceiling(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                _book.Tick(Frame);
            }
        }

        [Test]
        public void 场景_冷却中不能释放_技能不释放并提示仍在冷却()
        {
            var rejected = new List<CooldownRejectedEvent>();
            _bus.Subscribe<CooldownRejectedEvent>(rejected.Add);
            int released = 0;

            // 第一次按下武器技能键:释放并进入冷却。
            if (_book.TryTrigger(_swordSkill))
            {
                released++;
            }

            Advance(1f);

            // 冷却中再按:不释放。
            if (_book.TryTrigger(_swordSkill))
            {
                released++;
            }

            Assert.AreEqual(1, released, "冷却中的动作不得被触发");
            Assert.IsFalse(_book.IsReady(_swordSkill));
            Assert.AreEqual(1, rejected.Count, "发出了供界面提示\"仍在冷却\"的事件");
            Assert.AreEqual(_swordSkill, rejected[0].Cooldown.Key);
            Assert.AreEqual(SkillCooldown - 1f, rejected[0].Remaining, 0.02f, "事件里带着剩余时间");
            Assert.AreEqual(SkillCooldown - 1f, _book.Remaining(_swordSkill), 0.02f, "被拒绝的触发不会重置冷却");
        }

        [Test]
        public void 场景_收起的武器继续冷却_切到枪等待冷却时长后切回剑技能已可用()
        {
            string held = "sword-1";
            Assert.IsTrue(_book.TryTrigger(_swordSkill), "持剑释放武器技能");

            // 切换到枪。冷却登记在角色名下,与当前手持哪一把无关。
            held = "gun-1";
            Assert.IsFalse(_book.IsReady(_swordSkill));
            Assert.IsTrue(_book.IsReady(_gunSkill), "另一把武器的技能冷却互不影响");

            // 持枪等待剑技能的冷却时长。
            Advance(SkillCooldown);

            // 切回剑:技能已经可以再次使用。
            held = "sword-1";
            Assert.AreEqual("sword-1", held);
            Assert.IsTrue(_book.IsReady(_swordSkill));
            Assert.IsTrue(_book.TryTrigger(_swordSkill));
        }

        [Test]
        public void 冷却从释放的那一刻开始计时()
        {
            Assert.IsTrue(_book.IsReady(_swordSkill));
            Assert.AreEqual(1f, _book.Get(_swordSkill).Progress, 1e-6f);

            _book.TryTrigger(_swordSkill);

            Assert.AreEqual(SkillCooldown, _book.Remaining(_swordSkill), 1e-6f, "释放的同一时刻剩余时间就是完整时长");
            Assert.AreEqual(0f, _book.Get(_swordSkill).Progress, 1e-6f);

            _book.Tick(1.5f);
            Assert.AreEqual(SkillCooldown - 1.5f, _book.Remaining(_swordSkill), 1e-5f);
            Assert.AreEqual(1.5f / SkillCooldown, _book.Get(_swordSkill).Progress, 1e-5f);
        }

        [Test]
        public void 冷却随游戏时间暂停_时间不前进时冷却不前进()
        {
            _book.TryTrigger(_swordSkill);
            _book.Tick(2f);
            float remaining = _book.Remaining(_swordSkill);

            // 暂停:游戏时间缩放为 0,每帧传进来的 dt 都是 0。
            for (int i = 0; i < 600; i++)
            {
                _book.Tick(0f);
            }

            Assert.AreEqual(remaining, _book.Remaining(_swordSkill), "暂停期间冷却不前进");

            // 恢复后继续计时。
            _book.Tick(remaining);
            Assert.IsTrue(_book.IsReady(_swordSkill));
        }

        [Test]
        public void 冷却结束时发出一次就绪事件_开始时发出开始事件()
        {
            var started = new List<CooldownStartedEvent>();
            var ready = new List<CooldownReadyEvent>();
            _bus.Subscribe<CooldownStartedEvent>(started.Add);
            _bus.Subscribe<CooldownReadyEvent>(ready.Add);

            _book.TryTrigger(_gunSkill);
            Assert.AreEqual(1, started.Count);

            Advance(3.5f);
            Assert.AreEqual(0, ready.Count);

            Advance(1f);
            Advance(1f);
            Assert.AreEqual(1, ready.Count, "就绪事件只发一次");
            Assert.AreEqual(_gunSkill, ready[0].Cooldown.Key);
        }

        [Test]
        public void 冷却时长倍率在触发时生效()
        {
            // 例如"武器技能冷却"加成把时长乘以 0.8。
            _book.TryTrigger(_swordSkill, 0.8f);
            Assert.AreEqual(SkillCooldown * 0.8f, _book.Remaining(_swordSkill), 1e-5f);
            Assert.AreEqual(SkillCooldown * 0.8f, _book.Get(_swordSkill).CurrentDuration, 1e-5f);
            Assert.AreEqual(SkillCooldown, _book.Get(_swordSkill).Duration, 1e-6f, "基础时长不变");
        }

        [Test]
        public void 一步跨过整个冷却时也能正确就绪_重新登记只改时长不打断计时()
        {
            _book.TryTrigger(_swordSkill);
            _book.Tick(100f);
            Assert.IsTrue(_book.IsReady(_swordSkill));
            Assert.AreEqual(0f, _book.Remaining(_swordSkill));

            _book.TryTrigger(_swordSkill);
            _book.Tick(1f);
            _book.Register(_swordSkill, 10f);
            Assert.AreEqual(SkillCooldown - 1f, _book.Remaining(_swordSkill), 1e-5f);
            Assert.AreEqual(10f, _book.Get(_swordSkill).Duration, 1e-6f);

            Assert.IsTrue(_book.Remove(_gunSkill));
            Assert.IsFalse(_book.Contains(_gunSkill));
            Assert.Throws<KeyNotFoundException>(() => _book.TryTrigger(_gunSkill));
        }
    }
}
