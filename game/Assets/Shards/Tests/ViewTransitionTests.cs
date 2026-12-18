using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Movement;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 7.6:D7 的换档过渡(裂隙遮罩、切换装置、新档位内落位,总长不超过 1.5 秒,期间玩家无敌)
    /// 和"本局首次进入某档位"时的操作提示事件。对应 view-modes 规格"换房间时的视角过渡"。
    /// </summary>
    public sealed class ViewTransitionTests : GameplayTestBase
    {
        /// <summary>view-modes 规格给的上限(秒)。</summary>
        private const float SpecLimitSeconds = 1.5f;

        private ViewModeTransition Transitions => Bootstrap.Transitions;

        private Camera Camera => Bootstrap.MainCamera;

        /// <summary>
        /// view-modes"换房间时的视角过渡"/场景"档位变化时有过渡":从越肩第三人称房间走进 2D 俯视房间,
        /// 镜头在 1.5 秒内过渡到正上方俯视,并显示 2D 俯视的操作提示。
        /// </summary>
        [UnityTest]
        public IEnumerator Transition_FromOverShoulderToTopDown2D_ReachesTheOverheadViewWithinOneAndAHalfSecondsAndRequestsItsControlHint()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            Transitions.BeginRun();
            var hints = new List<ViewModeEntry>();
            Transitions.ControlHintRequested += hints.Add;
            float? completedAt = null;
            Transitions.Completed += _ => completedAt = Time.time;
            float? coverageAtSwitch = null;
            Transitions.Switched += _ => coverageAtSwitch = Transitions.Coverage;
            var roomSwaps = 0;
            ViewModeId? modeDuringRoomSwap = null;

            var startedAt = Time.time;
            Transitions.Begin(ViewModeId.TopDown2D, ArenaContext(), () =>
            {
                roomSwaps++;
                modeDuringRoomSwap = Views.Current.Id;
            });
            Assert.That(Transitions.IsRunning, Is.True);
            Assert.That(Transitions.Phase, Is.EqualTo(ViewTransitionPhase.Cover));
            Assert.That(Transitions.Duration, Is.LessThanOrEqualTo(SpecLimitSeconds));
            Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.OverTheShoulder), "画面盖住之前不换镜头装置。");

            var phases = new List<ViewTransitionPhase>();
            var lastSettle = float.PositiveInfinity;
            var lastCoverage = 0f;
            while (Transitions.IsRunning)
            {
                yield return null;
                Assert.That(Time.time - startedAt, Is.LessThanOrEqualTo(SpecLimitSeconds + 1e-4f), "过渡不能超过 1.5 秒。");
                if (Transitions.IsRunning && (phases.Count == 0 || phases[phases.Count - 1] != Transitions.Phase))
                {
                    phases.Add(Transitions.Phase);
                }

                if (Transitions.Phase == ViewTransitionPhase.Cover)
                {
                    // 遮罩合拢期间还是原来的档位、原来的透视镜头。
                    Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.OverTheShoulder));
                    Assert.That(Camera.orthographic, Is.False);
                    Assert.That(Transitions.Coverage, Is.GreaterThanOrEqualTo(lastCoverage));
                    lastCoverage = Transitions.Coverage;
                }
                else if (Transitions.IsRunning)
                {
                    // 切换之后直接就是新档位自己的投影:没有透视与正交之间的中间态,只在正交内部推近。
                    Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.TopDown2D));
                    Assert.That(Camera.orthographic, Is.True);
                    Assert.That(Vector3.Angle(Camera.transform.forward, Vector3.down), Is.LessThan(0.01f));
                    Assert.That(Views.EntrySettle, Is.LessThanOrEqualTo(lastSettle), "落位量只减不增。");
                    lastSettle = Views.EntrySettle;
                }
            }

            Assert.That(phases, Is.EqualTo(new[] { ViewTransitionPhase.Cover, ViewTransitionPhase.Hold, ViewTransitionPhase.Settle }).Or.EqualTo(new[] { ViewTransitionPhase.Cover, ViewTransitionPhase.Settle }));
            Assert.That(completedAt.HasValue, Is.True);
            var took = completedAt.Value - startedAt;
            Debug.Log($"[Shards][Test] 越肩 → 2D 俯视的换档过渡用时 {took:F3} 秒(配置 {Transitions.Duration:F3} 秒,上限 {SpecLimitSeconds} 秒)。");
            Assert.That(took, Is.LessThanOrEqualTo(SpecLimitSeconds), "整段过渡不超过 1.5 秒。");
            Assert.That(took, Is.EqualTo(Transitions.Duration).Within(FrameSeconds * 2f), "过渡按配置的时长走完。");

            // 画面是在完全盖住之后才切换的,切换房间的回调也在那时、换装置之前调用一次。
            Assert.That(coverageAtSwitch, Is.EqualTo(1f));
            Assert.That(roomSwaps, Is.EqualTo(1));
            Assert.That(modeDuringRoomSwap, Is.EqualTo(ViewModeId.OverTheShoulder));

            // 结束时:正上方的正交俯视,落位完成,遮罩揭开。
            Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.TopDown2D));
            Assert.That(Camera.orthographic, Is.True);
            Assert.That(Camera.orthographicSize, Is.EqualTo(Bootstrap.Tuning.Views.TopDown2D.OrthographicSize).Within(1e-4f));
            Assert.That(Views.EntrySettle, Is.Zero);
            Assert.That(Transitions.Coverage, Is.Zero);
            Assert.That(Bootstrap.Displacement.AllowsVerticalMotion, Is.False, "活动空间也换成了 2D 俯视的平面。");

            // 显示 2D 俯视的操作提示:事件带着新档位,提示文本在文本表里。
            Assert.That(hints, Has.Count.EqualTo(1));
            Assert.That(hints[0].Profile.Id, Is.EqualTo(ViewModeId.TopDown2D));
            Assert.That(hints[0].Previous.Id, Is.EqualTo(ViewModeId.OverTheShoulder));
            Assert.That(hints[0].ModeChanged, Is.True);
            Assert.That(hints[0].FirstTimeThisRun, Is.True, "这一局第一次进入 2D 俯视。");
            Assert.That(Combat.Localization.Contains(hints[0].Profile.HintKey), Is.True);
        }

        /// <summary>
        /// view-modes"换房间时的视角过渡"/场景"过渡期间不受伤":镜头过渡尚未结束时,敌人不行动,玩家不会受到伤害。
        /// 敌人还没有实现,这里验证的是房间流程用来压住敌人的那个钩子,以及过渡每个阶段里玩家都无敌。
        /// </summary>
        [UnityTest]
        public IEnumerator Transition_UntilItEnds_ThePlayerTakesNoDamageAndEnemyActivationIsHeld()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            var enemy = CreateEnemyUnit();
            var fullHealth = Player.Health;
            float? enemiesReleasedAt = null;
            float? completedAt = null;
            Transitions.Completed += _ => completedAt = Time.time;

            Transitions.Begin(ViewModeId.FirstPerson, ArenaContext());
            Transitions.WhenFinished(() => enemiesReleasedAt = Time.time);
            Assert.That(enemiesReleasedAt.HasValue, Is.False, "过渡进行中,敌人的激活被压住。");

            var struckIn = new HashSet<ViewTransitionPhase>();
            while (Transitions.IsRunning)
            {
                Assert.That(Player.Unit.Invincibility.Has(InvincibilitySources.Transition), Is.True);
                var hit = Strike(enemy, Player.Unit, 25f);
                Assert.That(hit.Outcome, Is.EqualTo(HitOutcome.PassedThrough), $"过渡的 {Transitions.Phase} 阶段玩家应该无敌。");
                Assert.That(Player.Health, Is.EqualTo(fullHealth));
                Assert.That(enemiesReleasedAt.HasValue, Is.False, "过渡结束之前敌人不得开始行动。");
                struckIn.Add(Transitions.Phase);
                yield return null;
            }

            Assert.That(struckIn, Is.EquivalentTo(new[] { ViewTransitionPhase.Cover, ViewTransitionPhase.Hold, ViewTransitionPhase.Settle }), "三个阶段都验证到了。");

            // 过渡一结束:敌人放行,无敌撤销,此后的攻击照常造成伤害。
            Assert.That(enemiesReleasedAt, Is.EqualTo(completedAt));
            Assert.That(Player.Unit.IsInvincible, Is.False);
            Assert.That(Strike(enemy, Player.Unit, 25f).Outcome, Is.EqualTo(HitOutcome.Damaged));
            Assert.That(Player.Health, Is.EqualTo(fullHealth - 25f));

            // 没有过渡在进行时,钩子立刻放行。
            var immediate = false;
            Transitions.WhenFinished(() => immediate = true);
            Assert.That(immediate, Is.True);
        }

        /// <summary>
        /// 任务 7.6:"本局首次进入某档位"的操作提示事件——首次进入带标记,再次进入不带;
        /// 档位没变的房间不要求提示;新的一局重新算起。
        /// </summary>
        [UnityTest]
        public IEnumerator Transition_ControlHint_MarksTheFirstEntryOfEachModeOncePerRun()
        {
            SpawnPlayer(Views);
            yield return null;
            Transitions.BeginRun();
            var hints = new List<ViewModeEntry>();
            Transitions.ControlHintRequested += hints.Add;

            yield return RunTransition(ViewModeId.OverTheShoulder);
            Assert.That(hints, Has.Count.EqualTo(1), "一局里第一次进入档位。");
            Assert.That(hints[0].Previous, Is.Null);
            Assert.That(hints[0].FirstTimeThisRun, Is.True);

            yield return RunTransition(ViewModeId.FirstPerson);
            Assert.That(hints, Has.Count.EqualTo(2));
            Assert.That(hints[1].Profile.Id, Is.EqualTo(ViewModeId.FirstPerson));
            Assert.That(hints[1].FirstTimeThisRun, Is.True);

            yield return RunTransition(ViewModeId.OverTheShoulder);
            Assert.That(hints, Has.Count.EqualTo(3), "档位变了就要提示。");
            Assert.That(hints[2].FirstTimeThisRun, Is.False, "这一局已经进过越肩第三人称。");

            // 下一个房间还是同一个档位:过渡照常进行(房间在换),但不需要操作提示。
            var entered = new List<ViewModeEntry>();
            Transitions.Switched += entered.Add;
            yield return RunTransition(ViewModeId.OverTheShoulder);
            Assert.That(entered, Has.Count.EqualTo(1));
            Assert.That(entered[0].ModeChanged, Is.False);
            Assert.That(hints, Has.Count.EqualTo(3));
            Assert.That(Transitions.ModesSeenThisRun, Is.EquivalentTo(new[] { ViewModeId.OverTheShoulder, ViewModeId.FirstPerson }));

            // 新的一局:首次标记重新算起。
            Transitions.BeginRun();
            yield return RunTransition(ViewModeId.FirstPerson);
            Assert.That(hints, Has.Count.EqualTo(4));
            Assert.That(hints[3].FirstTimeThisRun, Is.True);
        }

        /// <summary>D7:每个档位的落位都在它自己的投影方式内完成,结束时镜头参数回到配置值。</summary>
        [UnityTest]
        public IEnumerator Transition_Settle_HappensInsideEachModesOwnProjection()
        {
            SpawnPlayer(Views);
            yield return null;
            var config = Bootstrap.Tuning.Views;

            foreach (var profile in ViewModeCatalog.Available.ToArray())
            {
                bool? projection = null;
                float? settleAtSwitch = null;
                Action<ViewModeEntry> onSwitched = _ =>
                {
                    projection = Camera.orthographic;
                    settleAtSwitch = Views.EntrySettle;
                };
                Transitions.Switched += onSwitched;
                Transitions.Begin(profile, ArenaContext());
                var sawSettling = false;
                while (Transitions.IsRunning)
                {
                    yield return null;
                    if (projection.HasValue)
                    {
                        Assert.That(Camera.orthographic, Is.EqualTo(projection.Value), $"{profile.Id}:落位期间投影方式不变。");
                        sawSettling |= Views.EntrySettle > 0f && Views.EntrySettle < 1f;
                    }
                }

                Transitions.Switched -= onSwitched;
                Assert.That(settleAtSwitch, Is.EqualTo(1f), $"{profile.Id}:揭开画面时从最远处开始。");
                Assert.That(sawSettling, Is.True, $"{profile.Id}:镜头应该有一段推近。");
                Assert.That(Views.EntrySettle, Is.Zero);
                Assert.That(Views.Current, Is.SameAs(profile));
            }

            // 各装置落位结束后的镜头参数就是配置值。
            yield return RunTransition(ViewModeId.FirstPerson);
            Assert.That(Camera.fieldOfView, Is.EqualTo(config.FirstPerson.FieldOfView).Within(1e-3f));
            yield return RunTransition(ViewModeId.TopDown2D);
            Assert.That(Camera.orthographicSize, Is.EqualTo(config.TopDown2D.OrthographicSize).Within(1e-4f));
            yield return RunTransition(ViewModeId.OverTheShoulder);
            Assert.That(((OverShoulderRig)Views.Rig).Follow.CameraDistance, Is.EqualTo(config.OverShoulder.CameraDistance).Within(1e-4f));
            yield return RunTransition(ViewModeId.TopDown3D);
            Assert.That(Camera.orthographic, Is.False);
            Assert.That(Camera.fieldOfView, Is.EqualTo(config.TopDown3D.FieldOfView).Within(1e-3f));
            yield return RunTransition(ViewModeId.SideScroll25D);
            Assert.That(Camera.orthographic, Is.False);
            Assert.That(Camera.fieldOfView, Is.EqualTo(config.SideScroll25D.FieldOfView).Within(1e-3f));
            yield return RunTransition(ViewModeId.SideScroll2D);
            Assert.That(Camera.orthographic, Is.True);
            Assert.That(Camera.orthographicSize, Is.EqualTo(config.SideScroll2D.OrthographicSize).Within(1e-4f));
        }

        /// <summary>view-modes"换房间时的视角过渡":上限是硬约束——配置的三段加起来超过 1.5 秒时按比例压缩。</summary>
        [UnityTest]
        public IEnumerator Transition_ConfiguredLongerThanTheLimit_IsCompressedToOneAndAHalfSeconds()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            var config = Bootstrap.Tuning.Views.Transition;
            Assert.That(config.MaxTotalSeconds, Is.EqualTo(SpecLimitSeconds), "配置里的上限就是规格的 1.5 秒。");
            Assert.That(config.CoverSeconds + config.HoldSeconds + config.SettleSeconds, Is.LessThanOrEqualTo(SpecLimitSeconds), "默认配置本身不超过上限。");
            config.CoverSeconds = 1f;
            config.HoldSeconds = 0.5f;
            config.SettleSeconds = 1.5f;

            float? completedAt = null;
            Transitions.Completed += _ => completedAt = Time.time;
            var startedAt = Time.time;
            Transitions.Begin(ViewModeId.TopDown2D, ArenaContext());
            Assert.That(Transitions.Duration, Is.EqualTo(SpecLimitSeconds).Within(1e-4f));
            while (Transitions.IsRunning)
            {
                yield return null;
                Assert.That(Time.time - startedAt, Is.LessThanOrEqualTo(SpecLimitSeconds + 1e-4f));
            }

            var took = completedAt.Value - startedAt;
            Assert.That(took, Is.LessThanOrEqualTo(SpecLimitSeconds));
            Assert.That(took, Is.GreaterThan(SpecLimitSeconds - FrameSeconds * 2f));
            Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.TopDown2D));
        }

        /// <summary>D19:过渡走游戏时间——暂停时它停住,玩家的无敌标记一直保留到过渡真正结束。</summary>
        [UnityTest]
        public IEnumerator Transition_WhilePaused_FreezesAndKeepsThePlayerInvincible()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            Transitions.Begin(ViewModeId.FirstPerson, ArenaContext());
            yield return WaitFrames(5);

            var pause = Bootstrap.TimeControl.RequestPause("test");
            yield return null;
            var elapsed = Transitions.Elapsed;
            var phase = Transitions.Phase;
            yield return WaitFrames(120);
            Assert.That(Transitions.IsRunning, Is.True);
            Assert.That(Transitions.Elapsed, Is.EqualTo(elapsed));
            Assert.That(Transitions.Phase, Is.EqualTo(phase));
            Assert.That(Player.Unit.IsInvincible, Is.True);

            pause.Release();
            yield return WaitGameSeconds(SpecLimitSeconds);
            Assert.That(Transitions.IsRunning, Is.False);
            Assert.That(Player.Unit.IsInvincible, Is.False);
        }

        /// <summary>过渡不能重入;只有声明、没有实现的档案进不去,当前档位保持不变。</summary>
        [UnityTest]
        public IEnumerator Transition_RejectsReentryAndUnimplementedModes()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            // WP-06 后六个正式档位都带实现;这里用一个只有声明、三个部件全空的档案验证拒绝路径。
            var unimplemented = new ViewModeProfile(
                ViewModeId.SideScroll2D, "viewmode.test_unimplemented",
                CameraKind.SideOrthographic, MovementSpaceKind.VerticalPlane, AimKind.PointerOnScreen);
            Assert.Throws<NotSupportedException>(() => Transitions.Begin(unimplemented, ArenaContext()));
            Assert.That(Transitions.IsRunning, Is.False);
            Assert.That(Player.Unit.IsInvincible, Is.False);
            Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.OverTheShoulder));

            Transitions.Begin(ViewModeId.TopDown2D, ArenaContext());
            Assert.Throws<InvalidOperationException>(() => Transitions.Begin(ViewModeId.FirstPerson, ArenaContext()));
            yield return WaitGameSeconds(SpecLimitSeconds);
            Assert.That(Views.Current.Id, Is.EqualTo(ViewModeId.TopDown2D));
        }

        /// <summary>
        /// 任务 3.9 / WP-06:六档有向过渡覆盖——从每一个档位进入每一个档位(含同档重复进入),
        /// 镜头都在上限内切到目标档案,投影、活动空间与切换前的档位信息都对得上;档位变化时请求新档位提示。
        /// 这里把三段时长压短以在合理时间内走完 36 条有向边,时长上限仍按配置的 1.5 秒校验。
        /// </summary>
        [UnityTest]
        public IEnumerator Transitions_EveryDirectedModePair_ReachesTheTargetModeWithinTheLimit()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder);
            Transitions.BeginRun();
            var config = Bootstrap.Tuning.Views.Transition;
            var coverSeconds = config.CoverSeconds;
            var holdSeconds = config.HoldSeconds;
            var settleSeconds = config.SettleSeconds;
            config.CoverSeconds = 0.05f;
            config.HoldSeconds = 0f;
            config.SettleSeconds = 0.05f;
            try
            {

            var modes = ViewModeCatalog.All.Select(profile => profile.Id).ToArray();
            Assert.That(modes, Has.Length.EqualTo(6));
            var hints = new List<ViewModeEntry>();
            Transitions.ControlHintRequested += hints.Add;

            foreach (var from in modes)
            {
                foreach (var to in modes)
                {
                    Views.Enter(from, ArenaContext());
                    yield return WaitFrames(2);
                    Assert.That(Views.Current.Id, Is.EqualTo(from), "前提:已直接进入出发档位。");

                    ViewModeEntry? switched = null;
                    Action<ViewModeEntry> onSwitched = entry => switched = entry;
                    Transitions.Switched += onSwitched;
                    var hintsBefore = hints.Count;
                    var startedAt = Time.time;
                    Transitions.Begin(to, ArenaContext());
                    Assert.That(Transitions.Duration, Is.LessThanOrEqualTo(SpecLimitSeconds));
                    while (Transitions.IsRunning)
                    {
                        Assert.That(Time.time - startedAt, Is.LessThanOrEqualTo(SpecLimitSeconds + 1e-3f));
                        yield return null;
                    }

                    Transitions.Switched -= onSwitched;

                    Assert.That(switched.HasValue, Is.True, $"{from} → {to}:应该触发切换。");
                    Assert.That(switched.Value.Profile.Id, Is.EqualTo(to), $"{from} → {to}:切到目标档位。");
                    Assert.That(switched.Value.Previous?.Id, Is.EqualTo(from), $"{from} → {to}:记录上一个档位。");
                    Assert.That(switched.Value.ModeChanged, Is.EqualTo(from != to));
                    Assert.That(Views.Current.Id, Is.EqualTo(to));
                    Assert.That(Views.EntrySettle, Is.Zero);
                    Assert.That(Transitions.Coverage, Is.Zero);

                    var orthographic = to == ViewModeId.TopDown2D || to == ViewModeId.SideScroll2D;
                    Assert.That(Camera.orthographic, Is.EqualTo(orthographic), $"{from} → {to}:投影方式。");
                    var profile = ViewModeCatalog.Get(to);
                    switch (profile.Space)
                    {
                        case MovementSpaceKind.HorizontalPlane:
                            Assert.That(Bootstrap.Displacement.Space, Is.InstanceOf<PlanarMovementSpace>(), $"{from} → {to}");
                            break;
                        case MovementSpaceKind.VerticalPlane:
                            Assert.That(Bootstrap.Displacement.Space, Is.InstanceOf<VerticalPlaneMovementSpace>(), $"{from} → {to}");
                            break;
                        case MovementSpaceKind.DepthBand:
                            Assert.That(Bootstrap.Displacement.Space, Is.InstanceOf<DepthBandMovementSpace>(), $"{from} → {to}");
                            break;
                        default:
                            Assert.That(Bootstrap.Displacement.Space, Is.SameAs(FreeMovementSpace.Instance), $"{from} → {to}");
                            break;
                    }

                    var expectedHints = hintsBefore + (from != to ? 1 : 0);
                    Assert.That(hints.Count, Is.EqualTo(expectedHints), $"{from} → {to}:只有档位变化时请求操作提示。");
                }
            }

            Debug.Log($"[Shards][Test] 六档有向过渡矩阵覆盖 {modes.Length * modes.Length} 条边。");
            }
            finally
            {
                config.CoverSeconds = coverSeconds;
                config.HoldSeconds = holdSeconds;
                config.SettleSeconds = settleSeconds;
            }

            Assert.That(config.CoverSeconds, Is.EqualTo(coverSeconds), "用例结束后应还原过渡配置,避免影响同夹具里的其他用例。");
            Assert.That(config.HoldSeconds, Is.EqualTo(holdSeconds));
            Assert.That(config.SettleSeconds, Is.EqualTo(settleSeconds));
        }

        /// <summary>档位名称与可用档位的操作提示都有简体中文文本。</summary>
        [UnityTest]
        public IEnumerator ViewModes_NameAndControlHintKeys_ExistInTheLocalizationTable()
        {
            yield return null;
            foreach (var profile in ViewModeCatalog.All)
            {
                Assert.That(Combat.Localization.Contains(profile.NameKey), Is.True, $"文本表里缺少 {profile.NameKey}。");
                if (profile.IsImplemented)
                {
                    Assert.That(Combat.Localization.Contains(profile.HintKey), Is.True, $"文本表里缺少 {profile.HintKey}。");
                }
            }
        }

        private IEnumerator RunTransition(ViewModeId mode)
        {
            var startedAt = Time.time;
            Transitions.Begin(mode, ArenaContext());
            while (Transitions.IsRunning)
            {
                yield return null;
            }

            Assert.That(Time.time - startedAt, Is.LessThanOrEqualTo(SpecLimitSeconds));
        }
    }
}
