using System.Collections;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Input;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>敦煌"飞天"规则的实跑验证:跳跃高度、滑翔、空中加成、飘带灵、离房清理与试玩入口。</summary>
    public sealed class DunhuangWorldTests : GameplayTestBase
    {
        private const string FirstMap = "dunhuang.ots.combat.niche-court";

        private Room BuildDunhuangRoom(string templateId = FirstMap, float originX = 300f)
        {
            var layout = DunhuangLayouts.Resolve(templateId).Layout;
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });
            var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
            Assert.That(issues, Is.Empty, $"{templateId}: " + RoomTestSupport.Describe(issues));
            return room;
        }

        [UnityTest]
        public IEnumerator Flight_RaisesTheJump_AndGlidingCapsTheFall()
        {
            SpawnPlayer();
            using var room = BuildDunhuangRoom();
            var baseGravity = Player.Motor.Settings.Gravity;
            var baseJump = Player.Motor.Settings.JumpHeight;
            Player.Teleport(room.PlayerSpawn);
            yield return WaitUntilGrounded();

            using (var world = new DunhuangWorld(Bootstrap, room, Player))
            {
                Assert.That(Player.Motor.Settings.Gravity, Is.LessThan(baseGravity), "洞里重力应当降低");
                Assert.That(Player.Motor.Settings.JumpHeight, Is.GreaterThan(baseJump), "跳跃应当更高");

                // 跳跃顶点实measure。
                Assert.That(Player.Motor.TryJump(), Is.True);
                var apex = 0f;
                for (var i = 0; i < 300 && !Player.Motor.IsGrounded; i++)
                {
                    world.Tick(1f / 60f);
                    Player.Motor.Simulate(Vector3.zero, 1f / 60f);
                    Physics.SyncTransforms();
                    apex = Mathf.Max(apex, Player.Position.y - room.PlayerSpawn.y);
                }
                Assert.That(apex, Is.GreaterThanOrEqualTo(2.2f), $"飞天跳跃顶点应接近 {DunhuangWorld.WorldJumpHeight} 米,实测 {apex:0.##}");

                // 滑翔:按住跳跃下落被明显托慢。
                Player.Teleport(room.PlayerSpawn + Vector3.up * 3f);
                Player.Motor.Simulate(Vector3.zero, 0.02f);
                Assert.That(Player.Motor.IsGrounded, Is.False);
                world.GlideHeldOverride = () => true;
                var before = Player.Position.y;
                for (var i = 0; i < 30; i++)
                {
                    world.Tick(1f / 60f);
                    Player.Motor.Simulate(Vector3.zero, 1f / 60f);
                    Physics.SyncTransforms();
                }
                var glideFall = before - Player.Position.y;
                Assert.That(world.Gliding, Is.True);
                Assert.That(glideFall, Is.LessThan(0.9f), $"滑翔应飘落,半秒只落了 {glideFall:0.##} 米");

                // 松手即止,重力回到敦煌基准。
                world.GlideHeldOverride = null;
                world.Tick(1f / 60f);
                Assert.That(world.Gliding, Is.False);
                Assert.That(Player.Motor.Settings.Gravity, Is.EqualTo(DunhuangWorld.WorldGravity).Within(0.001f));
            }

            // 离房还原成常态重力与跳跃。
            Assert.That(Player.Motor.Settings.Gravity, Is.EqualTo(baseGravity).Within(0.001f));
            Assert.That(Player.Motor.Settings.JumpHeight, Is.EqualTo(baseJump).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator AirAttacks_DealBonusDamage_ForPlayerAndGlidingSpirit()
        {
            SpawnPlayer();
            DisablePlayerCrits();
            using var room = BuildDunhuangRoom();
            var issues = DunhuangContent.LoadEnemiesInto(Bootstrap.Combat.Content);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            Player.Teleport(room.PlayerSpawn);
            yield return WaitUntilGrounded();
            var target = CreateEnemyUnit("dummy", 500f);

            using (var world = new DunhuangWorld(Bootstrap, room, Player))
            {
                // 地面同招:无加成。
                Assert.That(Strike(Player.Unit, target, 20f).HealthLost, Is.EqualTo(20f).Within(0.01f));

                // 空中同招:加成。
                Player.Teleport(Player.Position + Vector3.up * 1.2f);
                Player.Motor.Simulate(Vector3.zero, 0.02f);
                Assert.That(Player.Motor.IsGrounded, Is.False);
                Assert.That(Strike(Player.Unit, target, 20f).HealthLost,
                    Is.EqualTo(20f * DunhuangWorld.AirDamageMultiplier).Within(0.01f));

                // 飘带灵滑翔中出手:同一套加成。
                Bootstrap.Enemies.BindRoom(room);
                var spirit = Bootstrap.Enemies.Spawn(DunhuangContent.RibbonEnemyId, room.PlayerSpawn + Vector3.right * 8f);
                var ribbon = spirit.GetComponent<DunhuangRibbonSpirit>();
                Assert.That(ribbon, Is.Not.Null, "敦煌世界应自动挂上飘带灵行为");
                var frames = 0;
                while (!ribbon.Gliding && frames++ < 300) yield return null;
                Assert.That(ribbon.Gliding, Is.True, "飘带灵悬空滑翔");
                Assert.That(Strike(spirit.Unit, Player.Unit, 20f).HealthLost,
                    Is.EqualTo(20f * DunhuangWorld.AirDamageMultiplier).Within(0.01f));
            }

            // 离房后加成消失。
            Assert.That(Strike(Player.Unit, target, 20f).HealthLost, Is.EqualTo(20f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator RoomExit_LeavesNoDunhuangState()
        {
            var issues = DunhuangContent.LoadEnemiesInto(Bootstrap.Combat.Content);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            SpawnPlayer();
            using var room = BuildDunhuangRoom();
            var oldSky = RenderSettings.skybox;
            var bus = Bootstrap.Combat.Bus;
            var stages = bus.SubscriberCount<DamageStageEvent>();
            Player.Teleport(room.PlayerSpawn);
            yield return WaitUntilGrounded();

            var world = new DunhuangWorld(Bootstrap, room, Player);
            Bootstrap.Enemies.BindRoom(room);
            Bootstrap.Enemies.Spawn(DunhuangContent.RibbonEnemyId, room.PlayerSpawn + Vector3.right * 6f);
            yield return null;
            Assert.That(room.PropRoot.Find("Dunhuang Scenery"), Is.Not.Null);
            Assert.That(RenderSettings.skybox, Is.Not.EqualTo(oldSky), "敦煌天空应当接管");

            world.Dispose();
            yield return null;
            Assert.That(RenderSettings.skybox, Is.EqualTo(oldSky), "离房还原天空");
            Assert.That(room.PropRoot.Find("Dunhuang Scenery"), Is.Null, "离房不残留装饰");
            Assert.That(bus.SubscriberCount<DamageStageEvent>(), Is.EqualTo(stages), "离房退订全部事件");

            // 离房后再放飘带灵,不再挂行为、不再吃加成。
            Bootstrap.Enemies.Clear();
            var stray = Bootstrap.Enemies.Spawn(DunhuangContent.RibbonEnemyId, room.PlayerSpawn + Vector3.right * 6f);
            yield return null;
            Assert.That(stray.GetComponent<DunhuangRibbonSpirit>(), Is.Null);
            Bootstrap.Enemies.Clear();
            room.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator EveryPackTemplate_BuildsAndValidates()
        {
            var originX = 400f;
            foreach (var id in DunhuangLayouts.CombatTemplateIds())
            {
                var room = BuildDunhuangRoom(id, originX);
                room.Dispose();
                originX += 100f;
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator PlaytestEntry_EntersRoom_SpawnsSpirits_AndCleansUp()
        {
            var issues = DunhuangContent.LoadEnemiesInto(Bootstrap.Combat.Content);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            var harness = DunhuangPlaytest.Install(Bootstrap);
            var frames = 0;
            while (!harness.Entered && frames++ < 900) yield return null;
            Assert.That(harness.Entered, Is.True, "试玩入口应能实际进入房间");
            Assert.That(harness.TemplateId, Is.EqualTo(FirstMap));
            Assert.That(harness.Room, Is.Not.Null);
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(8), "八出现点应全部放出飘带灵");
            Assert.That(harness.Player.Weapons.Held, Is.Not.Null, "初始武器应已发放");
            Assert.That(Bootstrap.Input.Mode, Is.EqualTo(InputMode.Gameplay));

            harness.Shutdown();
            yield return null;
            Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(0), "收尾应清空敌人");
        }
    }
}
