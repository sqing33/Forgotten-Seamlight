using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 蓝图制图世界的独立试玩入口:不走局流程,直接把本世界的战斗房模板(已按比例因子放大)搭进当前场景,
    /// 换上蓝底白线的工程图画风与网格地面布景,发给玩家初始武器,放出共享敌人池里的三种通用敌人,交还键鼠控制。
    /// 启动参数 <c>-shardsBlueprint</c>(可选 <c>-shardsBlueprintRoom &lt;模板 id|序号&gt;</c>);
    /// 编辑器里在 <c>Library/BlueprintPlaytest.marker</c> 放一个文件后进入播放模式也会触发(未新增菜单项)。
    /// 走到出口且清房后自动进入下一张图;阵亡后原地重整。离房与换房都走完整的清理-还原-重建路径。
    /// </summary>
    public sealed class BlueprintPlaytest : MonoBehaviour
    {
        public const string Argument = "-shardsBlueprint";
        public const string RoomArgument = "-shardsBlueprintRoom";
        public const string MarkerRelativePath = "Library/BlueprintPlaytest.marker";

        private static readonly string[] EnemyCycle = { "enemy.chaser", "enemy.shooter", "enemy.charger" };

        private static BlueprintPlaytest _running;

        private GameBootstrap _boot;
        private string _roomHint;
        private PlayerCharacter _player;
        private Room _room;
        private BlueprintWorld _world;
        private IReadOnlyList<string> _templateIds = Array.Empty<string>();
        private int _roomIndex;
        private string _currentId;
        private float _doorCooldown;
        private bool _entered;

        public bool Entered => _entered;
        public Room Room => _room;
        public string TemplateId => _currentId;
        public PlayerCharacter Player => _player;
        public BlueprintWorld World => _world;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInstall()
        {
            var args = Environment.GetCommandLineArgs();
            var wanted = LaunchOptions.HasFlag(args, Argument);
            if (!wanted && Application.isEditor)
            {
                var marker = Path.GetFullPath(Path.Combine(Application.dataPath, "..", MarkerRelativePath));
                if (File.Exists(marker))
                {
                    File.Delete(marker);
                    wanted = true;
                }
            }
            if (!wanted) return;
            var boot = FindFirstObjectByType<GameBootstrap>();
            if (boot == null || boot.StartupFailed)
            {
                Debug.LogWarning("[Shards][Blueprint] 没有找到可用的启动对象,蓝图试玩入口未启动。");
                return;
            }
            Install(boot, LaunchOptions.GetValue(args, RoomArgument));
        }

        /// <summary>在当前启动对象上挂起蓝图试玩;已经在跑时什么都不做。</summary>
        public static BlueprintPlaytest Install(GameBootstrap boot, string roomHint = null)
        {
            if (_running != null) return _running;
            var go = new GameObject("Blueprint Playtest");
            _running = go.AddComponent<BlueprintPlaytest>();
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
                Debug.LogError("[Shards][Blueprint] 启动对象没有就绪,蓝图试玩入口放弃。");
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

            _templateIds = BlueprintContent.TemplateIds;
            if (_templateIds.Count == 0)
            {
                Debug.LogError("[Shards][Blueprint] 内容包里没有战斗模板,蓝图试玩入口放弃。");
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
            Debug.Log($"[Shards][Blueprint] 试玩入口就绪: {_currentId}。WASD 移动,空格跳跃,鼠标左键攻击;清房后走出口换下一张图。");
        }

        private static bool Ready(GameBootstrap boot) =>
            boot != null && !boot.StartupFailed && boot.Combat != null && boot.Views != null && boot.Enemies != null
            && boot.Tuning != null && boot.Input != null && boot.Displacement != null && boot.Interactions != null
            && boot.Rendering != null && boot.RoomTemplates != null;

        /// <summary>进入(或重进)一张蓝图制图房间;换房与离房都走"清理-还原-重建",验证不残留。</summary>
        public void EnterRoom(string templateId)
        {
            CleanupRoom();
            var template = _boot.RoomTemplates.Find(templateId) as LayoutRoomTemplate;
            if (template == null)
            {
                Debug.LogError($"[Shards][Blueprint] 找不到模板 {templateId},无法进入。");
                return;
            }

            _currentId = templateId;
            _boot.Rendering.Style.SetProfile(BlueprintStyles.Profile);
            _room = template.Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
                Style = slot => _boot.Rendering.Style.GetMaterial(MapSlot(slot)),
            });
            var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                foreach (var issue in issues) Debug.LogError($"[Shards][Blueprint] 房间校验: {issue}");
            }

            var context = _room.CreateViewContext(_player);
            _boot.Views.Enter(ViewModeId.OverTheShoulder, context);
            _player.Teleport(_room.PlayerSpawn);
            _player.SnapFacing(Quaternion.Euler(0f, _room.PlayerSpawnYaw, 0f) * Vector3.forward);
            _boot.Enemies.BindRoom(_room);
            _world = new BlueprintWorld(_boot, _room, template.Layout, unchecked((ulong)(_roomIndex + 1)));

            var agentTypeId = _boot.Tuning.Rooms.Navigation.AgentTypeId;
            var spawns = _room.EnemySpawns;
            for (var i = 0; i < spawns.Count; i++)
            {
                _boot.Enemies.Spawn(EnemyCycle[i % EnemyCycle.Length], spawns[i].Position, agentTypeId);
            }

            _boot.Input.SetMode(InputMode.Gameplay);
            _player.Controller.enabled = true;
            _player.Interactor.enabled = true;
            _entered = true;
            _doorCooldown = 1f;
            Debug.Log($"[Shards][Blueprint] Enter {_currentId} layout={_room.TemplateId} scale={_room.ScaleFactor} " +
                      $"bounds={_room.Bounds.size} spawns={spawns.Count} decor={_world.Scenery?.DecorCount ?? 0}");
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
            _boot.Rendering.Style.SetProfile(WorldStyles.CreatePastoral());
        }

        private void Update()
        {
            if (!_entered || _room == null || _room.IsDisposed) return;
            _world?.Tick(Time.deltaTime);
            _doorCooldown -= Time.deltaTime;

            if (_player.IsDead)
            {
                Debug.Log("[Shards][Blueprint] 阵亡,原地重整。");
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

        /// <summary>收尾:拆布景与网格地面、拆房间、还原画风、拆玩家、拆自己。测试与关服用。</summary>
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

        private static StyleSlot MapSlot(string slot)
        {
            switch (slot)
            {
                case RoomStyleSlots.Ground: return StyleSlot.Ground;
                case RoomStyleSlots.Wall: return StyleSlot.Wall;
                case RoomStyleSlots.Cover: return StyleSlot.Wood;
                case RoomStyleSlots.Platform: return StyleSlot.Platform;
                default: return StyleSlot.Prop;
            }
        }

        private void OnDestroy()
        {
            if (_running == this) _running = null;
        }
    }
}
