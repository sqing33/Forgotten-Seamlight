using System;
using System.IO;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 彩色玻璃世界的独立试玩入口(不是一局游戏,也不进局流程):
    /// <c>Shards.exe -shardsStainedGlass [-shardsStainedGlassLayout &lt;id&gt;] [-shardsStainedGlassShots &lt;目录&gt;] [-shardsSeed n]</c>。
    /// 搭好世界、挂上光路规则、放出棱镜哨兵、给玩家步枪并接管键鼠;带截图目录时拍两张
    /// (初始光路 / 转镜之后)然后退出。编辑器 PlayMode 与独立构建同一套参数;
    /// 不传参数时什么都不做。整合时也可以在 GameBootstrap 里显式调用 <see cref="Install"/>。
    /// </summary>
    [DefaultExecutionOrder(1200)]
    public sealed class StainedGlassTrial : MonoBehaviour
    {
        public const string Argument = "-shardsStainedGlass";
        public const string LayoutArgument = "-shardsStainedGlassLayout";
        public const string ShotsArgument = "-shardsStainedGlassShots";
        public const string DefaultLayout = "glass.ots.combat.rose-nave";

        private const int ShotOneFrame = 150;
        private const int ShotTwoFrame = 330;
        private const int ShotEntryFrame = 200;
        private const int ShotRestoreFacingFrame = 205;
        private const int ShotRestoredFrame = 365;
        private const int QuitFrame = 380;

        private static bool _installed;

        private GameBootstrap _boot;
        private Room _room;
        private StainedGlassWorld _world;
        private PlayerCharacter _player;
        private string _shots;
        private int _frames;
        private Quaternion _savedFacing;
        private int _rotatedMirror = -1;

        /// <summary>挑当前有光路经过的棱镜(光束端点落在镜面上),保证转镜截图能看到改向。</summary>
        private int PickLitMirror()
        {
            foreach (var segment in _world.Segments)
            {
                foreach (var endpoint in new[] { segment.From, segment.To })
                {
                    for (var i = 0; i < _world.MirrorCount; i++)
                    {
                        if (Vector2.Distance(endpoint, _world.MirrorPosition(i)) <= 0.9f)
                        {
                            return i;
                        }
                    }
                }
            }

            return 0;
        }
        private bool _rotated;
        private string _error;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInstall()
        {
            var args = Environment.GetCommandLineArgs();
            if (_installed || !LaunchOptions.HasFlag(args, Argument))
            {
                return;
            }

            var boot = FindObjectOfType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogError("[Shards][Glass] -shardsStainedGlass 需要场景里的启动对象。");
                return;
            }

            Install(boot);
        }

        /// <summary>装上试玩入口;已经装过时返回空。</summary>
        public static StainedGlassTrial Install(GameBootstrap boot)
        {
            if (_installed || boot == null)
            {
                return null;
            }

            _installed = true;
            var trial = boot.gameObject.AddComponent<StainedGlassTrial>();
            trial._boot = boot;
            return trial;
        }

        private void Start()
        {
            try
            {
                Setup();
            }
            catch (Exception error)
            {
                _error = error.Message;
                Debug.LogError($"[Shards][Glass] 试玩入口失败:{error}");
                AppExit.Quit(1);
            }
        }

        private void Setup()
        {
            var args = Environment.GetCommandLineArgs();
            var layoutId = LaunchOptions.GetValue(args, LayoutArgument);
            if (string.IsNullOrWhiteSpace(layoutId) || layoutId.StartsWith("-", StringComparison.Ordinal))
            {
                layoutId = DefaultLayout;
            }

            _shots = LaunchOptions.GetValue(args, ShotsArgument);
            if (!string.IsNullOrWhiteSpace(_shots) && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                throw new InvalidOperationException("截图模式需要图形设备,请带 -Graphics 或在图形模式独立构建里运行。");
            }

            // 不是一局游戏:收掉主菜单与局控制器,接管相机、输入和玩家。
            _boot.Ui.CloseAllModals();
            _boot.Journey?.Dispose();

            var style = _boot.Rendering.Style;
            style.SetProfile(StainedGlassStyle.CreateStainedGlass());

            var template = StainedGlassLayouts.Resolve(layoutId);
            _room = template.Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
                Style = slot => style.GetMaterial(slot switch
                {
                    RoomStyleSlots.Ground => StyleSlot.Ground,
                    RoomStyleSlots.Wall => StyleSlot.Wall,
                    RoomStyleSlots.Cover => StyleSlot.Wood,
                    RoomStyleSlots.Platform => StyleSlot.Platform,
                    _ => StyleSlot.Prop,
                }),
            });

            var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException($"房间校验未通过:{issues[0].Message}");
            }

            _world = new StainedGlassWorld(_boot, _room, unchecked((ulong)(_boot.Options.Seed ?? 1)));
            _boot.Enemies.BindRoom(_room);
            foreach (var spawn in _room.EnemySpawns)
            {
                _boot.Enemies.Spawn(StainedGlassWorld.SentinelId, spawn.Position);
            }

            _player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = _boot.Tuning.Player,
                Combat = _boot.Combat,
                Displacement = _boot.Displacement,
                Input = _boot.Input,
                Interactions = _boot.Interactions,
                View = _boot.Views,
            }, _room.PlayerSpawn, _room.PlayerSpawnYaw);
            _player.Weapons.Give("weapon.rifle");
            _boot.Views.Enter(_room.ViewMode, _room.CreateViewContext(_player));
            _boot.Input.SetMode(InputMode.Gameplay);
            _player.Controller.enabled = true;
            _player.Interactor.enabled = true;

            if (!string.IsNullOrWhiteSpace(_shots))
            {
                _shots = Path.GetFullPath(_shots);
                Directory.CreateDirectory(_shots);
            }

            Debug.Log($"[Shards][Glass] trial layout={layoutId} mode={_room.ViewMode} mirrors={_world.MirrorCount} beams={_world.Segments.Count} enemies={_boot.Enemies.AliveCount} shots={_shots ?? "-"}");
        }

        private void LateUpdate()
        {
            if (_error != null)
            {
                return;
            }

            _world?.Tick(Time.deltaTime);

            if (_shots == null)
            {
                return;
            }

            _frames++;
            if (_frames == ShotOneFrame)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(_shots, "01-lightpath.png"));
            }
            else if (_frames == ShotEntryFrame)
            {
                _savedFacing = _player.transform.rotation;
                _player.SnapFacing(-_player.transform.forward);
                ScreenCapture.CaptureScreenshot(Path.Combine(_shots, "03-entry.png"));
            }
            else if (_frames == ShotRestoreFacingFrame)
            {
                _player.transform.rotation = _savedFacing;
            }
            else if (_frames == ShotRestoredFrame)
            {
                _world?.Dispose();
                _world = null;
                ScreenCapture.CaptureScreenshot(Path.Combine(_shots, "04-restored.png"));
            }
            else if (_frames == ShotTwoFrame)
            {
                var mirror = PickLitMirror();
                _rotatedMirror = mirror;
                _world.RotateMirror(mirror, 45f);
                _rotated = true;
                ScreenCapture.CaptureScreenshot(Path.Combine(_shots, "02-mirror-turned.png"));
            }
            else if (_frames >= QuitFrame)
            {
                Debug.Log($"[Shards][Glass] 截图完成 rotated={_rotated} mirror={_rotatedMirror} dir={_shots}");
                AppExit.Quit(0);
            }
        }

        private void OnDestroy()
        {
            _installed = false;
            if (_boot != null && _room != null)
            {
                _boot.Enemies.Clear();
                _world?.Dispose();
                _room.Dispose();
            }
        }
    }
}
