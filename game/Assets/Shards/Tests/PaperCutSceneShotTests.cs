using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Shards.Game.Enemies;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 剪纸场景真实渲染证据：四张模板各拍放大前(1:1)与放大后(×5)的布局总览与实拍，
    /// 证明纸面、纸门架、地面纸屑、中场纸饰与纸纹在 ×5 下成立且房间不空旷。
    /// 需要图形设备：pwsh tools/unity.ps1 playmode -Graphics -TestFilter PaperCutSceneShot。
    /// </summary>
    public sealed class PaperCutSceneShotTests : GameplayTestBase
    {
        private static string OutputRoot()
        {
            var directory = Environment.GetEnvironmentVariable("SHARDS_PAPERCUT_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "PaperCut"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        [UnityTest]
        public IEnumerator Foldgate_ShowsPaperCutAtBaseAndScaled() => Shoot("papercut.ots.combat.foldgate", "papercut-ots-foldgate", 300f);

        [UnityTest]
        public IEnumerator Kitemarsh_ShowsPaperCutAtBaseAndScaled() => Shoot("papercut.ots.combat.kitemarsh", "papercut-ots-kitemarsh", 800f);

        [UnityTest]
        public IEnumerator Scissors_ShowsPaperCutAtBaseAndScaled() => Shoot("papercut.td2d.combat.scissors", "papercut-td2d-scissors", 1300f);

        [UnityTest]
        public IEnumerator Kitefield_ShowsPaperCutAtBaseAndScaled() => Shoot("papercut.td2d.combat.kitefield", "papercut-td2d-kitefield", 1800f);

        private IEnumerator Shoot(string templateId, string shotId, float originBaseX)
        {
            RenderProbe.RequireGraphics();
            var template = Bootstrap.RoomTemplates.Find(templateId) as LayoutRoomTemplate;
            Assert.That(template, Is.Not.Null, templateId);
            var scaledLayout = template.Layout;
            Assert.That(scaledLayout.ScaleFactor, Is.GreaterThan(1f), "核心层默认应放大房间。");
            var rawLayout = RoomTestSupport.LoadLayout(templateId);
            yield return ShootRoom(templateId, shotId, rawLayout, new Vector3(originBaseX, 0f, 600f), "放大前");
            yield return ShootRoom(templateId, shotId, scaledLayout, new Vector3(originBaseX + 400f, 0f, 600f), "放大后");
            yield return null;
        }

        private IEnumerator ShootRoom(string templateId, string shotId, RoomLayout layout, Vector3 origin, string folder)
        {
            var config = Bootstrap.Tuning.Rooms;
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = config,
                Origin = origin,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(SlotOf(slot)),
            });
            var issues = RoomValidator.Validate(room, config);
            Assert.That(issues, Is.Empty, templateId + " 房间校验不应拒绝:\n" + RoomTestSupport.Describe(issues));
            var world = new PaperCutWorld(Bootstrap, room);
            RoomDebugMarkers markers = null;
            try
            {
                // 1) 布局总览：剪纸布景 + 出生点/出现点/门位标记，高位斜俯拍整间房。
                markers = RoomDebugMarkers.Build(room, config);
                yield return CaptureOverview(room, shotId, folder);
                markers.Dispose();
                markers = null;

                // 2) 实拍：进入视角档位、摆上分层的纸梭与起手预警，拍真实游玩画面。
                yield return CaptureGameplay(room, world, templateId, shotId, folder);
            }
            finally
            {
                if (markers != null)
                {
                    markers.Dispose();
                }

                Bootstrap.Enemies.Clear();
                Bootstrap.Views.Exit();
                world.Dispose();
                room.Dispose();
            }

            yield return null;
        }

        private IEnumerator CaptureOverview(Room room, string shotId, string folder)
        {
            var overview = new GameObject("PaperCut Overview Camera");
            try
            {
                var camera = overview.AddComponent<Camera>();
                var urpType = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                    "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
                overview.AddComponent(urpType);
                camera.fieldOfView = 50f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.96f, 0.92f, 0.84f, 1f);
                camera.nearClipPlane = 0.3f;
                camera.farClipPlane = 3000f;
                var center = room.Bounds.center;
                var height = Mathf.Max(room.Bounds.size.x, room.Bounds.size.z) * 0.72f + 8f;
                camera.transform.position = center + new Vector3(0f, height, -height * 0.62f);
                camera.transform.rotation = Quaternion.LookRotation(center - camera.transform.position, Vector3.up);
                yield return RenderProbe.Capture(camera, frame => SavePixels(folder, shotId + "-overview", frame.Pixels));
            }
            finally
            {
                UnityEngine.Object.Destroy(overview);
            }

            yield return null;
        }

        private IEnumerator CaptureGameplay(Room room, PaperCutWorld world, string templateId, string shotId, string folder)
        {
            var boot = Bootstrap;
            boot.Rendering.Style.ApplyEnvironment(boot.MainCamera);
            boot.Enemies.BindRoom(room);
            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = boot.Tuning.Player,
                Combat = boot.Combat,
                Displacement = boot.Displacement,
                Input = boot.Input,
                Interactions = boot.Interactions,
                View = boot.Views,
            }, room.PlayerSpawn, room.PlayerSpawnYaw);
            player.Weapons.Give("weapon.rifle");
            boot.Views.Enter(room.ViewMode, room.CreateViewContext(player));
            if (room.ViewMode != ViewModeId.TopDown2D)
            {
                boot.Views.SetLook(room.PlayerSpawnYaw, 12f);
            }

            // 展示落点按模板基础坐标登记，这里按真实房间比例等比换算（放大后纸梭仍在同一纸层的相对位置）。
            var roomScale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            foreach (var spot in PaperCutScreenshotPoints.ShowcaseFor(templateId))
            {
                boot.Enemies.Spawn("enemy.paper_shuttle", room.Origin + new Vector3(spot.x * roomScale, spot.y, spot.z * roomScale));
            }

            for (var frame = 0; frame < 60; frame++)
            {
                world.Tick(Time.deltaTime);
                yield return null;
            }

            // 确定性预警：给最近的一只纸梭挂近战起手标记，再 Hold 十几帧让箭纹进度渲染。
            EnemyActor near = null;
            foreach (var actor in boot.Enemies.Enemies)
            {
                if (actor != null && !actor.IsDead)
                {
                    near = actor;
                    break;
                }
            }

            if (near != null)
            {
                var toPlayer = room.PlayerSpawn - near.Position;
                var planar = new Vector3(toPlayer.x, 0f, toPlayer.z);
                if (planar.sqrMagnitude < 1e-4f)
                {
                    planar = Vector3.forward;
                }

                planar.Normalize();
                var attack = near.Def.Attacks[0];
                var warnings = boot.Enemies.Warnings;
                var windup = Mathf.Max(attack.Timeline.Windup, warnings.MinimumDuration);
                var request = EnemyAttackGeometry.BuildWarning(attack, near.Actor, near.Position, planar, boot.Enemies.Config.AimHeight, windup);
                warnings.Show(request);
            }

            for (var frame = 0; frame < 16; frame++)
            {
                world.Tick(Time.deltaTime);
                yield return null;
            }

            yield return RenderProbe.Capture(boot.MainCamera, frame => SavePixels(folder, shotId + "-gameplay", frame.Pixels));
            boot.Views.Exit();
            UnityEngine.Object.Destroy(player.gameObject);
            yield return null;
        }

        private static void SavePixels(string folder, string name, Color32[] pixels)
        {
            var directory = Path.Combine(OutputRoot(), folder);
            Directory.CreateDirectory(directory);
            var texture = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            var path = Path.Combine(directory, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);

            var distinct = new HashSet<int>();
            for (var i = 0; i < pixels.Length && distinct.Count < 512; i += 31)
            {
                var pixel = pixels[i];
                distinct.Add((pixel.r << 16) | (pixel.g << 8) | pixel.b);
            }

            Debug.Log($"[Shards][PaperCut][Shot] saved={path} distinctColors={distinct.Count} bytes={new FileInfo(path).Length}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(40960), "截图不应是空图/小图");
            Assert.That(distinct.Count, Is.GreaterThan(16), "截图应有可见的布景层次而不是纯色。");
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
