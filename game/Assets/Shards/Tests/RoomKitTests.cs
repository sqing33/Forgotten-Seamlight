using System.Collections;
using System.IO;
using System.Linq;
using Shards.Game.Rendering.Style;
using Shards.Game.Rendering.Readability;
using Shards.Game.Enemies.Warnings;
using NUnit.Framework;
using Shards.Game.Input;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class RoomKitTests : GameplayTestBase
    {
        protected override IEnumerator OnSceneReady() { yield break; }

        [TestCase("Harvest", 20)]
        [TestCase("Wash", 8)]
        public void StaticPiecesHaveAtlasCoordinatesAndNoPhysics(string set, int expected)
        {
            var pieces = Resources.LoadAll<GameObject>("RoomScenery/" + set);
            Assert.That(pieces.Length, Is.EqualTo(expected));
            foreach (var piece in pieces)
            {
                Assert.That(piece.GetComponentsInChildren<Collider>(true), Is.Empty, piece.name);
                Assert.That(piece.GetComponentsInChildren<Animator>(true), Is.Empty, piece.name);
                var filter = piece.GetComponentsInChildren<MeshFilter>(true).Single();
                var mesh = filter.sharedMesh;
                Assert.That(mesh.HasVertexAttribute(VertexAttribute.TexCoord0), Is.True, piece.name);
                Assert.That(mesh.HasVertexAttribute(VertexAttribute.Normal), Is.True, piece.name);
                Assert.That(filter.transform.localToWorldMatrix, Is.EqualTo(Matrix4x4.identity), piece.name);
                Assert.That(mesh.bounds.size.magnitude, Is.InRange(0.2f, 16f), piece.name);
            }
        }

        private Room Build(IRoomTemplate template) => template.Build(new RoomBuildContext
        {
            Config = Bootstrap.Tuning.Rooms,
            Style = slot => Bootstrap.Rendering.Style.GetMaterial(slot switch
            {
                RoomStyleSlots.Ground => StyleSlot.Ground,
                RoomStyleSlots.Platform => StyleSlot.Platform,
                RoomStyleSlots.Cover => StyleSlot.Wood,
                _ => StyleSlot.Wall,
            }),
        });

        private static Transform Kit(Room room) => room.World == "world.ink"
            ? room.PropRoot.Find("Ink Landscape/Room Kit") : room.Root.Find(RoomBuilder.SceneryName + "/Room Kit");

        [UnityTest]
        public IEnumerator BothCatalogs_KeepRoutesAndReleaseOnlyRoomAssets()
        {
            SpawnPlayer(position: Vector3.right * 100);
            var crossing = new[]
            {
                "pastoral.td2d.start.yard", "pastoral.td2d.rest.well", "pastoral.td2d.shop.market",
                "ink.ots.combat.bay", "ink.ots.combat.bridge", "ink.ots.event.inkstall",
                "ink.fp.combat.gallery", "ink.fp.combat.ferry", "ink.fp.boss.pool",
            };
            var pieces = new System.Collections.Generic.HashSet<string>();
            int doors = 0, spawns = 0, rooms = 0;
            // 共享目录里只有田园模板走田园布景组件；其他画风自带专属布景，不在本用例范围。
            foreach (var template in Bootstrap.RoomTemplates.Templates.Where(t => t.World == "world.pastoral")
                         .Concat(crossing.Select(CrossingLayouts.Resolve)))
            {
                using var room = Build(template);
                using var ink = room.World == "world.ink" ? new InkWorld(Bootstrap, room) : null;
                var layer = Kit(room);
                Assert.That(layer, Is.Not.Null, template.Id);
                Assert.That(layer.GetComponentsInChildren<Collider>(true), Is.Empty);
                var renderers = layer.GetComponentsInChildren<MeshRenderer>();
                Assert.That(renderers, Is.Not.Empty, template.Id);
                var material = renderers[0].sharedMaterial;
                var atlas = material.mainTexture;
                Assert.That(atlas, Is.Not.Null);
                Assert.That(atlas.name, Is.EqualTo(ink == null ? "SL_Harvest_BaseColor" : "SL_Wash"));
                foreach (var item in renderers)
                {
                    pieces.Add(item.name);
                    var mesh = item.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(item.sharedMaterials.Length, Is.EqualTo(mesh.subMeshCount));
                    Assert.That(item.sharedMaterials.All(m => m == material), Is.True);
                    if (item.name.StartsWith("SL_Shoal"))
                        Assert.That(item.bounds.max.y, Is.LessThan(room.FloorHeight + ReadabilityKit.GroundLift));
                    foreach (var door in room.Doors)
                    {
                        // 门内 1.6 米宽的站位和靠近路线均须空出。
                        var passage = new Bounds(door.Position + door.Inward * 1.5f + Vector3.up, new Vector3(1.6f, 2, 1.6f));
                        passage.Encapsulate(door.Position + Vector3.up);
                        passage.Encapsulate(door.StandPosition + Vector3.up);
                        Assert.That(item.bounds.Intersects(passage), Is.False, template.Id + item.name);
                    }
                }
                foreach (var door in room.Doors)
                {
                    Assert.That(room.IsReachable(room.PlayerSpawn, door.StandPosition), Is.True, template.Id);
                    doors++;
                }
                Assert.That(room.IsReachable(room.PlayerSpawn, room.RewardSpot), Is.True, template.Id);
                foreach (var enemy in room.EnemySpawns)
                {
                    Assert.That(room.IsReachable(room.PlayerSpawn, enemy.Position), Is.True, template.Id + enemy.Position);
                    spawns++;
                }
                rooms++;
                ink?.Dispose();
                if (ink != null) Assert.That(layer.gameObject.activeInHierarchy, Is.False);
                room.Dispose();
                Assert.That(layer.gameObject.activeInHierarchy, Is.False);
                yield return null;
                Assert.That(layer == null && material == null && atlas != null, Is.True, template.Id);
            }
            Assert.That(pieces.Count, Is.EqualTo(28));
            Assert.That(rooms, Is.EqualTo(18));
            Debug.Log($"RoomKit: {rooms} rooms, {doors} door sockets, {spawns} enemy positions");
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator LowQualityMuted_VisibleSceneryAndWarningAcrossViews()
        {
            RenderProbe.RequireGraphics();
            // Windows 只注册 PC 档。测试时临时装入项目实际的低档管线，结束后恢复。
            var previous = QualitySettings.renderPipeline;
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            Assert.That(mobile, Is.Not.Null);
            float volume = AudioListener.volume;
            try
            {
                QualitySettings.renderPipeline = mobile;
                AudioListener.volume = 0;
                yield return null;
                Assert.That(GraphicsSettings.currentRenderPipeline, Is.SameAs(mobile));
                Assert.That(AudioListener.volume, Is.Zero);
                var camera = Bootstrap.MainCamera;
                camera.aspect = 16f/9f;
                GameInput.SetMode(InputMode.Gameplay);
                SpawnPlayer(Views, Vector3.zero);
                foreach (var id in new[] { "pastoral.ots.combat.orchard", "pastoral.td2d.combat.pillars",
                    "pastoral.ots.start.meadow", "pastoral.ots.rest.well", "pastoral.ots.boss.threshing-floor",
                    "pastoral.fp.combat.courtyard", "pastoral.ots.combat.terrace", "pastoral.td2d.combat.hedges",
                    "pastoral.fp.combat.lanes", "ink.fp.combat.ferry", "ink.ots.combat.bay", "ink.fp.boss.pool",
                    "ink.fp.combat.gallery", "ink.ots.combat.bridge", "ink.ots.event.inkstall",
                    "pastoral.td2d.start.yard", "pastoral.td2d.shop.market", "pastoral.td2d.rest.well" })
                {
                    Bootstrap.Rendering.Style.ApplyEnvironment(camera);
                    using var room = Build(Bootstrap.RoomTemplates.Find(id) ?? CrossingLayouts.Resolve(id));
                    using var ink = room.World == "world.ink" ? new InkWorld(Bootstrap, room) : null;
                    using var wind = ink == null ? new PastoralWind(Bootstrap, room, 77) : null;
                    Player.Motor.Teleport(room.PlayerSpawn);
                    Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                    Views.SetLook(room.PlayerSpawnYaw, room.ViewMode == ViewModeId.FirstPerson ? 6 : 13);
                    Bootstrap.Rendering.Style.ConfigureCamera(camera);
                    yield return WaitFrames(25);
                    var layer = Kit(room);
                    var pose = camera.worldToCameraMatrix;
                    Assert.That(layer.gameObject.activeInHierarchy, Is.True, id);
                    // 批处理由离屏请求驱动。首帧之前用主镜头视锥作前提，最终以开关布景的真实像素差判断。
                    var planes = GeometryUtility.CalculateFrustumPlanes(camera);
                    Assert.That(layer.GetComponentsInChildren<Renderer>().Any(r =>
                        r.enabled && GeometryUtility.TestPlanesAABB(planes, r.bounds)), Is.True, id);
                    layer.gameObject.SetActive(false);
                    RenderProbe.Frame bare = null, shown = null;
                    yield return RenderProbe.Capture(camera, f => bare = f);
                    layer.gameObject.SetActive(true);
                    yield return RenderProbe.Capture(camera, f => shown = f);
                    Save(id, shown);
                    Assert.That(camera.worldToCameraMatrix, Is.EqualTo(pose), id + " 前提：取景固定");
                    var changed = 0;
                    for (int i = 0; i < shown.Pixels.Length; i += 4)
                        if (RenderProbe.MaxChannelDifference(shown.Pixels[i], bare.Pixels[i]) > 18) changed++;
                    Debug.Log($"[RoomKit] {id} changed samples={changed}");
                    Assert.That(changed, Is.GreaterThan(450), id + " 布景需实际入画");
                    if (id == "ink.fp.combat.ferry" || id == "pastoral.td2d.combat.pillars")
                    {
                        // 田园柱厅的风草地中心随房间放大；预警仍按角色尺度 1.15 米半径放在同一相对位置。
                        var center = room.PlayerSpawn + Vector3.forward * (ink == null ? 3f * room.ScaleFactor : 8f);
                        var pixel = shown.PixelOf(center);
                        Assert.That(pixel.x, Is.InRange(60, RenderProbe.Width-61), "前提：预警完整入画");
                        Assert.That(pixel.y, Is.InRange(60, RenderProbe.Height-61));
                        var warnings = new EnemyWarningSystem(room.Root, Bootstrap.Rendering.Readability, camera, 0.4f);
                        warnings.Show(new EnemyWarningRequest { Shape = EnemyWarningShape.Circle, Radius = 1.15f,
                            Duration = 1f, Parryable = true, Position = center });
                        warnings.Tick(0.6f);
                        yield return RenderProbe.Capture(camera, frame =>
                        {
                            Save(id + "-signal", frame);
                            int red = 0;
                            for (int x = pixel.x-50; x <= pixel.x+50; x++)
                            for (int y = pixel.y-50; y <= pixel.y+50; y++)
                            {
                                var color = frame.At(x,y);
                                if (color.r > 170 && color.g < 85 && color.b < 85 &&
                                    RenderProbe.MaxChannelDifference(color, shown.At(x,y)) > 55) red++;
                            }
                            // 俯视正交范围随房间比例放大，预警的屏幕面积按比例平方缩小。
                            var zoom = camera.orthographic ? Mathf.Max(1f, room.ScaleFactor) : 1f;
                            var minRed = zoom > 1f ? Mathf.Max(40, Mathf.CeilToInt(900f / (zoom * zoom))) : 900;
                            Assert.That(red, Is.GreaterThan(minRed), id);
                            if (ink == null) CheckGrassRing(room, frame, center);
                        });
                        warnings.ClearAll();
                    }
                    Views.Exit();
                }
            }
            finally
            {
                AudioListener.volume = volume;
                QualitySettings.renderPipeline = previous;
            }
        }

        private static void CheckGrassRing(Room room, RenderProbe.Frame frame, Vector3 center)
        {
            Assert.That(frame.Camera.orthographic, Is.True);
            var grass = room.PropRoot.GetComponentsInChildren<MeshRenderer>()
                .Single(r => r.name == "Wind Grass" && r.bounds.Contains(center + Vector3.up * 0.018f));
            Assert.That(grass.bounds.size.x, Is.GreaterThan(2.3f), "前提：整圈位于草丛覆盖范围内");
            int visible = 0;
            for (int angle = 0; angle < 360; angle += 5)
            {
                var direction = Quaternion.Euler(0, angle, 0) * Vector3.forward;
                // 低档管线按像素加宽外描边，在红色带内沿径向取样，每个方向只计一次。
                for (int cm = 102; cm <= 108; cm++)
                {
                    var pixel = frame.PixelOf(center + direction * (cm * 0.01f));
                    // 俯视镜头随房间比例拉远后贴地圈只有 1 像素量级，按像素邻域找红色描边而不是要求像素中心恰好落在圈上。
                    var hit = false;
                    for (int dy = -3; dy <= 3 && !hit; dy++)
                    for (int dx = -3; dx <= 3 && !hit; dx++)
                    {
                        int x = pixel.x + dx, y = pixel.y + dy;
                        if (x < 0 || x >= RenderProbe.Width || y < 0 || y >= RenderProbe.Height) continue;
                        var c = frame.At(x, y);
                        // 拉远后细圈会被抗锯齿与草地混色，只要该像素明显偏红就算圈存在。
                        if (c.r > 95 && c.r > c.g + 28 && c.r > c.b + 18) hit = true;
                    }

                    if (!hit) continue;
                    visible++;
                    break;
                }
            }
            Debug.Log($"[RoomKit] grass ring={visible}/72");
            Assert.That(visible, Is.AtLeast(70), "草叶不能切断贴地危险圈");
            Assert.That(grass.bounds.max.y, Is.LessThan(room.FloorHeight + ReadabilityKit.GroundLift));
        }

        private static void Save(string name, RenderProbe.Frame frame)
        {
            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../artifacts/unity/room-kit"));
            Directory.CreateDirectory(directory);
            var image = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGB24, false);
            try
            {
                image.SetPixels32(frame.Pixels);
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), image.EncodeToPNG());
            }
            finally { Object.Destroy(image); }
        }
#endif
    }
}
