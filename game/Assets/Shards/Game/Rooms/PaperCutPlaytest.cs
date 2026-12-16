using System;
using Shards.Core.Data;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 剪纸世界的独立试玩入口:Shards.exe -shardsPapercut [模板 id](缺省 papercut.ots.combat.foldgate)。
    /// 不是一局游戏:直接搭出指定模板的房间,挂上分层规则与剪纸布景,把玩家放在出生点交出控制,
    /// 并在每个敌人出现点放一只纸梭。日志打 [PaperCut] READY / CLEARED,便于自动化核对。
    /// </summary>
    [DefaultExecutionOrder(1100)]
    public sealed class PaperCutPlaytest : MonoBehaviour
    {
        public const string Argument = "-shardsPapercut";
        public const string DefaultTemplate = "papercut.ots.combat.foldgate";
        private const int MaxEnemies = 12;

        private GameBootstrap _boot;
        private int _expected;
        private int _defeated;

        public Room Room { get; private set; }

        public PaperCutWorld World { get; private set; }

        public PlayerCharacter Player { get; private set; }

        public int SpawnedEnemies => _expected;

        public bool Cleared { get; private set; }

        /// <summary>命令行入口:没有 -shardsPapercut 参数时什么都不做。</summary>
        public static void Install(GameBootstrap boot)
        {
            if (TryResolveTemplate(Environment.GetCommandLineArgs(), out var templateId))
            {
                InstallTemplate(boot, templateId);
            }
        }

        /// <summary>从命令行解析试玩模板 id(无值时缺省三层折纸屏);没有 flag 返回 false。</summary>
        public static bool TryResolveTemplate(string[] args, out string templateId)
        {
            templateId = DefaultTemplate;
            if (!LaunchOptions.HasFlag(args, Argument))
            {
                return false;
            }

            var value = LaunchOptions.GetValue(args, Argument);
            if (!string.IsNullOrWhiteSpace(value) && !value.StartsWith("-", StringComparison.Ordinal))
            {
                templateId = value;
            }
            return true;
        }

        /// <summary>挂试玩夹具并搭房;与参数解析拆开,便于用例覆盖入口。</summary>
        public static PaperCutPlaytest InstallTemplate(GameBootstrap boot, string templateId)
        {
            var fixture = boot.gameObject.AddComponent<PaperCutPlaytest>();
            fixture.Setup(boot, templateId);
            return fixture;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInstallHook()
        {
            AutoInstall();
        }

        /// <summary>场景加载后按命令行挂试玩(Bootstrap 回退后的独立入口);args 可注入供用例。</summary>
        public static bool AutoInstall(string[] args = null)
        {
            if (!TryResolveTemplate(args ?? Environment.GetCommandLineArgs(), out var templateId))
            {
                return false;
            }

            var boot = UnityEngine.Object.FindFirstObjectByType<GameBootstrap>();
            if (boot == null)
            {
                return false;
            }

            InstallTemplate(boot, templateId);
            return true;
        }

        /// <summary>搭好玩试夹具;校验不过直接抛,让失败在日志里看得见。</summary>
        public string Setup(GameBootstrap boot, string templateId)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            boot.Ui.CloseAllModals();

            var template = boot.RoomTemplates.Find(templateId)
                ?? throw new InvalidOperationException($"模板来源里没有 {templateId}。");
            var room = template.Build(new RoomBuildContext
            {
                Config = boot.Tuning.Rooms,
                Parent = boot.transform,
                Style = slot => boot.Rendering.Style.GetMaterial(SlotOf(slot)),
            });
            var issues = RoomValidator.Validate(room, boot.Tuning.Rooms);
            if (issues.Count != 0)
            {
                throw new ContentValidationException(issues);
            }

            Room = room;
            boot.Rendering.Style.ApplyEnvironment(boot.MainCamera);
            World = new PaperCutWorld(boot, room);
            boot.Enemies.BindRoom(room);

            Player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Combat = boot.Combat,
                Displacement = boot.Displacement,
                Input = boot.Input,
                Interactions = boot.Interactions,
                View = boot.Views,
            }, room.PlayerSpawn, room.PlayerSpawnYaw);
            Player.Weapons.Give("weapon.iron_blade");
            Player.Weapons.Give("weapon.rifle");
            boot.Views.Enter(room.ViewMode, room.CreateViewContext(Player));
            Player.Controller.enabled = true;
            Player.Interactor.enabled = true;
            boot.Input.SetMode(InputMode.Gameplay);

            foreach (var spawn in room.EnemySpawns)
            {
                if (_expected >= MaxEnemies)
                {
                    break;
                }

                boot.Enemies.Spawn("enemy.paper_shuttle", spawn.Position);
                _expected++;
            }

            boot.Enemies.Defeated += OnDefeated;
            Debug.Log($"[PaperCut] READY template={templateId} view={room.ViewMode} enemies={_expected} spawn={room.PlayerSpawn}");
            return templateId;
        }

        private void OnDefeated(EnemyActor enemy)
        {
            _defeated++;
            if (!Cleared && _expected > 0 && _defeated >= _expected)
            {
                Cleared = true;
                Debug.Log($"[PaperCut] CLEARED {Room?.TemplateId} 全部纸梭已击败");
            }
        }

        private void Update()
        {
            World?.Tick(Time.deltaTime);
        }

        private void OnDestroy()
        {
            if (_boot != null)
            {
                _boot.Enemies.Defeated -= OnDefeated;
            }

            World?.Dispose();
            World = null;
        }

        private static StyleSlot SlotOf(string slot)
        {
            return slot switch
            {
                RoomStyleSlots.Ground => StyleSlot.Ground,
                RoomStyleSlots.Wall => StyleSlot.Wall,
                RoomStyleSlots.Cover => StyleSlot.Wood,
                RoomStyleSlots.Platform => StyleSlot.Platform,
                _ => StyleSlot.Prop,
            };
        }
    }
}
