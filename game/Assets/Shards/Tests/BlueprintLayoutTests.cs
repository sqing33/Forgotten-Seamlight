using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>蓝图制图世界(world.blueprint)的数据级校验:模板、缩放、世界表、运行类别与本地化键。不搭房间。</summary>
    public sealed class BlueprintLayoutTests
    {
        private static readonly Dictionary<string, Vector2> RawSizes = new Dictionary<string, Vector2>
        {
            [BlueprintContent.MachineShopTemplateId] = new Vector2(44f, 34f),
            [BlueprintContent.AssemblyLineTemplateId] = new Vector2(46f, 30f),
            [BlueprintContent.RackAisleTemplateId] = new Vector2(42f, 36f),
        };

        private static readonly Dictionary<string, float> WallHeights = new Dictionary<string, float>
        {
            [BlueprintContent.MachineShopTemplateId] = 6.5f,
            [BlueprintContent.AssemblyLineTemplateId] = 6f,
            [BlueprintContent.RackAisleTemplateId] = 7f,
        };

        private const float ScaleFactor = 5f;

        private static JToken ReadJson(string relativePath) => ContentJson.Parse(RoomTestSupport.DataSource.ReadText(relativePath));

        [Test]
        public void Templates_AreBattleOnly_Distinct_AndBoundToBlueprintWorld()
        {
            var ids = BlueprintContent.TemplateIds;
            Assert.That(ids.Length, Is.GreaterThanOrEqualTo(2), "蓝图制图世界至少要有两个布局不同的战斗房模板");
            Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length), "模板 id 不能重复");
            Assert.That(ids, Is.EquivalentTo(new[]
            {
                BlueprintContent.MachineShopTemplateId,
                BlueprintContent.AssemblyLineTemplateId,
                BlueprintContent.RackAisleTemplateId,
            }), "车间、装配线平台、仓库货架巷道三类布局都要在列");

            var signatures = new List<string>();
            foreach (var id in ids)
            {
                var layout = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.Id, Is.EqualTo(id));
                Assert.That(layout.World, Is.EqualTo(BlueprintContent.WorldId), id + " 必须属于蓝图制图世界");
                Assert.That(layout.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder), id + " 只做越肩战斗房");
                Assert.That(layout.Function, Is.EqualTo(RoomFunction.Combat), id + " 只做战斗房,不新增首领房或起始房");
                Assert.That(layout.Arena.Size, Is.EqualTo(RawSizes[id]), id + " 的布局 JSON 应写未放大的基础尺寸");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(WallHeights[id]).Within(0.001f), id + " 的墙高");
                signatures.Add(Signature(layout));
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(8), id + " 战斗房应满足掩体下限");
                Assert.That(layout.Platforms.Count, Is.GreaterThanOrEqualTo(1), id + " 战斗房至少有一座可达平台");
            }

            for (var i = 0; i < signatures.Count; i++)
            {
                for (var j = i + 1; j < signatures.Count; j++)
                {
                    Assert.That(signatures[i], Is.Not.EqualTo(signatures[j]), "两张蓝图战斗房的战术布局不能相同");
                }
            }

            var index = (JArray)ReadJson("rooms/index.json")["templates"];
            var indexIds = index.Select(token => (string)token).ToList();
            foreach (var id in ids)
            {
                Assert.That(indexIds, Contains.Item(id), id + " 应在 rooms/index.json 里登记");
            }

            var templates = (JArray)ReadJson("room_templates.json");
            var planned = templates.Where(entry => (string)entry["world"] == BlueprintContent.WorldId).ToList();
            Assert.That(planned.Count, Is.EqualTo(3), "room_templates.json 应登记三条蓝图战斗房");
            foreach (var entry in planned)
            {
                Assert.That((string)entry["viewMode"], Is.EqualTo("overShoulder"));
                Assert.That(entry["functions"].Select(token => (string)token), Is.EqualTo(new[] { "combat", "elite", "hard" }),
                    entry + " 只作战斗/精英/困难三类战斗门");
                Assert.That((string)entry["nameKey"], Is.Not.Null.And.Not.Empty);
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
        public void EveryLayout_ScaledLayoutValidates_WithExpectedSizes()
        {
            // 只校验 ×5 放大后的布局;未放大的基础布局仅作为坐标/数量 ×5 的对照,不单独过校验
            // (与模板池加载顺序一致:Apply 之后才 Validate)。
            // 核心层已取消 RoomScaleConfig 白名单,比例因子 ×5 对全部模板生效。
            var scale = new RoomScaleConfig();
            Assert.That(scale.Factor, Is.EqualTo(ScaleFactor), "核心比例因子应为 5(面积 ×25)");
            Assert.That(typeof(RoomScaleConfig).GetField("Templates"), Is.Null, "核心层已取消白名单字段");
            Assert.That(scale.FactorFor("pastoral.ots.combat.orchard"), Is.EqualTo(ScaleFactor),
                "白名单已取消,非本世界模板也按同一因子放大");
            foreach (var id in BlueprintContent.TemplateIds)
            {
                Assert.That(scale.FactorFor(id), Is.EqualTo(ScaleFactor), id + " 应按核心层统一因子放大");
            }

            foreach (var id in BlueprintContent.TemplateIds)
            {
                var raw = RoomTestSupport.LoadLayout(id);
                var scaled = RoomTestSupport.LoadLayout(id);
                var config = new RoomBuildConfig();
                var factor = RoomLayoutScale.Apply(scaled, config);
                Assert.That(factor, Is.EqualTo(ScaleFactor), id + " 应按 Factor=5 放大");
                Assert.That(scaled.ScaleFactor, Is.EqualTo(ScaleFactor));
                Assert.That(scaled.Arena.Size, Is.EqualTo(RawSizes[id] * ScaleFactor), id + " 放大后长宽各 ×5");
                Assert.That(scaled.Arena.WallHeight, Is.EqualTo(WallHeights[id]).Within(0.001f), id + " 只放长宽,墙高不变");
                Assert.That(scaled.PlayerSpawn.Position.x, Is.EqualTo(raw.PlayerSpawn.Position.x * ScaleFactor).Within(0.001f));
                Assert.That(scaled.PlayerSpawn.Position.z, Is.EqualTo(raw.PlayerSpawn.Position.z * ScaleFactor).Within(0.001f));
                Assert.That(scaled.PlayerSpawn.Position.y, Is.EqualTo(raw.PlayerSpawn.Position.y).Within(0.001f),
                    id + " 出生点水平坐标 ×5、高度不变");
                Assert.That(scaled.Doors.Count, Is.EqualTo(raw.Doors.Count), id + " 门数量不变");
                for (var i = 0; i < raw.Doors.Count; i++)
                {
                    Assert.That(scaled.Doors[i].Position.x, Is.EqualTo(raw.Doors[i].Position.x * ScaleFactor).Within(0.001f),
                        id + " 门位水平坐标 ×5");
                    Assert.That(scaled.Doors[i].Position.y, Is.EqualTo(raw.Doors[i].Position.y * ScaleFactor).Within(0.001f),
                        id + " 门位水平坐标 ×5");
                }

                // 核心层口径:战斗房按面积补中场掩体簇与中场出现点;原有掩体/出现点保持 ×5 前缀,新增部分有上限。
                Assert.That(scaled.EnemySpawns.Count, Is.GreaterThanOrEqualTo(raw.EnemySpawns.Count),
                    id + " 战斗房出现点不减少");
                Assert.That(scaled.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8),
                    id + " 核心层最多按面积补 8 个中场出现点");
                Assert.That(scaled.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count),
                    id + " 战斗房按面积补中场掩体,数量不减少");
                Assert.That(scaled.Cover.Count, Is.GreaterThan(raw.Cover.Count), id + " 放大后应实际补出中场掩体");
                for (var i = 0; i < raw.Cover.Count; i++)
                {
                    Assert.That(scaled.Cover[i].Center.x, Is.EqualTo(raw.Cover[i].Center.x * ScaleFactor).Within(0.001f),
                        id + " 原掩体水平坐标 ×5");
                    Assert.That(scaled.Cover[i].Center.y, Is.EqualTo(raw.Cover[i].Center.y * ScaleFactor).Within(0.001f));
                    Assert.That(scaled.Cover[i].Size.x, Is.EqualTo(raw.Cover[i].Size.x * ScaleFactor).Within(0.001f));
                    Assert.That(scaled.Cover[i].Size.y, Is.EqualTo(raw.Cover[i].Size.y * ScaleFactor).Within(0.001f));
                    Assert.That(scaled.Cover[i].Height, Is.EqualTo(raw.Cover[i].Height).Within(0.001f));
                }

                Assert.That(scaled.MidfieldClusters.Count, Is.GreaterThan(0), id + " 战斗房应由核心层生成按面积的中场簇");
                foreach (var cluster in scaled.MidfieldClusters)
                {
                    Assert.That(Mathf.Abs(cluster.x), Is.LessThan(scaled.Arena.Size.x * 0.5f), id + " 中场簇应在场地内");
                    Assert.That(Mathf.Abs(cluster.y), Is.LessThan(scaled.Arena.Size.y * 0.5f), id + " 中场簇应在场地内");
                    Assert.That(scaled.Cover.Any(box => Vector2.Distance(box.Center, cluster) < 7f), Is.True,
                        id + " 中场簇 " + cluster + " 周围应有核心层按面积补的掩体");
                }

                Assert.That(scaled.EnemySpawns[0].Position.x, Is.EqualTo(raw.EnemySpawns[0].Position.x * ScaleFactor).Within(0.001f));
                Assert.That(scaled.EnemySpawns[0].Position.z, Is.EqualTo(raw.EnemySpawns[0].Position.z * ScaleFactor).Within(0.001f));
                Assert.That(scaled.EnemySpawns[0].Position.y, Is.EqualTo(raw.EnemySpawns[0].Position.y).Within(0.001f),
                    id + " 出现点水平坐标 ×5、高度不变");

                var issues = RoomTestSupport.ValidateLayout(scaled, config);
                Assert.That(issues, Is.Empty, id + " 放大后布局: " + RoomTestSupport.Describe(issues));
                Assert.That(scaled.EnemySpawns.Count, Is.GreaterThanOrEqualTo(config.Rules.MinEnemySpawnsCombat));
                Assert.That(scaled.Doors.Count(door => door.Role == RoomDoorRole.Exit), Is.EqualTo(3), id + " 战斗房应有三个出口");
                Assert.That(scaled.Doors.Count(door => door.Role == RoomDoorRole.Entry), Is.EqualTo(1), id + " 战斗房应恰有一个入口");
            }
        }

        [Test]
        public void World_RunCategories_AndLocalization_AreRegisteredWithoutPlaceholders()
        {
            var worlds = (JArray)ReadJson("worlds.json");
            var blueprint = worlds.SingleOrDefault(entry => (string)entry["id"] == BlueprintContent.WorldId);
            Assert.That(blueprint, Is.Not.Null, "worlds.json 应登记 world.blueprint");
            Assert.That((string)blueprint["nameKey"], Is.EqualTo(BlueprintContent.WorldNameKey));
            Assert.That((string)blueprint["ruleNameKey"], Is.EqualTo(BlueprintContent.RuleNameKey));
            Assert.That((string)blueprint["ruleDescKey"], Is.EqualTo(BlueprintContent.RuleDescKey));
            Assert.That(blueprint["viewModes"].Select(token => (string)token), Is.EqualTo(new[] { "overShoulder" }));

            var templates = (JArray)ReadJson("room_templates.json");
            var bindings = PlanLayouts.Bindings();
            foreach (var id in new[] { "room.blueprint.combat.a", "room.blueprint.combat.b", "room.blueprint.combat.c" })
            {
                var template = templates.SingleOrDefault(entry => (string)entry["id"] == id);
                Assert.That(template, Is.Not.Null, "room_templates.json 应登记蓝图模板 " + id);
                Assert.That((string)template["world"], Is.EqualTo(BlueprintContent.WorldId));
                Assert.That((string)template["viewMode"], Is.EqualTo("overShoulder"));
                Assert.That(((JArray)template["functions"]).Select(f => (string)f), Is.EquivalentTo(new[] { "combat", "elite", "hard" }));
                Assert.That(bindings.ContainsKey(id), Is.True, "PlanLayouts 应绑定蓝图模板 " + id);
                Assert.That(BlueprintContent.TemplateIds, Does.Contain(bindings[id]), "蓝图模板应绑定到本世界专属布局");
            }

            var zh = (JObject)ReadJson("localization/zh-Hans.json");
            var keys = new[]
            {
                BlueprintContent.WorldNameKey, BlueprintContent.RuleNameKey, BlueprintContent.RuleDescKey,
                "room.blueprint.combat.a.name", "room.blueprint.combat.b.name", "room.blueprint.combat.c.name",
            };
            foreach (var key in keys)
            {
                Assert.That(zh[key], Is.Not.Null, "zh-Hans.json 缺少键 " + key);
                var text = (string)zh[key];
                Assert.That(text, Is.Not.Null.And.Not.Empty, key + " 不应为空");
                Assert.That(text, Does.Not.Contain("⟦"), key + " 不应是未翻译占位");
            }

            Assert.That((string)zh[BlueprintContent.WorldNameKey], Is.EqualTo("蓝图制图"));
            Assert.That((string)zh[BlueprintContent.RuleNameKey], Is.EqualTo("放样"));
            Assert.That((string)zh[BlueprintContent.RuleDescKey], Does.Contain("工程图"));
            Assert.That((string)zh["room.blueprint.combat.a.name"], Is.EqualTo("蓝图车间"));
            Assert.That((string)zh["room.blueprint.combat.b.name"], Is.EqualTo("装配线平台"));
            Assert.That((string)zh["room.blueprint.combat.c.name"], Is.EqualTo("货架巷道"));

            // 既有三档世界(田园/水墨/剪纸)的规则文案必须与 main 的硬编码原文一字不差。
            Assert.That((string)zh["journey.field.rule"], Is.EqualTo("田园  ·  顺风加速，逆风减速。留意风向变化。"),
                "田园规则横幅文案不应被改动");
            Assert.That((string)zh["crossing.ink"], Is.EqualTo("水墨　·　命中叠墨，双方伤害一同提高。停手可退墨。"),
                "水墨规则横幅文案不应被改动");
            Assert.That((string)zh["journey.field.rule.papercut"], Is.EqualTo("剪纸 · 分层:异层挥砍落空,远程穿层可中;找折线上的纸门近身。"),
                "剪纸规则横幅文案不应被改动");
            Assert.That((string)zh["journey.rules.tip"], Is.EqualTo("敌我都受风场影响。留意变向预告，绕到上风处，让对方逆风追击。"),
                "田园专属规则页提示不应被改动");
        }
    }
}
