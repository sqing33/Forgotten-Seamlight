using System.Collections.Generic;
using Newtonsoft.Json;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Run;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Run
{
    /// <summary>
    /// WP-07:武器定义从 4 把扩到 8 把、新增传说品质之后,旧存档里的两把起始武器(铁刃+步枪)仍能读回并恢复。
    /// </summary>
    public class WP07SaveCompatibilityTests
    {
        private ContentDatabase _content;

        [OneTimeSetUp]
        public void LoadContent()
        {
            var source = TestData.RealSource();
            _content = ContentLoader.Load(source).ThrowIfInvalid().Database;
            var issues = new List<ContentIssue>();
            _content.Enemies.Load(ContentJson.Parse(source.ReadText("crossing/enemies.json")), ContentJson.CreateSerializer(), issues);
            Assert.IsEmpty(issues);
        }

        [Test]
        public void 旧存档里的铁刃与步枪快照_在八把武器与传说品质上线后仍可恢复()
        {
            RunState started = RunState.StartCrossing(_content, 20261218UL, RunFixtures.EmptyBuild(_content).Build);
            _content.Build.Weapons.Qualities.Get(Rarity.Common);
            Assert.AreEqual("weapon.iron_blade", started.Build.Weapons.Slots[0].Def.Id);
            Assert.AreEqual("weapon.rifle", started.Build.Weapons.Slots[1].Def.Id);
            var gun = started.Build.Weapons.Slots[1];
            Assert.IsTrue(gun.Gun.Magazine.TryFire());
            Assert.IsTrue(gun.Gun.Magazine.TryFire());
            Assert.IsTrue(gun.Gun.Magazine.TryReload());

            CrossingCheckpoint captured = CrossingCheckpoint.Capture(started, "wp07-old-save");
            string json = JsonConvert.SerializeObject(captured);
            // 旧存档里只会有原本的武器字段,没有 WP-07 新增的武器/品质专有字段。
            StringAssert.Contains("\"DefId\":\"weapon.iron_blade\"", json);
            StringAssert.Contains("\"DefId\":\"weapon.rifle\"", json);
            StringAssert.Contains("\"MagazineRemaining\":", json);
            StringAssert.DoesNotContain("Rune", json);
            StringAssert.DoesNotContain("Charge", json);

            var decoded = JsonConvert.DeserializeObject<CrossingCheckpoint>(json);
            Assert.IsNotNull(decoded);
            RunState restored = decoded.Restore(_content, RunFixtures.EmptyBuild(_content).Build);
            Assert.AreEqual(2, restored.Build.Weapons.Count);
            Assert.AreEqual("weapon.iron_blade", restored.Build.Weapons.Slots[0].Def.Id);
            Assert.AreEqual("weapon.rifle", restored.Build.Weapons.Slots[1].Def.Id);
            Assert.AreEqual(Rarity.Common, restored.Build.Weapons.Slots[0].Quality);
            Assert.AreEqual(Rarity.Common, restored.Build.Weapons.Slots[1].Quality);
            Assert.AreEqual(gun.Gun.Magazine.Remaining, restored.Build.Weapons.Slots[1].Gun.Magazine.Remaining);
            Assert.Greater(restored.Build.Weapons.Slots[1].Gun.Magazine.ReloadRemaining, 0f);
        }

        [Test]
        public void 新武器与武器技能冷却快照_可捕获并恢复()
        {
            RunState started = RunState.StartCrossing(_content, 20261219UL, RunFixtures.EmptyBuild(_content).Build);
            WeaponInstance club = started.Build.Weapons.Create(_content.Weapons.Get("weapon.oak_club"), Rarity.Common);
            Assert.IsNotNull(started.Build.Weapons.Replace(started.Build.Weapons.Slots[0], club));
            WeaponInstance staff = started.Build.Weapons.Create(_content.Weapons.Get("weapon.ember_staff"), Rarity.Common);
            Assert.IsNotNull(started.Build.Weapons.Replace(started.Build.Weapons.Slots[1], staff));
            Assert.IsTrue(staff.Gun.Magazine.TryFire());
            Assert.IsTrue(staff.Gun.Magazine.TryReload());
            staff.Gun.Magazine.Tick(0.5f);
            float reloadRemaining = staff.Gun.Magazine.ReloadRemaining;
            Assert.Greater(reloadRemaining, 0f);
            started.Build.LeaveRoom(); // 离开房间后掉落的旧武器与它们的冷却键不再保留。

            CrossingCheckpoint captured = CrossingCheckpoint.Capture(started, "wp07-new-weapons");
            string json = JsonConvert.SerializeObject(captured);
            StringAssert.Contains("\"DefId\":\"weapon.oak_club\"", json);
            StringAssert.Contains("\"DefId\":\"weapon.ember_staff\"", json);
            var decoded = JsonConvert.DeserializeObject<CrossingCheckpoint>(json);
            RunState restored = decoded.Restore(_content, RunFixtures.EmptyBuild(_content).Build);
            Assert.AreEqual("weapon.oak_club", restored.Build.Weapons.Slots[0].Def.Id);
            Assert.AreEqual("weapon.ember_staff", restored.Build.Weapons.Slots[1].Def.Id);
            Assert.AreEqual(WeaponCategory.Melee, restored.Build.Weapons.Slots[0].Def.Category);
            Assert.AreEqual(WeaponCategory.Casting, restored.Build.Weapons.Slots[1].Def.Category);
            Assert.IsNotNull(restored.Build.Weapons.Slots[1].Gun);
            Assert.AreEqual(staff.Gun.Magazine.Remaining, restored.Build.Weapons.Slots[1].Gun.Magazine.Remaining);
            Assert.AreEqual(reloadRemaining, restored.Build.Weapons.Slots[1].Gun.Magazine.ReloadRemaining, 1e-3f);

            // 新武器也能作为携带武器触发冷却键并恢复。
            Assert.IsTrue(restored.Build.Weapons.SwitchTo(1));
            restored.Build.Tick(restored.Build.Weapons.SwapDuration + 0.01f);
            Assert.IsTrue(restored.Build.Weapons.TryUseSkill());
            Assert.IsFalse(restored.Build.Weapons.Slots[1].SkillCooldown.IsReady);
        }
    }
}
