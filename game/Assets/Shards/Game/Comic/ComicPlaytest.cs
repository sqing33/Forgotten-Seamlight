using System;
using Shards.Game.Boot;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;

namespace Shards.Game.Comic
{
    /// <summary>
    /// 美漫世界的独立试玩入口(不是正式局流程,不写存档):
    /// 启动参数 <c>-shardsComic</c>;可选 <c>-shardsComicView ots|fp|td2d</c> 选档位、
    /// <c>-shardsComicLayout &lt;模板 id&gt;</c> 指定布局、<c>-shardsComicGod</c> 无敌。
    /// 进房即套本世界美术与拟声字规则,注入专属敌人,持续补重拳怪,键鼠直接可玩。
    /// </summary>
    [DefaultExecutionOrder(1050)]
    public sealed class ComicPlaytest : MonoBehaviour
    {
        private const string Flag = "-shardsComic";

        private GameBootstrap _boot;
        private Room _room;
        private ComicWorld _world;
        private PlayerCharacter _player;
        private string[] _args;
        private float _respawnTimer;
        private int _spawnedTotal;
        private string _error;

        /// <summary>供验收与排查观察:入口建好的房间、挂上的规则与玩家。</summary>
        public Room Room => _room;

        public ComicWorld World => _world;

        public PlayerCharacter Player => _player;

        /// <summary>有启动参数时挂上试玩入口;没有就什么都不做。</summary>
        public static ComicPlaytest Install(GameBootstrap boot)
        {
            return Install(boot, Environment.GetCommandLineArgs());
        }

        /// <summary>显式参数版:入口解析与安装都走这里,没有旗标返回 null。</summary>
        public static ComicPlaytest Install(GameBootstrap boot, string[] args)
        {
            if (!LaunchOptions.HasFlag(args, Flag))
            {
                return null;
            }

            var playtest = boot.gameObject.AddComponent<ComicPlaytest>();
            playtest._boot = boot;
            playtest._args = args;
            return playtest;
        }

        private void Start()
        {
            try
            {
                Setup();
            }
            catch (Exception error)
            {
                _error = error.ToString();
                Debug.LogError($"[Shards][Comic] 试玩入口失败:{error}");
            }
        }

        private void Setup()
        {
            var args = _args ?? Environment.GetCommandLineArgs();
            _boot.Ui.CloseAllModals();
            ComicContent.EnsureContent(_boot.Combat.Content);

            var view = (LaunchOptions.GetValue(args, "-shardsComicView") ?? "ots").Trim().ToLowerInvariant();
            var layoutId = LaunchOptions.GetValue(args, "-shardsComicLayout");
            if (string.IsNullOrWhiteSpace(layoutId) || layoutId.StartsWith("-", StringComparison.Ordinal))
            {
                layoutId = DefaultLayout(view);
            }

            var layout = ComicContent.GetLayout(layoutId) ?? throw new InvalidOperationException($"未知的Comic布局 {layoutId}。");
            _room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
                // 占位材质即可:ComicScenery 会按节点换成本世界的半调材质。
                Style = slot => _boot.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });

            _boot.Enemies.BindRoom(_room);
            _world = new ComicWorld(_boot, _room);

            _player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = _boot.Tuning.Player,
                Combat = _boot.Combat,
                Displacement = _boot.Displacement,
                Input = _boot.Input,
                Interactions = _boot.Interactions,
                View = _boot.Views,
            }, _room.PlayerSpawn, _room.PlayerSpawnYaw);

            if (LaunchOptions.HasFlag(args, "-shardsComicGod"))
            {
                _player.Unit.Invincibility.Add(Flag + "God");
            }

            _player.Weapons.Give("weapon.iron_blade");
            _player.Weapons.Give("weapon.rifle");
            _boot.Input.SetMode(InputMode.Gameplay);
            _boot.Views.Enter(layout.ViewMode, _room.CreateViewContext(_player));
            _player.Teleport(_room.PlayerSpawn);
            _player.SnapFacing(Quaternion.Euler(0f, _room.PlayerSpawnYaw, 0f) * Vector3.forward);

            SpawnWave(3);
            Debug.Log($"[Shards][Comic] 试玩入口 layout={layoutId} view={layout.ViewMode} 规则=拟声字 敌人={ComicContent.HeavyPuncherId}");
        }

        private void Update()
        {
            if (_error != null || _world == null)
            {
                return;
            }

            _world.Tick(Time.deltaTime);
            _respawnTimer -= Time.deltaTime;
            if (_respawnTimer > 0f)
            {
                return;
            }

            _respawnTimer = 9f;
            if (_boot.Enemies.AliveCount < 4 && _spawnedTotal < 12)
            {
                SpawnWave(1);
            }
        }

        private void OnDestroy()
        {
            _world?.Dispose();
            _world = null;
            _room?.Dispose();
            _room = null;
        }

        private void SpawnWave(int count)
        {
            var spawns = _room.EnemySpawns;
            for (var i = 0; i < count && spawns.Count > 0; i++)
            {
                var spawn = spawns[UnityEngine.Random.Range(0, spawns.Count)];
                _boot.Enemies.Spawn(ComicContent.HeavyPuncherId, spawn.Position);
                _spawnedTotal++;
            }
        }

        private static string DefaultLayout(string view) => view switch
        {
            "fp" or "first" or "firstperson" => "comic.fp.combat.grandstreet",
            "td2d" or "t" or "top" or "topdown2d" => "comic.td2d.combat.panels",
            _ => "comic.ots.combat.newsstand",
        };
    }
}
