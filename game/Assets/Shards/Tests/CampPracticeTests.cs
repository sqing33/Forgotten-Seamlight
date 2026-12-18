using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Camp;
using Shards.Game.Characters;
using Shards.Game.Combat;
using Shards.Game.Flow;
using Shards.Game.Player;
using Shards.Game.Rooms;
using Shards.Game.Save;
using Shards.Game.Settings;
using Shards.Game.UI;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// 营地入口、练习与再挑战的控制器级验证(plan-full-game 2.2、plan-fragment-crossing 2.4)。
    /// 走的是正式流程:真实的启动对象、真实的界面按钮、真实的键鼠输入和真实的存档文件。
    /// </summary>
    public sealed class CampPracticeTests : SimulatedInputTestBase
    {
        private const int Width = RenderProbe.Width, Height = RenderProbe.Height;

        private sealed class Window : IDisplayDriver, IDisplayModeStatus
        {
            public DisplayMode CurrentMode { get; set; } = DisplayMode.Borderless;
            public void SetVSync(bool enabled) { }
            public void SetDisplayMode(DisplayMode mode, SettingsConfig config) => CurrentMode = mode;
        }

        private string _userData;
        private GameBootstrap _game;

        protected override IEnumerator OnSceneReady()
        {
            _userData = Path.Combine(Application.temporaryCachePath, "shards-camp-practice-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_userData);
            UnityEngine.Object.Destroy(Bootstrap.gameObject);
            yield return null;
        }

        [TearDown]
        public void DeleteUserData()
        {
            _game = null;
            try
            {
                if (_userData != null && Directory.Exists(_userData)) Directory.Delete(_userData, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private string SubDir(string name) => Path.Combine(_userData, name);

        private static string ProgressPath(string dir) => Path.Combine(dir, CrossingProgress.FileName);

        private static string DataDirectory => Path.Combine(Application.streamingAssetsPath, "Data");

        /// <summary>营地补充文本表里的文字(整合前 camp.* 键只在这张表里)。</summary>
        private static string CampKey(string key)
        {
            var table = LocalizationTable.Parse("zh-Hans", File.ReadAllText(Path.Combine(DataDirectory, "localization", "camp.zh-Hans.json")));
            Assert.That(table.TryGet(key, out var text), Is.True, "营地补充表缺少键: " + key);
            return text;
        }

        private IEnumerator StartSession(string dir)
        {
            Directory.CreateDirectory(dir);
            var host = new GameObject("Bootstrap (camp practice tests)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = dir;
            _game.DisplayDriverOverride = new Window();
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
            yield return null;
        }

        private void BindTestDevices() => _game.Input.Asset.devices = new InputDevice[] { Keyboard, Mouse };

        private IEnumerator Click(VisualElement element)
        {
            Assert.That(element, Is.Not.Null);
            Assert.That(element.enabledInHierarchy, Is.True);
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = element;
            element.SendEvent(submit);
            yield return null;
        }

        private IEnumerator WaitUntil(Func<bool> condition, int frames, string message)
        {
            for (int i = 0; i < frames && !condition(); i++) yield return null;
            Assert.That(condition(), Is.True, message);
        }

        private static JObject ReadPayload(string dir)
        {
            string path = ProgressPath(dir);
            Assert.That(File.Exists(path), Is.True, "缺少进度文件: " + path);
            JObject envelope = JObject.Parse(File.ReadAllText(path));
            Assert.That((int)envelope["storageVersion"], Is.EqualTo(2));
            return JObject.Parse((string)envelope["payload"]);
        }

        private static List<string> Settled(string dir) =>
            ReadPayload(dir)["profile"]["settledRuns"].Select(t => (string)t).ToList();

        private VisualElement Hud => _game.Ui.GetLayer(UiLayer.Hud);

        private IEnumerator OpenCampFromMainMenu()
        {
            yield return WaitUntil(() => Hud.Q<Button>("main-camp") != null, 240, "主菜单应显示营地入口。");
            yield return Click(Hud.Q<Button>("main-camp"));
            yield return WaitUntil(() => _game.Journey.IsCampOpen && _game.Ui.TopModal is CampScreen, 240, "点击入口后应打开营地。");
        }

        private static List<string> Texts(VisualElement root) => root.Query<Label>().ToList().Select(l => l.text).ToList();

        private void Approach(PlayerCharacter player, Vector3 point, float distance)
        {
            var from = point - player.Position;
            from.y = 0f;
            var stand = _game.Journey.Room.NearestValidPosition(point - from.normalized * distance);
            player.Teleport(stand);
            var to = point - stand;
            to.y = 0f;
            if (to.sqrMagnitude < 1e-6f) return;
            _game.Views.SetLook(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -6f);
            player.SnapFacing(to.normalized);
        }

        private IEnumerator EnterFirstDoor()
        {
            var player = _game.Journey.Player;
            RiftSites.Site door = _game.Interactions.Items.OfType<RiftSites.Site>()
                .First(s => s.PromptKey == "interact.rift.enter" && s.Plan != null);
            Vector3 stand = _game.Journey.Room.NearestValidPosition(_game.Journey.Room.Exits[0].StandPosition);
            player.Teleport(stand);
            Vector3 toward = door.InteractionPoint - stand;
            toward.y = 0f;
            if (toward.sqrMagnitude > 1e-4f) player.SnapFacing(toward.normalized);
            yield return WaitUntil(() => ReferenceEquals(player.Interactor.Current, door), 240, "未选中出口裂隙。");
            yield return Tap(Keyboard.fKey);
        }

        private static void AssertFreshBuild(RunState run, string because)
        {
            Assert.That(run.Build.Weapons.GetCarried().Select(w => w.Def.Id),
                Is.EqualTo(new[] { "weapon.iron_blade", "weapon.rifle" }), because);
            Assert.That(run.Build.Weapons.DroppedInRoom, Is.Empty, because);
            Assert.That(run.Build.Mods.GetAll(), Is.Empty, because);
            Assert.That(run.Build.Relics.Items, Is.Empty, because);
            Assert.That(run.Build.Boons.Items, Is.Empty, because);
            // WP-13:每名角色带一个起始主动技能,所以"全新构筑"的技能槽里只有它。
            Assert.That(run.Build.Skills.GetEquipped().Select(s => s.Def.Id),
                Is.EqualTo(new[] { run.Content.Characters.Get(PlayableCharacters.SelectedId).StartingSkill }), because);
        }

        // ---- 纯规则 ----

        [Test]
        public void Loadout_StartsComplete_BlocksShortSelection_AndRejectsLockedItems()
        {
            var content = GameContent.Load(DataDirectory).Database;
            var loadout = CampLoadout.Create(content);
            Assert.That(loadout.Capacity, Is.EqualTo(2), "前提:携带上限是 2。");
            Assert.That(loadout.AuthorizedCount, Is.EqualTo(2), "前提:已授权的初始武器是 2 把。");
            Assert.That(loadout.IsComplete, Is.True, "刚进营地时出发准备应是完成的。");
            Assert.That(loadout.StatusKey, Is.EqualTo("camp.loadout.ready"));

            Assert.That(loadout.Toggle("weapon.rapier"), Is.EqualTo(LoadoutToggle.Locked));
            Assert.That(loadout.Toggle("weapon.hand_cannon"), Is.EqualTo(LoadoutToggle.Locked));
            Assert.That(loadout.IsComplete, Is.True, "点锁定项不改变准备状态。");

            Assert.That(loadout.Toggle("weapon.iron_blade"), Is.EqualTo(LoadoutToggle.Deselected));
            Assert.That(loadout.IsComplete, Is.False, "少带一把不能开局。");
            Assert.That(loadout.StatusKey, Is.EqualTo("camp.loadout.missing"));
            Assert.That(loadout.Toggle("weapon.rapier"), Is.EqualTo(LoadoutToggle.Locked), "带不满时锁定项仍然锁定。");
            Assert.That(loadout.Toggle("weapon.iron_blade"), Is.EqualTo(LoadoutToggle.Selected));
            Assert.That(loadout.IsComplete, Is.True, "补齐后可以开局。");
        }

        [Test]
        public void CampText_KeysUsedByCode_AllExist_AndAgreeWithTheMainTable()
        {
            var main = LocalizationTable.Parse("zh-Hans", File.ReadAllText(Path.Combine(DataDirectory, "localization", "zh-Hans.json")));
            var camp = LocalizationTable.Parse("zh-Hans", File.ReadAllText(Path.Combine(DataDirectory, "localization", "camp.zh-Hans.json")));
            Assert.That(camp.Count, Is.GreaterThan(40), "前提:营地补充表已随工程提供。");

            var folder = Path.Combine(Application.dataPath, "Shards", "Game", "Camp");
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories))
                foreach (Match match in Regex.Matches(File.ReadAllText(file), "\"camp[.][A-Za-z0-9_.]+\""))
                {
                    // 以点结尾的是拼出来的键前缀(例如 "camp.outcome." + 结局名),结局名在下面单独加入。
                    string key = match.Value.Trim('"');
                    if (!key.EndsWith(".", StringComparison.Ordinal)) used.Add(key);
                }
            foreach (var outcome in Enum.GetNames(typeof(RunOutcome))) used.Add("camp.outcome." + outcome);

            Assert.That(used, Is.Not.Empty, "前提:营地代码里用到了 camp.* 键。");
            foreach (var key in used)
            {
                Assert.That(camp.Contains(key) || main.Contains(key), Is.True, "营地代码用到了两张表里都没有的键: " + key);
                if (main.TryGet(key, out var text) && camp.TryGet(key, out var mine))
                    Assert.That(text, Is.EqualTo(mine), "主表与营地补充表对同一个键的文字不一致: " + key);
            }
        }

        [Test]
        public void LastRun_ReadsSettlement_WithoutTouchingTheProfile()
        {
            var profile = new ProgressProfile { SettledRuns = new List<string> { "cx-a", "cx-b" }, LastOutcome = "Death" };
            string story = "{\"version\":1,\"attempts\":2,\"lastReachedLayer\":2,\"seenKeys\":[],\"run\":null}";
            var last = CampLastRun.From(profile, story);
            Assert.That(last.HasResult, Is.True);
            Assert.That(last.SettledRuns, Is.EqualTo(2));
            Assert.That(last.Outcome, Is.EqualTo("Death"));
            Assert.That(last.Layer, Is.EqualTo(2));
            Assert.That(last.Failed, Is.True);
            Assert.That(profile.SettledRuns, Has.Count.EqualTo(2), "只读:不改档案。");
            Assert.That(CampLastRun.From(null, null).HasResult, Is.False);
            Assert.That(CampLastRun.From(profile, "{ broken").Layer, Is.Zero, "坏掉的叙事串不影响摘要。");
        }

        // ---- 控制器级 ----

        [UnityTest, Timeout(600000)]
        public IEnumerator Camp_LoadoutGate_LockedItemAndShortSelection_BlockDepart_UntilComplete()
        {
            string dir = SubDir("loadout");
            yield return StartSession(dir);
            Assert.That(File.Exists(ProgressPath(dir)), Is.False, "前提:空档。");
            yield return OpenCampFromMainMenu();
            var camp = (CampScreen)_game.Ui.TopModal;
            Assert.That(Hud.Q<Button>("main-start"), Is.Null, "营地打开后主菜单页应已收起。");
            Assert.That(_game.Journey.Run, Is.Null, "营地不持有任何局。");
            Assert.That(Texts(camp.Root).Any(t => t.Contains("⟦")), Is.False, "营地文字不应出现缺键标记。");
            Assert.That(_game.Journey.CampScene.IsVisible, Is.True, "营地场景应已显示。");
            Assert.That(_game.Journey.CampScene.Fire.isActiveAndEnabled, Is.True, "营火光源应在场景里。");

            var depart = camp.Root.Q<Button>("camp-depart");
            Assert.That(depart.enabledSelf, Is.True, "空档且准备完成时可以出发。");
            Assert.That(camp.Root.Q<Button>("camp-continue").style.display.value, Is.EqualTo(DisplayStyle.None), "没有未完成的局时不显示继续。");

            // 锁定项:点了给出条件,选择不变。
            var locked = camp.Root.Q<Button>("camp-weapon-1");
            Assert.That(locked.ClassListContains("camp-weapon-locked"), Is.True, "前提:细剑未开放为初始武器。");
            yield return Click(locked);
            Assert.That(locked.ClassListContains(UiTheme.ButtonSelectedClass), Is.False, "锁定项不会被选中。");
            Assert.That(camp.Root.Q<Label>("camp-notice").text, Is.EqualTo(CampKey("camp.loadout.locked")),
                "点锁定项应给出条件说明。");
            Assert.That(depart.enabledSelf, Is.True, "点锁定项不影响已完成的准备。");

            // 少带一把:不能出发;补齐后恢复。
            yield return Click(camp.Root.Q<Button>("camp-weapon-0"));
            Assert.That(depart.enabledSelf, Is.False, "数量不等于携带上限时不能出发。");
            Assert.That(camp.Root.Q<Label>("camp-loadout-status").text, Does.Contain("1").And.Contain("2"));
            yield return Click(camp.Root.Q<Button>("camp-weapon-0"));
            Assert.That(depart.enabledSelf, Is.True, "补齐后可以出发。");

            // 设置与返回:都能回到营地。
            yield return Click(camp.Root.Q<Button>("camp-settings"));
            Assert.That(_game.Ui.TopModal, Is.Not.SameAs(camp), "设置应叠在营地上。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("back"));
            Assert.That(_game.Ui.TopModal, Is.SameAs(camp), "关掉设置应回到营地。");
            yield return Click(camp.Root.Q<Button>("camp-back"));
            yield return WaitUntil(() => !_game.Journey.IsCampOpen && Hud.Q<Button>("main-start") != null, 240, "返回后应回到主菜单。");
            Assert.That(File.Exists(ProgressPath(dir)), Is.False, "在营地里查看与选择不应写存档。");
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator Camp_Practice_LeavesNoTrace_ThenDepartsThroughFirstDoor()
        {
            string dir = SubDir("practice");
            yield return StartSession(dir);
            _game.ConfigureReplay(new[] { "-shardsSeed", "3" });
            yield return null;
            Assert.That(File.Exists(ProgressPath(dir)), Is.False, "前提:空档启动不创建进度文件。");
            yield return OpenCampFromMainMenu();
            var camp = (CampScreen)_game.Ui.TopModal;
            Assert.That(camp.Root.Q<Button>("camp-practice").text, Is.EqualTo(CampKey("camp.practice")));

            yield return Click(camp.Root.Q<Button>("camp-practice"));
            yield return WaitUntil(() => _game.Journey.InPractice && _game.Journey.InControl, 4000, "练习未取得控制权。");
            var practice = _game.Journey.Practice;
            var player = _game.Journey.Player;
            Assert.That(_game.Journey.Run.IsCrossing, Is.False, "练习用的是单层内容,不是两层样局。");
            Assert.That(practice.Targets, Has.Count.EqualTo(2), "练习场应有两个靶子。");
            Assert.That(practice.Pickup, Is.Not.Null, "练习场应有一把练习武器。");
            Assert.That(_game.Journey.Player.Unit.Invincibility.Has(PracticeSession.WardSource), Is.True, "练习保护应在玩家身上。");
            Assert.That(_game.Interactions.Items.OfType<RiftSites.Site>().Count(s => s.Plan != null), Is.EqualTo(1), "练习只开一扇出口裂隙。");
            Assert.That(File.Exists(ProgressPath(dir)), Is.False, "进入练习不应创建进度文件。");

            // 无致死风险:一次足以致命的命中按正式规则结算,玩家不受伤。
            var attacker = _game.Combat.Context.CreateUnit("practice-strike", Faction.Enemy, 100f);
            var strike = _game.Combat.ResolveHit(new HitRequest
            {
                Attacker = attacker,
                Target = player.Unit,
                BaseDamage = 99999f,
                Kind = AttackKind.Melee,
                AttackId = _game.Combat.Context.NextAttackId(),
            }, player.Center, Vector3.forward);
            Assert.That(strike.Outcome, Is.EqualTo(HitOutcome.PassedThrough), "练习保护下致命命中应穿过玩家。");
            Assert.That(player.Health, Is.EqualTo(player.MaxHealth), "练习中玩家不掉血。");
            Assert.That(_game.Journey.Run.IsEnded, Is.False);

            BindTestDevices();

            // 1 移动
            Press(Keyboard.wKey);
            yield return WaitUntil(() => practice.IsStepDone(0), 900, "按住 W 应完成移动。");
            Release(Keyboard.wKey);

            // 2 瞄准
            float perPixel = _game.Tuning.Views.Look.DegreesPerPixel * _game.Settings.MouseSensitivity;
            for (int i = 0; i < 30 && !practice.IsStepDone(1); i++)
            {
                InputSystem.QueueStateEvent(Mouse, new MouseState { delta = new Vector2(30f / perPixel, 0f) });
                yield return null;
            }
            Assert.That(practice.IsStepDone(1), Is.True, "移动鼠标应完成瞄准。");

            // 3 连击:站到靶子面前,面向它,一次一次按普攻。
            Approach(player, practice.Targets[0].transform.position, 1.5f);
            yield return WaitFrames(45);
            for (int i = 0; i < 60 && !practice.IsStepDone(2); i++)
            {
                yield return Tap(Mouse.leftButton);
                yield return WaitFrames(10);
            }
            Assert.That(practice.IsStepDone(2), Is.True, "连续普攻应命中靶子三次。");
            Assert.That(practice.Targets[0].Unit.Health, Is.LessThan(PracticeTarget.MaxHealth), "靶子确实挨了打。");

            // 4 闪避:等这一刀收招后再按;收招前按会被拒绝,那就再按一次。
            for (int i = 0; i < 12 && !practice.IsStepDone(3); i++)
            {
                yield return WaitUntil(() => player.Unit.CurrentAction == null, 300, "攻击应能收招。");
                yield return Tap(Keyboard.leftShiftKey);
                yield return WaitFrames(20);
            }

            Assert.That(practice.IsStepDone(3), Is.True, "按闪避键应完成闪避。");

            // 5 切换
            yield return Tap(Keyboard.digit2Key);
            yield return WaitUntil(() => practice.IsStepDone(4) && player.Build.Weapons.Held.Def.Id == "weapon.rifle"
                && !player.Build.Weapons.IsSwapping, 360, "按 2 应换到步枪并完成换武。");

            // 6 换弹:先开一枪,再按换弹。
            yield return Tap(Mouse.leftButton);
            var magazine = player.Build.Weapons.Held.Gun.Magazine;
            yield return WaitUntil(() => magazine.Remaining < magazine.Capacity, 240, "开枪后弹匣应少一发。");
            // 按换弹动作当前绑定的那个键(重绑定后用例自动跟随)。
            var reloadKey = _game.Input.Reload.controls.OfType<KeyControl>().First();
            yield return Tap(reloadKey);
            yield return WaitUntil(() => practice.IsStepDone(5), 900, "按换弹键应完成换弹。");

            // 7 交互:走到练习武器旁,按交互键,选一把替换。
            string practiceWeapon = practice.Pickup.Weapon.Def.Id;
            Approach(player, practice.Pickup.transform.position, 1.4f);
            yield return WaitUntil(() => ReferenceEquals(player.Interactor.Current, practice.Pickup), 360, "未选中练习武器。");
            yield return Tap(Keyboard.fKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("loot-replace-0") != null, 240, "按交互键应打开替换选择。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("loot-replace-0"));
            yield return WaitUntil(() => practice.IsStepDone(6), 240, "替换后应完成交互。");
            Assert.That(practice.IsComplete, Is.True, "七项操作应全部完成。");
            Assert.That(player.Build.Weapons.GetCarried().Select(w => w.Def.Id), Does.Contain(practiceWeapon), "练习里确实换上了练习武器。");
            Assert.That(WeaponPickup.StandingCount, Is.EqualTo(1), "被换下的武器留在了地上。");

            // 穿过出口裂隙离开练习。
            yield return EnterFirstDoor();
            yield return WaitUntil(() => _game.Journey.IsCampOpen && _game.Journey.Run == null && !_game.Journey.InPractice, 900, "穿过裂隙后应回到营地。");
            yield return WaitFrames(3);

            // 练习不污染正式进度,也不留场景残留。
            Assert.That(File.Exists(ProgressPath(dir)), Is.False, "整段练习不应创建进度文件。");
            Assert.That(_game.Journey.Player, Is.Null, "练习角色应已销毁。");
            Assert.That(_game.Journey.Room, Is.Null, "练习房间应已拆除。");
            Assert.That(_game.Enemies.AliveCount, Is.Zero);
            Assert.That(_game.Interactions.Items, Is.Empty, "练习的交互体应全部注销。");
            Assert.That(WeaponPickup.StandingCount, Is.Zero, "练习武器与换下的武器都不应留在场景里。");
            Assert.That(GameObject.Find("Practice Target left"), Is.Null, "靶子应已销毁。");
            Assert.That(_game.Combat.Actors, Is.Empty, "练习的战斗单位应全部注销。");
            Assert.That(_game.Ui.GetLayer(UiLayer.Hud).Q<Label>("practice-title"), Is.Null, "练习面板应已收起。");
            var back = (CampScreen)_game.Ui.TopModal;
            Assert.That(back.Root.Q<Button>("camp-practice").text, Is.EqualTo(CampKey("camp.practice.again")), "进过练习后入口改为重看。");

            // 出发:正式局从五层完整旅程首层开始,练习物品不带出,种子没有被练习占用。
            yield return Click(back.Root.Q<Button>("camp-depart"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.Run.IsFullJourney && _game.Journey.InControl, 4000, "出发后应进入五层完整旅程。");
            var formal = _game.Journey.Run;
            Assert.That(formal.Seed, Is.EqualTo(3UL), "练习不占用启动种子。");
            Assert.That(formal.CurrentRoom.RoomIndex, Is.Zero);
            Assert.That(formal.CurrentRoom.Layer, Is.EqualTo(1));
            AssertFreshBuild(formal, "练习里的物品不应带进正式局。");

            JObject payload = ReadPayload(dir);
            JObject checkpoint = payload["checkpoint"] as JObject;
            Assert.That(checkpoint, Is.Not.Null, "正式局应在起始房间写下断点。");
            Assert.That((string)checkpoint["RunId"], Does.StartWith("fj-"));
            Assert.That((int)checkpoint["RoomIndex"], Is.Zero);
            Assert.That((bool)checkpoint["IsFullJourney"], Is.True, "营地出发进入五层完整旅程。");
            Assert.That(payload["profile"]["settledRuns"], Is.Empty, "练习不产生结算。");

            // 首门:穿过第一扇门进入第一个房间。
            BindTestDevices();
            yield return EnterFirstDoor();
            yield return WaitUntil(() => _game.Journey.Run.CurrentRoom.RoomIndex == 1 && _game.Journey.InControl, 2400, "应能穿过首门。");
            Assert.That(_game.Journey.Run.Phase, Is.EqualTo(RunPhase.InRoom));
            Assert.That((int)ReadPayload(dir)["checkpoint"]["RoomIndex"], Is.EqualTo(1));
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator Camp_Practice_KeepsSavedCheckpoint_AndContinueResumesTheRun()
        {
            string dir = SubDir("checkpoint");
            yield return StartSession(dir);
            _game.ConfigureReplay(new[] { "-shardsSeed", "3" });
            yield return null;

            // 先直接开一局样局,过首门,保存退出。
            yield return Click(Hud.Q<Button>("main-crossing"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl && _game.Journey.Run.CurrentRoom.RoomIndex == 0,
                6000, "样局未进入起始房间。");
            BindTestDevices();
            yield return EnterFirstDoor();
            yield return WaitUntil(() => _game.Journey.Run.CurrentRoom.RoomIndex == 1 && _game.Journey.InControl, 2400, "未能穿过首扇门。");
            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-save-exit") != null, 360, "Esc 未打开暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-save-exit"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 900, "保存退出后应回到主菜单。");
            byte[] saved = File.ReadAllBytes(ProgressPath(dir));
            string savedRunId = (string)ReadPayload(dir)["checkpoint"]["RunId"];

            // 营地:有未完成的局时可另开新局,但必须先确认;取消保留原局,可以练习。
            yield return OpenCampFromMainMenu();
            var camp = (CampScreen)_game.Ui.TopModal;
            Assert.That(camp.Root.Q<Button>("camp-depart").enabledSelf, Is.True, "已有未完成的局时应允许另开新局(点击后先确认)。");
            Assert.That(camp.Root.Q<Button>("camp-continue").style.display.value, Is.Not.EqualTo(DisplayStyle.None), "应显示继续。");
            yield return Click(camp.Root.Q<Button>("camp-depart"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("newrun-yes") != null, 240, "未打开另开新局确认。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("newrun-cancel"));
            yield return WaitUntil(() => _game.Ui.TopModal is CampScreen, 240, "取消另开新局应回到营地。");
            Assert.That(File.ReadAllBytes(ProgressPath(dir)), Is.EqualTo(saved), "取消另开新局不得改动原局断点。");
            camp = (CampScreen)_game.Ui.TopModal;
            yield return Click(camp.Root.Q<Button>("camp-practice"));
            yield return WaitUntil(() => _game.Journey.InPractice && _game.Journey.InControl, 4000, "练习未取得控制权。");
            Assert.That(_game.Journey.Run.IsCrossing, Is.False);

            // 跳过练习:回营地,存档一个字节都没动。
            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("practice-skip") != null, 360, "Esc 未打开练习暂停页。");
            Assert.That(_game.Ui.TopModal.Root.Q<Button>("pause-abandon"), Is.Null, "练习暂停页没有放弃本局。");
            Assert.That(_game.Ui.TopModal.Root.Q<Button>("pause-save-exit"), Is.Null, "练习暂停页没有保存退出。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("practice-skip"));
            yield return WaitUntil(() => _game.Journey.IsCampOpen && _game.Journey.Run == null, 900, "跳过练习后应回到营地。");
            yield return WaitFrames(3);
            Assert.That(File.ReadAllBytes(ProgressPath(dir)), Is.EqualTo(saved), "练习不应改写已有存档。");

            // 重看:再次进入练习,步骤、靶子和练习武器都从头开始,存档仍然不动。
            yield return Click(((CampScreen)_game.Ui.TopModal).Root.Q<Button>("camp-practice"));
            yield return WaitUntil(() => _game.Journey.InPractice && _game.Journey.InControl, 4000, "重看练习未取得控制权。");
            Assert.That(_game.Journey.Practice.CompletedSteps, Is.Zero, "重看时步骤从头开始。");
            Assert.That(_game.Journey.Practice.Pickup, Is.Not.Null, "重看时练习武器重新出现。");
            Assert.That(File.ReadAllBytes(ProgressPath(dir)), Is.EqualTo(saved), "重看练习同样不改写存档。");
            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("practice-skip") != null, 360, "Esc 未打开练习暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("practice-skip"));
            yield return WaitUntil(() => _game.Journey.IsCampOpen && _game.Journey.Run == null, 900, "第二次跳过练习后应回到营地。");
            yield return WaitFrames(3);
            Assert.That(File.ReadAllBytes(ProgressPath(dir)), Is.EqualTo(saved), "两次练习都不应改写已有存档。");

            // 继续:回到同一局同一房间。
            yield return Click(((CampScreen)_game.Ui.TopModal).Root.Q<Button>("camp-continue"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl && _game.Journey.Run.CurrentRoom.RoomIndex == 1,
                4000, "继续后应回到保存时的房间。");
            Assert.That(_game.Journey.Run.IsCrossing, Is.True);
            Assert.That((string)ReadPayload(dir)["checkpoint"]["RunId"], Is.EqualTo(savedRunId), "仍是同一局。");
            Assert.That(Settled(dir), Is.Empty, "继续未完成的局不产生结算。");
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator Failure_ReturnsToCamp_RetryReentersTheSameLayer_AndSettlesEachRunOnce()
        {
            string dir = SubDir("retry");
            yield return StartSession(dir);
            _game.ConfigureReplay(new[] { "-shardsSeed", "3" });
            yield return null;
            yield return OpenCampFromMainMenu();
            yield return Click(((CampScreen)_game.Ui.TopModal).Root.Q<Button>("camp-depart"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl && _game.Journey.Run.CurrentRoom.RoomIndex == 0,
                4000, "出发后应进入起始房间。");
            string firstRunId = (string)ReadPayload(dir)["checkpoint"]["RunId"];
            BindTestDevices();
            yield return EnterFirstDoor();
            yield return WaitUntil(() => _game.Journey.Run.CurrentRoom.RoomIndex == 1 && _game.Journey.InControl, 2400, "未能穿过首扇门。");
            Assert.That(_game.Journey.Run.CurrentRoom.Layer, Is.EqualTo(1));

            // 站在房间里不动,让首房敌人真的把玩家击败。
            yield return WaitUntil(() => _game.Enemies.AliveCount > 0, 2400, "首房应出现敌人。");
            _game.Journey.Player.Teleport(_game.Journey.Room.NearestValidPosition(_game.Journey.Room.Bounds.center));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.Run.IsEnded, 60000, "玩家应被首房敌人击败。");
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-menu") != null, 900, "失败后应显示结算。");

            JObject afterDeath = ReadPayload(dir);
            Assert.That(afterDeath["checkpoint"].Type, Is.EqualTo(JTokenType.Null), "已结束的局不能留下可继续的断点。");
            Assert.That(Settled(dir), Is.EqualTo(new[] { firstRunId }), "失败局入账一次。");
            Assert.That((string)afterDeath["profile"]["lastOutcome"], Is.EqualTo("Death"));
            JObject story = JObject.Parse((string)afterDeath["profile"]["storyState"]);
            Assert.That((bool)story["run"]["ended"], Is.True);
            Assert.That((int)story["lastReachedLayer"], Is.EqualTo(1));

            // 失败回营:结算 → 主菜单 → 营地入口。
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("results-menu"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.MainMenu && _game.Journey.Run == null, 900, "应回到主菜单。");
            yield return OpenCampFromMainMenu();
            var camp = (CampScreen)_game.Ui.TopModal;
            string summary = camp.Root.Q<Label>("camp-last").text;
            Assert.That(summary, Does.Contain(CampKey("camp.outcome.Death")).And.Contain("1"),
                "营地应显示上一局止步的层数。");
            Assert.That(camp.Root.Q<Button>("camp-depart").text, Is.EqualTo(CampKey("camp.depart.retry")), "失败后出发按钮改为再挑战。");
            Assert.That(camp.Root.Q<Button>("camp-continue").style.display.value, Is.EqualTo(DisplayStyle.None), "已结束的局不能继续。");
            Assert.That(Settled(dir), Is.EqualTo(new[] { firstRunId }), "回到营地不重复结算。");

            // 再挑战:重新分配局号,从首层开始,什么都不继承。
            yield return Click(camp.Root.Q<Button>("camp-depart"));
            yield return WaitUntil(() => _game.Journey.Run != null && _game.Journey.InControl && _game.Journey.Run.CurrentRoom.RoomIndex == 0,
                4000, "再挑战后应进入起始房间。");
            var retry = _game.Journey.Run;
            Assert.That(retry.IsFullJourney, Is.True, "营地再挑战进入五层完整旅程。");
            Assert.That(retry.CurrentRoom.Layer, Is.EqualTo(1), "再挑战从首层开始。");
            AssertFreshBuild(retry, "再挑战不继承上一局的局内物品。");
            JObject afterRetry = ReadPayload(dir);
            string secondRunId = (string)afterRetry["checkpoint"]["RunId"];
            Assert.That(secondRunId, Is.Not.EqualTo(firstRunId), "再挑战重新分配局号。");
            Assert.That(Settled(dir), Is.EqualTo(new[] { firstRunId }), "新局开始时旧局仍只结算一次。");
            JObject trade = afterRetry["checkpoint"]["Trade"] as JObject;
            Assert.That(trade == null || (int)trade["Coins"] == 0, Is.True, "上一局的交易不带回。");

            // 本局仍提供这一层的练习:首门仍是低压的田园预演,没有因为图鉴已见而跳过。
            Assert.That(retry.Doors[0].Layer, Is.EqualTo(1));
            Assert.That(retry.Doors[0].Step, Is.EqualTo(1));
            var firstEnemies = retry.Doors[0].Encounter.Waves.SelectMany(w => w.Enemies).Select(e => e.EnemyId).ToList();
            Assert.That(firstEnemies, Is.Not.Empty);
            Assert.That(retry.Doors[0].WorldId, Is.EqualTo("world.pastoral"), "五层首门仍在田园。");

            // 再入同层:再次穿过首门,进入同一层的第一个房间。
            BindTestDevices();
            yield return EnterFirstDoor();
            yield return WaitUntil(() => _game.Journey.Run.CurrentRoom.RoomIndex == 1 && _game.Journey.InControl, 2400, "再挑战应能再次进入同一层。");
            Assert.That(_game.Journey.Run.CurrentRoom.Layer, Is.EqualTo(1));
            Assert.That((string)ReadPayload(dir)["checkpoint"]["RunId"], Is.EqualTo(secondRunId));

            // 结束第二局(明确放弃):两局各结算一次,旧局没有重复入账。
            yield return WaitFrames(2);
            yield return Tap(Keyboard.escapeKey);
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("pause-abandon") != null, 360, "Esc 未打开暂停页。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-abandon"));
            yield return WaitUntil(() => _game.Ui.TopModal?.Root?.Q<Button>("abandon-yes") != null, 240, "未打开放弃确认。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("abandon-yes"));
            yield return WaitUntil(() => _game.Flow.Current == FlowStateId.Results
                && _game.Ui.TopModal?.Root?.Q<Button>("results-menu") != null, 900, "放弃后应显示结算。");
            List<string> settled = Settled(dir);
            Assert.That(settled.Count(id => id == firstRunId), Is.EqualTo(1), "旧局只结算一次。");
            Assert.That(settled.Count(id => id == secondRunId), Is.EqualTo(1), "新局只结算一次。");
            Assert.That(settled, Has.Count.EqualTo(2));
            Assert.That((string)ReadPayload(dir)["profile"]["lastOutcome"], Is.EqualTo("Abandoned"));
            Assert.That(ReadPayload(dir)["checkpoint"].Type, Is.EqualTo(JTokenType.Null));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Camp_And_Practice_CaptureScreenshots()
        {
            RenderProbe.RequireGraphics();
            string dir = SubDir("shots");
            yield return StartSession(dir);
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "2026-12-17-隙光-营地与再挑战", "evidence"));
            Directory.CreateDirectory(folder);

            yield return OpenCampFromMainMenu();
            yield return WaitFrames(20);
            yield return Capture(folder, "camp", rightHalfMustBeScene: true);

            yield return Click(((CampScreen)_game.Ui.TopModal).Root.Q<Button>("camp-practice"));
            yield return WaitUntil(() => _game.Journey.InPractice && _game.Journey.InControl, 4000, "练习未取得控制权。");
            BindTestDevices();
            Press(Keyboard.wKey);
            yield return WaitUntil(() => _game.Journey.Practice.IsStepDone(0), 900, "按住 W 应完成移动。");
            Release(Keyboard.wKey);
            yield return WaitFrames(10);
            yield return Capture(folder, "practice", rightHalfMustBeScene: false);
            Assert.That(File.Exists(ProgressPath(dir)), Is.False, "截图过程同样不写存档。");
        }

        private IEnumerator Capture(string folder, string file, bool rightHalfMustBeScene)
        {
            var camera = _game.MainCamera;
            camera.aspect = Width / (float)Height;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(Width, Height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                _game.Ui.BeginCapture(target);
                var request = new RenderPipeline.StandardRequest { destination = target };
                Assert.That(RenderPipeline.SupportsRenderRequest(camera, request), Is.True);
                for (var i = 0; i < 6; i++)
                {
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    yield return null;
                }

                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                image.Apply();
                var path = Path.Combine(folder, file + ".png");
                File.WriteAllBytes(path, image.EncodeToPNG());
                Debug.Log($"[Camp] screenshot {path}");
                var pixels = image.GetPixels32();
                Assert.That(pixels.Distinct().Count(), Is.GreaterThan(500), "画面应是真实渲染的场景与界面。");
                if (rightHalfMustBeScene)
                {
                    // 营地面板只占左半:右半应是三维场景,不是一块纯色。
                    var right = new HashSet<Color32>();
                    for (int y = 0; y < Height; y += 4)
                        for (int x = Width / 2; x < Width; x += 4)
                            right.Add(pixels[y * Width + x]);
                    Assert.That(right.Count, Is.GreaterThan(200), "营地右半应是渲染出来的场景。");
                }
            }
            finally
            {
                RenderTexture.active = previous;
                _game.Ui.EndCapture();
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(image);
            }
        }
    }
}
