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
    /// 刺绣织锦世界的独立试玩入口:不走局流程,直接把三张战斗房按固定顺序搭进当前场景,
    /// 发给玩家初始武器,挂上"静织"规则,交还键鼠控制。
    /// 启动参数 <c>-shardsEmbroidery</c>(可选 <c>-shardsEmbroideryRoom &lt;模板 id 或序号 1..3&gt;</c>)。
    /// 走到出口且清房后自动进入下一张图(三张循环);离房与换房都走完整的清理-重建路径。
    /// </summary>
    public sealed class EmbroideryPlaytest : MonoBehaviour
    {
        public const string Argument = "-shardsEmbroidery";
        public const string RoomArgument = "-shardsEmbroideryRoom";

        /// <summary>试玩入口放出的通用敌人(共享敌人池,不新增本世界敌人)。</summary>
        private const string EnemyId = "enemy.chaser";

        private static EmbroideryPlaytest _running;
        private static readonly string[] Maps =
        {
            "embroidery.ots.combat.embroidery-court",
            "embroidery.ots.combat.loom-workshop",
            "embroidery.ots.combat.drying-yard",
        };

        private GameBootstrap _boot;
        private string _roomHint;
        private PlayerCharacter _player;
        private Room _room;
        private EmbroideryWorld _world;
        private int _roomIndex;
        private string _currentId;
        private float _doorCooldown;
        private bool _entered;

        public bool Entered => _entered;
        public Room Room => _room;
        public string TemplateId => _currentId;
        public PlayerCharacter Player => _player;
        public EmbroideryWorld World => _world;
        public int RoomIndex => _roomIndex;
        public static IReadOnlyList<string> TemplateIds => Maps;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInstall()
        {
            var args = Environment.GetCommandLineArgs();
            if (!LaunchOptions.HasFlag(args, Argument)) return;
            var boot = FindFirstObjectByType<GameBootstrap>();
            if (boot == null || boot.StartupFailed)
            {
                Debug.LogWarning("[Shards][Embroidery] 没有找到可用的启动对象,刺绣织锦试玩入口未启动。");
                return;
            }
            Install(boot, LaunchOptions.GetValue(args, RoomArgument));
        }

        /// <summary>在当前启动对象上挂起刺绣织锦试玩;已经在跑时什么都不做。</summary>
        public static EmbroideryPlaytest Install(GameBootstrap boot, string roomHint = null)
        {
            if (_running != null) return _running;
            var go = new GameObject("Embroidery Playtest");
            _running = go.AddComponent<EmbroideryPlaytest>();
            _running._boot = boot;
            _running._roomHint = roomHint;
            _running.StartCoroutine(_running.Setup());
            return _running;
        }

        private IEnumerator Setup()
        {
            var waited = 0;
            while (!Ready(_boot) && waited++ < 900) yield return null;
            if (!Ready(_boot))
            {
                Debug.LogError("[Shards][Embroidery] 启动对象没有就绪,刺绣织锦试玩入口放弃。");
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
            _player.Unit.Invincibility.Add(Argument);

            if (!string.IsNullOrEmpty(_roomHint))
            {
                for (var i = 0; i < Maps.Length; i++)
                {
                    if (string.Equals(Maps[i], _roomHint, StringComparison.Ordinal) || _roomHint == (i + 1).ToString())
                    {
                        _roomIndex = i;
                        break;
                    }
                }
            }
            EnterRoom(Maps[_roomIndex]);
            Debug.Log($"[Shards][Embroidery] 试玩入口就绪: {_currentId}。WASD 移动,鼠标左键攻击;站定 0.8 秒进入静织;清房后走出口换下一张图。");
        }

        private static bool Ready(GameBootstrap boot) =>
            boot != null && !boot.StartupFailed && boot.Combat != null && boot.Views != null && boot.Enemies != null
            && boot.Tuning != null && boot.Input != null && boot.Displacement != null && boot.Interactions != null && boot.Rendering != null;

        /// <summary>进入(或重进)一张刺绣织锦房间;换房与离房都走"清理-重建",验证不残留。</summary>
        public void EnterRoom(string templateId)
        {
            CleanupRoom();
            var template = _boot.RoomTemplates.Find(templateId);
            if (template == null) throw new InvalidOperationException("找不到刺绣织锦模板 " + templateId);
            _currentId = templateId;
            _room = template.Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
            });
            var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
            foreach (var issue in issues)
            {
                Debug.LogError($"[Shards][Embroidery] 房间校验: {issue}");
            }

            var context = _room.CreateViewContext(_player);
            _boot.Views.Enter(ViewModeId.OverTheShoulder, context);
            _player.Teleport(_room.PlayerSpawn);
            _player.SnapFacing(Quaternion.Euler(0f, _room.PlayerSpawnYaw, 0f) * Vector3.forward);
            _boot.Enemies.BindRoom(_room);
            _world = new EmbroideryWorld(_boot, _room, _player);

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
            Debug.Log($"[Shards][Embroidery] Enter {_currentId} layout={_room.TemplateId} scale={_room.ScaleFactor} spawns={_room.EnemySpawns.Count} bounds={_room.Bounds.size}");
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
                Debug.Log("[Shards][Embroidery] 阵亡,原地重整。");
                _player.Unit.SetHealth(_player.MaxHealth);
                EnterRoom(_currentId);
                return;
            }

            if (_doorCooldown > 0f || _boot.Enemies.AliveCount != 0) return;
            foreach (var exit in _room.Exits)
            {
                if (Vector3.Distance(_player.Position, exit.StandPosition) < 1.5f)
                {
                    _roomIndex = (_roomIndex + 1) % Maps.Length;
                    EnterRoom(Maps[_roomIndex]);
                    return;
                }
            }
        }

        /// <summary>收尾:拆房间、拆玩家、拆自己。测试与关服用。</summary>
        public void Shutdown()
        {
            CleanupRoom();
            // 先退视角档再拆玩家:ViewModeController 的主体判空走接口引用,
            // 玩家销毁后它会每帧抛 MissingReferenceException,污染后续用例的日志。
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
    }
}
