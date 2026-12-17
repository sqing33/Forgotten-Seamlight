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
using Object = UnityEngine.Object;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 浮世绘世界的独立试玩入口:命令行带 <c>-shardsUkiyo &lt;模板 id&gt;</c> 时由
    /// <see cref="RuntimeInitializeOnLoadMethod"/> 挂到启动对象上,不经过局流程。
    /// 它搭出模板房间、摆好木版布景与巨浪规则、生成玩家(步枪)与本世界的原生敌人,
    /// 并按模板档位进入视角(档位没有实现时退到固定高位镜头,只用于看布局)。
    /// 再带 <c>-shardsUkiyoShot &lt;目录&gt;</c> 时,在平静、预告、扫过三个时刻各截一张图后退出;
    /// 不带截图参数就是可以走动、开枪、躲浪的活场景。
    /// </summary>
    [DefaultExecutionOrder(1200)]
    public sealed class UkiyoPlaytest : MonoBehaviour
    {
        /// <summary>启用本入口的命令行参数;值是房间模板 id。</summary>
        public const string Argument = "-shardsUkiyo";

        /// <summary>截图输出目录参数;给了就截三张图然后退出。</summary>
        public const string ShotArgument = "-shardsUkiyoShot";

        /// <summary>写在日志里的行首标记。</summary>
        public const string LogPrefix = "[Shards][Ukiyo]";

        private const int CaptureWidth = 1920;
        private const int CaptureHeight = 1080;
        private const int SettleFrames = 4;

        private GameBootstrap _boot;
        private string _layoutId;
        private string _shotDirectory;
        private Room _room;
        private UkiyoWave _wave;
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
                Debug.LogError($"{LogPrefix} 缺少模板 id:用法 {Argument} <模板 id> [-{ShotArgument} <目录>]。");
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

            var probe = boot.gameObject.AddComponent<UkiyoPlaytest>();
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

            // 本世界的数据并进运行中的内容库,敌人才生得出来;本地化增量写回运行期文本表。
            var loaded = UkiyoContent.Load(GameContent.DefaultDataDirectory);
            UkiyoContent.ApplyTo(_boot.Combat.Content, loaded);
            UkiyoContent.ApplyLocalization(_boot.Combat.Localization, loaded);

            var template = UkiyoLayouts.Resolve(_layoutId);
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

            var seed = unchecked((ulong)(_boot.Options.Seed ?? 1));
            _wave = new UkiyoWave(_boot, _room, seed, (template as LayoutRoomTemplate)?.Layout);
            // 试玩座席固定波向"从北岸来":玩家越肩视角里预警帘与浪头都在镜头前方。
            _wave.SelectHeading(Vector3.back);

            EnterView(template);
            Debug.Log($"{LogPrefix} fixture={_layoutId} world={template.World} view={template.ViewMode} " +
                      $"enemies={_boot.Enemies.Enemies.Count} waveSeed={seed} shots={!string.IsNullOrEmpty(_shotDirectory)}");
            if (_boot.Combat.Localization.TryGet("ukiyo.warning", out var warningText))
            {
                Debug.Log($"{LogPrefix} warningText={warningText}");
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
                // 高台上的交给礁背兽,地面的浪灵与礁背兽交替,保证两种原生敌人都在场。
                var id = spawn.HasTag(RoomSpawnTags.Elevated) || i % 2 == 0
                    ? UkiyoContent.ReefbackId
                    : UkiyoContent.CrestletId;
                _boot.Enemies.Spawn(id, spawn.Position);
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

            // 档位还没有镜头装置(如俯视 3D):退到固定高位镜头,只用来读布局。
            var camera = _boot.MainCamera;
            camera.orthographic = false;
            camera.fieldOfView = 55f;
            var target = _room.Bounds.center;
            // 相机距离按房间水平跨度换算,放大后仍能一眼看全布局。
            var span = Mathf.Max(_room.Bounds.size.x, _room.Bounds.size.z);
            camera.transform.position = target + new Vector3(0f, span * 0.55f, -span * 0.75f);
            camera.transform.rotation = Quaternion.LookRotation(target - camera.transform.position, Vector3.up);
        }

        private void Update()
        {
            if (_wave == null || _finished)
            {
                return;
            }

            _wave.Tick(Time.deltaTime);
        }

        private IEnumerator Shots()
        {
            for (var i = 0; i < 50; i++) yield return null;
            yield return CaptureShot("calm");

            // 浪从北岸扫向玩家这一侧:预警帘与浪头都落在越肩镜头前方。
            _wave.SelectHeading(Vector3.back);
            _wave.BeginWarning();
            for (var i = 0; i < 55; i++) yield return null;
            yield return CaptureShot("warning");

            _wave.BeginSweep();
            for (var i = 0; i < 240 && _wave.FrontProgress < 0.45f; i++) yield return null;
            yield return CaptureShot("sweep");

            _finished = true;
            AppExit.Quit(0);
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
                var path = Path.Combine(_shotDirectory, $"ukiyo-{_layoutId}-{name}.png");
                var image = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGB24, false);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0, false);
                image.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(path, image.EncodeToPNG());
                Object.Destroy(image);
                Debug.Log($"{LogPrefix} saved={path} phase={_wave.Phase}");
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private void OnDestroy()
        {
            // 入口退场时把规则与房间收干净,不在场景里留任何东西。
            _wave?.Dispose();
            _wave = null;
            _room?.Dispose();
            _room = null;
        }
    }
}
