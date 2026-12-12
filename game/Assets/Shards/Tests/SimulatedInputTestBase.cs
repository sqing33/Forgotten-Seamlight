using System.Collections;
using NUnit.Framework;
using Shards.Game.Boot;
using Shards.Game.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 需要模拟输入的 PlayMode 测试的公共底座:
    /// 先把输入系统换成测试专用的隔离状态(Input System 的 <see cref="InputTestFixture"/>),
    /// 加上虚拟键盘和鼠标,再加载 <c>Main.unity</c>,这样启动对象建立的输入动作绑定到的是虚拟设备,
    /// 开发机上真实的键鼠不会干扰测试。
    /// </summary>
    /// <remarks>
    /// 测试期间用固定的帧间隔(<see cref="FrameSeconds"/>):游戏时间按帧数前进,与机器快慢无关,
    /// 测量距离和时长的断言因此可重复。
    /// </remarks>
    public abstract class SimulatedInputTestBase
    {
        public const float FrameSeconds = 1f / 60f;

        private readonly InputTestFixture _fixture = new InputTestFixture();

        protected Keyboard Keyboard { get; private set; }

        protected Mouse Mouse { get; private set; }

        protected GameBootstrap Bootstrap { get; private set; }

        protected ShardsInput GameInput => Bootstrap.Input;

        [UnitySetUp]
        public IEnumerator SetUpSimulatedInput()
        {
            _fixture.Setup();
            Keyboard = InputSystem.AddDevice<Keyboard>();
            Mouse = InputSystem.AddDevice<Mouse>();
            Time.captureDeltaTime = FrameSeconds;

            yield return TestScenes.LoadMain();
            Bootstrap = TestScenes.FindBootstrap();
            Assert.That(Bootstrap, Is.Not.Null, "Main.unity 里没有启动对象。");
            yield return OnSceneReady();
        }

        [UnityTearDown]
        public IEnumerator TearDownSimulatedInput()
        {
            // 先销毁场景里的东西再还原输入系统:输入动作是在隔离状态里建立的,不能活到还原之后。
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                Object.Destroy(root);
            }

            yield return null;
            Time.captureDeltaTime = 0f;
            _fixture.TearDown();
        }

        /// <summary>场景加载完、启动对象就绪之后的额外准备。</summary>
        protected virtual IEnumerator OnSceneReady()
        {
            yield break;
        }

        /// <summary>按下一个键或鼠标键;下一帧的输入更新里生效。</summary>
        protected void Press(ButtonControl button) => _fixture.Press(button, queueEventOnly: true);

        protected void Release(ButtonControl button) => _fixture.Release(button, queueEventOnly: true);

        /// <summary>设置一个控件的值(鼠标位移、滚轮、位置等);下一帧的输入更新里生效。</summary>
        protected void Set<TValue>(InputControl<TValue> control, TValue value)
            where TValue : struct
        {
            _fixture.Set(control, value, queueEventOnly: true);
        }

        /// <summary>按下、等一帧、松开、再等一帧。</summary>
        protected IEnumerator Tap(ButtonControl button)
        {
            Press(button);
            yield return null;
            Release(button);
            yield return null;
        }

        protected static IEnumerator WaitFrames(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                yield return null;
            }
        }

        /// <summary>等待一段游戏时间(受时间缩放影响)。</summary>
        protected static IEnumerator WaitGameSeconds(float seconds)
        {
            var until = Time.time + seconds;
            while (Time.time < until)
            {
                yield return null;
            }
        }
    }
}
