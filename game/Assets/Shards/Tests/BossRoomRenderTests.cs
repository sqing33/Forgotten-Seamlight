using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Input;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class BossRoomRenderTests : GameplayTestBase
    {
        private const int Width = RenderProbe.Width, Height = RenderProbe.Height;
        private Camera Camera => Bootstrap.MainCamera;

        // 只使用正式房间的地形和导航，不叠加 TestArena。
        protected override IEnumerator OnSceneReady() { yield break; }

        [UnityTest]
        public IEnumerator Pastoral_OverShoulder_BarrageAndGust() => Fight(ViewModeId.OverTheShoulder);

        [UnityTest]
        public IEnumerator Ink_FirstPerson_StrokeAndRetrace() => Fight(ViewModeId.FirstPerson);

        private IEnumerator Fight(ViewModeId mode)
        {
            RenderProbe.RequireGraphics();
            var ink = mode == ViewModeId.FirstPerson;
            var template = ink ? CrossingLayouts.Resolve("ink.fp.boss.pool")
                : Bootstrap.RoomTemplates.Find("pastoral.ots.boss.threshing-floor");
            var id = ink ? "enemy.boss.ink_tide" : "enemy.boss.scarecrow";
            if (ink && !Combat.Content.Enemies.Contains(id))
                Combat.Content.Enemies.Add(GameContent.LoadCrossing(GameContent.DefaultDataDirectory).Database.Enemies.Get(id));

            var quality = QualitySettings.GetQualityLevel();
            var volume = AudioListener.volume;
            try
            {
                QualitySettings.SetQualityLevel(0);
                AudioListener.volume = 0f;
                yield return null;
                GameInput.SetMode(InputMode.Gameplay);
                Camera.aspect = Width / (float)Height;
                var style = Bootstrap.Rendering.Style;
                style.ApplyEnvironment(Camera);
                using var room = template.Build(new RoomBuildContext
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
                Assert.That(room.Function, Is.EqualTo(RoomFunction.Boss));
                Assert.That(room.ViewMode, Is.EqualTo(mode));
                var spawn = room.EnemySpawns.Single(s => s.HasTag(RoomSpawnTags.Boss)).Position;
                // 站在开阔处斜看出生点，肩后镜头向左略偏，让首领避开玩家轮廓。
                var offset = ink ? new Vector3(-6f, 0f, -6f) : new Vector3(8f, 0f, -4.5f);
                var yaw = Quaternion.LookRotation(-offset).eulerAngles.y;
                SpawnPlayer(Views, spawn + offset, yaw);
                Views.Enter(mode, room.CreateViewContext(Player));
                Views.SetLook(ink ? yaw : yaw - 10f, ink ? 4f : 10f);
                using var pool = ink ? new InkWorld(Bootstrap, room) : null;
                using var wind = ink ? null : new PastoralWind(Bootstrap, room, 5UL);
                var enemies = Bootstrap.Enemies;
                enemies.BindRoom(room);
                if (wind != null) enemies.WindDirection = () => wind.Direction;
                try
                {
                    yield return WaitUntilGrounded();
                    yield return WaitFrames(CameraSettleFrames);
                    var boss = enemies.Spawn(id, spawn);
                    Assert.That(boss.IsBoss, Is.True);
                    DisablePlayerCrits();
                    yield return CapturePhase(room, boss, mode, 0, ink ? "stroke" : "seedBarrage");
                    Assert.That(boss.IsTransitioning, Is.True);
                    yield return CapturePhase(room, boss, mode, 1, ink ? "retrace" : "gust");
                }
                finally
                {
                    enemies.WindDirection = null;
                    enemies.Clear();
                    Views.Exit();
                }
            }
            finally
            {
                AudioListener.volume = volume;
                QualitySettings.SetQualityLevel(quality);
            }
        }

        private IEnumerator CapturePhase(Room room, EnemyActor boss, ViewModeId mode, int phase, string attack)
        {
            for (var i = 0; i < 300; i++)
            {
                if (boss.PhaseIndex == phase && boss.CurrentAttack?.Id == attack &&
                    boss.State == EnemyState.Windup && boss.CurrentWarning?.Progress >= 0.35f) break;
                yield return null;
            }
            Assert.That(boss.PhaseIndex, Is.EqualTo(phase));
            Assert.That(boss.CurrentAttack?.Id, Is.EqualTo(attack));
            var warning = boss.CurrentWarning;
            Assert.That(warning, Is.Not.Null);
            yield return RenderProbe.Capture(Camera, _ => { }); // 预热预警材质，之后在同一帧做遮挡对照。
            Assert.That(boss.State, Is.EqualTo(EnemyState.Windup));
            Assert.That(boss.CurrentWarning, Is.SameAs(warning));
            Assert.That(warning.Mark.Progress, Is.InRange(0.35f, 0.95f));
            Assert.That(Views.Current.Id, Is.EqualTo(mode));
            Assert.That(QualitySettings.GetQualityLevel(), Is.Zero);
            Assert.That(AudioListener.volume, Is.Zero);
            var facing = boss.Actor.Facing;
            Assert.That(Mathf.Abs(facing.x), Is.GreaterThan(0.5f), "实际攻击方向须偏离世界 Z 轴超过 30°");
            Assert.That(Vector3.Angle(warning.Mark.transform.forward, facing), Is.LessThan(0.5f));
            var barrage = attack == "seedBarrage";
            Assert.That(warning.Shape, Is.EqualTo(barrage ? EnemyWarningShape.Sector : EnemyWarningShape.Line));
            Assert.That(warning.Parryable, Is.EqualTo(barrage));
            Assert.That(warning.HasUnparryableMarker, Is.EqualTo(!barrage));

            var ink = mode == ViewModeId.FirstPerson;
            var visual = boss.transform.Find(ink ? "BossVisual/Inktide" : "BossVisual/RiftHarvester");
            Assert.That(visual, Is.Not.Null);
            var name = ink ? "boss-ink-fp" : "boss-pastoral-ots";
            CaptureAndCheck($"{name}-phase{phase + 1}-{attack}", room, boss, visual, warning,
                ink ? Player.Avatar.WeaponRenderers : Player.Avatar.BodyRenderers);
        }

        private void CaptureAndCheck(string name, Room room, EnemyActor boss, Transform visual, EnemyWarning warning, IReadOnlyList<Renderer> player)
        {
            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "screenshots"));
            Directory.CreateDirectory(directory);
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(Width, Height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var request = new RenderPipeline.StandardRequest { destination = target };
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            Color32[] Read()
            {
                RenderPipeline.SubmitRenderRequest(Camera, request);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                RenderTexture.active = previous;
                return image.GetPixels32();
            }

            try
            {
                var full = Read();
                var day = full;
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), image.EncodeToPNG());
                // 同帧只隐藏一组，按去色后的亮度差计数，排除仅靠色相或场景同色物通过的情况。
                Color32[] Check(string label, IEnumerable<Renderer> group, int minimum)
                {
                    var visible = group.Where(r => r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff).ToArray();
                    Assert.That(visible, Is.Not.Empty, label);
                    Color32[] without;
                    try
                    {
                        foreach (var r in visible) r.forceRenderingOff = true;
                        without = Read();
                    }
                    finally { foreach (var r in visible) r.forceRenderingOff = false; }
                    var count = 0;
                    for (var i = 0; i < full.Length; i++)
                        if (Mathf.Abs(((Color)full[i]).grayscale - ((Color)without[i]).grayscale) >= 0.1f) count++;
                    Debug.Log($"[Boss] {name} {label} visible={count}");
                    Assert.That(count, Is.AtLeast(minimum), $"{name} {label} 去色后可辨像素不足");
                    return without;
                }
                Color32[] CheckSignals()
                {
                    var parts = visual.GetComponentsInChildren<Renderer>();
                    var withoutBoss = Check("首领", parts, 2000);
                    if (boss.PhaseIndex > 0)
                        Check("阶段展开件", parts.Where(r => r.name.StartsWith("DawnFan_") || r.name == "Moon_Crest"), 120);
                    Check("玩家或手持", player, 500);
                    Check("地面预警", warning.Mark.GetComponentsInChildren<Renderer>(), 500);
                    Check("实体半径", new[] { boss.transform.Find("Body boundary").GetComponent<Renderer>() }, 80);
                    if (!warning.Parryable) Check("不可弹反标记", warning.UnparryableMarker.GetComponentsInChildren<Renderer>(), 40);
                    if (boss.Def.Id == "enemy.boss.ink_tide")
                    {
                        var edges = warning.Mark.GetComponentsInChildren<LineRenderer>();
                        Assert.That(edges.Length, Is.EqualTo(2));
                        for (var i = 0; i < edges.Length; i++) Check("笔划边线" + i, new[] { edges[i] }, 80);
                    }
                    return withoutBoss;
                }
                var noBoss = CheckSignals();
                if (boss.PhaseIndex == 0)
                {
                    // 同帧结算过半伤害，验实际首领像素闪白，避免只检查材质参数。
                    Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth * 0.55f);
                    var hit = Read();
                    var flashed = 0;
                    for (var i = 0; i < day.Length; i++)
                        if (((Color)hit[i]).grayscale > 0.95f && ((Color)day[i]).grayscale < 0.6f &&
                            Mathf.Abs(((Color)day[i]).grayscale - ((Color)noBoss[i]).grayscale) >= 0.1f) flashed++;
                    Debug.Log($"[Boss] {name} 受击闪白 visible={flashed}");
                    Assert.That(flashed, Is.GreaterThan(2000));
                    File.WriteAllBytes(Path.Combine(directory, name + "-hit.png"), image.EncodeToPNG());
                    return;
                }

                // 二阶段在同一帧压暗本房表面，保留光源、战斗模型与警示色。房间出用例即释放。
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
                name += "-dark";
                full = Read();
                var darker = 0;
                for (var i = 0; i < day.Length; i++)
                    if (((Color)day[i]).grayscale - ((Color)full[i]).grayscale > 0.2f) darker++;
                Assert.That(darker, Is.GreaterThan(day.Length / 10), "前提：实际背景显著变暗");
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), image.EncodeToPNG());
                CheckSignals();
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(image);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
