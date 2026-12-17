using System;
using System.Collections;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 黏土世界的独立试玩入口:覆盖黏土全部 7 张模板(4 张战斗 + 休整/起始/首领),
    /// 全部经 <see cref="ClayLayouts"/> 按核心层比例因子 ×5 放大后搭建。
    /// 战斗房在全部出现点放出泥团敌人,清空后走到出口自动换到下一张黏土模板;
    /// 起始/休整/首领房只核构建、进入与换房(首领敌人定义不在共享内容里,不生成首领战)。
    /// 换房与离房都走完整的清理-重建路径,定向用例据此验证。
    /// </summary>
    public sealed class ClayPlaytest : MonoBehaviour
    {
        public const string Argument = "-shardsClayPlaytest";
        public const string RoomArgument = "-shardsClayPlaytestRoom";

        /// <summary>黏土世界的全部 7 张模板(共享战斗 4 + 休整 1 + 包内专属起始/首领 2)。</summary>
        public static readonly string[] TemplateIds =
        {
            "clay.ots.combat.kiln",
            "clay.ots.combat.press",
            "clay.fp.combat.workshop",
            "clay.fp.combat.shelf",
            "clay.ots.rest.soften",
            "clay.ots.start.kilnyard",
            "clay.fp.boss.kilnhall",
        };

        private static ClayPlaytest _running;

        private GameBootstrap _boot;
        private string _roomHint;
        private PlayerCharacter _player;
        private Room _room;
        private ClayWorld _world;
        private int _roomIndex;
        private string _currentId;
        private int _spawnedEnemies;
        private float _doorCooldown;
        private bool _entered;

        public bool Entered => _entered;
        public Room Room => _room;
        public string TemplateId => _currentId;
        public PlayerCharacter Player => _player;
        public ClayWorld World => _world;
        public int SpawnedEnemies => _spawnedEnemies;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInstall()
        {
            var args = Environment.GetCommandLineArgs();
            if (!LaunchOptions.HasFlag(args, Argument)) return;
            var boot = FindFirstObjectByType<GameBootstrap>();
            if (boot == null || boot.StartupFailed)
            {
                Debug.LogWarning("[Shards][Clay] 没有找到可用的启动对象,黏土试玩入口未启动。");
                return;
            }

            Install(boot, LaunchOptions.GetValue(args, RoomArgument));
        }

        /// <summary>在当前启动对象上挂起黏土试玩;已经在跑时什么都不做。</summary>
        public static ClayPlaytest Install(GameBootstrap boot, string roomHint = null)
        {
            if (_running != null) return _running;
            var go = new GameObject("Clay Playtest");
            _running = go.AddComponent<ClayPlaytest>();
            _running._boot = boot;
            _running._roomHint = roomHint;
            _running.Begin();
            return _running;
        }

        private void Begin() => StartCoroutine(Setup());

        private IEnumerator Setup()
        {
            var waited = 0;
            while (!Ready(_boot) && waited++ < 900) yield return null;
            if (!Ready(_boot))
            {
                Debug.LogError("[Shards][Clay] 启动对象没有就绪,黏土试玩入口放弃。");
                yield break;
            }

            _player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = _boot.Tuning.Player,
                Combat = _boot.Combat,
                Displacement = _boot.Displacement,
                Input = _boot.Input,
                Interactions = _boot.Interactions,
                View = _boot.Views,
            }, Vector3.zero, 0f);
            _player.Weapons.Give("weapon.iron_blade");
            _player.Weapons.Give("weapon.rifle");

            _roomIndex = 0;
            if (!string.IsNullOrEmpty(_roomHint))
            {
                for (var i = 0; i < TemplateIds.Length; i++)
                {
                    if (string.Equals(TemplateIds[i], _roomHint, StringComparison.Ordinal) || _roomHint == (i + 1).ToString())
                    {
                        _roomIndex = i;
                        break;
                    }
                }
            }

            EnterRoom(TemplateIds[_roomIndex]);
            Debug.Log($"[Shards][Clay] 试玩入口就绪: {_currentId}。清房后走出口换下一张黏土模板。");
        }

        private static bool Ready(GameBootstrap boot) =>
            boot != null && !boot.StartupFailed && boot.Combat != null && boot.Views != null && boot.Enemies != null
            && boot.Tuning != null && boot.Input != null && boot.Displacement != null && boot.Interactions != null
            && boot.Rendering != null && boot.RoomTemplates != null;

        /// <summary>进入(或重进)一张黏土房间;换房与离房都走"清理-重建",验证不残留。</summary>
        public void EnterRoom(string templateId)
        {
            CleanupRoom();
            var template = ClayLayouts.Resolve(templateId);
            _currentId = templateId;
            var layout = (template as LayoutRoomTemplate)?.Layout;
            _room = template.Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
                Style = slot => ClayDemo.ResolveStyle(_boot, slot),
            });
            var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                foreach (var issue in issues) Debug.LogError($"[Shards][Clay] 房间校验: {issue}");
            }

            var context = _room.CreateViewContext(_player);
            _boot.Views.Enter(_room.ViewMode, context);
            _player.Teleport(_room.PlayerSpawn);
            _player.SnapFacing(Quaternion.Euler(0f, _room.PlayerSpawnYaw, 0f) * Vector3.forward);
            _boot.Enemies.BindRoom(_room);
            _world = new ClayWorld(_boot, _room, layout);
            ClayWorld.ConfigureCamera(_boot.MainCamera);

            _spawnedEnemies = 0;
            if (_room.Function == RoomFunction.Combat)
            {
                var agentTypeId = _boot.Tuning.Rooms.Navigation.AgentTypeId;
                var spawns = _room.EnemySpawns;
                for (var i = 0; i < spawns.Count; i++)
                {
                    _boot.Enemies.Spawn("enemy.clay_lump", spawns[i].Position, agentTypeId);
                    _spawnedEnemies++;
                }
            }

            _boot.Input.SetMode(InputMode.Gameplay);
            _player.Controller.enabled = true;
            _player.Interactor.enabled = true;
            _entered = true;
            _doorCooldown = 1f;
            Debug.Log($"[Shards][Clay] Enter {_currentId} scale={_room.ScaleFactor} bounds={_room.Bounds.size} " +
                $"enemies={_boot.Enemies.AliveCount} props={_world.DecorationCount} mounds={_world.MoundCount} " +
                $"clusters={(layout != null ? layout.MidfieldClusters.Count : 0)}/{_world.MidfieldClustersUsed}");
        }

        private void CleanupRoom()
        {
            _entered = false;
            _world?.Dispose();
            _world = null;
            if (_boot == null) return;
            _boot.Enemies.Clear();
            _boot.Projectiles.ClearAll();
            _room?.Dispose();
            _room = null;
        }

        private void Update()
        {
            if (!_entered || _room == null || _room.IsDisposed) return;
            _world?.Tick(Time.deltaTime);
            _doorCooldown -= Time.deltaTime;

            if (_player.IsDead)
            {
                Debug.Log("[Shards][Clay] 阵亡,原地重整。");
                _player.Unit.SetHealth(_player.MaxHealth);
                EnterRoom(_currentId);
                return;
            }

            if (_doorCooldown > 0f) return;
            if (_room.Function == RoomFunction.Combat && _boot.Enemies.AliveCount != 0) return;
            foreach (var exit in _room.Exits)
            {
                if (Vector3.Distance(_player.Position, exit.StandPosition) < 1.5f)
                {
                    _roomIndex = (_roomIndex + 1) % TemplateIds.Length;
                    EnterRoom(TemplateIds[_roomIndex]);
                    return;
                }
            }
        }

        /// <summary>收窄房条件:战斗房敌人都已清空且冷却已过;非战斗房冷却已过即可。</summary>
        public bool Cleared => _boot != null && _boot.Enemies.AliveCount == 0 && _doorCooldown <= 0f;

        /// <summary>收尾:拆房间、拆玩家、拆自己。测试与关服用。</summary>
        public void Shutdown()
        {
            CleanupRoom();
            _boot?.Views?.Exit();
            if (_player != null)
            {
                if (_player.Unit != null) _player.Unit.SetHealth(0f);
                Destroy(_player.gameObject);
                _player = null;
            }

            if (_running == this) _running = null;
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_running == this) _running = null;
        }
    }
}
