using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Rooms;
using Shards.Game.Views;

namespace Shards.Tests
{
    /// <summary>敦煌内容包的数据级校验:模板、世界表、敌人表。不搭房间,不碰导航网格。</summary>
    public sealed class DunhuangLayoutTests
    {
        [Test]
        public void Pack_HasAtLeastTwoDistinctOverTheShoulderCombatTemplates()
        {
            var ids = DunhuangLayouts.CombatTemplateIds();
            Assert.That(ids.Count, Is.GreaterThanOrEqualTo(2), "每个启用视角组合至少两张战斗图");
            Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Count), "战斗图 id 不能重复");
            foreach (var template in DunhuangLayouts.Source.Templates)
            {
                Assert.That(template.World, Is.EqualTo(DunhuangContent.WorldId));
                Assert.That(template.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder));
            }
            foreach (var id in ids)
            {
                Assert.That(DunhuangLayouts.Source.Find(id).Function, Is.EqualTo(RoomFunction.Combat));
            }
        }

        [Test]
        public void EveryPackLayout_PassesDataValidation()
        {
            var config = new RoomBuildConfig();
            foreach (var template in DunhuangLayouts.Source.Templates)
            {
                var issues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(((LayoutRoomTemplate)template).Layout, config, issues);
                Assert.That(issues, Is.Empty, $"{template.Id}: " + RoomTestSupport.Describe(issues));
            }
        }

        [Test]
        public void Layouts_HaveDistinctTacticalSignatures()
        {
            // 三张图的两两结构签名必须不同:场地、墙、掩体、平台、坡道的数量与位置。
            var signatures = DunhuangLayouts.Source.Templates
                .Select(t => Signature(((LayoutRoomTemplate)t).Layout))
                .ToList();
            for (var i = 0; i < signatures.Count; i++)
            {
                for (var j = i + 1; j < signatures.Count; j++)
                {
                    Assert.That(signatures[i], Is.Not.EqualTo(signatures[j]), "两张图的战术布局不能相同");
                }
            }
        }

        private static string Signature(RoomLayout layout) => string.Join("|",
            layout.Arena.Size.ToString(),
            "walls" + layout.Walls.Count,
            "cover" + layout.Cover.Count,
            "platforms" + string.Join(",", layout.Platforms.Select(p => p.Center + "@" + p.Top)),
            "ramps" + layout.Ramps.Count,
            "spawns" + layout.EnemySpawns.Count,
            "doors" + string.Join(",", layout.Doors.Select(d => d.Position.ToString())));

        [Test]
        public void RibbonEnemy_IsDunhuangNative_AndValid()
        {
            var issues = new List<ContentIssue>();
            var data = new ContentDatabase();
            data.Enemies.Load(ContentJson.Parse(File.ReadAllText(Path.Combine(DunhuangLayouts.PackDirectory, "enemies.json"))), ContentJson.CreateSerializer(), issues);
            Assert.That(issues, Is.Empty);
            var def = data.Enemies.Get(DunhuangContent.RibbonEnemyId);
            Assert.That(def, Is.Not.Null, "内容包必须提供本世界独占敌人");
            def.Validate(new ContentIssueReporter(issues, "enemies", def.Id));
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            Assert.That(def.Worlds, Contains.Item(DunhuangContent.WorldId));
            Assert.That(def.ViewModes.Select(mode => mode.ToString()), Contains.Item("OverShoulder"));
            Assert.That(def.Attacks, Is.Not.Empty);
            Assert.That(def.Movement.Speed, Is.GreaterThan(0f));
        }

        [Test]
        public void WorldDefinition_DeclaresDunhuangKeys_AndTheEnabledView()
        {
            var world = DunhuangContent.ReadWorldDefinition();
            Assert.That(world, Is.Not.Null);
            Assert.That((string)world["nameKey"], Is.EqualTo("world.dunhuang.name"));
            Assert.That((string)world["ruleNameKey"], Is.EqualTo("world.dunhuang.rule.name"));
            Assert.That((string)world["ruleDescKey"], Is.EqualTo("world.dunhuang.rule.desc"));
            var modes = ((JArray)world["viewModes"]).Select(m => (string)m).ToList();
            Assert.That(modes, Is.EqualTo(new[] { "overShoulder" }));
        }
    }
}
