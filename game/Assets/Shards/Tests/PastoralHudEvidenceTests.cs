using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Stats;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.UI;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>10.8、10.9、12.2–12.5 的同帧画面证据。使用 playmode -Graphics。</summary>
    public sealed class PastoralHudEvidenceTests : SimulatedInputTestBase
    {
        private const int Width = RenderProbe.Width, Height = RenderProbe.Height;
        private VisualElement Root => Bootstrap.Ui.Root;

        [UnityTest]
        public IEnumerator Shoulder_FlagAndWindArrow_WithSkillCooldowns() =>
            // 果园按面积 ×25 原型放大后风旗离玩家过远，HUD 证据改用未缩放的田园越肩战斗房取样。
            Capture("pastoral.ots.combat.terrace", ViewMode.OverShoulder, "shoulder-wind");

        [UnityTest]
        public IEnumerator FirstPerson_TurningWind_ReloadAndFourDamageStyles() =>
            Capture("pastoral.fp.combat.courtyard", ViewMode.FirstPerson, "first-person-damage");

        [UnityTest]
        public IEnumerator TopDown_ThreeRiftsFromRoomCentre_WithFreeCursor() =>
            Capture("pastoral.td2d.combat.hedges", ViewMode.TopDown2D, "top-down-rifts");

        private IEnumerator Capture(string template, ViewMode mode, string file)
        {
            RenderProbe.RequireGraphics();
            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..",
                "20261215-隙光-现行规格实现", "_work", "hud"));
            Directory.CreateDirectory(directory);
            var camera = Bootstrap.MainCamera;
            camera.aspect = Width / (float)Height;
            GameInput.SetMode(InputMode.Gameplay);
            using var room = Bootstrap.RoomTemplates.Find(template).Build(new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(slot switch
                {
                    RoomStyleSlots.Ground => StyleSlot.Ground,
                    RoomStyleSlots.Wall => StyleSlot.Wall,
                    RoomStyleSlots.Cover => StyleSlot.Wood,
                    RoomStyleSlots.Platform => StyleSlot.Platform,
                    _ => StyleSlot.Prop,
                }),
            });
            var overhead = mode == ViewMode.TopDown2D;
            var first = mode == ViewMode.FirstPerson;
            var player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = Bootstrap.Tuning.Player, Input = GameInput, Displacement = Bootstrap.Displacement,
                Combat = Bootstrap.Combat, Interactions = Bootstrap.Interactions, View = Bootstrap.Views,
            }, overhead ? room.Origin : first ? room.PlayerSpawn : room.RewardSpot, room.PlayerSpawnYaw);
            Bootstrap.Views.Enter(room.ViewMode, room.CreateViewContext(player));
            if (overhead) Set(Mouse.position, new Vector2(Screen.width * 0.35f, Screen.height * 0.65f));
            else Bootstrap.Views.SetLook(first ? -15f : 32f, first ? 4f : 7f);
            // 种子 73 的起始类别是田园,配合固定的田园房模板生成田园 HUD 证据。
            var run = RunState.Start(Bootstrap.Combat.Content, 73UL, player.Build);
            using var sites = new RiftSites(Bootstrap, room);
            sites.SealEntrance();
            using var wind = new PastoralWind(Bootstrap, room, 5UL);
            using var hud = new FieldHud(Bootstrap);
            player.Unit.SetHealth(player.MaxHealth * 0.65f);
            Assert.That(player.Build.AcquireSkill(run.Content.Skills.Get("skill.shockwave")).Succeeded, Is.True);
            var weapons = player.Build.Weapons;
            var gun = first || overhead;
            if (gun) Assert.That(weapons.SwitchTo(1), Is.True);
            yield return WaitFrames(45);
            if (gun) Assert.That(weapons.Held.Gun.Magazine.TryFire(), Is.True);
            if (first)
            {
                wind.Tick(7.6f);
                Assert.That(wind.WarningSeconds, Is.GreaterThan(2f));
                Assert.That(weapons.TryReload(), Is.True);
                Bootstrap.Settings.DamageNumbersEnabled = true;
                Bootstrap.Enemies.BindRoom(room);
                HitFourTargets(player);
            }
            else if (overhead)
            {
                // 用起始房间已生成的门作为“已清房间”的局面生成下一批门,避免 EnterDoor 改写 run.CurrentRoom 的世界。
                var context = new DoorContext { Current = run.Doors[0], PlayerPower = 300f };
                var plans = Enumerable.Range(1, 128)
                    .Select(seed => RunPlanner.PlanDoors(run.Content, new RunRandom((ulong)seed), player.Build, context))
                    .First(batch => batch.Count == 3 && batch.Any(p => p.Tier == DifficultyTier.Hard));
                foreach (var plan in plans)
                    hud.TrackDoor(sites.AddDoor(plan.DoorIndex, plan, () => Assert.Fail("中央不应触发门")), plan);
            }
            else
            {
                Assert.That(weapons.TryUseSkill(), Is.True);
                Assert.That(player.Build.Skills.TryUse(0), Is.True);
                var spawn = room.EnemySpawns.First(s => s.Position.y > room.FloorHeight && s.Position.x > room.Origin.x);
                Bootstrap.Enemies.Spawn("enemy.chaser", spawn.Position);
            }

            // 批处理没有 Game 视图。与 ScreenshotRunner 一样，先画相机，再让 UI Toolkit 在同一纹理上叠画。
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(Width, Height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                Bootstrap.Ui.BeginCapture(target);
                var request = new RenderPipeline.StandardRequest { destination = target };
                Assert.That(RenderPipeline.SupportsRenderRequest(camera, request), Is.True);
                for (var i = 0; i < 6; i++)
                {
                    hud.Refresh(run, wind.Direction, wind.Forecast, wind.WarningSeconds);
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    yield return null;
                }
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                image.Apply();
                var path = Path.Combine(directory, file + ".png");
                File.WriteAllBytes(path, image.EncodeToPNG());
                Debug.Log($"[PastoralHud] {mode} {Width}x{Height} {path}");
                var pixels = image.GetPixels32();
                Assert.That(Bootstrap.Ui.PanelSize, Is.EqualTo(new Vector2(Width, Height)));
                Assert.That(Root.Q<Label>("hud-view").text, Is.EqualTo(Bootstrap.Localizer.Get(ViewModes.NameKey(mode))));
                Assert.That(Root.Q<Label>("hud-world").text, Is.EqualTo(Bootstrap.Localizer.Get("world.pastoral.name")));
                Assert.That(Root.Q(gun ? "hud-weapon-1" : "hud-weapon-0").ClassListContains("fh-held"), Is.True);
                Assert.That(Root.Q("hud-magazine").resolvedStyle.display, Is.EqualTo(gun ? DisplayStyle.Flex : DisplayStyle.None));
                if (gun)
                {
                    var magazine = Root.Q<Label>("hud-magazine-caption");
                    Assert.That(magazine.text, Does.Contain("16 / 17").And.Contain(first ? "换弹中" : "备弹无限"));
                    AssertInk(pixels, magazine, magazine.resolvedStyle.color);
                }
                var fill = Root.Q("hud-health-fill");
                AssertInk(pixels, fill, fill.resolvedStyle.backgroundColor);
                var aim = Root.Q(overhead ? "hud-cursor" : "hud-crosshair").Q(className: "fh-dot");
                var expected = overhead ? new Vector2(Width * 0.35f, Height * 0.35f) : new Vector2(Width / 2, Height / 2);
                Assert.That(Vector2.Distance(aim.worldBound.center, expected), Is.LessThan(2f));
                Assert.That(Root.Q(overhead ? "hud-crosshair" : "hud-cursor").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                if (overhead) AssertRifts(room, player, pixels);
                else AssertWind(room, wind, first, pixels);
                if (first) AssertDamage(pixels);
                else
                {
                    for (var i = 0; i < 2; i++)
                        Assert.That(Root.Q("hud-skill-" + i).ClassListContains("fh-ready"), Is.EqualTo(overhead));
                }
            }
            finally
            {
                RenderTexture.active = previous;
                Bootstrap.Ui.EndCapture();
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
                Bootstrap.Enemies.Clear();
                Bootstrap.Views.Exit();
                run.Abandon();
            }
        }

        private void HitFourTargets(PlayerCharacter player)
        {
            var combat = Bootstrap.Combat;
            var row = player.Position + Vector3.forward * 4.6f;
            for (var i = 0; i < 4; i++)
            {
                var enemy = Bootstrap.Enemies.Spawn(i == 2 ? "enemy.charger" : "enemy.chaser", row + Vector3.right * (1.9f * i - 3.9f));
                if (i == 3)
                {
                    enemy.Unit.Statuses.Apply(StatusIds.Burn, 1, player.Unit);
                    enemy.Unit.Statuses.Tick(0.51f);
                    continue;
                }
                player.Unit.Stats.SetBase(StatIds.CritChance, i == 1 ? 1f : 0f);
                var hit = combat.ResolveHit(new HitRequest
                {
                    Attacker = player.Unit, Target = enemy.Unit, Kind = AttackKind.Melee,
                    BaseDamage = 8f, AttackId = combat.Context.NextAttackId(),
                }, enemy.Center, i == 2 ? enemy.Actor.Facing : -enemy.Actor.Facing);
                Assert.That(hit.NumberKind, Is.EqualTo(i == 0 ? DamageNumberKind.Normal : i == 1 ? DamageNumberKind.Crit : DamageNumberKind.WeakPoint));
            }
        }

        private void AssertWind(Room room, PastoralWind wind, bool warning, Color32[] pixels)
        {
            var camera = Bootstrap.MainCamera.transform;
            var forward = Vector3.ProjectOnPlane(camera.forward, Vector3.up).normalized;
            var expected = warning ? wind.Forecast : wind.Direction;
            // 东西风与镜头前向、右向都不重合，排除未旋转的箭头或默认 +Z 旗面碰巧通过。
            Assert.That(Mathf.Abs(Vector3.Dot(forward, expected)), Is.InRange(0.2f, 0.8f));
            Assert.That(Mathf.Abs(expected.x), Is.GreaterThan(0.9f));
            Assert.That(Root.Q("hud-forecast").resolvedStyle.display, Is.EqualTo(warning ? DisplayStyle.Flex : DisplayStyle.None));
            CheckArrow("hud-direction", wind.Direction);
            if (warning)
            {
                Assert.That(Vector3.Dot(wind.Direction, expected), Is.LessThan(-0.9f));
                CheckArrow("hud-next-direction", expected);
            }
            var flag = room.PropRoot.Find("Pastoral Wind").GetComponentsInChildren<MeshFilter>()
                .Where(f => f.name == "Wind Flag").OrderBy(f => Vector3.Distance(f.transform.position, room.Bounds.center)).First();
            Assert.That(flag.GetComponent<MeshRenderer>().enabled, Is.True);
            var vertices = flag.sharedMesh.vertices;
            var root = flag.transform.TransformPoint((vertices[0] + vertices[1]) * 0.5f);
            var tip = flag.transform.TransformPoint(vertices[vertices.Length - 1]);
            var heading = Vector3.ProjectOnPlane(tip - root, Vector3.up).normalized;
            Assert.That(Vector3.Dot(heading, expected), Is.GreaterThan(0.99f));
            Assert.That(Bootstrap.Ui.TryWorldToPanel(root, out var start), Is.True);
            Assert.That(Bootstrap.Ui.TryWorldToPanel(tip, out var end), Is.True);
            Assert.That(Root.worldBound.Contains(start) && Root.worldBound.Contains(end), Is.True);
            // 风旗是角色尺度，放大后的房间会把最近的旗摆得更远；屏幕宽度阈值按房间比例取有效值。
            Assert.That(Mathf.Abs(end.x - start.x), Is.GreaterThan(40f / Mathf.Max(1f, room.ScaleFactor)));

            void CheckArrow(string name, Vector3 direction)
            {
                var arrow = Root.Q(name);
                var panel = arrow.worldTransform.MultiplyVector(Vector3.down);
                var world = camera.right * panel.x - forward * panel.y;
                Assert.That(Vector3.Dot(world.normalized, direction), Is.GreaterThan(0.99f), name);
                AssertInk(pixels, arrow, arrow.resolvedStyle.color);
            }
        }

        private void AssertRifts(Room room, PlayerCharacter player, Color32[] pixels)
        {
            Assert.That(Vector3.ProjectOnPlane(player.Position - room.Bounds.center, Vector3.up).magnitude, Is.LessThan(0.1f));
            Assert.That(room.Exits.Any(socket => Mathf.Abs(socket.Inward.x) > 0.9f), Is.True);
            Assert.That(Root.Query(className: "fh-door").ToList(), Has.Count.EqualTo(3));
            Assert.That(Root.Q(className: "fh-hard").Q<Label>(className: "fh-bonus").text, Is.Not.Empty);
            var sites = Bootstrap.Interactions.Items.OfType<RiftSites.Site>().ToArray();
            Assert.That(sites, Has.Length.EqualTo(3));
            foreach (var site in sites)
            {
                var plan = site.Plan;
                var mesh = room.PropRoot.Find("Rift Sites/Rift " + plan.DoorIndex).GetComponent<MeshFilter>();
                Assert.That(mesh.GetComponent<MeshRenderer>().enabled, Is.True);
                Assert.That(Vector3.Dot(mesh.transform.up, room.Exits[plan.DoorIndex].Inward), Is.GreaterThan(0.99f));
                Assert.That(Bootstrap.Ui.TryWorldToPanel(site.InteractionPoint, out var point), Is.True);
                var onScreen = Root.worldBound.Contains(point);
                var plate = Root.Q("hud-door-" + plan.DoorIndex).Q(className: "fh-door");
                if (!onScreen)
                {
                    // 俯视正交范围保持基线 9 后，放大房间的侧墙裂隙会落在视锥外：门牌应贴边显示方向箭头。
                    var arrow = plate.Query(className: "fh-symbol").First();
                    Assert.That(arrow.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex),
                        "视锥外的裂隙门牌应显示方向箭头。");
                }
                Assert.That(plate.Q(className: "fh-door-detail").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                Assert.That(plate.ClassListContains("fh-hard"), Is.EqualTo(plan.Tier == DifficultyTier.Hard));
                var title = plate.Q<Label>(className: "fh-door-title");
                Assert.That(title.text, Does.Contain(Bootstrap.Localizer.Get(RewardCategories.NameKey(plan.Reward))));
                AssertInk(pixels, title, title.resolvedStyle.color);
            }
            AssertSeparate(Root.Query(className: "fh-door").ToList().ToArray());
        }

        private void AssertDamage(Color32[] pixels)
        {
            var labels = Root.Query<Label>(className: "fh-number").ToList();
            Assert.That(labels, Has.Count.EqualTo(4));
            Assert.That(labels.Count(label => int.TryParse(label.text, out _)), Is.EqualTo(1));
            foreach (var style in new[] { "fh-crit", "fh-weak", "fh-status-hit" })
                Assert.That(labels.Count(label => label.ClassListContains(style)), Is.EqualTo(1), style);
            Assert.That(labels.Select(label => label.resolvedStyle.color).Distinct().Count(), Is.EqualTo(4));
            AssertSeparate(labels.ToArray());
            foreach (var label in labels) AssertInk(pixels, label, label.resolvedStyle.color);
        }

        private static void AssertSeparate(VisualElement[] elements)
        {
            for (var i = 0; i < elements.Length; i++)
            {
                var bounds = elements[i].worldBound;
                Assert.That(bounds.xMin >= 0 && bounds.yMin >= 0 && bounds.xMax <= Width && bounds.yMax <= Height, Is.True, elements[i].name);
                for (var j = 0; j < i; j++) Assert.That(bounds.Overlaps(elements[j].worldBound), Is.False, elements[i].name);
            }
        }

        private static void AssertInk(Color32[] pixels, VisualElement element, Color32 color)
        {
            var bounds = element.worldBound;
            var count = 0;
            for (var y = Mathf.Max(0, Mathf.FloorToInt(bounds.yMin)); y < Mathf.Min(Height, bounds.yMax); y++)
            for (var x = Mathf.Max(0, Mathf.FloorToInt(bounds.xMin)); x < Mathf.Min(Width, bounds.xMax); x++)
                if (RenderProbe.Near(pixels[(Height - 1 - y) * Width + x], color, 36)) count++;
            Assert.That(count, Is.GreaterThan(5), $"{element.name} {element.GetClasses().FirstOrDefault()} {bounds} 未画出 {RenderProbe.Describe(color)}");
        }
    }
}
