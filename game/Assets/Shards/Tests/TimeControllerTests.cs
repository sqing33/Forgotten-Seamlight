using System.Collections;
using NUnit.Framework;
using Shards.Game.Timing;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>任务 5.5:D19 的时间控制器(带优先级的请求栈:暂停高于顿帧)。</summary>
    public sealed class TimeControllerTests
    {
        private const float HitStopSeconds = 0.05f;

        [UnityTest]
        public IEnumerator HitStopEnding_DoesNotReleasePause()
        {
            yield return TestScenes.LoadMain();
            var time = TestScenes.FindBootstrap().TimeControl;
            Assert.That(Time.timeScale, Is.EqualTo(1f));

            time.RequestHitStop(HitStopSeconds);
            Assert.That(Time.timeScale, Is.EqualTo(TimeController.DefaultHitStopScale));

            var pause = time.RequestPause("test");
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(time.IsHitStopActive, Is.True, "顿帧此时应该还没到期,只是被暂停压住。");

            // 顿帧按不受缩放的时间计时,暂停期间照样到期。
            yield return new WaitForSecondsRealtime(HitStopSeconds * 4f);
            yield return null;

            Assert.That(time.IsHitStopActive, Is.False, "顿帧应该已经结束。");
            Assert.That(time.IsPaused, Is.True);
            Assert.That(Time.timeScale, Is.Zero, "顿帧结束不能解除暂停。");

            pause.Release();
            Assert.That(time.IsPaused, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator ScaledTimers_DoNotAdvanceWhilePaused()
        {
            yield return TestScenes.LoadMain();
            var bootstrap = TestScenes.FindBootstrap();
            var probe = bootstrap.gameObject.AddComponent<TimerProbe>();
            yield return null;
            yield return null;
            Assert.That(probe.Scaled, Is.GreaterThan(0f), "未暂停时受缩放的计时应该在前进。");

            var pause = bootstrap.TimeControl.RequestPause("test");
            yield return null;
            probe.Restart();
            var gameTimeAtPause = Time.time;

            yield return new WaitForSecondsRealtime(0.25f);
            yield return null;

            Assert.That(probe.Frames, Is.GreaterThan(1), "暂停期间帧循环仍在运行。");
            Assert.That(probe.Unscaled, Is.GreaterThan(0.2f), "不受缩放的计时(界面动画用)应该照常前进。");
            Assert.That(probe.Scaled, Is.Zero, "暂停期间受缩放的计时不能前进。");
            Assert.That(Time.time, Is.EqualTo(gameTimeAtPause), "暂停期间游戏时间不能前进。");

            pause.Release();
            probe.Restart();
            yield return null;
            yield return null;
            Assert.That(probe.Scaled, Is.GreaterThan(0f), "解除暂停后受缩放的计时恢复前进。");
        }

        [UnityTest]
        public IEnumerator ExternalWritesToTimeScale_AreOverriddenByTheController()
        {
            yield return TestScenes.LoadMain();
            var time = TestScenes.FindBootstrap().TimeControl;
            var pause = time.RequestPause("test");

            Time.timeScale = 1f;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Time\\.timeScale"));
            yield return null;
            yield return null;

            Assert.That(Time.timeScale, Is.Zero, "时间缩放只归时间控制器管,外部写入会被纠正。");
            pause.Release();
        }

        [Test]
        public void Stack_IsAtNormalSpeedWithoutRequests()
        {
            var stack = new TimeScaleStack();
            Assert.That(stack.CurrentScale, Is.EqualTo(1f));
            Assert.That(stack.Count, Is.Zero);
        }

        [Test]
        public void Stack_PauseOutranksHitStop_RegardlessOfRequestOrder()
        {
            var pauseFirst = new TimeScaleStack();
            pauseFirst.Push(TimeRequestPriority.Pause, 0f, float.PositiveInfinity, "pause");
            pauseFirst.Push(TimeRequestPriority.HitStop, 0.02f, 1f, "hit-stop");
            Assert.That(pauseFirst.CurrentScale, Is.Zero);

            var hitStopFirst = new TimeScaleStack();
            hitStopFirst.Push(TimeRequestPriority.HitStop, 0.02f, 1f, "hit-stop");
            hitStopFirst.Push(TimeRequestPriority.Pause, 0f, float.PositiveInfinity, "pause");
            Assert.That(hitStopFirst.CurrentScale, Is.Zero);
        }

        [Test]
        public void Stack_HitStopExpiresOnUnscaledTime_AndLeavesPauseInPlace()
        {
            var stack = new TimeScaleStack();
            var hitStop = stack.Push(TimeRequestPriority.HitStop, 0.02f, 0.1f, "hit-stop");
            var pause = stack.Push(TimeRequestPriority.Pause, 0f, float.PositiveInfinity, "pause");

            stack.Tick(0.06f);
            Assert.That(hitStop.IsActive, Is.True);
            stack.Tick(0.06f);
            Assert.That(hitStop.IsActive, Is.False);
            Assert.That(stack.CurrentScale, Is.Zero, "顿帧到期后暂停仍然生效。");

            pause.Release();
            Assert.That(stack.CurrentScale, Is.EqualTo(1f));
        }

        [Test]
        public void Stack_ReleasingPauseDuringHitStop_FallsBackToTheHitStopScale()
        {
            var stack = new TimeScaleStack();
            stack.Push(TimeRequestPriority.HitStop, 0.02f, 1f, "hit-stop");
            var pause = stack.Push(TimeRequestPriority.Pause, 0f, float.PositiveInfinity, "pause");

            pause.Release();
            Assert.That(stack.CurrentScale, Is.EqualTo(0.02f));

            stack.Tick(1f);
            Assert.That(stack.CurrentScale, Is.EqualTo(1f));
        }

        [Test]
        public void Stack_StaysPausedUntilEveryPauseRequestIsReleased()
        {
            var stack = new TimeScaleStack();
            var menu = stack.Push(TimeRequestPriority.Pause, 0f, float.PositiveInfinity, "pause-menu");
            var panel = stack.Push(TimeRequestPriority.Pause, 0f, float.PositiveInfinity, "build-panel");

            menu.Release();
            menu.Release();
            Assert.That(stack.CurrentScale, Is.Zero);
            Assert.That(stack.Has(TimeRequestPriority.Pause), Is.True);

            panel.Release();
            Assert.That(stack.CurrentScale, Is.EqualTo(1f));
            Assert.That(stack.Count, Is.Zero);
        }

        [Test]
        public void Stack_OverlappingHitStops_UseTheStrongestUntilEachExpires()
        {
            var stack = new TimeScaleStack();
            stack.Push(TimeRequestPriority.HitStop, 0.2f, 0.3f, "light");
            stack.Push(TimeRequestPriority.HitStop, 0.02f, 0.1f, "heavy");
            Assert.That(stack.CurrentScale, Is.EqualTo(0.02f));

            stack.Tick(0.15f);
            Assert.That(stack.CurrentScale, Is.EqualTo(0.2f));

            stack.Tick(0.2f);
            Assert.That(stack.CurrentScale, Is.EqualTo(1f));
        }

        private sealed class TimerProbe : MonoBehaviour
        {
            public float Scaled { get; private set; }

            public float Unscaled { get; private set; }

            public int Frames { get; private set; }

            public void Restart()
            {
                Scaled = 0f;
                Unscaled = 0f;
                Frames = 0;
            }

            private void Update()
            {
                Scaled += Time.deltaTime;
                Unscaled += Time.unscaledDeltaTime;
                Frames++;
            }
        }
    }
}
