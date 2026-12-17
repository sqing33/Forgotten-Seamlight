using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Core.Stats;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Input;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 黏土世界"形变"规则(规格 shard-worlds"黏土世界"):集火增伤、停手回弹、玩家受击同规则、
    /// 形变驱动泥团与单位本体、离房零残留。断言全部落在真实数值与真实 Transform 上。
    /// </summary>
    public sealed class ClayWorldTests : GameplayTestBase
    {
        private Room BuildRoom(string templateId = "clay.ots.combat.kiln")
        {
            SpawnPlayer();
            DisablePlayerCrits();
            // 受击保护会让同帧连击被吸收;形变测试要数清每一击,把它关掉让伤害确定。
            Player.Unit.HurtProtectionDuration = 0f;
            var template = ClayLayouts.Resolve(templateId);
            var layout = (template as LayoutRoomTemplate)?.Layout;
            // 房间原点按放大后的场地宽度错开,不写死固定世界坐标。
            var origin = Vector3.right * ((layout != null ? layout.Arena.Size.x : 40f) + 40f);
            return template.Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = origin,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
        }

        [UnityTest]
        public IEnumerator FifthHitHeavierThanFirst_PerTargetStacks_SpringBack_RestoresBaseDamage()
        {
            using (var room = BuildRoom())
            {
                var first = CreateEnemyUnit("clay-a", 500f);
                var second = CreateEnemyUnit("clay-b", 500f);
                var attack = Combat.Context.NextAttackId();
                var bus = Combat.Bus;
                var stages = bus.SubscriberCount<DamageStageEvent>();
                var hits = bus.SubscriberCount<AfterHitEvent>();
                using (var clay = new ClayWorld(Bootstrap, room))
                {
                    var damage = new List<float>();
                    for (var i = 0; i < 5; i++)
                    {
                        damage.Add(Combat.Context.Hits.Resolve(new HitRequest
                        {
                            Attacker = Player.Unit, Target = first, BaseDamage = 20f, AttackId = attack,
                        }).HealthLost);
                    }
                    Assert.That(damage[0], Is.EqualTo(20f).Within(0.001f), "首击无形变,基础伤害");
                    Assert.That(damage[4], Is.EqualTo(28f).Within(0.001f), "第五击已叠四层形变,+40%");
                    for (var i = 1; i < damage.Count; i++)
                    {
                        Assert.That(damage[i], Is.GreaterThan(damage[i - 1]), $"第 {i + 1} 击应比第 {i} 击重");
                    }
                    // 形变跟着目标走:second 没挨过 first 的打,第一击仍按基础伤害结算。
                    Assert.That(Strike(Player.Unit, second, 20f).HealthLost, Is.EqualTo(20f).Within(0.001f));
                    // second 之后按自己的一层算 +10%;first 的层数不会传染给它。
                    Assert.That(Strike(Player.Unit, second, 20f).HealthLost, Is.EqualTo(22f).Within(0.001f));
                    Assert.That(clay.StacksOf(second), Is.EqualTo(2));
                    Assert.That(clay.StacksOf(first), Is.EqualTo(5));
                    // 上限五层:第六击仍按满层算。
                    Assert.That(Strike(Player.Unit, first, 20f).HealthLost, Is.EqualTo(30f).Within(0.001f));
                    // 玩家受击同样累积形变:第二击起承伤放大。
                    Assert.That(Strike(first, Player.Unit, 10f).HealthLost, Is.EqualTo(10f).Within(0.001f));
                    Assert.That(Strike(first, Player.Unit, 10f).HealthLost, Is.EqualTo(11f).Within(0.001f));
                    Assert.That(clay.PlayerStacks, Is.EqualTo(2));

                    // 停手:2.5 秒内不回弹,之后每 0.6 秒退一层。
                    clay.Tick(2.4f);
                    Assert.That(clay.StacksOf(first), Is.EqualTo(5), "停手不足 2.5 秒不回弹");
                    Assert.That(clay.PlayerStacks, Is.EqualTo(2));
                    clay.Tick(0.2f);
                    Assert.That(clay.StacksOf(first), Is.EqualTo(4));
                    Assert.That(clay.PlayerStacks, Is.EqualTo(1));
                    Assert.That(Strike(Player.Unit, first, 20f).HealthLost, Is.EqualTo(28f).Within(0.001f), "四层形变 +40%");
                    // 玩家停受击:完全回弹后承伤恢复基础值。
                    clay.Tick(4.5f);
                    Assert.That(clay.PlayerStacks, Is.Zero);
                    Assert.That(Strike(first, Player.Unit, 10f).HealthLost, Is.EqualTo(10f).Within(0.001f), "回弹后承伤恢复");

                    clay.Dispose();
                    Assert.That(clay.StacksOf(first), Is.Zero);
                    Assert.That(Strike(Player.Unit, first, 20f).HealthLost, Is.EqualTo(20f).Within(0.001f), "离房后形变清零");
                }
                Assert.That(bus.SubscriberCount<DamageStageEvent>(), Is.EqualTo(stages), "事件订阅不残留");
                Assert.That(bus.SubscriberCount<AfterHitEvent>(), Is.EqualTo(hits), "事件订阅不残留");
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator DeformationSquashesNearestMound_AndColliderFollows_VisualAndPassageStayConsistent()
        {
            using (var room = BuildRoom())
            {
                var field = room.Root.Find(ClayMoundField.FieldName);
                Assert.That(field, Is.Not.Null, "黏土房间必须长出泥团场");
                var mounds = field.GetComponentsInChildren<ClayMound>(true);
                Assert.That(mounds.Length, Is.GreaterThanOrEqualTo(4));
                foreach (var mound in mounds)
                {
                    var collider = mound.GetComponent<MeshCollider>();
                    var filter = mound.GetComponent<MeshFilter>();
                    // 视觉与可通行边界同源:同一网格、同一 Transform,缩放即形变。
                    Assert.That(collider, Is.Not.Null);
                    Assert.That(collider.sharedMesh, Is.SameAs(filter.sharedMesh));
                    Assert.That(collider.transform, Is.SameAs(mound.transform));
                    Assert.That(mound.transform.localScale, Is.EqualTo(Vector3.one).Within(0.001f), "初始未形变");
                }

                var nearest = mounds.OrderBy(m => (m.transform.position - room.PlayerSpawn).sqrMagnitude).First();
                var colliderBefore = nearest.GetComponent<MeshCollider>().bounds;

                using (var clay = new ClayWorld(Bootstrap, room))
                {
                    // 把玩家本体挪进黏土房间:泥团按"离单位最近"绑定,正式游玩时玩家本就在房里。
                    Player.Teleport(room.PlayerSpawn);
                    var enemy = CreateEnemyUnit("clay-visual", 500f);
                    for (var i = 0; i < 3; i++) Strike(enemy, Player.Unit, 8f);
                    Assert.That(clay.PlayerStacks, Is.EqualTo(3));

                    // 让形变动画走完:泥团每秒追 6 层,0.5 秒足够拍到三层。
                    for (var frame = 0; frame < 30; frame++) clay.Tick(1f / 60f);

                    var deformed = mounds.Count(m => m.transform.localScale.y < 0.999f);
                    Assert.That(deformed, Is.EqualTo(1), "只有离玩家最近的泥团被拍");
                    Assert.That(nearest.transform.localScale.y, Is.EqualTo(1f - ClayMound.HeightPerLevel * 3f).Within(0.02f));
                    Assert.That(nearest.transform.localScale.x, Is.EqualTo(1f + ClayMound.RadiusPerLevel * 3f).Within(0.02f));

                    // Collider 边界随形变收缩/外扩:可用空间真的变了。
                    Physics.SyncTransforms();
                    var colliderAfter = nearest.GetComponent<MeshCollider>().bounds;
                    Assert.That(colliderAfter.size.y, Is.LessThan(colliderBefore.size.y - 0.05f), "泥团变矮, Collider 同步");
                    Assert.That(colliderAfter.extents.x, Is.GreaterThan(colliderBefore.extents.x), "泥团挤出, 半径同步变大");

                    // 玩家本体也被捏小一点。
                    var playerActor = CombatWorld.ActorOf(Player.Unit);
                    Assert.That(playerActor, Is.Not.Null);
                    Assert.That(playerActor.transform.localScale.y, Is.LessThan(0.97f), "玩家受击累积形变,本体捏小");

                    // 停手回弹:外形与碰撞恢复原状。
                    clay.Tick(4.5f);
                    for (var frame = 0; frame < 60; frame++) clay.Tick(1f / 60f);
                    Assert.That(clay.PlayerStacks, Is.Zero);
                    Assert.That(nearest.transform.localScale, Is.EqualTo(Vector3.one).Within(0.001f), "回弹后恢复原形");
                    Assert.That(playerActor.transform.localScale, Is.EqualTo(Vector3.one).Within(0.001f));
                    Physics.SyncTransforms();
                    var colliderRestored = nearest.GetComponent<MeshCollider>().bounds;
                    Assert.That(colliderRestored.size.y, Is.EqualTo(colliderBefore.size.y).Within(0.01f));
                }
            }
            // 离房不残留:房间销毁后泥团场消失。
            yield return null;
            yield return null;
            Assert.That(Object.FindObjectsByType<ClayMound>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length,
                Is.Zero, "离房后不得残留泥团");
            yield return null;
        }

        /// <summary>
        /// 独立试玩入口(-shardsClayDemo)的定向验收:从启动对象真正走进黏土房间、
        /// 过房间校验、完成视角过渡、接管输入,规则在实机状态里生效,离房零残留。
        /// </summary>
        [UnityTest]
        public IEnumerator ClayDemoEntry_EntersRoom_HandsControl_RuleLive_ZeroResidueOnLeave()
        {
            var bus = Combat.Bus;
            var stages = bus.SubscriberCount<DamageStageEvent>();
            var hits = bus.SubscriberCount<AfterHitEvent>();
            var shots = bus.SubscriberCount<ShotFiredEvent>();
            var phases = bus.SubscriberCount<AttackPhaseChangedEvent>();
            // 环境设置的原样记录:离房时天空、主光与环境光都要还原。
            // 模拟一个开着雾的进程进黏土房:离房时雾开关必须原样还原。
            RenderSettings.fog = true;
            var oldSky = RenderSettings.skybox;
            var oldSun = RenderSettings.sun;
            var oldAmbient = RenderSettings.ambientSkyColor;
            var oldFog = RenderSettings.fog;

            ClayContent.Apply(Bootstrap);
            var demo = Bootstrap.gameObject.AddComponent<ClayDemo>();
            demo.Begin(Bootstrap, ClayDemo.DefaultTemplate);

            var frames = 0;
            while (!demo.Ready && frames++ < 2400) yield return null;
            Assert.That(demo.Ready, Is.True, "试玩入口没有到达就绪状态:房间搭建、校验、视角过渡或输入接管有一步失败");
            Assert.That(demo.Room, Is.Not.Null, "黏土房间没有搭出来");
            Assert.That(demo.World, Is.Not.Null, "形变规则没有挂上");
            Assert.That(demo.Player, Is.Not.Null);
            Assert.That(demo.Player.Controller.enabled, Is.True, "进房后玩家控制器应当被接管");
            Assert.That(Bootstrap.Input.Mode, Is.EqualTo(InputMode.Gameplay), "输入应移交游玩模式");
            Assert.That(Object.FindObjectsByType<ClayMound>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length,
                Is.GreaterThan(0), "黏土房间里应当长出泥团场");

            // 可操作:W 键真的让角色动起来。
            var start = demo.Player.Position;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(1f);
            Release(Keyboard.wKey);
            yield return WaitFrames(10);
            var moved = demo.Player.Position - start;
            Assert.That(moved.magnitude, Is.GreaterThan(0.4f),
                $"进房后 W 键应当让角色移动(位移 {moved.magnitude:F3}m,起点 {start},终点 {demo.Player.Position})");

            // 规则生效:对同一泥团连续命中叠形变,伤害随层数上涨。
            // 原 1:1 模板里泥团出现在玩家右侧 5 m;×5 房间按房间比例换算到相对同一位置。
            var lump = Bootstrap.Enemies.Spawn("enemy.clay_lump",
                demo.Player.Position + Vector3.right * (5f * Mathf.Max(1f, demo.Room.ScaleFactor))).Unit;
            Assert.That(lump, Is.Not.Null, "泥团敌人应当能生成");
            lump.HurtProtectionDuration = 0f;
            demo.Player.Unit.Stats.SetBase(StatIds.CritChance, 0f);
            var first = Strike(demo.Player.Unit, lump, 20f).HealthLost;
            var second = Strike(demo.Player.Unit, lump, 20f).HealthLost;
            Assert.That(first, Is.EqualTo(20f).Within(0.001f), "首击无形变,基础伤害");
            Assert.That(second, Is.EqualTo(22f).Within(0.001f), "第二击一层形变 +10%");
            Assert.That(demo.World.StacksOf(lump), Is.EqualTo(2));

            // 预警可辨:泥团朝玩家张开扇形预警,读真实 transform——扇形朝 +Z 张开,朝向必须对着玩家。
            var lumpActor = CombatWorld.ActorOf(lump);
            var playerActor = CombatWorld.ActorOf(demo.Player.Unit);
            var toPlayer = playerActor.Center - lumpActor.Center;
            toPlayer.y = 0f;
            var facing = toPlayer.normalized;
            var warning = Bootstrap.Enemies.Warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Sector,
                Position = lumpActor.Center,
                Direction = facing,
                Radius = 4.5f,
                Angle = 70f,
                Duration = 8f,
                Parryable = true,
                Source = lumpActor,
            });
            Assert.That(warning, Is.Not.Null, "预警应当能显示");
            Assert.That(warning.Mark, Is.Not.Null, "前提:预警地面标记已创建");
            Assert.That(Vector3.Dot(warning.Mark.transform.forward, facing), Is.GreaterThan(0.99f),
                "扇形预警必须朝玩家张开");
            var markPlanar = warning.Mark.transform.position;
            markPlanar.y = 0f;
            var lumpPlanar = lumpActor.Center;
            lumpPlanar.y = 0f;
            Assert.That(Vector3.Distance(markPlanar, lumpPlanar), Is.LessThan(1.5f), "预警应落在出招的泥团脚下");

            // 离房:销毁演示入口,泥团场、敌人、预警、视角、输入、环境与事件订阅都不留。
            Object.Destroy(demo);
            yield return null;
            yield return null;
            yield return null;
            Assert.That(Object.FindObjectsByType<ClayMound>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length,
                Is.Zero, "离房后不得残留泥团");
            Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, "离房后敌人应清空");
            Assert.That(Object.FindObjectsByType<EnemyActor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length,
                Is.Zero, "离房后不应残留敌人本体");
            Assert.That(GameObject.Find("Warning Sector"), Is.Null, "离房后预警应清除");
            Assert.That(Bootstrap.Input.Mode, Is.EqualTo(InputMode.Ui), "离房后输入模式应还原");
            Assert.That(Bootstrap.Views.IsActive, Is.False, "离房后视角档位应退出");
            Assert.That(RenderSettings.skybox, Is.SameAs(oldSky), "离房后天空盒应还原");
            Assert.That(RenderSettings.sun, Is.SameAs(oldSun), "离房后主光应还原");
            Assert.That(RenderSettings.ambientSkyColor, Is.EqualTo(oldAmbient), "离房后环境光应还原");
            Assert.That(RenderSettings.fog, Is.EqualTo(oldFog), "离房后雾开关应还原");
            Assert.That(bus.SubscriberCount<DamageStageEvent>(), Is.EqualTo(stages),
                $"形变事件订阅不残留(DamageStage 现 {bus.SubscriberCount<DamageStageEvent>()} / 基线 {stages})");
            Assert.That(bus.SubscriberCount<AfterHitEvent>(), Is.EqualTo(hits),
                $"形变事件订阅不残留(AfterHit 现 {bus.SubscriberCount<AfterHitEvent>()} / 基线 {hits})");
            Assert.That(bus.SubscriberCount<ShotFiredEvent>(), Is.EqualTo(shots),
                $"携带武器退订不残留(ShotFired 现 {bus.SubscriberCount<ShotFiredEvent>()} / 基线 {shots})");
            Assert.That(bus.SubscriberCount<AttackPhaseChangedEvent>(), Is.EqualTo(phases),
                $"携带武器退订不残留(AttackPhase 现 {bus.SubscriberCount<AttackPhaseChangedEvent>()} / 基线 {phases})");
            yield return null;
        }
    }
}
