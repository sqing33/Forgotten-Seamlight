using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Core.Randomness;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 赛博朋克独立试玩入口:命令行加 -shardsCyberpunk [模板 id] 即可(编辑器 Play 与独立构建同一套参数)。
    /// 搭好房间与世界规则,注入过载蜂,放演示敌人,把键鼠控制权交给玩家;不依赖局流程,也不改共享启动装配。
    /// 整合进正式局后此入口仍然可用,方便美术与手感复查。
    /// </summary>
    public sealed class CyberpunkSandbox : MonoBehaviour
    {
        public const string Argument = "-shardsCyberpunk";

        /// <summary>截图场景点在启动对象 Awake 之前登记(截图运行器在 Awake 里就查表)。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void RegisterScreenshotPoints() => CyberpunkScreenshotPoints.RegisterAll();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void TryInstall()
        {
            var args = Environment.GetCommandLineArgs();
            if (!LaunchOptions.HasFlag(args, Argument)) return;
            var host = new GameObject("Cyberpunk Sandbox");
            DontDestroyOnLoad(host);
            var runner = host.AddComponent<CyberpunkSandbox>();
            runner.StartCoroutine(runner.Run(LaunchOptions.GetValue(args, Argument)));
        }

        private IEnumerator Run(string layoutId)
        {
            GameBootstrap boot = null;
            for (var frame = 0; frame < 600; frame++)
            {
                boot = FindObjectOfType<GameBootstrap>();
                if (boot != null && !boot.StartupFailed) break;
                boot = null;
                yield return null;
            }

            if (boot == null)
            {
                Debug.LogError("[Shards][Cyber] 试玩入口:找不到启动对象或启动失败。");
                yield break;
            }

            yield return null;
            try
            {
                Setup(boot, layoutId);
            }
            catch (Exception error)
            {
                Debug.LogError("[Shards][Cyber] 试玩入口搭建失败:" + error);
            }
        }

        /// <summary>搭建可玩的赛博朋克房间;供命令行入口、编辑器工具与测试复用。</summary>
        public static Room Setup(GameBootstrap boot, string layoutId = null)
        {
            var config = boot.Tuning.Rooms;
            var issues = new List<ContentIssue>();
            var source = CyberpunkContent.LoadTemplates(config, issues);
            if (issues.Count > 0) throw new ContentValidationException(issues);

            var template = FindTemplate(source, layoutId);
            if (template == null) throw new InvalidOperationException("找不到赛博朋克战斗模板:" + (layoutId ?? "<默认>"));

            boot.Ui.CloseAllModals();
            boot.Rendering.Style.SetProfile(CyberpunkStyles.Profile);
            var room = template.Build(new RoomBuildContext
            {
                Config = config,
                Parent = boot.transform,
                Style = slot => boot.Rendering.Style.GetMaterial(MapSlot(slot)),
            });

            var roomIssues = RoomValidator.Validate(room, config);
            if (roomIssues.Count > 0)
            {
                foreach (var issue in roomIssues) Debug.LogError("[Shards][Cyber] 房间校验:" + issue);
            }

            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Combat = boot.Combat,
                Displacement = boot.Displacement,
                Input = boot.Input,
                Interactions = boot.Interactions,
            }, room.PlayerSpawn, room.PlayerSpawnYaw);
            player.Weapons.Give("weapon.rifle");
            player.Weapons.Give("weapon.iron_blade");
            player.Controller.enabled = true;
            player.Interactor.enabled = true;
            boot.Input.SetMode(InputMode.Gameplay);
            boot.Views.Enter(room.ViewMode, room.CreateViewContext(player));
            boot.Enemies.BindRoom(room);
            CyberpunkContent.EnsureWasp(boot.Combat.Content);

            var seed = unchecked((ulong)(boot.Options.Seed ?? 7));
            var world = new CyberpunkWorld(boot, room, (template as LayoutRoomTemplate)?.Layout, seed);
            var rng = new Rng(seed);
            SpawnDemo(boot, room, rng, CyberpunkContent.WaspId, 3);
            SpawnDemo(boot, room, rng, "enemy.chaser", 2);
            Debug.Log($"[Shards][Cyber] 试玩就绪 layout={room.TemplateId} 电闸={world.Breakers.Count} 闸门={world.Shutters.Count} 炮塔={world.Turrets.Count}");
            return room;
        }

        private static IRoomTemplate FindTemplate(IRoomTemplateSource source, string layoutId)
        {
            if (!string.IsNullOrEmpty(layoutId))
            {
                var found = source.Find(layoutId);
                if (found != null) return found;
            }

            foreach (var candidate in source.Templates)
            {
                if (candidate.Function == RoomFunction.Combat && candidate.ViewMode == ViewModeId.OverTheShoulder) return candidate;
            }

            foreach (var candidate in source.Templates)
            {
                if (candidate.Function == RoomFunction.Combat) return candidate;
            }

            return null;
        }

        private static void SpawnDemo(GameBootstrap boot, Room room, Rng rng, string enemyId, int count)
        {
            var spots = new List<Vector3>();
            foreach (var spawn in room.EnemySpawns)
            {
                if (!spawn.HasTag(RoomSpawnTags.Boss)) spots.Add(spawn.Position);
            }

            for (var i = 0; i < count && spots.Count > 0; i++)
            {
                var index = rng.NextInt(spots.Count);
                boot.Enemies.Spawn(enemyId, spots[index]);
                spots.RemoveAt(index);
            }
        }

        /// <summary>房间材质槽 → 风格槽,与局流程的 ResolveStyle 同一套映射。</summary>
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
    }
}
