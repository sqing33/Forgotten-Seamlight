using System;
using System.Collections;
using System.IO;
using Shards.Game.Combat;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 木刻版画世界的独立试玩入口:命令行带 <c>-shardsWoodcut &lt;模板 id&gt;</c> 时由
    /// <see cref="RuntimeInitializeOnLoadMethod"/> 挂到启动对象上,不经过局流程。
    /// 它搭出模板房间、应用木刻风格档案与按面积/周长生成的布景、生成玩家(步枪)与共享敌人,
    /// 并按模板档位进入视角(越肩)。再带 <c>-shardsWoodcutShot &lt;目录&gt;</c> 时,
    /// 依次截"入口视角、场中、布局总览"三张图后退出;不带截图参数就是可以走动、开枪的活场景。
    /// 缩放沿用启动参数 <c>-shardsRoomScale</c> 与核心层 <see cref="RoomScaleConfig"/> 的全模板比例。
    /// </summary>
    [DefaultExecutionOrder(1200)]
    public sealed class WoodcutPlaytest : MonoBehaviour
    {
        /// <summary>启用本入口的命令行参数;值是房间模板 id。</summary>
        public const string Argument = "-shardsWoodcut";

        /// <summary>截图输出目录参数;给了就截三张图然后退出。</summary>
        public const string ShotArgument = "-shardsWoodcutShot";

        /// <summary>写在日志里的行首标记。</summary>
        public const string LogPrefix = "[Shards][Woodcut]";

        private const int CaptureWidth = 1920;
        private const int CaptureHeight = 1080;
        private const int SettleFrames = 4;

        // 只用共享敌人池,不改敌人表。
        private static readonly string[] SharedEnemies = { "enemy.chaser", "enemy.shooter", "enemy.charger" };

        private GameBootstrap _boot;
        private string _layoutId;
        private string _shotDirectory;
        private Room _room;
        private WoodcutWorld _world;
        private PlayerCharacter _player;
        private bool _finished;

        /// <summary>场景加载完成后挂上来;只在命令行带了参数时生效。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            if (!LaunchOptions.HasFlag(args, Argument))
            {
                return;
            }

            var layoutId = LaunchOptions.GetValue(args, Argument);
            if (string.IsNullOrWhiteSpace(layoutId) || layoutId.StartsWith("-", StringComparison.Ordinal))
            {
                Debug.LogError($"{LogPrefix} 缺少模板 id:用法 {Argument} <模板 id> [{ShotArgument} <目录>]。");
                AppExit.Quit(1);
                return;
            }

            var boot = FindAnyObjectByType<GameBootstrap>();
            if (boot == null || boot.StartupFailed)
            {
                Debug.LogError($"{LogPrefix} 启动对象不可用或内容数据校验失败。");
                AppExit.Quit(1);
                return;
            }

            var probe = boot.gameObject.AddComponent<WoodcutPlaytest>();
            probe._layoutId = layoutId;
            probe._shotDirectory = LaunchOptions.GetValue(args, ShotArgument);
            probe.Begin(boot);
        }

        private void Begin(GameBootstrap boot)
        {
            _boot = boot;
            try
            {
                Setup();
            }
            catch (Exception error)
            {
                Debug.LogError($"{LogPrefix} 搭建失败:{error}");
                AppExit.Quit(1);
            }
        }

        private void Setup()
        {
            _boot.Ui.CloseAllModals();
            _boot.Input.SetMode(InputMode.Gameplay);
            _boot.Rendering.Style.SetProfile(WoodcutStyles.Profile);
            _boot.Rendering.Style.ApplyEnvironment(_boot.MainCamera);

            var template = WoodcutLayouts.Resolve(_layoutId, _boot.Tuning.Rooms);
            _room = template.Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
                Style = slot => _boot.Rendering.Style.GetMaterial(slot switch
                {
                    RoomStyleSlots.Ground => StyleSlot.Ground,
                    RoomStyleSlots.Wall => StyleSlot.Wall,
                    RoomStyleSlots.Cover => StyleSlot.Wood,
                    RoomStyleSlots.Platform => StyleSlot.Platform,
                    _ => StyleSlot.Prop,
                }),
            });

            var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
            if (issues.Count != 0)
            {
                throw new Shards.Core.Data.ContentValidationException(issues);
            }

            _player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = _boot.Tuning.Player,
                Combat = _boot.Combat,
                Displacement = _boot.Displacement,
                Input = _boot.Input,
                Interactions = _boot.Interactions,
            }, _room.PlayerSpawn, _room.PlayerSpawnYaw);
            _player.Weapons.Give("weapon.rifle");

            _boot.Enemies.BindRoom(_room);
            SpawnEnemies();
            _world = new WoodcutWorld(_boot, _room, (template as LayoutRoomTemplate)?.Layout);

            EnterView(template);
            Debug.Log($"{LogPrefix} fixture={_layoutId} world={template.World} view={template.ViewMode} " +
                      $"bounds={_room.Bounds.size.x:0}x{_room.Bounds.size.z:0} scale={_room.ScaleFactor} " +
                      $"theme={_world.Scenery.RoomTheme} decor={_world.Scenery.GeneratedCount} " +
                      $"seals={_world.Scenery.SealCount} strokes={_world.Scenery.KnifeStrokeCount} " +
                      $"enemies={_boot.Enemies.Enemies.Count} shots={!string.IsNullOrEmpty(_shotDirectory)}");
            if (_boot.Combat.Localization.TryGet("world.woodcut.rule.name", out var ruleName))
            {
                Debug.Log($"{LogPrefix} ruleName={ruleName}");
            }
            if (!string.IsNullOrEmpty(_shotDirectory))
            {
                StartCoroutine(Shots());
            }
        }

        private void SpawnEnemies()
        {
            var spawns = _room.EnemySpawns;
            for (var i = 0; i < spawns.Count; i++)
            {
                var spawn = spawns[i];
                _boot.Enemies.Spawn(SharedEnemies[i % SharedEnemies.Length], spawn.Position);
            }
        }

        private void EnterView(IRoomTemplate template)
        {
            var profile = ViewModeCatalog.Get(template.ViewMode);
            if (profile.IsImplemented)
            {
                _boot.Views.Enter(template.ViewMode, _room.CreateViewContext(_player));
                return;
            }

            var camera = _boot.MainCamera;
            camera.orthographic = false;
            camera.fieldOfView = 55f;
            var target = _room.Bounds.center;
            camera.transform.position = target + new Vector3(0f, 26f, -30f);
            camera.transform.rotation = Quaternion.LookRotation(target - camera.transform.position, Vector3.up);
        }

        private void Update()
        {
            if (_finished)
            {
                return;
            }
        }

        private IEnumerator Shots()
        {
            yield return WaitFrames(50);
            yield return CaptureShot("entry");

            // 场中:从入口朝奖励点的 45% 处,面朝奖励点,看得到场地中段与掩体。
            var from = _room.PlayerSpawn;
            var to = _room.RewardSpot;
            var mid = Vector3.Lerp(from, to, 0.45f);
            mid.y = 0f;
            mid = _room.NearestValidPosition(mid);
            _player.Teleport(mid);
            var dir = to - mid;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f)
            {
                _player.SnapFacing(dir.normalized);
            }
            yield return WaitFrames(30);
            yield return CaptureShot("field");

            yield return CaptureOverview("overview");
            _finished = true;
            AppExit.Quit(0);
        }

        private IEnumerator CaptureOverview(string name)
        {
            _boot.Views.Exit();
            var camera = _boot.MainCamera;
            var bounds = _room.Bounds;
            var extent = Mathf.Max(bounds.size.x, bounds.size.z);
            var position = bounds.center + new Vector3(0f, extent * 0.82f, -extent * 0.92f);
            var ui = _boot.Ui.Root;
            if (ui != null) ui.style.display = DisplayStyle.None;
            _boot.Rendering.Style.ApplyEnvironment(camera);
            camera.orthographic = false;
            camera.fieldOfView = 45f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = extent * 4f + 300f;
            camera.transform.position = position;
            camera.transform.rotation = Quaternion.LookRotation(bounds.center - position, Vector3.up);
            yield return WaitFrames(20);
            // 俯拍距离远:临时关掉远景洗色,免得大房间被洗成纸色。
            var washId = Shader.PropertyToID("_ShardsDistanceWashColor");
            var wash = Shader.GetGlobalVector(washId);
            Shader.SetGlobalVector(washId, new Vector4(wash.x, wash.y, wash.z, 0f));
            try
            {
                yield return CaptureShot(name);
            }
            finally
            {
                Shader.SetGlobalVector(washId, wash);
                if (ui != null) ui.style.display = DisplayStyle.Flex;
            }
        }

        private IEnumerator WaitFrames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        /// <summary>把主镜头渲染到离屏纹理再读回写成 PNG;与 ScreenshotRunner 同一套路,只在本进程使用。</summary>
        private IEnumerator CaptureShot(string name)
        {
            var camera = _boot.MainCamera;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(CaptureWidth, CaptureHeight,
                RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var previous = RenderTexture.active;
            try
            {
                camera.aspect = CaptureWidth / (float)CaptureHeight;
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (!RenderPipeline.SupportsRenderRequest(camera, request))
                {
                    throw new NotSupportedException("当前渲染管线不支持对这台镜头提交渲染请求。");
                }

                for (var i = 0; i < SettleFrames; i++)
                {
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    yield return null;
                }

                Directory.CreateDirectory(_shotDirectory);
                var path = Path.Combine(_shotDirectory, $"woodcut-{_layoutId}-{name}.png");
                var image = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGB24, false);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0, false);
                image.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(path, image.EncodeToPNG());
                Object.Destroy(image);
                Debug.Log($"{LogPrefix} saved={path}");
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                camera.ResetAspect();
            }
        }

        private void OnDestroy()
        {
            // 入口退场时把布景与房间收干净,不在场景里留任何东西。
            _world?.Dispose();
            _world = null;
            _room?.Dispose();
            _room = null;
        }
    }
}
