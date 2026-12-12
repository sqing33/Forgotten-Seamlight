using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Weapons;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 8.1:武器运行时框架——三个固定按键对应普攻、专属动作、武器技能,按 D8 的时间轴驱动阶段、
    /// 做生效窗口内的重叠查询(每目标每次攻击只结算一次),并提供画出判定形状与阶段条的调试显示。
    /// 对应 weapons 规格"每把武器三种操作"。"测试武器"是夹具 <see cref="TestWeapons"/>,其余用 weapons.json 里的正式武器。
    /// </summary>
    public sealed class WeaponRuntimeTests : GameplayTestBase
    {
        private PlayerWeapons Weapons => Player.Weapons;

        /// <summary>任务 8.1 的验收:用一把测试武器命中靶子恰好一次——生效窗口跨好几帧,靶子一直在范围里,但只结算一次。</summary>
        [UnityTest]
        public IEnumerator TestWeapon_PrimaryAttackOnADummy_HitsItExactlyOnce()
        {
            yield return SpawnArmedPlayer();
            var dummy = DummyInFront(1.5f);
            var resolved = 0;
            Combat.Bus.Subscribe<AfterHitEvent>(evt => resolved += ReferenceEquals(evt.Hit.Target, dummy.Unit) ? 1 : 0, this);
            var landed = new List<float>();
            Weapons.HitLanded += _ => landed.Add(Time.time);

            var pressedAt = Time.time;
            yield return Tap(Mouse.leftButton);
            var attack = Weapons.CurrentAttack;
            Assert.That(attack, Is.Not.Null, "按下普攻键应该开始一次攻击。");
            Assert.That(attack.Def.Id, Is.EqualTo(TestWeapons.SwingId));

            var activeFrames = 0;
            while (attack.IsRunning)
            {
                if (attack.IsActiveWindow)
                {
                    activeFrames++;
                }

                yield return null;
            }

            Assert.That(activeFrames, Is.GreaterThanOrEqualTo(5), "前提:生效窗口跨了好几帧,每一帧都在做重叠查询。");
            Assert.That(resolved, Is.EqualTo(1), "每个目标每次攻击只结算一次。");
            Assert.That(dummy.Hits, Has.Count.EqualTo(1));
            Assert.That(dummy.DamagingHits, Is.EqualTo(1), "靶子恰好被命中一次。");
            Assert.That(dummy.DamageTaken, Is.EqualTo(TestWeapons.BladeDamage), "伤害 = 武器基础伤害 × 这一段的伤害系数。");
            Assert.That(dummy.Hits[0].Hit.Weapon, Is.SameAs(Weapons.Held), "命中参数来自规则核心的武器实例。");
            Assert.That(dummy.Hits[0].Hit.Action, Is.EqualTo(AttackAction.Normal));

            // 命中发生在生效窗口里:不早于起手结束,不晚于生效窗口结束。
            Assert.That(landed, Has.Count.EqualTo(1));
            var swing = TestWeapons.CreateSwing();
            Assert.That(landed[0] - pressedAt, Is.GreaterThanOrEqualTo(swing.Windup - FrameSeconds));
            Assert.That(landed[0] - pressedAt, Is.LessThanOrEqualTo(swing.Windup + swing.Active + FrameSeconds * 3f));

            // 再挥一次是另一次攻击:又命中一次。
            yield return Tap(Mouse.leftButton);
            yield return WaitGameSeconds(swing.TotalDuration + FrameSeconds * 3f);
            Assert.That(dummy.DamagingHits, Is.EqualTo(2));
            Assert.That(dummy.DamageTaken, Is.EqualTo(TestWeapons.BladeDamage * 2f));
            Assert.That(dummy.Hits[1].Hit.AttackId, Is.Not.EqualTo(dummy.Hits[0].Hit.AttackId));
        }

        /// <summary>任务 8.1:一次挥砍扫过好几个目标——形状里的各结算一次,形状外的、自己人和自己都不受伤。</summary>
        [UnityTest]
        public IEnumerator TestWeapon_SweepOverSeveralTargets_HitsEachTargetInsideTheShapeOnce()
        {
            yield return SpawnArmedPlayer();
            var origin = Player.Position;
            var ahead = DummyAt(origin, 0f, 1.5f, "ahead");
            var leftEdge = DummyAt(origin, -35f, 2.0f, "left-inside");
            var rightEdge = DummyAt(origin, 35f, 2.0f, "right-inside");
            var outsideAngle = DummyAt(origin, 90f, 1.5f, "outside-angle");
            var behind = DummyAt(origin, 180f, 1.5f, "behind");
            var tooFar = DummyAt(origin, 0f, TestWeapons.SwingRadius + 1.2f, "too-far");
            var friend = TestDummy.Create(Combat, origin + Quaternion.Euler(0f, 15f, 0f) * Vector3.forward * 1.8f, "friend", Faction.Player);
            var health = Player.Health;

            yield return Tap(Mouse.leftButton);
            yield return WaitGameSeconds(TestWeapons.CreateSwing().TotalDuration + FrameSeconds * 3f);

            foreach (var inside in new[] { ahead, leftEdge, rightEdge })
            {
                Assert.That(inside.DamagingHits, Is.EqualTo(1), $"{inside.Unit.Id} 在扇形里,应该被命中一次。");
                Assert.That(inside.DamageTaken, Is.EqualTo(TestWeapons.BladeDamage));
            }

            foreach (var outside in new[] { outsideAngle, behind, tooFar })
            {
                Assert.That(outside.Hits, Is.Empty, $"{outside.Unit.Id} 在扇形外,不应该被碰到。");
            }

            Assert.That(friend.DamageTaken, Is.Zero, "友伤规则:玩家的攻击不伤自己人。");
            Assert.That(Player.Health, Is.EqualTo(health), "也不伤自己。");
        }

        /// <summary>
        /// 任务 8.1:四种判定形状(扇形、盒、球、线)都按当前的瞄准结果摆到世界里——瞄准方向转了,形状跟着转。
        /// </summary>
        [UnityTest]
        public IEnumerator HitShapes_SectorBoxSphereLine_ArePlacedInWorldSpaceAlongTheCurrentAim()
        {
            var view = SpawnPlayerWithFixedCamera(0f, Vector3.up * Arena.FloorHeight);
            yield return WaitUntilGrounded();

            // 朝东(+X)瞄准:角色转过去之后再查。
            view.AimDirection = Vector3.right;
            yield return WaitFrames(30);
            var origin = Player.Position;
            var east = DummyAt(origin, 90f, 2f, "east");
            var north = DummyAt(origin, 0f, 2f, "north");
            var eastFar = DummyAt(origin, 90f, 5.5f, "east-far");
            var eastHigh = TestDummy.Create(Combat, origin + Vector3.right * 3f + Vector3.up * 4f, "east-high");
            var pose = AttackPose.FromActor(Player.Combat);
            Assert.That(Vector3.Angle(pose.PlanarDirection, Vector3.right), Is.LessThan(0.5f));
            Assert.That(pose.BasePosition, Is.EqualTo(Player.Position));
            Assert.That(pose.Origin, Is.EqualTo(Player.AimOrigin), "形状的原点取自瞄准结果的起点。");

            var found = new List<HitCandidate>();
            TestDummy[] Query(HitShapeDef shape, AttackPose at)
            {
                Combat.HitQuery.Collect(shape, at, Player.Combat, found);
                return found.Select(candidate => candidate.Actor.GetComponent<TestDummy>()).ToArray();
            }

            // 扇形:面前 90 度、半径 3 米——只有东边近处的。
            Assert.That(Query(new HitShapeDef { Kind = HitShapeKind.Sector, Radius = 3f, Angle = 90f }, pose), Is.EquivalentTo(new[] { east }));

            // 盒:面前长 6 米、宽 1 米——东边一近一远,不含北边的和头顶上的。
            Assert.That(Query(new HitShapeDef { Kind = HitShapeKind.Box, Length = 6f, Width = 1f }, pose), Is.EquivalentTo(new[] { east, eastFar }));

            // 球:以出手位置为圆心、半径 2.6 米——四周近处的都算,不分方向。
            Assert.That(Query(new HitShapeDef { Kind = HitShapeKind.Sphere, Radius = 2.6f }, pose), Is.EquivalentTo(new[] { east, north }));

            // 球带偏移:圆心沿瞄准方向前移 5.5 米——只有远处那个。
            Assert.That(Query(new HitShapeDef { Kind = HitShapeKind.Sphere, Radius = 1f, Offset = 5.5f }, pose), Is.EquivalentTo(new[] { eastFar }));

            // 线:沿瞄准方向 10 米——穿过东边的两个。
            Assert.That(Query(new HitShapeDef { Kind = HitShapeKind.Line, Length = 10f, Radius = 0.1f }, pose), Is.EquivalentTo(new[] { east, eastFar }));

            // 线跟着完整的瞄准方向走:抬头瞄准头顶上的那个,就只碰到它。
            var upwards = (eastHigh.Actor.Center - Player.AimOrigin).normalized;
            var raised = new AttackPose(pose.BasePosition, pose.Origin, upwards, pose.PlanarDirection);
            Assert.That(Query(new HitShapeDef { Kind = HitShapeKind.Line, Length = 10f, Radius = 0.1f }, raised), Is.EquivalentTo(new[] { eastHigh }));

            // 瞄准方向转向北边:同一个扇形现在碰到的是北边的。
            view.AimDirection = Vector3.forward;
            yield return WaitFrames(30);
            Assert.That(Query(new HitShapeDef { Kind = HitShapeKind.Sector, Radius = 3f, Angle = 90f }, AttackPose.FromActor(Player.Combat)), Is.EquivalentTo(new[] { north }));

            // 死了的不算。
            Assert.That(Strike(Player.Unit, north.Unit, 5000f).Killed, Is.True);
            Assert.That(Query(new HitShapeDef { Kind = HitShapeKind.Sphere, Radius = 2.6f }, AttackPose.FromActor(Player.Combat)), Is.EquivalentTo(new[] { east }));
        }

        /// <summary>
        /// weapons"每把武器三种操作"/场景"三种操作各有按键":手持任意一把武器,普攻键、专属动作键和武器技能键各自触发该武器的对应操作。
        /// 这里用 weapons.json 里的铁刃和步枪。
        /// </summary>
        [UnityTest]
        public IEnumerator ThreeFixedKeys_TriggerTheHeldWeaponsPrimaryAttackSpecialActionAndSkill()
        {
            SpawnPlayerWithFixedCamera(0f);
            yield return WaitUntilGrounded();
            var sword = Weapons.Give("weapon.iron_blade");
            var gun = Weapons.Give("weapon.rifle");
            Assert.That(Weapons.Held, Is.SameAs(sword), "手里没有武器时拿起第一把。");
            var pressed = new List<AttackAction>();
            Weapons.OperationPressed += (action, _) => pressed.Add(action);

            // —— 持剑 ——
            // 普攻键:连击的第一段。
            yield return Tap(Mouse.leftButton);
            Assert.That(Weapons.CurrentAttack, Is.SameAs(sword.Combo.Runner));
            Assert.That(Weapons.CurrentAttack.Def.Id, Is.EqualTo(sword.Def.Combo.Stages[0].Id));
            Assert.That(pressed, Is.EqualTo(new[] { AttackAction.Normal }));
            yield return WaitUntilIdle();

            // 专属动作键:按住格挡,松开放下。
            Press(Mouse.rightButton);
            yield return WaitFrames(2);
            Assert.That(Player.Unit.Guard.IsGuarding, Is.True, "持剑时专属动作是格挡。");
            Assert.That(Weapons.CurrentAttack, Is.Null);
            Release(Mouse.rightButton);
            yield return WaitFrames(2);
            Assert.That(Player.Unit.Guard.IsGuarding, Is.False);
            Assert.That(pressed, Is.EqualTo(new[] { AttackAction.Normal, AttackAction.Special }));

            // 武器技能键:突进斩,并进入冷却。
            yield return WaitGameSeconds(Combat.Config.Guard.WhiffCooldown);
            yield return Tap(Keyboard.qKey);
            Assert.That(Weapons.CurrentAttack, Is.SameAs(sword.SkillRunner));
            Assert.That(Weapons.CurrentAttack.Def.Id, Is.EqualTo(sword.Def.Skill.Timeline.Id));
            Assert.That(sword.SkillCooldown.IsReady, Is.False);
            Assert.That(pressed.Last(), Is.EqualTo(AttackAction.WeaponSkill));
            yield return WaitUntilIdle();

            // —— 换成枪(换武的输入是任务 8.5,这里直接让规则核心切换)——
            Assert.That(Weapons.Inventory.SwitchTo(gun.SlotIndex), Is.True);
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 2f);
            Assert.That(Weapons.Held, Is.SameAs(gun));
            var shots = 0;
            var projectileRequests = new List<SpawnProjectileRequest>();
            Combat.Bus.Subscribe<ShotFiredEvent>(_ => shots++, this);
            Combat.Bus.Subscribe<SpawnProjectileRequest>(projectileRequests.Add, this);

            // 普攻键:按住连射。
            Press(Mouse.leftButton);
            yield return WaitGameSeconds(0.6f);
            Release(Mouse.leftButton);
            yield return WaitFrames(2);
            Assert.That(shots, Is.GreaterThanOrEqualTo(3), "持枪时按住普攻键连续射击。");
            Assert.That(projectileRequests, Has.Count.EqualTo(shots), "每一枪都请求生成一发子弹。");
            Assert.That(projectileRequests.All(request => request.Action == AttackAction.Normal), Is.True);
            var shotsAfterRelease = shots;
            yield return WaitGameSeconds(0.4f);
            Assert.That(shots, Is.EqualTo(shotsAfterRelease), "松开就停火。");

            // 专属动作键:按住瞄准。
            Press(Mouse.rightButton);
            yield return WaitFrames(2);
            Assert.That(gun.IsAiming, Is.True, "持枪时专属动作是瞄准。");
            Release(Mouse.rightButton);
            yield return WaitFrames(2);
            Assert.That(gun.IsAiming, Is.False);

            // 武器技能键:蓄能弹。
            projectileRequests.Clear();
            yield return Tap(Keyboard.qKey);
            Assert.That(Weapons.CurrentAttack, Is.SameAs(gun.SkillRunner));
            yield return WaitUntilIdle();
            Assert.That(projectileRequests, Has.Count.EqualTo(1));
            Assert.That(projectileRequests[0].Action, Is.EqualTo(AttackAction.WeaponSkill));
            Assert.That(gun.SkillCooldown.IsReady, Is.False);
        }

        /// <summary>combat-core"统一的冷却规则"/场景"冷却中不能释放":在武器技能冷却中按下武器技能键,技能不释放。</summary>
        [UnityTest]
        public IEnumerator WeaponSkillKey_DuringCooldown_DoesNotReleaseTheSkillUntilTheCooldownEnds()
        {
            yield return SpawnArmedPlayer();
            var dummy = DummyInFront(2f);
            var rejected = 0;
            Combat.Bus.Subscribe<CooldownRejectedEvent>(_ => rejected++, this);

            yield return Tap(Keyboard.qKey);
            Assert.That(Weapons.CurrentAttack?.Def.Id, Is.EqualTo(TestWeapons.ThrustId));
            yield return WaitUntilIdle();
            Assert.That(dummy.DamagingHits, Is.EqualTo(1));
            Assert.That(dummy.DamageTaken, Is.EqualTo(TestWeapons.BladeDamage * TestWeapons.ThrustDamageScale));
            Assert.That(dummy.Hits[0].Hit.Action, Is.EqualTo(AttackAction.WeaponSkill));

            // 冷却中再按:不释放,规则核心报告仍在冷却。
            yield return Tap(Keyboard.qKey);
            yield return WaitFrames(3);
            Assert.That(Weapons.CurrentAttack, Is.Null);
            Assert.That(rejected, Is.EqualTo(1));
            Assert.That(dummy.DamagingHits, Is.EqualTo(1));

            // 冷却走完之后又能用了。
            yield return WaitGameSeconds(TestWeapons.ThrustCooldown);
            Assert.That(Weapons.Held.SkillCooldown.IsReady, Is.True);
            yield return Tap(Keyboard.qKey);
            yield return WaitUntilIdle();
            Assert.That(dummy.DamagingHits, Is.EqualTo(2));
        }

        /// <summary>
        /// D8:攻击的阶段由规则核心的时间轴驱动——起手、生效窗口、收招的时长就是数据里的;
        /// 攻击期间移动减速(系数取自时间轴),结束后恢复。
        /// </summary>
        [UnityTest]
        public IEnumerator Attack_AdvancesThroughTheCoreTimeline_AndSlowsMovementWhileItLasts()
        {
            yield return SpawnArmedPlayer();
            var swing = TestWeapons.CreateSwing();
            var phaseTimes = new Dictionary<AttackPhase, float>();
            float? endedAt = null;
            AttackEndReason? endReason = null;
            Weapons.AttackPhaseChanged += (_, __, phase) => phaseTimes[phase] = Time.time;
            Weapons.AttackEnded += (_, __, reason) =>
            {
                endedAt = Time.time;
                endReason = reason;
            };

            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.3f);
            Assert.That(PlanarSpeed, Is.EqualTo(Player.Config.Movement.MoveSpeed).Within(0.05f));

            yield return Tap(Mouse.leftButton);
            Assert.That(Player.Controller.SpeedScale, Is.EqualTo(swing.MoveSpeedScale), "攻击期间的减速系数取自时间轴。");
            yield return WaitGameSeconds(swing.Windup + swing.Active);
            Assert.That(PlanarSpeed, Is.EqualTo(Player.Config.Movement.MoveSpeed * swing.MoveSpeedScale).Within(0.05f), "执行攻击动作时移动速度降低。");
            yield return WaitUntilIdle();
            yield return WaitGameSeconds(0.2f);
            Assert.That(Player.Controller.SpeedScale, Is.EqualTo(1f));
            Assert.That(PlanarSpeed, Is.EqualTo(Player.Config.Movement.MoveSpeed).Within(0.05f), "动作结束后恢复。");
            Release(Keyboard.wKey);

            Assert.That(endReason, Is.EqualTo(AttackEndReason.Completed));
            Assert.That(phaseTimes[AttackPhase.Active] - phaseTimes[AttackPhase.Windup], Is.EqualTo(swing.Windup).Within(FrameSeconds * 2f));
            Assert.That(phaseTimes[AttackPhase.Recovery] - phaseTimes[AttackPhase.Active], Is.EqualTo(swing.Active).Within(FrameSeconds * 2f));
            Assert.That(endedAt.Value - phaseTimes[AttackPhase.Recovery], Is.EqualTo(swing.Recovery).Within(FrameSeconds * 2f));
        }

        /// <summary>D8、D19:暂停时攻击的时间轴停在原处,不会在暂停期间命中。</summary>
        [UnityTest]
        public IEnumerator Attack_WhilePaused_TimelineFreezes()
        {
            yield return SpawnArmedPlayer();
            var dummy = DummyInFront(1.5f);
            yield return Tap(Mouse.leftButton);
            var attack = Weapons.CurrentAttack;
            Assert.That(attack.Phase, Is.EqualTo(AttackPhase.Windup));

            var pause = Bootstrap.TimeControl.RequestPause("test");
            yield return null;
            var phaseTime = attack.PhaseTime;
            yield return WaitFrames(60);
            Assert.That(attack.Phase, Is.EqualTo(AttackPhase.Windup));
            Assert.That(attack.PhaseTime, Is.EqualTo(phaseTime));
            Assert.That(dummy.Hits, Is.Empty);

            pause.Release();
            yield return WaitUntilIdle();
            Assert.That(dummy.DamagingHits, Is.EqualTo(1));
        }

        /// <summary>
        /// 任务 8.1:时间轴带突进距离时(铁刃的突进斩),角色在起手与生效窗口里沿瞄准方向走完这段距离,
        /// 路径上的目标各被命中一次。
        /// </summary>
        [UnityTest]
        public IEnumerator Attack_WithLunge_CarriesThePlayerAlongTheAimAndHitsTargetsOnThePathOnce()
        {
            SpawnPlayerWithFixedCamera(0f, new Vector3(0f, Arena.FloorHeight, -12f));
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            DisablePlayerCrits();
            var sword = Weapons.Give("weapon.iron_blade");
            var dash = sword.Def.Skill.Timeline;
            Assert.That(dash.Lunge, Is.GreaterThan(0f), "前提:铁刃的武器技能带突进。");
            var start = Player.Position;

            // 起点前方 2 米和 7 米各一个靶子:后一个只有突进过去才够得着。
            // 靶子放在突进路线的两侧(仍在判定盒的宽度之内),不挡住角色的去路。
            var side = Vector3.right * (dash.Shape.Width * 0.5f + 0.1f);
            var near = TestDummy.Create(Combat, start + Vector3.forward * 2f + side, "near");
            var far = TestDummy.Create(Combat, start + Vector3.forward * (dash.Lunge + 2f) - side, "far");

            yield return Tap(Keyboard.qKey);
            Assert.That(Weapons.CurrentAttack, Is.SameAs(sword.SkillRunner));
            Assert.That(Player.Controller.CurrentForcedMove, Is.Not.Null, "突进是一段强制位移,经角色马达与位移入口。");
            yield return WaitGameSeconds(dash.Windup + dash.Active + FrameSeconds * 2f);
            var moved = Planar(Player.Position - start);
            Assert.That(moved.magnitude, Is.EqualTo(dash.Lunge).Within(0.05f), "起手与生效窗口里走完突进距离。");
            Assert.That(Vector3.Angle(moved, Vector3.forward), Is.LessThan(1f), "沿瞄准方向突进。");

            yield return WaitUntilIdle();
            var expected = sword.Damage * dash.DamageScale;
            Assert.That(near.DamagingHits, Is.EqualTo(1));
            Assert.That(far.DamagingHits, Is.EqualTo(1), "突进路径上的目标也被命中,且只有一次。");
            Assert.That(near.DamageTaken, Is.EqualTo(expected).Within(1e-3f));
            Assert.That(far.DamageTaken, Is.EqualTo(expected).Within(1e-3f));
        }

        /// <summary>player-character"闪避"/场景"闪避取消收招",用真正的武器运行时:普攻命中后的收招阶段按闪避键,立即闪避。</summary>
        [UnityTest]
        public IEnumerator Dodge_DuringARealWeaponsAttackRecovery_CancelsItAndDodgesImmediately()
        {
            yield return SpawnArmedPlayer();
            var dummy = DummyInFront(1.5f);
            AttackEndReason? endReason = null;
            Weapons.AttackEnded += (_, __, reason) => endReason = reason;

            yield return Tap(Mouse.leftButton);
            var attack = Weapons.CurrentAttack;

            // 起手阶段不能用闪避取消。
            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(Player.Controller.IsDodging, Is.False);
            Assert.That(attack.IsRunning, Is.True);

            while (attack.Phase != AttackPhase.Recovery)
            {
                yield return null;
            }

            Assert.That(dummy.DamagingHits, Is.EqualTo(1), "普攻已经命中。");
            Press(Keyboard.leftShiftKey);
            yield return null;
            Release(Keyboard.leftShiftKey);
            Assert.That(Player.Controller.IsDodging, Is.True, "收招阶段按闪避键立即闪避。");
            Assert.That(endReason, Is.EqualTo(AttackEndReason.Cancelled));
            Assert.That(Weapons.CurrentAttack, Is.Null);

            // 闪避动作期间按普攻键不出招(combat.json:后摇不能出招);动作结束后可以。
            yield return Tap(Mouse.leftButton);
            Assert.That(Weapons.CurrentAttack, Is.Null);
            yield return WaitGameSeconds(Combat.Config.Dodge.TotalDuration + FrameSeconds * 2f);
            Assert.That(Player.Controller.SpeedScale, Is.EqualTo(1f), "攻击的减速已经随攻击结束释放。");
        }

        /// <summary>任务 8.1 的验收:调试显示可以开关——打开时画出判定形状和阶段条,关上就都没有。</summary>
        [UnityTest]
        public IEnumerator DebugOverlay_CanBeToggled_AndDrawsTheHitShapeAndTheStageBar()
        {
            yield return SpawnArmedPlayer();
            var overlay = Bootstrap.AttackDebug;
            var swing = TestWeapons.CreateSwing();
            Assert.That(overlay.Visible, Is.False, "调试显示默认是关着的。");

            // 关着的时候:攻击进行中也什么都不画。
            yield return Tap(Mouse.leftButton);
            yield return WaitFrames(2);
            Assert.That(Weapons.CurrentAttack, Is.Not.Null);
            Assert.That(overlay.VisibleShapeCount, Is.Zero);
            Assert.That(overlay.StageBar.HasAttack, Is.False);
            Assert.That(overlay.GetComponentsInChildren<LineRenderer>(false), Is.Empty);

            // 打开:画出这次攻击的判定形状(和实际判定同一份摆放)与阶段条。
            overlay.Toggle();
            Assert.That(overlay.Visible, Is.True);
            yield return null;
            Assert.That(overlay.VisibleShapeCount, Is.EqualTo(1));
            Assert.That(overlay.GetComponentsInChildren<LineRenderer>(false), Has.Length.EqualTo(1));
            var outline = overlay.GetOutline(0);
            var apex = outline[0];
            Assert.That(Planar(apex - Player.Position).magnitude, Is.LessThan(0.3f), "扇形的顶点在角色脚下。");
            Assert.That(apex.y, Is.EqualTo(Arena.FloorHeight + Bootstrap.Tuning.AttackDebug.GroundLift).Within(0.02f));
            for (var i = 1; i < outline.Length; i++)
            {
                var arm = Planar(outline[i] - apex);
                Assert.That(arm.magnitude, Is.EqualTo(TestWeapons.SwingRadius).Within(0.01f), "弧上的点离顶点就是扇形的半径。");
                Assert.That(Vector3.Angle(arm, Vector3.forward), Is.LessThanOrEqualTo(TestWeapons.SwingAngle * 0.5f + 0.5f), "弧在瞄准方向两侧各一半张角之内。");
            }

            var bar = overlay.StageBar;
            Assert.That(bar.HasAttack, Is.True);
            Assert.That(bar.Label, Is.EqualTo(TestWeapons.SwingId));
            Assert.That(bar.Windup, Is.EqualTo(swing.Windup));
            Assert.That(bar.Active, Is.EqualTo(swing.Active));
            Assert.That(bar.Recovery, Is.EqualTo(swing.Recovery));
            Assert.That(bar.Phase, Is.EqualTo(Weapons.CurrentAttack.Phase));
            var progress = bar.Progress;
            yield return WaitFrames(4);
            Assert.That(overlay.StageBar.Progress, Is.GreaterThan(progress), "阶段条跟着时间轴往前走。");

            // 关上:形状和阶段条立刻消失。
            overlay.Visible = false;
            Assert.That(overlay.VisibleShapeCount, Is.Zero);
            Assert.That(overlay.StageBar.HasAttack, Is.False);
            Assert.That(overlay.GetComponentsInChildren<LineRenderer>(false), Is.Empty);
            yield return WaitFrames(2);
            Assert.That(overlay.VisibleShapeCount, Is.Zero);

            // 再打开,等攻击结束:没有攻击就没有东西可画。
            overlay.Visible = true;
            yield return null;
            Assert.That(overlay.VisibleShapeCount, Is.EqualTo(1));
            yield return WaitUntilIdle();
            yield return WaitFrames(2);
            Assert.That(overlay.VisibleShapeCount, Is.Zero);
            Assert.That(overlay.StageBar.HasAttack, Is.False);
        }

        /// <summary>
        /// weapons"每把武器三种操作":三种操作在所有视角档位下全部可用;D6:同一把武器在三个档位下对同一个靶子打出同样的伤害。
        /// </summary>
        [UnityTest]
        public IEnumerator ThreeOperations_WorkTheSameInAllThreeViewModes()
        {
            SpawnPlayer(Views);
            yield return null;
            DisablePlayerCrits();
            Weapons.Give(TestWeapons.CreateBlade());
            var damagePerMode = new List<float>();

            foreach (var mode in new[] { ViewModeId.OverTheShoulder, ViewModeId.TopDown2D, ViewModeId.FirstPerson })
            {
                Player.Teleport(Vector3.up * Arena.FloorHeight);
                Player.SnapFacing(Vector3.forward);
                Views.Enter(mode, ArenaContext());
                yield return WaitUntilGrounded();

                // 用鼠标瞄准的档位把鼠标指到角色北边;用准星瞄准的档位准星本来就朝北。
                Set(Mouse.position, (Vector2)Bootstrap.MainCamera.WorldToScreenPoint(Player.AimOrigin + Vector3.forward * 3f));
                yield return WaitFrames(CameraSettleFrames);
                var aim = Player.Combat.Aim.PlanarDirection;
                Assert.That(Vector3.Angle(aim, Vector3.forward), Is.LessThan(5f), $"{mode}:前提——瞄准方向朝北。");
                var dummy = TestDummy.Create(Combat, Player.Position + aim * 1.6f, $"dummy-{mode}");

                // 普攻。
                yield return Tap(Mouse.leftButton);
                Assert.That(Weapons.CurrentAttack?.Def.Id, Is.EqualTo(TestWeapons.SwingId), $"{mode}:普攻键应该打出普攻。");
                yield return WaitUntilIdle();
                Assert.That(dummy.DamagingHits, Is.EqualTo(1), $"{mode}:普攻应该命中面前的靶子一次。");

                // 专属动作。
                Press(Mouse.rightButton);
                yield return WaitFrames(2);
                Assert.That(Player.Unit.Guard.IsGuarding, Is.True, $"{mode}:专属动作键应该举起格挡。");
                Release(Mouse.rightButton);
                yield return WaitGameSeconds(Combat.Config.Guard.WhiffCooldown + FrameSeconds * 2f);

                // 武器技能。
                yield return Tap(Keyboard.qKey);
                Assert.That(Weapons.CurrentAttack?.Def.Id, Is.EqualTo(TestWeapons.ThrustId), $"{mode}:武器技能键应该放出武器技能。");
                yield return WaitUntilIdle();
                Assert.That(dummy.DamagingHits, Is.EqualTo(2), $"{mode}:武器技能应该命中面前的靶子一次。");

                damagePerMode.Add(dummy.DamageTaken);
                Object.Destroy(dummy.gameObject);
                yield return WaitGameSeconds(TestWeapons.ThrustCooldown);
            }

            Debug.Log($"[Shards][Test] 三个档位下测试武器对靶子的总伤害:{string.Join("、", damagePerMode)}。");
            var expected = TestWeapons.BladeDamage * (1f + TestWeapons.ThrustDamageScale);
            Assert.That(damagePerMode, Is.All.EqualTo(expected), "同一把武器在三个档位下的伤害相同。");
        }

        /// <summary>桥接:玩家的武器与构筑是规则核心的 PlayerBuild,由驱动每帧推进(收起的武器照常冷却)。</summary>
        [UnityTest]
        public IEnumerator Bridge_PlayerBuildIsCreatedWithThePlayerAndTickedByTheDriver()
        {
            SpawnPlayerWithFixedCamera(0f);
            yield return WaitUntilGrounded();
            Assert.That(Combat.Build, Is.Not.Null);
            Assert.That(Player.Build, Is.SameAs(Combat.Build));
            Assert.That(Combat.Build.Player, Is.SameAs(Player.Unit));
            Assert.That(Combat.Build.Context, Is.SameAs(Combat.Context));
            Assert.That(Weapons.Held, Is.Null, "没有发放武器时手里是空的,按键不会出错。");
            yield return Tap(Mouse.leftButton);
            yield return Tap(Mouse.rightButton);
            yield return Tap(Keyboard.qKey);
            Assert.That(Weapons.CurrentAttack, Is.Null);

            var sword = Weapons.Give("weapon.iron_blade");
            var gun = Weapons.Give("weapon.rifle");
            Assert.That(Weapons.Give("weapon.rapier"), Is.Null, "携带上限是 2,满了不会悄悄替换。");

            // 放出剑的技能后换到枪:剑的技能冷却照常走。
            yield return Tap(Keyboard.qKey);
            yield return WaitUntilIdle();
            var remaining = sword.SkillCooldown.Remaining;
            Weapons.Inventory.SwitchTo(gun.SlotIndex);
            yield return WaitGameSeconds(1f);
            Assert.That(Weapons.Held, Is.SameAs(gun));
            Assert.That(sword.SkillCooldown.Remaining, Is.EqualTo(remaining - 1f).Within(FrameSeconds * 2f));

            // 移动速度是规则核心的属性:瞄准时按武器数据减速。
            Press(Mouse.rightButton);
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.4f);
            Assert.That(gun.IsAiming, Is.True);
            Assert.That(PlanarSpeed, Is.EqualTo(Player.Config.Movement.MoveSpeed * gun.Def.Aim.MoveSpeedScale).Within(0.05f));
            Release(Mouse.rightButton);
            Release(Keyboard.wKey);
        }

        /// <summary>生成玩家(固定镜头、面朝 +Z、关掉暴击),并给一把测试武器。</summary>
        private IEnumerator SpawnArmedPlayer()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Arena.FloorHeight);
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            DisablePlayerCrits();
            Assert.That(Weapons.Give(TestWeapons.CreateBlade()), Is.Not.Null);
            Assert.That(Vector3.Angle(Player.Combat.Aim.PlanarDirection, Vector3.forward), Is.LessThan(0.5f), "前提:瞄准方向朝 +Z。");
        }

        private TestDummy DummyInFront(float distance) => DummyAt(Player.Position, 0f, distance, "dummy");

        /// <summary>在 <paramref name="origin"/> 周围放一个靶子:方位角从 +Z 顺时针算。</summary>
        private TestDummy DummyAt(Vector3 origin, float bearingDegrees, float distance, string id)
        {
            return TestDummy.Create(Combat, origin + Quaternion.Euler(0f, bearingDegrees, 0f) * Vector3.forward * distance, id);
        }

        private IEnumerator WaitUntilIdle(int maxFrames = 600)
        {
            for (var i = 0; i < maxFrames && Weapons.CurrentAttack != null; i++)
            {
                yield return null;
            }

            Assert.That(Weapons.CurrentAttack, Is.Null, "攻击没有结束。");
            yield return null;
        }
    }
}
