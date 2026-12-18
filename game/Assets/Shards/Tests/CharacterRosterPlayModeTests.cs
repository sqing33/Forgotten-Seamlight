using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Stats;
using Shards.Game.Characters;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// WP-13:三名正式角色的基础差异、专属被动、起始主动技能,以及六档视角下的挂点、披风、换弹、受击验证。
    /// 沿用 WP-06 的六档矩阵:角色与武器在所有档位下只通过同一套 ViewMode 接口参与,不应出现按档位的角色分支。
    /// </summary>
    public sealed class CharacterRosterPlayModeTests : WeaponCombatTestBase
    {
        private static readonly string[] Ids =
        {
            PlayableCharacters.KnightId, PlayableCharacters.CloakWomanId, PlayableCharacters.LampkeeperId,
        };

        private static readonly ViewModeId[] Modes =
        {
            ViewModeId.OverTheShoulder, ViewModeId.FirstPerson, ViewModeId.TopDown3D,
            ViewModeId.SideScroll25D, ViewModeId.SideScroll2D, ViewModeId.TopDown2D,
        };

        [TearDown]
        public void RestoreDefaultCharacter() => PlayableCharacters.Select(PlayableCharacters.DefaultId);

        /// <summary>
        /// 角色数据表的基础生命/移速在真实开局里生效;起始主动技能由 CharacterRunSetup 装上;
        /// 专属被动分别可触发(骑士格挡减免、披风女子击杀回复、守灯人技能冷却缩短),重复调用不会叠加。
        /// </summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator BaseStats_StartingSkill_AndPassive_ArePerCharacter()
        {
            var content = Bootstrap.Combat.Content;
            foreach (var id in Ids)
            {
                PlayableCharacters.Select(id);
                var def = CharacterCatalog.Find(content, id);
                Assert.That(def, Is.Not.Null, "characters.json 里应有 " + id);

                SpawnPlayer(Views);
                yield return WaitUntilGrounded();
                Assert.That(Player.Unit.MaxHealth, Is.EqualTo(def.BaseHealth).Within(0.01f), id + ":基础生命");
                Assert.That(Player.Unit.Stats.Get(StatIds.MoveSpeed), Is.EqualTo(def.MoveSpeed).Within(0.01f), id + ":移速");
                Assert.That(Player.Build.Skills.GetEquipped(), Is.Empty, id + ":开局前技能槽是空的");

                float blockBefore = Player.Unit.Stats.Get(StatIds.BlockDamageReduction);
                float cooldownBefore = Player.Unit.Stats.Get(StatIds.ActiveSkillCooldown);
                CharacterRunSetup.Apply(Player.Build, content, def);

                Assert.That(Player.Build.Skills.Has(def.StartingSkill), Is.True, id + ":起始主动技能装上了");
                Assert.That(Player.Build.Skills.GetEquipped().Count, Is.EqualTo(1));

                if (id == PlayableCharacters.KnightId)
                {
                    Assert.That(Player.Unit.Stats.Get(StatIds.BlockDamageReduction) - blockBefore,
                        Is.EqualTo(CharacterPassive.KnightBlockBonus).Within(1e-4f), "骑士「守誓」:格挡减免 +10 个百分点");
                }
                else if (id == PlayableCharacters.CloakWomanId)
                {
                    Player.Unit.SetHealth(Player.Unit.MaxHealth * 0.5f);
                    float before = Player.Unit.Health;
                    var victim = CreateEnemyUnit("passive-victim", 1f);
                    Combat.Bus.Publish(new UnitKilledEvent(victim, Player.Unit, null));
                    Assert.That(Player.Unit.Health, Is.EqualTo(before + Player.Unit.MaxHealth * CharacterPassive.CloakWomanHealFraction).Within(0.01f),
                        "披风女子「织补」:击杀回复 3% 最大生命");
                }
                else
                {
                    Assert.That(Player.Unit.Stats.Get(StatIds.ActiveSkillCooldown),
                        Is.EqualTo(cooldownBefore * CharacterPassive.LampkeeperCooldownScale).Within(1e-4f),
                        "守灯人「灯芯」:主动技能冷却缩短 20%");
                }

                // 同一份构筑再调用一次不叠加(CharacterPassiveScope 只挂一次)。
                float blockAfter = Player.Unit.Stats.Get(StatIds.BlockDamageReduction);
                float cooldownAfter = Player.Unit.Stats.Get(StatIds.ActiveSkillCooldown);
                CharacterRunSetup.Apply(Player.Build, content, def);
                Assert.That(Player.Unit.Stats.Get(StatIds.BlockDamageReduction), Is.EqualTo(blockAfter).Within(1e-5f));
                Assert.That(Player.Unit.Stats.Get(StatIds.ActiveSkillCooldown), Is.EqualTo(cooldownAfter).Within(1e-5f));

                Views.Exit();
                Object.Destroy(Player.gameObject);
                yield return null;
            }
        }

        /// <summary>三名角色在六档视角下:右手挂点始终在角色手骨上,武器模型按档位的手上/视图锚点挂,不漂移。</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator AllThreeCharacters_AcrossSixViewModes_KeepAttachPoints()
        {
            foreach (var id in Ids)
            {
                PlayableCharacters.Select(id);
                yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
                var avatar = Player.Avatar;
                Assert.That(avatar.Model, Is.Not.Null, id + ":带动画的角色模型");
                Assert.That(avatar.Model.Rig, Is.SameAs(CharacterRigAsset.Load(PlayableCharacters.Find(id).ResourcePath)), id + ":绑定数据是选中的角色");
                Assert.That(avatar.HandAnchor.parent, Is.SameAs(avatar.Model.HandBone), id + ":右手挂点挂手骨");
                var held = avatar.HeldWeapon;
                var handLocal = avatar.HandAnchor.localPosition;

                foreach (var mode in Modes)
                {
                    if (mode != ViewModeId.OverTheShoulder)
                    {
                        Views.Enter(mode, ArenaContext());
                        yield return WaitUntilGrounded();
                        yield return WaitFrames(CameraSettleFrames);
                    }

                    Assert.That(avatar.HandAnchor.parent, Is.SameAs(avatar.Model.HandBone), $"{id}/{mode}:挂点没有漂移");
                    Assert.That(avatar.HandAnchor.localPosition, Is.EqualTo(handLocal), $"{id}/{mode}:挂点本地位置不变");
                    Assert.That(avatar.HeldWeapon, Is.SameAs(held), $"{id}/{mode}:换档不换武器对象");

                    bool firstPerson = mode == ViewModeId.FirstPerson;
                    Assert.That(avatar.Presentation.RenderBody, Is.EqualTo(!firstPerson), $"{id}/{mode}:身体渲染按档位要求");
                    Assert.That(avatar.Presentation.WeaponOnViewAnchor, Is.EqualTo(firstPerson), $"{id}/{mode}:武器挂点按档位要求");
                    Assert.That(avatar.HeldWeapon.parent,
                        Is.SameAs(firstPerson ? Views.Rig.ViewAnchor : avatar.HandAnchor), $"{id}/{mode}:武器父节点符合档位");
                    Assert.That(avatar.BodyRenderers.Count, Is.GreaterThan(0), $"{id}/{mode}:身体(含披风)渲染器存在");
                    Assert.That(avatar.WeaponRenderers.Count, Is.GreaterThan(0), $"{id}/{mode}:武器渲染器存在");
                }

                Views.Exit();
                Object.Destroy(Player.gameObject);
                yield return null;
            }
        }

        /// <summary>三名角色在六档视角下:连击起手、换弹、受击都走通,且不因换档/换角色失效。</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator AllThreeCharacters_AcrossSixViewModes_ComboReloadAndHurt()
        {
            foreach (var id in Ids)
            {
                PlayableCharacters.Select(id);
                yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
                DisablePlayerCrits();
                var blade = Weapons.Give("weapon.iron_blade");
                var rifle = Weapons.Give("weapon.rifle");
                Assert.That(blade, Is.Not.Null);
                Assert.That(Weapons.Held, Is.SameAs(blade), id + ":开局手持剑");

                foreach (var mode in Modes)
                {
                    Player.Teleport(new Vector3(0f, Arena.FloorHeight, 0f));
                    Player.SnapFacing(Vector3.forward);
                    if (mode != ViewModeId.OverTheShoulder)
                    {
                        Views.Enter(mode, ArenaContext());
                        yield return WaitUntilGrounded();
                        yield return WaitFrames(CameraSettleFrames);
                    }

                    // 连击:普攻第一段起手,一段走完回到待机。
                    yield return Tap(Mouse.leftButton);
                    Assert.That(Weapons.CurrentAttack, Is.Not.Null, $"{id}/{mode}:普攻打出剑的第一段");
                    yield return WaitUntilIdle();

                    // 换弹:切到步枪,打一发,按换弹键,弹匣回满。
                    Assert.That(Weapons.Inventory.SwitchTo(rifle.SlotIndex), Is.True, $"{id}/{mode}:切到步枪");
                    yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
                    var magazine = rifle.Gun.Magazine;
                    Assert.That(magazine.IsReloading, Is.False, $"{id}/{mode}:前提:没有在换弹");
                    yield return Tap(Mouse.leftButton);
                    yield return WaitFrames(6);
                    Assert.That(magazine.Remaining, Is.LessThan(magazine.Capacity), $"{id}/{mode}:普攻消耗了一发弹药");
                    yield return Tap(Keyboard.tKey);
                    yield return null;
                    Assert.That(magazine.IsReloading, Is.True, $"{id}/{mode}:换弹键开始换弹");
                    for (var i = 0; i < 300 && magazine.IsReloading; i++) yield return null;
                    Assert.That(magazine.IsReloading, Is.False, $"{id}/{mode}:换弹结束");
                    Assert.That(magazine.Remaining, Is.EqualTo(magazine.Capacity), $"{id}/{mode}:弹匣重新装满");

                    // 受击:吃一次 5 点伤害,扣血并保留在地面。
                    Player.Unit.SetHealth(Player.Unit.MaxHealth);
                    var healthBefore = Player.Health;
                    var enemy = CreateEnemyUnit("hurt-attacker-" + id, 1000f);
                    var hit = Combat.ResolveHit(new HitRequest
                    {
                        Attacker = enemy, Target = Player.Unit, BaseDamage = 5f, Kind = AttackKind.Melee,
                        AttackId = Combat.Context.NextAttackId(),
                    }, Player.Center, Vector3.forward);
                    Assert.That(hit.Outcome, Is.EqualTo(HitOutcome.Damaged), $"{id}/{mode}:受击结算造成伤害");
                    Assert.That(Player.Health, Is.EqualTo(healthBefore - 5f).Within(0.01f), $"{id}/{mode}:受击扣除生命");
                    yield return WaitGameSeconds(0.3f);
                    Assert.That(Player.Motor.IsGrounded, Is.True, $"{id}/{mode}:受击后留在地面");

                    Assert.That(Weapons.Inventory.SwitchTo(blade.SlotIndex), Is.True, $"{id}/{mode}:换回剑");
                    yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
                }

                Views.Exit();
                Object.Destroy(Player.gameObject);
                yield return null;
            }
        }

        /// <summary>披风女子的绑定数据覆盖全部 27 个剪辑与整套动作表:每个动作都有剪辑、剪辑都有长度。</summary>
        [Test]
        public void CloakWoman_Rig_CoversAllClipsAndMotions()
        {
            var rig = CharacterRigAsset.Load(CharacterRigAsset.CloakWomanResourcePath);
            Assert.That(rig, Is.Not.Null, "披风女子的绑定数据应已生成。");
            Assert.That(rig.Motions.Select(m => m.Motion).Distinct().Count(), Is.EqualTo(rig.Motions.Count), "动作不重复");
            Assert.That(rig.Motions.Select(m => m.Clip.name).Distinct().Count(), Is.EqualTo(27), "27 个剪辑全部有动作引用");
            foreach (var motion in rig.Motions)
            {
                Assert.That(motion.Clip, Is.Not.Null, motion.Motion + " 的剪辑存在");
                Assert.That(motion.Clip.length, Is.GreaterThan(0f), motion.Motion + " 的剪辑有长度");
            }

            Debug.Log($"[Shards][Test] 披风女子绑定数据覆盖 {rig.Motions.Count} 个动作 / {rig.Motions.Select(m => m.Clip.name).Distinct().Count()} 个剪辑。");
        }
    }
}
