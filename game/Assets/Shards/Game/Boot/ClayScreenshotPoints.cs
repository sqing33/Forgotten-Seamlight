using System;
using System.Collections;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.Screenshots;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 黏土世界的截图场景点:每张战斗图一个,登记进 ScreenshotPoints 登记表
    /// (RuntimeInitializeOnLoadMethod,不改启动装配)。命令行 -shardsScreenshot clay.ots.combat.kiln 等即可出图。
    /// 画面里同时摆出形变证据与预警证据:一个泥团敌人被连击叠到多层、最近的泥团被拍下压、
    /// 玩家身上也有一层,第一只泥团朝玩家张开一条扇形预警。
    /// 镜头不手摆:走真实视角系统进档位,过渡完成后由视角 rig 驱动相机,控制器与输入真实接管。
    /// </summary>
    public static class ClayScreenshotPoints
    {
        private static readonly string[] Templates =
        {
            "clay.ots.combat.kiln",
            "clay.ots.combat.press",
            "clay.fp.combat.workshop",
            "clay.fp.combat.shelf",
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            foreach (var id in Templates)
            {
                ScreenshotPoints.Register(new ClayRoomScreenshotPoint(id));
            }
        }
    }

    public sealed class ClayRoomScreenshotPoint : IScreenshotPoint
    {
        private readonly string _templateId;

        public ClayRoomScreenshotPoint(string templateId) => _templateId = templateId;

        public string Id => _templateId;

        public string Description => $"黏土房间 {_templateId}:真实视角机位,带形变中的泥团与被拍扁的泥团场、朝玩家的扇形预警。";

        public IEnumerator Setup(ScreenshotContext context)
        {
            var boot = context.Bootstrap;
            // 批处理截图的引擎帧 deltaTime 只有 ~0.4ms:过渡、预警、形变都按游戏时间推进,
            // 不捕获游戏时间的话,一帧预算里什么都走不完。
            Time.captureDeltaTime = 1f / 60f;
            ClayContent.Apply(boot);
            var template = ClayLayouts.Resolve(_templateId);
            var room = template.Build(new RoomBuildContext
            {
                Config = boot.Tuning.Rooms,
                Parent = boot.transform,
                Style = slot => ClayDemo.ResolveStyle(boot, slot),
            });
            var issues = RoomValidator.Validate(room, boot.Tuning.Rooms);
            if (issues.Count > 0)
            {
                throw new InvalidOperationException($"黏土房间 {_templateId} 没有通过校验:\n  " + string.Join("\n  ", issues));
            }

            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Input = boot.Input,
                Displacement = boot.Displacement,
                Combat = boot.Combat,
                Interactions = boot.Interactions,
                // 与正式流程一致:视角档位本身就是游玩视角,相机与移动基向都从它来。
                View = boot.Views,
            }, room.PlayerSpawn, room.PlayerSpawnYaw);
            player.Weapons.Give("weapon.rifle");
            player.Weapons.SetPrimaryHeld(true);

            var world = new ClayWorld(boot, room, (template as LayoutRoomTemplate)?.Layout);
            boot.Enemies.BindRoom(room);
            EnemyActor lump = null;
            var spawned = new System.Collections.Generic.List<EnemyActor>();
            var spawns = room.EnemySpawns;
            for (var i = 0; i < spawns.Count && i < 3; i++)
            {
                var actor = boot.Enemies.Spawn("enemy.clay_lump", spawns[i].Position);
                spawned.Add(actor);
                if (lump == null) lump = actor;
            }

            // 摆出形变:玩家连击同一泥团四次(第四击承伤已放大),再挨泥团一记,玩家身上也有一层。
            if (lump != null)
            {
                var attack = boot.Combat.Context.NextAttackId();
                for (var i = 0; i < 4; i++)
                {
                    boot.Combat.Context.Hits.Resolve(new HitRequest
                    {
                        Attacker = player.Unit, Target = lump.Unit, BaseDamage = 12f, AttackId = attack,
                    });
                }
                boot.Combat.Context.Hits.Resolve(new HitRequest
                {
                    Attacker = lump.Unit, Target = player.Unit, BaseDamage = 6f, AttackId = boot.Combat.Context.NextAttackId(),
                });
            }

            // 摆出预警:挑玩家正前锥里最靠前的一只泥团朝玩家张开扇形预警,确保预警进画面。
            var facing = Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f) * Vector3.forward;
            EnemyActor warned = null;
            var bestForward = -2f;
            foreach (var actor in spawned)
            {
                if (actor == null) continue;
                var toLump = actor.Center - room.PlayerSpawn;
                toLump.y = 0f;
                var score = toLump.sqrMagnitude > 1e-6f ? Vector3.Dot(toLump.normalized, facing) : -2f;
                // 正前方常被中央掩体挡死:预警优先挑锥里靠前但没正对镜头轴线的那只,扇形才露得出来。
                if (score > bestForward && score < 0.85f)
                {
                    bestForward = score;
                    warned = actor;
                }
            }
            if (warned == null)
            {
                foreach (var actor in spawned)
                {
                    if (actor == null) continue;
                    var toLump = actor.Center - room.PlayerSpawn;
                    toLump.y = 0f;
                    var score = toLump.sqrMagnitude > 1e-6f ? Vector3.Dot(toLump.normalized, facing) : -2f;
                    if (score > bestForward)
                    {
                        bestForward = score;
                        warned = actor;
                    }
                }
            }
            var lumpActor = warned != null ? warned : lump;
            var warnedActor = lumpActor != null ? CombatWorld.ActorOf(lumpActor.Unit) : null;
            var playerActor = CombatWorld.ActorOf(player.Unit);

            // 形变前后同框对照 + 预警落点:玩家前锥最近的泥团压到满层,扇形预警从同一处朝玩家张开,
            /// 旁边未受扰的泥团留原形做对照——两者都落在越肩与第一人称的主视线里。
            // 摆位距离按房间比例换算:1:1 时玩家前 5 m,×5 时前 25 m,保持同一相对构图。
            var reach = 5f * Mathf.Max(1f, room.ScaleFactor);
            var frontPoint = room.PlayerSpawn + facing * reach;
            var haveMound = world.TryNearestMound(frontPoint, out var moundPos);
            if (haveMound)
            {
                world.StageMoundSquash(moundPos, ClayWorld.Limit);
            }
            var wedgePos = haveMound ? moundPos : (warnedActor != null ? warnedActor.Center : room.PlayerSpawn + facing * (reach * 0.8f));
            if (playerActor != null)
            {
                var planar = playerActor.Center - wedgePos;
                planar.y = 0f;
                var direction = planar.sqrMagnitude > 1e-6f ? planar.normalized : Vector3.forward;
                boot.Enemies.Warnings.Show(new EnemyWarningRequest
                {
                    Shape = EnemyWarningShape.Sector,
                    Position = wedgePos,
                    Direction = direction,
                    Radius = 4.5f,
                    Angle = 70f,
                    Duration = 8f,
                    Parryable = true,
                    Source = warnedActor,
                });
            }

            // 让形变动画走完:泥团拍扁、单位捏小,回弹计时(2.5 秒)还没到,层数保持。
            for (var frame = 0; frame < 110; frame++)
            {
                world.Tick(1f / 60f);
                yield return null;
            }

            // 走真实视角系统:进档位、过渡完成后相机交给视角 rig,控制器与输入真实接管。
            var ready = false;
            var finishedFired = false;
            boot.Transitions.Begin(template.ViewMode, room.CreateViewContext(player), null);
            boot.Transitions.WhenFinished(() =>
            {
                finishedFired = true;
                player.Controller.enabled = true;
                player.Interactor.enabled = true;
                boot.Input.SetMode(InputMode.Gameplay);
                ClayScenery.ConfigureCamera(boot.MainCamera);
                ready = true;
            });
            Debug.Log($"[Clay][Shot] {_templateId} begun view={template.ViewMode} frame={Time.frameCount}");
            for (var i = 0; i < 900 && !ready; i++)
            {
                yield return null;
            }
            var settle = Time.time + 0.25f;
            while (Time.time < settle)
            {
                yield return null;
            }
            Debug.Log($"[Clay][Shot] {_templateId} ready={ready} fired={finishedFired} " +
                $"sky={(RenderSettings.skybox != null ? RenderSettings.skybox.name + "/" + RenderSettings.skybox.shader.name : "null")} " +
                $"clear={boot.MainCamera.clearFlags} sun={(RenderSettings.sun != null ? RenderSettings.sun.name : "null")} " +
                $"view={boot.Views.Current?.Id} frame={Time.frameCount}");
        }
    }
}
