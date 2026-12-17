using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Game.Enemies;
using Shards.Game.Input;
using Shards.Game.Projectiles;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    // P168 / W05：正式田园房、主镜头和射手起手。只合成交叉弹量、暗背景和 FXAA 条件。
    public sealed class P168ReadabilityTests : GameplayTestBase
    {
        private const int Width = RenderProbe.Width, Height = RenderProbe.Height;
        private const float Yaw = 65f;
        private Camera Camera => Bootstrap.MainCamera;

        protected override IEnumerator OnSceneReady()
        {
            RenderProbe.RequireGraphics();
            Camera.aspect = Width / (float)Height;
            GameInput.SetMode(InputMode.Gameplay);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Orchard_OverShoulder() => Compare("pastoral.ots.combat.orchard", ViewModeId.OverTheShoulder);

        [UnityTest]
        public IEnumerator Courtyard_FirstPerson() => Compare("pastoral.fp.combat.courtyard", ViewModeId.FirstPerson);

        [UnityTest]
        public IEnumerator Pillars_TopDown2D() => Compare("pastoral.td2d.combat.pillars", ViewModeId.TopDown2D);

        private IEnumerator Compare(string template, ViewModeId mode)
        {
            var style = Bootstrap.Rendering.Style;
            using var room = Bootstrap.RoomTemplates.Find(template).Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Style = slot => style.GetMaterial(slot switch
                {
                    RoomStyleSlots.Ground => StyleSlot.Ground,
                    RoomStyleSlots.Wall => StyleSlot.Wall,
                    RoomStyleSlots.Cover => StyleSlot.Wood,
                    RoomStyleSlots.Platform => StyleSlot.Platform,
                    _ => StyleSlot.Prop,
                }),
            });
            Assert.That(room.ViewMode, Is.EqualTo(mode));
            var factor = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            SpawnPlayer(Views, new Vector3(-3f * factor, 0f, -10f * factor), Yaw);
            Views.Enter(mode, room.CreateViewContext(Player));
            Views.SetLook(Yaw, 17f);
            style.ApplyEnvironment(Camera);
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettleFrames);
            Assert.That(Views.Current.Id, Is.EqualTo(mode));
            Assert.That(Camera.orthographic, Is.EqualTo(mode == ViewModeId.TopDown2D));

            var shooter = Bootstrap.Enemies.Spawn("enemy.shooter", Player.Position + new Vector3(7f, 0f, 2.6f));
            for (var i = 0; i < 180 && shooter.CurrentWarning == null; i++) yield return null;
            var warning = shooter.CurrentWarning;
            Assert.That(warning, Is.Not.Null, "前提：正式射手已开始起手");
            Assert.That(warning.Duration, Is.AtLeast(0.4f));
            var mark = warning.Mark.transform;
            var arrows = mark.Find("Warning Chevrons");
            Assert.That(arrows, Is.Not.Null);
            var facing = mark.forward;
            var shape = shooter.Attack.Def.Shape;
            Assert.That(Mathf.Abs(facing.x), Is.GreaterThan(0.5f), "预警须偏离世界 Z 轴超过 30°");
            Assert.That(Mathf.Abs(facing.z), Is.GreaterThan(0.2f), "预警也不能贴着 X 轴");
            Assert.That(mark.lossyScale.x, Is.EqualTo(2f * shape.Radius).Within(0.001f));
            Assert.That(mark.lossyScale.z, Is.EqualTo(shape.Length).Within(0.001f));
            Assert.That(Planar(mark.TransformPoint(Vector3.back * 0.5f) - shooter.Position).magnitude, Is.LessThan(0.01f));
            yield return RenderProbe.Capture(Camera, _ => { }); // 预热真实地标材质
            Assert.That(Bootstrap.Projectiles.Active, Is.Empty);
            var shots = Crossfire(shooter, mode);
            for (var frame = 0; frame < 4; frame++) yield return null;
            Assert.That(shooter.State, Is.EqualTo(EnemyState.Windup));
            Assert.That(warning.Mark.Progress, Is.EqualTo(shooter.Attack.PhaseProgress).Within(0.001f));
            Assert.That(Bootstrap.Projectiles.Active.Count, Is.EqualTo(24));
            var bodies = new List<Renderer>();
            for (var i = 0; i < shots.Count; i++)
            {
                var (p, origin) = shots[i];
                Assert.That(p.IsFlying && p.Faction == Faction.Enemy && p.State.Owner == shooter.Unit, Is.True);
                var motion = p.Position - origin;
                Assert.That(motion.magnitude, Is.GreaterThan(0.8f));
                Assert.That(Mathf.Abs(motion.normalized.x), Is.GreaterThan(0.5f));
                if (i % 2 == 1)
                {
                    var other = shots[i - 1];
                    Assert.That(other.origin.z, Is.LessThan(origin.z));
                    Assert.That(other.p.Position.z, Is.GreaterThan(p.Position.z), "两发实弹必须已经交叉");
                    Assert.That(other.p.Position.x, Is.EqualTo(p.Position.x).Within(0.001f));
                    Assert.That(other.p.Position.y, Is.EqualTo(p.Position.y).Within(0.001f));
                }
                bodies.Add(p.GetComponent<Renderer>());
            }
            Capture(room, mode.ToString(), bodies, mark.GetComponent<Renderer>(), arrows.GetComponent<Renderer>());

            // 清掉夹具负载，单独跟踪本次起手自然射出的第一弹，按实际位移核对预警方向。
            Bootstrap.Projectiles.ClearAll();
            for (var i = 0; i < 60 && Bootstrap.Projectiles.Active.Count == 0; i++) yield return null;
            Assert.That(Bootstrap.Projectiles.Active.Count, Is.EqualTo(1));
            var shot = Bootstrap.Projectiles.Active[0];
            Assert.That(shot.State.Owner, Is.SameAs(shooter.Unit));
            Assert.That(warning.IsFinished, Is.True);
            var start = shot.Position;
            yield return null;
            Assert.That(shot.IsFlying && shot.Faction == Faction.Enemy, Is.True);
            var travel = Planar(shot.Position - start);
            Assert.That(travel.magnitude, Is.GreaterThan(0.1f));
            Assert.That(Mathf.Abs(travel.normalized.x), Is.GreaterThan(0.5f));
            Assert.That(Vector3.Angle(travel, facing), Is.LessThan(0.5f));
            Assert.That(mark == null && arrows == null, Is.True);
            Debug.Log($"[P168] {mode} warning={facing:F4} actual={travel.normalized:F4}");
        }

        // 12 组各两发，相同高度与 X 速度、相反 Z 速度，第二帧相交，第四帧轮廓分离。
        private List<(Projectile p, Vector3 origin)> Crossfire(EnemyActor shooter, ViewModeId mode)
        {
            var data = shooter.CurrentAttack.Projectile;
            var spec = new ProjectileSpec { Speed = data.Speed, Range = data.Speed * data.Lifetime, Radius = data.Radius };
            var shots = new List<(Projectile, Vector3)>();
            for (var row = 0; row < 3; row++)
            for (var col = 0; col < 4; col++)
            {
                // 院落最左列须避开南坡，越肩最左列须让开玩家模型。
                var side = (mode == ViewModeId.FirstPerson ? -1.35f : 0.5f) + col * 1.3f;
                var cross = mode == ViewModeId.TopDown2D
                    ? Player.Position + new Vector3(0.8f + col * 1.45f, 1f, 1f + row * 1.5f)
                    : Player.Position + Quaternion.Euler(0, Yaw, 0) * new Vector3(side, 0.65f + row * 0.6f, 4.8f);
                for (var sign = 1; sign >= -1; sign -= 2)
                {
                    var dir = new Vector3(-0.6f, 0f, sign * 0.8f);
                    var state = new ProjectileState(shooter.Unit, Combat.Context.NextAttackId()) { BaseDamage = 1f };
                    var p = Bootstrap.Projectiles.Launch(state, spec, cross - dir * (2f * FrameSeconds * data.Speed), dir);
                    Assert.That(p, Is.Not.Null);
                    shots.Add((p, p.Position));
                }
            }
            return shots;
        }

        private void Capture(Room room, string id, List<Renderer> bodies, Renderer mark, Renderer arrows)
        {
            Assert.That(mark.enabled && arrows.enabled && arrows.gameObject.activeInHierarchy, Is.True);
            foreach (var body in bodies) Assert.That(body.enabled && body.gameObject.activeInHierarchy, Is.True);
            var directory = System.Environment.GetEnvironmentVariable("SHARDS_P168_DIR")
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots", "P168"));
            Directory.CreateDirectory(directory);
            // Shards.Tests 不直接引用 URP。仅在测试相机打开管线内置 FXAA，不改项目管线或共享材质。
            var type = GraphicsSettings.currentRenderPipeline.GetType().Assembly.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData", true);
            var cameraData = Camera.GetComponent(type) ?? Camera.gameObject.AddComponent(type);
            var post = type.GetProperty("renderPostProcessing");
            var aa = type.GetProperty("antialiasing");
            var oldPost = post.GetValue(cameraData);
            var oldAA = aa.GetValue(cameraData);
            var pose = Camera.worldToCameraMatrix;
            var projection = Camera.projectionMatrix;
            var frame = Time.frameCount;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(Width, Height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var previous = RenderTexture.active;
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            var request = new RenderPipeline.StandardRequest { destination = target };
            RenderProbe.Frame Read(string name)
            {
                RenderPipeline.SubmitRenderRequest(Camera, request);
                Assert.That(Time.frameCount, Is.EqualTo(frame));
                Assert.That(Camera.worldToCameraMatrix == pose && Camera.projectionMatrix == projection, Is.True, "对照机位或投影发生变化");
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), image.EncodeToPNG());
                return new RenderProbe.Frame(image.GetPixels32(), Camera);
            }

            try
            {
                Assert.That(RenderPipeline.SupportsRenderRequest(Camera, request), Is.True);
                aa.SetValue(cameraData, System.Enum.Parse(aa.PropertyType, "FastApproximateAntialiasing"));
                Debug.Log($"[P168] {id} frame={frame} camera={Camera.transform.position:F4} euler={Camera.transform.eulerAngles:F4} output={directory}");
                foreach (var dark in new[] { false, true })
                {
                    if (dark) DarkenRoom(room);
                    RenderProbe.Frame unprocessed = null;
                    foreach (var enabled in new[] { false, true })
                    {
                        var name = id + (dark ? "-dark" : "-day") + (enabled ? "-fxaa" : "-off");
                        post.SetValue(cameraData, enabled);
                        var full = Read(name + "-full");
                        arrows.enabled = false;
                        var noArrows = Read(name + "-no-arrows");
                        arrows.enabled = true;
                        foreach (var body in bodies) body.enabled = false;
                        var noShots = Read(name + "-no-shots");
                        arrows.enabled = mark.enabled = false;
                        var clean = Read(name + "-clean");
                        arrows.enabled = mark.enabled = true;
                        foreach (var body in bodies) body.enabled = true;

                        if (enabled)
                        {
                            var changed = 0;
                            for (var i = 0; i < full.Pixels.Length; i++)
                                if (RenderProbe.MaxChannelDifference(full.Pixels[i], unprocessed.Pixels[i]) >= 8) changed++;
                            Assert.That(changed, Is.GreaterThan(100), $"{name} 前提：后处理开关应实际改变画面");
                        }
                        else unprocessed = full;
                        CheckShots(name, bodies, full, noShots, dark, room.ScaleFactor);
                        CheckWarning(name, mark.transform, arrows.transform, full, noArrows, noShots, clean, room.ScaleFactor);
                    }
                }
            }
            finally
            {
                arrows.enabled = mark.enabled = true;
                foreach (var body in bodies) body.enabled = true;
                post.SetValue(cameraData, oldPost);
                aa.SetValue(cameraData, oldAA);
                RenderTexture.active = previous;
                Object.Destroy(image);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        // 仅改本房水彩表面的颜料和纸色。角色、光照、敌弹和箭纹均保持原样。
        private static void DarkenRoom(Room room)
        {
            var block = new MaterialPropertyBlock();
            foreach (var surface in room.Root.GetComponentsInChildren<MeshRenderer>())
            {
                var material = surface.sharedMaterial;
                if (!material || !material.HasProperty("_WashColor")) continue;
                surface.GetPropertyBlock(block);
                foreach (var key in new[] { "_BaseColor", "_WashColor", "_TopColor", "_PatchColor", "_PaperColor" })
                    block.SetColor(key, material.GetColor(key) * 0.22f);
                surface.SetPropertyBlock(block);
            }
        }

        private static void CheckShots(string name, List<Renderer> bodies, RenderProbe.Frame full, RenderProbe.Frame empty, bool dark, float roomScale)
        {
            var backgrounds = 0;
            var weakest = 16;
            // 俯视镜头正交范围按房间比例放大，弹丸在屏幕上的半径按比例缩小；轮廓检测阈值同样相对换算。
            var zoom = full.Camera.orthographic ? Mathf.Max(1f, roomScale) : 1f;
            var minRadius = zoom > 1f ? 1f : 6f;
            foreach (var body in bodies)
            {
                var world = body.bounds.center;
                var center = full.PixelOf(world);
                var radius = (full.PixelOf(world + full.Camera.transform.right * body.bounds.extents.x) - center).magnitude;
                var label = $"{name} {body.name} pixel={center} radius={radius}";
                Assert.That(full.Camera.WorldToViewportPoint(world).z, Is.GreaterThan(full.Camera.nearClipPlane), label);
                Assert.That(radius, Is.GreaterThanOrEqualTo(minRadius), label);
                Assert.That(center.x, Is.InRange(2 * (int)radius, Width - 2 * (int)radius), label);
                Assert.That(center.y, Is.InRange(2 * (int)radius, Height - 2 * (int)radius), label);
                var bg = empty.At(center.x, center.y);
                var luminance = RenderProbe.Luminance(bg);
                if (dark ? luminance < 0.08f : luminance > 0.2f) backgrounds++;
                var pixel = full.At(center.x, center.y);
                Assert.That(pixel.r > pixel.g + 18 && pixel.r > pixel.b + 24, Is.True,
                    $"{label} 弹心没有红橙警示色 {RenderProbe.Describe(pixel)}");
                Assert.That(RenderProbe.MaxChannelDifference(pixel, bg), Is.AtLeast(40), $"{label} 弹心与背景无法区分");

                // 沿 16 个方向找轮廓。半径附近须在 3 像素内从明显异于背景回落到背景，不能只剩模糊色块。
                var edges = 0;
                for (var ray = 0; ray < 16; ray++)
                {
                    var angle = ray * Mathf.PI / 8f;
                    var unit = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    int Delta(int distance)
                    {
                        var p = center + Vector2Int.RoundToInt(unit * distance);
                        return RenderProbe.MaxChannelDifference(full.At(p.x, p.y), empty.At(p.x, p.y));
                    }
                    for (var d = (int)(0.7f * radius); d <= 1.35f * radius; d++)
                    {
                        if (Delta(d) < 45 || Delta(d + 3) > 15) continue;
                        edges++;
                        break;
                    }
                }
                Assert.That(edges, Is.AtLeast(10), $"{label} 清楚的边缘只有 {edges}/16");
                weakest = Mathf.Min(weakest, edges);
            }
            Debug.Log($"[P168] {name} bullets={bodies.Count} minEdges={weakest}/16 backgroundSamples={backgrounds}");
            Assert.That(backgrounds, Is.AtLeast(6), $"{name} 前提：弹丸实际所在背景没有达到目标明暗");
        }

        private static void CheckWarning(string name, Transform mark, Transform arrows, RenderProbe.Frame full,
            RenderProbe.Frame noArrows, RenderProbe.Frame noShots, RenderProbe.Frame clean, float roomScale)
        {
            // 俯视镜头随房间比例拉远后箭纹只有几个像素，单翼像素要求按比例取有效值。
            var zoom = full.Camera.orthographic ? Mathf.Max(1f, roomScale) : 1f;
            var wingMin = zoom > 1f ? 1 : 3;
            var vertices = arrows.GetComponent<MeshFilter>().sharedMesh.vertices;
            Assert.That(vertices.Length, Is.GreaterThanOrEqualTo(6));
            Assert.That(vertices.Length % 6, Is.Zero);
            var palette = ReadabilityPalette.Get(ReadabilityRole.HostileWarning);
            var visible = 0;
            for (var i = 0; i < vertices.Length; i += 6)
            {
                Vector3 Middle(int j) => arrows.TransformPoint((vertices[i + j] + vertices[i + j + 1]) * 0.5f);
                var tip = Middle(2);
                var tail = (Middle(0) + Middle(4)) * 0.5f;
                Assert.That(Vector3.Angle(tip - tail, mark.forward), Is.LessThan(0.5f), name);
                // 同一枚箭纹的左右翼均须在密集弹幕中贡献独立的警示色像素。
                var pixels = new HashSet<Vector2Int>();
                int Wing(int column)
                {
                    var before = pixels.Count;
                    for (var step = 1; step <= 9; step++)
                    {
                        var point = Vector3.Lerp(Middle(column), tip, step * 0.1f);
                        if (full.Camera.WorldToViewportPoint(point).z <= full.Camera.nearClipPlane) continue;
                        var p = full.PixelOf(point);
                        if (p.x < 0 || p.x >= Width || p.y < 0 || p.y >= Height) continue;
                        if (zoom > 1f)
                        {
                            // 拉远后箭纹只有 1–2 像素且与地面混色：在 1 像素邻域内按相对关掉箭纹时的明显变化计数。
                            var hit = false;
                            for (int dy = -1; dy <= 1 && !hit; dy++)
                            for (int dx = -1; dx <= 1 && !hit; dx++)
                            {
                                int x = p.x + dx, y = p.y + dy;
                                if (x < 0 || x >= Width || y < 0 || y >= Height) continue;
                                if (RenderProbe.MaxChannelDifference(full.At(x, y), noArrows.At(x, y)) >= 8) hit = true;
                            }

                            if (hit) pixels.Add(p);
                            continue;
                        }

                        var color = full.At(p.x, p.y);
                        if (RenderProbe.MaxChannelDifference(color, noArrows.At(p.x, p.y)) >= 24 &&
                            (RenderProbe.Near(color, palette.Core, 80) || RenderProbe.Near(color, palette.Fill, 80))) pixels.Add(p);
                    }
                    return pixels.Count - before;
                }
                if (Wing(0) >= wingMin && Wing(4) >= wingMin) visible++;
            }
            Assert.That(visible, Is.Positive, $"{name} 实际画面中没有一枚双翼清楚的偏轴箭纹");
            foreach (var side in new[] { -1f, 1f })
            {
                var boundary = 0;
                for (var step = 1; step < 80; step++)
                {
                    var z = step / 80f - 0.5f;
                    var inside = mark.TransformPoint(side * 0.35f, 0, z);
                    var outside = mark.TransformPoint(side * 0.75f, 0, z);
                    var v = full.Camera.WorldToViewportPoint(outside);
                    if (v.z <= full.Camera.nearClipPlane || v.x < 0.02f || v.x > 0.98f || v.y < 0.02f || v.y > 0.98f) continue;
                    var insideDiff = zoom > 1f ? 8 : 32;
                    var outsideDiff = zoom > 1f ? 5 : 16;
                    if (RenderProbe.MaxChannelDifference(noShots.AtWorld(inside), clean.AtWorld(inside)) >= insideDiff &&
                        RenderProbe.MaxChannelDifference(noShots.AtWorld(outside), clean.AtWorld(outside)) < outsideDiff) boundary++;
                }
                var minBoundary = zoom > 1f ? 3 : 5;
                Assert.That(boundary, Is.AtLeast(minBoundary), $"{name} 预警侧边 {side} 与实弹路径不符或不可辨");
            }
            Debug.Log($"[P168] {name} visibleChevrons={visible}/{vertices.Length / 6}");
        }
    }
}
