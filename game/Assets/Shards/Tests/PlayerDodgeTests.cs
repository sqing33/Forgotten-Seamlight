using System.Collections;
using NUnit.Framework;
using Shards.Core.Combat;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.4、2.9:闪避的位移与方向(有输入朝输入方向,无输入朝背后),接上规则核心的闪避动作——
    /// 很短的前摇、带无敌的位移、后摇,没有冷却,可以取消普攻的收招。对应 player-character 规格"闪避"的四个场景。
    /// 各阶段的时长、后摇期间能做什么取自 combat.json,位移距离取自角色配置。
    /// </summary>
    public sealed class PlayerDodgeTests : GameplayTestBase
    {
        private const float CameraYaw = 35f;
        private const float EnemyDamage = 10f;

        private DodgeConfig Rules => Combat.Config.Dodge;

        private DodgeState Dodge => Player.Unit.Dodge;

        /// <summary>player-character"闪避"/场景"闪避穿过攻击":敌人的攻击在闪避的无敌时间内命中角色,角色不受伤害。</summary>
        [UnityTest]
        public IEnumerator Dodge_EnemyAttackLandingDuringTheInvincibleTime_DealsNoDamage()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var enemy = CreateEnemyUnit();
            var evaded = 0;
            Combat.Bus.Subscribe<AttackEvadedEvent>(_ => evaded++, this);
            var fullHealth = Player.Health;

            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(Player.Controller.IsDodging, Is.True, "按下闪避键后角色应该开始闪避。");

            // 走过很短的前摇,进入带无敌的位移。
            yield return WaitUntilPhase(DodgePhase.Active);
            Assert.That(Player.Unit.IsInvincible, Is.True);

            // 无敌时间的中段挨一下:不受伤害,攻击被判定为躲开。
            yield return WaitGameSeconds(Rules.Active * 0.5f);
            Assert.That(Dodge.Phase, Is.EqualTo(DodgePhase.Active));
            var duringDodge = Strike(enemy, Player.Unit, EnemyDamage);
            Assert.That(duringDodge.Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            Assert.That(duringDodge.AttackContinues, Is.True, "攻击穿过角色而不消失。");
            Assert.That(Player.Health, Is.EqualTo(fullHealth), "无敌时间内不应该受到伤害。");
            Assert.That(evaded, Is.EqualTo(1));

            // 位移结束、进入后摇之后同样的攻击照常造成伤害:无敌只属于位移那一段。
            yield return WaitUntilPhase(DodgePhase.Recovery);
            Assert.That(Player.Unit.IsInvincible, Is.False, "后摇不无敌。");
            var afterDodge = Strike(enemy, Player.Unit, EnemyDamage);
            Assert.That(afterDodge.Outcome, Is.EqualTo(HitOutcome.Damaged));
            Assert.That(Player.Health, Is.EqualTo(fullHealth - EnemyDamage));
        }

        /// <summary>player-character"闪避"/场景"后摇结束前不能再次闪避":在闪避的后摇阶段再次按闪避键,后摇结束前不会再次闪避。</summary>
        [UnityTest]
        public IEnumerator Dodge_PressedAgainDuringTheRecovery_DoesNotDodgeBeforeTheRecoveryEnds()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var dodges = 0;
            Player.Controller.Dodged += _ => dodges++;
            var start = Player.Position;

            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(dodges, Is.EqualTo(1));

            // 位移阶段里再按也没用。
            yield return WaitUntilPhase(DodgePhase.Active);
            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(dodges, Is.EqualTo(1), "位移期间不能再次闪避。");

            // 后摇阶段里反复按闪避键:后摇结束前一次都不会再闪。
            yield return WaitUntilPhase(DodgePhase.Recovery);
            var presses = 0;
            while (Dodge.IsRecovering && Dodge.PhaseDuration - Dodge.PhaseTime > FrameSeconds * 2.5f)
            {
                yield return Tap(Keyboard.leftShiftKey);
                presses++;
                Assert.That(Dodge.IsRecovering, Is.True);
                Assert.That(dodges, Is.EqualTo(1), "后摇结束前不会再次闪避。");
                Assert.That(Player.Unit.IsInvincible, Is.False, "被拒绝的闪避不给无敌。");
                Assert.That(Player.Controller.CurrentForcedMove, Is.Null, "后摇期间没有新的闪避位移。");
            }

            Assert.That(presses, Is.GreaterThanOrEqualTo(3), "前提:后摇阶段里确实按了好几次。");

            // 整个过程只有一次闪避,只走出一次闪避的距离(没有方向输入,后摇期间也没有移动)。
            yield return WaitGameSeconds(Rules.TotalDuration);
            Assert.That(dodges, Is.EqualTo(1));
            Assert.That(Planar(Player.Position - start).magnitude, Is.EqualTo(Player.Config.Dodge.Distance).Within(0.02f));
        }

        /// <summary>player-character"闪避"/场景"动作结束即可再次闪避":闪避的后摇刚结束时按闪避键,角色立即再次闪避,不需要等待任何额外的冷却。</summary>
        [UnityTest]
        public IEnumerator Dodge_PressedRightWhenTheRecoveryEnds_DodgesAgainImmediatelyWithNoCooldown()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var dodges = 0;
            Player.Controller.Dodged += _ => dodges++;
            var rejectedForCooldown = 0;
            Combat.Bus.Subscribe<CooldownRejectedEvent>(_ => rejectedForCooldown++, this);
            var start = Player.Position;

            var firstAt = Time.time;
            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(dodges, Is.EqualTo(1));

            // 等到整个动作(前摇、位移、后摇)刚结束的那一帧。
            while (Dodge.IsDodging)
            {
                yield return null;
            }

            var actionTook = Time.time - firstAt;
            Assert.That(actionTook, Is.EqualTo(Rules.TotalDuration).Within(FrameSeconds * 3f), "整个闪避动作就是前摇加位移加后摇那么长。");

            // 动作一结束就按:立即再次闪避。
            var secondAt = Time.time;
            Press(Keyboard.leftShiftKey);
            yield return null;
            Release(Keyboard.leftShiftKey);
            Assert.That(dodges, Is.EqualTo(2), "后摇一结束就可以再次闪避。");
            Assert.That(Player.Controller.IsDodging, Is.True);
            // 只验证同一帧内立即再次闪避；全量回归时帧时间会有小幅抖动，容差按帧步长取 2 帧。
            Assert.That(Time.time - secondAt, Is.LessThanOrEqualTo(FrameSeconds * 2f + 1e-4f), "没有任何额外的等待。");
            Assert.That(rejectedForCooldown, Is.Zero, "闪避没有冷却。");

            // 第二次是一次完整的闪避:走出同样的距离。
            while (Dodge.IsDodging)
            {
                yield return null;
            }

            Assert.That(Planar(Player.Position - start).magnitude, Is.EqualTo(Player.Config.Dodge.Distance * 2f).Within(0.05f));

            // 一直按闪避键连着闪(按住前进,朝场地里面闪):相邻两次闪避的间隔就是动作本身的时长。
            Press(Keyboard.wKey);
            var chainStart = Time.time;
            var chainDodges = dodges;
            while (dodges < chainDodges + 3)
            {
                Press(Keyboard.leftShiftKey);
                yield return null;
                Release(Keyboard.leftShiftKey);
                yield return null;
            }

            var perDodge = (Time.time - chainStart) / 2f;
            Debug.Log($"[Shards][Test] 连续闪避时相邻两次的间隔 {perDodge:F3} 秒;闪避动作全长 {Rules.TotalDuration:F3} 秒。");
            Assert.That(perDodge, Is.EqualTo(Rules.TotalDuration).Within(FrameSeconds * 3f), "连续闪避只受动作本身的前后摇限制。");

            Release(Keyboard.wKey);
            Assert.That(rejectedForCooldown, Is.Zero);
        }

        /// <summary>player-character"闪避"/场景"闪避取消收招":在普攻的收招阶段按闪避键,角色立即闪避,不必等收招结束。</summary>
        [UnityTest]
        public IEnumerator Dodge_PressedDuringAttackRecovery_DodgesImmediatelyWithoutWaitingForTheRecovery()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();

            // 一条收招可以被闪避取消的普攻时间轴(这是时间轴数据的常见写法:dodgeCancel 含 recovery)。
            var attack = new AttackRunner(Player.Unit);
            var ticker = new RunnerTicker(attack);
            Combat.AddTickable(ticker);
            Assert.That(attack.Start(TestTimeline(recovery: 1.0f)), Is.True);

            // 起手和生效窗口不能被闪避取消:此时按闪避键什么都不发生。
            yield return WaitGameSeconds(0.05f);
            Assert.That(attack.Phase, Is.EqualTo(AttackPhase.Windup));
            var startedAt = Player.Position;
            yield return Tap(Keyboard.leftShiftKey);
            yield return WaitFrames(2);
            Assert.That(Player.Controller.IsDodging, Is.False, "起手阶段不能用闪避取消。");
            Assert.That(attack.IsRunning, Is.True);
            Assert.That(Planar(Player.Position - startedAt).magnitude, Is.LessThan(1e-3f));

            // 进入收招后按闪避:立即闪避,攻击被取消,而不是等这一秒的收招走完。
            while (attack.Phase != AttackPhase.Recovery)
            {
                yield return null;
            }

            yield return WaitGameSeconds(0.1f);
            Assert.That(attack.Phase, Is.EqualTo(AttackPhase.Recovery));
            var remainingRecovery = attack.PhaseDuration - attack.PhaseTime;
            Assert.That(remainingRecovery, Is.GreaterThan(0.5f), "前提:收招还剩很久。");

            Press(Keyboard.leftShiftKey);
            yield return null;
            Release(Keyboard.leftShiftKey);
            yield return null;
            Assert.That(Player.Controller.IsDodging, Is.True, "收招阶段按闪避键应该立即闪避。");
            Assert.That(attack.IsRunning, Is.False, "攻击的收招被取消。");
            Assert.That(attack.LastEndReason, Is.EqualTo(AttackEndReason.Cancelled));
            Assert.That(Player.Unit.CurrentAction, Is.SameAs(Dodge), "闪避动作接替了被取消的普攻。");

            // 取消收招的闪避是一次完整的闪避:有无敌的位移,走出完整的距离。
            yield return WaitUntilPhase(DodgePhase.Active);
            Assert.That(Player.Unit.IsInvincible, Is.True);
            yield return WaitGameSeconds(Rules.TotalDuration);
            Assert.That(Planar(Player.Position - startedAt).magnitude, Is.EqualTo(Player.Config.Dodge.Distance).Within(0.05f));
            Combat.RemoveTickable(ticker);
        }

        /// <summary>
        /// 任务 2.9:闪避是"前摇 → 带无敌的位移 → 后摇"的完整动作——前摇时站定且(按数据)不无敌,
        /// 位移只发生在位移阶段,后摇期间可以减速移动但不能出招。
        /// </summary>
        [UnityTest]
        public IEnumerator Dodge_RunsThroughWindupInvincibleDisplacementAndRecovery_AsTheDataSays()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var start = Player.Position;
            var attack = new AttackRunner(Player.Unit);

            yield return Tap(Keyboard.leftShiftKey);

            // 前摇:站定;数据里前摇不无敌;不能出招。
            Assert.That(Dodge.Phase, Is.EqualTo(DodgePhase.Windup));
            Assert.That(Rules.WindupInvincible, Is.False, "数据里写明前摇不无敌。");
            Assert.That(Player.Unit.IsInvincible, Is.False);
            Assert.That(Planar(Player.Position - start).magnitude, Is.LessThan(1e-3f), "前摇期间还没有位移。");
            Assert.That(attack.Start(TestTimeline(0.1f)), Is.False, "闪避动作期间不能出招。");

            // 位移:无敌,并且在这一段里走完配置的距离。
            yield return WaitUntilPhase(DodgePhase.Active);
            var activeAt = Time.time;
            Assert.That(Planar(Player.Position - start).magnitude, Is.LessThan(0.1f * Player.Config.Dodge.Distance), "位移才刚开始。");
            while (Dodge.Phase == DodgePhase.Active)
            {
                Assert.That(Player.Unit.IsInvincible, Is.True, "位移阶段从头到尾无敌。");
                yield return null;
            }

            Assert.That(Time.time - activeAt, Is.EqualTo(Rules.Active).Within(FrameSeconds * 2f), "位移阶段的时长取自数据。");
            Assert.That(Dodge.Phase, Is.EqualTo(DodgePhase.Recovery));
            yield return null;
            var afterDisplacement = Planar(Player.Position - start).magnitude;
            Assert.That(afterDisplacement, Is.EqualTo(Player.Config.Dodge.Distance).Within(0.02f), "进入后摇时位移已经走完。");

            // 后摇:不无敌;按数据不能出招;可以移动,但按数据减速。
            Assert.That(Rules.RecoveryAllowsAttack, Is.False, "数据里写明后摇不能出招。");
            Assert.That(Player.Unit.IsInvincible, Is.False);
            Assert.That(attack.Start(TestTimeline(0.1f)), Is.False, "后摇期间不能出招。");
            Assert.That(Player.Controller.SpeedScale, Is.EqualTo(Rules.RecoveryMoveSpeedScale));
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(Rules.Recovery * 0.6f);
            Assert.That(Dodge.IsRecovering, Is.True);
            Assert.That(PlanarSpeed, Is.EqualTo(Player.Config.Movement.MoveSpeed * Rules.RecoveryMoveSpeedScale).Within(0.05f), "后摇期间按数据里的倍率减速移动。");

            // 动作结束:恢复全速,可以出招。
            while (Dodge.IsDodging)
            {
                yield return null;
            }

            yield return WaitGameSeconds(0.2f);
            Assert.That(PlanarSpeed, Is.EqualTo(Player.Config.Movement.MoveSpeed).Within(0.05f));
            Release(Keyboard.wKey);
            Assert.That(attack.Start(TestTimeline(0.1f)), Is.True, "闪避动作结束后可以出招。");
            attack.Tick(10f);
        }

        /// <summary>任务 6.4:有方向输入时朝输入方向闪避(方向相对镜头),位移距离取自角色配置。</summary>
        [UnityTest]
        public IEnumerator Dodge_WithMoveInput_GoesAlongTheInputDirectionForTheConfiguredDistance()
        {
            var view = SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var cameraRight = Planar(view.Camera.transform.right).normalized;

            // 先按住"右",再按闪避:朝画面右侧闪避,而不是朝角色面对的方向。
            Press(Keyboard.dKey);
            yield return null;
            var start = Player.Position;
            Press(Keyboard.leftShiftKey);
            yield return null;
            Release(Keyboard.leftShiftKey);
            Release(Keyboard.dKey);
            yield return null;
            Assert.That(Player.Controller.IsDodging, Is.True);

            // 闪避是一次快速位移:位移阶段的速度远高于跑动。
            yield return WaitUntilPhase(DodgePhase.Active);
            yield return WaitGameSeconds(Rules.Active * 0.5f);
            Assert.That(PlanarSpeed, Is.GreaterThan(Player.Config.Movement.MoveSpeed * 1.5f));

            yield return WaitGameSeconds(Rules.TotalDuration);
            Assert.That(Player.Controller.IsDodging, Is.False);
            var moved = Planar(Player.Position - start);

            // 起点里含按住"右"那一帧的一点点跑动,所以距离给一个很小的余量。
            Assert.That(Vector3.Angle(moved, cameraRight), Is.LessThan(2f), "应该朝输入方向闪避。");
            Assert.That(moved.magnitude, Is.EqualTo(Player.Config.Dodge.Distance).Within(0.2f));

            // 松开方向键后位移结束就停下,不带着闪避的速度滑出去。
            var stoppedAt = Player.Position;
            yield return WaitFrames(20);
            Assert.That(Planar(Player.Position - stoppedAt).magnitude, Is.LessThan(1e-3f));
        }

        /// <summary>任务 6.4:没有方向输入时朝角色背后闪避。</summary>
        [UnityTest]
        public IEnumerator Dodge_WithoutMoveInput_GoesBackwardsFromWhereTheCharacterFaces()
        {
            var view = SpawnPlayerWithFixedCamera(CameraYaw);

            // 让角色面朝一个与镜头无关的方向,确认"背后"是相对角色而不是相对镜头。
            view.AimDirection = Quaternion.Euler(0f, 120f, 0f) * Vector3.forward;
            yield return WaitUntilGrounded();
            yield return WaitFrames(30);
            var facing = Player.Facing;
            Assert.That(Vector3.Angle(facing, view.AimDirection.Value), Is.LessThan(1f), "前提:角色已经转向瞄准方向。");

            var start = Player.Position;
            Vector3? reported = null;
            Player.Controller.Dodged += direction => reported = direction;
            yield return Tap(Keyboard.leftShiftKey);
            yield return WaitGameSeconds(Rules.TotalDuration + FrameSeconds * 3f);

            var moved = Planar(Player.Position - start);
            Assert.That(reported.HasValue, Is.True);
            Assert.That(Vector3.Angle(reported.Value, -facing), Is.LessThan(0.5f));
            Assert.That(Vector3.Angle(moved, -facing), Is.LessThan(1f), "没有方向输入时应该朝角色背后闪避。");
            Assert.That(moved.magnitude, Is.EqualTo(Player.Config.Dodge.Distance).Within(0.02f), "闪避位移的距离取自角色配置。");
            Assert.That(Player.Position.y, Is.EqualTo(Arena.FloorHeight).Within(0.05f));
        }

        /// <summary>D6:闪避的位移经过统一的位移入口——活动空间不允许的方向上不产生位移。</summary>
        [UnityTest]
        public IEnumerator Dodge_DisplacementPassesThroughTheDisplacementEntry()
        {
            SpawnPlayerWithFixedCamera(0f);
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            var start = Player.Position;
            var filter = new BlockAxisFilter();
            Bootstrap.Displacement.AddFilter(filter);

            // 没有输入:朝背后(-Z)闪避;入口上的修正把 Z 方向的位移去掉,所以角色原地不动,但闪避照常进行。
            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(Player.Controller.IsDodging, Is.True);
            yield return WaitGameSeconds(Rules.TotalDuration + FrameSeconds * 3f);
            Assert.That(Player.Controller.IsDodging, Is.False);
            Assert.That(Planar(Player.Position - start).magnitude, Is.LessThan(1e-3f));
            Assert.That(filter.Requests, Is.GreaterThan(0));
            Bootstrap.Displacement.RemoveFilter(filter);
        }

        /// <summary>D19:暂停时闪避动作(连同它的无敌)停在原处,恢复后接着走完。</summary>
        [UnityTest]
        public IEnumerator Dodge_WhilePaused_TheActionAndItsInvincibilityFreeze()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            yield return Tap(Keyboard.leftShiftKey);
            yield return WaitUntilPhase(DodgePhase.Active);

            var pause = Bootstrap.TimeControl.RequestPause("test");
            yield return null;
            var elapsed = Dodge.Elapsed;
            var position = Player.Position;
            yield return WaitFrames(60);
            Assert.That(Dodge.Phase, Is.EqualTo(DodgePhase.Active));
            Assert.That(Dodge.Elapsed, Is.EqualTo(elapsed));
            Assert.That(Player.Unit.IsInvincible, Is.True);
            Assert.That(Player.Position, Is.EqualTo(position));

            pause.Release();
            yield return WaitGameSeconds(Rules.TotalDuration + FrameSeconds * 3f);
            Assert.That(Player.Controller.IsDodging, Is.False);
            Assert.That(Player.Unit.IsInvincible, Is.False);
        }

        private IEnumerator WaitUntilPhase(DodgePhase phase, int maxFrames = 120)
        {
            for (var i = 0; i < maxFrames && Dodge.Phase != phase; i++)
            {
                yield return null;
            }

            Assert.That(Dodge.Phase, Is.EqualTo(phase), $"闪避没有进入 {phase} 阶段。");
        }

        private static AttackTimelineDef TestTimeline(float recovery)
        {
            var timeline = new AttackTimelineDef
            {
                Id = "test.dodge-cancel",
                Windup = 0.2f,
                Active = 0.1f,
                Recovery = recovery,
                Shape = new HitShapeDef { Kind = HitShapeKind.Sphere, Radius = 1f },
                DamageScale = 1f,
            };
            timeline.DodgeCancel.Add(AttackPhase.Recovery);
            return timeline;
        }

        /// <summary>把一个攻击状态机挂到规则状态的驱动上,跟着游戏时间走。</summary>
        private sealed class RunnerTicker : Shards.Game.Combat.ICombatTickable
        {
            private readonly AttackRunner _runner;

            public RunnerTicker(AttackRunner runner)
            {
                _runner = runner;
            }

            public void CombatTick(float deltaTime) => _runner.Tick(deltaTime);
        }

        /// <summary>去掉 Z 方向位移的入口修正,并数一数经过了多少次位移请求。</summary>
        private sealed class BlockAxisFilter : Shards.Game.Movement.IDisplacementFilter
        {
            public int Requests { get; private set; }

            public Vector3 Filter(in Shards.Game.Movement.DisplacementRequest request, Vector3 displacement)
            {
                Requests++;
                displacement.z = 0f;
                return displacement;
            }
        }
    }
}
