using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;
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
            foreach (var mode in new[] { ViewMode.OverShoulder, ViewMode.TopDown3D, ViewMode.SideScroll25D, ViewMode.SideScroll2D })
            {
                Assert.That(world.Allows(mode), Is.True, $"浮世绘应允许档位 {mode}(W09 的 SHBP 允许集)");
            }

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
        }

        [Test]
        public void UkiyoLayouts_LoadAndValidate_EveryTemplate()
        {
            var source = UkiyoLayouts.Source;
            Assert.That(source.Templates.Count, Is.GreaterThanOrEqualTo(2), "每个启用档位至少要两张战斗图");

            foreach (var template in source.Templates)
            {
                Assert.That(template.World, Is.EqualTo(UkiyoContent.WorldId));
                Assert.That(template.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder));
            }

            // 目录规则:起始、战斗、休整、Boss 各至少有一个模板。
            foreach (var function in new[]
                     {
                         Shards.Game.Rooms.RoomFunction.Start,
                         Shards.Game.Rooms.RoomFunction.Combat,
                         Shards.Game.Rooms.RoomFunction.Rest,
                         Shards.Game.Rooms.RoomFunction.Boss,
                     })
            {
                Assert.That(source.Templates.Any(t => t.Function == function), Is.True, $"缺少功能类型 {function} 的模板");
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
