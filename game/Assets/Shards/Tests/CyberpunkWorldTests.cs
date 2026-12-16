using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>骇入规则的验收:电闸联动、骇入翻转与冷却、过载改写与烧毁、炮塔真实开火、离房不残留。</summary>
    public sealed class CyberpunkWorldTests : GameplayTestBase
    {
        private const float OriginX = 600f;

        private Room _room;
        private CyberpunkWorld _world;

        [TearDown]
        public void TearDownCyber()
        {
            _world?.Dispose();
            _world = null;
            _room?.Dispose();
            _room = null;
        }

        private CyberpunkWorld BuildWorld(string templateId = "cyberpunk.ots.combat.neon-market")
        {
            SpawnPlayer();
            var issues = new List<ContentIssue>();
            var source = CyberpunkContent.LoadTemplates(Bootstrap.Tuning.Rooms, issues);
            Assert.That(issues, Is.Empty);
            var template = source.Find(templateId);
            Assert.That(template, Is.Not.Null);
            _room = template.Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * OriginX,
            });
            Bootstrap.Enemies.BindRoom(_room);
            _world = new CyberpunkWorld(Bootstrap, _room, ((LayoutRoomTemplate)template).Layout, 5);
            return _world;
        }

        /// <summary>闸门面板的碰撞体;不用 GetComponentInChildren,避免摸到同层级待销毁的装饰碰撞体。</summary>
        private static BoxCollider PanelCollider(CyberShutter shutter) => shutter.transform.Find("Panel").GetComponent<BoxCollider>();

        [UnityTest]
        public IEnumerator BreakerTogglesZoneShuttersAndTurretPower()
        {
            var world = BuildWorld();
            Assert.That(world.Breakers.Count, Is.EqualTo(2));
            Assert.That(world.Shutters.Count, Is.EqualTo(2));
            Assert.That(world.Turrets.Count, Is.EqualTo(4));
            foreach (var shutter in world.Shutters)
            {
                Assert.That(shutter.IsOpen, Is.False, "初始闸门落下封巷");
                Assert.That(PanelCollider(shutter).enabled, Is.True, "关闭的闸门要挡人挡弹");
            }

            foreach (var turret in world.Turrets) Assert.That(turret.Online, Is.False, "断电炮塔不开火");
            var registered = Bootstrap.Interactions.Items.Count(item => item is CyberDeviceBase);
            Assert.That(registered, Is.EqualTo(6), "电闸与炮塔登记为可交互物,闸门不登记");

            var west = world.Breakers[0];
            west.Interact(null);
            Assert.That(west.Powered, Is.True);
            foreach (var shutter in world.Shutters.Where(s => s.Zone == west.Zone))
            {
                Assert.That(shutter.IsOpen, Is.True);
                Assert.That(PanelCollider(shutter).enabled, Is.False, "升起的闸门放行");
            }

            foreach (var turret in world.Turrets.Where(t => t.Zone == west.Zone)) Assert.That(turret.Online, Is.True);
            foreach (var turret in world.Turrets.Where(t => t.Zone != west.Zone)) Assert.That(turret.Online, Is.False);

            west.Interact(null);
            Assert.That(west.Powered, Is.False);
            foreach (var shutter in world.Shutters.Where(s => s.Zone == west.Zone)) Assert.That(shutter.IsOpen, Is.False);
            foreach (var turret in world.Turrets.Where(t => t.Zone == west.Zone)) Assert.That(turret.Online, Is.False);
            yield break;
        }

        [UnityTest]
        public IEnumerator HackFlipsAllegianceWithCooldown()
        {
            var world = BuildWorld();
            var turret = world.Turrets[0];
            world.Breakers[0].Interact(null);
            Assert.That(turret.Online, Is.True);
            Assert.That(turret.Allegiance, Is.EqualTo(CyberTurretAllegiance.Enemy));
            Assert.That(turret.IsAvailable, Is.True);
            Assert.That(turret.Hack(), Is.True);
            Assert.That(turret.Allegiance, Is.EqualTo(CyberTurretAllegiance.Player));
            Assert.That(turret.IsAvailable, Is.False, "骇入后进入冷却");
            Assert.That(turret.Hack(), Is.False, "冷却中不能再骇入");
            world.Tick(CyberTurret.HackCooldownSeconds + 0.1f);
            Assert.That(turret.Hack(), Is.True);
            Assert.That(turret.Allegiance, Is.EqualTo(CyberTurretAllegiance.Enemy));
            yield break;
        }

        [UnityTest]
        public IEnumerator OverloadFlipsThenBurnsOutAndRespectsRadius()
        {
            var world = BuildWorld();
            var near = world.Turrets[0];
            var far = world.Turrets[2];
            world.Breakers[0].Interact(null);
            world.Breakers[1].Interact(null);
            var affected = world.OverloadAt(near.transform.position + Vector3.up * 0.5f, CyberpunkWorld.OverloadRadius);
            Assert.That(affected, Is.EqualTo(1));
            Assert.That(near.Allegiance, Is.EqualTo(CyberTurretAllegiance.Player), "第一次过载改写归属");
            Assert.That(near.BurnedOut, Is.False);
            Assert.That(far.Allegiance, Is.EqualTo(CyberTurretAllegiance.Enemy), "半径外不受影响");
            world.OverloadAt(near.transform.position, CyberpunkWorld.OverloadRadius);
            Assert.That(near.BurnedOut, Is.True, "第二次过载烧毁");
            Assert.That(near.CanFire, Is.False);
            Assert.That(near.IsAvailable, Is.False, "烧毁的炮塔不能再骇入");
            Assert.That(near.Overload(), Is.False, "烧毁后过载无效");
            yield break;
        }

        [UnityTest]
        public IEnumerator TurretShootsHostileEnemiesOnly()
        {
            var world = BuildWorld();
            var turret = world.Turrets[0];
            world.Breakers[0].Interact(null);
            var muzzleSide = turret.transform.position + Vector3.forward * 4f;

            // 敌方归属:炮塔打玩家不打追击者(玩家在场外很远,够不着)。
            var chaserBefore = Bootstrap.Enemies.Spawn("enemy.chaser", muzzleSide);
            yield return new WaitForSeconds(1.6f);
            Assert.That(chaserBefore.Unit.Health, Is.EqualTo(chaserBefore.Unit.MaxHealth), "敌对炮塔不误伤同阵营");

            // 骇入改归属后:同一座炮塔开始打敌人。
            turret.Hack();
            Assert.That(turret.Allegiance, Is.EqualTo(CyberTurretAllegiance.Player));
            var chaser = Bootstrap.Enemies.Spawn("enemy.chaser", muzzleSide);
            var beforeTotal = chaserBefore.Unit.Health + chaser.Unit.MaxHealth;
            yield return new WaitForSeconds(1.8f);
            Assert.That(chaserBefore.Unit.Health + chaser.Unit.Health, Is.LessThan(beforeTotal), "我方炮塔真实命中敌人");
            yield break;
        }

        [UnityTest]
        public IEnumerator WaspGetsPulseComponentAndRewritesTurrets()
        {
            var world = BuildWorld();
            CyberpunkContent.EnsureWasp(Bootstrap.Combat.Content);
            var turret = world.Turrets[0];
            world.Breakers[0].Interact(null);
            var wasp = Bootstrap.Enemies.Spawn(CyberpunkContent.WaspId, turret.transform.position + Vector3.right * 3f);
            Assert.That(wasp, Is.Not.Null);
            var component = wasp.GetComponent<OverloadWasp>();
            Assert.That(component, Is.Not.Null, "过载蜂生成后挂上改写脉冲组件");
            component.Pulse();
            Assert.That(turret.Allegiance, Is.EqualTo(CyberTurretAllegiance.Player), "脉冲改写半径内炮塔归属");
            component.Pulse();
            Assert.That(turret.BurnedOut, Is.True, "两次脉冲烧毁炮塔");
            yield break;
        }

        [UnityTest]
        public IEnumerator DisposeLeavesNoResidueAndRebuildIsFresh()
        {
            var world = BuildWorld();
            var breaker = world.Breakers[0];
            breaker.Interact(null);
            Assert.That(Bootstrap.Interactions.Items.Count(item => item is CyberDeviceBase), Is.EqualTo(6), "2 电闸 + 4 炮塔登记");
            Assert.That(CyberpunkWorld.Current, Is.SameAs(world));

            world.Dispose();
            Assert.That(CyberpunkWorld.Current, Is.Null);
            Assert.That(Bootstrap.Interactions.Items.Count(item => item is CyberDeviceBase), Is.EqualTo(0), "离房注销全部交互机关");

            var issues = new List<ContentIssue>();
            var source = CyberpunkContent.LoadTemplates(Bootstrap.Tuning.Rooms, issues);
            var template = source.Find("cyberpunk.ots.combat.neon-market");
            var fresh = new CyberpunkWorld(Bootstrap, _room, ((LayoutRoomTemplate)template).Layout, 9);
            try
            {
                Assert.That(CyberpunkWorld.Current, Is.SameAs(fresh));
                foreach (var shutter in fresh.Shutters) Assert.That(shutter.IsOpen, Is.False, "重进房间闸门重新落下");
                foreach (var turret in fresh.Turrets)
                {
                    Assert.That(turret.Online, Is.False);
                    Assert.That(turret.BurnedOut, Is.False);
                    Assert.That(turret.Allegiance, Is.EqualTo(CyberTurretAllegiance.Enemy));
                }

                foreach (var b in fresh.Breakers) Assert.That(b.Powered, Is.False);
            }
            finally
            {
                fresh.Dispose();
            }

            yield break;
        }
    }
}
