using System;
using System.Collections;
using System.Linq;
using Shards.Core.Data;
using Shards.Game.Combat;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 像素世界独立试玩入口:-shardsPixelPlaytest [layoutId] 直接进入指定的 2D 俯视像素图,
    /// 装上量化规则与像素布景,并按波次放出格跳虫。不是一局游戏:没有 run、没有奖励,三波清完宣告 CLEARED。
    /// 两种进入方式:命令行标志自动安装(独立构建,见 SelfInstall),或代码/测试直接调 Setup。
    /// 公共接线(GameBootstrap 启动分支链里的一行,整合时统一添加,放在 -shardsStress 分支之后、最终 else 之前):
    /// else if (LaunchOptions.HasFlag(Environment.GetCommandLineArgs(), PixelPlaytest.Argument)) { PixelPlaytest.Install(this); }
    /// </summary>
    [DefaultExecutionOrder(1200)]
    public sealed class PixelPlaytest : MonoBehaviour
    {
        public const string Argument = "-shardsPixelPlaytest";
        public const string DefaultLayout = "pixel.td2d.combat.bitworks";

        /// <summary>像素世界全部房间模板的换房顺序（构建/进入/清房/换房实跑用）。</summary>
        public static readonly string[] RoomOrder =
        {
            "pixel.td2d.combat.bitworks",
            "pixel.td2d.combat.spires",
            "pixel.td2d.rest.recharge",
        };
        private const int MaxWaves = 3;
        private const string HopperId = "enemy.pixel_gridhopper";
        private const string ShooterId = "enemy.shooter";

        private GameBootstrap _boot;
        private Room _room;
        private bool _hasSpawns;
        private PixelWorld _world;
        private PixelScenery _scenery;
        private PlayerCharacter _player;
        private string _layoutId = DefaultLayout;
        private int _wave;
        private bool _controlGranted;
        private bool _cleared;
        private bool _buildFailed;
        private double _waveStartedAt;
        private float _doorCooldown;

        public Room Room => _room;
        public PixelWorld World => _world;
        public PlayerCharacter Player => _player;
        public int Wave => _wave;
        public bool Cleared => _cleared;
        public bool ControlGranted => _controlGranted;
        public string LayoutId => _layoutId;

        /// <summary>为真时，清房（或无出怪点的休整房）后走到出口会换到下一张像素模板；默认关闭，保持单图试玩语义。</summary>
        public bool RoomLoop { get; set; }

        /// <summary>当前像素布景（定向用例核对按面积/周长生成的布景密度与地格格距）。</summary>
        public PixelScenery Scenery => _scenery;

        public int DecorationCount => _scenery != null ? _scenery.DecorationCount : 0;

        // 像素数据目录:-shardsDataDir 指过就用它,否则用 StreamingAssets/Data。
        public string DataDirectory => !string.IsNullOrEmpty(BootOptionsDirectory)
            ? BootOptionsDirectory
            : PixelLayouts.DefaultDirectory;

        private string BootOptionsDirectory => _boot != null && _boot.Options != null ? _boot.Options.DataDirectory : null;

        // Unity 假空:this 已销毁时跳过,避免场景卸载后延迟回调炸 MissingReference。
        private bool Live => this != null && gameObject.activeInHierarchy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void SelfInstall()
        {
            var args = Environment.GetCommandLineArgs();
            if (!LaunchOptions.HasFlag(args, Argument)) return;
            var boot = FindFirstObjectByType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogWarning("[Shards][PixelPlaytest] 场景里没有找到 GameBootstrap,跳过像素试玩安装。");
                return;
            }

            Install(boot);
        }

        /// <summary>显式接线的入口:读命令行里可选的布局 id 后安装。</summary>
        public static void Install(GameBootstrap boot)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (boot.GetComponent<PixelPlaytest>() != null) return;
            var args = Environment.GetCommandLineArgs();
            var value = LaunchOptions.GetValue(args, Argument);
            var layout = string.IsNullOrEmpty(value) || value.StartsWith("-", StringComparison.Ordinal) ? DefaultLayout : value;
            boot.gameObject.AddComponent<PixelPlaytest>().Begin(boot, layout);
        }

        public void Begin(GameBootstrap boot, string layoutId)
        {
            _boot = boot;
            _layoutId = layoutId;
            StartCoroutine(SetupWhenReady());
        }

        private IEnumerator SetupWhenReady()
        {
            // 等一帧:GameBootstrap 在 Awake 里装完全部服务,菜单这时才稳定。
            yield return null;
            Setup(_layoutId);
        }

        /// <summary>搭像素房间、切 2D 俯视、装规则与布景,交还控制后放出第一波。</summary>
        public void Setup(string layoutId)
        {
            if (_room != null) throw new InvalidOperationException("像素试玩已安装;先 TearDown 再进入。");
            _boot ??= FindFirstObjectByType<GameBootstrap>();
            if (_boot == null) throw new InvalidOperationException("找不到 GameBootstrap,无法安装像素试玩。");
            _layoutId = layoutId;
            _boot.Ui.CloseAllModals();
            InjectPixelEnemy();
            var template = PixelLayouts.Resolve(layoutId, DataDirectory);
            _player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = _boot.Tuning.Player, Combat = _boot.Combat, Displacement = _boot.Displacement,
                Input = _boot.Input, Interactions = _boot.Interactions, View = _boot.Views,
            }, Vector3.zero, 0f);
            _player.Controller.enabled = false;
            _player.Interactor.enabled = false;
            _player.Weapons.Give("weapon.iron_blade");
            _player.Weapons.Give("weapon.rifle");
            var context = new ViewModeContext { Subject = _player };
            _boot.Transitions.Begin(ViewModeId.TopDown2D, context, () =>
            {
                try
                {
                    _room = template.Build(new RoomBuildContext { Config = _boot.Tuning.Rooms, Parent = _boot.transform });
                    var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
                    if (issues.Count != 0) throw new ContentValidationException(issues);
                    var next = _room.CreateViewContext(_player);
                    context.RoomBounds = next.RoomBounds;
                    context.FloorHeight = next.FloorHeight;
                    context.RoomScale = next.RoomScale;
                    _player.Teleport(_room.PlayerSpawn);
                    _player.SnapFacing(Quaternion.Euler(0f, _room.PlayerSpawnYaw, 0f) * Vector3.forward);
                    _boot.Enemies.BindRoom(_room);
                    _hasSpawns = _room.EnemySpawns.Count > 0;
                    _scenery = new PixelScenery(_room, PixelWorld.GridSize, (template as LayoutRoomTemplate)?.Layout);
                    _world = new PixelWorld(_boot, _player);
                    Debug.Log($"[Shards][PixelPlaytest] 进入 {layoutId} room={_room.TemplateId} scale={_room.ScaleFactor:0.##} bounds={_room.Bounds.size.x:0}x{_room.Bounds.size.z:0} spawns={_room.EnemySpawns.Count} decorations={_scenery.DecorationCount}");
                }
                catch (Exception error)
                {
                    _buildFailed = true;
                    Debug.LogError($"[Shards][PixelPlaytest] 像素房间搭建失败:{error}");
                }
            });
            _boot.Transitions.WhenFinished(() =>
            {
                if (!Live || _buildFailed || _room == null) return;
                _player.Controller.enabled = true;
                _player.Interactor.enabled = true;
                _boot.Input.SetMode(InputMode.Gameplay);
                _controlGranted = true;
                _doorCooldown = 0.5f;
                if (_hasSpawns) SpawnWave(1);
                else Debug.Log("[Shards][PixelPlaytest] 休息房无出怪点:不进波次、不报通关。");
            });
        }

        // 把格跳虫的定义从像素数据目录注入运行时内容表(共享表已注册时跳过)。
        private void InjectPixelEnemy()
        {
            var enemies = _boot.Combat.Content.Enemies;
            if (enemies.Contains(HopperId)) return;
            var pixel = GameContent.Load(DataDirectory);
            enemies.Add(pixel.Database.Enemies.Get(HopperId));
        }

        private void SpawnWave(int wave)
        {
            _wave = wave;
            _waveStartedAt = Time.realtimeSinceStartupAsDouble;
            // 不写死出现点顺序：按离玩家由近到远放怪，放大 ×5 后也落在中场/近场落点上。
            var spawns = _room.EnemySpawns.OrderBy(s => (s.Position - _player.Position).sqrMagnitude).ToList();
            var shooters = wave == 1 ? 0 : wave == 2 ? 2 : 3;
            var hoppers = wave == 1 ? 4 : wave == 2 ? 5 : 6;
            var index = 0;
            var spawned = 0;
            for (var i = 0; i < hoppers + shooters; i++)
            {
                if (index >= spawns.Count) break;
                var id = i < shooters ? ShooterId : HopperId;
                _boot.Enemies.Spawn(id, spawns[index++].Position);
                spawned++;
            }

            Debug.Log($"[Shards][PixelPlaytest] 第 {wave}/{MaxWaves} 波:实出 {spawned} 只(请求格跳虫 {hoppers} + 射手 {shooters},出怪点 {spawns.Count})");
        }

        private void Update()
        {
            if (!_controlGranted || _boot == null || _room == null || _room.IsDisposed) return;
            if (_doorCooldown > 0f) _doorCooldown -= Time.deltaTime;
            if (RoomLoop && _doorCooldown <= 0f && (_cleared || !_hasSpawns) && _player != null)
            {
                foreach (var exit in _room.Exits)
                {
                    if ((_player.Position - exit.StandPosition).sqrMagnitude < 1.5f * 1.5f)
                    {
                        var next = NextLayout(_layoutId);
                        TearDown();
                        Begin(_boot, next);
                        return;
                    }
                }

                if (!_hasSpawns) return;
            }

            if (_cleared || !_hasSpawns) return;
            // AliveCount 是导演器的官方口径:已死(IsDead)与已销毁的都不算;
            // WasRemoved 只在离房清理(RemoveWithoutKill)时置位,自然死亡的敌人不会置位。
            var alive = _boot.Enemies.AliveCount;

            // 波次间隔给足出场保护与预警时间;全灭才推进。
            if (alive > 0 || Time.realtimeSinceStartupAsDouble - _waveStartedAt < 2.5) return;
            if (_wave < MaxWaves) SpawnWave(_wave + 1);
            else
            {
                _cleared = true;
                Debug.Log("[Shards][PixelPlaytest] CLEARED:三波格跳虫全部击破。");
            }
        }

        private static string NextLayout(string current)
        {
            var index = Array.IndexOf(RoomOrder, current);
            return RoomOrder[(index + 1 + RoomOrder.Length) % RoomOrder.Length];
        }

        /// <summary>离房清理:撤销规则修正、销毁布景、清敌清弹、拆房间与玩家。不残留场景状态。</summary>
        public void TearDown()
        {
            _world?.Dispose();
            _world = null;
            _scenery?.Dispose();
            _scenery = null;
            if (_boot != null)
            {
                _boot.Enemies.Clear();
                _boot.Projectiles.ClearAll();
            }

            _room?.Dispose();
            _room = null;
            // 先退出 2D 俯视档:否则 ViewModeController.Update 会每帧碰已销毁玩家的 transform。
            if (_boot != null && _boot.Views != null) _boot.Views.Exit();
            if (_player != null)
            {
                Destroy(_player.gameObject);
                _player = null;
            }

            _controlGranted = false;
            _cleared = false;
            _hasSpawns = false;
            _wave = 0;
            _buildFailed = false;
            _doorCooldown = 0f;
        }

        private void OnDestroy() => TearDown();
    }
}
