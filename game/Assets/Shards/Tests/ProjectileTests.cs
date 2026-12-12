using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Stats;
using Shards.Game.Movement;
using Shards.Game.Projectiles;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 8.2:对象池化的投射物系统(射线步进、遵守活动空间约束、穿透、被弹反后改变阵营与方向、清房时清除),
    /// 并响应规则核心的"请求生成投射物"与"范围效果"事件。
    /// </summary>
    public sealed class ProjectileTests : GameplayTestBase
    {
        private const float ShotDamage = 10f;

        private ProjectileSystem Projectiles => Bootstrap.Projectiles;

        /// <summary>任务 8.2 的验收"直线命中":投射物沿发射方向匀速直线飞行,碰到目标时造成一次伤害并消失;飞得再快也不会穿过目标。</summary>
        [UnityTest]
        public IEnumerator Projectile_FiredStraightAtATarget_FliesInALineAndHitsIt()
        {
            yield return SpawnPlayerAtCentre();
            var dummy = TestDummy.Create(Combat, new Vector3(0f, Arena.FloorHeight, 10f), "target");
            var ends = new List<ProjectileEndReason>();
            Projectiles.Despawned += (_, reason) => ends.Add(reason);

            var origin = Player.AimOrigin;
            var projectile = Fire(Player.Unit, origin, Vector3.forward, speed: 20f);
            Assert.That(projectile, Is.Not.Null);
            Assert.That(projectile.Position, Is.EqualTo(origin));
            Assert.That(Projectiles.Active, Is.EquivalentTo(new[] { projectile }));

            var previous = projectile.Position;
            var steps = 0;
            while (projectile.IsFlying)
            {
                yield return null;
                if (!projectile.IsFlying)
                {
                    break;
                }

                var step = projectile.Position - previous;
                Assert.That(step.x, Is.EqualTo(0f).Within(1e-4f), "直线飞行:不偏离发射方向。");
                Assert.That(step.y, Is.EqualTo(0f).Within(1e-4f));
                Assert.That(step.z, Is.EqualTo(20f * FrameSeconds).Within(1e-3f), "按飞行速度匀速前进。");
                Assert.That(dummy.Hits, Is.Empty, "还没飞到之前不会命中。");
                previous = projectile.Position;
                steps++;
            }

            Assert.That(steps, Is.GreaterThan(20), "前提:飞了不止一两帧。");
            Assert.That(dummy.DamagingHits, Is.EqualTo(1));
            Assert.That(dummy.DamageTaken, Is.EqualTo(ShotDamage));
            Assert.That(dummy.Hits[0].Hit.Projectile, Is.SameAs(projectile.State), "命中参数来自这一发投射物的规则部分。");
            Assert.That(ends, Is.EqualTo(new[] { ProjectileEndReason.HitTarget }), "没有穿透数的投射物命中后消失。");
            Assert.That(Projectiles.Active, Is.Empty);
            Assert.That(projectile.gameObject.activeSelf, Is.False, "回到对象池。");

            // 射线步进:一帧飞好几米的投射物也不会"跳过"目标。
            var fast = Fire(Player.Unit, origin, Vector3.forward, speed: 400f);
            yield return WaitFrames(3);
            Assert.That(fast.IsFlying, Is.False);
            Assert.That(dummy.DamagingHits, Is.EqualTo(2));
        }

        /// <summary>
        /// 任务 8.2 的验收"穿透三个排成一线的目标";weapons"枪"/场景"蓄能弹穿透":朝排成一线的三个敌人释放武器技能,
        /// 蓄能弹依次穿过并伤害这三个敌人。用 weapons.json 里的步枪,投射物来自规则核心的生成请求。
        /// </summary>
        [UnityTest]
        public IEnumerator ChargedShot_FiredAtThreeTargetsInALine_PiercesAndDamagesAllThree()
        {
            yield return SpawnPlayerAtCentre();
            var rifle = Player.Weapons.Give("weapon.rifle");
            var skill = rifle.Def.Skill;
            Assert.That(skill.Projectile.Pierce, Is.GreaterThanOrEqualTo(2), "前提:蓄能弹的穿透数够穿三个目标。");
            var line = new[] { 4f, 6f, 8f }
                .Select(z => TestDummy.Create(Combat, new Vector3(0f, Arena.FloorHeight, z), $"line-{z}"))
                .ToArray();
            var order = new List<string>();
            var ends = new List<ProjectileEndReason>();
            Projectile charged = null;
            Projectiles.Spawned += spawned => charged = spawned;
            Projectiles.Hit += (_, delivery) => order.Add(delivery.Target.Unit.Id);
            Projectiles.Despawned += (_, reason) => ends.Add(reason);

            yield return Tap(Keyboard.qKey);
            yield return WaitGameSeconds(skill.Timeline.Windup + FrameSeconds * 3f);
            Assert.That(charged, Is.Not.Null, "武器技能进入生效窗口时生成蓄能弹。");
            Assert.That(charged.State.Action, Is.EqualTo(AttackAction.WeaponSkill));
            Assert.That(charged.Spec.Speed, Is.EqualTo(skill.Projectile.Speed), "飞行参数取自武器数据。");
            Assert.That(charged.Spec.Radius, Is.EqualTo(skill.Projectile.Radius));
            Assert.That(charged.Spec.Range, Is.EqualTo(skill.Projectile.Range));
            Assert.That(Vector3.Angle(charged.Direction, Vector3.forward), Is.LessThanOrEqualTo(rifle.Def.Spread + 0.01f), "沿瞄准方向飞出,偏差不超过武器的散布。");

            yield return WaitGameSeconds(1.2f);
            var expected = rifle.Damage * skill.Timeline.DamageScale;
            foreach (var dummy in line)
            {
                Assert.That(dummy.DamagingHits, Is.EqualTo(1), $"{dummy.Unit.Id} 应该被蓄能弹穿过并伤害一次。");
                Assert.That(dummy.DamageTaken, Is.EqualTo(expected).Within(1e-3f));
            }

            Assert.That(order, Is.EqualTo(new[] { "line-4", "line-6", "line-8" }), "依次穿过。");
            Assert.That(ends, Has.Count.EqualTo(1));
            Assert.That(ends[0], Is.Not.EqualTo(ProjectileEndReason.HitTarget), "三个目标都没有把它拦下来。");
        }

        /// <summary>任务 8.2"穿透":穿透数决定命中第一个目标之后还能再穿过几个;用完就消失。</summary>
        [UnityTest]
        public IEnumerator Projectile_PierceCount_DecidesHowManyTargetsItPassesThrough()
        {
            yield return SpawnPlayerAtCentre();
            var line = new[] { 4f, 6f, 8f }
                .Select(x => TestDummy.Create(Combat, new Vector3(x, Arena.FloorHeight, 0f), $"east-{x}"))
                .ToArray();

            // 穿透 0:只伤到第一个。
            var none = Fire(Player.Unit, Player.AimOrigin, Vector3.right, pierce: 0);
            yield return WaitGameSeconds(0.8f);
            Assert.That(none.IsFlying, Is.False);
            Assert.That(line.Select(dummy => dummy.DamagingHits), Is.EqualTo(new[] { 1, 0, 0 }));

            // 穿透 1:伤到前两个,第二个把它消耗掉。
            Fire(Player.Unit, Player.AimOrigin, Vector3.right, pierce: 1);
            yield return WaitGameSeconds(0.8f);
            Assert.That(line.Select(dummy => dummy.DamagingHits), Is.EqualTo(new[] { 2, 1, 0 }));

            // 全部穿透:三个都伤到,一直飞到射程尽头或撞上场景。
            Fire(Player.Unit, Player.AimOrigin, Vector3.right, pierce: ProjectileSpec.PierceAll);
            yield return WaitGameSeconds(0.8f);
            Assert.That(line.Select(dummy => dummy.DamagingHits), Is.EqualTo(new[] { 3, 2, 1 }));
        }

        /// <summary>
        /// 任务 8.2 的验收"无敌目标被穿过而投射物不消失";combat-core"无敌状态"/场景"无敌时子弹穿过":
        /// 敌方子弹在玩家闪避的无敌时间内碰到玩家,玩家不受伤害,子弹继续飞行。
        /// </summary>
        [UnityTest]
        public IEnumerator EnemyBullet_MeetingThePlayerDuringDodgeInvincibility_PassesThroughAndKeepsFlying()
        {
            yield return SpawnPlayerAtCentre();
            var shooter = CreateEnemyUnit("shooter");
            var behindPlayer = TestDummy.Create(Combat, new Vector3(0f, Arena.FloorHeight, -3f), "behind", Faction.Player);
            var evaded = 0;
            Combat.Bus.Subscribe<AttackEvadedEvent>(_ => evaded++, this);
            var ends = new List<ProjectileEndReason>();
            Projectiles.Despawned += (_, reason) => ends.Add(reason);
            var health = Player.Health;

            // 让角色原地闪避(入口上的修正把单位的位移去掉,投射物不受影响),这样子弹一定在无敌时间内碰到它。
            var hold = new HoldUnitsFilter();
            Bootstrap.Displacement.AddFilter(hold);
            yield return Tap(Keyboard.leftShiftKey);
            while (Player.Unit.Dodge.Phase != DodgePhase.Active)
            {
                yield return null;
            }

            var bullet = Fire(shooter, new Vector3(0f, Arena.FloorHeight + 1.2f, 4f), Vector3.back, speed: 30f);
            var passedThePlayer = false;
            while (bullet.IsFlying)
            {
                yield return null;
                if (bullet.IsFlying && bullet.Position.z < -1f)
                {
                    passedThePlayer = true;
                    Assert.That(Player.Unit.Dodge.Phase, Is.EqualTo(DodgePhase.Active), "前提:子弹穿过角色时闪避的无敌还在。");
                }
            }

            Assert.That(passedThePlayer, Is.True, "子弹应该穿过玩家继续飞。");
            Assert.That(Player.Health, Is.EqualTo(health), "无敌时间内不受伤害。");
            Assert.That(evaded, Is.EqualTo(1), "这一发被判定为躲开,而且只判定一次。");
            Assert.That(behindPlayer.DamagingHits, Is.EqualTo(1), "子弹没有被无敌的目标消耗掉:它打到了后面的目标。");
            Assert.That(ends, Is.EqualTo(new[] { ProjectileEndReason.HitTarget }));
            Bootstrap.Displacement.RemoveFilter(hold);

            // 对照:不闪避时同样的一发打在玩家身上,并且到此为止。
            yield return WaitGameSeconds(Combat.Config.Dodge.TotalDuration);
            Fire(shooter, new Vector3(0f, Arena.FloorHeight + 1.2f, 4f), Vector3.back, speed: 30f);
            yield return WaitGameSeconds(0.5f);
            Assert.That(Player.Health, Is.EqualTo(health - ShotDamage));
            Assert.That(behindPlayer.DamagingHits, Is.EqualTo(1));
        }

        /// <summary>
        /// player-character"受击保护"/场景"不会被一瞬间多次命中",用真正的子弹:两发敌方子弹在 0.1 秒内先后命中角色,
        /// 角色只受到第一发的伤害;第二发穿过处于受击无敌的角色。
        /// </summary>
        [UnityTest]
        public IEnumerator TwoEnemyBullets_LandingWithinATenthOfASecond_OnlyTheFirstDamagesThePlayer()
        {
            yield return SpawnPlayerAtCentre();
            var shooter = CreateEnemyUnit("shooter");
            var health = Player.Health;
            var hitTimes = new List<float>();
            Projectiles.Hit += (_, delivery) =>
            {
                if (ReferenceEquals(delivery.Target, Player.Combat))
                {
                    hitTimes.Add(Time.time);
                }
            };

            var from = new Vector3(0f, Arena.FloorHeight + 1.2f, 6f);
            var first = Fire(shooter, from, Vector3.back, speed: 30f);
            yield return WaitGameSeconds(0.05f);
            var second = Fire(shooter, from, Vector3.back, speed: 30f);
            yield return WaitGameSeconds(0.5f);

            Assert.That(hitTimes, Has.Count.EqualTo(2), "两发都碰到了角色。");
            Assert.That(hitTimes[1] - hitTimes[0], Is.LessThanOrEqualTo(0.1f));
            Assert.That(Player.Health, Is.EqualTo(health - ShotDamage), "只受到第一发的伤害。");
            Assert.That(first.IsFlying, Is.False, "第一发命中后消失。");
            Assert.That(second.IsFlying, Is.True, "第二发没有被受击无敌的角色消耗掉。");
            Assert.That(second.Position.z, Is.LessThan(-1f), "它穿过角色继续往前飞。");
        }

        /// <summary>
        /// 任务 8.2"被弹反后改变阵营与方向";combat-core"格挡与弹反"/场景"弹反投射物":在敌方子弹命中前的弹反窗口内按下格挡,
        /// 子弹被弹回并可以伤害敌人。
        /// </summary>
        [UnityTest]
        public IEnumerator EnemyBullet_ParriedByThePlayer_ChangesFactionAndFliesBackToDamageTheShooter()
        {
            yield return SpawnPlayerAtCentre();
            Player.Weapons.Give("weapon.iron_blade");
            var shooter = TestDummy.Create(Combat, new Vector3(0f, Arena.FloorHeight, 9f), "shooter");
            var parries = 0;
            Combat.Bus.Subscribe<ParrySucceededEvent>(_ => parries++, this);
            var health = Player.Health;

            var bullet = Fire(shooter.Unit, shooter.Actor.Center + Vector3.back, Vector3.back, speed: 20f);
            Assert.That(bullet.Faction, Is.EqualTo(Faction.Enemy));

            // 等子弹飞到跟前(离命中还有零点一秒左右)再按格挡:落在 0.2 秒的弹反窗口里。
            while (bullet.Position.z > 2.6f)
            {
                yield return null;
            }

            Press(Mouse.rightButton);
            while (!bullet.State.IsReflected && bullet.IsFlying)
            {
                yield return null;
            }

            Release(Mouse.rightButton);
            Assert.That(parries, Is.EqualTo(1), "弹反成功。");
            Assert.That(Player.Health, Is.EqualTo(health), "弹反成功时玩家不受该次伤害。");
            Assert.That(bullet.IsFlying, Is.True, "被弹反的子弹没有消失。");
            Assert.That(bullet.Faction, Is.EqualTo(Faction.Player), "阵营改为弹反者的。");
            Assert.That(bullet.State.Owner, Is.SameAs(Player.Unit));
            Assert.That(Vector3.Angle(bullet.Direction, shooter.Actor.Center - bullet.Position), Is.LessThan(1f), "方向改为飞回原来的发射者。");
            Assert.That(shooter.Hits, Is.Empty);

            yield return WaitGameSeconds(1f);
            Assert.That(shooter.DamagingHits, Is.EqualTo(1), "弹回的子弹可以伤害敌人。");
            Assert.That(shooter.Hits[0].Hit.Projectile, Is.SameAs(bullet.State));
            // 弹反加成只留给弹反者自己的下一击,弹回的子弹不占用它;但被弹反的发射者进了"失衡",受到的伤害按数据表里的倍率放大。
            Assert.That(shooter.Hits[0].EmpoweredByParry, Is.False);
            var offBalance = shooter.Unit.Stats.Get(StatIds.DamageTaken);
            Assert.That(offBalance, Is.GreaterThan(1f), "被弹反的发射者带着失衡状态。");
            Assert.That(shooter.DamageTaken, Is.EqualTo(ShotDamage * offBalance).Within(1e-3f));
            Assert.That(bullet.IsFlying, Is.False);
        }

        /// <summary>
        /// 任务 8.2"遵守活动空间约束"(design.md D6):活动空间是平面时投射物锁在平面上方它的飞行高度上,方向也收在平面里;
        /// 完整三维的活动空间里它沿完整的瞄准方向飞。位移入口上的修正(世界规则)对投射物同样生效。
        /// </summary>
        [UnityTest]
        public IEnumerator Projectile_ObeysTheMovementSpaceAndFiltersOfTheDisplacementEntry()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown2D, Vector3.up * Arena.FloorHeight);
            var planeHeight = Arena.FloorHeight + Bootstrap.Tuning.Projectiles.PlaneFlightHeight;
            var pitched = new Vector3(0f, 0.6f, 0.8f);

            // 平面空间:从半空、带着仰角发射,也立刻落在飞行高度上,并且只在平面里飞,速度不打折。
            var flat = Fire(Player.Unit, new Vector3(0f, Arena.FloorHeight + 3f, 0f), pitched, speed: 20f);
            Assert.That(flat.Position.y, Is.EqualTo(planeHeight).Within(1e-4f));
            Assert.That(Vector3.Angle(flat.Direction, Vector3.forward), Is.LessThan(0.01f));
            var start = flat.Position;
            for (var i = 0; i < 18; i++)
            {
                yield return null;
                Assert.That(flat.Position.y, Is.EqualTo(planeHeight).Within(1e-4f), "投射物不应该离开活动平面上方的飞行高度。");
            }

            Assert.That((flat.Position - start).z, Is.EqualTo(20f * 18 * FrameSeconds).Within(0.05f));

            // 平面里没有的方向(正上方)飞不出去。
            Assert.That(Fire(Player.Unit, start, Vector3.up), Is.Null);
            Projectiles.ClearAll();

            // 完整三维的空间:同样的发射沿仰角飞上去。
            Views.Enter(ViewModeId.OverTheShoulder, ArenaContext());
            yield return null;
            var free = Fire(Player.Unit, new Vector3(0f, Arena.FloorHeight + 1f, 0f), pitched, speed: 5f);
            Assert.That(Vector3.Angle(free.Direction, pitched), Is.LessThan(0.01f));
            var freeStart = free.Position;
            yield return WaitFrames(18);
            Assert.That(free.Position.y - freeStart.y, Is.EqualTo(5f * 18 * FrameSeconds * 0.6f).Within(0.02f));
            Projectiles.ClearAll();

            // 位移入口上的修正:把投射物的位移减半(像逆风),它就只飞出一半的距离;单位不受这道修正影响。
            var wind = new ScaleProjectilesFilter(0.5f);
            Bootstrap.Displacement.AddFilter(wind);
            var slowed = Fire(Player.Unit, new Vector3(0f, Arena.FloorHeight + 1f, 0f), Vector3.forward, speed: 10f);
            var slowedStart = slowed.Position;
            yield return WaitFrames(18);
            Assert.That(Vector3.Distance(slowed.Position, slowedStart), Is.EqualTo(10f * 18 * FrameSeconds * 0.5f).Within(0.02f));
            Assert.That(wind.ProjectileRequests, Is.GreaterThanOrEqualTo(18));
            Bootstrap.Displacement.RemoveFilter(wind);
        }

        /// <summary>任务 8.2"清房时清除"与"对象池化":清除后场上没有投射物、它们不再造成任何效果;物体被收回池里重复使用。</summary>
        [UnityTest]
        public IEnumerator Projectiles_ClearAll_RemovesThemAll_AndThePoolReusesTheObjects()
        {
            yield return SpawnPlayerAtCentre();
            var shooter = CreateEnemyUnit("shooter");
            var prewarmed = Bootstrap.Tuning.Projectiles.PrewarmCount;
            Assert.That(Projectiles.CreatedCount, Is.EqualTo(prewarmed));
            Assert.That(Projectiles.PooledCount, Is.EqualTo(prewarmed));
            var ends = new List<ProjectileEndReason>();
            Projectiles.Despawned += (_, reason) => ends.Add(reason);
            var health = Player.Health;

            // 六发敌方子弹正朝玩家飞来。
            var incoming = new List<Projectile>();
            for (var i = 0; i < 6; i++)
            {
                incoming.Add(Fire(shooter, new Vector3(i - 2.5f, Arena.FloorHeight + 1.2f, 8f), Vector3.back, speed: 6f));
            }

            yield return WaitFrames(5);
            Assert.That(Projectiles.Active, Has.Count.EqualTo(6));
            Assert.That(Projectiles.PooledCount, Is.EqualTo(prewarmed - 6));

            // 清房。
            Projectiles.ClearAll();
            Assert.That(Projectiles.Active, Is.Empty);
            Assert.That(ends, Has.Count.EqualTo(6));
            Assert.That(ends, Is.All.EqualTo(ProjectileEndReason.Cleared));
            Assert.That(incoming.All(projectile => !projectile.IsFlying && !projectile.gameObject.activeSelf), Is.True);
            Assert.That(Projectiles.PooledCount, Is.EqualTo(prewarmed));
            yield return WaitGameSeconds(2f);
            Assert.That(Player.Health, Is.EqualTo(health), "被清除的投射物不再造成伤害。");

            // 再发射时用的是池里的物体;池不够时才新建,用完同样收回来。
            var reused = Fire(shooter, new Vector3(0f, Arena.FloorHeight + 1.2f, 8f), Vector3.forward);
            Assert.That(incoming, Does.Contain(reused), "新的一发用的是刚才收回池里的物体。");
            Assert.That(Projectiles.CreatedCount, Is.EqualTo(prewarmed));
            var burst = prewarmed + 4;
            for (var i = 1; i < burst; i++)
            {
                Fire(shooter, new Vector3(0f, Arena.FloorHeight + 1.2f, 8f), Vector3.forward);
            }

            Assert.That(Projectiles.Active, Has.Count.EqualTo(burst));
            Assert.That(Projectiles.CreatedCount, Is.EqualTo(burst));
            Projectiles.ClearAll();
            Assert.That(Projectiles.PooledCount, Is.EqualTo(burst));
            for (var i = 0; i < burst; i++)
            {
                Fire(shooter, new Vector3(0f, Arena.FloorHeight + 1.2f, 8f), Vector3.forward);
            }

            Assert.That(Projectiles.CreatedCount, Is.EqualTo(burst), "池里够用时不再新建物体。");
        }

        /// <summary>任务 8.2:投射物撞上场景就消失;没有碰到任何东西的飞到射程尽头消失。</summary>
        [UnityTest]
        public IEnumerator Projectile_StopsAtSceneryAndExpiresAtItsRange()
        {
            yield return SpawnPlayerAtCentre();
            var ends = new Dictionary<Projectile, ProjectileEndReason>();
            Projectiles.Despawned += (projectile, reason) => ends[projectile] = reason;

            // 朝高块飞:撞上就停。
            var block = Arena.TallBlock.bounds;
            var from = new Vector3(0f, Arena.FloorHeight + 1.2f, 0f);
            var atBlock = Fire(Player.Unit, from, block.center - from, speed: 20f, range: 60f);
            yield return WaitGameSeconds(1.5f);
            Assert.That(ends[atBlock], Is.EqualTo(ProjectileEndReason.HitScenery));
            Assert.That(block.SqrDistance(atBlock.Position), Is.LessThan(0.3f * 0.3f), "停在撞上场景的地方。");

            // 朝空地飞:飞满射程后消失。
            var ranged = Fire(Player.Unit, from, Vector3.back, speed: 20f, range: 5f);
            yield return WaitGameSeconds(1f);
            Assert.That(ends[ranged], Is.EqualTo(ProjectileEndReason.OutOfRange));
            Assert.That(Vector3.Distance(ranged.Position, from), Is.EqualTo(5f).Within(0.01f));
        }

        /// <summary>任务 8.2:折返的投射物(飞刃)直线飞到最远距离后折返,飞回发起者身边时消失;同一个目标去程和回程各命中一次。</summary>
        [UnityTest]
        public IEnumerator ReturningProjectile_FliesOutTurnsBackAndHitsTheTargetOncePerLeg()
        {
            yield return SpawnPlayerAtCentre();
            var dummy = TestDummy.Create(Combat, new Vector3(0f, Arena.FloorHeight, 3f), "target");
            ProjectileEndReason? end = null;
            Projectiles.Despawned += (_, reason) => end = reason;

            var blade = Fire(Player.Unit, Player.AimOrigin, Vector3.forward, speed: 15f, range: 6f, radius: 0.3f, pierce: ProjectileSpec.PierceAll, motion: ProjectileMotion.Returning);
            var farthest = 0f;
            var turned = false;
            while (blade.IsFlying)
            {
                yield return null;
                farthest = Mathf.Max(farthest, blade.Position.z);
                turned |= blade.IsReturning;
                if (!turned)
                {
                    Assert.That(dummy.DamagingHits, Is.LessThanOrEqualTo(1), "去程最多命中一次。");
                }
            }

            Assert.That(turned, Is.True);
            Assert.That(farthest, Is.EqualTo(6f).Within(0.3f), "飞到最远距离后折返。");
            Assert.That(end, Is.EqualTo(ProjectileEndReason.Returned), "飞回发起者身边时消失。");
            Assert.That(Vector3.Distance(blade.Position, Player.AimOrigin), Is.LessThanOrEqualTo(Bootstrap.Tuning.Projectiles.ReturnArriveDistance + 15f * FrameSeconds));
            Assert.That(dummy.DamagingHits, Is.EqualTo(2), "去程和回程各命中一次。");
        }

        /// <summary>
        /// 任务 8.2"响应规则核心的请求生成投射物事件":总线上的 SpawnProjectileRequest 的每个元素变成一发投射物——
        /// 出发点、扇形展开、沿另一发的方向、不与指定单位碰撞,以及物品在更靠前的优先级上对请求的修改,都按请求来。
        /// </summary>
        [UnityTest]
        public IEnumerator SpawnProjectileRequest_OnTheCombatBus_BecomesProjectilesAsTheRequestDescribes()
        {
            yield return SpawnPlayerAtCentre();
            var spawned = new List<Projectile>();
            Projectiles.Spawned += spawned.Add;
            var aim = Player.Combat.Aim;

            // 三发、30 度扇形,从发起者出发:中间一发沿瞄准方向,两边各偏 15 度,都绕竖直轴展开。
            var fan = new SpawnProjectileRequest(Player.Unit, Spec(speed: 12f), States(Player.Unit, 3)) { FanAngle = 30f };
            Combat.Bus.Publish(fan);
            Assert.That(spawned, Has.Count.EqualTo(3));
            for (var i = 0; i < 3; i++)
            {
                Assert.That(spawned[i].State, Is.SameAs(fan.Projectiles[i]), "每个元素一发。");
                Assert.That(spawned[i].Spec, Is.SameAs(fan.Spec));
                Assert.That(spawned[i].Position, Is.EqualTo(aim.Origin), "从发起者的出手位置出发。");
                var expected = Quaternion.AngleAxis(fan.GetAngleOffset(i), Vector3.up) * aim.Direction;
                Assert.That(Vector3.Angle(spawned[i].Direction, expected), Is.LessThan(0.01f));
            }

            Projectiles.ClearAll();
            spawned.Clear();

            // 物品在 −100 的优先级上改请求(这里把扇形张角改大、加上穿透):游戏层拿到的是改完之后的。
            var subscription = Combat.Bus.Subscribe<SpawnProjectileRequest>(
                request =>
                {
                    request.FanAngle = 90f;
                    request.Spec.Pierce = 2;
                },
                this,
                -100);
            Combat.Bus.Publish(new SpawnProjectileRequest(Player.Unit, Spec(speed: 12f), States(Player.Unit, 2)) { FanAngle = 10f });
            Combat.Bus.Unsubscribe(subscription);
            Assert.That(spawned, Has.Count.EqualTo(2));
            Assert.That(Vector3.Angle(spawned[0].Direction, spawned[1].Direction), Is.EqualTo(90f).Within(0.01f));
            Assert.That(spawned[0].PierceLeft, Is.EqualTo(2));
            Projectiles.ClearAll();
            spawned.Clear();

            // 随机偏移不超过请求给的上限。
            for (var i = 0; i < 20; i++)
            {
                Combat.Bus.Publish(new SpawnProjectileRequest(Player.Unit, Spec(speed: 12f), States(Player.Unit, 1)) { Deviation = 4f });
            }

            Assert.That(spawned.Select(projectile => Vector3.Angle(projectile.Direction, aim.Direction)), Is.All.LessThanOrEqualTo(4.01f));
            Assert.That(spawned.Select(projectile => projectile.Direction.z).Distinct().Count(), Is.GreaterThan(1), "确实带了随机偏移。");
            Projectiles.ClearAll();
            spawned.Clear();

            // 从另一个单位身上出发、沿另一发投射物的方向、不与那个单位碰撞(命中后分裂出小弹的情形)。
            var struck = TestDummy.Create(Combat, new Vector3(4f, Arena.FloorHeight, 0f), "struck");
            var beyond = TestDummy.Create(Combat, new Vector3(8f, Arena.FloorHeight, 0f), "beyond");
            var source = Fire(Player.Unit, Player.AimOrigin + Vector3.back * 2f, Vector3.right, speed: 1f);
            spawned.Clear();
            Combat.Bus.Publish(new SpawnProjectileRequest(Player.Unit, Spec(speed: 20f), States(Player.Unit, 1))
            {
                Anchor = EffectAnchor.Unit,
                AnchorUnit = struck.Unit,
                IgnoreUnit = struck.Unit,
                AlongProjectile = source.State,
            });
            Assert.That(spawned, Has.Count.EqualTo(1));
            Assert.That(spawned[0].Position, Is.EqualTo(struck.Actor.Center), "从那个单位所在的位置出发。");
            Assert.That(Vector3.Angle(spawned[0].Direction, Vector3.right), Is.LessThan(0.01f), "沿那发投射物此刻的飞行方向。");
            yield return WaitGameSeconds(0.6f);
            Assert.That(struck.Hits, Is.Empty, "不与被指定忽略的单位碰撞。");
            Assert.That(beyond.DamagingHits, Is.EqualTo(1));
        }

        /// <summary>任务 8.2:步枪的普攻——规则核心每开一枪请求一发子弹,子弹沿瞄准方向飞出并伤害目标。</summary>
        [UnityTest]
        public IEnumerator RifleShots_SpawnBulletsThatFlyAlongTheAimAndDamageTheTarget()
        {
            yield return SpawnPlayerAtCentre();
            var rifle = Player.Weapons.Give("weapon.rifle");
            var dummy = TestDummy.Create(Combat, new Vector3(0f, Arena.FloorHeight, 4f), "target");
            var bullets = new List<Projectile>();
            Projectiles.Spawned += bullets.Add;

            Press(Mouse.leftButton);
            yield return WaitGameSeconds(0.5f);
            Release(Mouse.leftButton);
            yield return WaitGameSeconds(0.5f);

            Assert.That(bullets.Count, Is.GreaterThanOrEqualTo(3), "按住普攻键连续射击,每一枪一发子弹。");
            Assert.That(bullets.All(bullet => bullet.Spec.Speed == rifle.Def.Projectile.Speed), Is.True);
            Assert.That(dummy.DamagingHits, Is.EqualTo(bullets.Count), "每一发都命中面前的靶子。");
            Assert.That(dummy.DamageTaken, Is.EqualTo(rifle.Damage * rifle.Def.Shot.DamageScale * bullets.Count).Within(1e-2f));
            Assert.That(dummy.Hits.All(hit => ReferenceEquals(hit.Hit.Weapon, rifle)), Is.True);
        }

        /// <summary>
        /// 任务 8.2:规则核心的范围效果请求(AreaEffectRequest)——圆内的单位各结算一次,圆外的、自己人不受影响,
        /// 击退方向从圆心指向目标。
        /// </summary>
        [UnityTest]
        public IEnumerator AreaEffectRequest_OnTheCombatBus_IsAppliedOnceToEachUnitInsideTheCircle()
        {
            yield return SpawnPlayerAtCentre();
            var east = TestDummy.Create(Combat, new Vector3(2f, Arena.FloorHeight, 0f), "east");
            var northWest = TestDummy.Create(Combat, new Vector3(-1.5f, Arena.FloorHeight, 1.5f), "north-west");
            var outside = TestDummy.Create(Combat, new Vector3(0f, Arena.FloorHeight, 4.5f), "outside");
            var friend = TestDummy.Create(Combat, new Vector3(0f, Arena.FloorHeight, -2f), "friend", Faction.Player);
            var health = Player.Health;
            var applied = new List<int>();
            Projectiles.AreaEffectApplied += (_, __, count) => applied.Add(count);
            var deliveries = new List<Shards.Game.Combat.HitDelivery>();
            Combat.HitResolved += deliveries.Add;

            // 以发起者为圆心、半径 3 米的冲击波。
            Combat.Bus.Publish(new AreaEffectRequest(Player.Unit, 3f) { BaseDamage = 12f, Knockback = 1.5f });
            yield return null;
            Assert.That(applied, Is.EqualTo(new[] { 2 }));
            foreach (var inside in new[] { east, northWest })
            {
                Assert.That(inside.DamagingHits, Is.EqualTo(1), $"{inside.Unit.Id} 在圆内,结算一次。");
                Assert.That(inside.DamageTaken, Is.EqualTo(12f));
                Assert.That(inside.KnockbackReceived, Is.EqualTo(1.5f));
            }

            Assert.That(outside.Hits, Is.Empty, "圆外的不受影响。");
            Assert.That(friend.DamageTaken, Is.Zero, "不会伤到同阵营的单位。");
            Assert.That(Player.Health, Is.EqualTo(health));
            var eastDelivery = deliveries.Single(delivery => ReferenceEquals(delivery.Target, east.Actor));
            Assert.That(Vector3.Angle(eastDelivery.Direction, Vector3.right), Is.LessThan(1f), "击退方向从圆心指向目标。");

            // 以另一个单位为圆心(例如击杀引发的爆炸):圆心上的那个单位自己不结算。
            Combat.Bus.Publish(new AreaEffectRequest(Player.Unit, 4f) { BaseDamage = 5f, Anchor = EffectAnchor.Unit, AnchorUnit = east.Unit });
            yield return null;
            Assert.That(applied.Last(), Is.EqualTo(1));
            Assert.That(east.DamagingHits, Is.EqualTo(1));
            Assert.That(northWest.DamagingHits, Is.EqualTo(2));
            Assert.That(outside.Hits, Is.Empty);
        }

        /// <summary>D19:暂停时投射物停在半空,恢复后接着飞。</summary>
        [UnityTest]
        public IEnumerator Projectiles_WhilePaused_FreezeInPlace()
        {
            yield return SpawnPlayerAtCentre();
            var projectile = Fire(Player.Unit, Player.AimOrigin, Vector3.forward, speed: 5f);
            yield return WaitFrames(5);

            var pause = Bootstrap.TimeControl.RequestPause("test");
            yield return null;
            var frozenAt = projectile.Position;
            var travelled = projectile.Travelled;
            yield return WaitFrames(60);
            Assert.That(projectile.IsFlying, Is.True);
            Assert.That(projectile.Position, Is.EqualTo(frozenAt));
            Assert.That(projectile.Travelled, Is.EqualTo(travelled));

            pause.Release();
            yield return WaitFrames(10);
            Assert.That(projectile.Position.z, Is.GreaterThan(frozenAt.z + 0.5f));
        }

        private IEnumerator SpawnPlayerAtCentre()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Arena.FloorHeight);
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            DisablePlayerCrits();
        }

        private static ProjectileSpec Spec(float speed = 20f, float range = 30f, float radius = 0.1f, int pierce = 0, ProjectileMotion motion = ProjectileMotion.Straight)
        {
            return new ProjectileSpec { Speed = speed, Range = range, Radius = radius, Pierce = pierce, Motion = motion };
        }

        private ProjectileState[] States(CombatUnit owner, int count)
        {
            var states = new ProjectileState[count];
            for (var i = 0; i < count; i++)
            {
                states[i] = new ProjectileState(owner, Combat.Context.NextAttackId()) { BaseDamage = ShotDamage };
            }

            return states;
        }

        private Projectile Fire(
            CombatUnit owner,
            Vector3 origin,
            Vector3 direction,
            float speed = 20f,
            float range = 30f,
            float radius = 0.1f,
            int pierce = 0,
            ProjectileMotion motion = ProjectileMotion.Straight)
        {
            return Projectiles.Launch(States(owner, 1)[0], Spec(speed, range, radius, pierce, motion), origin, direction);
        }

        /// <summary>把单位的位移去掉(投射物照常),让角色原地完成闪避。</summary>
        private sealed class HoldUnitsFilter : IDisplacementFilter
        {
            public Vector3 Filter(in DisplacementRequest request, Vector3 displacement)
            {
                return request.Kind == DisplacementKind.Unit ? new Vector3(0f, displacement.y, 0f) : displacement;
            }
        }

        /// <summary>把投射物的位移按比例缩放(像顺风或逆风),并数一数经过了多少次投射物的位移请求。</summary>
        private sealed class ScaleProjectilesFilter : IDisplacementFilter
        {
            private readonly float _scale;

            public ScaleProjectilesFilter(float scale)
            {
                _scale = scale;
            }

            public int ProjectileRequests { get; private set; }

            public Vector3 Filter(in DisplacementRequest request, Vector3 displacement)
            {
                if (request.Kind != DisplacementKind.Projectile)
                {
                    return displacement;
                }

                ProjectileRequests++;
                return displacement * _scale;
            }
        }
    }
}
