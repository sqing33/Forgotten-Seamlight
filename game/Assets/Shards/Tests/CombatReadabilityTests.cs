using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Shards.Game.Enemies;
using Shards.Game.Rendering.Readability;
using Shards.Game.Input;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    // 固定 60 Hz,直接使用 Main 的敌人调度、房间模板、镜头和真实输入链。不要搭 TestArena。
    public sealed class CombatReadabilityTests : GameplayTestBase
    {
        private Room _room;
        private Camera Camera => Bootstrap.MainCamera;

        protected override IEnumerator OnSceneReady()
        {
            RenderProbe.RequireGraphics();
            Camera.aspect = 16f / 9f;
            GameInput.SetMode(InputMode.Gameplay);
            Bootstrap.Settings.CameraShakeStrength = 0f;
            yield return null;
        }

        [TearDown]
        public void ReleaseRoom() => _room?.Dispose();

        private IEnumerator Enter(string template, Vector3 position, float yaw)
        {
            _room = Bootstrap.RoomTemplates.Find(template).Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
            // 模板坐标按未放大场地书写；房间长宽 ×5 后玩家站位也按同一比例换算。
            var factor = _room.ScaleFactor > 0f ? _room.ScaleFactor : 1f;
            position = new Vector3(position.x * factor, position.y, position.z * factor);
            SpawnPlayer(Views, position, yaw);
            Views.Enter(_room.ViewMode, _room.CreateViewContext(Player));
            if (_room.ViewMode != ViewModeId.TopDown2D)
            {
                Views.SetLook(yaw, 17f);
            }

            yield return WaitUntilGrounded();
            DisablePlayerCrits();
            Assert.That(Player.Weapons.Give("weapon.iron_blade"), Is.Not.Null);
            yield return WaitFrames(CameraSettleFrames);
        }

        [UnityTest]
        public IEnumerator Orchard_SwipeAndCounter()
        {
            yield return Enter("pastoral.ots.combat.orchard", new Vector3(-3f, 0f, -9f), 65f);
            var chaser = Bootstrap.Enemies.Spawn("enemy.chaser", Player.Position + new Vector3(1.52f, 0f, 0.03f));
            var hp = Player.Health;
            yield return Telegraph(chaser, "sector");
            var sector = chaser.CurrentWarning;
            var mark = sector.Mark.transform;
            var shape = chaser.Attack.Def.Shape;
            var towardPlayer = Planar(Player.Position - chaser.Position).normalized;
            Assert.That(Mathf.Abs(towardPlayer.x), Is.GreaterThan(0.5f), "前提:斜向横扫");
            Assert.That(Vector3.Angle(mark.forward, towardPlayer), Is.LessThan(0.5f));
            Assert.That(Planar(mark.position - chaser.Position).magnitude, Is.LessThan(0.01f));
            Assert.That(mark.lossyScale.x, Is.EqualTo(2f * shape.Radius).Within(0.001f));
            Assert.That(mark.lossyScale.z, Is.EqualTo(mark.lossyScale.x).Within(0.001f));
            var props = new MaterialPropertyBlock();
            mark.GetComponent<Renderer>().GetPropertyBlock(props);
            Assert.That(props.GetFloat(ReadabilityKit.SectorHalfAngleId) * 2f, Is.EqualTo(shape.Angle).Within(0.01f));
            for (var i = 0; i < 60 && Player.Health == hp; i++) yield return null;
            Assert.That(Player.Health, Is.LessThan(hp), "前提:横扫实际造成伤害");
            Assert.That(sector.IsFinished, Is.True, "生效时预警结束");
            Assert.That(Player.Weapons.Feedback.HurtIndicatorVisible, Is.True);
            CapturePair("hurt", Player.Weapons.Feedback.HurtRenderer);
            yield return Snapshot("hurt");
            yield return WaitGameSeconds(0.35f);
            Assert.That(Player.Weapons.Feedback.HurtIndicatorVisible, Is.False);
            var enemyHp = chaser.Unit.Health;
            yield return Tap(Mouse.leftButton);
            for (var i = 0; i < 60 && chaser.Unit.Health == enemyHp; i++) yield return null;
            Assert.That(chaser.Unit.Health, Is.LessThan(enemyHp), "前提:铁刃实际命中追击者");
            Assert.That(Player.Weapons.Feedback.ActiveEffectCount, Is.Positive);
            var spark = GameObject.Find("Hit Spark");
            Assert.That(spark, Is.Not.Null, "前提:命中特效在场景里");
            CapturePair("hit", spark.GetComponent<Renderer>());
            yield return Snapshot("hit");
            yield return WaitGameSeconds(0.25f);
            Assert.That(Player.Weapons.Feedback.ActiveEffectCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator Orchard_Shot() => Shot("pastoral.ots.combat.orchard", "shoulder");

        [UnityTest]
        public IEnumerator Courtyard_Shot() => Shot("pastoral.fp.combat.courtyard", "first");

        [UnityTest]
        public IEnumerator Pillars_Shot() => Shot("pastoral.td2d.combat.pillars", "top");

        private IEnumerator Shot(string template, string id)
        {
            yield return Enter(template, new Vector3(-3f, 0f, -10f), 50f);
            var shooter = Bootstrap.Enemies.Spawn("enemy.shooter", Player.Position + new Vector3(7f, 0f, 2.6f));
            Vector3? shot = null;
            Bootstrap.Projectiles.Spawned += p =>
            {
                if (!shot.HasValue && ReferenceEquals(p.State.Owner, shooter.Unit)) shot = p.Direction;
            };
            yield return Telegraph(shooter, id);
            var warning = shooter.CurrentWarning;
            var mark = warning.Mark.transform;
            var facing = mark.forward;
            var shape = shooter.Attack.Def.Shape;
            Assert.That(mark.lossyScale.x, Is.EqualTo(shape.Radius * 2f).Within(0.001f));
            Assert.That(mark.lossyScale.z, Is.EqualTo(shape.Length).Within(0.001f));
            Assert.That(Planar(mark.TransformPoint(Vector3.back * 0.5f) - shooter.Position).magnitude, Is.LessThan(0.01f));
            for (var i = 0; i < 60 && !shot.HasValue; i++) yield return null;
            Assert.That(shot.HasValue, Is.True, "前提:射手已经发射");
            var dir = Planar(shot.Value).normalized;
            Assert.That(Mathf.Abs(dir.x), Is.GreaterThan(0.5f), "前提:实际弹道偏离世界 Z 轴超过 30°");
            Assert.That(Mathf.Abs(dir.z), Is.GreaterThan(0.1f), "前提:首发也不能贴着正负 X 轴");
            Assert.That(Vector3.Angle(facing, dir), Is.LessThan(0.5f));
            Assert.That(warning.IsFinished, Is.True);
            yield return null;
            Assert.That(mark == null, Is.True);
        }

        private IEnumerator Telegraph(EnemyActor enemy, string id)
        {
            for (var i = 0; i < 180 && enemy.CurrentWarning == null; i++) yield return null;
            var warning = enemy.CurrentWarning;
            Assert.That(warning, Is.Not.Null, "前提:真实敌人起手");
            Assert.That(warning.Duration, Is.EqualTo(enemy.Attack.Def.Windup).Within(0.001f));
            yield return WaitFrames(12);
            Assert.That(enemy.State, Is.EqualTo(EnemyState.Windup));
            Assert.That(warning.Mark.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(warning.Mark.Progress, Is.EqualTo(enemy.Attack.PhaseProgress).Within(0.001f));
            yield return Snapshot(id);
            Assert.That(enemy.State, Is.EqualTo(EnemyState.Windup), "前提:图形读回期间仍在起手");
            AssertChevronsVisible(warning.Mark.transform, id);
        }

        // Snapshot 保留原地标的对照帧。预热后在同一游戏帧内再渲染两次,只关掉箭纹渲染器,
        // 两次读回之间没有任何东西被推进,所以差异只可能来自箭纹。
        // 逐枚箭纹附近被角色或场景挡住是正常的;整片看不出预警色才是回归。
        private void AssertChevronsVisible(Transform mark, string id)
        {
            var arrows = mark.Find("Warning Chevrons");
            Assert.That(arrows, Is.Not.Null, $"{id}:预警地标上没有箭纹物体");
            var renderer = arrows.GetComponent<MeshRenderer>();
            Assert.That(renderer.enabled && arrows.gameObject.activeInHierarchy, Is.True, $"{id}:箭纹物体没有处于渲染状态");
            var vertices = arrows.GetComponent<MeshFilter>().sharedMesh.vertices;
            Assert.That(vertices.Length, Is.Positive, $"{id}:箭纹网格没有顶点");
            Assert.That(vertices.Length % 6, Is.Zero, $"{id}:箭纹网格应当由每枚六顶点组成");

            // 同一帧内连拍两张:第一张是当前表现,第二张关掉箭纹。两张都已经写进 _work。
            var pair = CapturePair("warning-" + id, renderer);
            var visible = pair.Shown;
            var hidden = pair.Hidden;
            const int width = RenderProbe.Width, height = RenderProbe.Height;

            var palette = ReadabilityPalette.Get(ReadabilityRole.HostileWarning);
            var fill = (Color32)palette.Fill;
            var core = (Color32)palette.Core;
            static int Distance(Color32 a, Color32 b) =>
                Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);

            // 每枚箭纹由六顶点组成:左右两列与中央箭尖,每列两个沿厚度的端点。
            // 两翼各取沿翼长的九个位置、沿厚度的三个位置,按像素去重,小箭纹不会被重复计数放大。
            // 只关掉了箭纹渲染器,所以差异必然来自箭纹;颜色还必须朝警示色偏,排除别处的巧合变化。
            var changed = new HashSet<int>();
            var perArrow = new List<int>();
            Vector3 Column(int index, float t) => Vector3.Lerp(vertices[index], vertices[index + 1], t);
            for (var i = 0; i < vertices.Length; i += 6)
            {
                var before = changed.Count;
                for (var wing = 0; wing < 2; wing++)
                {
                    var outer = i + wing * 4;
                    for (var u = 1; u <= 9; u++)
                    {
                        for (var v = 0; v < 3; v++)
                        {
                            var t = 0.25f + v * 0.25f;
                            var local = Vector3.Lerp(Column(outer, t), Column(i + 2, t), u * 0.1f);
                            var point = Camera.WorldToViewportPoint(arrows.TransformPoint(local));
                            if (point.z < Camera.nearClipPlane || point.x < 0f || point.x >= 1f || point.y < 0f || point.y >= 1f) continue;
                            var index = Mathf.FloorToInt(point.y * height) * width + Mathf.FloorToInt(point.x * width);
                            if (changed.Contains(index)) continue;
                            var after = visible[index];
                            if (RenderProbe.MaxChannelDifference(after, hidden[index]) < 24) continue;
                            if (Distance(after, fill) >= Distance(hidden[index], fill) && Distance(after, core) >= Distance(hidden[index], core)) continue;
                            changed.Add(index);
                        }
                    }
                }

                perArrow.Add(changed.Count - before);
            }

            var best = 0;
            foreach (var count in perArrow) best = Mathf.Max(best, count);
            // 通过时也打印实测值,便于核对阈值余量(日志在 artifacts/unity/playmode.log)。
            var cream = 0;
            foreach (var index in changed) if (RenderProbe.Near(visible[index], core, 40)) cream++;
            Debug.Log($"[Chevrons] {id} pixels={changed.Count} cream={cream} perArrow={string.Join("/", perArrow)} best={best}");
            Assert.That(changed.Count, Is.GreaterThanOrEqualTo(8),
                $"{id}:箭纹在实际画面里只贡献 {changed.Count} 个预警色像素({string.Join("/", perArrow)}),检查是否被遮挡或没有渲染");
            Assert.That(best, Is.GreaterThanOrEqualTo(6),
                $"{id}:没有一枚箭纹在画面里清楚成形,最多只有 {best} 个像素({string.Join("/", perArrow)})");
        }

        // 对照图默认写到任务目录的 _work;SHARDS_COMBAT_FRAMES 仍可覆盖,便于在别的目录重跑。
        private static string ShotsDirectory()
        {
            var directory = System.Environment.GetEnvironmentVariable("SHARDS_COMBAT_FRAMES");
            if (!string.IsNullOrEmpty(directory)) return directory;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            return Path.Combine(root, "20261213-肉鸽-战斗反馈", "_work");
        }

        // 同一游戏帧内渲染两次,中间只切换 subject.enabled。没有时间推进,两张图的差异只可能来自这个渲染器。
        private (Color32[] Shown, Color32[] Hidden) CapturePair(string id, Renderer subject)
        {
            const int width = RenderProbe.Width, height = RenderProbe.Height;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var previous = RenderTexture.active;
            var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
            Color32[] ReadFrame()
            {
                var request = new RenderPipeline.StandardRequest { destination = target };
                RenderPipeline.SubmitRenderRequest(Camera, request);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                RenderTexture.active = previous;
                return image.GetPixels32();
            }

            Color32[] shown, hidden;
            try
            {
                shown = ReadFrame();
                subject.enabled = false;
                hidden = ReadFrame();
            }
            finally
            {
                subject.enabled = true;
                RenderTexture.active = previous;
                Object.Destroy(image);
                RenderTexture.ReleaseTemporary(target);
            }

            var directory = ShotsDirectory();
            Directory.CreateDirectory(directory);
            SaveFrame(shown, Path.Combine(directory, id + "-on.png"));
            SaveFrame(hidden, Path.Combine(directory, id + "-off.png"));
            var changed = 0;
            for (var i = 0; i < shown.Length; i++)
            {
                if (RenderProbe.MaxChannelDifference(shown[i], hidden[i]) >= 8) changed++;
            }

            Debug.Log($"[Pair] {id} changed={changed} camera={Camera.transform.position:F4} euler={Camera.transform.eulerAngles:F4} directory={directory}");
            return (shown, hidden);
        }

        // 读回的行序随图形 API 变:D3D/Metal/Vulkan 的 UV 原点在上,OpenGL 在下。
        // 存图时按平台翻正,免得出来的图上下颠倒。
        private static void SaveFrame(Color32[] pixels, string path)
        {
            var ordered = pixels;
            if (!SystemInfo.graphicsUVStartsAtTop)
            {
                ordered = new Color32[pixels.Length];
                for (var y = 0; y < RenderProbe.Height; y++)
                {
                    System.Array.Copy(pixels, (RenderProbe.Height - 1 - y) * RenderProbe.Width, ordered, y * RenderProbe.Width, RenderProbe.Width);
                }
            }

            var image = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGB24, false);
            image.SetPixels32(ordered);
            image.Apply();
            try
            {
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                Object.Destroy(image);
            }
        }

        private IEnumerator Snapshot(string id)
        {
            RenderProbe.Frame frame = null;
            yield return RenderProbe.Capture(Camera, f => frame = f);
            Assert.That(frame, Is.Not.Null);
            if (id != "hit" && id != "hurt")
            {
                var danger = (Color32)ReadabilityPalette.Get(ReadabilityRole.HostileDanger).Fill;
                // 俯视镜头正交范围随房间比例放大，屏幕上的预警像素面积按比例平方缩小；阈值同样相对换算。
                var zoom = Camera.orthographic ? Mathf.Max(1f, _room != null ? _room.ScaleFactor : 1f) : 1f;
                var minimum = zoom > 1f ? Mathf.Max(4, Mathf.CeilToInt(16f / (zoom * zoom))) : 16;
                Assert.That(frame.Count(p => RenderProbe.Near(p, danger, 20)), Is.GreaterThan(minimum),
                    "前提:实机预警必须在画面中可见");
            }

            var directory = System.Environment.GetEnvironmentVariable("SHARDS_COMBAT_FRAMES");
            if (string.IsNullOrEmpty(directory)) yield break;
            Directory.CreateDirectory(directory);
            SaveFrame(frame.Pixels, Path.Combine(directory, id + ".png"));
            Debug.Log($"[CombatFrame] {id} camera={Camera.transform.position:F4} rotation={Camera.transform.eulerAngles:F4} hp={Player.Health}");
        }
    }
}