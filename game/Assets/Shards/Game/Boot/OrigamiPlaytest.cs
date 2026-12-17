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
    /// 折纸世界的独立试玩入口:不走局流程,直接把共享模板池里的折纸战斗房搭进当前场景,
    /// 发给玩家初始武器,放出共享敌人表的追兵,挂上纸轻规则,交还键鼠控制。
    /// 启动参数 <c>-shardsOrigami</c>(可选 <c>-shardsOrigamiRoom &lt;模板 id&gt;</c>);
    /// 编辑器里由 Shards 菜单写 <c>Library/OrigamiPlaytest.marker</c> 后进入播放模式触发。
    /// 走到出口且清房后自动进入下一张图;阵亡后原地重整。离房与换房都走完整的清理-重建路径。
    /// </summary>
    public sealed class OrigamiPlaytest : MonoBehaviour
    {
        public const string Argument = "-shardsOrigami";
        public const string RoomArgument = "-shardsOrigamiRoom";
        public const string MarkerRelativePath = "Library/OrigamiPlaytest.marker";
        public const string WorldId = "world.origami";

        private static readonly string[] SpawnPool = { "enemy.chaser", "enemy.shooter" };

        private static OrigamiPlaytest _running;

        private GameBootstrap _boot;
        private string _roomHint;
        private PlayerCharacter _player;
        private Room _room;
        private OrigamiWorld _world;
        private IReadOnlyList<string> _templateIds = Array.Empty<string>();
        private int _roomIndex;
        private string _currentId;
        private List<GameObject> _doorMarkers = new List<GameObject>();
        private readonly List<Material> _markerMaterials = new List<Material>();
        private float _doorCooldown;
        private bool _entered;
        private int _switchCount;

        public bool Entered => _entered;
        public Room Room => _room;
        public string TemplateId => _currentId;
        public PlayerCharacter Player => _player;
        public OrigamiWorld World => _world;
        public int SwitchCount => _switchCount;
        public IReadOnlyList<string> TemplateIds => _templateIds;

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
                Debug.LogWarning("[Shards][Origami] 没有找到可用的启动对象,折纸试玩入口未启动。");
                return;
            }
            Install(boot, LaunchOptions.GetValue(args, RoomArgument));
        }

        /// <summary>在当前启动对象上挂起折纸试玩;已经在跑时什么都不做。</summary>
        public static OrigamiPlaytest Install(GameBootstrap boot, string roomHint = null)
        {
            if (_running != null) return _running;
            var go = new GameObject("Origami Playtest");
            _running = go.AddComponent<OrigamiPlaytest>();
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
                Debug.LogError("[Shards][Origami] 启动对象没有就绪,折纸试玩入口放弃。");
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

            _templateIds = CombatTemplateIds(_boot.RoomTemplates);
            if (_templateIds.Count == 0)
            {
                Debug.LogError("[Shards][Origami] 模板池里没有折纸战斗模板,折纸试玩入口放弃。");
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
            Debug.Log($"[Shards][Origami] 试玩入口就绪: {_currentId}。WASD 移动,空格跳跃,鼠标左键攻击;清房后走出口换下一张图。");
        }

        private static bool Ready(GameBootstrap boot) =>
            boot != null && !boot.StartupFailed && boot.Combat != null && boot.Views != null && boot.Enemies != null
            && boot.Tuning != null && boot.Input != null && boot.Displacement != null && boot.Interactions != null && boot.Rendering != null
            && boot.RoomTemplates != null;

        /// <summary>共享模板池里折纸世界的全部战斗模板 id,按清单顺序。</summary>
        public static IReadOnlyList<string> CombatTemplateIds(IRoomTemplateSource source)
        {
            var ids = new List<string>();
            if (source == null) return ids;
            foreach (var template in source.Templates)
            {
                if (template.World == WorldId && template.Function == Shards.Game.Rooms.RoomFunction.Combat) ids.Add(template.Id);
            }
            return ids;
        }

        /// <summary>进入(或重进)一张折纸房间;换房与离房都走"清理-重建",验证不残留。</summary>
        public void EnterRoom(string templateId)
        {
            CleanupRoom();
            var template = _boot.RoomTemplates.Find(templateId);
            if (template == null)
            {
                Debug.LogError($"[Shards][Origami] 找不到模板 {templateId}。");
                return;
            }
            _currentId = templateId;
            _room = template.Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
            });
            var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                foreach (var issue in issues) Debug.LogError($"[Shards][Origami] 房间校验: {issue}");
            }

            var context = _room.CreateViewContext(_player);
            _boot.Views.Enter(ViewModeId.OverTheShoulder, context);
            _player.Teleport(_room.PlayerSpawn);
            _player.SnapFacing(Quaternion.Euler(0f, _room.PlayerSpawnYaw, 0f) * Vector3.forward);
            _boot.Enemies.BindRoom(_room);
            _world = new OrigamiWorld(_boot, _room, _player);

            var agentTypeId = _boot.Tuning.Rooms.Navigation.AgentTypeId;
            for (var i = 0; i < _room.EnemySpawns.Count; i++)
            {
                var spawn = _room.EnemySpawns[i];
                _boot.Enemies.Spawn(SpawnPool[i % SpawnPool.Length], spawn.Position, agentTypeId);
            }

            BuildDoorMarkers();
            _boot.Input.SetMode(InputMode.Gameplay);
            _player.Controller.enabled = true;
            _player.Interactor.enabled = true;
            _entered = true;
            _doorCooldown = 1f;
            Debug.Log($"[Shards][Origami] Enter {_currentId} layout={_room.TemplateId} scale={_room.ScaleFactor}");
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
            _doorCooldown -= Time.deltaTime;

            if (_player.IsDead)
            {
                Debug.Log("[Shards][Origami] 阵亡,原地重整。");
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
                    _switchCount++;
                    Debug.Log($"[Shards][Origami] Switch {_currentId} -> {_templateIds[_roomIndex]}");
                    EnterRoom(_templateIds[_roomIndex]);
                    return;
                }
            }
        }

        /// <summary>收尾:拆房间、拆玩家、拆自己。测试与关服用。</summary>
        public void Shutdown()
        {
            CleanupRoom();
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

        // ---- 门位标记:入口朱砂金梁,出口靛蓝白梁 ----

        private void BuildDoorMarkers()
        {
            _doorMarkers = BuildDoorMarkers(_room, _markerMaterials);
        }

        /// <summary>门位标记:入口朱砂金梁,出口靛蓝白梁。材质记入 ownedMaterials 供离房释放。</summary>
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

            var entryPost = MarkerMaterial(new Color32(198, 78, 60, 255));
            var entryBeam = MarkerMaterial(new Color32(222, 178, 96, 255));
            var exitPost = MarkerMaterial(new Color32(72, 102, 150, 255));
            var exitBeam = MarkerMaterial(new Color32(247, 242, 230, 255));

            foreach (var door in room.Doors)
            {
                var inward = door.Inward;
                var side = Vector3.Cross(inward, Vector3.up).normalized;
                var rotation = Quaternion.LookRotation(inward, Vector3.up);
                var isEntry = door.Role == RoomDoorRole.Entry;
                for (var s = -1; s <= 1; s += 2)
                {
                    var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    post.name = "Origami Door Post";
                    Destroy(post.GetComponent<Collider>());
                    post.transform.SetPositionAndRotation(door.Position + side * (s * 1.7f) + Vector3.up * 1.7f, rotation);
                    post.transform.localScale = new Vector3(0.35f, 3.4f, 0.35f);
                    post.GetComponent<Renderer>().sharedMaterial = isEntry ? entryPost : exitPost;
                    markers.Add(post);
                }
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
                beam.name = "Origami Door Beam";
                Destroy(beam.GetComponent<Collider>());
                beam.transform.SetPositionAndRotation(door.Position + Vector3.up * 3.55f, rotation);
                beam.transform.localScale = new Vector3(4.1f, 0.4f, 0.4f);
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
