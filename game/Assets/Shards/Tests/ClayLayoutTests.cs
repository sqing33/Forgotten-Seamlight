using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 黏土世界目录与布局:每个启用视角至少两张战术布局不同的战斗图、功能模板齐备、
    /// 每张图能搭能过校验、泥团场不堵出入口与出生点。
    /// </summary>
    public sealed class ClayLayoutTests : GameplayTestBase
    {
        private static readonly string[] CombatTemplates =
        {
            "clay.ots.combat.kiln",
            "clay.ots.combat.press",
            "clay.fp.combat.workshop",
            "clay.fp.combat.shelf",
        };

        [Test]
        public void Catalog_TwoCombatPerEnabledView_FunctionsComplete_WorldOnlyClay()
        {
            var source = ClayLayouts.Source;
            foreach (var template in source.Templates)
            {
                Assert.That(template.World, Is.EqualTo("world.clay"));
            }
            int Combat(ViewModeId mode) => source.Templates.Count(t =>
                t.ViewMode == mode && t.Function == RoomFunction.Combat);
            // 本次启用越肩与第一人称两个视角,各至少两张战斗图(规格 worlds.md:每类别至少两个布局)。
            Assert.That(Combat(ViewModeId.OverTheShoulder), Is.EqualTo(2));
            Assert.That(Combat(ViewModeId.FirstPerson), Is.EqualTo(2));
            foreach (var function in new[] { RoomFunction.Start, RoomFunction.Rest, RoomFunction.Boss })
            {
                Assert.That(source.Templates.Count(t => t.Function == function), Is.EqualTo(1), $"缺少 {function} 功能模板");
            }
        }

        [Test]
        public void TacticalLayouts_AreStructurallyDifferent_NotReskins()
        {
            var kiln = ClayLayouts.Layout("clay.ots.combat.kiln");
            var press = ClayLayouts.Layout("clay.ots.combat.press");
            var workshop = ClayLayouts.Layout("clay.fp.combat.workshop");
            var shelf = ClayLayouts.Layout("clay.fp.combat.shelf");

            // 窑院:环阵,无长墙,双高台对角。
            Assert.That(kiln.Walls.Count, Is.EqualTo(0));
            Assert.That(kiln.Cover.Count, Is.GreaterThanOrEqualTo(6), "原 6 块掩体 + 按面积补的中场簇");
            Assert.That(kiln.Platforms.Count, Is.EqualTo(2));
            // 压榨廊:三条纵廊加北端压坯房,单高台。
            Assert.That(press.Walls.Count, Is.EqualTo(3));
            Assert.That(press.Cover.Count, Is.GreaterThanOrEqualTo(5));
            Assert.That(press.Platforms.Count, Is.EqualTo(1));
            // 工作台:不对称掩体阵加 L 形墙。
            Assert.That(workshop.Walls.Count, Is.EqualTo(2));
            Assert.That(workshop.Cover.Count, Is.GreaterThanOrEqualTo(6));
            // 晾架巷:三道平行架墙切出四巷。
            Assert.That(shelf.Walls.Count, Is.EqualTo(3));
            Assert.That(shelf.Cover.Count, Is.GreaterThanOrEqualTo(3));

            foreach (var layout in new[] { kiln, press, workshop, shelf })
            {
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(6), $"{layout.Id} 刷怪点不足");
                Assert.That(layout.Doors.Count(d => d.Role == RoomDoorRole.Exit), Is.GreaterThanOrEqualTo(2), $"{layout.Id} 出口不足");
            }
            // 同档两图几何签名必须不同:不是换色复制。
            Assert.That(Signature(kiln), Is.Not.EqualTo(Signature(press)));
            Assert.That(Signature(workshop), Is.Not.EqualTo(Signature(shelf)));
        }

        private static string Signature(RoomLayout layout) => string.Join("|",
            layout.Walls.Concat(layout.Cover).Concat(layout.Platforms)
                .Select(box => $"{box.Center.x:0.##},{box.Center.y:0.##}:{box.Size.x:0.##}x{box.Size.y:0.##}x{box.Height:0.##}"));

        [Test]
        public void ScaledLayouts_AllTemplates_CombatGetMidfieldClusters_NonCombatKeepRawCover()
        {
            var ids = ClayLayouts.Source.Templates.Select(template => template.Id).ToList();
            Assert.That(ids.Count, Is.EqualTo(7), "黏土世界应有 4 张战斗 + 休整 + 起始 + 首领共 7 张模板");
            foreach (var template in ClayLayouts.Source.Templates)
            {
                var raw = ClayLayouts.RawLayout(template.Id);
                var layout = ClayLayouts.Layout(template.Id);
                Assert.That(raw.ScaleFactor, Is.EqualTo(1f), template.Id + ": 磁盘布局是未放大的基础尺寸");
                Assert.That(layout.ScaleFactor, Is.EqualTo(5f), template.Id + ": 应按核心层统一比例 ×5 放大");
                Assert.That(layout.Arena.Size.x, Is.EqualTo(raw.Arena.Size.x * 5f).Within(0.01f), template.Id + ": 长 ×5");
                Assert.That(layout.Arena.Size.y, Is.EqualTo(raw.Arena.Size.y * 5f).Within(0.01f), template.Id + ": 宽 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), template.Id + ": 墙高不随水平比例放大");
                var exits = layout.Doors.Count(door => door.Role == RoomDoorRole.Exit);
                Assert.That(exits, Is.EqualTo(raw.Doors.Count(door => door.Role == RoomDoorRole.Exit)), template.Id + ": 门位数量保持不变");
                if (layout.Function == RoomFunction.Combat)
                {
                    Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), template.Id + ": 战斗房应由核心层按面积生成中场掩体簇");
                    Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count), template.Id + ": 战斗房掩体只增不减");
                    Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8),
                        template.Id + ": 战斗房出现点最多追加 8 个中场落点");
                }
                else
                {
                    Assert.That(layout.MidfieldClusters.Count, Is.Zero, template.Id + ": 非战斗房(起始/休整/首领)不应被加掩体簇");
                    Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), template.Id + ": 非战斗房掩体保持原模板数量");
                    Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), template.Id + ": 非战斗房出现点保持原模板数量");
                }
            }
        }

        [UnityTest]
        public IEnumerator EveryTemplate_Builds_Validates_AndMoundsKeepPassagesClear()
        {
            var config = Bootstrap.Tuning.Rooms;
            // 房间原点按各模板放大后的实际宽度依次错开,不写死固定间距(×5 后单间宽 120–190 m)。
            var cursorX = 100f;
            foreach (var template in ClayLayouts.Source.Templates)
            {
                var layout = ClayLayouts.Layout(template.Id);
                var layoutIssues = RoomTestSupport.ValidateLayout(layout, config);
                Assert.That(layoutIssues, Is.Empty,
                    template.Id + " ×5 布局数据校验失败:\n  " + RoomTestSupport.Describe(layoutIssues));
                var origin = Vector3.right * cursorX;
                cursorX += layout.Arena.Size.x + 40f;
                using (var room = template.Build(new RoomBuildContext
                {
                    Config = config,
                    Origin = origin,
                    Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
                }))
                {
                    var issues = RoomValidator.Validate(room, config);
                    Assert.That(issues.Count, Is.EqualTo(0),
                        $"{template.Id} 校验失败:\n  " + string.Join("\n  ", issues.Select(issue => issue.ToString())));

                    // 泥团场:战斗与首领图必有;泥团与门、出生点、奖励点、玩家出生点保持通行距离。
                    var field = room.Root.Find(ClayMoundField.FieldName);
                    Assert.That(field, Is.Not.Null, $"{template.Id} 缺泥团场");
                    var mounds = field.GetComponentsInChildren<ClayMound>(true);
                    Assert.That(mounds.Length, Is.GreaterThanOrEqualTo(3), $"{template.Id} 泥团太少");
                    foreach (var mound in mounds)
                    {
                        var position = mound.transform.position;
                        void CheckClearance(Vector3 world, float minimum, string what)
                        {
                            var flat = new Vector3(position.x, 0f, position.z);
                            var target = new Vector3(world.x, 0f, world.z);
                            Assert.That(Vector3.Distance(flat, target), Is.GreaterThanOrEqualTo(minimum),
                                $"{template.Id} 泥团堵住{what}(距离 {Vector3.Distance(flat, target):0.00} < {minimum:0.00})");
                        }
                        CheckClearance(origin + layout.PlayerSpawn.Position, 2.5f, "玩家出生点");
                        CheckClearance(origin + layout.RewardSpot, 2.0f, "奖励点");
                        foreach (var spawn in layout.EnemySpawns) CheckClearance(origin + spawn.Position, 2.0f, "敌人出生点");
                        foreach (var door in room.Doors)
                        {
                            CheckClearance(door.Position, 2.0f, "门位");
                            CheckClearance(door.StandPosition, 2.0f, "门前站立点");
                        }
                        Assert.That(mound.GetComponent<MeshCollider>(), Is.Not.Null, $"{template.Id} 泥团缺碰撞");
                    }
                }
                yield return null;
            }
            yield return null;
        }
    }
}
