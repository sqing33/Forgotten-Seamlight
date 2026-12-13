using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>枪的弹匣、换弹、瞄准、蓄能弹穿透以及步枪与手炮的差异。</summary>
    public sealed class GunWeaponTests : WeaponCombatTestBase
    {
        [UnityTest]
        public IEnumerator Rifle_HeldThroughTwoEmptyMagazines_AutoReloadsAndKeepsFiring()
        {
            yield return SpawnArmed("weapon.rifle");
            var rifle = Weapons.Held;
            var magazine = rifle.Gun.Magazine;
            var dummy = DummyInFront(2.5f);
            var shots = 0;
            Combat.Bus.Subscribe<ShotFiredEvent>(_ => shots++, this);
            Assert.That(magazine.Capacity, Is.EqualTo(17));
            Assert.That(magazine.Remaining, Is.EqualTo(magazine.Capacity));

            Press(Mouse.leftButton);
            for (var round = 1; round <= 2; round++)
            {
                var expectedShots = round * magazine.Capacity;
                for (var i = 0; i < 600 && !magazine.IsReloading; i++)
                {
                    yield return null;
                    Assert.That(magazine.Remaining, Is.EqualTo(expectedShots - shots), "每发普攻只消耗一发子弹。");
                }

                Assert.That(shots, Is.EqualTo(expectedShots), "打完一整匣才换弹。");
                Assert.That(magazine.Remaining, Is.Zero);
                Assert.That(magazine.IsReloading, Is.True);
                Assert.That(magazine.ReloadRemaining, Is.EqualTo(2f).Within(FrameSeconds * 2f));
                yield return WaitGameSeconds(1.8f);
                Assert.That(magazine.IsReloading, Is.True);
                Assert.That(magazine.Remaining, Is.Zero);
                Assert.That(shots, Is.EqualTo(expectedShots), "换弹期间按住普攻也不能射击。");

                // 换弹完成的同一帧就可能开火，直接等下一发，避免依赖满匣持续一帧。
                for (var i = 0; i < 30 && shots == expectedShots; i++)
                {
                    yield return null;
                }

                Assert.That(magazine.IsReloading, Is.False);
                Assert.That(shots, Is.EqualTo(expectedShots + 1), "无需松开再按，补满后继续射击。");
                Assert.That(magazine.Remaining, Is.EqualTo(magazine.Capacity - 1));
            }

            Release(Mouse.leftButton);
            yield return WaitFrames(2);
            Assert.That(dummy.DamagingHits, Is.GreaterThan(0), "普攻发出的子弹实际命中靶子。");
        }

        [UnityTest]
        public IEnumerator Rifle_HalfMagazine_StaysPartialUntilTKeyReloadsIt()
        {
            yield return SpawnArmed("weapon.rifle");
            var magazine = Weapons.Held.Gun.Magazine;
            var shots = 0;
            Combat.Bus.Subscribe<ShotFiredEvent>(_ => shots++, this);
            Press(Mouse.leftButton);
            for (var i = 0; i < 300 && shots < 8; i++)
            {
                yield return null;
            }

            Release(Mouse.leftButton);
            yield return WaitFrames(2);
            Assert.That(shots, Is.EqualTo(8));
            Assert.That(magazine.Remaining, Is.EqualTo(9));
            Assert.That(magazine.IsReloading, Is.False);
            yield return WaitGameSeconds(3f);
            Assert.That(magazine.Remaining, Is.EqualTo(9), "停火超过一次换弹时长也不会自动补弹。");
            Assert.That(magazine.IsReloading, Is.False);

            yield return Tap(Keyboard.tKey);
            Assert.That(magazine.IsReloading, Is.True);
            Assert.That(magazine.ReloadRemaining, Is.EqualTo(2f).Within(FrameSeconds * 4f));
            yield return WaitGameSeconds(1f);
            Assert.That(magazine.Remaining, Is.EqualTo(9), "手动换弹完成前保留原弹量。");
            Assert.That(magazine.IsReloading, Is.True);
            yield return WaitGameSeconds(1f + FrameSeconds * 3f);
            Assert.That(magazine.IsReloading, Is.False);
            Assert.That(magazine.Remaining, Is.EqualTo(magazine.Capacity));
            Assert.That(shots, Is.EqualTo(8));
        }

        [UnityTest]
        public IEnumerator HandCannon_ReloadContinuesWhileHolstered()
        {
            yield return SpawnArmed("weapon.hand_cannon");
            var cannon = Weapons.Held;
            var magazine = cannon.Gun.Magazine;
            var rifle = Weapons.Give("weapon.rifle");
            yield return SingleShot(cannon);
            Assert.That(magazine.Remaining, Is.EqualTo(4));
            Assert.That(Weapons.Inventory.TryReload(), Is.True);
            Assert.That(magazine.ReloadRemaining, Is.EqualTo(2.5f).Within(FrameSeconds));
            Assert.That(Weapons.Inventory.SwitchTo(rifle.SlotIndex), Is.True);
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Assert.That(Weapons.Held, Is.SameAs(rifle));
            Assert.That(magazine.IsReloading, Is.True);
            var remaining = magazine.ReloadRemaining;
            yield return WaitGameSeconds(remaining + FrameSeconds * 3f);
            Assert.That(Weapons.Held, Is.SameAs(rifle));
            Assert.That(magazine.IsReloading, Is.False);
            Assert.That(magazine.Remaining, Is.EqualTo(5), "收起的手炮继续换弹，无需切回来。");
        }

        [UnityTest]
        public IEnumerator Rifle_PauseFreezesReload_ResumeCompletesIt()
        {
            yield return SpawnArmed("weapon.rifle");
            var rifle = Weapons.Held;
            var magazine = rifle.Gun.Magazine;
            yield return SingleShot(rifle);
            yield return Tap(Keyboard.tKey);
            yield return WaitGameSeconds(0.5f);
            Assert.That(magazine.IsReloading, Is.True);
            var remaining = magazine.ReloadRemaining;
            using (Bootstrap.TimeControl.RequestPause("test"))
            {
                yield return WaitFrames(30);
                Assert.That(magazine.ReloadRemaining, Is.EqualTo(remaining).Within(0.001f));
                Assert.That(magazine.Remaining, Is.EqualTo(16));
            }

            yield return WaitGameSeconds(remaining + FrameSeconds * 3f);
            Assert.That(magazine.IsReloading, Is.False);
            Assert.That(magazine.Remaining, Is.EqualTo(magazine.Capacity));
        }

        /// <summary>
        /// weapons"枪"/场景"瞄准提高弱点伤害":瞄准状态下命中弱点,伤害高于非瞄准状态下命中同一弱点。
        /// 靶子被标成"任何命中都打中弱点";暴击在测试里关掉,伤害是确定的。
        /// </summary>
        [UnityTest]
        public IEnumerator Rifle_Aiming_HitsWeakPointsHarderThanHipFire()
        {
            yield return SpawnArmed("weapon.rifle");
            var gun = Weapons.Held;
            var dummy = DummyInFront(6f, "weak-point-target");
            MarkWeakPoint(dummy);

            // 不瞄准:打一枪。
            yield return SingleShot(gun);
            var hipFireHits = dummy.DamagingHits;
            var hipFireDamage = dummy.DamageTaken;
            Assert.That(hipFireHits, Is.GreaterThanOrEqualTo(1), "不瞄准的一枪也命中靶子。");
            Assert.That(dummy.Hits[dummy.Hits.Count - 1].Hit.HitWeakPoint, Is.True, "前提:这次命中算打中弱点。");
            Assert.That(dummy.Hits[dummy.Hits.Count - 1].Hit.IsAimed, Is.False);

            // 瞄准:移动变慢、散布变小,再打一枪。
            Press(Mouse.rightButton);
            yield return WaitFrames(3);
            Assert.That(gun.IsAiming, Is.True, "按住专属动作键进入瞄准。");
            Assert.That(gun.CurrentSpread, Is.EqualTo(gun.Def.Spread * gun.Def.Aim.SpreadScale).Within(0.001f), "瞄准时更准。");

            yield return SingleShot(gun);
            Release(Mouse.rightButton);
            yield return WaitFrames(2);

            var aimedHits = dummy.DamagingHits - hipFireHits;
            var aimedDamage = dummy.DamageTaken - hipFireDamage;
            Assert.That(aimedHits, Is.GreaterThanOrEqualTo(1), "瞄准状态下同样命中。");
            Assert.That(dummy.Hits[dummy.Hits.Count - 1].Hit.IsAimed, Is.True);

            var hipFirePerHit = hipFireDamage / hipFireHits;
            var aimedPerHit = aimedDamage / aimedHits;
            Assert.That(aimedPerHit, Is.EqualTo(hipFirePerHit * gun.Def.Aim.WeakPointDamageMultiplier).Within(0.01f), "瞄准提高了弱点伤害。");
            Assert.That(aimedPerHit, Is.GreaterThan(hipFirePerHit));
        }

        /// <summary>weapons"枪":瞄准时移动速度降低(倍率取自武器数据)。</summary>
        [UnityTest]
        public IEnumerator Rifle_Aiming_SlowsThePlayerDown()
        {
            yield return SpawnArmed("weapon.rifle");
            var gun = Weapons.Held;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.35f);
            var walking = PlanarSpeed;

            Press(Mouse.rightButton);
            yield return WaitGameSeconds(0.35f);
            Assert.That(gun.IsAiming, Is.True);
            var aiming = PlanarSpeed;
            Release(Mouse.rightButton);
            Release(Keyboard.wKey);
            yield return WaitFrames(2);

            Assert.That(walking, Is.GreaterThan(0.5f), "前提:按住前进键在走。");
            Assert.That(aiming, Is.EqualTo(walking * gun.Def.Aim.MoveSpeedScale).Within(0.1f), "瞄准时移动变慢。");
        }

        /// <summary>
        /// weapons"枪"/场景"蓄能弹穿透":朝排成一线的三个敌人释放武器技能,蓄能弹依次穿过并伤害这三个敌人。
        /// </summary>
        [UnityTest]
        public IEnumerator Rifle_ChargedShot_PiercesThreeEnemiesInALine()
        {
            yield return SpawnArmed("weapon.rifle");
            var gun = Weapons.Held;
            var start = Player.Position;
            var first = DummyAt(start, 0f, 4f, "first");
            var second = DummyAt(start, 0f, 7f, "second");
            var third = DummyAt(start, 0f, 10f, "third");
            var offLine = DummyAt(start, 90f, 6f, "off-line");

            yield return Tap(Keyboard.qKey);
            Assert.That(Weapons.CurrentAttack?.Def.Id, Is.EqualTo(gun.Def.Skill.Timeline.Id), "武器技能键放出的是蓄能弹。");

            // 蓄能弹在生效窗口里生成:一边等这次攻击走完,一边把它们收下来。
            var charged = new List<Shards.Game.Projectiles.Projectile>();
            for (var i = 0; i < 600 && Weapons.CurrentAttack != null; i++)
            {
                foreach (var projectile in ProjectilesWithVisual(gun.Def.Skill.Projectile.Visual))
                {
                    if (!charged.Contains(projectile))
                    {
                        charged.Add(projectile);
                    }
                }

                yield return null;
            }

            yield return WaitUntilIdle();
            yield return WaitGameSeconds(0.6f);

            Assert.That(charged.Count, Is.EqualTo(1), "武器技能只发出一发蓄能弹。");
            Assert.That(charged[0].Spec.Pierce, Is.EqualTo(Shards.Core.Build.ProjectileSpec.PierceAll).Or.GreaterThanOrEqualTo(3),
                "蓄能弹能穿透足够多的目标。");
            Assert.That(first.DamagingHits, Is.EqualTo(1), "第一个敌人被蓄能弹命中。");
            Assert.That(second.DamagingHits, Is.EqualTo(1), "第二个敌人也被命中(穿过了第一个)。");
            Assert.That(third.DamagingHits, Is.EqualTo(1), "第三个敌人也被命中。");
            Assert.That(offLine.Hits, Is.Empty, "不在一条线上的敌人不受影响。");
            Assert.That(gun.SkillCooldown.IsReady, Is.False, "武器技能进入冷却。");
            Assert.That(gun.Gun.Magazine.Remaining, Is.EqualTo(gun.Gun.Magazine.Capacity), "蓄能弹不消耗普攻弹药。");
        }

        /// <summary>
        /// weapons"同类型的不同武器":步枪与手炮都是枪,共享瞄准这个专属动作,但射速、单发伤害与弹匣不同。
        /// </summary>
        [UnityTest]
        public IEnumerator RifleAndHandCannon_ShareTheAimSpecial_ButTheirShotsAndMagazinesDiffer()
        {
            yield return SpawnArmed("weapon.rifle");
            var rifle = Weapons.Held;
            var cannon = Weapons.Give("weapon.hand_cannon");
            Assert.That(cannon, Is.Not.Null);

            Assert.That(cannon.Type, Is.EqualTo(rifle.Type));
            Assert.That(cannon.Def.SpecialDescKey, Is.EqualTo(rifle.Def.SpecialDescKey), "同类型共享专属动作的说明(都是瞄准)。");
            Assert.That(cannon.Def.Shot.TotalDuration, Is.GreaterThan(rifle.Def.Shot.TotalDuration), "手炮射速更低。");
            Assert.That(cannon.Def.BaseDamage, Is.GreaterThan(rifle.Def.BaseDamage), "手炮单发伤害更高。");
            Assert.That(rifle.Def.Magazine.Capacity, Is.EqualTo(17));
            Assert.That(rifle.Def.Magazine.ReloadDuration, Is.EqualTo(2f));
            Assert.That(cannon.Def.Magazine.Capacity, Is.EqualTo(5));
            Assert.That(cannon.Def.Magazine.ReloadDuration, Is.EqualTo(2.5f));

            Assert.That(Weapons.Inventory.SwitchTo(cannon.SlotIndex), Is.True);
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Press(Mouse.rightButton);
            yield return WaitFrames(3);
            Assert.That(cannon.IsAiming, Is.True, "持手炮时专属动作同样是瞄准。");
            Release(Mouse.rightButton);
            yield return WaitFrames(2);
        }

        /// <summary>打一枪:按一下普攻键再松开,等子弹飞过去结算完。</summary>
        private IEnumerator SingleShot(Shards.Core.Weapons.WeaponInstance gun)
        {
            Press(Mouse.leftButton);
            yield return null;
            Release(Mouse.leftButton);
            yield return WaitGameSeconds(gun.Def.Shot.TotalDuration + 0.6f);
            yield return null;
        }
    }
}
