using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Enemies;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;
using RoomFunction = Shards.Game.Rooms.RoomFunction;

namespace Shards.Tests
{
    /// <summary>赛博朋克专属布局与机关数据的验收:数据校验、导航校验、类别数量、机关布置合法性。</summary>
    public sealed class CyberpunkLayoutTests : GameplayTestBase
    {
        [UnityTest]
        public IEnumerator EveryCyberLayoutPassesDataAndNavigationValidation()
        {
            var issues = new List<ContentIssue>();
            var source = CyberpunkContent.LoadTemplates(Bootstrap.Tuning.Rooms, issues);
            Assert.That(issues, Is.Empty, () => string.Join("\n", ToStrings(issues)));
            Assert.That(source.Templates.Count, Is.GreaterThanOrEqualTo(4));

            var combatPerCategory = new Dictionary<(string World, ViewModeId Mode), int>();
            var index = 0;
            foreach (var template in source.Templates)
            {
                Assert.That(template.World, Is.EqualTo(CyberpunkContent.WorldId));
                if (template.Function == RoomFunction.Combat)
                {
                    var key = (template.World, template.ViewMode);
                    combatPerCategory.TryGetValue(key, out var count);
                    combatPerCategory[key] = count + 1;
                }

                var room = template.Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms,
                    Origin = Vector3.right * (400f + 100f * index),
                });
                index++;
                try
                {
                    var roomIssues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(roomIssues, Is.Empty, () => template.Id + ":\n  " + string.Join("\n  ", ToStrings(roomIssues)));
                }
                finally
                {
                    room.Dispose();
                }
            }

            Assert.That(combatPerCategory[(CyberpunkContent.WorldId, ViewModeId.OverTheShoulder)], Is.GreaterThanOrEqualTo(2));
            Assert.That(combatPerCategory[(CyberpunkContent.WorldId, ViewModeId.FirstPerson)], Is.GreaterThanOrEqualTo(2));
            yield break;
        }

        [UnityTest]
        public IEnumerator DeviceSpecsStayInsideArenaAndOffSolidGeometry()
        {
            var issues = new List<ContentIssue>();
            var source = CyberpunkContent.LoadTemplates(Bootstrap.Tuning.Rooms, issues);
            Assert.That(issues, Is.Empty);
            foreach (var template in source.Templates)
            {
                var layout = ((LayoutRoomTemplate)template).Layout;
                var specs = CyberpunkContent.ScaleDeviceSpecs(CyberpunkContent.LoadDeviceSpecs(template.Id), layout.ScaleFactor);
                Assert.That(specs.Count, Is.GreaterThan(0), template.Id + " 没有机关布置");
                var halfX = layout.Arena.Size.x * 0.5f;
                var halfZ = layout.Arena.Size.y * 0.5f;
                var breakers = 0;
                var shutters = 0;
                var turrets = 0;
                var zones = new HashSet<string>();
                foreach (var spec in specs)
                {
                    Assert.That(System.Math.Abs(spec.Position.x), Is.LessThanOrEqualTo(halfX - 0.2f), template.Id + " " + spec.Kind + " 越出场地 x");
                    Assert.That(System.Math.Abs(spec.Position.z), Is.LessThanOrEqualTo(halfZ - 0.2f), template.Id + " " + spec.Kind + " 越出场地 z");
                    Assert.That(spec.Position.y, Is.GreaterThanOrEqualTo(0f));
                    zones.Add(spec.Zone);
                    switch (spec.Kind)
                    {
                        case "breaker": breakers++; Assert.That(spec.Position.y, Is.EqualTo(0f)); break;
                        case "shutter": shutters++; break;
                        case "turret": turrets++; Assert.That(spec.Position.y, Is.EqualTo(0f)); break;
                        default: Assert.Fail(template.Id + " 未知机关类型 " + spec.Kind); break;
                    }

                    // 落地机关的中心不得落在墙或掩体的 footprint 里(平台上的闸门用 y 区分,跳过)。
                    if (spec.Position.y < 0.5f && spec.Kind != "shutter")
                    {
                        foreach (var box in ConcatSolid(layout))
                        {
                            var inside = System.Math.Abs(spec.Position.x - box.Center.x) < box.Size.x * 0.5f
                                && System.Math.Abs(spec.Position.z - box.Center.y) < box.Size.y * 0.5f;
                            Assert.That(inside, Is.False, $"{template.Id} {spec.Kind} ({spec.Position}) 埋在实体几何里");
                        }
                    }
                }

                Assert.That(breakers, Is.GreaterThanOrEqualTo(1), template.Id + " 没有电闸");
                Assert.That(shutters, Is.GreaterThanOrEqualTo(1), template.Id + " 没有闸门");
                Assert.That(turrets, Is.GreaterThanOrEqualTo(2), template.Id + " 炮塔太少");
                foreach (var spec in specs)
                {
                    if (spec.Kind != "breaker") continue;
                    var linked = false;
                    foreach (var other in specs)
                    {
                        if (other.Kind != "breaker" && other.Zone == spec.Zone) linked = true;
                    }

                    Assert.That(linked, Is.True, template.Id + " 电闸 zone " + spec.Zone + " 没有联动机关");
                }
            }

            yield break;
        }

        [UnityTest]
        public IEnumerator WaspDefParsesAndInjectsIntoDatabase()
        {
            var def = CyberpunkContent.LoadWaspDef();
            Assert.That(def.Id, Is.EqualTo(CyberpunkContent.WaspId));
            Assert.That(def.Attacks.Count, Is.EqualTo(2));
            Assert.That(def.Movement.Speed, Is.GreaterThan(0f));
            Assert.That(def.Worlds, Does.Contain(CyberpunkContent.WorldId));
            Assert.That(def.ViewModes, Does.Contain(ViewMode.OverShoulder));
            Assert.That(def.ViewModes, Does.Contain(ViewMode.FirstPerson));

            var pulse = def.FindAttack(OverloadWasp.PulseAttackId);
            Assert.That(pulse, Is.Not.Null);
            Assert.That(pulse.Delivery, Is.EqualTo(EnemyAttackDelivery.Area));
            Assert.That(pulse.Timeline.Windup, Is.GreaterThanOrEqualTo(0.4f), "起手不得短于预警下限");
            var stinger = def.FindAttack("stinger");
            Assert.That(stinger, Is.Not.Null);
            Assert.That(stinger.Delivery, Is.EqualTo(EnemyAttackDelivery.Projectile));
            Assert.That(stinger.Projectile, Is.Not.Null);

            var waspAlreadyPresent = Bootstrap.Combat.Content.Enemies.Contains(CyberpunkContent.WaspId);
            Assert.That(CyberpunkContent.EnsureWasp(Bootstrap.Combat.Content), Is.EqualTo(!waspAlreadyPresent));
            Assert.That(CyberpunkContent.EnsureWasp(Bootstrap.Combat.Content), Is.False);
            Assert.That(Bootstrap.Combat.Content.Enemies.Get(CyberpunkContent.WaspId).Id, Is.EqualTo(CyberpunkContent.WaspId));
            yield break;
        }

        private static IEnumerable<RoomBox> ConcatSolid(RoomLayout layout)
        {
            foreach (var wall in layout.Walls) yield return wall;
            foreach (var cover in layout.Cover) yield return cover;
        }

        private static List<string> ToStrings(List<ContentIssue> issues)
        {
            var texts = new List<string>();
            foreach (var issue in issues) texts.Add(issue.ToString());
            return texts;
        }
    }
}
