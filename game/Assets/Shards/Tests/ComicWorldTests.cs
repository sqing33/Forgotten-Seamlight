using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Stats;
using Shards.Game.Combat;
using Shards.Game.Comic;
using Shards.Game.Enemies;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 美漫世界(拟声字规则)的验收:布局目录、造字、挡弹、击飞沿途伤害、冲击波、存字上限与离房清理。
    /// 全部断言真实表现:碰撞盒、飞行后的位置与伤害、场景里的物体与材质,不是数据字段。
    /// </summary>
    public sealed class ComicWorldTests : GameplayTestBase
    {
        private const string EmptyLayout = "comic.td2d.combat.panels";

        /// <summary>把一张美漫布局的所有内部几何清空,得到一间空房:飞行与碰撞测试不受墙掩体干扰。</summary>
        private Room BuildEmptyComicRoom()
        {
            // 同一次播放里上一个用例的敌人还站在同一片房间区域,会挡住飞行字的路径射线:先清场。
            Bootstrap.Enemies.Clear();
            SpawnPlayer();
            var layout = ComicContent.GetLayout(EmptyLayout);
            layout.Walls.Clear();
            layout.Cover.Clear();
            layout.Platforms.Clear();
            layout.Ramps.Clear();
            return RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * 100f,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
        }

        private EnemyActor SpawnEnemy(Room room, Vector3 position)
        {
            ComicContent.EnsureContent(Bootstrap.Combat.Content);
            Bootstrap.Enemies.BindRoom(room);
            return Bootstrap.Enemies.Spawn(ComicContent.HeavyPuncherId, position);
        }

        /// <summary>让玩家以必定暴击的一击命中目标,触发造字。</summary>
        private void ForgeCrit(CombatUnit target)
        {
            Player.Unit.Stats.SetBase(StatIds.CritChance, 1f);
            var result = Strike(Player.Unit, target, 20f);
            Assert.That(result.IsCrit, Is.True, "前提:这一击必须是暴击,否则不会造字。");
        }

        [Test]
        public void ComicCatalog_LoadsAndValidates()
        {
            var catalog = ComicContent.Catalog;
            Assert.That(catalog.Templates.Count, Is.EqualTo(7), "共享池应有 7 个美漫模板(6 战斗 + 1 休整)。");
            var combat = new System.Collections.Generic.Dictionary<string, int>();
            var functions = new System.Collections.Generic.HashSet<RoomFunction>();
            foreach (var template in catalog.Templates)
            {
                Assert.That(template.World, Is.EqualTo(ComicContent.WorldId));
                functions.Add(template.Function);
                if (template.Function == RoomFunction.Combat)
                {
                    var key = template.ViewMode.ToString();
                    combat.TryGetValue(key, out var count);
                    combat[key] = count + 1;
                }
            }

            foreach (var function in new[] { RoomFunction.Combat, RoomFunction.Rest })
            {
                Assert.That(functions, Does.Contain(function), $"目录缺少 {function} 模板。");
            }

            Assert.That(combat.Count, Is.EqualTo(3), "应启用越肩、第一人称、2D 俯视三个档位。");
            foreach (var pair in combat)
            {
                Assert.That(pair.Value, Is.GreaterThanOrEqualTo(2), $"{pair.Key} 档位的战斗模板不足两张。");
            }
        }

        [UnityTest]
        public IEnumerator ScaledComicRoom_PanelsAndBlotchesFollowPerimeterAndArea()
        {
            Bootstrap.Enemies.Clear();
            SpawnPlayer();
            var template = Bootstrap.RoomTemplates.Find("comic.ots.combat.newsstand");
            Assert.That(template, Is.Not.Null);
            using var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
            Assert.That(room.ScaleFactor, Is.EqualTo(5f));
            using (new ComicWorld(Bootstrap, room))
            {
                var root = room.PropRoot.Find("Comic Landscape");
                Assert.That(root, Is.Not.Null);
                var panels = 0;
                var blotches = 0;
                foreach (Transform child in root)
                {
                    if (child.name.StartsWith("Panel ") && !child.name.EndsWith(" Frame")) panels++;
                    if (child.name.StartsWith("Blotch ")) blotches++;
                }

                // 独立期望口径：核心层 RoomScaleDensity + 测试自带基准常量，不调用产品侧期望公式。
                const float scale = 5f;
                var expectedPanels = 4 * RoomScaleDensity.PerimeterCount(2, scale);
                var expectedBlotches = Mathf.Max(2, RoomScaleDensity.AreaCount(2, scale));
                Assert.That(panels, Is.EqualTo(expectedPanels), "背景画格按周长生成：每侧 2×5 块，共 40 块。");
                Assert.That(blotches, Is.EqualTo(expectedBlotches),
                    "地面印渍按面积生成：2×5² = 50 块。");
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator CritForgesSolidLetter_WhoseColliderBlocksTheBulletLine()
        {
            using (var room = BuildEmptyComicRoom())
            {
                var enemy = SpawnEnemy(room, room.Origin + new Vector3(0f, 0f, 0f));
                var hitsBefore = Bootstrap.Combat.Bus.SubscriberCount<AfterHitEvent>();
                using (var comic = new ComicWorld(Bootstrap, room))
                {
                    Assert.That(comic.LetterCount, Is.Zero);
                    ForgeCrit(enemy.Unit);
                    Assert.That(comic.LetterCount, Is.EqualTo(1), "暴击应砸出一个实字。");

                    var letter = comic.Letters[0];
                    Assert.That(letter.State, Is.EqualTo(ComicLetterState.Idle));
                    Assert.That(letter.Collider, Is.Not.Null, "实字必须有碰撞体才能挡弹。");
                    Assert.That(letter.Collider.enabled, Is.True);

                    // 挡弹:从字正上方往下打一条弹道(投射物用的同一套层),第一个碰到的必须是字的碰撞盒。
                    var from = letter.Center + Vector3.up * 3f;
                    Assert.That(Physics.Raycast(from, Vector3.down, out var hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True);
                    Assert.That(hit.collider, Is.SameAs(letter.Collider), "弹道应先打在实字上,而不是地面或别的几何体。");

                    // 飘字:命中本身也飘一个拟声小词。
                    Assert.That(comic.PopupCount, Is.GreaterThan(0), "命中应有动态拟声字飘出。");
                    comic.Tick(0.05f);
                }

                Assert.That(Bootstrap.Combat.Bus.SubscriberCount<AfterHitEvent>(), Is.EqualTo(hitsBefore), "离房后订阅应全部退掉。");
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator KnockedLetterFliesAndHurtsTargetsAlongItsPath()
        {
            using (var room = BuildEmptyComicRoom())
            {
                var anchor = room.Origin + new Vector3(0f, 0f, 4f);
                var first = SpawnEnemy(room, anchor);
                using (var comic = new ComicWorld(Bootstrap, room))
                {
                    ForgeCrit(first.Unit);
                    Assert.That(comic.LetterCount, Is.EqualTo(1));
                    var letter = comic.Letters[0];
                    var start = letter.Root.transform.position;

                    // 朝房间中心击飞,在飞行路径上放第二个目标。
                    var toCenter = room.Bounds.center - start;
                    toCenter.y = 0f;
                    var direction = toCenter.sqrMagnitude > 1e-4f ? toCenter.normalized : Vector3.forward;
                    var victimPosition = start + direction * 6f;
                    var victim = SpawnEnemy(room, victimPosition);
                    var victimHealth = victim.Unit.Health;
                    Assert.That(victimHealth, Is.GreaterThan(0f));

                    Assert.That(comic.KnockAt(letter.Center, direction, Player.Unit), Is.True, "近旁的实字应被击飞。");
                    Assert.That(letter.State, Is.EqualTo(ComicLetterState.Flying));

                    var damaged = false;
                    for (var i = 0; i < 60 && !damaged; i++)
                    {
                        comic.Tick(1f / 30f);
                        damaged = victim.Unit.Health < victimHealth;
                    }

                    if (!damaged)
                    {
                    }

                    Assert.That(damaged, Is.True, "飞过的实字应沿途撞伤目标(环境伤害)。");
                    Assert.That(letter.Root.transform.position.xzDistanceTo(start), Is.GreaterThan(2f), "前提:字真的飞出去了,不是留在原地结算。");
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator AttackActiveWindowShocksNearbyLettersIntoFlight()
        {
            using (var room = BuildEmptyComicRoom())
            {
                var anchor = room.Origin + new Vector3(0f, 0f, 4f);
                var enemy = SpawnEnemy(room, anchor);
                using (var comic = new ComicWorld(Bootstrap, room))
                {
                    ForgeCrit(enemy.Unit);
                    Assert.That(comic.LetterCount, Is.EqualTo(1));
                    var letter = comic.Letters[0];
                    Assert.That(letter.State, Is.EqualTo(ComicLetterState.Idle));

                    // 攻击进入生效窗口:近战打不到字,但冲击波把身边的字掀飞。
                    var runner = new AttackRunner(enemy.Unit);
                    Bootstrap.Combat.Bus.Publish(new AttackPhaseChangedEvent(runner, AttackPhase.Windup, AttackPhase.Active));
                    Assert.That(letter.State, Is.EqualTo(ComicLetterState.Flying), "生效冲击波应把近旁的实字击飞。");
                    comic.Tick(0.05f);
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator LetterCapHolds_LettersExpire_DisposeLeavesNoResidue()
        {
            using (var room = BuildEmptyComicRoom())
            {
                var ground = room.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>();
                var originalMaterial = ground.sharedMaterial;
                // 高血沙袋当造字靶:重拳怪 130 血扛不住八记暴击,中途倒下后后续命中就不再是暴击。
                var punchbag = CreateEnemyUnit("comic-punchbag", 999999f);
                var hitsBefore = Bootstrap.Combat.Bus.SubscriberCount<AfterHitEvent>();
                var stagesBefore = Bootstrap.Combat.Bus.SubscriberCount<DamageStageEvent>();

                using (var comic = new ComicWorld(Bootstrap, room))
                {
                    // 造字超过上限:只保留最多 MaxLetters 个。
                    for (var i = 0; i < ComicWorld.MaxLetters + 2; i++)
                    {
                        ForgeCrit(punchbag);
                        comic.Tick(ComicWorld.ForgeCooldown + 0.05f);
                    }

                    comic.Tick(0.5f);
                    Assert.That(comic.LetterCount, Is.LessThanOrEqualTo(ComicWorld.MaxLetters), "同屏实字不得超过上限。");
                    Assert.That(ground.sharedMaterial.name, Does.Contain("Comic"), "房间几何应换上美漫半调材质。");

                    // 到期擦除:所有字淡出后回收,场景里不再有任何字。
                    comic.Tick(ComicWorld.LetterLifetime + 1f);
                    comic.Tick(1f);
                    Assert.That(comic.LetterCount, Is.Zero, "实字到期应全部淡出回收。");
                    // 播放中的销毁是帧末延迟销毁:等一帧再查场景残留。
                    yield return null;
                    Assert.That(room.Root.GetComponentsInChildren<Transform>(true),
                        Has.None.With.Property("name").StartsWith("Comic Letter"), "回收后场景里不应残留实字物体。");
                }

                yield return null;
                Assert.That(ground.sharedMaterial, Is.SameAs(originalMaterial), "离房后地面材质应还原。");
                Assert.That(room.Root.GetComponentsInChildren<Transform>(true),
                    Has.None.With.Property("name").StartsWith("Comic "), "离房后不应残留任何美漫场景物体。");
                Assert.That(Bootstrap.Combat.Bus.SubscriberCount<AfterHitEvent>(), Is.EqualTo(hitsBefore));
                Assert.That(Bootstrap.Combat.Bus.SubscriberCount<DamageStageEvent>(), Is.EqualTo(stagesBefore));
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator HeavyPuncherLoads_WithBoxerSilhouette_AndItsHitsForgeLetters()
        {
            using (var room = BuildEmptyComicRoom())
            {
                ComicContent.EnsureContent(Bootstrap.Combat.Content);
                var def = Bootstrap.Combat.Content.Enemies.Get(ComicContent.HeavyPuncherId);
                Assert.That(def, Is.Not.Null, "专属敌人重拳怪必须能注入内容库。");
                Assert.That(def.Health, Is.GreaterThan(100f));
                Assert.That(def.Attacks.Count, Is.GreaterThanOrEqualTo(1));

                var enemy = SpawnEnemy(room, room.Origin + new Vector3(0f, 0f, 4f));
                Assert.That(enemy, Is.Not.Null);
                Assert.That(enemy.transform.childCount, Is.GreaterThanOrEqualTo(6),
                    "重拳怪应有专属拳手轮廓(身体+头+帽+双臂双拳),而不是通用胶囊。");

                using (var comic = new ComicWorld(Bootstrap, room))
                {
                    // 受害者取玩家派系:同派系互打会被友伤规则挡下,根本不出命中。
                    var target = Combat.Context.CreateUnit("victim", Faction.Player, 500f);
                    Strike(enemy.Unit, target, 10f);
                    Assert.That(comic.LetterCount, Is.EqualTo(1), "重拳怪的命中应造字(世界的招牌敌人)。");
                    comic.Tick(0.05f);
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ComicPlaytestEntry_InstallsFromLaunchArgsAndEntersRoom()
        {
            Bootstrap.Enemies.Clear();
            var playtest = ComicPlaytest.Install(Bootstrap, new[]
            {
                "game", "-shardsComic", "-shardsComicView", "td2d", "-shardsComicLayout", "comic.td2d.combat.panels",
            });
            Assert.That(playtest, Is.Not.Null, "带 -shardsComic 就该装上试玩入口。");
            Assert.That(ComicPlaytest.Install(Bootstrap, new[] { "game" }), Is.Null, "没有旗标就不该装。");

            for (var frame = 0; frame < 60 && playtest.Room == null; frame++)
            {
                yield return null;
            }

            Assert.That(playtest.Room, Is.Not.Null, "入口应在 Start 里建房。");
            Assert.That(playtest.Room.TemplateId, Is.EqualTo("comic.td2d.combat.panels"));
            Assert.That(playtest.World, Is.Not.Null, "入口应挂上拟声字规则。");
            Assert.That(playtest.Player, Is.Not.Null, "入口应把玩家放进房间。");

            Object.Destroy(playtest);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RealComicRoom_DoorsStayOpen_WallsBlock_AndPlayerIsNotEmbedded()
        {
            Bootstrap.Enemies.Clear();
            SpawnPlayer();
            var layout = ComicContent.GetLayout("comic.ots.combat.newsstand");
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * 160f,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
            Player.Teleport(room.PlayerSpawn);
            yield return null;

            // 出入口通行:围墙是闭合的,裂隙门靠交互过;通行性由导航网格证明——
            // 每个出口(含入口)的门前站立点都落在导航网格上,且与玩家出生点有完整路径。
            Assert.That(room.Exits.Count, Is.GreaterThan(0), "战斗房应有出口。");
            foreach (var door in room.Doors)
            {
                Assert.That(room.TryProjectToNavMesh(door.StandPosition, out var onMesh), Is.True, $"门位 {door.Role}#{door.Index} 的站立点不在导航网格上。");
                Assert.That(Vector3.Distance(onMesh, door.StandPosition), Is.LessThan(0.75f), "站立点投影偏移过大。");
                Assert.That(room.IsReachable(room.PlayerSpawn, door.StandPosition), Is.True, $"出生点走不到门位 {door.Role}#{door.Index}。");
            }

            // 碰撞真实:从房心朝四个角水平打射线,第一个碰到的必须是围墙而不是空。
            var center = room.Bounds.center + Vector3.up * 1f;
            foreach (var corner in new[]
            {
                room.Bounds.min + Vector3.up * 1f,
                new Vector3(room.Bounds.max.x, room.Bounds.min.y, room.Bounds.min.z) + Vector3.up * 1f,
                new Vector3(room.Bounds.min.x, room.Bounds.min.y, room.Bounds.max.z) + Vector3.up * 1f,
                new Vector3(room.Bounds.max.x, room.Bounds.min.y, room.Bounds.max.z) + Vector3.up * 1f,
            })
            {
                var toward = corner - center;
                toward.y = 0f;
                Assert.That(Physics.Raycast(center, toward.normalized, out var wallHit, toward.magnitude + 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True, "朝角上的射线应打到墙。");
                Assert.That(RoomBuilder.PerimeterWallNames, Does.Contain(wallHit.collider.name), $"挡住的应是围墙,实际是 {wallHit.collider.name}。");
            }

            // 玩家站得自由:出生点上的重叠盒里只允许有玩家自己的碰撞体。
            // 盒底抬离脚底 0.2 米:地面顶面与脚底重合,贴地不算"嵌入"。
            var box = Physics.OverlapBox(Player.transform.position + Vector3.up * 1.0f, new Vector3(0.35f, 0.8f, 0.35f), Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var hit in box)
            {
                Assert.That(hit.GetComponentInParent<PlayerCharacter>(), Is.Not.Null, $"玩家嵌进了几何体:{hit.name}");
            }

            room.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator TopDownLetterFacesSky_KeepsChestHighBox_AndBlocksAndKnocks()
        {
            Bootstrap.Enemies.Clear();
            SpawnPlayer();
            var layout = ComicContent.GetLayout(EmptyLayout);
            layout.Walls.Clear();
            layout.Cover.Clear();
            layout.Platforms.Clear();
            layout.Ramps.Clear();
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * 180f,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
            Player.Teleport(room.PlayerSpawn);
            Bootstrap.Views.Enter(room.ViewMode, room.CreateViewContext(Player));
            var comic = new ComicWorld(Bootstrap, room);
            var enemy = SpawnEnemy(room, room.Origin + new Vector3(0f, 0f, 0f));
            Player.Unit.Stats.SetBase(StatIds.CritChance, 1f);
            Strike(Player.Unit, enemy.Unit, 20f);
            Assert.That(comic.LetterCount, Is.EqualTo(1), "暴击应砸出一个实字。");
            var letter = comic.Letters[0];

            // 推进几帧:视图档位收敛成正交相机,字朝向跟上。
            for (var frame = 0; frame < 20; frame++)
            {
                comic.Tick(Time.deltaTime);
                yield return null;
            }

            Assert.That(Bootstrap.MainCamera.orthographic, Is.True, "前提:俯视档应是正交相机。");
            var glyphRoot = letter.Root.transform.Find("Glyph");
            Assert.That(Mathf.Abs(Vector3.Dot(glyphRoot.forward, Vector3.up)), Is.GreaterThan(0.99), "正交档字面应平躺(法线朝天或朝地,色块双面可见)。");
            Assert.That(Vector3.Dot(glyphRoot.right, Bootstrap.MainCamera.transform.right), Is.GreaterThan(0.9), "词序应与屏幕左到右一致,不镜像。");
            Assert.That(letter.Collider.bounds.size.y, Is.GreaterThan(1.0f), "碰撞盒应保持胸口高度的竖直盒,不被朝向压扁。");
            Assert.That(letter.Collider.bounds.center, Is.EqualTo(letter.Center).Within(0.1f), "碰撞盒中心应与 Center 重合,正交档不得偏移或压扁。");

            // 挡弹:胸口高度水平射线,第一个碰到的必须是实字。
            var toward = room.Bounds.center - letter.Center;
            toward.y = 0f;
            toward = toward.normalized;
            var from = letter.Center - toward * 3f;
            Assert.That(Physics.Raycast(from, toward, out var hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider, Is.SameAs(letter.Collider), "正交档胸口高度的弹道应先打在实字上。");

            // 击飞:判定作用在 Center 上,字真的飞出去。
            var start = letter.Root.transform.position;
            Assert.That(comic.KnockAt(letter.Center, toward, Player.Unit), Is.True);
            for (var i = 0; i < 30; i++)
            {
                comic.Tick(1f / 30f);
            }

            Assert.That(letter.Root.transform.position.xzDistanceTo(start), Is.GreaterThan(2f), "击飞的实字应真的飞出去。");

            comic.Dispose();
            room.Dispose();
            Bootstrap.Enemies.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator PerspectiveOutlineSitsBehindGlyph_WhenCameraOnMinusZSide()
        {
            Bootstrap.Enemies.Clear();
            SpawnPlayer();
            var layout = ComicContent.GetLayout(EmptyLayout);
            layout.Walls.Clear();
            layout.Cover.Clear();
            layout.Platforms.Clear();
            layout.Ramps.Clear();
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * 140f,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
            Player.Teleport(room.PlayerSpawn);
            var comic = new ComicWorld(Bootstrap, room);
            var enemy = SpawnEnemy(room, room.Origin + new Vector3(0f, 0f, 0f));
            Player.Unit.Stats.SetBase(StatIds.CritChance, 1f);
            Strike(Player.Unit, enemy.Unit, 20f);
            Assert.That(comic.LetterCount, Is.EqualTo(1), "暴击应砸出一个实字。");
            var letter = comic.Letters[0];

            // 前提:相机站到字的 -Z 侧朝 +Z 看——上一轮黑描边压彩字的触发朝向。
            var camera = Bootstrap.MainCamera;
            camera.orthographic = false;
            var eye = letter.Center + Vector3.forward * -5f + Vector3.up * 1.2f;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(letter.Center - eye));
            for (var frame = 0; frame < 10; frame++)
            {
                comic.Tick(Time.deltaTime);
                yield return null;
            }

            Assert.That(Vector3.Dot(letter.Root.transform.Find("Glyph").forward, (camera.transform.position - letter.Center).normalized), Is.GreaterThan(0.9f), "前提:字面应正对 -Z 侧的相机。");
            var glyph = letter.Root.transform.Find("Glyph");
            var outline = letter.Root.transform.Find("Outline");
            Assert.That(Vector3.Dot(outline.position - glyph.position, camera.transform.forward), Is.GreaterThan(0.05f), "描边应垫在观者背面(沿视线方向),黑描边不得压到彩字前面。");

            comic.Dispose();
            room.Dispose();
            Bootstrap.Enemies.Clear();
            yield return null;
        }

        [Test]
        public void EveryWordLetterHasStrokes()
        {
            foreach (var word in ComicGlyphs.HitWords.Concat(ComicGlyphs.ForgeWords).Concat(ComicGlyphs.FlyWords))
            {
                foreach (var ch in word)
                {
                    Assert.That(ComicGlyphs.HasStroke(ch), Is.True, $"词 {word} 的字符 {ch} 缺笔画,会丢字。");
                }
            }
        }
    }

    /// <summary>Vector3 的水平距离小工具。</summary>
    public static class ComicTestVectorExtensions
    {
        public static float xzDistanceTo(this Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
