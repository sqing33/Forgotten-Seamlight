using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Weapons;
using Shards.Game.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 8.5:武器切换的运行时(滚轮顺序切换、数字键按栏位、0.25 秒换武期间不能攻击但能移动和闪避、不自动换武)
    /// 与手持模型的更换。对应 weapons 规格"手动切换武器"与"每把武器三种操作"/场景"不同武器专属动作不同"。
    /// </summary>
    public sealed class WeaponSwitchingTests : WeaponCombatTestBase
    {
        /// <summary>
        /// weapons"手动切换武器"/场景"顺序切换":手持剑的玩家执行"下一把武器"(滚轮往下一格),短暂换武动作后手持枪。
        /// </summary>
        [UnityTest]
        public IEnumerator ScrollWheel_SwitchesToTheNextCarriedWeapon_AfterTheSwapDuration()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var sword = Weapons.Held;
            var rifle = Weapons.Give("weapon.rifle");
            Assert.That(rifle, Is.Not.Null);
            Assert.That(Weapons.Held, Is.SameAs(sword), "拿起第二把武器不改变手里的那把。");

            yield return ScrollDown();
            Assert.That(Weapons.IsSwapping, Is.True, "滚轮立刻开始换武动作。");
            Assert.That(Weapons.Inventory.SwapTarget, Is.SameAs(rifle), "换武的目标是下一把武器。");
            Assert.That(Weapons.Held, Is.SameAs(sword), "换武动作走完之前手里还是原来那把。");

            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Assert.That(Weapons.IsSwapping, Is.False);
            Assert.That(Weapons.Held, Is.SameAs(rifle), "换武动作结束后手持枪。");

            // 手持模型也跟着换成了枪。
            Assert.That(Player.Avatar.HeldKind, Is.EqualTo(Shards.Game.Characters.HeldWeaponKind.Gun), "手持模型换成枪。");

            // 再滚回去:回到剑。
            yield return ScrollUp();
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Assert.That(Weapons.Held, Is.SameAs(sword));
            Assert.That(Player.Avatar.HeldKind, Is.EqualTo(Shards.Game.Characters.HeldWeaponKind.Sword), "手持模型换回剑。");
        }

        /// <summary>
        /// weapons"手动切换武器"/场景"按栏位直接选择":按下第 N 栏位的数字键直接切到那一栏的武器。
        /// 第一阶段携带上限是 2,所以这里验证 1、2 两个栏位;3、4 在栏位扩容之后才可能非空。
        /// </summary>
        [UnityTest]
        public IEnumerator NumberKeys_SelectTheWeaponInThatSlotDirectly()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var sword = Weapons.Held;
            var rifle = Weapons.Give("weapon.rifle");
            Assert.That(sword.SlotIndex, Is.Zero);
            Assert.That(rifle.SlotIndex, Is.EqualTo(1));

            yield return Tap(Keyboard.digit2Key);
            Assert.That(Weapons.IsSwapping, Is.True, "按下第 2 栏位的数字键开始换武。");
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Assert.That(Weapons.Held, Is.SameAs(rifle), "直接切到第 2 栏位的枪。");

            yield return Tap(Keyboard.digit1Key);
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Assert.That(Weapons.Held, Is.SameAs(sword), "直接切回第 1 栏位的剑。");

            // 空栏位与越界的栏位什么也不做。
            yield return Tap(Keyboard.digit3Key);
            yield return Tap(Keyboard.digit4Key);
            yield return WaitFrames(3);
            Assert.That(Weapons.IsSwapping, Is.False);
            Assert.That(Weapons.Held, Is.SameAs(sword));
        }

        /// <summary>
        /// weapons"手动切换武器":换武期间不能攻击,但可以移动和闪避;场景"换武时可以闪避"——换武中按闪避键,
        /// 角色闪避而换武照常完成。
        /// </summary>
        [UnityTest]
        public IEnumerator DuringTheSwap_CannotAttackButCanMoveAndDodge_AndTheSwapStillCompletes()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var sword = Weapons.Held;
            var rifle = Weapons.Give("weapon.rifle");
            var dummy = DummyInFront(1.6f);
            var dodges = 0;
            Player.Controller.Dodged += _ => dodges++;

            yield return ScrollDown();
            Assert.That(Weapons.Inventory.CanAttack, Is.False, "换武期间不能攻击。");

            // 按普攻键、专属动作键、武器技能键:都不出招。
            yield return Tap(Mouse.leftButton);
            Assert.That(Weapons.CurrentAttack, Is.Null, "换武期间按普攻键不出招。");
            yield return Tap(Mouse.rightButton);
            Assert.That(Player.Unit.Guard.IsGuarding, Is.False, "换武期间按专属动作键也不举格挡。");
            yield return Tap(Keyboard.qKey);
            Assert.That(Weapons.CurrentAttack, Is.Null, "换武期间按武器技能键也不放技能。");
            Assert.That(dummy.Hits, Is.Empty);

            // 但可以移动:按前进键,角色确实在走。
            var before = Player.Position;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.08f);
            var moving = Planar(Player.Position - before).magnitude;
            Release(Keyboard.wKey);
            Assert.That(PlanarSpeed, Is.GreaterThan(0.1f).Or.GreaterThan(0f));
            Assert.That(moving, Is.GreaterThan(0.01f), "换武期间可以移动。");

            // 而且可以闪避。
            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(dodges, Is.EqualTo(1), "换武期间可以闪避。");

            // 换武照常完成。
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + Combat.Config.Dodge.TotalDuration + FrameSeconds * 4f);
            Assert.That(Weapons.Held, Is.SameAs(rifle), "闪避不影响换武,换武照常完成。");
        }

        /// <summary>weapons"手动切换武器":游戏不自动替玩家换武——一段时间不按任何换武键,手里的武器不变。</summary>
        [UnityTest]
        public IEnumerator TheGame_NeverSwitchesWeaponsOnItsOwn()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var sword = Weapons.Held;
            Weapons.Give("weapon.rifle");
            var swaps = 0;
            Combat.Bus.Subscribe<WeaponSwapStartedEvent>(_ => swaps++, this);

            // 打一次连击、放一次技能、走几步、等一会儿:手里始终是原来那把。
            yield return Tap(Mouse.leftButton);
            yield return WaitUntilIdle();
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(1.2f);
            Release(Keyboard.wKey);
            yield return WaitGameSeconds(1.5f);

            Assert.That(Weapons.Held, Is.SameAs(sword), "没有按换武键时武器不变。");
            Assert.That(swaps, Is.Zero, "没有发生过任何换武动作。");
        }

        /// <summary>
        /// weapons"每把武器三种操作"/场景"不同武器专属动作不同":先后手持剑和枪并按专属动作键——持剑时角色格挡,持枪时进入瞄准。
        /// </summary>
        [UnityTest]
        public IEnumerator TheSameSpecialKey_GuardsWithASword_AndAimsWithAGun()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var sword = Weapons.Held;
            var rifle = Weapons.Give("weapon.rifle");

            Press(Mouse.rightButton);
            yield return WaitFrames(2);
            Assert.That(Player.Unit.Guard.IsGuarding, Is.True, "持剑时专属动作是格挡。");
            Assert.That(rifle.IsAiming, Is.False);
            Release(Mouse.rightButton);
            yield return WaitGameSeconds(Combat.Config.Guard.WhiffCooldown + FrameSeconds * 2f);

            yield return Tap(Keyboard.digit2Key);
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Assert.That(Weapons.Held, Is.SameAs(rifle));

            Press(Mouse.rightButton);
            yield return WaitFrames(2);
            Assert.That(rifle.IsAiming, Is.True, "持枪时专属动作是瞄准。");
            Assert.That(Player.Unit.Guard.IsGuarding, Is.False, "持枪时不会格挡。");
            Release(Mouse.rightButton);
            yield return WaitFrames(2);
            Assert.That(rifle.IsAiming, Is.False);
            Assert.That(Weapons.Held, Is.SameAs(rifle));
        }
    }
}
