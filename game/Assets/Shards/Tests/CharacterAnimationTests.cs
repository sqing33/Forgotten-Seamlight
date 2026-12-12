using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Weapons;
using Shards.Game.Characters;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.7:带动画的人形角色,动画跟着代码走(design.md D8)。
    /// 攻击、闪避、硬直、死亡、格挡、持枪、换武的动作都由规则核心在事件总线上发出的事件驱动——这里直接用规则核心的
    /// 状态机发出这些事件,不经过武器运行时(任务组 8);移动、跳跃的动作来自角色马达的状态。
    /// </summary>
    public sealed class CharacterAnimationTests : GameplayTestBase
    {
        private const float Tolerance = 0.02f;

        private CharacterAnimationDriver Driver => Player.GetComponent<CharacterAnimationDriver>();

        private CharacterRigAsset Rig => Player.Avatar.Model.Rig;

        // ------------------------------------------------------------ 模型

        /// <summary>任务 6.7 的验收:模型正面朝 +Z、身高约 1.7 米、原点在脚底;身体和手持武器都是导入的模型。</summary>
        [UnityTest]
        public IEnumerator Player_UsesTheImportedModel_FacingForwardAtHumanScaleWithFeetOnTheGround()
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            yield return WaitFrames(5);

            var avatar = Player.Avatar;
            Assert.That(avatar.Model, Is.Not.Null, "玩家应该用带动画的模型,而不是占位外观。");
            Assert.That(Driver, Is.Not.Null);
            Assert.That(avatar.BodyRenderers.OfType<SkinnedMeshRenderer>().Count(), Is.GreaterThanOrEqualTo(4), "身体应该是蒙皮网格。");
            Assert.That(avatar.BodyRenderers.All(renderer => renderer.sharedMaterial != null && renderer.sharedMaterial.mainTexture == Rig.BodyPalette), Is.True, "身体材质用的是这套资源的调色板。");

            var bounds = BodyBounds();
            var feet = Player.transform.position.y;
            Debug.Log($"[Shards][Test] 角色包围盒:底 {bounds.min.y - feet:F3},顶 {bounds.max.y - feet:F3},宽 {bounds.size.x:F3},深 {bounds.size.z:F3};绑定数据记的身高 {Rig.Height:F3}。");
            Assert.That(Rig.Height, Is.EqualTo(1.7f).Within(0.02f), "模型在绑定姿势下的身高。");
            Assert.That(bounds.max.y - feet, Is.InRange(1.55f, 1.85f), "站立时头顶离脚底约 1.7 米。");
            Assert.That(bounds.min.y - feet, Is.InRange(-0.05f, 0.05f), "脚踩在地面上:原点在脚底。");
            Assert.That(Mathf.Abs(bounds.center.x - Player.transform.position.x), Is.LessThan(0.15f), "模型左右居中。");
            Assert.That(Mathf.Abs(bounds.center.z - Player.transform.position.z), Is.LessThan(0.2f), "模型前后居中。");
            Assert.That(bounds.max.y - feet, Is.LessThanOrEqualTo(Player.Config.Body.Height), "模型不高出角色的碰撞体。");

            // 正面朝 +Z:脸在身体前方,脚尖在脚跟前方,右手在身体右侧。
            var model = avatar.Model;
            Assert.That(Local(avatar.FacingMarker.position).z, Is.GreaterThan(0.2f), "脸在身体的 +Z 一侧。");
            var foot = CharacterModel.FindDeep(model.transform, "foot.l");
            var toes = CharacterModel.FindDeep(model.transform, "toes.l");
            Assert.That(Local(toes.position).z, Is.GreaterThan(Local(foot.position).z), "脚尖朝 +Z。");
            Assert.That(Local(avatar.HandAnchor.position).x, Is.GreaterThan(0.1f), "右手在身体的 +X 一侧。");

            // 手持武器:挂在右手的挂点骨骼上,是这套资源里的剑。
            Assert.That(avatar.HandAnchor.parent, Is.SameAs(model.HandBone));
            Assert.That(avatar.HeldWeapon.parent, Is.SameAs(avatar.HandAnchor));
            Assert.That(avatar.HeldKind, Is.EqualTo(HeldWeaponKind.Sword));
            Assert.That(avatar.WeaponRenderers, Has.Count.EqualTo(1));
            Assert.That(avatar.WeaponRenderers[0].GetComponent<MeshFilter>().sharedMesh, Is.SameAs(Rig.FindProp(HeldWeaponKind.Sword).Model.GetComponentInChildren<MeshFilter>().sharedMesh));

            // 自带但不用的部件(盾、备用武器)已经移除。
            foreach (var part in Rig.UnusedParts)
            {
                Assert.That(CharacterModel.FindDeep(model.transform, part), Is.Null, $"不使用的部件 {part} 应该已经移除。");
            }
        }

        // ------------------------------------------------------------ 移动状态

        /// <summary>待机、跑动、跳跃、落地的动作来自移动状态:站着是待机,走起来是跑,离地是腾空,落地后回到待机。</summary>
        [UnityTest]
        public IEnumerator Locomotion_FollowsTheMotorState_IdleRunJumpLand()
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            yield return WaitGameSeconds(0.5f);
            Assert.That(Driver.LocomotionMotion, Is.EqualTo(CharacterMotion.Idle));
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.None));
            var idleHand = Local(Player.Avatar.HandAnchor.position);

            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.6f);
            Assert.That(PlanarSpeed, Is.GreaterThan(4f));
            var expected = RunMotionFor(Planar(Player.Motor.Velocity).normalized);
            Assert.That(Driver.LocomotionMotion, Is.EqualTo(expected), "跑动的方向相对身体正面决定用哪段跑动剪辑。");
            Assert.That(Driver.Graph.WeightOf(CharacterMotion.Idle), Is.LessThan(0.1f));
            var runTime = Driver.Graph.TimeOf(expected);
            yield return WaitFrames(3);
            Assert.That(Driver.Graph.TimeOf(expected), Is.Not.EqualTo(runTime), "跑动剪辑在前进。");
            Release(Keyboard.wKey);
            yield return WaitGameSeconds(0.6f);
            Assert.That(Driver.LocomotionMotion, Is.EqualTo(CharacterMotion.Idle));
            Assert.That(Vector3.Distance(Local(Player.Avatar.HandAnchor.position), idleHand), Is.LessThan(0.25f), "停下后回到待机的姿势。");

            // 跳:离地时是起跳或腾空,落地后先是落地动作,再回到待机。
            yield return Tap(Keyboard.spaceKey);
            yield return WaitFrames(4);
            Assert.That(Player.Motor.IsGrounded, Is.False);
            Assert.That(Driver.LocomotionMotion, Is.EqualTo(CharacterMotion.JumpStart).Or.EqualTo(CharacterMotion.Airborne));
            var sawAirborne = false;
            for (var i = 0; i < 120 && !Player.Motor.IsGrounded; i++)
            {
                sawAirborne |= Driver.LocomotionMotion == CharacterMotion.Airborne;
                yield return null;
            }

            Assert.That(sawAirborne, Is.True, "腾空期间应该进入过腾空动作。");
            yield return WaitFrames(4);
            Assert.That(Driver.Graph.WeightOf(CharacterMotion.Land), Is.GreaterThan(0.2f), "落地后播放落地动作。");
            yield return WaitGameSeconds(1f);
            Assert.That(Driver.LocomotionMotion, Is.EqualTo(CharacterMotion.Idle));
        }

        // ------------------------------------------------------------ 攻击时间轴

        /// <summary>
        /// design.md D8:挥砍动作对齐到攻击时间轴的阶段。时间轴走到起手末尾时剪辑正好到"出手开始",
        /// 生效窗口末尾正好到"出手结束",收招末尾正好到剪辑末尾——时间轴调慢一倍,动作跟着慢一倍。
        /// </summary>
        [UnityTest]
        public IEnumerator Attack_SwingClipIsAlignedToTheTimelinePhases_WhateverTheirDurations([Values(1f, 2.5f)] float scale)
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            var idleHand = Local(Player.Avatar.HandAnchor.position);
            var clip = Rig.FindMotion(CharacterMotion.MeleeSwing1);
            Assert.That(clip.StrikeEnd, Is.GreaterThan(clip.StrikeStart));

            var timeline = Timeline(0.2f * scale, 0.1f * scale, 0.3f * scale);
            var runner = new AttackRunner(Player.Unit);
            Assert.That(runner.Start(timeline), Is.True);
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.MeleeSwing1), "收到「攻击开始」后播放挥砍。");
            Assert.That(Driver.ActionClipTime, Is.EqualTo(0f).Within(Tolerance));

            // 起手走到一半、走完。
            runner.Tick(timeline.Windup * 0.5f);
            yield return null;
            Assert.That(Driver.ActionClipTime, Is.EqualTo(clip.StrikeStart * 0.5f).Within(Tolerance));
            runner.Tick(timeline.Windup * 0.5f);
            yield return null;
            Assert.That(runner.Phase, Is.EqualTo(AttackPhase.Active));
            Assert.That(Driver.ActionClipTime, Is.EqualTo(clip.StrikeStart).Within(Tolerance), "生效窗口开始时剪辑到「出手开始」。");
            var tipAtStrikeStart = Local(BladeTip());

            // 生效窗口中间:动作确实在挥砍——手离开了起手时的位置,上半身层盖过了移动层。
            runner.Tick(timeline.Active * 0.5f);
            yield return null;
            Assert.That(Driver.ActionClipTime, Is.EqualTo((clip.StrikeStart + clip.StrikeEnd) * 0.5f).Within(Tolerance));
            Assert.That(Driver.Graph.LayerWeight(CharacterMotionLayer.UpperBody), Is.GreaterThan(0.9f));
            var tipMidStrike = Local(BladeTip());
            Assert.That(Vector3.Distance(tipMidStrike, tipAtStrikeStart), Is.GreaterThan(0.1f), "挥砍中剑尖应该已经离开起手的位置。");

            runner.Tick(timeline.Active * 0.5f);
            yield return null;
            Assert.That(runner.Phase, Is.EqualTo(AttackPhase.Recovery));
            Assert.That(Driver.ActionClipTime, Is.EqualTo(clip.StrikeEnd).Within(Tolerance), "收招开始时剪辑到「出手结束」。");
            var sweep = Vector3.Distance(Local(BladeTip()), tipAtStrikeStart);
            Debug.Log($"[Shards][Test] 挥砍:生效窗口内剑尖从 {tipAtStrikeStart:F2} 扫到 {Local(BladeTip()):F2},扫过 {sweep:F3} 米。");
            Assert.That(sweep, Is.GreaterThan(0.4f), "挥砍发生在生效窗口里:剑尖从「出手开始」到「出手结束」扫过一大段。");

            runner.Tick(timeline.Recovery * 0.5f);
            yield return null;
            Assert.That(Driver.ActionClipTime, Is.EqualTo((clip.StrikeEnd + clip.Length) * 0.5f).Within(Tolerance));

            // 没有人推进时间轴,动作就停在原地:时序只来自代码。
            var frozen = Driver.ActionClipTime;
            yield return WaitFrames(10);
            Assert.That(Driver.ActionClipTime, Is.EqualTo(frozen));

            // 时间轴走完:"攻击结束"后动作淡出,回到待机。
            runner.Tick(timeline.Recovery);
            Assert.That(runner.IsRunning, Is.False);
            yield return WaitGameSeconds(0.4f);
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.None));
            Assert.That(Driver.Graph.LayerWeight(CharacterMotionLayer.UpperBody), Is.EqualTo(0f));
            Assert.That(Vector3.Distance(Local(Player.Avatar.HandAnchor.position), idleHand), Is.LessThan(0.15f));
        }

        /// <summary>纯函数:没有起手的时间轴跳过剪辑的起手部分;瞬时生效时出手那一段并入收招;被缩短的收招不改变对齐。</summary>
        [Test]
        public void MapAttackTime_HandlesInstantPhases()
        {
            var clip = new CharacterMotionClip { Clip = new AnimationClip { frameRate = 30f }, StrikeStart = 0.3f, StrikeEnd = 0.4f };
            clip.Clip.SetCurve(string.Empty, typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 0f));
            Assert.That(clip.Length, Is.EqualTo(1f).Within(1e-3f));

            var shot = Timeline(0f, 0f, 0.125f);
            Assert.That(CharacterAnimationDriver.MapAttackTime(clip, shot, AttackPhase.Recovery, 0f), Is.EqualTo(0.3f).Within(1e-4f), "连射的一枪直接从「出手开始」播起。");
            Assert.That(CharacterAnimationDriver.MapAttackTime(clip, shot, AttackPhase.Recovery, 1f), Is.EqualTo(1f).Within(1e-4f));

            var charged = Timeline(0.35f, 0f, 0.3f);
            Assert.That(CharacterAnimationDriver.MapAttackTime(clip, charged, AttackPhase.Windup, 1f), Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(CharacterAnimationDriver.MapAttackTime(clip, charged, AttackPhase.Recovery, 0f), Is.EqualTo(0.3f).Within(1e-4f));

            var swing = Timeline(0.1f, 0.1f, 0.3f);
            Assert.That(CharacterAnimationDriver.MapAttackTime(clip, swing, AttackPhase.Active, 1f), Is.EqualTo(0.4f).Within(1e-4f));
            Assert.That(CharacterAnimationDriver.MapAttackTime(clip, swing, AttackPhase.Recovery, 0.5f), Is.EqualTo(0.7f).Within(1e-4f));

            // 没有标记的剪辑:按整条时间轴的进度等比播放。
            var plain = new CharacterMotionClip { Clip = clip.Clip };
            Assert.That(CharacterAnimationDriver.MapAttackTime(plain, swing, AttackPhase.Active, 0.5f), Is.EqualTo(0.15f / 0.5f).Within(1e-4f));
            Object.DestroyImmediate(clip.Clip);
        }

        /// <summary>连击:每一段的"连击段"事件换一个挥砍动作,终结段用更大的全身动作;被下一段取消时直接接上。</summary>
        [UnityTest]
        public IEnumerator Combo_EachStageEventPicksItsSwing_AndTheFinisherIsFullBody()
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();

            var stage = Timeline(0.1f, 0.1f, 0.3f, chainFrom: 0.05f);
            var finisher = Timeline(0.15f, 0.15f, 0.45f);
            var combo = new ComboController(Player.Unit, new ComboDef
            {
                Stages = new List<AttackTimelineDef> { stage, stage, stage, finisher },
                ResetInterval = 1.2f,
                InputBuffer = 0.2f,
            });

            var expected = new[] { CharacterMotion.MeleeSwing1, CharacterMotion.MeleeSwing2, CharacterMotion.MeleeSwing3, CharacterMotion.MeleeFinisher };
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.That(combo.Press(), Is.True, $"第 {i + 1} 段应该能打出。");
                yield return null;
                Assert.That(Driver.ActionMotion, Is.EqualTo(expected[i]), $"连击第 {i + 1} 段的动作。");
                Assert.That(Rig.FindMotion(expected[i]).Layer, Is.EqualTo(i == 3 ? CharacterMotionLayer.FullBody : CharacterMotionLayer.UpperBody));

                // 推进到收招里可以接下一段的时刻。
                combo.Tick(stage.Windup + stage.Active + 0.1f);
                yield return null;
            }

            Assert.That(Driver.Graph.LayerWeight(CharacterMotionLayer.FullBody), Is.GreaterThan(0.5f), "终结段盖住全身。");

            // 三段连击的武器(铁刃):第三段就是终结段。
            Assert.That(CharacterAnimationDriver.MeleeMotionFor(2, true), Is.EqualTo(CharacterMotion.MeleeFinisher));
            Assert.That(CharacterAnimationDriver.MeleeMotionFor(2, false), Is.EqualTo(CharacterMotion.MeleeSwing3));

            // 终结段被硬直打断:"攻击结束"让挥砍停下,换成硬直。
            var enemy = CreateEnemyUnit();
            Combat.ResolveHit(new HitRequest { Attacker = enemy, Target = Player.Unit, BaseDamage = 1f, Stagger = 1000f, AttackId = Combat.Context.NextAttackId() }, Player.Center, -Player.Facing);
            yield return null;
            Assert.That(combo.Runner.IsRunning, Is.False);
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.Stagger));
        }

        // ------------------------------------------------------------ 武器:剑的格挡与突进斩,枪的开火、瞄准、蓄能弹,换武

        /// <summary>
        /// 规则核心的武器库存发出的事件:拾取与换武换手里的模型和持握姿势,开枪、瞄准、蓄能弹、突进斩各有动作。
        /// 这里只有规则核心的库存,没有武器运行时——事件到了,动作就该对。
        /// </summary>
        [UnityTest]
        public IEnumerator WeaponEvents_DriveHeldModelStanceFireAimSkillAndSwap()
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            var avatar = Player.Avatar;
            var heldWeapon = avatar.HeldWeapon;

            var build = new PlayerBuild(Combat.Context, Player.Unit);
            build.AcquireWeapon(Combat.Content.Weapons.Get("weapon.rifle"), Rarity.Common);
            yield return null;

            // 拾取枪("手持武器变了"):手里换成枪的模型,上半身换成持枪的姿势。
            Assert.That(Driver.Stance, Is.EqualTo(HeldWeaponKind.Gun));
            Assert.That(avatar.HeldKind, Is.EqualTo(HeldWeaponKind.Gun));
            Assert.That(avatar.HeldWeapon, Is.SameAs(heldWeapon), "挂架不变,只换里面的模型。");
            Assert.That(avatar.WeaponRenderers, Has.Count.EqualTo(1));
            Assert.That(avatar.WeaponRenderers[0].GetComponent<MeshFilter>().sharedMesh, Is.SameAs(Rig.FindProp(HeldWeaponKind.Gun).Model.GetComponentInChildren<MeshFilter>().sharedMesh));
            Assert.That(avatar.WeaponRenderers[0].sharedMaterial.mainTexture, Is.SameAs(Rig.FindProp(HeldWeaponKind.Gun).Palette));
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.GunHold));

            // 瞄准("瞄准变了")。
            Assert.That(build.Weapons.BeginSpecial(), Is.True);
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.GunAim));
            build.Weapons.EndSpecial();
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.GunHold));

            // 按住开火("攻击开始"+"开枪"):每一枪一次后坐,从剪辑的"出手开始"播起(这把枪的时间轴没有起手)。
            var shots = 0;
            Combat.Bus.Subscribe<ShotFiredEvent>(_ => shots++, this);
            build.Weapons.TriggerHeld = true;
            build.Tick(0.01f);
            yield return null;
            Assert.That(shots, Is.EqualTo(1));
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.GunFire));
            var fire = Rig.FindMotion(CharacterMotion.GunFire);
            Assert.That(Driver.ActionClipTime, Is.InRange(fire.StrikeStart - Tolerance, fire.Length));
            build.Weapons.TriggerHeld = false;
            build.Tick(1f);
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.GunHold));

            // 蓄能弹("攻击开始"+"武器技能")。
            Assert.That(build.Weapons.TryUseSkill(), Is.True);
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.GunChargedShot));
            build.Tick(2f);
            yield return null;

            // 再拿一把剑,换过去("换武开始"→"手持武器变了"→"换武完成")。
            build.AcquireWeapon(Combat.Content.Weapons.Get("weapon.iron_blade"), Rarity.Common);
            Assert.That(build.Weapons.Held.Type, Is.EqualTo(WeaponType.Gun), "拾取第二把武器不会自动换武。");
            Assert.That(build.Weapons.SwitchNext(), Is.True);
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.WeaponSwap));
            Assert.That(avatar.HeldKind, Is.EqualTo(HeldWeaponKind.Gun), "换武完成之前手里还是原来那把。");
            build.Tick(build.Weapons.SwapDuration * 0.5f);
            yield return null;
            var swap = Rig.FindMotion(CharacterMotion.WeaponSwap);
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.WeaponSwap));
            build.Tick(build.Weapons.SwapDuration);
            yield return null;
            Assert.That(swap, Is.Not.Null);
            Assert.That(Driver.Stance, Is.EqualTo(HeldWeaponKind.Sword));
            Assert.That(avatar.HeldKind, Is.EqualTo(HeldWeaponKind.Sword));
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.None), "持剑待机没有上半身的额外姿势。");

            // 持剑的普攻:库存按下普攻 → 连击第一段。
            Assert.That(build.Weapons.PressNormal(), Is.True);
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.MeleeSwing1));
            build.Tick(2f);
            yield return null;

            // 突进斩("攻击开始"+"武器技能"):全身动作;位移不来自动画。
            var before = Player.transform.position;
            Assert.That(build.Weapons.TryUseSkill(), Is.True);
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.DashAttack));
            build.Tick(0.15f);
            yield return WaitFrames(5);
            Assert.That(Vector3.Distance(Player.transform.position, before), Is.LessThan(1e-3f), "没有武器运行时去做突进位移时,动画自己不会把角色挪走。");
        }

        /// <summary>格挡与弹反:按住格挡是格挡姿势,挡下一击有受击反应,弹反成功有反击动作,松开后放下。</summary>
        [UnityTest]
        public IEnumerator Guard_HoldBlockHitAndParry()
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            var enemy = CreateEnemyUnit();
            var guard = Player.Unit.Guard;

            // 弹反窗口内挨一下:弹反成功。
            Assert.That(guard.TryPress(), Is.True);
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.GuardHold), "按住格挡时是格挡姿势。");
            var parried = Strike(enemy, Player.Unit, 10f);
            Assert.That(parried.Outcome, Is.EqualTo(HitOutcome.Parried));
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.Parry));

            // 反击动作播完后,还按着格挡就回到格挡姿势。
            yield return WaitGameSeconds(Rig.FindMotion(CharacterMotion.Parry).Length + 0.1f);
            Assert.That(guard.IsGuarding, Is.True);
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.GuardHold));

            // 弹反窗口之外正面挨一下:普通格挡。
            Assert.That(guard.IsInParryWindow, Is.False);
            var blocked = Strike(enemy, Player.Unit, 10f);
            Assert.That(blocked.Blocked, Is.True);
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.GuardHit));

            guard.Release();
            yield return WaitGameSeconds(Rig.FindMotion(CharacterMotion.GuardHit).Length + 0.4f);
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.None));
        }

        // ------------------------------------------------------------ 闪避、受击、死亡

        /// <summary>
        /// 闪避:动作从"闪避开始"播到"闪避结束",进度按规则核心里的闪避计时(时长来自 combat.json,这里不写死);
        /// 方向相对身体正面。角色走了多远只由代码决定——动画不带位移。
        /// </summary>
        [UnityTest]
        public IEnumerator Dodge_PlaysTheDirectionalClipOverTheRulesDuration([Values("back", "input")] string mode)
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            var start = Player.transform.position;
            var direction = Vector3.zero;
            Player.Controller.Dodged += d => direction = d;

            if (mode == "input")
            {
                Press(Keyboard.dKey);
                yield return null;
            }

            Press(Keyboard.leftShiftKey);
            yield return null;
            Release(Keyboard.leftShiftKey);
            Release(Keyboard.dKey);
            yield return null;
            Assert.That(Player.Controller.IsDodging, Is.True);
            var expected = CharacterAnimationDriver.DodgeMotionFor(direction, Player.Facing);
            if (mode == "back")
            {
                Assert.That(expected, Is.EqualTo(CharacterMotion.DodgeBackward), "没有方向输入时朝背后闪。");
            }

            Assert.That(Driver.ActionMotion, Is.EqualTo(expected));
            var dodge = Player.Unit.Dodge;
            var clip = Rig.FindMotion(expected);
            var previous = -1f;
            while (dodge.IsDodging)
            {
                Assert.That(Driver.ActionMotion, Is.EqualTo(expected));
                Assert.That(Driver.ActionClipTime, Is.GreaterThanOrEqualTo(previous));
                previous = Driver.ActionClipTime;
                yield return null;
            }

            Assert.That(previous, Is.GreaterThan(clip.Length * 0.7f), "闪避结束时剪辑已经接近播完:动作按规则里的时长播放。");
            yield return WaitGameSeconds(0.4f);
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.None));

            // 位移是代码给的那一段,不多也不少。
            var travelled = Planar(Player.transform.position - start).magnitude;
            Assert.That(travelled, Is.EqualTo(Player.Config.Dodge.Distance).Within(0.3f));
        }

        /// <summary>受击:没被打出硬直时上半身缩一下;被打出硬直时播放硬直动作,时长是规则给的;生命归零时倒下并保持。</summary>
        [UnityTest]
        public IEnumerator Hit_FlinchStaggerAndDeath()
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            var enemy = CreateEnemyUnit();

            Strike(enemy, Player.Unit, 5f);
            yield return null;
            Assert.That(Player.Unit.IsStaggered, Is.False);
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.Flinch));
            yield return WaitGameSeconds(Rig.FindMotion(CharacterMotion.Flinch).Length + 0.3f);
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.None));

            // 硬直:时长来自"单位进入硬直"事件。
            var staggerDuration = 0f;
            Combat.Bus.Subscribe<UnitStaggeredEvent>(evt => staggerDuration = evt.Duration, this);
            Combat.ResolveHit(new HitRequest { Attacker = enemy, Target = Player.Unit, BaseDamage = 1f, Stagger = 1000f, AttackId = Combat.Context.NextAttackId() }, Player.Center, -Player.Facing);
            yield return null;
            Assert.That(Player.Unit.IsStaggered, Is.True);
            Assert.That(staggerDuration, Is.GreaterThan(0f));
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.Stagger));
            var staggerClip = Rig.FindMotion(CharacterMotion.Stagger);
            var last = 0f;
            while (Player.Unit.IsStaggered)
            {
                last = Driver.ActionClipTime;
                yield return null;
            }

            Assert.That(last, Is.GreaterThan(staggerClip.Length * 0.7f), "硬直动作按规则给的硬直时长播完。");
            yield return WaitGameSeconds(0.6f);
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.None));

            // 死亡:倒下,停在最后一帧,之后的事件不再改变它。
            Strike(enemy, Player.Unit, 100000f);
            Assert.That(Player.IsDead, Is.True);
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.Death));
            var deathClip = Rig.FindMotion(CharacterMotion.Death);
            yield return WaitGameSeconds(deathClip.Length + 0.3f);
            Assert.That(Driver.ActionClipTime, Is.EqualTo(deathClip.Length).Within(1e-3f), "倒地后停在最后一帧。");
            Assert.That(BodyBounds().max.y - Player.transform.position.y, Is.LessThan(1.2f), "倒下之后身体不再是站着的高度。");
            Combat.Bus.Publish(new DodgeStartedEvent(Player.Unit));
            yield return null;
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.Death));
        }

        // ------------------------------------------------------------ 根运动、暂停、第一人称

        /// <summary>
        /// 动画不移动角色(design.md D8):不应用根运动,带位移的剪辑在导入时已经抹平。
        /// 只发事件、不做任何位移时,角色的位置纹丝不动,身体也始终留在角色的碰撞体附近。
        /// </summary>
        [UnityTest]
        public IEnumerator RootMotion_NoClipMovesTheCharacterOrCarriesTheBodyAway()
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            yield return WaitFrames(5);
            var model = Player.Avatar.Model;
            Assert.That(model.Animator.applyRootMotion, Is.False);
            Assert.That(model.Animator.runtimeAnimatorController, Is.Null, "动画图是运行时用代码搭的,不用动画控制器资产。");

            var position = Player.transform.position;
            var rotation = Player.transform.rotation;
            var modelPosition = model.transform.localPosition;
            var modelRotation = model.transform.localRotation;
            var hips = CharacterModel.FindDeep(model.transform, "hips");
            var radius = Player.Config.Body.Radius;

            // 四个方向的闪避动作:只发规则核心的事件,不经过移动控制,所以没有任何代码位移。
            foreach (var direction in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            {
                Combat.Bus.Publish(new DodgeStartedEvent(Player.Unit));
                Driver.NotifyDodgeDirection(Player.transform.TransformDirection(direction));
                for (var i = 0; i < 12; i++)
                {
                    yield return null;
                    Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterAnimationDriver.DodgeMotionFor(Player.transform.TransformDirection(direction), Player.Facing)));
                    var offset = Planar(hips.position - Player.transform.position).magnitude;
                    Assert.That(offset, Is.LessThan(radius), $"{Driver.ActionMotion}:身体不应该被剪辑带出角色的碰撞体(髋部偏了 {offset:F2} 米)。");
                }

                Combat.Bus.Publish(new DodgeEndedEvent(Player.Unit, DodgePhase.Recovery, true));
                yield return WaitFrames(12);
            }

            // 突进斩与终结段(全身动作),硬直。
            foreach (var timeline in new[] { Timeline(0.1f, 0.2f, 0.35f, lunge: 5f), Timeline(0.15f, 0.15f, 0.45f) })
            {
                var runner = new AttackRunner(Player.Unit);
                runner.Start(timeline);
                for (var i = 0; i < 40 && runner.IsRunning; i++)
                {
                    runner.Tick(FrameSeconds);
                    yield return null;
                    Assert.That(Planar(hips.position - Player.transform.position).magnitude, Is.LessThan(radius));
                }
            }

            Assert.That(Vector3.Distance(Player.transform.position, position), Is.LessThan(1e-4f), "动画没有移动角色。");
            Assert.That(Quaternion.Angle(Player.transform.rotation, rotation), Is.LessThan(0.01f), "动画没有转动角色。");
            Assert.That(model.transform.localPosition, Is.EqualTo(modelPosition), "模型的根节点没有被动画带走。");
            Assert.That(Quaternion.Angle(model.transform.localRotation, modelRotation), Is.LessThan(0.01f));
        }

        /// <summary>design.md D19:暂停时动画静止(它用受缩放的游戏时间),恢复后接着播。</summary>
        [UnityTest]
        public IEnumerator Pause_FreezesThePose()
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            var head = Player.Avatar.Model.HeadBone;
            var hand = Player.Avatar.HandAnchor;

            using (Bootstrap.TimeControl.RequestPause("test"))
            {
                yield return null;
                var idleTime = Driver.Graph.TimeOf(CharacterMotion.Idle);
                var headPose = head.rotation;
                var handPose = hand.position;
                for (var i = 0; i < 20; i++)
                {
                    yield return null;
                }

                Assert.That(Driver.Graph.TimeOf(CharacterMotion.Idle), Is.EqualTo(idleTime), "暂停时待机剪辑不前进。");
                Assert.That(head.rotation, Is.EqualTo(headPose));
                Assert.That(hand.position, Is.EqualTo(handPose));
            }

            var resumed = Driver.Graph.TimeOf(CharacterMotion.Idle);
            yield return WaitFrames(5);
            Assert.That(Driver.Graph.TimeOf(CharacterMotion.Idle), Is.Not.EqualTo(resumed), "恢复后接着播。");
        }

        /// <summary>
        /// design.md D9:第一人称下带动画的身体只投影、不渲染,手持武器(同一个模型)挂在视图锚点上并在画面里;
        /// 身体照常在动(投影是对的),回到越肩后身体恢复渲染、武器回到手上。俯视下看到的是完整的角色。
        /// </summary>
        [UnityTest]
        public IEnumerator FirstPerson_HidesTheAnimatedBody_AndShowsTheHeldWeaponOnTheViewAnchor()
        {
            yield return SpawnPlayerInView(ViewModeId.FirstPerson);
            var avatar = Player.Avatar;
            Assert.That(avatar.Model, Is.Not.Null);
            Assert.That(avatar.BodyRenderers.Count, Is.GreaterThanOrEqualTo(6));
            foreach (var renderer in avatar.BodyRenderers)
            {
                Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.ShadowsOnly), $"{renderer.name} 在第一人称下只投影。");
                Assert.That(renderer.enabled, Is.True);
            }

            var anchor = Views.Rig.ViewAnchor;
            Assert.That(avatar.HeldWeapon.parent, Is.SameAs(anchor));
            var weapon = avatar.WeaponRenderers.Single();
            Assert.That(weapon.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
            Assert.That(weapon.transform.IsChildOf(anchor), Is.True);
            var prop = Rig.FindProp(HeldWeaponKind.Sword);
            Assert.That(Quaternion.Angle(weapon.transform.localRotation, prop.ViewRotation), Is.LessThan(0.01f), "挂在视图锚点上时用画面里的摆法。");
            var camera = Bootstrap.MainCamera;
            var viewport = camera.WorldToViewportPoint(weapon.bounds.center);
            Assert.That(viewport.z, Is.GreaterThan(camera.nearClipPlane));
            Assert.That(viewport.x, Is.InRange(0f, 1f));
            Assert.That(viewport.y, Is.InRange(0f, 1f));

            // 剑尖朝画面里:武器沿镜头前方伸出去。
            Assert.That(Vector3.Dot(weapon.transform.up, camera.transform.forward), Is.GreaterThan(0.9f), "剑刃(模型的 +Y)朝镜头前方。");

            // 身体看不见但照常在动:发一次攻击,手部骨骼离开待机位置。
            var runner = new AttackRunner(Player.Unit);
            runner.Start(Timeline(0.2f, 0.2f, 0.3f));
            runner.Tick(0.2f);
            yield return WaitFrames(6);
            Assert.That(Driver.ActionMotion, Is.EqualTo(CharacterMotion.MeleeSwing1));
            var tipAtStrikeStart = Local(BladeTip());
            runner.Tick(0.2f);
            yield return WaitFrames(2);
            Assert.That(Vector3.Distance(Local(BladeTip()), tipAtStrikeStart), Is.GreaterThan(0.4f), "身体看不见,但手部骨骼照常在挥砍。");
            Assert.That(avatar.HeldWeapon.parent, Is.SameAs(anchor), "挥砍不会把武器从视图锚点上带走。");
            runner.Tick(1f);

            // 换成枪:视图锚点上的模型也换,摆法是枪的。
            Driver.SetStance(HeldWeaponKind.Gun);
            yield return null;
            var gun = avatar.WeaponRenderers.Single();
            Assert.That(gun.transform.IsChildOf(anchor), Is.True);
            Assert.That(Quaternion.Angle(gun.transform.localRotation, Rig.FindProp(HeldWeaponKind.Gun).ViewRotation), Is.LessThan(0.01f));
            Driver.SetStance(HeldWeaponKind.Sword);

            // 越肩与 2D 俯视:完整的角色,武器在手上。
            foreach (var mode in new[] { ViewModeId.OverTheShoulder, ViewModeId.TopDown2D })
            {
                Views.Enter(mode, ArenaContext());
                yield return WaitFrames(5);
                Assert.That(avatar.BodyRenderers.All(renderer => renderer.shadowCastingMode == ShadowCastingMode.On), Is.True, $"{mode} 下身体照常渲染。");
                Assert.That(avatar.HeldWeapon.parent, Is.SameAs(avatar.HandAnchor));
                var held = avatar.WeaponRenderers.Single();
                Assert.That(Quaternion.Angle(held.transform.localRotation, prop.HandRotation), Is.LessThan(0.01f), "回到手上时用手部挂点的握法。");
            }
        }


        // ------------------------------------------------------------ 辅助

        private static AttackTimelineDef Timeline(float windup, float active, float recovery, float? chainFrom = null, float lunge = 0f)
        {
            return new AttackTimelineDef
            {
                Id = "test.timeline",
                Windup = windup,
                Active = active,
                Recovery = recovery,
                ChainFrom = chainFrom,
                Lunge = lunge,
                DamageScale = 1f,
                Shape = new HitShapeDef { Kind = HitShapeKind.Sector, Radius = 2f, Angle = 90f },
            };
        }

        /// <summary>剑尖的大致位置:从手部挂点沿剑刃方向(挂点的 +Y)伸出 0.9 米。</summary>
        private Vector3 BladeTip() => Player.Avatar.HandAnchor.TransformPoint(new Vector3(0f, 0.9f, 0f));

        /// <summary>世界坐标换到角色的本地坐标(原点在脚底,+Z 是正面)。</summary>
        private Vector3 Local(Vector3 world) => Player.transform.InverseTransformPoint(world);

        /// <summary>身体此刻的真实包围盒:蒙皮网格按当前姿势烘焙出顶点再求范围(渲染器自带的包围盒是保守的,量不准脚底)。</summary>
        private Bounds BodyBounds()
        {
            var renderers = Player.Avatar.BodyRenderers;
            var bounds = new Bounds(Player.transform.position, Vector3.zero);
            var baked = new Mesh();
            foreach (var renderer in renderers)
            {
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    skinned.BakeMesh(baked, true);
                    foreach (var vertex in baked.vertices)
                    {
                        bounds.Encapsulate(skinned.transform.TransformPoint(vertex));
                    }
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);                }
            }

            Object.DestroyImmediate(baked);
            return bounds;
        }

        private CharacterMotion RunMotionFor(Vector3 direction)
        {
            var forward = Vector3.Dot(direction, Player.Facing);
            var right = Vector3.Dot(direction, Vector3.Cross(Vector3.up, Player.Facing));
            if (Mathf.Abs(forward) >= Mathf.Abs(right))
            {
                return forward >= 0f ? CharacterMotion.RunForward : CharacterMotion.RunBackward;
            }

            return right >= 0f ? CharacterMotion.StrafeRight : CharacterMotion.StrafeLeft;
        }
    }
}
