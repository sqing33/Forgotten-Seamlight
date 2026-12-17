using System;
using System.Collections;
using Shards.Game.Combat;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 黏土世界独立试玩入口:Shards.exe -shardsClayDemo [模板id](缺省 clay.ots.combat.kiln)。
    /// 编辑器里给 Main 场景加同样启动参数也能直接进。搭好黏土房间、形变规则、玩家与泥团敌人,
    /// 走正式流程同一套视角过渡;不是一局游戏,不写存档。
    /// 自动安装挂在 RuntimeInitializeOnLoadMethod 上,不改公共启动装配。
    /// </summary>
    [DefaultExecutionOrder(1050)]
    [DisallowMultipleComponent]
    public sealed class ClayDemo : MonoBehaviour
    {
        public const string Argument = "-shardsClayDemo";
        public const string DefaultTemplate = "clay.ots.combat.kiln";

        private GameBootstrap _boot;
        private Room _room;
        private ClayWorld _world;
        private PlayerCharacter _player;
        private bool _ready;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInstall()
        {
            var args = Environment.GetCommandLineArgs();
            if (!LaunchOptions.HasFlag(args, Argument)) return;
            var boot = UnityEngine.Object.FindFirstObjectByType<GameBootstrap>();
            if (boot == null)
            {
                Debug.LogError("[Shards][Clay] " + Argument + ":场景里没有 GameBootstrap,演示未安装。");
                return;
            }
            if (boot.StartupFailed) return;
            var id = LaunchOptions.GetValue(args, Argument);
            if (string.IsNullOrWhiteSpace(id) || id.StartsWith("-", StringComparison.Ordinal)) id = DefaultTemplate;
            boot.gameObject.AddComponent<ClayDemo>().Begin(boot, id);
        }

        public void Begin(GameBootstrap boot, string templateId)
        {
            _boot = boot;
            StartCoroutine(Setup(templateId));
        }

        private IEnumerator Setup(string templateId)
        {
            // 等启动对象完成首帧装配,再关掉主菜单接管现场。
            yield return null;
            yield return null;
            try
            {
                _boot.Ui.CloseAllModals();
                // 黏土条目与本地化键来自 Clay/data 增量:先生成泥团敌人之前注入内容库。
                ClayContent.Apply(_boot);
                var template = ClayLayouts.Resolve(templateId);
                _room = template.Build(new RoomBuildContext
                {
                    Config = _boot.Tuning.Rooms,
                    Parent = _boot.transform,
                    Style = slot => ResolveStyle(_boot, slot),
                });
                var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
                if (issues.Count > 0)
                {
                    throw new InvalidOperationException($"黏土房间 {templateId} 没有通过校验:\n  " + string.Join("\n  ", issues));
                }

                _player = PlayerFactory.Create(new PlayerDependencies
                {
                    Config = _boot.Tuning.Player,
                    Input = _boot.Input,
                    Displacement = _boot.Displacement,
                    Combat = _boot.Combat,
                    Interactions = _boot.Interactions,
                    // 与正式流程一致:ViewModeController 本身就是游玩视角,移动基向从它来。
                    View = _boot.Views,
                }, _room.PlayerSpawn, _room.PlayerSpawnYaw);
                _player.Weapons.Give("weapon.iron_blade");
                _player.Weapons.Give("weapon.rifle");

                _world = new ClayWorld(_boot, _room, (template as LayoutRoomTemplate)?.Layout);
                _boot.Enemies.BindRoom(_room);
                var spawns = _room.EnemySpawns;
                var count = Mathf.Min(4, spawns.Count);
                for (var i = 0; i < count; i++)
                {
                    _boot.Enemies.Spawn("enemy.clay_lump", spawns[(i * spawns.Count) / Mathf.Max(1, count)].Position);
                }

                _boot.Transitions.Begin(template.ViewMode, _room.CreateViewContext(_player), null);
                _boot.Transitions.WhenFinished(() =>
                {
                    if (_player == null || !this) return;
                    _player.Controller.enabled = true;
                    _player.Interactor.enabled = true;
                    _boot.Input.SetMode(InputMode.Gameplay);
                    ClayScenery.ConfigureCamera(_boot.MainCamera);
                    _ready = true;
                    Debug.Log($"[Shards][Clay] 试玩就绪 {templateId}:连续命中同一目标叠形变(+10%/层,上限 {ClayWorld.Limit} 层),停手 2.5 秒回弹;泥团随层数压扁,射界随之打开。");
                });
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                enabled = false;
            }
        }

        /// <summary>房间材质槽到当前风格档案的映射;与正式流程同一套接缝。</summary>
        internal static Material ResolveStyle(GameBootstrap boot, string slot) => boot.Rendering.Style.GetMaterial(slot switch
        {
            RoomStyleSlots.Ground => StyleSlot.Ground,
            RoomStyleSlots.Wall => StyleSlot.Wall,
            RoomStyleSlots.Cover => StyleSlot.Wood,
            RoomStyleSlots.Platform => StyleSlot.Platform,
            _ => StyleSlot.Prop,
        });

        private void Update()
        {
            if (_ready && _world != null) _world.Tick(Time.deltaTime);
        }

        /// <summary>测试观察口:就绪状态与其管理的现场对象,只读不干预流程。测试程序集无 InternalsVisibleTo,故为 public。</summary>
        public bool Ready => _ready;
        public Room Room => _room;
        public ClayWorld World => _world;
        public PlayerCharacter Player => _player;

        private void OnDestroy()
        {
            // 照正式流程 Retire 的顺序收尾:先停过渡与视角(rig 还追着玩家跑,玩家先销毁会报 MissingReference),
            // 再清规则、敌人与房间,最后销毁玩家对象(角色动画驱动与战斗单位都订阅着事件)。
            _boot.Transitions.Abort();
            _world?.Dispose();
            _world = null;
            _boot.Enemies.Clear();
            _boot.Projectiles.ClearAll();
            if (_room != null)
            {
                _room.Dispose();
                _room = null;
            }
            _boot.Views.Exit();
            // 输入模式还原:进房时切到 Gameplay,离房回 UI,和正式流程 Retire 一致。
            _boot.Input.SetMode(InputMode.Ui);
            if (_player != null)
            {
                // 携带武器的订阅(瞄准增伤、开火等)挂在共享构筑上:离房按来源退订,和 RunState 收尾同一思路。
                var inventory = _player.Weapons.Inventory;
                if (inventory != null)
                {
                    foreach (var carried in inventory.GetCarried())
                    {
                        _boot.Combat.Bus.UnsubscribeSource(carried);
                    }
                }
                UnityEngine.Object.Destroy(_player.gameObject);
                _player = null;
            }
        }
    }
}
