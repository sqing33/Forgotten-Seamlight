using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.UI.Screens;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// 蓝图制图世界(world.blueprint)的实跑验证:三张战斗房按 ×5 放大搭建与导航校验、网格地面与布景随布局生成、
    /// 离房还原不残留、规则横幅与本地化、普通局编组可落在蓝图房,以及试玩入口进入-清房-换房-收尾整条链路。
    /// </summary>
    public sealed class BlueprintWorldTests : GameplayTestBase
    {
        private static readonly Dictionary<string, Vector2> ScaledSizes = new Dictionary<string, Vector2>
        {
            [BlueprintContent.MachineShopTemplateId] = new Vector2(220f, 170f),
            [BlueprintContent.AssemblyLineTemplateId] = new Vector2(230f, 150f),
            [BlueprintContent.RackAisleTemplateId] = new Vector2(210f, 180f),
        };

        private static readonly Dictionary<string, float> WallHeights = new Dictionary<string, float>
        {
            [BlueprintContent.MachineShopTemplateId] = 6.5f,
            [BlueprintContent.AssemblyLineTemplateId] = 6f,
            [BlueprintContent.RackAisleTemplateId] = 7f,
        };

        private static readonly Dictionary<string, BlueprintScenery.ThemeKind> Themes =
            new Dictionary<string, BlueprintScenery.ThemeKind>
            {
                [BlueprintContent.MachineShopTemplateId] = BlueprintScenery.ThemeKind.MachineShop,
                [BlueprintContent.AssemblyLineTemplateId] = BlueprintScenery.ThemeKind.AssemblyLine,
                [BlueprintContent.RackAisleTemplateId] = BlueprintScenery.ThemeKind.RackAisle,
            };

        private bool _profileTouched;

        [TearDown]
        public void Restore()
        {
            if (Bootstrap != null)
            {
                Bootstrap.Enemies?.Clear();
                if (_profileTouched && Bootstrap.Rendering != null)
                {
                    Bootstrap.Rendering.Style.SetProfile(WorldStyles.CreatePastoral());
                }
            }

            _profileTouched = false;
        }

        private void ApplyBlueprintProfile()
        {
            Bootstrap.Rendering.Style.SetProfile(BlueprintStyles.Profile);
            _profileTouched = true;
        }

        private static Shards.Game.Rendering.Style.StyleSlot MapSlot(string slot)
        {
            switch (slot)
            {
                case RoomStyleSlots.Ground: return Shards.Game.Rendering.Style.StyleSlot.Ground;
                case RoomStyleSlots.Wall: return Shards.Game.Rendering.Style.StyleSlot.Wall;
                case RoomStyleSlots.Cover: return Shards.Game.Rendering.Style.StyleSlot.Wood;
                case RoomStyleSlots.Platform: return Shards.Game.Rendering.Style.StyleSlot.Platform;
                default: return Shards.Game.Rendering.Style.StyleSlot.Prop;
            }
        }

        private Material BlueprintStyle(string slot) =>
            Bootstrap.Rendering.Style.GetMaterial(MapSlot(slot));

        private static float DistanceToFlatBox(Vector3 point, RoomBox box)
        {
            var dx = Mathf.Max(Mathf.Abs(point.x - box.Center.x) - box.Size.x * 0.5f, 0f);
            var dz = Mathf.Max(Mathf.Abs(point.z - box.Center.y) - box.Size.y * 0.5f, 0f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static string GroundShader(Room room)
        {
            var ground = room.Root.Find(RoomBuilder.GroundName);
            if (ground == null) return null;
            var renderer = ground.GetComponent<MeshRenderer>();
            return renderer != null && renderer.sharedMaterial != null && renderer.sharedMaterial.shader != null
                ? renderer.sharedMaterial.shader.name
                : null;
        }

        [UnityTest]
        public IEnumerator EveryTemplate_BuildsScaled_ValidatesNavigation_AndAppliesBlueprintWorld()
        {
            ApplyBlueprintProfile();
            for (var index = 0; index < BlueprintContent.TemplateIds.Length; index++)
            {
                var id = BlueprintContent.TemplateIds[index];
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, id + " 应已登记进模板池");
                var layout = template.Layout;
                var rawLayout = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.ScaleFactor, Is.EqualTo(5f), id + " 应按 ×5 放大");
                Assert.That(layout.Arena.Size, Is.EqualTo(ScaledSizes[id]), id + " 放大后的场地尺寸");
                Assert.That(layout.Cover.Count, Is.GreaterThan(rawLayout.Cover.Count), id + " 核心层应按面积补中场掩体");
                Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 核心层应生成按面积的中场簇");
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(rawLayout.EnemySpawns.Count), id + " 战斗房出现点不减少");
                Assert.That(layout.EnemySpawns.Count, Is.LessThanOrEqualTo(rawLayout.EnemySpawns.Count + 8),
                    id + " 核心层最多向战斗房补 8 个中场出现点");

                var origin = Vector3.right * (1200f + index * 450f);
                var room = template.Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms,
                    Origin = origin,
                    Style = BlueprintStyle,
                });
                var world = new BlueprintWorld(Bootstrap, room, layout, 7UL);
                try
                {
                    Assert.That(room.ScaleFactor, Is.EqualTo(5f));
                    Assert.That(room.Bounds.size, Is.EqualTo(new Vector3(ScaledSizes[id].x, WallHeights[id], ScaledSizes[id].y)),
                        id + " 的房间包围盒应为放大后的长宽与不变墙高");

                    var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(issues, Is.Empty, id + ": " + RoomTestSupport.Describe(issues));

                    Assert.That(room.IsReachable(room.PlayerSpawn, room.PlayerSpawn), Is.True, id + " 出生点应在导航网格上");
                    foreach (var exit in room.Exits)
                    {
                        Assert.That(room.IsReachable(room.PlayerSpawn, exit.StandPosition), Is.True,
                            id + ": 出生点到出口(" + exit.Role + "@" + exit.Position + ")应有完整路径");
                    }

                    foreach (var spawn in room.EnemySpawns)
                    {
                        Assert.That(room.IsReachable(room.PlayerSpawn, spawn.Position), Is.True,
                            id + ": 出生点到出现点(" + spawn.Position + ")应有完整路径");
                    }

                    Assert.That(world.Scenery, Is.Not.Null);
                    Assert.That(world.Scenery.Theme, Is.EqualTo(Themes[id]), id + " 的布景主题应按模板 id 区分");
                    Assert.That(world.Scenery.Root, Is.Not.Null);
                    Assert.That(world.Scenery.DecorCount, Is.GreaterThan(0), id + " 应生成蓝图布景");
                    Assert.That(world.Scenery.HalfX, Is.EqualTo(ScaledSizes[id].x * 0.5f).Within(0.01f));
                    Assert.That(world.Scenery.HalfZ, Is.EqualTo(ScaledSizes[id].y * 0.5f).Within(0.01f));
                    Assert.That(world.Scenery.WallHeight, Is.EqualTo(WallHeights[id]).Within(0.01f));
                    Assert.That(world.Scenery.InteriorCount, Is.GreaterThan(0), id + " 应按面积生成中场布景");
                    Assert.That(world.Scenery.NearestInteriorDistance, Is.LessThanOrEqualTo(35f),
                        id + ": 放大后出生点 35 米内应有中场布景(实测 " + world.Scenery.NearestInteriorDistance.ToString("0.0") + " 米)");

                    var nearCover = layout.Cover.Select(box => DistanceToFlatBox(layout.PlayerSpawn.Position, box)).OrderBy(d => d).ToList();
                    Assert.That(nearCover[0], Is.LessThanOrEqualTo(30f),
                        id + ": 放大后出生点 30 米内应有可碰撞掩体(最近边缘 " + nearCover[0].ToString("0.0") + " 米)");
                    Assert.That(nearCover.Count(distance => distance <= 40f), Is.GreaterThanOrEqualTo(2),
                        id + ": 放大后出生点 40 米内至少要有两个掩体");
                    Debug.Log($"[Shards][Blueprint] scaled template={id} bounds={ScaledSizes[id].x:0}x{ScaledSizes[id].y:0} " +
                              $"wall={WallHeights[id]:0.0} scale={layout.ScaleFactor:0} build_ms={room.Stats.TotalMilliseconds:0.0} " +
                              $"decor={world.Scenery.DecorCount} interior={world.Scenery.InteriorCount} " +
                              $"midfield={layout.MidfieldClusters.Count} covers={layout.Cover.Count} " +
                              $"nearest_interior={world.Scenery.NearestInteriorDistance:0.0} nearest_cover={nearCover[0]:0.0} " +
                              $"covers_within_40m={nearCover.Count(distance => distance <= 40f)} " +
                              $"spawns={room.EnemySpawns.Count} exits={room.Exits.Count}");
                    Assert.That(room.PropRoot.Find("Blueprint Scenery"), Is.Not.Null, id + " 布景应挂在房间 PropRoot 下");

                    Assert.That(GroundShader(room), Is.EqualTo(BlueprintStyles.GridShaderName),
                        id + " 地面应换成网格着色器材质");

                    // 离房:地面材质还原、布景节点与通用装饰节点都复原。
                    var originalGround = world.GroundMaterial;
                    Assert.That(originalGround, Is.Not.Null);
                    world.Dispose();
                    yield return null;
                    Assert.That(GroundShader(room), Is.Not.EqualTo(BlueprintStyles.GridShaderName), id + " 离房后地面应还原");
                    Assert.That(room.PropRoot.Find("Blueprint Scenery"), Is.Null, id + " 离房不应残留蓝图布景");
                    var generic = room.Root.Find(RoomBuilder.SceneryName);
                    if (generic != null)
                    {
                        Assert.That(generic.gameObject.activeSelf, Is.True, id + " 离房后通用装饰节点应恢复显示");
                    }

                    Assert.That(world.Scenery, Is.Null);
                    Assert.That(world.GroundMaterial, Is.Null);
                }
                finally
                {
                    world.Dispose();
                    room.Dispose();
                }

                yield return null;
            }
        }

        // 中场布景目标数量由 RoomScaleDensity.FromArea(1/900, 场地面积) 换算;独立重算验证按面积增长且无固定上限。
        private const float InteriorClusterDensity = 1f / 900f;

        [UnityTest]
        public IEnumerator SceneryDensity_ScaledDecorGrows_AndInteriorFillsAreaGrid()
        {
            ApplyBlueprintProfile();
            for (var index = 0; index < BlueprintContent.TemplateIds.Length; index++)
            {
                var id = BlueprintContent.TemplateIds[index];

                var rawLayout = RoomTestSupport.LoadLayout(id);
                var rawConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
                var rawRoom = RoomBuilder.Build(rawLayout, new RoomBuildContext
                {
                    Config = rawConfig,
                    Origin = Vector3.right * (2400f + index * 450f),
                    Style = BlueprintStyle,
                });
                var rawWorld = new BlueprintWorld(Bootstrap, rawRoom, rawLayout, 7UL);
                var rawCount = rawWorld.Scenery.DecorCount;
                var rawInterior = rawWorld.Scenery.InteriorCount;
                var rawHalfX = rawWorld.Scenery.HalfX;
                var rawTarget = RoomScaleDensity.FromArea(InteriorClusterDensity, rawLayout.Arena.Size);
                rawWorld.Dispose();
                yield return null;
                rawRoom.Dispose();

                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null);
                var scaledRoom = template.Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms,
                    Origin = Vector3.right * (3400f + index * 450f),
                    Style = BlueprintStyle,
                });
                var scaledWorld = new BlueprintWorld(Bootstrap, scaledRoom, template.Layout, 7UL);
                var scaledCount = scaledWorld.Scenery.DecorCount;
                var scaledInterior = scaledWorld.Scenery.InteriorCount;
                var scaledHalfX = scaledWorld.Scenery.HalfX;
                try
                {
                    var scaledTarget = RoomScaleDensity.FromArea(InteriorClusterDensity, template.Layout.Arena.Size);
                    Debug.Log($"[Shards][Blueprint] density template={id} raw_decor={rawCount} scaled_decor={scaledCount} " +
                              $"ratio={scaledCount / (float)rawCount:0.00} raw_interior={rawInterior} scaled_interior={scaledInterior} " +
                              $"raw_target={rawTarget} scaled_target={scaledTarget} " +
                              $"raw_perimeter={rawHalfX * 4f:0.0} scaled_perimeter={scaledHalfX * 4f:0.0}");
                    Assert.That(rawCount, Is.GreaterThan(0), id + " 未放大房间也应有蓝图布景");
                    Assert.That(scaledHalfX, Is.EqualTo(rawHalfX * 5f).Within(0.01f));
                    Assert.That(scaledCount, Is.GreaterThan(rawCount * 2),
                        id + ": 放大后周长与面积增大,装饰数量应显著增长(未放大 " + rawCount + ",放大后 " + scaledCount + ")");
                    Assert.That(scaledTarget, Is.GreaterThanOrEqualTo(Mathf.Max(1, rawTarget) * 15),
                        id + ": 按 RoomScaleDensity.FromArea 换算的中场目标应随 ×5 面积增长(未放大 " + rawTarget + ",放大后 " + scaledTarget + ")");
                    Assert.That(scaledInterior, Is.GreaterThanOrEqualTo(Mathf.CeilToInt(scaledTarget * 0.5f)),
                        id + ": 放大后中场布景应至少达到面积目标的五成(目标 " + scaledTarget + ",实际 " + scaledInterior + " 组)");
                    Assert.That(scaledInterior, Is.LessThanOrEqualTo(scaledTarget),
                        id + ": 中场布景组数不应超过面积目标(目标 " + scaledTarget + ",实际 " + scaledInterior + " 组)");
                    Assert.That(scaledCount, Is.GreaterThan(240),
                        id + ": 放大后布景块数应超过 240(验证不存在把面积产物砍到 240 的上限;实测 " + scaledCount + ")");
                }
                finally
                {
                    scaledWorld.Dispose();
                    scaledRoom.Dispose();
                }

                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator RuleBanner_AndLocalization_ResolveBlueprintText()
        {
            var loc = Bootstrap.Localizer;
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            Assert.That(Bootstrap.Combat.Content.Worlds.Contains(BlueprintContent.WorldId), Is.True,
                "worlds 表应登记 world.blueprint");

            var banner = journey.WorldRuleBanner(PlanForWorld(BlueprintContent.WorldId, 1));
            Assert.That(banner, Is.EqualTo(loc.Get(BlueprintContent.RuleNameKey)), "横幅应取 world.blueprint.rule.name");
            Assert.That(banner, Is.Not.EqualTo(BlueprintContent.RuleNameKey), "横幅应解析成真实文案而不是键名");
            Assert.That(banner, Does.Not.Contain("⟦"));
            Assert.That(banner, Is.EqualTo("放样"));

            Assert.That(loc.HasKey(BlueprintContent.WorldNameKey), Is.True);
            Assert.That(loc.Get(BlueprintContent.WorldNameKey), Is.EqualTo("蓝图制图"));
            Assert.That(loc.Get(BlueprintContent.RuleDescKey), Does.Contain("工程图"));
            Assert.That(loc.Get(BlueprintContent.RuleDescKey), Does.Not.Contain("⟦"));
            foreach (var key in new[] { "room.blueprint.combat.a.name", "room.blueprint.combat.b.name", "room.blueprint.combat.c.name" })
            {
                Assert.That(loc.HasKey(key), Is.True, "缺少房间名键 " + key);
                Assert.That(loc.Get(key), Is.Not.EqualTo(key));
                Assert.That(loc.Get(key), Does.Not.Contain("⟦"));
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator EncounterWaves_BlueprintRoomPlansGenerateSpawnAndClear()
        {
            SpawnPlayer();
            ApplyBlueprintProfile();
            RoomPlan found = null;
            var seedUsed = 0UL;
            using (TestRoute.WithFirstLayerWorld(Combat.Content, BlueprintContent.WorldId, "overShoulder"))
            for (ulong seed = 1; seed <= 128 && found == null; seed++)
            {
                var random = new RunRandom(seed);
                var current = RunPlanner.PlanStart(Combat.Content, random, 1, 0, 100f);
                for (var depth = 0; depth < 40 && current.Function != Shards.Core.Difficulty.RoomFunction.Boss; depth++)
                {
                    var doors = RunPlanner.PlanDoors(Combat.Content, random, Combat.Build,
                        new DoorContext { Current = current, PlayerPower = 100f });
                    var plan = doors.FirstOrDefault(door => door.HasEnemies
                        && door.TemplateId != null
                        && (door.TemplateId.StartsWith("room.blueprint.", System.StringComparison.Ordinal)
                            || door.TemplateId.StartsWith("blueprint.", System.StringComparison.Ordinal)));
                    if (plan != null)
                    {
                        found = plan;
                        seedUsed = seed;
                        break;
                    }

                    current = doors[0];
                }
            }

            Assert.That(found, Is.Not.Null, "固定种子扫描应能在普通局计划里抽到蓝图战斗房");
            Assert.That(found.TemplateId, Does.StartWith("room.blueprint.combat."), "计划应使用蓝图房间计划 id");
            Assert.That(found.Encounter.Waves.Count, Is.InRange(4, 5), "面积×25 运行期难度下蓝图房应分 4–5 波");
            Assert.That(found.Encounter.EnemyCount, Is.InRange(24, 32), "面积×25 运行期难度下蓝图房每房应为 24–32 只");
            Assert.That(found.Encounter.EnemyCount, Is.EqualTo(found.Encounter.Waves.Sum(wave => wave.Enemies.Count)));

            var template = Bootstrap.Layouts.Resolve(found);
            var resolvedLayout = template as LayoutRoomTemplate;
            Assert.That(resolvedLayout, Is.Not.Null, "计划应解析成布局模板");
            Assert.That(BlueprintContent.TemplateIds, Contains.Item(resolvedLayout.Id), "计划应绑定到蓝图布局 id");
            var origin = Vector3.right * 4200f;
            var room = template.Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = origin,
                Style = BlueprintStyle,
            });
            var world = new BlueprintWorld(Bootstrap, room, ((LayoutRoomTemplate)template).Layout, found.Seed);
            EncounterWaves waves = null;
            try
            {
                Assert.That(room.ScaleFactor, Is.EqualTo(5f));
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
                Assert.That(room.EnemySpawns.Count, Is.GreaterThanOrEqualTo(19),
                    "蓝图战斗房应提供充足出现点支撑现行编组上限");
                Player.Teleport(room.PlayerSpawn);
                Combat.Player.transform.position = room.PlayerSpawn;
                Bootstrap.Enemies.BindRoom(room);
                waves = new EncounterWaves(Bootstrap, room, found, 1);

                for (var w = 0; w < found.Encounter.Waves.Count; w++)
                {
                    waves.Tick(FrameSeconds);
                    waves.Tick(1f);
                    var living = Bootstrap.Enemies.Enemies.Where(actor => actor != null && !actor.IsDead).ToArray();
                    var expected = found.Encounter.Waves[w].Enemies.Count;
                    Assert.That(living.Length, Is.EqualTo(expected), "第 " + w + " 波应按计划生成 " + expected + " 只");
                    foreach (var actor in living)
                    {
                        Assert.That(room.IsReachable(room.PlayerSpawn, actor.Position), Is.True, "编组生成点应可达");
                        Defeat(actor);
                    }

                    waves.Tick(FrameSeconds);
                }

                waves.Tick(FrameSeconds);
                Assert.That(waves.Complete, Is.True, "全部波次清空后编组应完成");
                Debug.Log($"[Shards][Blueprint] encounter seed={seedUsed} template={found.TemplateId} " +
                          $"waves={found.Encounter.Waves.Count} enemies={found.Encounter.EnemyCount} " +
                          $"spawns={room.EnemySpawns.Count}");
            }
            finally
            {
                waves?.Dispose();
                Bootstrap.Enemies.Clear();
                world.Dispose();
                room.Dispose();
            }

            yield return null;
        }

        private void Defeat(EnemyActor actor)
        {
            Combat.ResolveHit(new HitRequest
            {
                Attacker = Combat.Player.Unit, Target = actor.Unit, BaseDamage = actor.Unit.MaxHealth * 3f,
                Kind = AttackKind.Melee, AttackId = Combat.Context.NextAttackId(),
            }, actor.Center, -actor.Actor.Facing);
            Assert.That(actor.IsDead, Is.True);
        }

        [UnityTest]
        public IEnumerator PlaytestEntry_Enters_Clears_SwitchesTemplates_AndShutsDown()
        {
            var cycle = BlueprintContent.TemplateIds;
            var harness = BlueprintPlaytest.Install(Bootstrap);
            var frames = 0;
            while (!harness.Entered && frames++ < 900) yield return null;
            Assert.That(harness.Entered, Is.True, "蓝图试玩入口应能实际进入第一张房间");
            Assert.That(harness.TemplateId, Is.EqualTo(cycle[0]));
            Assert.That(harness.Room, Is.Not.Null);
            Assert.That(harness.Room.ScaleFactor, Is.EqualTo(5f));
            Assert.That(harness.World, Is.Not.Null);
            Assert.That(harness.World.Scenery.Theme, Is.EqualTo(BlueprintScenery.ThemeKind.MachineShop));
            var firstRaw = RoomTestSupport.LoadLayout(cycle[0]);
            Assert.That(harness.Room.EnemySpawns.Count, Is.InRange(firstRaw.EnemySpawns.Count, firstRaw.EnemySpawns.Count + 8),
                "车间出现点数量应等于原布局出现点加上核心层按面积补的中场出现点");
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(harness.Room.EnemySpawns.Count), "全部出现点应放出通用敌人");
            Assert.That(GroundShader(harness.Room), Is.EqualTo(BlueprintStyles.GridShaderName));
            Assert.That(Bootstrap.Rendering.Style.Active.Id, Is.EqualTo(BlueprintStyles.ProfileId));
            Assert.That(Bootstrap.Input.Mode, Is.EqualTo(Shards.Game.Input.InputMode.Gameplay));

            for (var turn = 0; turn < cycle.Length; turn++)
            {
                foreach (var actor in Bootstrap.Enemies.Enemies.ToArray())
                {
                    if (actor != null && actor.Unit != null && !actor.IsDead) Defeat(actor);
                }

                yield return null;
                Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "清房应生效");
                yield return WaitFrames(75);
                Assert.That(harness.TemplateId, Is.EqualTo(cycle[turn]), "未到出口前不应换房");

                var exit = harness.Room.Exits[0].StandPosition;
                harness.Player.Teleport(exit);
                var fromId = harness.TemplateId;
                frames = 0;
                while (harness.TemplateId == fromId && frames++ < 180) yield return null;
                Assert.That(harness.TemplateId, Is.Not.EqualTo(fromId), "清房后站在出口应换到下一张蓝图");
                var expected = cycle[(turn + 1) % cycle.Length];
                Assert.That(harness.TemplateId, Is.EqualTo(expected));
                Assert.That(harness.Room, Is.Not.Null);
                Assert.That(harness.Room.ScaleFactor, Is.EqualTo(5f));
                Assert.That(harness.World.Scenery.Theme, Is.EqualTo(Themes[expected]), "换房后布景主题应随模板切换");
                Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(harness.Room.EnemySpawns.Count), "换房后出现点应重新放满敌人");
                Assert.That(GroundShader(harness.Room), Is.EqualTo(BlueprintStyles.GridShaderName), "换房后网格地面应重新应用");
            }

            harness.Shutdown();
            yield return null;
            yield return null;
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "收尾应清空敌人");
            Assert.That(harness.World, Is.Null, "收尾应释放世界与布景");
            Assert.That(Bootstrap.Rendering.Style.Active.Id, Is.Not.EqualTo(BlueprintStyles.ProfileId), "收尾应还原画风档案");
        }

        [UnityTest]
        public IEnumerator PauseAndRules_ShowBlueprintWorldNameAndRule()
        {
            var journey = Bootstrap.Journey;
            Assert.That(journey, Is.Not.Null, "测试场景应已建立 JourneyController");
            var start = typeof(JourneyController).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start, Is.Not.Null, "应能通过生产开局入口进入真实一局");
            start.Invoke(journey, new object[] { false });
            for (var i = 0; i < 900 && !(journey.Run != null && journey.InControl); i++) yield return null;
            Assert.That(journey.Run, Is.Not.Null, "开局后应有 RunState");
            var run = journey.Run;
            var currentRoomField = typeof(RunState).GetField("<CurrentRoom>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(currentRoomField, Is.Not.Null);
            var originalRoom = run.CurrentRoom;
            // 把当前房间换成蓝图世界,让暂停页与规则页的无参世界解析真实读到 world.blueprint。
            currentRoomField.SetValue(run, PlanForWorld(BlueprintContent.WorldId, originalRoom));
            try
            {
                using var menus = new JourneyMenus(Bootstrap);
                menus.Pause(() => { }, () => { });
                for (var i = 0; i < 3; i++) yield return null;
                var modal = Bootstrap.Ui.TopModal;
                Assert.That(modal, Is.Not.Null, "蓝图世界下开暂停页不应抛异常");
                var loc = Bootstrap.Localizer;
                var pauseWorld = modal.Root.Q<Label>("pause-world").text;
                Assert.That(pauseWorld, Does.Contain(loc.Get(BlueprintContent.WorldNameKey)), "暂停页应显示蓝图制图");
                Assert.That(pauseWorld, Does.Contain(loc.Get(BlueprintContent.RuleNameKey)), "暂停页应显示规则名放样");
                Assert.That(pauseWorld, Does.Not.Contain("⟦"));
                var pauseRule = modal.Root.Q<Label>("pause-rule").text;
                Assert.That(pauseRule, Is.EqualTo(Bootstrap.Ui.Text.Format(BlueprintContent.RuleDescKey)),
                    "暂停页规则说明应等于 world.blueprint.rule.desc 的真实文案");
                Assert.That(pauseRule, Does.Not.Contain("⟦"));

                var rulesButton = modal.Root.Q<Button>("pause-rules");
                Assert.That(rulesButton, Is.Not.Null, "暂停页应有 pause-rules 按钮");
                var center = rulesButton.worldBound.center * (Screen.height / Bootstrap.Ui.PanelSize.y);
                Set(Mouse.position, new Vector2(center.x, Screen.height - center.y));
                yield return null;
                UiInputPump.Pump();
                Press(Mouse.leftButton);
                yield return null;
                UiInputPump.Pump();
                Release(Mouse.leftButton);
                yield return null;
                UiInputPump.Pump();
                for (var i = 0; i < 3; i++) yield return null;
                var rules = Bootstrap.Ui.TopModal;
                Assert.That(rules, Is.Not.Null, "蓝图世界下开规则页不应抛异常");
                var text = string.Join("\n", rules.Root.Query<Label>().ToList().Select(label => label.text));
                Assert.That(text, Does.Contain(loc.Get(BlueprintContent.WorldNameKey)), "规则页应显示蓝图制图");
                Assert.That(text, Does.Contain(loc.Get(BlueprintContent.RuleNameKey)), "规则页应显示放样");
                Assert.That(text, Does.Contain(Bootstrap.Ui.Text.Format(BlueprintContent.RuleDescKey)), "规则页应显示蓝图规则说明");
                Assert.That(text, Does.Not.Contain("⟦"), "规则页不得出现缺键占位符");
                Assert.That(text, Does.Not.Contain("world.blueprint"), "规则页不得显示键名");
            }
            finally
            {
                currentRoomField.SetValue(run, originalRoom);
            }
        }

        private static RoomPlan PlanForWorld(string worldId, int step) => ConstructPlan(
            1, step, 1, 0, Shards.Core.Difficulty.RoomFunction.Combat, worldId,
            Shards.Core.Difficulty.ViewMode.OverShoulder, BlueprintContent.MachineShopTemplateId,
            RewardCategory.None, HardRewardBonus.None, 0f, 0f, null, 1UL);

        private static RoomPlan PlanForWorld(string worldId, RoomPlan template) => ConstructPlan(
            template.Layer, template.Step, template.RoomIndex, template.DoorIndex, template.Function, worldId,
            template.ViewMode, template.TemplateId, template.Reward, template.Bonus,
            template.PlayerPower, template.ExpectedPower, template.Encounter, template.Seed);

        private static RoomPlan ConstructPlan(int layer, int step, int roomIndex, int doorIndex,
            Shards.Core.Difficulty.RoomFunction function, string worldId, Shards.Core.Difficulty.ViewMode viewMode,
            string templateId, RewardCategory reward, HardRewardBonus bonus, float playerPower, float expectedPower,
            Shards.Core.Difficulty.EncounterPlan encounter, ulong seed)
        {
            var ctor = typeof(RoomPlan).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(candidate => candidate.GetParameters().Length == 13);
            return (RoomPlan)ctor.Invoke(new object[]
            {
                layer, step, roomIndex, doorIndex, function, new RoomCategory(worldId, viewMode), templateId, reward,
                bonus, playerPower, expectedPower, encounter, seed,
            });
        }
    }
}
