using Shards.Game.Flow;
using Shards.Game.Rendering;
using Shards.Game.Screenshots;
using Shards.Game.Timing;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 启动对象:<c>Main.unity</c> 里唯一的物体(design.md D2)。
    /// 它在运行时用代码创建其余的一切,并持有全局服务:时间控制器、流程状态机、主镜头。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10000)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        private static readonly Color BlankBackground = new Color(0.07f, 0.08f, 0.10f);

        public LaunchOptions Options { get; private set; }

        public TimeController TimeControl { get; private set; }

        public FlowStateMachine Flow { get; private set; }

        public Camera MainCamera { get; private set; }

        /// <summary>渲染服务:可读性元素的材质(D16 全局色表)与当前世界的风格档案。</summary>
        public RenderingServices Rendering { get; private set; }

        private void Awake()
        {
            Options = LaunchOptions.FromCommandLine();
            TimeControl = new TimeController();
            MainCamera = CreateMainCamera();
            Rendering = gameObject.AddComponent<RenderingServices>();

            Flow = GameFlow.CreateMachine();
            Flow.StateChanged += LogStateChange;
            Flow.Start(FlowStateId.MainMenu);

            if (Options.IsScreenshotRun)
            {
                gameObject.AddComponent<ScreenshotRunner>().Begin(this);
            }
        }

        private void Update()
        {
            TimeControl.Tick(Time.unscaledDeltaTime);
            Flow.Tick(Time.deltaTime);
        }

        private void OnDestroy()
        {
            if (Flow != null)
            {
                Flow.Stop();
                Flow.StateChanged -= LogStateChange;
            }

            TimeControl?.Dispose();
        }

        private static void LogStateChange(FlowStateId previous, FlowStateId current)
        {
            // tools/unity.ps1 的 smoke 子命令靠这一行判断构建产物是否到达主菜单状态。
            Debug.Log($"[Shards] Flow: {previous} -> {current}");
        }

        private Camera CreateMainCamera()
        {
            // 镜头装置(D6)以后接管这台镜头的位置与投影;这里只保证任何时候都有一台镜头在清屏。
            var cameraObject = new GameObject("Main Camera");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.tag = "MainCamera";
            var mainCamera = cameraObject.AddComponent<Camera>();
            mainCamera.clearFlags = CameraClearFlags.SolidColor;
            mainCamera.backgroundColor = BlankBackground;
            cameraObject.AddComponent<AudioListener>();
            return mainCamera;
        }
    }
}
