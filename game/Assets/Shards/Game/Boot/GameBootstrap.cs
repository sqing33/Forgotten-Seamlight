using System;
using System.Globalization;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Game.Audio;
using Shards.Game.Combat;
using Shards.Game.Config;
using Shards.Game.Enemies;
using Shards.Game.Flow;
using Shards.Game.Input;
using Shards.Game.Interaction;
using Shards.Game.Movement;
using Shards.Game.Projectiles;
using Shards.Game.Rendering;
using Shards.Game.Screenshots;
using Shards.Game.Settings;
using Shards.Game.Timing;
using Shards.Game.UI;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 启动对象:<c>Main.unity</c> 里唯一的物体(design.md D2)。
    /// 它在运行时用代码创建其余的一切,并持有全局服务:时间控制器、流程状态机、主镜头、
    /// 输入、调节数值、内容数据与战斗环境、位移入口、可交互物登记表、设置、视角档位和鼠标状态。
    /// </summary>
    /// <remarks>
    /// 启动的第一件事是读取并校验内容数据表(design.md D4)。校验不通过时把全部问题写进日志并结束进程,
    /// 其余的东西一样都不创建。
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10000)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        /// <summary>内容数据校验不通过时进程的退出码。</summary>
        public const int StartupFailureExitCode = 3;

        private static readonly Color BlankBackground = new Color(0.07f, 0.08f, 0.10f);

        /// <summary>
        /// 内容数据表的目录;留空时用命令行的 <see cref="LaunchOptions.DataDirectoryArgument"/>,再没有就用
        /// <see cref="GameContent.DefaultDataDirectory"/>。要在启动对象激活之前设置。
        /// </summary>
        public string DataDirectoryOverride { get; set; }

        /// <summary>
        /// 用户数据目录(设置文件所在的位置);留空时按 <see cref="SettingsService.ResolveUserDataDirectory"/> 的次序决定。
        /// 要在启动对象激活之前设置。
        /// </summary>
        public string UserDataDirectoryOverride { get; set; }

        /// <summary>把显示设置落到窗口上的实现;留空时用缺省实现。测试里换成记录调用的假实现。要在启动对象激活之前设置。</summary>
        public IDisplayDriver DisplayDriverOverride { get; set; }

        /// <summary>启动失败时是否结束进程。测试里关掉它,只检查失败本身。</summary>
        public bool QuitOnStartupFailure { get; set; } = true;

        /// <summary>启动失败的原因(内容数据校验的全部问题);启动成功时为空。</summary>
        public string StartupError { get; private set; }

        public bool StartupFailed => StartupError != null;

        public LaunchOptions Options { get; private set; }

        public TimeController TimeControl { get; private set; }

        public FlowStateMachine Flow { get; private set; }

        /// <summary>输入动作的运行时实例(design.md D18)。启动时处于界面模式,进入战斗时由流程切到战斗模式。</summary>
        public ShardsInput Input { get; private set; }

        /// <summary>调节数值的根;逻辑里的数值都从这里读。</summary>
        public GameTuning Tuning { get; private set; }

        /// <summary>
        /// 游戏层与规则核心之间的桥(design.md D3):内容数据、战斗环境、场景里的战斗单位,以及每帧推进规则状态的驱动。
        /// </summary>
        public CombatWorld Combat { get; private set; }

        /// <summary>判定调试显示(design.md D8):画出判定形状和阶段条,可以开关。</summary>
        public AttackDebugOverlay AttackDebug { get; private set; }

        /// <summary>
        /// 对象池化的投射物系统(design.md D8):响应规则核心的生成投射物与范围效果请求;敌人的投射物直接调用它发射;
        /// 清房时用它清除场上的投射物。
        /// </summary>
        public ProjectileSystem Projectiles { get; private set; }

        /// <summary>统一的位移入口(design.md D6):角色、敌人、投射物的位移都从这里过。</summary>
        public DisplacementEntry Displacement { get; private set; }

        /// <summary>场上可交互物的登记表(奖励、门、恢复点等)。</summary>
        public InteractionRegistry Interactions { get; private set; }

        public Camera MainCamera { get; private set; }

        /// <summary>
        /// 房间模板的来源(design.md D12):房间流程按 <c>RoomPlan</c> 里的模板 id 从这里取模板,再调用它的 <c>Build</c>。
        /// </summary>
        public Rooms.IRoomTemplateSource RoomTemplates { get; private set; }
        public Rooms.PlanLayouts Layouts { get; private set; }

        /// <summary>渲染服务:可读性元素的材质(D16 全局色表)与当前世界的风格档案。</summary>
        public RenderingServices Rendering { get; private set; }

        /// <summary>
        /// 一个房间的敌人调度器(任务 9.3–9.5,design.md D11):持有预警系统与出手令牌。
        /// 它挂在启动对象下面,由 <see cref="CombatWorld"/> 按受缩放的游戏时间推进,所以暂停时敌人与预警一起停住。
        /// 出怪与清房由房间流程按编组调用(任务 10.5),这里不含任何房间判断。
        /// </summary>
        public EnemyCombatDirector Enemies { get; private set; }

        /// <summary>玩家设置在内存里的当前值;启动时由 <see cref="SettingsService"/> 从设置文件读入,改动后自动存盘。</summary>
        public GameSettings Settings { get; private set; }

        /// <summary>设置的存取与显示设置的落地(design.md D20)。</summary>
        public SettingsService SettingsService { get; private set; }

        /// <summary>音频服务(design.md D20):音乐与音效按类别乘以总音量,音量跟着 <see cref="Settings"/> 变。</summary>
        public AudioService Audio { get; private set; }

        /// <summary>视角档位的切换与运转(design.md D6);同时是战斗代码读移动基与瞄准结果的地方。</summary>
        public ViewModeController Views { get; private set; }

        /// <summary>换房间时的视角过渡(design.md D7):房间流程通过它进入新房间的档位。</summary>
        public ViewModeTransition Transitions { get; private set; }

        /// <summary>鼠标的锁定与瞄准指示(design.md D18)。</summary>
        public CursorController Pointer { get; private set; }

        /// <summary>本地化查表(design.md D20):界面上的每一段文字都从这里取。</summary>
        public Localizer Localizer { get; private set; }

        /// <summary>界面服务(design.md D17):UI Toolkit 面板、图层、模态界面栈与本地化绑定。</summary>
        public UiRoot Ui { get; private set; }

        public JourneyController Journey { get; private set; }
        private ContentLoadResult _content, _crossing;
        internal bool CrossingAvailable => _crossing != null;
        internal ContentDatabase CrossingContent => _crossing?.Database;

        /// <summary>主内容库;专属内容注入(如彩色玻璃)与只读查询都走这里。</summary>
        internal ContentDatabase ContentDatabase => _content?.Database;

        private void Awake()
        {
            Options = LaunchOptions.FromCommandLine();
            Shards.Core.Run.RunState.GlassRoomsEnabled = Options.GlassRoute;

            // 先读内容数据:校验不通过就什么都不创建(design.md D4)。
            ContentLoadResult content;
            var dataDirectory = DataDirectoryOverride ?? Options.DataDirectory ?? GameContent.DefaultDataDirectory;
            try
            {
                content = GameContent.Load(dataDirectory);
            }
            catch (ContentValidationException exception)
            {
                FailStartup($"内容数据目录 {dataDirectory} 没有通过启动校验。\n{exception.Message}");
                return;
            }

            var dunhuangIssues = Rooms.DunhuangContent.LoadEnemiesInto(content.Database);
            if (dunhuangIssues.Count > 0)
                Debug.LogWarning($"[Shards] 敦煌敌人表有 {dunhuangIssues.Count} 条校验问题,仍按原样装载。");

            Tuning = new GameTuning();
            // 面积缩放原型对照用：-shardsRoomScale 1 关闭放大，缺省沿用配置里的比例。
            var scaleText = LaunchOptions.GetValue(Environment.GetCommandLineArgs(), "-shardsRoomScale");
            if (!string.IsNullOrEmpty(scaleText))
            {
                if (float.TryParse(scaleText, NumberStyles.Float, CultureInfo.InvariantCulture, out var roomScale) && roomScale > 0f)
                {
                    Tuning.Rooms.Scale.Factor = roomScale;
                }
                else
                {
                    Debug.LogWarning($"[Shards] 忽略无效的 -shardsRoomScale 值: {scaleText}");
                }
            }

            // 彩色玻璃专享池也按同一份房间配置读取，-shardsRoomScale 1 的基准对照与默认 ×5 走同一条路径。
            Rooms.StainedGlassLayouts.Configure(Tuning.Rooms);

            // 面积比例大于 1 时按 24–32 只/房、最多 5 波的口径改写运行期难度配置（磁盘上的核心数据表不变，单波上限仍为 7）。
            if (Tuning.Rooms.Scale.FactorFor("room") > 1.01f)
            {
                Rooms.RoomScaleEncounters.Apply(content.Database.Difficulty, Tuning.Rooms.Scale.FactorFor("room"));
            }

            // 房间模板与其余内容数据一样在启动时读出并校验(design.md D4、D12)。
            try
            {
                RoomTemplates = Rooms.LayoutRoomTemplateSource.LoadOrThrow(new DirectoryContentSource(dataDirectory), Tuning.Rooms);
                Layouts = new Rooms.PlanLayouts(content.Database, RoomTemplates);
            }
            catch (ContentValidationException exception)
            {
                FailStartup($"内容数据目录 {dataDirectory} 里的房间模板没有通过启动校验。\n{exception.Message}");
                return;
            }

            try
            {
                var extra = GameContent.LoadCrossing(dataDirectory);
                var folder = System.IO.Path.Combine(dataDirectory, "..", "Crossing");
                _crossing = extra;
                // 玻璃条目先注入样局库,BindCrossing 的条件校验与房间登记才能命中。
                Rooms.StainedGlassContent.EnsureInstalled(this);
                Layouts.BindCrossing(extra.Database, Rooms.LayoutRoomTemplateSource.LoadOrThrow(
                    new DirectoryContentSource(folder), Tuning.Rooms));
            }
            catch (Exception problem)
            {
                Debug.LogWarning($"[Shards] 样局未开放，仍可游玩单层。{problem.Message}");
            }

            TimeControl = new TimeController();
            _content = content;
            // 彩色玻璃世界定义先于任何 plan 生成注入主内容库，避免"先进房才注入"的循环依赖。
            Rooms.StainedGlassContent.EnsureInstalled(this);
            Combat = CreateCombat(content);
            AttackDebug = Combat.gameObject.AddComponent<AttackDebugOverlay>();
            AttackDebug.Initialize(Combat, Tuning.AttackDebug);
            AttackDebug.Visible = Options.DebugAttacks;
            Input = ShardsInput.Load();
            Displacement = new DisplacementEntry();
            Projectiles = CreateProjectiles();
            Interactions = new InteractionRegistry();

            Settings = new GameSettings(Tuning.Settings);
            SettingsService = SettingsService.Create(
                transform,
                Settings,
                SettingsService.ResolveUserDataDirectory(UserDataDirectoryOverride, Options),
                DisplayDriverOverride ?? SettingsService.CreateDefaultDisplayDriver(),
                applyDisplayModeAtStartup: !Options.IsScreenshotRun && !Options.HasWindowArguments);
            Audio = AudioService.Create(transform, Settings);
            MainCamera = CreateMainCamera();
            Rendering = gameObject.AddComponent<RenderingServices>();
            Views = CreateViews();
            Enemies = CreateEnemies();
            Transitions = Views.gameObject.AddComponent<ViewModeTransition>();
            Transitions.Initialize(Views, Combat, Tuning.Views.Transition);
            Pointer = new CursorController();
            Input.ModeChanged += OnInputModeChanged;
            Views.ModeChanged += OnViewModeChanged;
            RefreshPointer();
            Localizer = UiServices.CreateLocalizer(Combat.Localization);
            Ui = UiRoot.Create(transform, Localizer, Input, TimeControl, MainCamera);

            Flow = GameFlow.CreateMachine();
            Flow.StateChanged += LogStateChange;
            Flow.Start(FlowStateId.MainMenu);

            if (Options.IsScreenshotRun)
            {
                Rooms.RoomScreenshotPoint.RegisterAll(RoomTemplates);
                gameObject.AddComponent<ScreenshotRunner>().Begin(this);
            }
            else if (LaunchOptions.HasFlag(Environment.GetCommandLineArgs(), "-shardsStress"))
            {
                PastoralStress.Install(this);
            }
            else if (LaunchOptions.HasFlag(Environment.GetCommandLineArgs(), RoomScalePrototype.Argument))
            {
                RoomScalePrototype.Install(this);
            }
            else if (LaunchOptions.HasFlag(Environment.GetCommandLineArgs(), "-shardsComic"))
            {
                Shards.Game.Comic.ComicPlaytest.Install(this);
            }
            else if (LaunchOptions.HasFlag(Environment.GetCommandLineArgs(), Shards.Game.Rooms.PaperCutPlaytest.Argument)
                     || LaunchOptions.HasFlag(Environment.GetCommandLineArgs(), UkiyoPlaytest.Argument)
                     || LaunchOptions.HasFlag(Environment.GetCommandLineArgs(), WoodcutPlaytest.Argument))
            {
                // 剪纸与浮世绘的独立试玩由各自入口的 AfterSceneLoad 钩子挂载；这里不创建正式旅程，避免双重初始化。
            }
            else
            {
                Journey = new JourneyController(this);
                JourneyPilot.Install(this);
            }
        }

#if UNITY_EDITOR
        // PlayMode 仅在菜单注入与独立版相同的启动参数，不替换计划、局或玩家。
        public void ConfigureReplay(string[] args)
        {
            if (Journey?.Run != null || Flow.Current != FlowStateId.MainMenu) throw new InvalidOperationException();
            Options = LaunchOptions.Parse(args);
            Shards.Core.Run.RunState.GlassRoomsEnabled = Options.GlassRoute;
            var options = JourneyPilotOptions.Parse(args);
            if (options != null) gameObject.AddComponent<JourneyPilot>().BeginTest(this, options);
        }
#endif

        private void Update()
        {
            if (StartupFailed)
            {
                return;
            }

            TimeControl.Tick(Time.unscaledDeltaTime);
            Flow.Tick(Time.deltaTime);
            Journey?.ReadInput();
        }

        private void LateUpdate() => Journey?.Tick(Time.deltaTime);

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) Journey?.FocusLost();
        }

        private void OnDestroy()
        {
            Journey?.Dispose();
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

            if (Combat != null)
            {
                Combat.Bus.UnsubscribeSource(this);
                Combat.PlayerDied -= OnPlayerDied;
            }

            // 退出时把鼠标还给系统。
            Pointer?.Apply(InputMode.Ui, null);
            TimeControl?.Dispose();
        }

        /// <summary>内容数据不可用:把校验给出的全部问题写进日志,然后结束进程。</summary>
        private void FailStartup(string message)
        {
            StartupError = message;
            enabled = false;
            Debug.LogError($"[Shards] 启动失败:{message}");
            if (QuitOnStartupFailure)
            {
                AppExit.Quit(StartupFailureExitCode);
            }
        }

        private ProjectileSystem CreateProjectiles()
        {
            var projectilesObject = new GameObject("Projectiles");
            projectilesObject.transform.SetParent(transform, false);
            var projectiles = projectilesObject.AddComponent<ProjectileSystem>();
            projectiles.Initialize(Combat, Displacement, Tuning.Projectiles);
            return projectiles;
        }

        private CombatWorld CreateCombat(ContentLoadResult content)
        {
            var combatObject = new GameObject("Combat");
            combatObject.transform.SetParent(transform, false);
            var combat = combatObject.AddComponent<CombatWorld>();

            // 战斗内随机(暴击等)不参与种子复现保证(design.md D5);没有指定种子时按启动时刻取一个。
            var seed = Options.Seed.HasValue ? unchecked((ulong)Options.Seed.Value) : unchecked((ulong)DateTime.UtcNow.Ticks);
            combat.Initialize(content, seed, Tuning.HitQuery);
            combat.PlayerDied += OnPlayerDied;
            return combat;
        }

        /// <summary>玩家角色死亡:一局结束(player-character 规格"生命与死亡")。进行中的任何状态都可以直接进入结算。</summary>
        private void OnPlayerDied(CombatActor player)
        {
            // 正式局等同一轮事件派发结束，由 RunState 固化结果；裸战斗夹具没有 RunState。
            if (Journey?.Run == null && Flow != null && Flow.CanTransition(FlowStateId.Results))
            {
                Flow.TransitionTo(FlowStateId.Results);
            }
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

        /// <summary>
        /// 建一个房间的敌人调度器(任务 9.3–9.5)。数量上限与预警时长下限由它自己从 difficulty.json 的
        /// <c>enemyRules</c> 读,这里只把启动对象上的服务交给它——与 <c>EnemyTestBase</c> 走的是同一条路径。
        /// </summary>
        private EnemyCombatDirector CreateEnemies()
        {
            return EnemyCombatDirector.Create(
                transform,
                Combat,
                Displacement,
                Projectiles,
                Rendering.Readability,
                MainCamera,
                viewMode: () => Views.IsActive ? Views.Current.Id : (ViewModeId?)null);
        }

        /// <summary>上一局已卸载后才能重建。服务对象不能二次 Initialize，UI、设置和相机跨局保留。</summary>
        internal void RenewCombat(bool crossing = false)
        {
            Combat.PlayerDied -= OnPlayerDied;
            Combat.Bus.UnsubscribeSource(this);
            foreach (var host in new[] { Enemies.gameObject, Projectiles.gameObject, Combat.gameObject })
            {
                host.SetActive(false);
                Destroy(host);
            }
            Combat = CreateCombat(crossing ? _crossing : _content);
            AttackDebug = Combat.gameObject.AddComponent<AttackDebugOverlay>();
            AttackDebug.Initialize(Combat, Tuning.AttackDebug);
            AttackDebug.Visible = Options.DebugAttacks;
            Interactions = new InteractionRegistry();
            Projectiles = CreateProjectiles();
            Enemies = CreateEnemies();
            Transitions.ResetWorld(Combat);
        }

        /// <summary>
        /// 在房间里放一把可以捡的武器(任务 8.9):登记进交互表并落在场景里。
        /// 掉落时机属于奖励与房间流程(任务 10.x),那部分接上后由它调用这里;
        /// 在这之前没有任何流程会自动掉武器,所以调用方必须显式调用。
        /// </summary>
        public WeaponPickup DropWeapon(Shards.Core.Weapons.WeaponInstance weapon, Vector3 position)
        {
            return WeaponPickup.Create(Interactions, weapon, position, transform);
        }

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
