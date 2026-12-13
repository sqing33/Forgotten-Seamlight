using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 8.10:武器跨档位一致性——同一把剑、同一把枪在三个档位下对同种靶子的基础伤害与冷却相同。
    /// 对应 view-modes"同一份三维世界"/场景"武器数值跨档位一致"。
    /// </summary>
    public sealed class WeaponCrossModeTests : WeaponCombatTestBase
    {
        private static readonly ViewModeId[] Modes =
        {
            ViewModeId.OverTheShoulder, ViewModeId.TopDown2D, ViewModeId.FirstPerson,
        };

        /// <summary>
        /// 同一把剑(铁刃)在三个档位下对同种靶子:第一段的伤害相同,整段攻击的时长(攻击冷却)相同;
        /// 同一把枪(步枪)在三个档位下:单发伤害相同,两发之间的间隔相同。
        /// </summary>
        [UnityTest]
        public IEnumerator TheSameSwordAndTheSameGun_DealTheSameDamageWithTheSameCooldown_InAllThreeViewModes()
        {
            Assert.That(ViewModeCatalog.Available.Select(profile => profile.Id), Is.EquivalentTo(Modes), "前提:这里走遍全部可用档位。");
            SpawnPlayer(Views);
            yield return null;
            DisablePlayerCrits();
            var blade = Weapons.Give("weapon.iron_blade");
            var rifle = Weapons.Give("weapon.rifle");
            Assert.That(Weapons.Held, Is.SameAs(blade));

            var swordDamage = new List<float>();
            var swordDurations = new List<float>();
            var gunDamage = new List<float>();
            var gunIntervals = new List<float>();

            foreach (var mode in Modes)
            {
                yield return EnterMode(mode);

                // —— 剑:一段普攻 ——
                var swordTarget = DummyInFront(1.6f, "sword-target-" + mode);
                var started = Combat.Elapsed;
                yield return Tap(Mouse.leftButton);
                Assert.That(Weapons.CurrentAttack, Is.Not.Null, $"{mode}:普攻键打出剑的第一段。");
                yield return WaitUntilIdle();
                var duration = Combat.Elapsed - started;

                Assert.That(swordTarget.DamagingHits, Is.EqualTo(1), $"{mode}:这一下命中靶子一次。");
                swordDamage.Add(swordTarget.DamageTaken);
                swordDurations.Add(duration);
                Object.Destroy(swordTarget.gameObject);
                yield return WaitFrames(3);

                // —— 枪:按住打两发,量单发伤害与两发之间的间隔 ——
                yield return Tap(Keyboard.digit2Key);
                yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
                Assert.That(Weapons.Held, Is.SameAs(rifle), $"{mode}:换到了步枪。");
                // 靶子放得近一点:枪有随机的散布(步枪 2.5 度),6 米外每发是否必中看运气,
                // 而这里要量的是单发伤害与两发之间的间隔,距离近到散布不可能打偏才稳定。
                var gunTarget = DummyInFront(2.5f, "gun-target-" + mode);

                var shotTimes = new List<float>();
                var shotDamage = new List<float>();
                Combat.Bus.Subscribe<ShotFiredEvent>(_ => shotTimes.Add(Combat.Elapsed), this);
                var damageBefore = gunTarget.DamageTaken;
                Press(Mouse.leftButton);
                for (var i = 0; i < 300 && shotTimes.Count < 2; i++)
                {
                    yield return null;
                }

                Release(Mouse.leftButton);
                yield return WaitGameSeconds(0.6f);

                Assert.That(shotTimes, Has.Count.GreaterThanOrEqualTo(2), $"{mode}:按住连射打出了两发以上。");
                Assert.That(gunTarget.DamagingHits, Is.GreaterThanOrEqualTo(1), $"{mode}:至少一发命中靶子。");
                gunIntervals.Add(shotTimes[1] - shotTimes[0]);
                gunDamage.Add((gunTarget.DamageTaken - damageBefore) / gunTarget.DamagingHits);
                Object.Destroy(gunTarget.gameObject);

                // 换回剑,下一个档位继续量剑。
                yield return Tap(Keyboard.digit1Key);
                yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
                Assert.That(Weapons.Held, Is.SameAs(blade));
                yield return WaitGameSeconds(Mathf.Max(blade.SkillCooldown.CurrentDuration, 0.3f));
            }

            Debug.Log($"[Shards][Test] 三个档位下的剑伤害:{string.Join("、", swordDamage)};枪伤害:{string.Join("、", gunDamage)};" +
                      $"剑攻击时长:{string.Join("、", swordDurations)};枪射击间隔:{string.Join("、", gunIntervals)}。");

            Assert.That(swordDamage, Is.All.EqualTo(swordDamage[0]), "同一把剑在三个档位下的伤害相同。");
            Assert.That(gunDamage, Is.All.EqualTo(gunDamage[0]).Within(1e-3f), "同一把枪在三个档位下的单发伤害相同。");
            Assert.That(swordDurations, Is.All.EqualTo(swordDurations[0]).Within(FrameSeconds * 2f), "同一把剑在三个档位下的攻击时长(冷却)相同。");
            Assert.That(gunIntervals, Is.All.EqualTo(gunIntervals[0]).Within(FrameSeconds * 2f), "同一把枪在三个档位下的射击间隔(冷却)相同。");

            // 与数据表对得上:伤害来自武器定义与这一段/这一枪的系数。
            Assert.That(swordDamage[0], Is.EqualTo(blade.Damage * blade.Def.Combo.Stages[0].DamageScale).Within(1e-3f));
            Assert.That(gunDamage[0], Is.EqualTo(rifle.Damage * rifle.Def.Shot.DamageScale).Within(1e-3f));
        }

        /// <summary>进入一个档位并把角色与瞄准都摆好:站在场地中间、面朝北、让瞄准方向朝北。</summary>
        private IEnumerator EnterMode(ViewModeId mode)
        {
            Player.Teleport(Vector3.up * Arena.FloorHeight);
            Player.SnapFacing(Vector3.forward);
            Views.Enter(mode, ArenaContext());
            yield return WaitUntilGrounded();
            yield return AimNorth();
        }
    }
}
