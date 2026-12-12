using Shards.Game.Config;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Interaction;
using Shards.Game.Movement;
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

        /// <summary>输入动作的运行时实例(design.md D18)。启动时处于界面模式,进入战斗时由流程切到战斗模式。</summary>
        public ShardsInput Input { get; private set; }

        /// <summary>调节数值的根;逻辑里的数值都从这里读。</summary>
        public GameTuning Tuning { get; private set; }

        /// <summary>统一的位移入口(design.md D6):角色、敌人、投射物的位移都从这里过。</summary>
        public DisplacementEntry Displacement { get; private set; }

        /// <summary>场上可交互物的登记表(奖励、门、恢复点等)。</summary>
        public InteractionRegistry Interactions { get; private set; }

        public Camera MainCamera { get; private set; }

        private void Awake()
        {
            Options = LaunchOptions.FromCommandLine();
            TimeControl = new TimeController();
            Tuning = new GameTuning();
            Input = ShardsInput.Load();
            Displacement = new DisplacementEntry();
            Interactions = new InteractionRegistry();
            MainCamera = CreateMainCamera();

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

            Input?.Dispose();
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
