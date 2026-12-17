using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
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
        private readonly HashSet<Key> _pressedKeys = new HashSet<Key>();

        protected Keyboard Keyboard { get; private set; }

        protected Mouse Mouse { get; private set; }

        protected GameBootstrap Bootstrap { get; private set; }

        protected ShardsInput GameInput => Bootstrap.Input;

        [UnitySetUp]
        public IEnumerator SetUpSimulatedInput()
        {
            _fixture.Setup();
            _pressedKeys.Clear();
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
        protected void Press(ButtonControl button) => SetPressed(button, true);

        protected void Release(ButtonControl button) => SetPressed(button, false);

        private void SetPressed(ButtonControl button, bool pressed)
        {
            if (button is KeyControl key)
            {
                // 键盘按键在状态里一个键占一位。测试夹具的 Press/Release 发的是"增量状态事件",
                // 它会把同一个字节里其他键当时的状态一起带上:同一帧里先松 W 再按 S(两者同字节)时,
                // 第二个事件会把 W 又按回去。所以键盘这里自己记着按下的键,每次发整份键盘状态。
                if (pressed)
                {
                    _pressedKeys.Add(key.keyCode);
                }
                else
                {
                    _pressedKeys.Remove(key.keyCode);
                }

                InputSystem.QueueStateEvent(Keyboard, new KeyboardState(_pressedKeys.ToArray()));
                return;
            }

            if (pressed)
            {
                _fixture.Press(button, queueEventOnly: true);
            }
            else
            {
                _fixture.Release(button, queueEventOnly: true);
            }
        }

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

    /// <summary>
    /// 测试用路线前置:把某个世界的房间类别临时加进第 1 层类别池,退出作用域时原样还原。
    /// WP-02 起默认五层路线的第 1 层只含田园;验证其他世界真实旅程的既有 PlayMode 用例仍走真实
    /// JourneyController 与 RunPlanner,只是显式声明本用例需要的首层类别,不改磁盘上的默认路线数据。
    /// </summary>
    internal static class TestRoute
    {
        public static System.IDisposable WithFirstLayerWorld(ContentDatabase content, string worldId, params string[] viewModes)
        {
            var layer = content?.Run?.FindLayer(1);
            if (layer == null || layer.RoomCategories == null)
            {
                throw new AssertionException("run.json 缺少第 1 层房间类别。");
            }

            var snapshot = layer.RoomCategories.ToList();
            foreach (var mode in viewModes)
            {
                var view = (ViewMode)System.Enum.Parse(typeof(ViewMode), mode, true);
                if (!layer.RoomCategories.Any(c => c != null && c.World == worldId && c.ViewMode == view))
                {
                    layer.RoomCategories.Add(new RoomCategoryDef { World = worldId, ViewMode = view });
                }
            }

            return new Restore(() =>
            {
                layer.RoomCategories.Clear();
                layer.RoomCategories.AddRange(snapshot);
            });
        }

        private sealed class Restore : System.IDisposable
        {
            private readonly System.Action _restore;

            public Restore(System.Action restore)
            {
                _restore = restore;
            }

            public void Dispose() => _restore();
        }
    }
}
