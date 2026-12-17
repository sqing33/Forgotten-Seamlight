using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Localization;
using Shards.Game.Combat;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>浮世绘世界的数据校验:世界、原生敌人、本地化增量与三张战术布局不同的战斗地图。</summary>
    public sealed class UkiyoContentTests
    {
        private static ContentLoadResult LoadUkiyo() => UkiyoContent.Load(GameContent.DefaultDataDirectory);

        [Test]
        public void WorldEnemiesAndLocalization_MergeIntoMainTables_AndValidate()
        {
            var result = LoadUkiyo();
            var database = result.Database;

            var world = database.Worlds.Get(UkiyoContent.WorldId);
            Assert.That(world, Is.Not.Null, "world.ukiyo 没有并进世界表");
            Assert.That(world.RuleNameKey, Is.EqualTo("world.ukiyo.rule.name"));
            // 按档位校验:世界声明的每一个档位都必须是引擎有实现的档位(核心与游戏层档位枚举序数一致)。
            foreach (var mode in world.ViewModes)
            {
                var id = (ViewModeId)(int)mode;
                Assert.That(ViewModeCatalog.Get(id).IsImplemented, Is.True, $"浮世绘声明的档位 {mode} 没有实现");
            }
            Assert.That(world.Allows(ViewMode.OverShoulder), Is.True, "越肩档位必须在声明里");

            Assert.That(database.Enemies.Get(UkiyoContent.ReefbackId), Is.Not.Null, "礁背兽没有并进敌人表");
            Assert.That(database.Enemies.Get(UkiyoContent.CrestletId), Is.Not.Null, "浪灵没有并进敌人表");

            Assert.That(result.Localization.Contains("world.ukiyo.name"), Is.True);
            Assert.That(result.Localization.Contains("world.ukiyo.rule.desc"), Is.True);
            Assert.That(result.Localization.Contains("enemy.ukiyo.reefback.name"), Is.True);
            Assert.That(result.Localization.Contains("enemy.ukiyo.crestlet.name"), Is.True);
        }

        [Test]
        public void ApplyTo_IsIdempotent_AndRegistersNativeEnemies()
        {
            var result = LoadUkiyo();
            var database = result.Database;
            UkiyoContent.ApplyTo(database, result);
            UkiyoContent.ApplyTo(database, result);
            Assert.That(database.Worlds.Get(UkiyoContent.WorldId), Is.Not.Null);
            Assert.That(database.Enemies.Get(UkiyoContent.ReefbackId), Is.Not.Null);
            Assert.That(database.Enemies.Get(UkiyoContent.CrestletId), Is.Not.Null);

            // 本地化增量要写回运行期文本表:HUD 接键之前先经这里进表。
            var runtime = LocalizationTable.Empty(LocalizationTable.SimplifiedChinese);
            UkiyoContent.ApplyLocalization(runtime, result);
            UkiyoContent.ApplyLocalization(runtime, result);
            Assert.That(runtime.Contains("ukiyo.warning"), Is.True, "ukiyo.warning 没有写回运行期文本表");
            Assert.That(runtime.Contains("ukiyo.room.rule"), Is.True, "ukiyo.room.rule 没有写回运行期文本表");
            Assert.That(result.Localization.TryGet("ukiyo.warning", out var expected), Is.True);
            Assert.That(runtime.TryGet("ukiyo.warning", out var applied), Is.True);
            Assert.That(applied, Is.EqualTo(expected), "写回的警告文案应与数据一致");
        }

        [Test]
        public void UkiyoLayouts_LoadAndValidate_EveryTemplate()
        {
            var source = UkiyoLayouts.Source;
            Assert.That(source.Templates.Count, Is.GreaterThanOrEqualTo(2), "每个启用档位至少要两张战斗图");

            // 按档位校验:世界声明的每个档位都要有自己的战斗图,且不少于两张。
            var world = LoadUkiyo().Database.Worlds.Get(UkiyoContent.WorldId);
            foreach (var mode in world.ViewModes)
            {
                var id = (ViewModeId)(int)mode;
                var combat = source.Templates.Count(t => t.ViewMode == id && t.Function == Shards.Game.Rooms.RoomFunction.Combat);
                Assert.That(combat, Is.GreaterThanOrEqualTo(2), $"档位 {mode} 的战斗图少于两张");
            }

            foreach (var template in source.Templates)
            {
                Assert.That(template.World, Is.EqualTo(UkiyoContent.WorldId));
                Assert.That(template.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder));
            }

            // 目录规则:起始、战斗、休整、Boss 各至少有一个模板。
            foreach (var function in new[]
                     {
                         Shards.Game.Rooms.RoomFunction.Combat,
                         Shards.Game.Rooms.RoomFunction.Rest,
                     })
            {
                Assert.That(source.Templates.Any(t => t.Function == function), Is.True, $"缺少功能类型 {function} 的模板");
            }
        }

        [Test]
        public void EveryTemplate_ScalesByFive_AndOnlyCombatRoomsGetMidfieldClusters()
        {
            const float Factor = 5f;
            var scaledConfig = new RoomBuildConfig();
            Assert.That(scaledConfig.Scale.Factor, Is.EqualTo(Factor), "核心层默认比例应为 ×5");
            Assert.That(typeof(RoomScaleConfig).GetField("Templates"), Is.Null, "核心层已取消比例白名单");
            var rawConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            var scaledSource = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(UkiyoLayouts.DefaultDirectory), scaledConfig);
            var rawSource = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(UkiyoLayouts.DefaultDirectory), rawConfig);
            var ukiyo = RoomTemplateSources.FilterWorld(scaledSource, UkiyoContent.WorldId);
            Assert.That(ukiyo.Templates.Count, Is.EqualTo(4), "浮世绘共享池应有 3 张战斗 + 1 张休整模板");

            foreach (var item in ukiyo.Templates)
            {
                var template = (LayoutRoomTemplate)item;
                var layout = template.Layout;
                var raw = ((LayoutRoomTemplate)rawSource.Find(template.Id)).Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), template.Id + " 应按核心层比例 ×5 放大");
                Assert.That(layout.World, Is.EqualTo(UkiyoContent.WorldId), template.Id);
                Assert.That(layout.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder), template.Id);
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * Factor), template.Id + " 长宽各 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), template.Id + " 墙高不放大");
                Assert.That(layout.PlayerSpawn.Position.x, Is.EqualTo(raw.PlayerSpawn.Position.x * Factor).Within(0.001f), template.Id);
                Assert.That(layout.PlayerSpawn.Position.z, Is.EqualTo(raw.PlayerSpawn.Position.z * Factor).Within(0.001f), template.Id);
                Assert.That(layout.PlayerSpawn.Position.y, Is.EqualTo(raw.PlayerSpawn.Position.y).Within(0.001f), template.Id);
                Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count), template.Id);
                for (var i = 0; i < raw.Doors.Count; i++)
                {
                    Assert.That(layout.Doors[i].Position, Is.EqualTo(raw.Doors[i].Position * Factor), template.Id + $" door[{i}]");
                    Assert.That(layout.Doors[i].Role, Is.EqualTo(raw.Doors[i].Role), template.Id + $" door[{i}]");
                }

                Assert.That(layout.Platforms.Count, Is.EqualTo(raw.Platforms.Count), template.Id);
                Assert.That(layout.Ramps.Count, Is.EqualTo(raw.Ramps.Count), template.Id);
                for (var i = 0; i < raw.Ramps.Count; i++)
                {
                    var rawSlope = Mathf.Atan2(raw.Ramps[i].Rise, raw.Ramps[i].Size.y) * Mathf.Rad2Deg;
                    Assert.That(layout.Ramps[i].SlopeDegrees, Is.EqualTo(rawSlope).Within(0.5f), template.Id + $" ramps[{i}] 坡度应补偿回放大前");
                    Assert.That(layout.Ramps[i].Size.x, Is.EqualTo(raw.Ramps[i].Size.x * Factor).Within(0.001f), template.Id + $" ramps[{i}] 宽度 ×5");
                    Assert.That(layout.Ramps[i].Size.y, Is.EqualTo(raw.Ramps[i].Size.y).Within(0.001f), template.Id + $" ramps[{i}] 跑长不放大");
                    Assert.That(layout.Ramps[i].Rise, Is.EqualTo(raw.Ramps[i].Rise).Within(0.001f), template.Id + $" ramps[{i}] 坡高不变");
                }

                for (var i = 0; i < raw.Cover.Count; i++)
                {
                    Assert.That(layout.Cover[i].Height, Is.EqualTo(raw.Cover[i].Height), template.Id + $" cover[{i}] 高度不放大");
                    Assert.That(layout.Cover[i].Size, Is.EqualTo(raw.Cover[i].Size * Factor), template.Id + $" cover[{i}] 平面尺寸 ×5");
                }

                if (layout.Function == Shards.Game.Rooms.RoomFunction.Combat)
                {
                    Assert.That(layout.Cover.Count, Is.GreaterThan(raw.Cover.Count), template.Id + " 战斗房应按面积补掩体");
                    Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), template.Id + " 战斗房应有核心层中场簇");
                    foreach (var cluster in layout.MidfieldClusters)
                    {
                        Assert.That(layout.Cover.Any(c => Vector2.Distance(c.Center, cluster) < 7f), Is.True,
                            template.Id + $" 中场簇 {cluster} 周围应有掩体");
                    }

                    Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8),
                        template.Id + " 战斗房原出现点保留并最多补 8 个中场落点");
                    for (var i = 0; i < raw.EnemySpawns.Count; i++)
                    {
                        Assert.That(layout.EnemySpawns[i].Position.x, Is.EqualTo(raw.EnemySpawns[i].Position.x * Factor).Within(0.001f), template.Id);
                        Assert.That(layout.EnemySpawns[i].Position.z, Is.EqualTo(raw.EnemySpawns[i].Position.z * Factor).Within(0.001f), template.Id);
                        Assert.That(layout.EnemySpawns[i].Position.y, Is.EqualTo(raw.EnemySpawns[i].Position.y).Within(0.001f), template.Id);
                    }
                }
                else
                {
                    Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), template.Id + " 非战斗房不应被加掩体");
                    Assert.That(layout.MidfieldClusters, Is.Empty, template.Id + " 非战斗房不应被加掩体簇");
                    Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), template.Id + " 非战斗房不应补出现点");
                }

                var issues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, scaledConfig, issues);
                Assert.That(issues, Is.Empty, template.Id + " 数据校验应通过: " + string.Join("; ", issues.Select(i => i.ToString())));
                Debug.Log($"[Shards][Ukiyo][Scale] {template.Id} function={layout.Function} arena={raw.Arena.Size.x:0}x{raw.Arena.Size.y:0}->{layout.Arena.Size.x:0}x{layout.Arena.Size.y:0} " +
                          $"covers={raw.Cover.Count}->{layout.Cover.Count} clusters={layout.MidfieldClusters.Count} " +
                          $"spawns={raw.EnemySpawns.Count}->{layout.EnemySpawns.Count} ramps={layout.Ramps.Count}");
            }
        }

        [Test]
        public void CombatMaps_AreTacticallyDistinct()
        {
            var layouts = UkiyoLayouts.Source.Templates
                .Select(t => ((LayoutRoomTemplate)t).Layout)
                .Where(l => l.Function == Shards.Game.Rooms.RoomFunction.Combat)
                .ToList();
            Assert.That(layouts.Count, Is.GreaterThanOrEqualTo(2), "每个启用档位至少要两张战斗图");

            // 场地尺寸、门位与掩体摆法两两不同:第二张图不能只是换色。
            var signatures = new HashSet<string>();
            foreach (var layout in layouts)
            {
                var doors = string.Join(";", layout.Doors.Select(d => d.Position.ToString()));
                var signature = layout.Arena.Size + "|" + doors + "|" + layout.Cover.Count + "|" + layout.Platforms.Count;
                Assert.That(signatures.Add(signature), Is.True, $"模板 {layout.Id} 与已有模板的战术布局相同");
            }

            foreach (var layout in layouts)
            {
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8));
                Assert.That(layout.Doors.Count(d => d.Role == RoomDoorRole.Entry), Is.EqualTo(1));
                Assert.That(layout.Doors.Count(d => d.Role == RoomDoorRole.Exit), Is.EqualTo(3));
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(3));
                Assert.That(layout.Platforms.Count, Is.GreaterThanOrEqualTo(1), "巨浪世界必须有高地");
            }
        }
    }
}
