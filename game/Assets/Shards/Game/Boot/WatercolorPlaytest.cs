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
    /// 水彩世界的独立试玩入口:不走局流程,直接从共享模板池搭水彩战斗房(按比例因子 ×5 放大),
    /// 切到水彩风格档案、挂上按面积/周长生成的水彩布景、发给玩家初始武器、在出现点放出通用敌人,交还键鼠控制。
    /// 启动参数 <c>-shardsWatercolor</c>(可选 <c>-shardsWatercolorRoom &lt;模板 id&gt;</c>);清空敌人后走到出口自动换到下一张水彩图。
    /// 入房、清房、换房都走完整的清理-重建路径,定向用例据此验证。
    /// </summary>
    public sealed class WatercolorPlaytest : MonoBehaviour
    {
        public const string Argument = "-shardsWatercolor";
        public const string RoomArgument = "-shardsWatercolorRoom";

        /// <summary>水彩世界的三个战斗房模板(共享模板池里的布局 id)。</summary>
        public static readonly string[] TemplateIds =
        {
            "watercolor.ots.combat.rainpark",
            "watercolor.ots.combat.lotuswalk",
            "watercolor.ots.combat.teahill",
        };

        // 不改共享敌人池:用现行四个通用敌人轮换。
        private static readonly string[] EnemyIds =
        {
            "enemy.chaser", "enemy.shooter", "enemy.charger", "enemy.fluff",
        };

        private static WatercolorPlaytest _running;

        private GameBootstrap _boot;
        private string _roomHint;
        private PlayerCharacter _player;
        private Room _room;
        private WatercolorWorld _world;
        private int _roomIndex;
        private string _currentId;
        private float _doorCooldown;
        private bool _entered;

        public bool Entered => _entered;
        public Room Room => _room;
        public string TemplateId => _currentId;
        public PlayerCharacter Player => _player;
        public WatercolorWorld World => _world;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInstall()
        {
            var args = Environment.GetCommandLineArgs();
            if (!LaunchOptions.HasFlag(args, Argument)) return;
            var boot = FindFirstObjectByType<GameBootstrap>();
            if (boot == null || boot.StartupFailed)
            {
                Debug.LogWarning("[Shards][Watercolor] 没有找到可用的启动对象,水彩试玩入口未启动。");
                return;
            }

            Install(boot, LaunchOptions.GetValue(args, RoomArgument));
        }

        /// <summary>在当前启动对象上挂起水彩试玩;已经在跑时什么都不做。</summary>
        public static WatercolorPlaytest Install(GameBootstrap boot, string roomHint = null)
        {
            if (_running != null) return _running;
            var go = new GameObject("Watercolor Playtest");
            _running = go.AddComponent<WatercolorPlaytest>();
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
                Debug.LogError("[Shards][Watercolor] 启动对象没有就绪,水彩试玩入口放弃。");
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
            Debug.Log($"[Shards][Watercolor] 试玩入口就绪: {_currentId}。WASD 移动,鼠标左键攻击;清房后走出口换下一张水彩图。");
        }

        private static bool Ready(GameBootstrap boot) =>
            boot != null && !boot.StartupFailed && boot.Combat != null && boot.Views != null && boot.Enemies != null
            && boot.Tuning != null && boot.Input != null && boot.Displacement != null && boot.Interactions != null && boot.Rendering != null
            && boot.RoomTemplates != null;

        /// <summary>进入(或重进)一张水彩房间;换房与离房都走"清理-重建",验证不残留。</summary>
        public void EnterRoom(string templateId)
        {
            CleanupRoom();
            var template = _boot.RoomTemplates.Find(templateId);
            if (template == null)
            {
                Debug.LogError($"[Shards][Watercolor] 共享模板池里没有 {templateId}。");
                return;
            }

            _currentId = templateId;
            _boot.Rendering.Style.SetProfile(WatercolorStyles.Profile);
            if (_boot.MainCamera != null) _boot.Rendering.Style.ConfigureCamera(_boot.MainCamera);
            _room = template.Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
                Style = ResolveStyle,
            });
            var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                foreach (var issue in issues) Debug.LogError($"[Shards][Watercolor] 房间校验: {issue}");
            }

            var context = _room.CreateViewContext(_player);
            _boot.Views.Enter(_room.ViewMode, context);
            _player.Teleport(_room.PlayerSpawn);
            _player.SnapFacing(Quaternion.Euler(0f, _room.PlayerSpawnYaw, 0f) * Vector3.forward);
            _boot.Enemies.BindRoom(_room);
            _world = new WatercolorWorld(_boot, _room, (template as LayoutRoomTemplate)?.Layout);

            var agentTypeId = _boot.Tuning.Rooms.Navigation.AgentTypeId;
            var spawns = _room.EnemySpawns;
            for (var i = 0; i < spawns.Count; i++)
            {
                _boot.Enemies.Spawn(EnemyIds[i % EnemyIds.Length], spawns[i].Position, agentTypeId);
            }

            _boot.Input.SetMode(InputMode.Gameplay);
            _player.Controller.enabled = true;
            _player.Interactor.enabled = true;
            _entered = true;
            _doorCooldown = 1f;
            Debug.Log($"[Shards][Watercolor] Enter {_currentId} scale={_room.ScaleFactor} bounds={_room.Bounds.size} enemies={_boot.Enemies.AliveCount} decorations={_world.DecorationCount}");
        }

        private Material ResolveStyle(string slot) => _boot.Rendering.Style.GetMaterial(slot switch
        {
            RoomStyleSlots.Ground => StyleSlot.Ground,
            RoomStyleSlots.Wall => StyleSlot.Wall,
            RoomStyleSlots.Cover => StyleSlot.Wood,
            RoomStyleSlots.Platform => StyleSlot.Platform,
            _ => StyleSlot.Prop,
        });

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
                Debug.Log("[Shards][Watercolor] 阵亡,原地重整。");
                _player.Unit.SetHealth(_player.MaxHealth);
                EnterRoom(_currentId);
                return;
            }

            if (_doorCooldown > 0f || _boot.Enemies.AliveCount != 0) return;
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

        /// <summary>收紧房条件:敌人都已清空且冷却已过。</summary>
        public bool Cleared => _boot != null && _boot.Enemies.AliveCount == 0 && _doorCooldown <= 0f;

        /// <summary>收尾:拆房间、拆玩家、还原风格档案、拆自己。测试与关服用。</summary>
        public void Shutdown()
        {
            CleanupRoom();
            _boot?.Rendering?.Style?.SetProfile(WorldStyles.CreatePastoral());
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
