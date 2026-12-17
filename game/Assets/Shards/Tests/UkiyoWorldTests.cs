using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>巨浪规则的可玩验证:预告先行、开阔处受伤击退、礁石后与高地上安全、离房不残留。</summary>
    public sealed class UkiyoWorldTests : GameplayTestBase
    {
        private const string Reefshore = "ukiyo.ots.combat.reefshore";
        private const float Factor = 5f;

        // 验收要求的原断言阈值（不放宽）：浪头推进 8 米、敌人击退 0.8 米、玩家击退 0.4 米。
        // 第一项由波速推导但结果等于原值 8f（18 米/秒 × 0.5 秒 = 9 米，保留 1 米余量）。
        private const float FrontAdvanceThreshold = UkiyoWave.SweepSpeed * 0.5f - 1f;
        private const float EnemyKnockbackThreshold = 0.8f;
        private const float PlayerKnockbackThreshold = 0.4f;

        private Material GroundStyle(string slot) => Bootstrap.Rendering.Style.GetMaterial(
            Shards.Game.Rendering.Style.StyleSlot.Ground);

        private Room BuildRoom(RoomLayout layout, float originX)
        {
            return RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
                Style = GroundStyle,
            });
        }

        private Room BuildUkiyo(string templateId, float originX)
        {
            var layout = ((LayoutRoomTemplate)UkiyoLayouts.Resolve(templateId)).Layout;
            return BuildRoom(layout, originX);
        }

        private void ApplyUkiyoEnemies() =>
            UkiyoContent.ApplyTo(Combat.Content, UkiyoContent.Load(GameContent.DefaultDataDirectory));

        private EnemyActor SpawnEnemy(string id, Vector3 position) => Bootstrap.Enemies.Spawn(id, position);

        private int KillAllLiving()
        {
            var killed = 0;
            foreach (var enemy in Bootstrap.Enemies.Enemies.Where(e => e && !e.IsDead).ToList())
            {
                enemy.Unit.HurtProtectionDuration = 0f;
                var actor = CombatWorld.ActorOf(enemy.Unit);
                var point = actor != null ? actor.Center : enemy.transform.position;
                var direction = actor != null ? -actor.Facing : Vector3.forward;
                Bootstrap.Combat.ResolveHit(new HitRequest
                {
                    Attacker = Player != null ? Player.Unit : null,
                    Target = enemy.Unit,
                    BaseDamage = enemy.Unit.MaxHealth * 4f + 1000f,
                    Kind = AttackKind.Melee,
                    AttackId = Bootstrap.Combat.Context.NextAttackId(),
                }, point, direction);
                if (enemy.IsDead || enemy.Unit.IsDead) killed++;
            }

            return killed;
        }

        [UnityTest]
        public IEnumerator WarningAlwaysPrecedesSweep_ByAtLeastTwoSeconds()
        {
            using var room = BuildUkiyo(Reefshore, 100f);
            Bootstrap.Enemies.BindRoom(room);
            using var wave = new UkiyoWave(Bootstrap, room, 7UL);
            Assert.That(wave.Phase, Is.EqualTo(UkiyoWavePhase.Calm));

            var warned = 0;
            var swept = 0;
            wave.Warning += () => warned++;
            wave.SweepStarted += () => swept++;

            wave.BeginWarning();
            Assert.That(wave.Phase, Is.EqualTo(UkiyoWavePhase.Warning));
            Assert.That(wave.WarningSeconds, Is.GreaterThanOrEqualTo(2f), "预告必须不少于 2 秒");
            Assert.That(warned, Is.EqualTo(1));

            // 预告要有真实画面:警示带亮着、摆在浪涌来的那一侧场边;浪头已进场但还没隆起。
            var visual = room.PropRoot.Find("Ukiyo Wave");
            Assert.That(visual, Is.Not.Null, "巨浪视觉应挂在房间下");
            var band = visual.Find("Wave Warning");
            var body = visual.Find("Wave Front/Wave Body");
            Assert.That(band, Is.Not.Null);
            Assert.That(body, Is.Not.Null);
            Assert.That(band.gameObject.activeInHierarchy, Is.True, "预告阶段警示带应可见");
            Assert.That(band.lossyScale.y, Is.GreaterThan(1f), "预警带应是立起来的帘幕,而不是贴地平铺");
            Assert.That(body.lossyScale.y, Is.LessThan(0.5f), "预告开始时浪头应该还矮矮的");
            var toBand = Vector3.Dot(band.position - room.Origin, wave.WaveDirection);
            var halfSpan = Mathf.Min(room.Bounds.extents.x, room.Bounds.extents.z);
            Assert.That(toBand, Is.LessThan(-halfSpan * 0.5f), "警示带应摆在浪涌来的那一侧场边(按房间半跨计)");

            // 长帧也不能吞掉预告:从看到预告的这一帧起至少再等 2 秒。
            wave.Tick(1.5f);
            Assert.That(wave.Phase, Is.EqualTo(UkiyoWavePhase.Warning));
            Assert.That(body.lossyScale.y, Is.GreaterThan(0.5f), "浪头应在预告里逐渐隆起");
            wave.Tick(1.2f);
            Assert.That(wave.Phase, Is.EqualTo(UkiyoWavePhase.Sweeping), "2.6 秒预告走完才起浪");
            Assert.That(swept, Is.EqualTo(1));
            Assert.That(wave.WarningSeconds, Is.EqualTo(0f));
            Assert.That(band.gameObject.activeInHierarchy, Is.False, "起浪后警示带应收起");

            // 浪头真的在沿波向前进(读 transform,不是数据字段)。
            var front = visual.Find("Wave Front");
            var frontBefore = Vector3.Dot(front.position - room.Origin, wave.WaveDirection);
            wave.Tick(0.5f);
            var frontAfter = Vector3.Dot(front.position - room.Origin, wave.WaveDirection);
            Assert.That(frontAfter - frontBefore, Is.GreaterThan(FrontAdvanceThreshold),
                "浪头应沿波向前进(速度 × 0.5 秒的 9 米减去 1 米余量,阈值保持原值 8 米)");

            yield return null;
        }

        [UnityTest]
        public IEnumerator OpenUnits_AreHurtedAndKnockedBack_ShieldedUnitsAreNot()
        {
            using var room = BuildUkiyo(Reefshore, 140f);
            ApplyUkiyoEnemies();
            Bootstrap.Enemies.BindRoom(room);

            // 波向 +Z:浪从南边(入口一侧)扫向北边。
            using var wave = new UkiyoWave(Bootstrap, room, 11UL);
            wave.SelectHeading(Vector3.forward);

            var open = SpawnEnemy(UkiyoContent.CrestletId, Local(room, 2f, 0f, -8f));
            var behindReef = SpawnEnemy(UkiyoContent.CrestletId, Local(room, -8f, 0f, 3.6f));
            var onHighGround = SpawnEnemy(UkiyoContent.CrestletId, Local(room, 0f, 1.6f, 11.5f));
            var openStart = open.Actor.Position;
            var behindStart = behindReef.Actor.Position;
            var highStart = onHighGround.Actor.Position;

            // 几何判定:礁石(-8,1 的礁背兽掩体)北侧是浪影,高地在浪高之上。
            Assert.That(wave.IsShielded(Local(room, -8f, 0f, 3.6f)), Is.True, "礁石后应判为安全");
            Assert.That(wave.IsShielded(Local(room, 2f, 0f, -8f)), Is.False, "开阔处不应判为安全");
            Assert.That(wave.IsShielded(Local(room, 0f, 1.6f, 11.5f)), Is.True, "高地上应判为安全");

            wave.BeginSweep();
            for (var i = 0; i < 400 && wave.Phase == UkiyoWavePhase.Sweeping; i++)
            {
                wave.Tick(0.05f);
            }

            Assert.That(wave.Phase, Is.EqualTo(UkiyoWavePhase.Calm), "浪应扫完全场回到平静");
            Assert.That(open.Unit.Health, Is.LessThan(open.Unit.MaxHealth - (UkiyoWave.Damage - 0.1f)), "开阔处的敌人应被巨浪打伤");
            Assert.That(open.Actor.Position.z, Is.GreaterThan(openStart.z + EnemyKnockbackThreshold), "开阔处的敌人应被浪击退(沿波向,阈值保持原值 0.8 米)");
            Assert.That(behindReef.Unit.Health, Is.EqualTo(behindReef.Unit.MaxHealth), "礁石后的敌人不应受伤");
            Assert.That(behindReef.Actor.Position, Is.EqualTo(behindStart), "礁石后的敌人不应被击退");
            Assert.That(onHighGround.Unit.Health, Is.EqualTo(onHighGround.Unit.MaxHealth), "高地上的敌人不应受伤");
            Assert.That(onHighGround.Actor.Position, Is.EqualTo(highStart), "高地上的敌人不应被击退");

            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayerInOpen_IsHurtedByTheWave()
        {
            using var room = BuildUkiyo(Reefshore, 180f);
            ApplyUkiyoEnemies();
            Bootstrap.Enemies.BindRoom(room);
            SpawnPlayer(null, room.PlayerSpawn, room.PlayerSpawnYaw);

            using var wave = new UkiyoWave(Bootstrap, room, 13UL);
            wave.SelectHeading(Vector3.forward);
            var health = Player.Unit.Health;

            // 前提:南滩出生点必须是不挡浪的开阔处,否则用例自我失效;顺手把探测射线打到什么记进日志。
            Assert.That(wave.IsShielded(Player.transform.position), Is.False, "南滩开阔处不应被几何判为安全");
            var probe = Player.transform.position + Vector3.up * UkiyoWave.ReefProbeHeight;
            var rayHits = new RaycastHit[8];
            var hitCount = Physics.RaycastNonAlloc(probe, -wave.WaveDirection, rayHits, 60f);
            Debug.Log($"[UkiyoDiag] player={Player.transform.position} hits=" +
                      string.Join(",", rayHits.Take(hitCount).Select(h => $"{h.collider.name}@{h.distance:F1}")));

            var knockStart = Player.transform.position;
            wave.BeginSweep();
            for (var i = 0; i < 400 && wave.Phase == UkiyoWavePhase.Sweeping; i++)
            {
                wave.Tick(0.05f);
            }

            Assert.That(Player.Unit.Health, Is.LessThan(health - (UkiyoWave.Damage - 0.1f)), "出生在南滩开阔处的玩家应被巨浪打伤");

            // 玩家的击退由 PlayerController 的受迫位移消费(Shove 只推敌人):多走几帧再读 transform。
            for (var f = 0; f < 30; f++)
            {
                yield return null;
            }
            Assert.That(Player.transform.position.z, Is.GreaterThan(knockStart.z + PlayerKnockbackThreshold), "玩家应被巨浪沿波向击退(阈值保持原值 0.4 米)");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Dispose_LeavesNoSceneStateBehind()
        {
            using var room = BuildUkiyo(Reefshore, 220f);
            Bootstrap.Enemies.BindRoom(room);
            var baseline = CountChildren(room.PropRoot);

            var wave = new UkiyoWave(Bootstrap, room, 17UL);
            wave.BeginWarning();
            wave.Tick(0.5f);
            Assert.That(CountChildren(room.PropRoot), Is.GreaterThan(baseline), "布景与巨浪视觉应挂在房间下");
            Assert.That(room.PropRoot.Find("Ukiyo Wave"), Is.Not.Null);
            wave.Dispose();

            // 播放中的销毁要到帧末才生效:先过一帧再查残留。
            yield return null;
            Assert.That(CountChildren(room.PropRoot), Is.EqualTo(baseline), "离房后不应残留场景物体");
            Assert.That(room.PropRoot.Find("Ukiyo Wave"), Is.Null);

            // 残留的回调或滤镜会让下一次进入直接炸掉:再开一个巨浪必须能正常走完一个周期。
            using var again = new UkiyoWave(Bootstrap, room, 17UL);
            again.BeginWarning();
            again.Tick(3f);
            Assert.That(again.Phase, Is.EqualTo(UkiyoWavePhase.Sweeping));
            again.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator EveryMap_Builds_AndPassesNavigationValidation()
        {
            var originX = 600f;
            foreach (var template in UkiyoLayouts.Source.Templates)
            {
                using var room = BuildUkiyo(template.Id, originX);
                originX += room.Bounds.size.x + 160f;
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), template.Id + " 应按核心层比例 ×5 放大");
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, $"模板 {template.Id} 没有通过导航校验:\n" + string.Join("\n", issues));
                if (template.Function == Shards.Game.Rooms.RoomFunction.Combat)
                {
                    Assert.That(room.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8));
                    Assert.That(room.Exits.Count, Is.EqualTo(3));
                }
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator ScaledRooms_SceneryUsesAreaAndPerimeter_AndCoversMidfieldClusters()
        {
            ApplyUkiyoEnemies();
            var originX = 1600f;
            foreach (var template in UkiyoLayouts.Source.Templates.OrderBy(t => t.Id, System.StringComparer.Ordinal))
            {
                var id = template.Id;
                var raw = RoomTestSupport.LoadLayout(id);
                var scaledLayout = ((LayoutRoomTemplate)template).Layout;
                Assert.That(raw.ScaleFactor, Is.EqualTo(1f), id + " 基准布局应为 1:1");
                Assert.That(scaledLayout.ScaleFactor, Is.EqualTo(Factor), id + " 应按核心层比例 ×5 放大");

                using var plain = BuildRoom(raw, originX);
                originX += plain.Bounds.size.x + 180f;
                using var scaled = BuildRoom(scaledLayout, originX);
                originX += scaled.Bounds.size.x + 180f;

                using var plainWave = new UkiyoWave(Bootstrap, plain, 11UL, raw);
                using var scaledWave = new UkiyoWave(Bootstrap, scaled, 11UL, scaledLayout);

                var plainArena = raw.Arena.Size;
                var scaledArena = scaledLayout.Arena.Size;
                var plainArea = plainArena.x * plainArena.y;
                var scaledArea = scaledArena.x * scaledArena.y;
                Assert.That(scaledArea, Is.EqualTo(plainArea * Factor * Factor).Within(0.5f), id + " 面积应 ×25");

                // 布景数量按面积/周长生成且不设上限:潮池、沙纹随面积,泡沫、芦苇随周长。
                Assert.That(plainWave.TideFoamCount, Is.EqualTo(UkiyoScenery.ExpectedTideFoam(1f)), id + " 1× 泡沫数量应按周长推导");
                Assert.That(scaledWave.TideFoamCount, Is.EqualTo(UkiyoScenery.ExpectedTideFoam(Factor)), id + " 5× 泡沫数量应按周长推导");
                Assert.That(scaledWave.TideFoamCount, Is.EqualTo(plainWave.TideFoamCount * 5), id + " 5× 泡沫数量应随周长 ×5");
                Assert.That(plainWave.ShoreReedCount, Is.EqualTo(UkiyoScenery.ExpectedShoreReeds(1f)), id + " 1× 芦苇数量应按周长推导");
                Assert.That(scaledWave.ShoreReedCount, Is.EqualTo(UkiyoScenery.ExpectedShoreReeds(Factor)), id + " 5× 芦苇数量应按周长推导");
                Assert.That(scaledWave.ShoreReedCount, Is.EqualTo(plainWave.ShoreReedCount * 5), id + " 5× 芦苇数量应随周长 ×5");
                Assert.That(plainWave.TidePoolCount, Is.EqualTo(UkiyoScenery.ExpectedTidePools(plainArena)), id + " 1× 潮池数量应按面积推导");
                Assert.That(scaledWave.TidePoolCount, Is.EqualTo(UkiyoScenery.ExpectedTidePools(scaledArena)), id + " 5× 潮池数量应按面积推导");
                Assert.That(scaledWave.TidePoolCount, Is.GreaterThanOrEqualTo(plainWave.TidePoolCount * 18),
                    id + " 5× 潮池数量应随面积成倍增加(面积 ×25)");
                Assert.That(plainWave.SandRippleCount, Is.EqualTo(UkiyoScenery.ExpectedSandRipples(plainArena)), id + " 1× 沙纹数量应按面积推导");
                Assert.That(scaledWave.SandRippleCount, Is.EqualTo(UkiyoScenery.ExpectedSandRipples(scaledArena)), id + " 5× 沙纹数量应按面积推导");
                Assert.That(scaledWave.SandRippleCount, Is.GreaterThanOrEqualTo(plainWave.SandRippleCount * 15),
                    id + " 5× 沙纹数量应随面积成倍增加(面积 ×25)");

                var plainDensity = (plainWave.TidePoolCount + plainWave.SandRippleCount) / plainArea;
                var scaledDensity = (scaledWave.TidePoolCount + scaledWave.SandRippleCount) / scaledArea;
                Assert.That(scaledDensity, Is.GreaterThanOrEqualTo(plainDensity * 0.6f), id + " 放大后地面布景面密度不应明显下降");

                // 中场掩体簇:只有战斗房有;布景复用这些簇中心,簇旁都要有本世界装饰。
                if (template.Function == Shards.Game.Rooms.RoomFunction.Combat)
                {
                    Assert.That(scaledLayout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 战斗房×5 应由核心层生成中场簇");
                    Assert.That(scaledWave.MidfieldClusterCount, Is.EqualTo(scaledLayout.MidfieldClusters.Count), id + " 布景应复用全部核心层中场簇");
                    Assert.That(scaledWave.MidfieldDressingCount, Is.GreaterThanOrEqualTo(scaledLayout.MidfieldClusters.Count), id + " 每个中场簇旁应有本世界装饰");
                    foreach (var cluster in scaledLayout.MidfieldClusters)
                    {
                        var world = scaled.Origin + new Vector3(cluster.x, 0f, cluster.y);
                        var covered = scaledWave.SceneryDecorations.Any(point =>
                        {
                            var dx = point.x - world.x;
                            var dz = point.z - world.z;
                            return dx * dx + dz * dz <= 4.5f * 4.5f;
                        });
                        Assert.That(covered, Is.True, id + $" 中场簇 {cluster} 4.5 米内应有本世界装饰");
                    }

                    // 近场:放大后玩家出生点附近要有成片布景,不能只剩大片空地。
                    var nearest = float.MaxValue;
                    var withinForty = 0;
                    foreach (var point in scaledWave.SceneryDecorations)
                    {
                        var distance = Vector3.Distance(point, scaled.PlayerSpawn);
                        if (distance < nearest) nearest = distance;
                        if (distance <= 40f) withinForty++;
                    }
                    Assert.That(nearest, Is.LessThanOrEqualTo(30f), id + $" 最近布景应在 30 米内,现在 {nearest:0.0} 米");
                    Assert.That(withinForty, Is.GreaterThanOrEqualTo(15), id + " 放大后玩家 40 米内应有成片布景");
                }
                else
                {
                    Assert.That(scaledLayout.MidfieldClusters, Is.Empty, id + " 非战斗房不应被加掩体簇");
                    Assert.That(scaledLayout.Cover.Count, Is.EqualTo(raw.Cover.Count), id + " 非战斗房保持原模板掩体数量");
                    Assert.That(scaledWave.MidfieldClusterCount, Is.Zero, id + " 非战斗房布景不应有中场簇装饰");
                }

                // 地面布景必须落在房间范围内,且用世界空间水彩着色器(不随房间放大而拉伸变粗)。
                foreach (var point in scaledWave.SceneryDecorations)
                {
                    Assert.That(Mathf.Abs(point.x - scaled.Bounds.center.x), Is.LessThanOrEqualTo(scaled.Bounds.extents.x + 0.5f),
                        id + $" 布景 {point} 应在房间水平范围内");
                    Assert.That(Mathf.Abs(point.z - scaled.Bounds.center.z), Is.LessThanOrEqualTo(scaled.Bounds.extents.z + 0.5f),
                        id + $" 布景 {point} 应在房间水平范围内");
                }

                var plainGround = plain.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial;
                var scaledGround = scaled.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial;
                Assert.That(scaledGround.shader.name, Does.Contain("Watercolor"), id + " 地面应走世界空间水彩着色器");
                Assert.That(scaledGround.shader.name, Is.EqualTo(plainGround.shader.name), id);
                Assert.That(scaledGround.HasProperty("_WashScale"), Is.True, id);
                Assert.That(scaledGround.GetFloat("_WashScale"), Is.EqualTo(plainGround.GetFloat("_WashScale")).Within(0.001f),
                    id + " 放大前后地面洗色尺度(米)一致:世界空间取样不依赖 UV 拉伸");
                Assert.That(scaledGround.GetFloat("_PaperGrain"), Is.EqualTo(plainGround.GetFloat("_PaperGrain")).Within(0.001f),
                    id + " 纸纹颗粒强度不随放大改变");

                Debug.Log($"[Shards][Ukiyo][Scenery] {id} scale={scaled.ScaleFactor} foam={plainWave.TideFoamCount}->{scaledWave.TideFoamCount} " +
                          $"pools={plainWave.TidePoolCount}->{scaledWave.TidePoolCount} ripples={plainWave.SandRippleCount}->{scaledWave.SandRippleCount} " +
                          $"reeds={plainWave.ShoreReedCount}->{scaledWave.ShoreReedCount} clusters={scaledLayout.MidfieldClusters.Count} " +
                          $"midfield={scaledWave.MidfieldDressingCount} total={scaledWave.SceneryDecorationCount} " +
                          $"density={plainDensity:0.0000}->{scaledDensity:0.0000} ground={scaledGround.shader.name} washScale={scaledGround.GetFloat("_WashScale")}");
                yield return null;
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator EveryTemplate_BuildsEntersClearsAndSwitches_Cleanly()
        {
            ApplyUkiyoEnemies();
            var templates = UkiyoLayouts.Source.Templates.OrderBy(t => t.Id, System.StringComparer.Ordinal).ToList();
            Assert.That(templates.Count, Is.GreaterThanOrEqualTo(4), "浮世绘应有 3 张战斗 + 1 张休整模板");
            var originX = 3600f;
            var baselineSky = RenderSettings.skybox;

            foreach (var template in templates)
            {
                var id = template.Id;
                var layout = ((LayoutRoomTemplate)template).Layout;
                var raw = RoomTestSupport.LoadLayout(id);
                var room = BuildUkiyo(id, originX);
                originX += room.Bounds.size.x + 200f;
                try
                {
                    Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id + " 房间应 ×5 放大");
                    Assert.That(room.Bounds.size.x, Is.EqualTo(layout.Arena.Size.x).Within(0.05f), id);
                    Assert.That(room.Bounds.size.z, Is.EqualTo(layout.Arena.Size.y).Within(0.05f), id);

                    // 数据校验与搭好后的导航校验都不应拒绝放大后的模板。
                    var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(issues, Is.Empty, id + " 房间校验不应拒绝:\n" + string.Join("\n", issues));
                    if (layout.Function == Shards.Game.Rooms.RoomFunction.Combat)
                    {
                        Assert.That(layout.Cover.Count, Is.GreaterThan(raw.Cover.Count), id + " 战斗房应按面积补掩体");
                        Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 战斗房应有中场簇");
                        Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8),
                            id + " 战斗房出现点不减少且最多补 8 个中场落点");
                    }
                    else
                    {
                        Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), id + " 非战斗房不应被加掩体");
                        Assert.That(layout.MidfieldClusters, Is.Empty, id + " 非战斗房不应被加掩体簇");
                        Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), id + " 非战斗房不应补出现点");
                    }

                    Bootstrap.Enemies.BindRoom(room);
                    SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
                    Views.Enter(ViewModeId.OverTheShoulder, room.CreateViewContext(Player));
                    yield return WaitUntilGrounded();
                    yield return WaitFrames(CameraSettleFrames);

                    using var wave = new UkiyoWave(Bootstrap, room, 31UL, layout);
                    Assert.That(room.PropRoot.Find("Ukiyo Landscape"), Is.Not.Null, id + " 进入房间应挂上浮世绘布景");
                    Assert.That(wave.SceneryDecorationCount, Is.GreaterThan(0), id + " 放大后应有按面积/周长生成的布景");
                    if (layout.Function == Shards.Game.Rooms.RoomFunction.Combat)
                    {
                        var spawns = room.EnemySpawns;
                        for (var i = 0; i < spawns.Count && i < 4; i++)
                        {
                            SpawnEnemy(i % 2 == 0 ? UkiyoContent.ReefbackId : UkiyoContent.CrestletId, spawns[i].Position);
                        }

                        for (var i = 0; i < 12; i++) yield return null;
                        Assert.That(Bootstrap.Enemies.AliveCount, Is.GreaterThan(0), id + " 进入战斗房后应生成敌人");

                        // 清房:逐个结算血量直到场上看不到存活敌人,再确认清房后状态稳定。
                        KillAllLiving();
                        for (var i = 0; i < 30; i++) yield return null;
                        Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, id + " 清房后不应有存活敌人");
                    }
                    else
                    {
                        Assert.That(room.EnemySpawns.Count, Is.Zero, id + " 休整房不应有敌人出现点/敌军");
                        Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, id + " 休整房不应刷出敌人");
                    }

                    // 换房:退出本房间前把规则与场景收干净。
                    wave.Dispose();
                    Views.Exit();
                    Bootstrap.Enemies.Clear();
                    yield return null;
                    Assert.That(RoomValidator.Validate(room, Bootstrap.Tuning.Rooms), Is.Empty, id + " 离房前校验仍应通过");
                    Assert.That(RenderSettings.skybox, Is.EqualTo(baselineSky), id + " 离房后天空盒应还原");
                }
                finally
                {
                    Views.Exit();
                    Bootstrap.Enemies.Clear();
                    if (Player != null) UnityEngine.Object.Destroy(Player.gameObject);
                    room.Dispose();
                }

                yield return null;
                Assert.That(GameObject.Find("Ukiyo Landscape"), Is.Null, id + " 换房后上一间布景不应残留");
                Assert.That(GameObject.Find("Ukiyo Wave"), Is.Null, id + " 换房后巨浪视觉不应残留");
            }

            yield return null;
        }

        /// <summary>把模板布局坐标换算成房间世界坐标(房间建在 origin 偏移上,水平随比例换算)。</summary>
        private static Vector3 Local(Room room, float x, float y, float z)
        {
            // 模板坐标按未放大场地书写；房间按比例放大后，水平坐标跟同一比例走，高度保持角色/地形尺度。
            var s = room.ScaleFactor > 0.01f ? room.ScaleFactor : 1f;
            return room.Origin + new Vector3(x * s, y, z * s);
        }

        private static int CountChildren(Transform root)
        {
            var count = 0;
            foreach (Transform child in root) count++;
            return count;
        }
    }
}
