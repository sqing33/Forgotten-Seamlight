using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Input;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class InkReadabilityTests : GameplayTestBase
    {
        private const string Shadow = "enemy.ink_shadow";
        private Camera Camera => Bootstrap.MainCamera;

        // 只保留模板自己的地形、围墙和导航。
        protected override IEnumerator OnSceneReady() { yield break; }

        private Room Build(string id) => CrossingLayouts.Resolve(id).Build(
            new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });

        [UnityTest]
        public IEnumerator FourRooms_KeepCollidersAndReleasePaintAndMeshes()
        {
            SpawnPlayer(position: Vector3.right * 100f);
            foreach (var id in new[] { "ink.ots.combat.bay", "ink.ots.combat.bridge", "ink.fp.combat.gallery", "ink.fp.combat.ferry" })
            {
                using var room = Build(id);
                var colliders = room.Root.GetComponentsInChildren<Collider>();
                var originals = room.Root.GetComponentsInChildren<MeshRenderer>().ToDictionary(r => r, r => r.sharedMaterial);
                var assets = new List<Object>();
                using (new InkWorld(Bootstrap, room))
                {
                    var layer = room.PropRoot.Find("Ink Landscape");
                    CollectionAssert.AreEquivalent(colliders, room.Root.GetComponentsInChildren<Collider>(), id);
                    foreach (var part in new[] { "Shallows", "Stone Carving", "Dry Brush", "Stone Seals" })
                    {
                        if (part == "Stone Seals" && id == "ink.ots.combat.bridge") continue;
                        var node = layer.Find(part);
                        Assert.That(node, Is.Not.Null, id + " " + part);
                        var mesh = node.GetComponent<MeshFilter>().sharedMesh;
                        Assert.That(mesh.vertexCount, Is.Positive);
                        assets.Add(mesh);
                        assets.Add(node.GetComponent<MeshRenderer>().sharedMaterial);
                    }
                }
                foreach (var pair in originals) Assert.That(pair.Key.sharedMaterial, Is.SameAs(pair.Value), id);
                yield return null;
                Assert.That(assets.All(asset => asset == null), Is.True, id);
            }
        }

        // 浅滩中心按模板原始相对位置（原场地半宽/半深的比例）计算，×1 与 ×5 都落在同一相对位置。
        private static Vector3 BankCenter(Room room, string id)
        {
            var half = room.Bounds.extents;
            return id switch
            {
                "ink.ots.combat.bay" => new Vector3(-3f / 16f * half.x, 0f, -8f / 15f * half.z),
                "ink.ots.combat.bridge" => new Vector3(0f, 0f, -5f / 15f * half.z),
                "ink.fp.combat.gallery" => new Vector3(0f, 0f, -11f / 19f * half.z),
                "ink.fp.combat.ferry" => new Vector3(0f, 0f, -6f / 17f * half.z),
                _ => Vector3.zero,
            };
        }

        [UnityTest]
        public IEnumerator Ferry_FirstPersonLowBank() => Compare("ink.fp.combat.ferry", ViewModeId.FirstPerson);

        [UnityTest]
        public IEnumerator Bay_OverShoulderAtWall() => Compare("ink.ots.combat.bay", ViewModeId.OverTheShoulder);

        [UnityTest]
        public IEnumerator Bay_OverShoulderPullsInAtSouthWall()
        {
            RenderProbe.RequireGraphics();
            Camera.aspect = RenderProbe.Width / (float)RenderProbe.Height;
            GameInput.SetMode(InputMode.Gameplay);
            Bootstrap.Rendering.Style.ApplyEnvironment(Camera);
            using var room = Build("ink.ots.combat.bay");
            // 站在缩放后南墙内沿 2 米处（横向 -4.8/16 场地半宽）面向房间：理想越肩机位会落到墙外，镜头装置必须被南墙挡住并拉近。
            var position = new Vector3(-0.3f * room.Bounds.extents.x, 0f, -room.Bounds.extents.z + 2f);
            var spawn = room.EnemySpawns[0].Position;
            var yaw = Quaternion.LookRotation(spawn - position).eulerAngles.y;
            SpawnPlayer(Views, position, yaw);
            Views.Enter(room.ViewMode, room.CreateViewContext(Player));
            Views.SetLook(yaw, 15f);
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);
            var rig = (OverShoulderRig)Views.Rig;
            var wall = room.Root.Find(RoomBuilder.PerimeterName + "/South").GetComponent<Collider>();
            Assert.That(rig.IdealCameraPosition().z, Is.LessThan(wall.bounds.max.z));
            Assert.That(rig.Follow.CurrentObstacle, Is.SameAs(wall));
            Assert.That(Camera.transform.position.z, Is.GreaterThan(wall.bounds.max.z));
            Views.Exit();
        }

        private IEnumerator Compare(string id, ViewModeId mode)
        {
            RenderProbe.RequireGraphics();
            Camera.aspect = RenderProbe.Width / (float)RenderProbe.Height;
            GameInput.SetMode(InputMode.Gameplay);
            Bootstrap.Rendering.Style.ApplyEnvironment(Camera);
            if (!Combat.Content.Enemies.Contains(Shadow))
                Combat.Content.Enemies.Add(GameContent.LoadCrossing(GameContent.DefaultDataDirectory).Database.Enemies.Get(Shadow));
            using var room = Build(id);
            Assert.That(room.ViewMode, Is.EqualTo(mode));
            Assert.That(room.World, Is.EqualTo("world.ink"));
            // 站位都相对缩放后的浅滩中心按角色尺度偏移，不写死放大的世界坐标；像素采样窗口按浅滩包围盒比例取。
            var bankCenter = BankCenter(room, id);
            var position = id == "ink.ots.combat.bay"
                // 砚湾：站在放大后的浅滩南侧（浅滩中心 + 原始角色尺度偏移），墨影起手的预警线仍横跨浅滩；
                // 贴墙镜头行为另由 Bay_OverShoulderPullsInAtSouthWall 验证。
                ? bankCenter + new Vector3(-1.8f, room.FloorHeight, -5.8f)
                // 低岸：站在缩放后的浅滩南侧，横向错开 14 米，保留偏离世界 Z 轴的斜向起手。
                : bankCenter + new Vector3(-14f, room.FloorHeight, -4f);
            var spawn = room.EnemySpawns[0].Position;
            var yaw = Quaternion.LookRotation(spawn - position).eulerAngles.y;
            SpawnPlayer(Views, position, yaw);
            Views.Enter(room.ViewMode, room.CreateViewContext(Player));
            Views.SetLook(yaw, 15f);
            using var ink = new InkWorld(Bootstrap, room);
            var bank = room.PropRoot.Find("Ink Landscape/Shallows").GetComponent<MeshRenderer>();
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);
            Bootstrap.Enemies.BindRoom(room);
            try
            {
                var shadow = Bootstrap.Enemies.Spawn(Shadow, spawn);
                Assert.That(shadow.Navigator.UsesNavMesh, Is.True);
                // 放大后墨影从更远的刷怪点接近，等待预算按房间比例换算。
                var warningDeadline = Time.time + 15f * Mathf.Max(1f, room.ScaleFactor);
                while (shadow.CurrentWarning == null && Time.time < warningDeadline) yield return null;
                var warning = shadow.CurrentWarning;
                Assert.That(warning, Is.Not.Null, "墨影必须从本房刷怪点接近并实际起手");
                Assert.That(warning.Shape, Is.EqualTo(EnemyWarningShape.Line));
                Assert.That(warning.Parryable, Is.False);
                Assert.That(warning.UnparryableMarker.activeInHierarchy, Is.True);
                yield return RenderProbe.Capture(Camera, _ => { });
                Assert.That(shadow.State, Is.EqualTo(EnemyState.Windup));
                Assert.That(shadow.CurrentWarning, Is.SameAs(warning));
                Assert.That(warning.Mark.Progress, Is.InRange(0.01f, 0.99f));
                Assert.That(Views.Current.Id, Is.EqualTo(mode));
                Assert.That(Player.Position.y, Is.EqualTo(room.FloorHeight).Within(0.08f));
                Assert.That(bank.enabled && bank.gameObject.activeInHierarchy, Is.True);
                Assert.That(bank.bounds.max.y, Is.LessThan(room.FloorHeight + ReadabilityKit.GroundLift));
                if (mode == ViewModeId.FirstPerson)
                    Assert.That(Vector3.Distance(Camera.transform.position, Player.EyePosition), Is.LessThan(0.001f));

                // 只推进装饰的墨势消退，真实起手和两条边界须保持可见。
                var target = CreateEnemyUnit();
                Strike(Player.Unit, target, 1f);
                Assert.That(ink.Stacks, Is.EqualTo(1));
                var stroke = room.PropRoot.Find("Ink Landscape/Ink Stroke 1").GetComponent<MeshRenderer>();
                Assert.That(stroke.enabled, Is.True);
                var edges = warning.Mark.GetComponentsInChildren<LineRenderer>();
                Assert.That(edges.Length, Is.EqualTo(2));
                ink.Tick(1.6f);
                Assert.That(ink.Stacks, Is.Zero);
                Assert.That(stroke.enabled, Is.False);
                Assert.That(edges.All(e => e.enabled && e.gameObject.activeInHierarchy), Is.True);
                var direction = Planar(Player.Position - shadow.Position).normalized;
                Assert.That(Mathf.Abs(direction.x), Is.GreaterThan(0.1f), "起手必须偏离世界 Z 轴");
                Assert.That(Vector3.Angle(warning.Direction, direction), Is.LessThan(0.5f));
                var radius = shadow.Attack.Def.Shape.Radius;
                var (on, off) = CapturePair(id, edges);
                var sides = new HashSet<int>();
                foreach (var edge in edges)
                {
                    Assert.That(edge.useWorldSpace && edge.positionCount >= 2, Is.True);
                    var points = new Vector3[edge.positionCount];
                    edge.GetPositions(points);
                    var start = points[0];
                    var end = points[points.Length - 1];
                    var offset = Vector3.Dot(start - shadow.Position, Vector3.Cross(Vector3.up, direction));
                    Assert.That(Mathf.Abs(offset), Is.EqualTo(radius).Within(0.02f));
                    sides.Add(offset > 0 ? 1 : -1);
                    for (var i = 1; i < points.Length; i++)
                        Assert.That(Vector3.Angle(Planar(points[i] - points[i - 1]), direction), Is.LessThan(0.5f));
                    Assert.That(Planar(end - start).magnitude, Is.GreaterThanOrEqualTo(shadow.DistanceToPlayer - 0.1f));
                    CheckPixels(on, off, points, bank.bounds, id + " side=" + offset);
                }
                Assert.That(sides.Count, Is.EqualTo(2), "两条线必须分居攻击轴两侧");
            }
            finally { Bootstrap.Enemies.Clear(); }
        }

        private (RenderProbe.Frame on, RenderProbe.Frame off) CapturePair(string id, LineRenderer[] edges)
        {
            const int width = RenderProbe.Width, height = RenderProbe.Height;
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..",
                "20261215-隙光-现行规格实现", "_work", "ink-views"));
            Directory.CreateDirectory(folder);
            var frame = Time.frameCount;
            var view = Camera.worldToCameraMatrix;
            var projection = Camera.projectionMatrix;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            var request = new RenderPipeline.StandardRequest { destination = target };
            RenderProbe.Frame Read(string suffix)
            {
                RenderPipeline.SubmitRenderRequest(Camera, request);
                Assert.That(Time.frameCount, Is.EqualTo(frame));
                Assert.That(Camera.worldToCameraMatrix == view && Camera.projectionMatrix == projection, Is.True);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(folder, id + suffix + ".png"), image.EncodeToPNG());
                return new RenderProbe.Frame(image.GetPixels32(), Camera);
            }
            try
            {
                Assert.That(RenderPipeline.SupportsRenderRequest(Camera, request), Is.True);
                var on = Read("-on");
                foreach (var edge in edges) edge.enabled = false;
                return (on, Read("-off"));
            }
            finally
            {
                foreach (var edge in edges) edge.enabled = true;
                RenderTexture.active = previous;
                Object.Destroy(image);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private static void CheckPixels(RenderProbe.Frame on, RenderProbe.Frame off, Vector3[] points,
            Bounds bank, string label)
        {
            var palette = ReadabilityPalette.Get(ReadabilityRole.HostileWarning);
            var visible = new HashSet<Vector2Int>();
            var crossing = 0;
            for (var i = 1; i < 80; i++)
            {
                var t = i * (points.Length - 1) / 80f;
                var segment = Mathf.FloorToInt(t);
                var point = Vector3.Lerp(points[segment], points[segment + 1], t - segment);
                var v = on.Camera.WorldToViewportPoint(point);
                if (v.z <= on.Camera.nearClipPlane || v.x <= 0 || v.x >= 1 || v.y <= 0 || v.y >= 1) continue;
                // 浅滩网格随房间 ×5：以浅滩包围盒中心为基准、按同样相对比例取经过浅滩中心的一段（不写死世界坐标窗口）。
                // 像素下限是 1080p 下预警线的可读性阈值，房间放大不缩小屏幕上的预警线，因此保持原值。
                var onBank = Mathf.Abs(point.z - bank.center.z) < bank.size.z * 0.3f
                    && Mathf.Abs(point.x - bank.center.x) < bank.size.x * 0.25f;
                var p = on.PixelOf(point);
                var color = on.At(p.x, p.y);
                if (RenderProbe.MaxChannelDifference(color, off.At(p.x, p.y)) < 40) continue;
                if (!RenderProbe.Near(color, palette.Core, 75) && !RenderProbe.Near(color, palette.Fill, 75)) continue;
                if (visible.Add(p) && onBank)
                    crossing++;
            }
            Debug.Log($"[Ink] {label} visible={visible.Count} bank={crossing}");
            Assert.That(visible.Count, Is.AtLeast(16), label + " 预警色像素不足");
            Assert.That(crossing, Is.AtLeast(2), label + " 浅滩上的危险线不可辨");
        }
    }
}
