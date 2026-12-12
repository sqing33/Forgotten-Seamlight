using System.Collections;
using NUnit.Framework;
using Shards.Core.Combat;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.4:闪避的位移与方向(有输入朝输入方向,无输入朝背后),接上规则核心的无敌、冷却与取消收招。
    /// 对应 player-character 规格"闪避"。无敌时间、冷却、闪避时长取自 combat.json,位移距离取自角色配置。
    /// </summary>
    public sealed class PlayerDodgeTests : GameplayTestBase
    {
        private const float CameraYaw = 35f;
        private const float EnemyDamage = 10f;

        private DodgeConfig Rules => Combat.Config.Dodge;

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

            Press(Keyboard.leftShiftKey);
            yield return null;
            Release(Keyboard.leftShiftKey);
            yield return null;
            Assert.That(Player.Controller.IsDodging, Is.True, "按下闪避键后角色应该开始闪避。");
            Assert.That(Player.Unit.IsInvincible, Is.True);

            // 无敌时间的中段挨一下:不受伤害,攻击被判定为躲开。
            yield return WaitGameSeconds(Rules.InvincibleDuration * 0.5f);
            var duringDodge = Strike(enemy, Player.Unit, EnemyDamage);
            Assert.That(duringDodge.Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            Assert.That(duringDodge.AttackContinues, Is.True, "攻击穿过角色而不消失。");
            Assert.That(Player.Health, Is.EqualTo(fullHealth), "无敌时间内不应该受到伤害。");
            Assert.That(evaded, Is.EqualTo(1));

            // 无敌时间过去之后同样的攻击照常造成伤害:无敌来自闪避,不是别的什么。
            yield return WaitGameSeconds(Rules.InvincibleDuration);
            Assert.That(Player.Unit.IsInvincible, Is.False, "无敌时间按数据表里的时长结束。");
            var afterDodge = Strike(enemy, Player.Unit, EnemyDamage);
            Assert.That(afterDodge.Outcome, Is.EqualTo(HitOutcome.Damaged));
            Assert.That(Player.Health, Is.EqualTo(fullHealth - EnemyDamage));
        }

        /// <summary>player-character"闪避"/场景"闪避有冷却":闪避结束后立即再按闪避键,冷却结束前不会再次闪避。</summary>
        [UnityTest]
        public IEnumerator Dodge_PressedAgainRightAfterDodging_DoesNotDodgeUntilTheCooldownEnds()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var dodges = 0;
            var rejected = 0;
            Player.Controller.Dodged += _ => dodges++;
            Combat.Bus.Subscribe<CooldownRejectedEvent>(evt => rejected += evt.Cooldown.Key == CooldownKeys.Dodge ? 1 : 0, this);

            var startedAt = Time.time;
            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(dodges, Is.EqualTo(1));

            // 等闪避动作结束。
            while (Player.Controller.IsDodging)
            {
                yield return null;
            }

            Assert.That(Time.time - startedAt, Is.EqualTo(Rules.Duration).Within(FrameSeconds * 3f), "闪避动作按数据表里的时长结束。");
            Assert.That(Player.Unit.Dodge.Cooldown.IsReady, Is.False, "闪避结束时冷却还没有走完。");

            // 立即再按:不闪避,原地不动。
            var restingAt = Player.Position;
            yield return WaitFrames(2);
            restingAt = Player.Position;
            yield return Tap(Keyboard.leftShiftKey);
            yield return WaitFrames(3);
            Assert.That(dodges, Is.EqualTo(1), "冷却结束前不应该再次闪避。");
            Assert.That(rejected, Is.EqualTo(1), "规则核心应该报告这次按键因冷却被拒绝。");
            Assert.That(Player.Controller.IsDodging, Is.False);
            Assert.That(Planar(Player.Position - restingAt).magnitude, Is.LessThan(1e-3f));

            // 冷却从闪避释放时开始计(统一的冷却规则),走完之后才能再闪。
            while (Time.time - startedAt < Rules.Cooldown - FrameSeconds * 2f)
            {
                yield return null;
            }

            Assert.That(Player.Unit.Dodge.Cooldown.IsReady, Is.False, "冷却时长取自数据表。");
            yield return WaitGameSeconds(FrameSeconds * 4f);
            Assert.That(Player.Unit.Dodge.Cooldown.IsReady, Is.True);
            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(dodges, Is.EqualTo(2), "冷却结束后可以再次闪避。");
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
            Assert.That(Player.Unit.CurrentAction, Is.Null);
            Assert.That(Player.Unit.IsInvincible, Is.True, "取消收招的闪避同样有无敌时间。");

            yield return WaitGameSeconds(Rules.Duration + FrameSeconds * 3f);
            Assert.That(Planar(Player.Position - startedAt).magnitude, Is.EqualTo(Player.Config.Dodge.Distance).Within(0.05f));
            Combat.RemoveTickable(ticker);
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

            // 闪避是一次快速位移:速度远高于跑动。
            yield return WaitGameSeconds(Rules.Duration * 0.5f);
            Assert.That(PlanarSpeed, Is.GreaterThan(Player.Config.Movement.MoveSpeed * 1.5f));

            yield return WaitGameSeconds(Rules.Duration);
            Assert.That(Player.Controller.IsDodging, Is.False);
            var moved = Planar(Player.Position - start);

            // 起点里含按住"右"那一帧的一点点跑动,所以距离给一个很小的余量。
            Assert.That(Vector3.Angle(moved, cameraRight), Is.LessThan(2f), "应该朝输入方向闪避。");
            Assert.That(moved.magnitude, Is.EqualTo(Player.Config.Dodge.Distance).Within(0.2f));

            // 松开方向键后闪避结束就停下,不带着闪避的速度滑出去。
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
            yield return WaitGameSeconds(Rules.Duration + FrameSeconds * 3f);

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
            yield return WaitGameSeconds(Rules.Duration + FrameSeconds * 3f);
            Assert.That(Planar(Player.Position - start).magnitude, Is.LessThan(1e-3f));
            Assert.That(filter.Requests, Is.GreaterThan(0));
            Bootstrap.Displacement.RemoveFilter(filter);
        }

        /// <summary>D19:暂停时闪避的无敌时间与冷却都冻结。</summary>
        [UnityTest]
        public IEnumerator Dodge_WhilePaused_InvincibilityAndCooldownFreeze()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(Player.Controller.IsDodging, Is.True);

            var pause = Bootstrap.TimeControl.RequestPause("test");
            yield return null;
            var cooldown = Player.Unit.Dodge.Cooldown.Remaining;
            var position = Player.Position;
            yield return WaitFrames(60);
            Assert.That(Player.Unit.IsInvincible, Is.True);
            Assert.That(Player.Unit.Dodge.Cooldown.Remaining, Is.EqualTo(cooldown));
            Assert.That(Player.Position, Is.EqualTo(position));
            pause.Release();
            yield return WaitGameSeconds(Rules.Cooldown + FrameSeconds * 3f);
            Assert.That(Player.Unit.Dodge.Cooldown.IsReady, Is.True);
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
