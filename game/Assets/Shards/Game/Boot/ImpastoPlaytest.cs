using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 油画厚涂世界的独立试玩入口:不走局流程,直接把本世界的战斗房模板(按目录顺序)搭进当前场景,
    /// 涂上厚涂场景、发给玩家初始武器、按房间的出现点放出共享敌人池的基础敌人,交还键鼠控制。
    /// 启动参数 <c>-shardsImpasto</c>(可选 <c>-shardsImpastoRoom &lt;模板 id 或序号&gt;</c>)。
    /// 清房后走到出口站立点附近自动进入下一张图;阵亡后原地重整。离房与换房都走完整的清理-重建路径。
    /// </summary>
    public sealed class ImpastoPlaytest : MonoBehaviour
    {
        public const string Argument = "-shardsImpasto";
        public const string RoomArgument = "-shardsImpastoRoom";
        public const string WorldId = "world.impasto";
        public const string EnemyId = "enemy.chaser";

        private static ImpastoPlaytest _running;

        private GameBootstrap _boot;
        private string _roomHint;
        private PlayerCharacter _player;
        private Room _room;
        private ImpastoWorld _world;
        private IReadOnlyList<string> _templateIds = Array.Empty<string>();
        private int _roomIndex;
        private string _currentId;
        private float _doorCooldown;
        private bool _entered;

        public bool Entered => _entered;
        public Room Room => _room;
        public string TemplateId => _currentId;
        public PlayerCharacter Player => _player;
        public ImpastoWorld World => _world;
        public IReadOnlyList<string> TemplateIds => _templateIds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInstall()
        {
            if (!LaunchOptions.HasFlag(Environment.GetCommandLineArgs(), Argument)) return;
            var boot = FindFirstObjectByType<GameBootstrap>();
            if (boot == null || boot.StartupFailed)
            {
                Debug.LogWarning("[Shards][Impasto] 没有找到可用的启动对象,厚涂试玩入口未启动。");
                return;
            }

            Install(boot, LaunchOptions.GetValue(Environment.GetCommandLineArgs(), RoomArgument));
        }

        /// <summary>在当前启动对象上挂起厚涂试玩;已经在跑时什么都不做。</summary>
        public static ImpastoPlaytest Install(GameBootstrap boot, string roomHint = null)
        {
            if (_running != null) return _running;
            var go = new GameObject("Impasto Playtest");
            _running = go.AddComponent<ImpastoPlaytest>();
            _running._boot = boot;
            _running._roomHint = roomHint;
            _running.StartCoroutine(_running.Setup());
            return _running;
        }

        private static bool Ready(GameBootstrap boot) =>
            boot != null && !boot.StartupFailed && boot.Combat != null && boot.Views != null && boot.Enemies != null
            && boot.Tuning != null && boot.Input != null && boot.Displacement != null && boot.Interactions != null && boot.Rendering != null;

        private IEnumerator Setup()
        {
            var waited = 0;
            while (!Ready(_boot) && waited++ < 900) yield return null;
            if (!Ready(_boot))
            {
                Debug.LogError("[Shards][Impasto] 启动对象没有就绪,厚涂试玩入口放弃。");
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

            var ids = new List<string>();
            foreach (var template in _boot.RoomTemplates.Templates)
            {
                if (template.World == WorldId && template.Function == RoomFunction.Combat) ids.Add(template.Id);
            }

            _templateIds = ids;
            if (_templateIds.Count == 0)
            {
                Debug.LogError("[Shards][Impasto] 模板目录里没有厚涂战斗房,厚涂试玩入口放弃。");
                yield break;
            }

            _roomIndex = 0;
            if (!string.IsNullOrEmpty(_roomHint))
            {
                for (var i = 0; i < _templateIds.Count; i++)
                {
                    if (string.Equals(_templateIds[i], _roomHint, StringComparison.Ordinal) || _roomHint == (i + 1).ToString())
                    {
                        _roomIndex = i;
                        break;
                    }
                }
            }

            EnterRoom(_templateIds[_roomIndex]);
            Debug.Log($"[Shards][Impasto] 试玩入口就绪: {_currentId}。WASD 移动,空格跳跃,鼠标左键攻击;清房后走出口换下一张图。");
        }

        /// <summary>进入(或重进)一张厚涂房间;换房与离房都走"清理-重建",验证不残留。</summary>
        public void EnterRoom(string templateId)
        {
            CleanupRoom();
            var template = _boot.RoomTemplates.Find(templateId);
            if (template == null) throw new InvalidOperationException($"未找到厚涂房间模板 {templateId}。");
            _currentId = templateId;
            _room = template.Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
            });
            var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                foreach (var issue in issues) Debug.LogError($"[Shards][Impasto] 房间校验: {issue}");
            }

            var context = _room.CreateViewContext(_player);
            _boot.Views.Enter(_room.ViewMode, context);
            _player.Teleport(_room.PlayerSpawn);
            _player.SnapFacing(Quaternion.Euler(0f, _room.PlayerSpawnYaw, 0f) * Vector3.forward);
            _boot.Enemies.BindRoom(_room);
            _world = new ImpastoWorld(_boot, _room);

            var agentTypeId = _boot.Tuning.Rooms.Navigation.AgentTypeId;
            foreach (var spawn in _room.EnemySpawns)
            {
                _boot.Enemies.Spawn(EnemyId, spawn.Position, agentTypeId);
            }

            _boot.Input.SetMode(InputMode.Gameplay);
            _player.Controller.enabled = true;
            _player.Interactor.enabled = true;
            _entered = true;
            _doorCooldown = 1f;
            Debug.Log($"[Shards][Impasto] Enter {_currentId} layout={_room.TemplateId} scale={_room.ScaleFactor}");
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
                Debug.Log("[Shards][Impasto] 阵亡,原地重整。");
                _player.Unit.SetHealth(_player.MaxHealth);
                EnterRoom(_currentId);
                return;
            }

            if (_doorCooldown > 0f || _boot.Enemies.AliveCount != 0) return;
            foreach (var exit in _room.Exits)
            {
                if (Vector3.Distance(_player.Position, exit.StandPosition) < 1.5f)
                {
                    _roomIndex = (_roomIndex + 1) % _templateIds.Count;
                    EnterRoom(_templateIds[_roomIndex]);
                    return;
                }
            }
        }

        /// <summary>收尾:拆房间、拆玩家、拆自己。测试与关服用。</summary>
        public void Shutdown()
        {
            CleanupRoom();
            // 先退视角档再拆玩家:ViewModeController 的主体判空走接口引用,玩家销毁后会每帧抛 MissingReferenceException。
            _boot.Views?.Exit();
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
