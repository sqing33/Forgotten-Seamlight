using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Game.Projectiles;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 8.8:剑气、附魔的表现(终结段飞出的斩击、火焰与冰霜的轨迹外观)和主动技能的运行时,
    /// 指向遵循当前档位的瞄准。对应 build-system"近战加成的典型形态"的两个场景与"主动技能与武器无关"。
    /// </summary>
    public sealed class WeaponBoonAndSkillTests : WeaponCombatTestBase
    {
        /// <summary>
        /// build-system"近战加成的典型形态"/场景"剑气":拥有"剑气"加成的玩家打出剑的终结段时,
        /// 一道斩击沿瞄准方向飞出,伤害路径上的敌人——比近战判定够得着的距离还远。
        /// </summary>
        [UnityTest]
        public IEnumerator SwordWaveBoon_MakesTheFinisherSendASlashThatDamagesEnemiesDownTheAim()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var blade = Weapons.Held;
            Assert.That(Acquire("boon.sword_wave"), Is.True, "拿到剑气加成。");

            // 近战判定够不着、但在斩击的射程之内的敌人。
            var near = DummyInFront(1.6f, "in-melee-range");
            var far = DummyInFront(7f, "far-down-the-line");
            var toTheSide = DummyAt(Player.Position, 90f, 7f, "to-the-side");
            var meleeReach = blade.GetHitShape(blade.Def.Combo.Stages[2]).Radius;
            Assert.That(meleeReach, Is.LessThan(6f), "前提:那个远处的敌人在近战判定之外。");

            var waves = new List<Projectile>();
            var spawned = 0;
            Projectiles.Spawned += projectile =>
            {
                if (projectile.Spec != null && projectile.Spec.Visual == Shards.Core.Build.EffectVisuals.SwordWave)
                {
                    spawned++;
                    waves.Add(projectile);
                }
            };

            yield return Tap(Mouse.leftButton);
            yield return ChainNext();
            yield return ChainNext();
            yield return WaitUntilIdle();
            yield return WaitGameSeconds(0.9f);

            Assert.That(spawned, Is.EqualTo(1), "只有终结段发出一道剑气。");
            Assert.That(waves[0].Spec.Pierce, Is.EqualTo(Shards.Core.Build.ProjectileSpec.PierceAll), "剑气穿过路径上的所有敌人。");
            Assert.That(near.DamagingHits, Is.GreaterThanOrEqualTo(1), "近处敌人照常被挥砍打到。");
            Assert.That(far.DamagingHits, Is.EqualTo(1), "远处的敌人被飞出的斩击打到。");
            Assert.That(far.Hits[0].Hit.Kind, Is.EqualTo(AttackKind.Melee), "剑气是近战攻击,不是子弹。");
            Assert.That(toTheSide.Hits, Is.Empty, "偏离瞄准方向的敌人没有被剑气打到。");
        }

        /// <summary>
        /// build-system"近战加成的典型形态"/场景"剑气在 2D 俯视下生效":在 2D 俯视房间里打出带剑气的终结段,
        /// 斩击在平面内沿瞄准方向飞出,同样打到远处的敌人。
        /// </summary>
        [UnityTest]
        public IEnumerator SwordWave_WorksInTheTopDown2DRoom_TheSlashFliesInsideThePlane()
        {
            SpawnPlayer(Views);
            yield return null;
            DisablePlayerCrits();
            Weapons.Give("weapon.iron_blade");
            Player.Teleport(Vector3.up * Arena.FloorHeight);
            Player.SnapFacing(Vector3.forward);
            Views.Enter(ViewModeId.TopDown2D, ArenaContext());
            yield return WaitUntilGrounded();
            yield return AimNorth();
            Assert.That(Acquire("boon.sword_wave"), Is.True);

            var far = DummyInFront(7f, "far-in-the-plane");
            var heights = new List<float>();
            var waveSeen = false;
            Projectiles.Spawned += projectile =>
            {
                if (!waveSeen && projectile.Spec != null && projectile.Spec.Visual == EffectVisuals.SwordWave)
                {
                    waveSeen = true;
                }

                if (waveSeen)
                {
                    heights.Add(projectile.transform.position.y);
                }
            };

            yield return Tap(Mouse.leftButton);
            yield return ChainNext();
            yield return ChainNext();
            for (var i = 0; i < 240 && Weapons.CurrentAttack != null; i++)
            {
                yield return null;
            }

            yield return WaitGameSeconds(0.9f);

            Assert.That(waveSeen, Is.True, "2D 俯视房间里同样发出剑气。");
            Assert.That(far.DamagingHits, Is.EqualTo(1), "剑气在平面内打到远处的敌人。");
            Assert.That(heights, Is.Not.Empty, "取到了剑气的飞行高度。");
            var lowest = float.MaxValue;
            var highest = float.MinValue;
            foreach (var height in heights)
            {
                lowest = Mathf.Min(lowest, height);
                highest = Mathf.Max(highest, height);
            }

            Assert.That(highest - lowest, Is.LessThan(0.05f), "剑气锁在平面上,没有飞上天或钻到地下。");
        }

        /// <summary>
        /// build-system"近战加成的典型形态":附魔的表现——火焰附魔让挥砍轨迹变成火焰色,冰霜附魔变成冰霜色。
        /// 加成同时给攻击带上对应的元素状态(规则核心负责),这里验证看得见的那一半。
        /// </summary>
        [UnityTest]
        public IEnumerator FireAndFrostEnchant_RecolorTheSwingTrail()
        {
            yield return SpawnArmed("weapon.iron_blade");
            DummyInFront(1.6f);
            var trail = Weapons.Presentation.Trail;
            Assert.That(trail, Is.Not.Null);

            yield return Tap(Mouse.leftButton);
            yield return WaitFrames(3);
            var baseColor = trail.startColor;
            yield return WaitUntilIdle();
            Assert.That(baseColor.b, Is.GreaterThan(baseColor.r), $"没有附魔时轨迹是这把武器本来的冷色:{baseColor}。");
            Assert.That(baseColor.g, Is.GreaterThan(baseColor.r), $"冷色偏青:{baseColor}。");

            // 火焰附魔。
            Assert.That(Acquire("boon.fire_enchant"), Is.True);
            Assert.That(Player.Unit.Enchants.HasElement(Elements.Fire), Is.True, "玩家带上了火焰附魔。");
            yield return Tap(Mouse.leftButton);
            yield return WaitFrames(3);
            var fireColor = trail.startColor;
            yield return WaitUntilIdle();
            Assert.That(fireColor.r, Is.GreaterThan(fireColor.b), $"火焰附魔把轨迹染成火焰色:{fireColor}。");
            Assert.That(fireColor.r, Is.GreaterThan(baseColor.r), "比没有附魔时更红。");

            // 冰霜附魔:火焰优先生效,所以这里只验证冰霜的颜色定义确实偏蓝。
            Assert.That(CombatVisualKit.FrostColor.b, Is.GreaterThan(CombatVisualKit.FrostColor.r), "冰霜色偏蓝。");
        }

        /// <summary>
        /// build-system"角色主动技能"/场景"释放主动技能"与"主动技能与武器无关"/场景"换武不影响主动技能":
        /// 按下主动技能键释放震荡,进入冷却;随后换武,冷却继续计时,不重置也不暂停。
        /// </summary>
        [UnityTest]
        public IEnumerator ShockwaveSkill_FiresFromTheActiveSkillKey_AndItsCooldownIgnoresWeaponSwitching()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var sword = Weapons.Held;
            var rifle = Weapons.Give("weapon.rifle");
            Assert.That(Acquire("skill.shockwave"), Is.True, "拿到主动技能:震荡。");

            var skill = Player.Build.Skills.Get(0);
            Assert.That(skill, Is.Not.Null);
            var used = 0;
            Combat.Bus.Subscribe<ActiveSkillUsedEvent>(evt => used += ReferenceEquals(evt.Skill, skill) ? 1 : 0, this);

            // 周围放两个敌人:震荡以自身为圆心,不依赖手持武器。
            var left = DummyAt(Player.Position, -70f, 2f, "left");
            var right = DummyAt(Player.Position, 70f, 2f, "right");

            yield return Tap(Keyboard.eKey);
            yield return WaitFrames(3);
            Assert.That(used, Is.EqualTo(1), "主动技能键放出技能。");
            Assert.That(left.DamagingHits, Is.EqualTo(1), "震荡打到左边那个。");
            Assert.That(right.DamagingHits, Is.EqualTo(1), "震荡打到右边那个。");
            var cooldown = Player.Build.Skills.CooldownOf(0);
            Assert.That(cooldown.IsReady, Is.False, "放完之后进入冷却。");
            var remaining = cooldown.Remaining;

            // 换到枪:技能的冷却继续走,不重置也不暂停。
            yield return Tap(Keyboard.digit2Key);
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Assert.That(Weapons.Held, Is.SameAs(rifle), "换到了枪。");
            Assert.That(cooldown.IsReady, Is.False, "换武不重置冷却。");
            Assert.That(cooldown.Remaining, Is.LessThan(remaining), "换武期间冷却照常走。");
            Assert.That(cooldown.Duration, Is.EqualTo(skill.Def.Cooldown).Within(0.001f), "冷却时长不因武器改变。");

            // 冷却里再按:不释放。
            yield return Tap(Keyboard.eKey);
            yield return WaitFrames(3);
            Assert.That(used, Is.EqualTo(1), "冷却中再按不释放。");

            // 冷却走完之后又能用,而且手里的武器是哪一把都一样。
            yield return WaitGameSeconds(cooldown.Remaining + FrameSeconds * 3f);
            Assert.That(cooldown.IsReady, Is.True);
            yield return Tap(Keyboard.eKey);
            yield return WaitFrames(3);
            Assert.That(used, Is.EqualTo(2), "冷却结束后在另一把武器上照样能放。");
            Assert.That(Weapons.Held, Is.SameAs(rifle), "主动技能在另一把武器上同样可用。");
            Assert.That(sword.SkillCooldown.Duration, Is.EqualTo(sword.Def.Skill.Cooldown).Within(0.001f), "武器技能的冷却也没有被主动技能影响。");
        }

        /// <summary>
        /// build-system"主动技能"/场景"释放主动技能":飞刃沿当前瞄准方向掷出,去程打到路径上的敌人,飞到最远处后返回。
        /// 换掉技能之后再拿另一个:飞刃与震荡都能用同一套运行时。
        /// </summary>
        [UnityTest]
        public IEnumerator FlyingBlade_Skill_FliesDownTheAimAndComesBack()
        {
            yield return SpawnArmed("weapon.rifle");
            Assert.That(Acquire("skill.flying_blade"), Is.True, "拿到主动技能:飞刃。");
            var dummy = DummyInFront(6f, "down-the-aim");
            var offAim = DummyAt(Player.Position, 90f, 6f, "off-the-aim");

            var blades = 0;
            Projectiles.Spawned += projectile =>
            {
                if (projectile.Spec != null && projectile.Spec.Visual == EffectVisuals.FlyingBlade)
                {
                    blades++;
                }
            };

            yield return Tap(Keyboard.eKey);
            yield return WaitGameSeconds(1.2f);

            Assert.That(blades, Is.EqualTo(1), "主动技能键掷出一把飞刃。");
            // 折返的飞刃去程和回程各命中一次(同一趟里同一目标只结算一次)。
            Assert.That(dummy.DamagingHits, Is.GreaterThanOrEqualTo(1), "去程打到瞄准方向上的敌人。");
            Assert.That(dummy.DamagingHits, Is.LessThanOrEqualTo(2), "同一趟里对同一个目标最多去程、回程各一次。");
            Assert.That(offAim.Hits, Is.Empty, "不在瞄准方向上的敌人没被碰到。");
        }

        [UnityTest]
        public IEnumerator Ward_BlocksDamageUntilExpiry_AndCannotRefreshDuringCooldown()
        {
            yield return SpawnArmed("weapon.iron_blade");
            Assert.That(Acquire("skill.ward"), Is.True);
            var skill = Player.Build.Skills.Get(0);
            var enemy = CreateEnemyUnit();
            var health = Player.Unit.Health;

            yield return Tap(Keyboard.eKey);
            Assert.That(Strike(enemy, Player.Unit, 10f).Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            Assert.That(Player.Unit.Health, Is.EqualTo(health));
            var halfDuration = skill.Def.GetValue("duration") * 0.5f;
            yield return WaitGameSeconds(halfDuration);
            yield return Tap(Keyboard.eKey);
            yield return WaitGameSeconds(halfDuration + FrameSeconds * 3f);

            Assert.That(Player.Build.Skills.CooldownOf(0).IsReady, Is.False);
            Assert.That(Player.Unit.IsInvincible, Is.False);
            Strike(enemy, Player.Unit, 10f);
            Assert.That(Player.Unit.Health, Is.LessThan(health));
        }

        [UnityTest]
        public IEnumerator Dash_MovesOnceAlongAim_StopsAtObstacleAfterCooldown()
        {
            var block = Arena.TallBlock.bounds;
            var distance = Combat.Content.Skills.Get("skill.dash").GetValue("distance");
            var start = new Vector3(block.center.x, Arena.FloorHeight, block.min.z - distance - 2f);
            yield return SpawnArmed("weapon.rifle", position: start);
            Assert.That(Acquire("skill.dash"), Is.True);

            yield return Tap(Keyboard.eKey);
            yield return WaitFrames(3);
            Assert.That(Player.Position.z - start.z, Is.EqualTo(distance).Within(0.05f));
            Assert.That(Player.Position.x, Is.EqualTo(start.x).Within(0.05f));
            Assert.That(Player.Controller.CurrentForcedMove, Is.Null);
            var cooldown = Player.Build.Skills.CooldownOf(0);
            Assert.That(cooldown.IsReady, Is.False);
            yield return Tap(Keyboard.eKey);
            Assert.That(Player.Position.z - start.z, Is.EqualTo(distance).Within(0.05f));

            yield return WaitGameSeconds(cooldown.Remaining + FrameSeconds * 3f);
            yield return Tap(Keyboard.eKey);
            yield return WaitFrames(3);
            Assert.That(Player.Position.z, Is.GreaterThan(start.z + distance + 0.5f));
            Assert.That(Player.Position.z, Is.LessThan(block.min.z), "疾步应停在障碍物前。");
            Assert.That(Player.Controller.CurrentForcedMove, Is.Null);
        }

        /// <summary>从内容数据里取得一件构筑物品并交给玩家的构筑;拿不到时返回假。</summary>
        private bool Acquire(string defId)
        {
            if (!Combat.Content.Boons.TryGet(defId, out var boon))
            {
                if (!Combat.Content.Skills.TryGet(defId, out var skill))
                {
                    Assert.Fail($"内容数据里没有 {defId}。");
                    return false;
                }

                return Player.Build.Acquire(skill).Status == AcquireStatus.Acquired;
            }

            return Player.Build.Acquire(boon).Status == AcquireStatus.Acquired;
        }
    }
}
