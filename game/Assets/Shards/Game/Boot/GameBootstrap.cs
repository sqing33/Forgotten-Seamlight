using Shards.Game.Config;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Interaction;
using Shards.Game.Movement;
using Shards.Game.Screenshots;
using Shards.Game.Settings;
using Shards.Game.Timing;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 启动对象:<c>Main.unity</c> 里唯一的物体(design.md D2)。
    /// 它在运行时用代码创建其余的一切,并持有全局服务:时间控制器、流程状态机、主镜头、
    /// 输入、调节数值、位移入口、可交互物登记表、设置、视角档位和鼠标状态。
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

        /// <summary>玩家设置在内存里的当前值。持久化与设置界面是任务 12.10,届时接到这个对象上。</summary>
        public GameSettings Settings { get; private set; }

        /// <summary>视角档位的切换与运转(design.md D6);同时是战斗代码读移动基与瞄准结果的地方。</summary>
        public ViewModeController Views { get; private set; }

        /// <summary>鼠标的锁定与瞄准指示(design.md D18)。</summary>
        public CursorController Pointer { get; private set; }

        private void Awake()
        {
            Options = LaunchOptions.FromCommandLine();
            TimeControl = new TimeController();
            Tuning = new GameTuning();
            Input = ShardsInput.Load();
            Displacement = new DisplacementEntry();
            Interactions = new InteractionRegistry();
            Settings = new GameSettings(Tuning.Settings);
            MainCamera = CreateMainCamera();
            Views = CreateViews();
            Pointer = new CursorController();
            Input.ModeChanged += OnInputModeChanged;
            Views.ModeChanged += OnViewModeChanged;
            RefreshPointer();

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

            if (Views != null)
            {
                Views.ModeChanged -= OnViewModeChanged;
            }

            if (Input != null)
            {
                Input.ModeChanged -= OnInputModeChanged;
                Input.Dispose();
            }

            // 退出时把鼠标还给系统。
            Pointer?.Apply(InputMode.Ui, null);
            TimeControl?.Dispose();
        }

        private static void LogStateChange(FlowStateId previous, FlowStateId current)
        {
            // tools/unity.ps1 的 smoke 子命令靠这一行判断构建产物是否到达主菜单状态。
            Debug.Log($"[Shards] Flow: {previous} -> {current}");
        }

        private void OnInputModeChanged(InputMode mode) => RefreshPointer();

        private void OnViewModeChanged(ViewModeProfile profile) => RefreshPointer();

        /// <summary>暂停类界面打开时释放鼠标;回到战斗时按当前档位的瞄准方式决定是否锁定(design.md D18)。</summary>
        private void RefreshPointer() => Pointer.Apply(Input.Mode, Views.PointerMode);

        private ViewModeController CreateViews()
        {
            var viewsObject = new GameObject("View Modes");
            viewsObject.transform.SetParent(transform, false);
            var views = viewsObject.AddComponent<ViewModeController>();
            views.Initialize(MainCamera, Input, Settings, Tuning.Views, Displacement);
            return views;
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
