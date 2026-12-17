using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using ViewMode = Shards.Core.Difficulty.ViewMode;
using Shards.Game.Rooms;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class PlanLayoutTests : SimulatedInputTestBase
    {
        /// <summary>移除或遮掉玻璃条目后,两层样局仍能打开,房间组成、类别、视角档位与合并前基线完全一致。</summary>
        [UnityTest]
        public IEnumerator MissingGlassEntries_KeepsBaselineCrossingComposition()
        {
            var root = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "glass-filter-" + System.Guid.NewGuid().ToString("N"));
            var dataDir = System.IO.Path.Combine(root, "Data");
            var crossingDir = System.IO.Path.Combine(dataDir, "crossing");
            var roomsDir = System.IO.Path.Combine(root, "Crossing", "rooms");
            System.IO.Directory.CreateDirectory(crossingDir);
            System.IO.Directory.CreateDirectory(roomsDir);
            var srcData = Shards.Game.Combat.GameContent.DefaultDataDirectory;
            foreach (var file in System.IO.Directory.GetFiles(srcData, "*.json", System.IO.SearchOption.AllDirectories))
            {
                var rel = file.Substring(srcData.Length).TrimStart('\\', '/');
                var dest = System.IO.Path.Combine(dataDir, rel);
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dest));
                System.IO.File.Copy(file, dest);
            }
            var keptWorlds = new Newtonsoft.Json.Linq.JArray(Newtonsoft.Json.Linq.JArray.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(crossingDir, "worlds.json"))).Where(w => (string)w["id"] != "world.stainedglass"));
            System.IO.File.WriteAllText(System.IO.Path.Combine(crossingDir, "worlds.json"), keptWorlds.ToString());
            var keptEnemies = new Newtonsoft.Json.Linq.JArray(Newtonsoft.Json.Linq.JArray.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(crossingDir, "enemies.json"))).Where(e => (string)e["id"] != "enemy.prism_sentinel"));
            System.IO.File.WriteAllText(System.IO.Path.Combine(crossingDir, "enemies.json"), keptEnemies.ToString());
            var srcRooms = System.IO.Path.Combine(Shards.Game.Combat.GameContent.DefaultDataDirectory, "..", "Crossing", "rooms");
            foreach (var file in System.IO.Directory.GetFiles(srcRooms, "*.json"))
            {
                var name = System.IO.Path.GetFileName(file);
                if (name == "index.json")
                {
                    var obj = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(file));
                    obj["templates"] = Newtonsoft.Json.Linq.JToken.FromObject(((Newtonsoft.Json.Linq.JArray)obj["templates"]).Where(t => !((string)t).StartsWith("glass.")).ToArray());
                    System.IO.File.WriteAllText(System.IO.Path.Combine(roomsDir, name), obj.ToString());
                    continue;
                }
                if (name.StartsWith("glass.")) continue;
                System.IO.File.Copy(file, System.IO.Path.Combine(roomsDir, name));
            }
            var two = Shards.Game.Combat.GameContent.LoadCrossing(dataDir).Database;
            var source = LayoutRoomTemplateSource.LoadOrThrow(new DirectoryContentSource(System.IO.Path.Combine(root, "Crossing")), Bootstrap.Tuning.Rooms);
            var mainSource = LayoutRoomTemplateSource.LoadOrThrow(new DirectoryContentSource(srcData), Bootstrap.Tuning.Rooms);
            var layouts = new PlanLayouts(two, mainSource);
            layouts.BindCrossing(two, source);
            var rooms = layouts.CrossingRooms;
            Assert.That(rooms.ContainsKey("glass.ots.combat.rose-nave"), Is.False, "缺玻璃条目时不得登记玻璃房");
            var baseline = new (string Id, string World, Shards.Game.Views.ViewModeId View, RoomFunction Fn)[]
            {
                ("pastoral.td2d.start.yard", "world.pastoral", Shards.Game.Views.ViewModeId.TopDown2D, RoomFunction.Start),
                ("pastoral.td2d.rest.well", "world.pastoral", Shards.Game.Views.ViewModeId.TopDown2D, RoomFunction.Rest),
                ("pastoral.td2d.shop.market", "world.pastoral", Shards.Game.Views.ViewModeId.TopDown2D, RoomFunction.Shop),
                ("ink.ots.combat.bay", "world.ink", Shards.Game.Views.ViewModeId.OverTheShoulder, RoomFunction.Combat),
                ("ink.ots.combat.bridge", "world.ink", Shards.Game.Views.ViewModeId.OverTheShoulder, RoomFunction.Combat),
                ("ink.ots.event.inkstall", "world.ink", Shards.Game.Views.ViewModeId.OverTheShoulder, RoomFunction.Event),
                ("ink.fp.combat.gallery", "world.ink", Shards.Game.Views.ViewModeId.FirstPerson, RoomFunction.Combat),
                ("ink.fp.combat.ferry", "world.ink", Shards.Game.Views.ViewModeId.FirstPerson, RoomFunction.Combat),
                ("ink.fp.boss.pool", "world.ink", Shards.Game.Views.ViewModeId.FirstPerson, RoomFunction.Boss),
            };
            Assert.That(rooms.Count, Is.EqualTo(baseline.Length));
            foreach (var b in baseline)
            {
                Assert.That(rooms.ContainsKey(b.Id), Is.True, b.Id);
                Assert.That(rooms[b.Id].World, Is.EqualTo(b.World));
                Assert.That(rooms[b.Id].ViewMode, Is.EqualTo(b.View));
                Assert.That(rooms[b.Id].Function, Is.EqualTo(b.Fn));
            }
            yield break;
        }

        /// <summary>共享 Crossing/rooms 不再携带玻璃布局;BindCrossing 的玻璃六房从包内专属根读取并登记。</summary>
        [Test]
        public void BindCrossing_RegistersGlassRooms_FromPackageRoot()
        {
            Assert.That(StainedGlassLayouts.Source.Templates, Has.Count.EqualTo(6));
            var rooms = Bootstrap.Layouts.CrossingRooms;
            foreach (var id in StainedGlassLayoutTests.AllIds)
                Assert.That(rooms.ContainsKey(id), Is.True, "玻璃房应从包内专属根登记: " + id);
        }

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
            Assert.That(plans.Count, Is.EqualTo(RoomTemplateCatalogTests.ExpectedIds.Length),
                "登记计划数应与房间清单一致（含蓝图制图 3 个）。");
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
