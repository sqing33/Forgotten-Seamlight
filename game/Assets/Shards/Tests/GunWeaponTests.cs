using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 8.4:枪——按住连射与热量、按住瞄准(精度与弱点伤害提高、移动减速)、可穿透的蓄能弹,以及步枪与手炮两把枪。
    /// 对应 weapons 规格"枪"的四个场景。
    /// </summary>
    public sealed class GunWeaponTests : WeaponCombatTestBase
    {
        /// <summary>
        /// weapons"枪"/场景"过热后强制冷却":持续按住普攻直到热量达到上限,枪停止射击并进入强制冷却,冷却结束前不能射击。
        /// </summary>
        [UnityTest]
        public IEnumerator Rifle_HeldUntilOverheated_StopsFiringAndCannotShootUntilTheForcedCooldownEnds()
        {
            yield return SpawnArmed("weapon.rifle");
            var rifle = Weapons.Held;
            var heat = rifle.Gun.Heat;
            var dummy = DummyInFront(6f);
            var shots = 0;
            var overheated = 0;
            Combat.Bus.Subscribe<ShotFiredEvent>(_ => shots++, this);
            Combat.Bus.Subscribe<GunOverheatedEvent>(_ => overheated++, this);

            Press(Mouse.leftButton);
            for (var i = 0; i < 1200 && !heat.IsOverheated; i++)
            {
                yield return null;
            }

            Assert.That(heat.IsOverheated, Is.True, "持续连射应该把热量打满并进入强制冷却。");
            Assert.That(overheated, Is.EqualTo(1));
            Assert.That(heat.Fraction, Is.EqualTo(1f).Within(0.001f), "热量顶到上限。");
            Assert.That(shots, Is.GreaterThanOrEqualTo(2), "过热之前打出了好几发。");

            // 冷却期间按着不发火,也不能发射。
            var shotsAtOverheat = shots;
            var heatAtOverheat = heat.Heat;
            yield return WaitGameSeconds(0.4f);
            Assert.That(shots, Is.EqualTo(shotsAtOverheat), "强制冷却期间按着也不射击。");
            Assert.That(heat.Heat, Is.LessThan(heatAtOverheat), "强制冷却期间热量在往下掉。");
            Assert.That(heat.CanFire, Is.False);
            Assert.That(dummy.DamagingHits, Is.LessThanOrEqualTo(shotsAtOverheat));

            // 冷却结束:恢复射击。
            yield return WaitGameSeconds(rifle.Def.Heat.OverheatDuration + FrameSeconds * 3f);
            Assert.That(heat.IsOverheated, Is.False, "强制冷却结束。");
            var shotsAfterCooldown = shots;
            yield return WaitGameSeconds(0.3f);
            Assert.That(shots, Is.GreaterThan(shotsAfterCooldown), "冷却结束之后按住又继续射击。");
            Release(Mouse.leftButton);
            yield return WaitFrames(2);
        }

        /// <summary>
        /// weapons"枪"/场景"停火散热":热量未满时停止射击,热量随时间降低。
        /// </summary>
        [UnityTest]
        public IEnumerator Rifle_ReleasedBeforeOverheating_CoolsDownOverTime()
        {
            yield return SpawnArmed("weapon.rifle");
            var heat = Weapons.Held.Gun.Heat;
            DummyInFront(6f);

            Press(Mouse.leftButton);
            yield return WaitGameSeconds(0.45f);
            Release(Mouse.leftButton);
            yield return null;

            var heatAfterFiring = heat.Heat;
            Assert.That(heatAfterFiring, Is.GreaterThan(0f), "开过枪,热量大于零。");
            Assert.That(heat.IsOverheated, Is.False, "还不到过热。");

            yield return WaitGameSeconds(Weapons.Held.Def.Heat.CoolDelay + 0.3f);
            Assert.That(heat.Heat, Is.LessThan(heatAfterFiring), "停火之后热量降低。");

            // 一直等下去会完全散掉。
            yield return WaitGameSeconds(3f);
            Assert.That(heat.Heat, Is.Zero.Within(0.001f), "热量最终归零。");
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
        }

        /// <summary>
        /// weapons"同类型的不同武器":步枪与手炮都是枪,共享瞄准这个专属动作,但射速、单发伤害与热量不同。
        /// </summary>
        [UnityTest]
        public IEnumerator RifleAndHandCannon_ShareTheAimSpecial_ButTheirShotsAndHeatDiffer()
        {
            yield return SpawnArmed("weapon.rifle");
            var rifle = Weapons.Held;
            var cannon = Weapons.Give("weapon.hand_cannon");
            Assert.That(cannon, Is.Not.Null);

            Assert.That(cannon.Type, Is.EqualTo(rifle.Type));
            Assert.That(cannon.Def.SpecialDescKey, Is.EqualTo(rifle.Def.SpecialDescKey), "同类型共享专属动作的说明(都是瞄准)。");
            Assert.That(cannon.Def.Shot.TotalDuration, Is.GreaterThan(rifle.Def.Shot.TotalDuration), "手炮射速更低。");
            Assert.That(cannon.Def.BaseDamage, Is.GreaterThan(rifle.Def.BaseDamage), "手炮单发伤害更高。");
            Assert.That(cannon.Def.Heat.HeatPerShot, Is.GreaterThan(rifle.Def.Heat.HeatPerShot), "手炮每发热量更高。");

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
