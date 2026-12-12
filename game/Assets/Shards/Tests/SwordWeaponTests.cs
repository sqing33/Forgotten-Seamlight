using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.TestFixtures;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 8.3:剑——多段连击与更大的终结段、格挡与弹反(含弹回投射物)、突进斩,以及铁刃与细剑两把剑。
    /// 对应 weapons 规格"剑"的三个场景和"同类型武器技能不同"。
    /// </summary>
    public sealed class SwordWeaponTests : WeaponCombatTestBase
    {
        /// <summary>
        /// weapons"剑"/场景"多段连击":连续按普攻键时剑依次打出各段挥砍,最后一段的范围和硬直大于前几段。
        /// 用 weapons.json 里的铁刃(三段)。
        /// </summary>
        [UnityTest]
        public IEnumerator IronBlade_RepeatedPrimaryAttacks_PlayEveryStageInOrder_AndTheFinisherIsBigger()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var blade = Weapons.Held;
            var stages = blade.Def.Combo.Stages;
            var dummy = DummyInFront(1.6f);
            var stageIds = new List<string>();

            yield return PlayFullCombo(stageIds, stages.Count);

            Assert.That(stageIds, Is.EqualTo(new[] { stages[0].Id, stages[1].Id, stages[2].Id }), "剑依次打出各段挥砍。");
            Assert.That(dummy.DamagingHits, Is.EqualTo(stages.Count), "每一段都命中面前的靶子一次。");

            // 中间几段范围有变化,但最后一段一定更大、硬直更重。
            var finisher = stages[stages.Count - 1];
            var finisherShape = blade.GetHitShape(finisher);
            foreach (var earlier in stages)
            {
                if (ReferenceEquals(earlier, finisher))
                {
                    continue;
                }

                var shape = blade.GetHitShape(earlier);
                Assert.That(finisherShape.Radius, Is.GreaterThanOrEqualTo(shape.Radius), "最后一段的范围不小于前几段。");
                Assert.That(finisherShape.Angle, Is.GreaterThanOrEqualTo(shape.Angle), "最后一段扫过的角度不小于前几段。");
                Assert.That(finisher.Stagger, Is.GreaterThan(earlier.Stagger), "最后一段的硬直大于前几段。");
            }

            Assert.That(finisherShape.Radius, Is.GreaterThan(blade.GetHitShape(stages[0]).Radius), "最后一段的范围确实比第一段大。");
            Assert.That(finisher.TotalDuration, Is.GreaterThan(stages[0].TotalDuration), "最后一段的硬直也体现在更长的动作上。");
        }

        /// <summary>
        /// weapons"剑"/场景"连击重置":打出两段后停顿超过连击间隔,下一次普攻从第一段重新开始。
        /// </summary>
        [UnityTest]
        public IEnumerator IronBlade_PausingLongerThanTheComboInterval_StartsOverFromTheFirstStage()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var blade = Weapons.Held;
            var stages = blade.Def.Combo.Stages;
            DummyInFront(1.6f);
            var stageIds = new List<string>();

            // 先打出前两段。
            yield return PlayFullCombo(stageIds, 2);
            Assert.That(stageIds, Is.EqualTo(new[] { stages[0].Id, stages[1].Id }));

            // 停顿超过连击间隔(数据里的 resetInterval)。
            yield return WaitGameSeconds(blade.Def.Combo.ResetInterval + FrameSeconds * 5f);

            yield return Tap(Mouse.leftButton);
            Assert.That(Weapons.CurrentAttack?.Def.Id, Is.EqualTo(stages[0].Id), "停顿之后从第一段重新开始。");
            Assert.That(blade.Combo.CurrentStage, Is.Zero);
            yield return WaitUntilIdle();
        }

        /// <summary>
        /// weapons"剑"/场景"突进斩":释放剑的武器技能时,角色朝瞄准方向突进,对路径上的敌人造成伤害,技能进入冷却。
        /// </summary>
        [UnityTest]
        public IEnumerator IronBlade_Skill_DashesAlongTheAim_DamagesWhatItPassesThrough_AndGoesOnCooldown()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var blade = Weapons.Held;
            var dash = blade.Def.Skill.Timeline;
            var start = Player.Position;

            // 靶子放在突进路线的两侧,仍在判定盒的宽度之内,不挡住角色的去路(与 8.1 的突进测试同一个做法)。
            var side = Vector3.right * (dash.Shape.Width * 0.5f + 0.1f);
            var pathDummy = TestDummy.Create(Combat, start + Vector3.forward * 2f + side, "on-the-path");
            var offPath = TestDummy.Create(Combat, start + Vector3.forward * 2f - side * 3f, "off-the-path");

            Assert.That(blade.SkillCooldown.IsReady, Is.True, "前提:技能不在冷却中。");
            yield return Tap(Keyboard.qKey);
            Assert.That(Weapons.CurrentAttack?.Def.Id, Is.EqualTo(dash.Id), "武器技能键放出的是突进斩。");
            yield return WaitGameSeconds(dash.Windup + dash.Active + FrameSeconds * 2f);
            var travelled = Planar(Player.Position - start).magnitude;
            Assert.That(travelled, Is.EqualTo(dash.Lunge).Within(0.05f), $"突进斩带着角色走完 {dash.Lunge} 米,实际走了 {travelled:F2} 米。");
            Assert.That(Vector3.Angle(Planar(Player.Position - start), Vector3.forward), Is.LessThan(1f), "突进沿瞄准方向。");
            yield return WaitUntilIdle();

            Assert.That(pathDummy.DamagingHits, Is.EqualTo(1), "路径上的敌人被突进斩命中一次。");
            Assert.That(pathDummy.DamageTaken, Is.EqualTo(blade.Damage * dash.DamageScale).Within(1e-3f), "突进斩的伤害 = 基础伤害 × 这一招的系数。");
            Assert.That(offPath.Hits, Is.Empty, "不在路径上的敌人不受影响。");
            Assert.That(blade.SkillCooldown.IsReady, Is.False, "技能进入冷却。");
            Assert.That(blade.SkillCooldown.Remaining, Is.GreaterThan(blade.Def.Skill.Cooldown - 1.5f), "冷却时长取自武器数据,刚放开时还剩几乎全部。");
            Assert.That(blade.SkillCooldown.CurrentDuration, Is.EqualTo(blade.Def.Skill.Cooldown).Within(0.001f));

            // 冷却中再按一次:不释放。
            yield return Tap(Keyboard.qKey);
            yield return WaitFrames(3);
            Assert.That(Weapons.CurrentAttack, Is.Null, "冷却中不能再放技能。");
        }

        /// <summary>
        /// weapons"剑":格挡与弹反。按住专属动作键格挡,窗口内到来的可弹反攻击被弹反;
        /// 被弹反的投射物改变阵营,飞回去伤害原来的发射者。
        /// </summary>
        [UnityTest]
        public IEnumerator IronBlade_Guard_ParriesAnIncomingBullet_AndSendsItBackToItsShooter()
        {
            yield return SpawnArmed("weapon.iron_blade");
            // 敌人站在那里朝玩家开枪:靶子既是投射物的发起者,也是弹回去之后的落点。
            var shooter = TestDummy.Create(Combat, Player.Position + Vector3.forward * 6f, "shooter", Faction.Enemy, 500f);
            shooter.Actor.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            Physics.SyncTransforms();

            var parried = 0;
            Combat.Bus.Subscribe<ParrySucceededEvent>(evt => parried += ReferenceEquals(evt.Defender, Player.Unit) ? 1 : 0, this);

            // 先让一发子弹飞过来,等它离命中还有零点一秒左右再按下格挡:落在弹反窗口里。
            var spec = new Shards.Core.Build.ProjectileSpec { Visual = "bullet", Speed = 20f, Range = 20f, Radius = 0.1f };
            var state = new ProjectileState(shooter.Unit, Combat.Context.NextAttackId()) { BaseDamage = 5f };
            var bullet = Projectiles.Launch(state, spec, shooter.Actor.Center + (Player.Center - shooter.Actor.Center).normalized, (Player.Center - shooter.Actor.Center).normalized);
            Assert.That(bullet, Is.Not.Null);
            var guardAt = Player.Position + Vector3.forward * 2.2f;
            for (var i = 0; i < 300 && bullet.Position.z > guardAt.z; i++)
            {
                yield return null;
            }

            Press(Mouse.rightButton);
            for (var i = 0; i < 120 && !state.IsReflected && bullet.IsFlying; i++)
            {
                yield return null;
            }

            yield return WaitFrames(2);

            Assert.That(parried, Is.EqualTo(1), "格挡窗口内到来的攻击被弹反。");
            Assert.That(state.IsReflected, Is.True, "投射物被弹反,归属改成弹反者。");
            Assert.That(state.Faction, Is.EqualTo(Player.Combat.Faction));
            Assert.That(Player.Health, Is.EqualTo(Player.MaxHealth), "弹反之后自己没有受伤。");
            yield return WaitGameSeconds(0.6f);
            Assert.That(shooter.DamagingHits, Is.EqualTo(1), "弹回去的子弹伤害了原来的发射者。");

            Release(Mouse.rightButton);
            yield return null;
            yield return WaitGameSeconds(Combat.Config.Guard.WhiffCooldown + FrameSeconds * 2f);
        }

        /// <summary>
        /// weapons"同类型的不同武器"/场景"同类型武器技能不同":铁刃与细剑的专属动作都是格挡,
        /// 但普攻节奏(段数与时长)、武器技能(突进距离与冷却)不同。
        /// </summary>
        [UnityTest]
        public IEnumerator IronBladeAndRapier_ShareTheGuardSpecial_ButTheirCombosAndSkillsDiffer()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var blade = Weapons.Held;
            var rapier = Weapons.Give("weapon.rapier");
            Assert.That(rapier, Is.Not.Null, "两把剑都在携带上限之内。");

            // 同类型:都是剑,专属动作都是格挡。
            Assert.That(blade.Type, Is.EqualTo(rapier.Type));
            Assert.That(blade.Def.SpecialDescKey, Is.EqualTo(rapier.Def.SpecialDescKey), "同类型共享专属动作的说明(都是格挡)。");
            Press(Mouse.rightButton);
            yield return WaitFrames(2);
            Assert.That(Player.Unit.Guard.IsGuarding, Is.True, "持铁刃时格挡。");
            Release(Mouse.rightButton);
            yield return WaitGameSeconds(Combat.Config.Guard.WhiffCooldown + FrameSeconds * 2f);

            // 普攻节奏不同:段数与每段时长都不同。
            Assert.That(blade.Def.Combo.Stages.Count, Is.Not.EqualTo(rapier.Def.Combo.Stages.Count), "两把剑的连击段数不同。");
            Assert.That(blade.Def.Combo.Stages[0].TotalDuration, Is.GreaterThan(rapier.Def.Combo.Stages[0].TotalDuration), "细剑出手更快。");

            // 武器技能不同:先放铁刃的,再换到细剑放它的。
            yield return Tap(Keyboard.qKey);
            var bladeSkillId = Weapons.CurrentAttack?.Def.Id;
            yield return WaitUntilIdle();
            var bladeCooldown = blade.SkillCooldown.CurrentDuration;
            Assert.That(bladeCooldown, Is.EqualTo(blade.Def.Skill.Cooldown).Within(0.001f));

            Assert.That(Weapons.Inventory.SwitchTo(rapier.SlotIndex), Is.True);
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Assert.That(Weapons.Held, Is.SameAs(rapier));

            // 换到细剑之后专属动作还是格挡。
            Press(Mouse.rightButton);
            yield return WaitFrames(2);
            Assert.That(Player.Unit.Guard.IsGuarding, Is.True, "持细剑时同样是格挡。");
            Release(Mouse.rightButton);
            yield return WaitGameSeconds(Combat.Config.Guard.WhiffCooldown + FrameSeconds * 2f);

            yield return Tap(Keyboard.qKey);
            var rapierSkillId = Weapons.CurrentAttack?.Def.Id;
            yield return WaitUntilIdle();

            Assert.That(rapierSkillId, Is.Not.EqualTo(bladeSkillId), "两把剑的武器技能不是同一招。");
            Assert.That(rapier.Def.Skill.Timeline.Lunge, Is.GreaterThan(blade.Def.Skill.Timeline.Lunge), "细剑的突进更远。");
            Assert.That(rapier.Def.Skill.Cooldown, Is.LessThan(blade.Def.Skill.Cooldown), "细剑的技能冷却更短。");
        }
    }
}
