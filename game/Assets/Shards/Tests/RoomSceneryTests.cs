using System.Collections;
using System.IO;
using NUnit.Framework;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class RoomSceneryTests : SimulatedInputTestBase
    {
        [UnityTest]
        public IEnumerator Catalog_EntersEachRoomWithGameplayCamera()
        {
            RenderProbe.RequireGraphics();
            var camera = Bootstrap.MainCamera;
            camera.aspect = 16f / 9f;
            var style = Bootstrap.Rendering.Style;
            style.ApplyEnvironment(camera);
            GameInput.SetMode(InputMode.Gameplay);
            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = Bootstrap.Tuning.Player,
                Input = GameInput,
                Displacement = Bootstrap.Displacement,
                Combat = Bootstrap.Combat,
                Interactions = Bootstrap.Interactions,
                View = Bootstrap.Views,
            }, Vector3.zero, 0f);

            Material Surface(string slot) => style.GetMaterial(slot switch
            {
                RoomStyleSlots.Ground => StyleSlot.Ground,
                RoomStyleSlots.Platform => StyleSlot.Platform,
                RoomStyleSlots.Prop => StyleSlot.Prop,
                _ => StyleSlot.Wall,
            });

            bool checkedWarning = false;
            foreach (var template in Bootstrap.RoomTemplates.Templates)
            {
                // 共享目录新增的画风使用各自的布景系统；这里只核对走田园布景组件的模板。
                if (template.World != "world.pastoral") continue;
                using var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Style = Surface });
                var layer = room.Root.Find(RoomBuilder.SceneryName);
                Assert.That(layer, Is.Not.Null, template.Id);
                Assert.That(layer.GetComponentsInChildren<Collider>(true), Is.Empty, "布景不参与碰撞或烘焙。");
                var mesh = layer.GetComponent<MeshFilter>().sharedMesh;
                var paints = layer.GetComponent<MeshRenderer>().sharedMaterials;
                Assert.That(mesh.vertexCount, Is.Positive);
                Assert.That(paints, Is.Not.Empty);
                foreach (var exit in room.Exits)
                    Assert.That(room.IsReachable(room.PlayerSpawn, exit.StandPosition), Is.True, template.Id);
                player.Motor.Teleport(room.PlayerSpawn);
                Bootstrap.Views.Enter(room.ViewMode, room.CreateViewContext(player));
                Bootstrap.Views.SetLook(room.PlayerSpawnYaw, room.ViewMode == ViewModeId.FirstPerson ? 6f : 13f);
                style.ConfigureCamera(camera);
                yield return WaitFrames(25);
                Assert.That(Vector3.Distance(player.Position, room.PlayerSpawn), Is.LessThan(0.1f), template.Id);
                Assert.That(camera.orthographic, Is.EqualTo(room.ViewMode == ViewModeId.TopDown2D));
                RenderProbe.Frame clean = null;
                yield return Capture(template.Id, frame => clean = frame);
                if (template.Id == "pastoral.td2d.combat.hedges")
                {
                    Assert.That(camera.orthographic, Is.True, "前提:俯视相机能看清门槛两侧。");
                    Assert.That(room.Exits.Count, Is.EqualTo(3));
                    Assert.That(Vector3.Dot(room.Exits[0].Inward, Vector3.left), Is.GreaterThan(0.99f), "前提:测试的是东门,并非默认 Z 轴。");
                    // 俯视正交范围保持基线 9（一屏约 32×18 米），放大后的树篱房一屏只容纳一扇门：
                    // 逐个门把玩家移到门内站位再取景，像素检查口径仍与放大前一致。
                    foreach (var exit in room.Exits)
                    {
                        player.Motor.Teleport(exit.StandPosition);
                        yield return WaitFrames(6);
                        yield return Capture(template.Id + "-exit" + exit.Index, frame => CheckThreshold(frame, exit, true));
                    }
                    player.Motor.Teleport(room.Entry.StandPosition);
                    yield return WaitFrames(6);
                    yield return Capture(template.Id + "-entry", frame => CheckThreshold(frame, room.Entry, false));

                    var exit0 = room.Exits[0];
                    var center = exit0.Position + exit0.Inward * 1.75f;
                    // 玩家离预警圆心 6 米以上，避免俯视下角色模型挡住预警实心部分；镜头仍被房间边界夹住，圆心保持入画。
                    player.Motor.Teleport(exit0.Position + exit0.Inward * 8f);
                    yield return WaitFrames(6);
                    RenderProbe.Frame near = null;
                    yield return Capture(template.Id + "-warning-clean", frame => near = frame);
                    Assert.That(RedSamples(near, center), Is.LessThan(5), "前提:空地没有红色预警。");
                    var warnings = new EnemyWarningSystem(room.Root, Bootstrap.Rendering.Readability, camera, 0.4f);
                    warnings.Show(new EnemyWarningRequest
                    {
                        Shape = EnemyWarningShape.Circle, Radius = 1.15f, Duration = 1f, Parryable = true,
                        Position = center,
                    });
                    warnings.Tick(0.6f);
                    yield return Capture(template.Id + "-warning", frame =>
                    {
                        Assert.That(RedSamples(frame, center), Is.GreaterThan(90), "门槛不应盖住预警实心部分。");
                        checkedWarning = true;
                    });
                    warnings.ClearAll();
                }

                Bootstrap.Views.Exit();
                room.Dispose();
                Assert.That(layer.gameObject.activeInHierarchy, Is.False, "切房同一帧就要隐藏旧布景。");
                yield return null;
                Assert.That(room.Root == null, Is.True, template.Id);
                Assert.That(mesh == null, Is.True, template.Id);
                foreach (var paint in paints) Assert.That(paint == null, Is.True, template.Id);
                Assert.That(Surface(RoomStyleSlots.Wall) != null, Is.True, "不能销毁共享风格材质。");
            }
            Assert.That(checkedWarning, Is.True, "前提:必须实际进入一屏树篱房。");
        }

        private static void CheckThreshold(RenderProbe.Frame frame, RoomDoorSocket door, bool exit)
        {
            var side = Vector3.Cross(Vector3.up, door.Inward);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int teal = 0;
                for (int i = 1; i < 5; i++)
                {
                    var p = door.Position + door.Inward*(0.72f+i*0.43f) + side*(sign*1.6f);
                    var pixel = frame.PixelOf(p);
                    Assert.That(pixel.x, Is.InRange(1, RenderProbe.Width-2), "前提:门槛在画面内。");
                    Assert.That(pixel.y, Is.InRange(1, RenderProbe.Height-2));
                    var color = frame.At(pixel.x, pixel.y);
                    if (color.b > color.r+12 && color.g > color.r+8) teal++;
                }
                if (exit) Assert.That(teal, Is.AtLeast(3), $"出口 {door.Index} 的青瓦不清楚。");
                else Assert.That(teal, Is.Zero, "入口不能带出口标记。");
            }
        }

        private static int RedSamples(RenderProbe.Frame frame, Vector3 center)
        {
            var pixel = frame.PixelOf(center);
            Assert.That(pixel.x, Is.InRange(35, RenderProbe.Width-36), "前提:预警采样区完整入画。");
            Assert.That(pixel.y, Is.InRange(35, RenderProbe.Height-36));
            int red = 0;
            for (int x = -5; x <= 5; x++)
            for (int y = -5; y <= 5; y++)
            {
                var color = frame.At(pixel.x+x*5, pixel.y+y*5);
                if (color.r > 170 && color.g < 85 && color.b < 85) red++;
            }
            return red;
        }

        private IEnumerator Capture(string id, System.Action<RenderProbe.Frame> check)
        {
            // 与批处理日志放在一起(artifacts/ 不进版本库),同一用例重跑会覆盖。
            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../artifacts/unity/room-scenery"));
            yield return RenderProbe.Capture(Bootstrap.MainCamera, frame =>
            {
                check(frame);
                if (string.IsNullOrEmpty(directory)) return;
                Directory.CreateDirectory(directory);
                var image = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGB24, false);
                image.SetPixels32(frame.Pixels);
                File.WriteAllBytes(Path.Combine(directory, id + ".png"), image.EncodeToPNG());
                Object.Destroy(image);
                var t = frame.Camera.transform;
                File.WriteAllText(Path.Combine(directory, id + ".pose"),
                    $"{t.position:F4} {t.rotation:F5} {frame.Camera.fieldOfView} {frame.Camera.orthographicSize}");
            });
        }
    }
}
