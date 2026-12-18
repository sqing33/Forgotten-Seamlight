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
    /// 任务 8.10 + WP-06:武器跨档位一致性——同一把剑、同一把枪在六个档位下对同种靶子的基础伤害与冷却相同。
    /// 对应 view-modes"同一份三维世界"/场景"武器数值跨档位一致"与 W02。
    /// </summary>
    public sealed class WeaponCrossModeTests : WeaponCombatTestBase
    {
        private static readonly ViewModeId[] Modes =
        {
            ViewModeId.OverTheShoulder, ViewModeId.FirstPerson, ViewModeId.TopDown3D,
            ViewModeId.SideScroll25D, ViewModeId.SideScroll2D, ViewModeId.TopDown2D,
        };

        /// <summary>
        /// 同一把剑(铁刃)在六个档位下对同种靶子:第一段的伤害相同,整段攻击的时长(攻击冷却)相同;
        /// 同一把枪(步枪)在六个档位下:单发伤害相同,两发之间的间隔相同。
        /// </summary>
        [UnityTest]
        public IEnumerator TheSameSwordAndTheSameGun_DealTheSameDamageWithTheSameCooldown_InAllSixViewModes()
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

                // —— 剑:一段普攻,靶子在屏幕右侧 ——
                var swordTarget = DummyRight(1.6f, "sword-target-" + mode);
                yield return AimAt(mode, new Vector3(Player.AimOrigin.x + 3f, Arena.FloorHeight, Player.AimOrigin.z));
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
                var gunTarget = DummyRight(2.5f, "gun-target-" + mode);
                yield return AimAt(mode, gunTarget.Actor.Center, expectRight: false);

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

            Debug.Log($"[Shards][Test] 六个档位下的剑伤害:{string.Join("、", swordDamage)};枪伤害:{string.Join("、", gunDamage)};" +
                      $"剑攻击时长:{string.Join("、", swordDurations)};枪射击间隔:{string.Join("、", gunIntervals)}。");

            Assert.That(swordDamage, Is.All.EqualTo(swordDamage[0]), "同一把剑在六个档位下的伤害相同。");
            Assert.That(gunDamage, Is.All.EqualTo(gunDamage[0]).Within(1e-3f), "同一把枪在六个档位下的单发伤害相同。");
            Assert.That(swordDurations, Is.All.EqualTo(swordDurations[0]).Within(FrameSeconds * 2f), "同一把剑在六个档位下的攻击时长(冷却)相同。");
            Assert.That(gunIntervals, Is.All.EqualTo(gunIntervals[0]).Within(FrameSeconds * 2f), "同一把枪在六个档位下的射击间隔(冷却)相同。");

            // 与数据表对得上:伤害来自武器定义与这一段/这一枪的系数。
            Assert.That(swordDamage[0], Is.EqualTo(blade.Damage * blade.Def.Combo.Stages[0].DamageScale).Within(1e-3f));
            Assert.That(gunDamage[0], Is.EqualTo(rifle.Damage * rifle.Def.Shot.DamageScale).Within(1e-3f));
        }

        /// <summary>进入一个档位并把角色与瞄准都摆好:站在场地中央、瞄准屏幕右侧(+X)。</summary>
        private IEnumerator EnterMode(ViewModeId mode)
        {
            Player.Teleport(new Vector3(0f, Arena.FloorHeight, 0f));
            Player.SnapFacing(Vector3.forward);
            Views.Enter(mode, ArenaContext());
            yield return WaitUntilGrounded();
            yield return AimAt(mode, new Vector3(Player.AimOrigin.x + 3f, Arena.FloorHeight, Player.AimOrigin.z));
            yield return WaitFrames(CameraSettleFrames);
        }

        /// <summary>用当前档位的瞄准方式对准某个世界点;对准后断言瞄准的水平方向指向 +X。</summary>
        private IEnumerator AimAt(ViewModeId mode, Vector3 worldPoint, bool expectRight = true)
        {
            if (Views.PointerMode == AimPointerMode.ScreenCenter)
            {
                Views.SetLook(90f, 0f);
            }
            else
            {
                Set(Mouse.position, (Vector2)Bootstrap.MainCamera.WorldToScreenPoint(worldPoint));
            }

            yield return WaitFrames(CameraSettleFrames);
            if (expectRight)
            {
                Assert.That(Vector3.Angle(Player.Combat.Aim.PlanarDirection, Vector3.right), Is.LessThan(5f), $"{mode}:前提:瞄准方向朝屏幕右侧。");
            }
            else
            {
                // 瞄准点落在靶子碰撞体表面(俯视 3D 会吸附到表面的命中点),方向应该大致指向靶子中心。
                Assert.That(Player.Combat.Aim.IsValid, Is.True, $"{mode}:瞄准有效。");
                var toTarget = (worldPoint - Player.Combat.Aim.Origin).normalized;
                Assert.That(Vector3.Dot(Player.Combat.Aim.Direction, toTarget), Is.GreaterThan(0.85f), $"{mode}:瞄准方向指向靶子。");
            }
        }

        private TestDummy DummyRight(float distance, string id)
        {
            return TestDummy.Create(Combat, Player.Position + Vector3.right * distance, id);
        }
    }
}
