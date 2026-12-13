using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Weapons;
using Shards.Game.Interaction;
using Shards.Game.TestFixtures;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 8.9:可拾取武器的场景物体——靠近时发出比较数据、满栏时发起替换、旧武器掉落并可换回、离房后消失。
    /// 对应 weapons 规格"拾取与替换武器"与"武器比较"。
    /// </summary>
    public sealed class WeaponPickupTests : WeaponCombatTestBase
    {
        /// <summary>测试用的交互提示键:内容数据里的那两个键由整合任务补文案,这里只验证"用哪个键"。</summary>
        private static readonly string[] PromptKeys = { WeaponPickup.PickupPromptKey, WeaponPickup.ReplacePromptKey };

        /// <summary>
        /// weapons"武器比较"/场景"拾取前看到对比":玩家靠近一把掉落的武器时,游戏给出它的各项信息以及与手持武器的对比。
        /// </summary>
        [UnityTest]
        public IEnumerator ApproachingADroppedWeapon_ReportsItsComparisonWithTheHeldOne()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var held = Weapons.Held;
            var candidate = Player.Build.Weapons.Create("weapon.rapier", Rarity.Rare);
            var pickup = WeaponPickup.Create(Bootstrap.Interactions, candidate, Player.Position + Vector3.forward * 1.2f);

            var comparisons = new List<WeaponComparison>();
            pickup.Compared += (_, comparison) => comparisons.Add(comparison);

            // 走到它跟前:交互器把它选为目标时会调用 SetFocused,对比就发出来了。
            yield return WaitFrames(20);

            Assert.That(comparisons, Has.Count.EqualTo(1), "靠近时发出了对比数据。");
            var comparison = comparisons[0];
            Assert.That(comparison.Candidate.Weapon.Def.Id, Is.EqualTo("weapon.rapier"));
            Assert.That(comparison.Current.Weapon.Def.Id, Is.EqualTo("weapon.iron_blade"), "对比的另一方是手持的武器。");
            Assert.That(comparison.Rows, Is.Not.Empty, "逐项列出了数值对比。");
            Assert.That(pickup.PromptKey, Is.EqualTo(WeaponPickup.PickupPromptKey), "栏位没满时提示是拾取。");
            Assert.That(pickup.IsAvailable, Is.True);

            // 提示键必须在内容数据里有文案(整合任务补上之后这条才成立;这里先验证键名本身不是空的)。
            Assert.That(pickup.PromptKey, Is.Not.Empty);
            Assert.That(PromptKeys, Is.All.Not.Empty);
            Assert.That(held, Is.SameAs(Weapons.Held));
        }

        /// <summary>
        /// weapons"拾取与替换武器"/场景"离开房间前可以换回":满栏位时拾取新武器要替换一把现有武器,
        /// 被替换的旧武器掉在房间里;离开房间之前走回去与它交互就能换回来;离开房间之后它不再保留。
        /// </summary>
        [UnityTest]
        public IEnumerator ReplacingAWeapon_DropsTheOldOne_WhichCanBeSwappedBackUntilTheRoomIsLeft()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var blade = Weapons.Held;
            var rifle = Weapons.Give("weapon.rifle");
            Assert.That(Weapons.Inventory.IsFull, Is.True, "前提:携带已满(2 把)。");

            var candidate = Player.Build.Weapons.Create("weapon.rapier", Rarity.Rare);
            var pickup = WeaponPickup.Create(Bootstrap.Interactions, candidate, Player.Position + Vector3.forward * 1.2f);
            var replaceRequests = 0;
            pickup.ReplaceRequested += (_, weapon) => replaceRequests++;
            yield return WaitFrames(20);
            Assert.That(pickup.PromptKey, Is.EqualTo(WeaponPickup.ReplacePromptKey), "栏位满时提示是替换。");
            Assert.That(WeaponPickup.StandingCount, Is.EqualTo(1));

            // 与它交互:替换手里那把。被替换下来的剑掉在同一个位置。
            yield return Tap(Keyboard.fKey);
            yield return WaitFrames(5);

            Assert.That(replaceRequests, Is.EqualTo(1), "满栏时发起了一次替换。");
            Assert.That(Weapons.Held.Def.Id, Is.EqualTo("weapon.rapier"), "手里换成了新武器。");
            Assert.That(Weapons.Inventory.DroppedInRoom, Has.Count.EqualTo(1), "规则核心里记着一把掉在房间里的武器。");
            Assert.That(Weapons.Inventory.DroppedInRoom[0], Is.SameAs(blade));
            Assert.That(WeaponPickup.StandingCount, Is.EqualTo(1), "地上现在摆着被换下来的那把剑。");
            Assert.That(pickup == null, Is.True, "新武器对应的可拾取物已经消失。");
            Assert.That(Weapons.Inventory.Count, Is.EqualTo(2), "携带数不变,另一把枪还在。");

            // 走回去与掉在地上的剑交互:换回来。
            var dropped = Object.FindObjectsByType<WeaponPickup>(FindObjectsSortMode.None);
            Assert.That(dropped, Has.Length.EqualTo(1));
            Assert.That(dropped[0].Weapon, Is.SameAs(blade));
            yield return WaitFrames(10);
            Assert.That(Player.Interactor.Current, Is.SameAs(dropped[0]), "角色站在原地就够得着它。");

            yield return Tap(Keyboard.fKey);
            yield return WaitFrames(5);
            Assert.That(Weapons.Held, Is.SameAs(blade), "离开房间之前可以把旧武器换回来。");
            Assert.That(Weapons.Inventory.DroppedInRoom, Has.Count.EqualTo(1));
            Assert.That(Weapons.Inventory.DroppedInRoom[0].Def.Id, Is.EqualTo("weapon.rapier"), "换回来之后掉在地上的换成细剑。");
            Assert.That(Weapons.Inventory.GetCarried().Contains(rifle), Is.True, "另一把枪一直在携带中。");

            // 离开房间:地上掉的东西不再保留。
            WeaponPickup.ClearRoom();
            yield return WaitFrames(3);
            Assert.That(WeaponPickup.StandingCount, Is.Zero, "离开房间后地上的武器消失。");
            Assert.That(Weapons.Inventory.DroppedInRoom, Is.Empty, "规则核心的掉落清单也清空了。");
            Assert.That(Weapons.Inventory.Count, Is.EqualTo(2), "带着的两把武器不受影响。");
            Assert.That(Weapons.Held, Is.SameAs(blade));
        }

        /// <summary>
        /// weapons"拾取与替换武器":栏位没满时拾取武器直接加入空栏位,手里那把不变,不需要替换。
        /// </summary>
        [UnityTest]
        public IEnumerator PickingUpIntoAnEmptySlot_AddsTheWeaponWithoutTouchingTheHeldOne()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Arena.FloorHeight);
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            var blade = Weapons.Give("weapon.iron_blade");
            Assert.That(Weapons.Inventory.IsFull, Is.False, "前提:只带了一把。");

            var candidate = Player.Build.Weapons.Create("weapon.hand_cannon", Rarity.Common);
            var pickup = WeaponPickup.Create(Bootstrap.Interactions, candidate, Player.Position + Vector3.forward * 1.2f);
            var taken = 0;
            pickup.Taken += _ => taken++;
            yield return WaitFrames(20);

            yield return Tap(Keyboard.fKey);
            yield return WaitFrames(5);

            Assert.That(taken, Is.EqualTo(1));
            Assert.That(Weapons.Inventory.Count, Is.EqualTo(2), "放进了空栏位。");
            Assert.That(Weapons.Inventory.GetCarried().Contains(candidate), Is.True);
            Assert.That(Weapons.Held, Is.SameAs(blade), "手里那把没有变。");
            Assert.That(Weapons.Inventory.DroppedInRoom, Is.Empty, "没有发生替换。");
            Assert.That(WeaponPickup.StandingCount, Is.Zero);
        }
    }
}
