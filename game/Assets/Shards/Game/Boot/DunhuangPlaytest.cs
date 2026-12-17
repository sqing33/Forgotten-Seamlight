using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 敦煌世界的独立试玩入口:不走局流程,直接把内容包里的房间搭进当前场景,
    /// 发给玩家初始武器,放出飘带灵,挂上飞天规则,交还键鼠控制。
    /// 启动参数 <c>-shardsDunhuang</c>(可选 <c>-shardsDunhuangRoom &lt;模板 id&gt;</c>);
    /// 编辑器里由 Shards 菜单写 <c>Library/DunhuangPlaytest.marker</c> 后进入播放模式触发。
    /// 走到出口且清房后自动进入下一张图;阵亡后原地重整。离房与换房都走完整的清理-重建路径。
    /// </summary>
    public sealed class DunhuangPlaytest : MonoBehaviour
    {
        public const string Argument = "-shardsDunhuang";
        public const string RoomArgument = "-shardsDunhuangRoom";
        public const string MarkerRelativePath = "Library/DunhuangPlaytest.marker";

        /// <summary>门标记立柱离门位中线的横向距离（角色尺度，不随房间放大）。</summary>
        public const float DoorPostLateral = 1.7f;

        /// <summary>门标记横梁离地高度（角色尺度，不随房间放大）。</summary>
        public const float DoorBeamHeight = 3.55f;

        private static DunhuangPlaytest _running;

        private GameBootstrap _boot;
        private string _roomHint;
        private PlayerCharacter _player;
        private Room _room;
        private DunhuangWorld _world;
        private IReadOnlyList<string> _templateIds = Array.Empty<string>();
        private int _roomIndex;
        private string _currentId;
        private List<GameObject> _doorMarkers = new List<GameObject>();
        private readonly List<Material> _markerMaterials = new List<Material>();
        private float _doorCooldown;
        private bool _entered;

        public bool Entered => _entered;
        public Room Room => _room;
        public string TemplateId => _currentId;
        public PlayerCharacter Player => _player;
        public DunhuangWorld World => _world;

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
                Debug.LogWarning("[Shards][Dunhuang] 没有找到可用的启动对象,敦煌试玩入口未启动。");
                return;
            }
            Install(boot, LaunchOptions.GetValue(args, RoomArgument));
        }

        /// <summary>在当前启动对象上挂起敦煌试玩;已经在跑时什么都不做。</summary>
        public static DunhuangPlaytest Install(GameBootstrap boot, string roomHint = null)
        {
            if (_running != null) return _running;
            var go = new GameObject("Dunhuang Playtest");
            _running = go.AddComponent<DunhuangPlaytest>();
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
                Debug.LogError("[Shards][Dunhuang] 启动对象没有就绪,敦煌试玩入口放弃。");
                yield break;
            }

            var issues = DunhuangContent.LoadEnemiesInto(_boot.Combat.Content);
            foreach (var issue in issues) Debug.LogWarning($"[Shards][Dunhuang] 敌人表问题: {issue}");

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

            _templateIds = DunhuangLayouts.CombatTemplateIds();
            if (_templateIds.Count == 0)
            {
                Debug.LogError("[Shards][Dunhuang] 内容包里没有战斗模板,敦煌试玩入口放弃。");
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
            Debug.Log($"[Shards][Dunhuang] 试玩入口就绪: {_currentId}。WASD 移动,空格跳跃(按住滑翔),鼠标左键攻击;清房后走出口换下一张图。");
        }

        private static bool Ready(GameBootstrap boot) =>
            boot != null && !boot.StartupFailed && boot.Combat != null && boot.Views != null && boot.Enemies != null
            && boot.Tuning != null && boot.Input != null && boot.Displacement != null && boot.Interactions != null && boot.Rendering != null;

        /// <summary>进入(或重进)一张敦煌房间;换房与离房都走"清理-重建",验证不残留。</summary>
        public void EnterRoom(string templateId)
        {
            CleanupRoom();
            var template = DunhuangLayouts.Resolve(templateId);
            _currentId = templateId;
            _room = template.Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
            });
            var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                foreach (var issue in issues) Debug.LogError($"[Shards][Dunhuang] 房间校验: {issue}");
            }

            var context = _room.CreateViewContext(_player);
            _boot.Views.Enter(ViewModeId.OverTheShoulder, context);
            _player.Teleport(_room.PlayerSpawn);
            _player.SnapFacing(Quaternion.Euler(0f, _room.PlayerSpawnYaw, 0f) * Vector3.forward);
            _boot.Enemies.BindRoom(_room);
            _world = new DunhuangWorld(_boot, _room, _player, template.Layout);

            var agentTypeId = _boot.Tuning.Rooms.Navigation.AgentTypeId;
            foreach (var spawn in _room.EnemySpawns)
            {
                _boot.Enemies.Spawn(DunhuangContent.RibbonEnemyId, spawn.Position, agentTypeId);
            }

            BuildDoorMarkers();
            _boot.Input.SetMode(InputMode.Gameplay);
            _player.Controller.enabled = true;
            _player.Interactor.enabled = true;
            _entered = true;
            _doorCooldown = 1f;
            Debug.Log($"[Shards][Dunhuang] Enter {_currentId} layout={_room.TemplateId}");
        }

        private void CleanupRoom()
        {
            _entered = false;
            _world?.Dispose();
            _world = null;
            DestroyDoorMarkers();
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
                Debug.Log("[Shards][Dunhuang] 阵亡,原地重整。");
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

        // ---- 门位标记:入口朱砂金梁,出口石青白梁 ----

        private void BuildDoorMarkers()
        {
            _doorMarkers = BuildDoorMarkers(_room, _markerMaterials);
        }

        /// <summary>门位标记:入口朱砂金梁,出口石青白梁。试玩入口与截图点共用;材质记入 ownedMaterials 供离房释放。</summary>
        public static List<GameObject> BuildDoorMarkers(Room room, List<Material> ownedMaterials)
        {
            var markers = new List<GameObject>();
            if (room == null) return markers;
            Material MarkerMaterial(Color color)
            {
                var primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var template = primitive.GetComponent<Renderer>().sharedMaterial;
                var material = new Material(template) { color = color };
                ownedMaterials.Add(material);
                Destroy(primitive);
                return material;
            }

            var entryPost = MarkerMaterial(new Color32(176, 72, 54, 255));
            var entryBeam = MarkerMaterial(new Color32(212, 166, 84, 255));
            var exitPost = MarkerMaterial(new Color32(66, 104, 156, 255));
            var exitBeam = MarkerMaterial(new Color32(238, 230, 208, 255));

            foreach (var door in room.Doors)
            {
                var inward = door.Inward;
                var side = Vector3.Cross(inward, Vector3.up).normalized;
                var rotation = Quaternion.LookRotation(inward, Vector3.up);
                var isEntry = door.Role == RoomDoorRole.Entry;
                for (var s = -1; s <= 1; s += 2)
                {
                    var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    post.name = "Dunhuang Door Post";
                    Destroy(post.GetComponent<Collider>());
                    post.transform.SetPositionAndRotation(door.Position + side * (s * DoorPostLateral) + Vector3.up * DoorPostLateral, rotation);
                    post.transform.localScale = new Vector3(0.35f, DoorPostLateral * 2f, 0.35f);
                    post.GetComponent<Renderer>().sharedMaterial = isEntry ? entryPost : exitPost;
                    markers.Add(post);
                }
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
                beam.name = "Dunhuang Door Beam";
                Destroy(beam.GetComponent<Collider>());
                beam.transform.SetPositionAndRotation(door.Position + Vector3.up * DoorBeamHeight, rotation);
                beam.transform.localScale = new Vector3(DoorPostLateral * 2f + 0.7f, 0.4f, 0.4f);
                beam.GetComponent<Renderer>().sharedMaterial = isEntry ? entryBeam : exitBeam;
                markers.Add(beam);
            }

            return markers;
        }

        private void DestroyDoorMarkers()
        {
            foreach (var go in _doorMarkers)
            {
                if (go != null) Destroy(go);
            }
            _doorMarkers.Clear();
            foreach (var material in _markerMaterials)
            {
                if (material != null) Destroy(material);
            }
            _markerMaterials.Clear();
        }

        private void OnDestroy()
        {
            if (_running == this) _running = null;
        }
    }
}
