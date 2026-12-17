using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Rooms;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class PlanLayoutTests : SimulatedInputTestBase
    {
        [UnityTest]
        public IEnumerator CrossingPreflight_RejectsMissingRoomBeforeOfferingEntryAndLeavesSingleLayerAlone()
        {
            var single = Bootstrap.Combat.Content;
            Assert.That(single.Worlds.Contains("world.ink"), Is.False);
            Assert.That(single.Enemies.Contains("enemy.ink_shadow"), Is.False);
            var two = Shards.Game.Combat.GameContent.LoadCrossing(Shards.Game.Combat.GameContent.DefaultDataDirectory).Database;
            Assert.That(two.Worlds.Get("world.ink").Allows(Shards.Core.Difficulty.ViewMode.TopDown2D), Is.False);
            Assert.That(two.Enemies.Get("enemy.boss.ink_tide").IsBoss, Is.True);
            var ex = Assert.Throws<System.InvalidOperationException>(() => Bootstrap.Layouts.BindCrossing(two, Bootstrap.RoomTemplates));
            Assert.That(ex.Message, Does.Contain("pastoral.td2d.start.yard"));
            Assert.That(single.Enemies.Contains("enemy.boss.ink_tide"), Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AllRegisteredPlansHaveLayouts()
        {
            var plans = Bootstrap.Combat.Content.RoomTemplates.Items;
            Assert.That(plans.Count, Is.EqualTo(36));
            var ids = new HashSet<string>();
            foreach (var p in plans)
            {
                var template = Bootstrap.Layouts.Resolve(p.Id, p.Functions.First());
                Assert.That(ids.Add(template.Id), Is.True, p.Id);
                foreach (var function in p.Functions)
                    Assert.That(Bootstrap.Layouts.Resolve(p.Id, function), Is.SameAs(template));
                using (var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms }))
                {
                    Assert.That(room.World, Is.EqualTo(p.World));
                    Assert.That(room.ViewMode, Is.EqualTo(PlanLayouts.Mode(p.ViewMode)));
                    Assert.That(RoomValidator.Validate(room, Bootstrap.Tuning.Rooms), Is.Empty, p.Id);
                    Assert.That(room.Exits.Count, Is.GreaterThanOrEqualTo(room.Function == RoomFunction.Combat ? 3 : 1));
                }
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator MissingDuplicateWrongModeOrWrongFunctionRejectsStartup()
        {
            const string id = "room.pastoral.shoulder.a";
            foreach (var pair in new[] { ("", "未绑定"), ("shoulder.b", "重复绑定"), ("first.a", "档位不匹配"), ("rest", "功能不匹配") })
            {
                var map = PlanLayouts.Bindings();
                if (pair.Item1.Length == 0) map.Remove(id);
                else map[id] = map["room.pastoral." + pair.Item1];
                var error = Assert.Throws<ContentValidationException>(() => new PlanLayouts(Bootstrap.Combat.Content, Bootstrap.RoomTemplates, map));
                Assert.That(error.Message, Does.Contain(id).And.Contain(pair.Item2));
            }
            yield return null;
        }
    }
}
