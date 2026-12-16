using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Localization;
using Shards.Game.Boot;
using Shards.Game.Input;
using Shards.Game.Settings;
using Shards.Game.UI;
using Shards.Game.UI.Screens;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.1 的键鼠部分:在设置里改键并实际使用(platform-support"按键重绑定"、release-experience"操作重绑")。
    /// 断言的是实际表现:按键经由输入系统真的触发了对应动作,界面上的按键提示真的显示新键。
    /// </summary>
    /// <remarks>
    /// "退出并重新启动游戏"是:销毁启动对象(退出时把没写盘的改动写盘),再用同一个用户数据目录建一个新的启动对象。
    /// 新键位尚未并入共享文本表时从任务目录补齐,并入后以共享表为准。
    /// </remarks>
    public sealed class KeyRebindingTests : SimulatedInputTestBase
    {
        private const string Reload = "Gameplay/Reload";
        private const string Dodge = "Gameplay/Dodge";
        private const string Interact = "Gameplay/Interact";
        private const string Jump = "Gameplay/Jump";

        private readonly Dictionary<string, int> _performed = new Dictionary<string, int>();
        private string _userData;
        private GameBootstrap _game;
        private GameBootstrap _counted;

        protected override IEnumerator OnSceneReady()
        {
            _userData = Path.Combine(Application.temporaryCachePath, "shards-rebind-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_userData);
            // 场景自带的启动对象用的是测试程序集共用的临时目录;这里的测试各自用一个目录,所以换成自己建的启动对象。
            UnityEngine.Object.Destroy(Bootstrap.gameObject);
            yield return null;
        }

        [TearDown]
        public void DeleteUserData()
        {
            if (_userData != null && Directory.Exists(_userData))
            {
                Directory.Delete(_userData, true);
            }
        }

        /// <summary>platform-support"按键重绑定"前半段:把换弹从 T 改到 G,之后只有 G 换弹,没改过的键照常。</summary>
        [UnityTest]
        public IEnumerator RebindReloadToG_OnlyGReloads_RowShowsG_AndUntouchedActionsKeepWorking()
        {
            yield return StartGame();
            var settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = RebindScreen();
            Assert.That(Row(screen, Reload).text, Is.EqualTo("T"), "前提:换弹默认是 T。");
            Assert.That(Row(screen, Interact).text, Is.EqualTo("F"), "前提:交互默认是 F。");
            Assert.That(Row(screen, "Gameplay/Move/up").text, Is.EqualTo("W"), "前提:向上移动默认是 W。");

            yield return Click(Row(screen, Reload));
            Assert.That(screen.Listening, Is.Not.Null, "点中一项后进入等待按键。");
            Assert.That(screen.Root.Q<Label>("rebind-status").text, Is.EqualTo(Text("settings.rebind.listening")));
            yield return Tap(Keyboard.gKey);
            yield return WaitListeningEnds(screen);

            Assert.That(screen.Listening, Is.Null);
            Assert.That(Row(screen, Reload).text, Is.EqualTo("G"), "列表里的按键名换成新键。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Reload), Is.EqualTo("G"));
            yield return CloseScreens();

            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return Tap(Keyboard.tKey);
            Assert.That(Count("Reload"), Is.Zero, "旧键 T 不再换弹。");
            yield return Tap(Keyboard.gKey);
            Assert.That(Count("Reload"), Is.EqualTo(1), "新键 G 换弹。");
            yield return Tap(Keyboard.fKey);
            Assert.That(Count("Interact"), Is.EqualTo(1), "没改过的交互键照常。");
            yield return Tap(Keyboard.qKey);
            Assert.That(Count("WeaponSkill"), Is.EqualTo(1), "没改过的武器技能键照常。");
            yield return Tap(Keyboard.spaceKey);
            Assert.That(Count("Jump"), Is.EqualTo(1), "没改过的跳跃键照常。");
        }

        /// <summary>
        /// platform-support"按键重绑定"/场景"重绑定后提示更新":把闪避从 Shift 改为鼠标侧键,
        /// 画面上的教学提示、暂停帮助都显示鼠标侧键;改键前就在画面上的教学提示也跟着换。
        /// </summary>
        [UnityTest]
        public IEnumerator RebindDodgeToMouseSideButton_TutorialHintAndPauseHelpShowTheNewKey()
        {
            yield return StartGame();
            using var menus = new JourneyMenus(_game);
            menus.Hint(ViewModeId.FirstPerson, true);
            var hint = _game.Ui.GetLayer(UiLayer.Hud).Q<Label>("journey-hint");
            Assert.That(hint.text, Does.Contain("Shift"), "前提:改键前教学提示里的闪避键是 Shift。");

            var settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = RebindScreen();
            yield return Click(Row(screen, Dodge));
            yield return Tap(Mouse.backButton);
            yield return WaitListeningEnds(screen);

            Assert.That(Row(screen, Dodge).text, Is.EqualTo("鼠标侧键"), "列表里的闪避键显示为鼠标侧键。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Dodge), Is.EqualTo("鼠标侧键"));
            yield return CloseScreens();

            Assert.That(hint.text, Does.Contain("鼠标侧键").And.Not.Contain("Shift"), "还在画面上的教学提示换成新键。");

            menus.Pause(() => { }, () => { });
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-controls"));
            Assert.That(Labels(_game.Ui.TopModal.Root), Does.Contain("鼠标侧键"), "暂停菜单的操作说明显示新键。");
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("back"));
            yield return Click(_game.Ui.TopModal.Root.Q<Button>("pause-resume"));
            Assert.That(_game.Ui.IsModalOpen, Is.False);

            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return Tap(Keyboard.leftShiftKey);
            Assert.That(Count("Dodge"), Is.Zero, "旧键 Shift 不再闪避。");
            yield return Tap(Mouse.backButton);
            Assert.That(Count("Dodge"), Is.EqualTo(1), "鼠标侧键闪避。");
        }

        /// <summary>
        /// release-experience"操作重绑":把默认 T 换弹改到已占用键,取消不改旧配置;再解决冲突(替换)后两边都仍然可用,重启后保留。
        /// </summary>
        [UnityTest]
        public IEnumerator RebindReloadToOccupiedKey_CancelKeepsOldConfig_ReplaceSwaps_RestartKeepsBoth()
        {
            yield return StartGame();
            var settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = RebindScreen();

            yield return Click(Row(screen, Reload));
            yield return Tap(Keyboard.leftShiftKey);
            yield return WaitListeningEnds(screen);
            Assert.That(screen.PendingConflict, Is.Not.Null, "按到已占用的键时先问玩家。");
            Assert.That(screen.Root.Q<VisualElement>("rebind-conflict").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(screen.Root.Q<Label>("rebind-conflict-text").text, Does.Contain("左 Shift").And.Contain("闪避").And.Contain("T"),
                "冲突提示写明刚按下的键(左 Shift)、占用的动作与换弹原来的键。");
            Assert.That(Row(screen, Reload).text, Is.EqualTo("T"), "玩家决定之前按键不变。");
            Assert.That(Row(screen, Dodge).text, Is.EqualTo("Shift"));

            yield return Click(screen.Root.Q<Button>("rebind-conflict-cancel"));
            Assert.That(screen.PendingConflict, Is.Null);
            Assert.That(screen.Root.Q<VisualElement>("rebind-conflict").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(Row(screen, Reload).text, Is.EqualTo("T"), "取消不改旧配置。");
            Assert.That(Row(screen, Dodge).text, Is.EqualTo("Shift"), "取消不改旧配置。");
            yield return CloseScreens();

            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnly(Keyboard.tKey, "Reload");
            yield return AssertOnly(Keyboard.leftShiftKey, "Dodge");

            // 再改一次,这次选择替换:换弹拿到 Shift,闪避拿到换弹原来的 T。
            settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            screen = RebindScreen();
            yield return Click(Row(screen, Reload));
            yield return Tap(Keyboard.leftShiftKey);
            yield return WaitListeningEnds(screen);
            yield return Click(screen.Root.Q<Button>("rebind-conflict-replace"));
            Assert.That(Row(screen, Reload).text, Is.EqualTo("左 Shift"), "按的是左 Shift,换弹就只认左 Shift。");
            Assert.That(Row(screen, Dodge).text, Is.EqualTo("T"), "被顶替的动作拿到换弹原来的键,不会变成没有键可用。");
            yield return CloseScreens();

            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnly(Keyboard.leftShiftKey, "Reload");
            yield return AssertOnly(Keyboard.tKey, "Dodge");

            yield return RestartGame();

            Assert.That(_game.SettingsService.KeyBindings.LoadStatus, Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Reload), Is.EqualTo("左 Shift"), "重启后换弹仍是左 Shift。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Dodge), Is.EqualTo("T"), "重启后闪避仍是 T。");
            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnly(Keyboard.leftShiftKey, "Reload");
            yield return AssertOnly(Keyboard.tKey, "Dodge");
        }

        /// <summary>把闪避从"任意 Shift"改成"左 Shift":之后只认左 Shift,右 Shift 不再闪避;重启后仍然如此。</summary>
        [UnityTest]
        public IEnumerator RebindDodgeFromAnyShiftToLeftShift_OnlyLeftShiftDodges_AndSurvivesARestart()
        {
            yield return StartGame();
            var settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = RebindScreen();
            yield return Click(Row(screen, Dodge));
            yield return Tap(Keyboard.leftShiftKey);
            yield return WaitListeningEnds(screen);

            Assert.That(screen.PendingConflict, Is.Null, "改的是闪避自己原来的键,不算冲突。");
            Assert.That(Row(screen, Dodge).text, Is.EqualTo("左 Shift"));
            yield return CloseScreens();

            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnly(Keyboard.leftShiftKey, "Dodge");
            yield return AssertNothing(Keyboard.rightShiftKey);

            yield return RestartGame();

            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Dodge), Is.EqualTo("左 Shift"), "重启后仍然只认左 Shift。");
            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnly(Keyboard.leftShiftKey, "Dodge");
            yield return AssertNothing(Keyboard.rightShiftKey);
        }

        /// <summary>
        /// 滚轮上/下在输入系统里是轴而不是按钮,界面里要能选到:先把上一把/下一把武器从滚轮改走,再把跳跃绑到滚轮上。
        /// 之后滚轮上真的跳跃、滚轮下什么都不触发,重启后仍然如此。
        /// </summary>
        [UnityTest]
        public IEnumerator RebindJumpToWheelUp_AfterMovingWeaponSwitchOffTheWheel_WheelActuallyJumps_AndSurvivesARestart()
        {
            yield return StartGame();
            var settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = RebindScreen();
            Assert.That(Row(screen, "Gameplay/PreviousWeapon").text, Is.EqualTo("滚轮上"), "前提:上一把武器默认是滚轮上。");
            Assert.That(Row(screen, "Gameplay/NextWeapon").text, Is.EqualTo("滚轮下"), "前提:下一把武器默认是滚轮下。");

            // 滚轮上/下默认是上一把/下一把武器,先把它们改到键盘上,滚轮空出来。
            yield return Click(Row(screen, "Gameplay/PreviousWeapon"));
            yield return Tap(Keyboard.zKey);
            yield return WaitListeningEnds(screen);
            yield return Click(Row(screen, "Gameplay/NextWeapon"));
            yield return Tap(Keyboard.xKey);
            yield return WaitListeningEnds(screen);
            Assert.That(Row(screen, "Gameplay/PreviousWeapon").text, Is.EqualTo("Z"));
            Assert.That(Row(screen, "Gameplay/NextWeapon").text, Is.EqualTo("X"));

            // 跳跃绑到滚轮上。
            yield return Click(Row(screen, Jump));
            Assert.That(screen.Listening, Is.Not.Null, "点中一项后进入等待按键。");
            Set(Mouse.scroll, new Vector2(0f, 120f));
            yield return null;
            yield return WaitListeningEnds(screen);

            Assert.That(screen.PendingConflict, Is.Null, "滚轮已经空出来,不算冲突。");
            Assert.That(Row(screen, Jump).text, Is.EqualTo("滚轮上"), "列表里的跳跃键显示为滚轮上。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Jump), Is.EqualTo("滚轮上"));
            yield return CloseScreens();

            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnlyScroll(120f, "Jump");
            yield return AssertNothingScroll(-120f);
            yield return AssertNothing(Keyboard.spaceKey);

            yield return RestartGame();

            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Jump), Is.EqualTo("滚轮上"), "重启后跳跃仍然绑在滚轮上。");
            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnlyScroll(120f, "Jump");
            yield return AssertNothingScroll(-120f);
        }

        /// <summary>等待按键期间按 Esc:取消这次改键、界面不收起、按键不变;再按一次 Esc 才返回上一级。</summary>
        [UnityTest]
        public IEnumerator EscapeWhileListening_CancelsTheRebind_KeepsTheScreenOpen_AndLeavesTheKeyUntouched()
        {
            yield return StartGame();
            var settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = RebindScreen();

            yield return Click(Row(screen, Jump));
            Assert.That(screen.Listening, Is.Not.Null);
            yield return Tap(Keyboard.escapeKey);

            Assert.That(screen.IsOpen, Is.True, "Esc 只取消改键,不收起界面。");
            Assert.That(_game.Ui.Modals.Count, Is.EqualTo(2), "设置界面还在下面。");
            Assert.That(screen.Listening, Is.Null);
            Assert.That(screen.PendingConflict, Is.Null);
            Assert.That(Row(screen, Jump).text, Is.EqualTo("空格"), "取消后跳跃键没有改动。");
            Assert.That(screen.Root.Q<Label>("rebind-status").text, Is.EqualTo(Text("settings.rebind.cancelled")));

            yield return Tap(Keyboard.escapeKey);
            Assert.That(screen.IsOpen, Is.False, "再按一次 Esc 返回设置界面。");
            Assert.That(_game.Ui.TopModal, Is.SameAs(settings));
        }

        /// <summary>改键在重启后保留;恢复默认把全部键位还原,重启后仍是默认。</summary>
        [UnityTest]
        public IEnumerator RebindsSurviveARestart_AndResetDefaultsRestoresEveryKey()
        {
            yield return StartGame();
            var settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = RebindScreen();
            yield return Click(Row(screen, Interact));
            yield return Tap(Keyboard.hKey);
            yield return WaitListeningEnds(screen);
            yield return Click(Row(screen, Jump));
            yield return Tap(Keyboard.jKey);
            yield return WaitListeningEnds(screen);
            Assert.That(Row(screen, Interact).text, Is.EqualTo("H"));
            Assert.That(Row(screen, Jump).text, Is.EqualTo("J"));
            yield return CloseScreens();

            yield return RestartGame();

            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Interact), Is.EqualTo("H"), "启动时就落到绑定上,不需要先打开设置。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Jump), Is.EqualTo("J"));
            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnly(Keyboard.hKey, "Interact");
            yield return AssertOnly(Keyboard.jKey, "Jump");
            yield return Tap(Keyboard.fKey);
            yield return Tap(Keyboard.spaceKey);
            Assert.That(Count("Interact"), Is.EqualTo(1), "旧键 F 不再交互。");
            Assert.That(Count("Jump"), Is.EqualTo(1), "旧键空格不再跳跃。");

            settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            screen = RebindScreen();
            Assert.That(Row(screen, Interact).text, Is.EqualTo("H"));
            yield return Click(screen.Root.Q<Button>("reset-defaults"));
            Assert.That(Row(screen, Interact).text, Is.EqualTo("F"), "恢复默认后交互回到 F。");
            Assert.That(Row(screen, Jump).text, Is.EqualTo("空格"), "恢复默认后跳跃回到空格。");
            yield return CloseScreens();

            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnly(Keyboard.fKey, "Interact");
            yield return AssertOnly(Keyboard.spaceKey, "Jump");

            yield return RestartGame();

            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnly(Keyboard.fKey, "Interact");
            yield return AssertOnly(Keyboard.spaceKey, "Jump");
            var saved = JObject.Parse(File.ReadAllText(BindingsFile));
            Assert.That(saved["bindings"].Children().Count(), Is.Zero, "恢复默认后键位文件里不再有任何改动。");
        }

        /// <summary>
        /// 旧设置可读:只有九项设置的旧设置文件照常读取、键位用默认;键位文件里不可用或与别的动作重复的项被忽略,其余照常生效;
        /// 来自更新版本的键位文件只读保留,改动不覆盖原件。
        /// </summary>
        [UnityTest]
        public IEnumerator OldSettingsFile_LoadsWithDefaultKeys_UnusableKeyEntriesAreIgnored_FutureVersionIsPreserved()
        {
            const string oldSettings = "{ \"version\": 1, \"masterVolume\": 0.5, \"musicVolume\": 0.2, \"mouseSensitivity\": 1.5, "
                + "\"invertY\": true, \"displayMode\": \"windowed\", \"vsync\": false }";
            File.WriteAllText(SettingsFile, oldSettings);

            yield return StartGame();

            Assert.That(_game.SettingsService.LoadStatus, Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(_game.Settings.MasterVolume, Is.EqualTo(0.5f));
            Assert.That(_game.Settings.MusicVolume, Is.EqualTo(0.2f));
            Assert.That(_game.Settings.MouseSensitivity, Is.EqualTo(1.5f));
            Assert.That(_game.Settings.InvertY, Is.True);
            Assert.That(_game.Settings.DisplayMode, Is.EqualTo(DisplayMode.Windowed));
            Assert.That(_game.Settings.VSync, Is.False);
            Assert.That(_game.SettingsService.KeyBindings.LoadStatus, Is.EqualTo(SettingsLoadStatus.Missing), "没有键位文件时用默认键位。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Interact), Is.EqualTo("F"));
            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnly(Keyboard.fKey, "Interact");

            File.WriteAllText(BindingsFile, "{ \"version\": 1, \"bindings\": { "
                + "\"Gameplay/Interact\": \"<Keyboard>/h\", "
                + "\"Gameplay/Reload\": \"<Mouse>/delta\", "
                + "\"Gameplay/Jump\": \"not a path\", "
                + "\"Gameplay/Dodge\": 7, "
                + "\"Gameplay/BuildPanel\": \"<Keyboard>/f\", "
                + "\"Gameplay/Nope\": \"<Keyboard>/z\" } }");

            yield return RestartGame();

            Assert.That(_game.SettingsService.KeyBindings.LoadStatus, Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Interact), Is.EqualTo("H"), "可用的项照常生效。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Reload), Is.EqualTo("T"), "鼠标位移不是按键,这一项保持默认。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Jump), Is.EqualTo("空格"), "不是合法路径的项保持默认。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Dodge), Is.EqualTo("Shift"), "不是文字的项保持默认。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.BuildPanel), Is.EqualTo("F"), "交互键已经改到 H,F 空出来了,这一项照常生效。");
            _game.Input.SetMode(InputMode.Gameplay);
            CountPerformed();
            yield return null;
            yield return AssertOnly(Keyboard.hKey, "Interact");
            yield return AssertOnly(Keyboard.fKey, "BuildPanel");

            // 改一项并存盘:旧设置文件没有被改写,重启后仍然读得出来。
            var settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = RebindScreen();
            yield return Click(Row(screen, "Gameplay/WeaponSkill"));
            yield return Tap(Keyboard.yKey);
            yield return WaitListeningEnds(screen);
            yield return CloseScreens();
            Assert.That(File.ReadAllText(SettingsFile), Is.EqualTo(oldSettings), "旧设置文件原样保留。");

            yield return RestartGame();

            Assert.That(_game.Settings.MasterVolume, Is.EqualTo(0.5f), "旧设置在写了键位之后仍然读得出来。");
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.WeaponSkill), Is.EqualTo("Y"));
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Interact), Is.EqualTo("H"));

            const string future = "{ \"version\": 99, \"bindings\": { \"Gameplay/Interact\": \"<Keyboard>/h\" } }";
            File.WriteAllText(BindingsFile, future);
            LogAssert.Expect(LogType.Warning, new Regex("版本不兼容"));

            yield return RestartGame();

            Assert.That(_game.SettingsService.KeyBindings.LoadStatus, Is.EqualTo(SettingsLoadStatus.UnsupportedVersion));
            Assert.That(_game.SettingsService.KeyBindings.IsReadOnly, Is.True);
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Interact), Is.EqualTo("F"), "读不了的键位文件不生效,先用默认键位。");
            settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            screen = RebindScreen();
            yield return Click(Row(screen, Interact));
            yield return Tap(Keyboard.hKey);
            yield return WaitListeningEnds(screen);
            Assert.That(Row(screen, Interact).text, Is.EqualTo("H"), "本次运行里仍然可以改键。");
            Assert.That(screen.Root.Q<Label>("rebind-status").text, Is.EqualTo(Text("settings.status.readOnly")), "界面说明改动不会覆盖原件。");
            yield return CloseScreens();
            Assert.That(File.ReadAllText(BindingsFile), Is.EqualTo(future), "未来版本的原件没有被覆盖。");
        }

        /// <summary>列表覆盖战斗动作表里除鼠标位移与鼠标位置之外的全部按键绑定,每一项都有名称和按键名。</summary>
        [UnityTest]
        public IEnumerator RebindList_CoversEveryKeyBindingExceptPointerAxes()
        {
            yield return StartGame();
            var expected = new List<string>();
            foreach (var action in _game.Input.GameplayMap.actions)
            {
                foreach (var binding in action.bindings)
                {
                    if (binding.isComposite) continue;
                    expected.Add("Gameplay/" + action.name + (binding.isPartOfComposite ? "/" + binding.name : string.Empty));
                }
            }

            var entries = _game.SettingsService.KeyBindings.Entries;
            Assert.That(entries.Select(entry => entry.Id), Is.EqualTo(expected.Where(id => id != "Gameplay/Look" && id != "Gameplay/Point")),
                "除视线与瞄准落点之外的每一项按键绑定都在列表里,顺序与资产一致。");
            Assert.That(entries, Has.Count.EqualTo(21));

            var settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = RebindScreen();
            var rows = screen.Root.Query<Button>().ToList().Where(button => button.name.StartsWith("rebind-key-")).ToList();
            Assert.That(rows, Has.Count.EqualTo(entries.Count));
            foreach (var entry in entries)
            {
                var row = screen.Root.Q<VisualElement>("rebind-row-" + entry.Id.Replace('/', '-'));
                Assert.That(row, Is.Not.Null, entry.Id);
                var label = row.Q<Label>();
                Assert.That(label.text, Is.Not.Empty.And.Not.Contain("⟦"), entry.NameKey + " 没有文字。");
                Assert.That(Row(screen, entry.Id).text, Is.Not.Empty, entry.Id + " 没有按键名。");
            }
        }

        /// <summary>移动的四个方向各自可改:把"向上"改到方向键上,实际移动向量与提示都跟着变。</summary>
        [UnityTest]
        public IEnumerator RebindMoveUp_MovesWithTheNewKey_AndTheHintListsTheNewKeys()
        {
            yield return StartGame();
            var settings = OpenSettings();
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = RebindScreen();
            yield return Click(Row(screen, "Gameplay/Move/up"));
            yield return Tap(Keyboard.upArrowKey);
            yield return WaitListeningEnds(screen);

            Assert.That(Row(screen, "Gameplay/Move/up").text, Is.EqualTo("↑"));
            Assert.That(_game.Input.GetBindingDisplayName(_game.Input.Move), Is.EqualTo("↑/A/S/D"), "移动提示按 上/左/下/右 列出当前按键。");
            yield return CloseScreens();

            _game.Input.SetMode(InputMode.Gameplay);
            yield return null;
            Press(Keyboard.upArrowKey);
            yield return null;
            Assert.That(_game.Input.Move.ReadValue<Vector2>(), Is.EqualTo(Vector2.up), "方向键上让角色向上移动。");
            Release(Keyboard.upArrowKey);
            yield return null;
            Press(Keyboard.wKey);
            yield return null;
            Assert.That(_game.Input.Move.ReadValue<Vector2>(), Is.EqualTo(Vector2.zero), "原来的 W 不再向上移动。");
            Release(Keyboard.wKey);
            yield return null;
            Press(Keyboard.dKey);
            yield return null;
            Assert.That(_game.Input.Move.ReadValue<Vector2>(), Is.EqualTo(Vector2.right), "没改过的方向照常。");
            Release(Keyboard.dKey);
            yield return null;
        }

        private string SettingsFile => SettingsStore.PathIn(_userData);

        private string BindingsFile => Path.Combine(_userData, KeyBindings.FileName);

        private string Text(string key) => _game.Ui.Text.Localizer.Get(key);

        private static Button Row(KeyBindingsScreen screen, string entryId) => screen.Root.Q<Button>("rebind-key-" + entryId.Replace('/', '-'));

        /// <summary>
        /// 交互式改键在匹配到按键后还会再等一小会儿(看紧接着有没有更合适的候选),等它结束。
        /// 这段等待按真实时间算,批处理模式里一帧很短,所以不能按帧数等。
        /// </summary>
        private static IEnumerator WaitListeningEnds(KeyBindingsScreen screen)
        {
            var deadline = Time.realtimeSinceStartup + 5f;
            while (screen.Listening != null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(screen.Listening, Is.Null, "按下按键后改键没有结束。");
        }

        private static string Labels(VisualElement root) => string.Join("\n", root.Query<Label>().ToList().Select(label => label.text));

        private KeyBindingsScreen RebindScreen()
        {
            var screen = _game.Ui.TopModal as KeyBindingsScreen;
            Assert.That(screen, Is.Not.Null, "键位设置界面没有打开。");
            return screen;
        }

        private SettingsScreen OpenSettings() => _game.Ui.PushModal(new SettingsScreen(_game.Settings, _game.SettingsService));

        private IEnumerator CloseScreens()
        {
            while (_game.Ui.IsModalOpen)
            {
                var top = _game.Ui.TopModal;
                yield return Click(top.Root.Q<Button>("back"));
            }
        }

        private int Count(string action) => _performed[action];

        private void CountPerformed()
        {
            if (_counted == _game)
            {
                // 同一个启动对象只登记一次计数,重复登记会让一次按键被数成两次。
                foreach (var name in _performed.Keys.ToList())
                {
                    _performed[name] = 0;
                }

                return;
            }

            _performed.Clear();
            _counted = _game;
            foreach (var action in _game.Input.GameplayMap.actions)
            {
                var name = action.name;
                _performed[name] = 0;
                action.performed += _ => _performed[name]++;
            }
        }

        /// <summary>按一下 <paramref name="key"/>:只有 <paramref name="expected"/> 这一个动作被触发一次。</summary>
        private IEnumerator AssertOnly(ButtonControl key, string expected)
        {
            var before = new Dictionary<string, int>(_performed);
            yield return Tap(key);
            foreach (var pair in before)
            {
                var wanted = pair.Key == expected ? pair.Value + 1 : pair.Value;
                Assert.That(_performed[pair.Key], Is.EqualTo(wanted), $"{key.path} 触发 {pair.Key} 的次数不对(期望只有 {expected})。");
            }
        }

        /// <summary>滚一下滚轮:只有 <paramref name="expected"/> 这一个动作被触发一次。</summary>
        private IEnumerator AssertOnlyScroll(float amount, string expected)
        {
            var before = new Dictionary<string, int>(_performed);
            Set(Mouse.scroll, new Vector2(0f, amount));
            yield return null;
            yield return null;
            foreach (var pair in before)
            {
                var wanted = pair.Key == expected ? pair.Value + 1 : pair.Value;
                Assert.That(_performed[pair.Key], Is.EqualTo(wanted), $"滚轮 {amount} 触发 {pair.Key} 的次数不对(期望只有 {expected})。");
            }
        }

        /// <summary>滚一下滚轮:没有任何动作被触发。</summary>
        private IEnumerator AssertNothingScroll(float amount)
        {
            var before = new Dictionary<string, int>(_performed);
            Set(Mouse.scroll, new Vector2(0f, amount));
            yield return null;
            yield return null;
            foreach (var pair in before)
            {
                Assert.That(_performed[pair.Key], Is.EqualTo(pair.Value), $"滚轮 {amount} 不应该触发 {pair.Key}。");
            }
        }

        /// <summary>按一下 <paramref name="key"/>:没有任何动作被触发。</summary>
        private IEnumerator AssertNothing(ButtonControl key)
        {
            var before = new Dictionary<string, int>(_performed);
            yield return Tap(key);
            foreach (var pair in before)
            {
                Assert.That(_performed[pair.Key], Is.EqualTo(pair.Value), $"{key.path} 不应该触发 {pair.Key}。");
            }
        }

        private IEnumerator StartGame()
        {
            var host = new GameObject("Bootstrap (rebind test)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = _userData;
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
            AddRebindLocalization();
        }

        private IEnumerator RestartGame()
        {
            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            yield return StartGame();
        }

        /// <summary>键位界面的新键尚未并入共享文本表时,从任务目录补齐;并入后以共享表为准,测试也不再依赖任务目录。</summary>
        private void AddRebindLocalization()
        {
            var tablePath = Path.Combine(Application.streamingAssetsPath, "Data", "localization", "zh-Hans.json");
            var additionsPath = Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName, "2026-12-17-隙光-键鼠重绑", "i18n-zh-Hans-additions.json");
            var entries = new Dictionary<string, string>();
            foreach (var property in JObject.Parse(File.ReadAllText(tablePath)).Properties()) entries[property.Name] = (string)property.Value;
            if (File.Exists(additionsPath))
            {
                foreach (var property in JObject.Parse(File.ReadAllText(additionsPath)).Properties())
                {
                    if (!entries.ContainsKey(property.Name)) entries[property.Name] = (string)property.Value;
                }
            }

            _game.Ui.Text.Localizer.SetLanguage(new LocalizationTable(LocalizationTable.SimplifiedChinese, entries));
            _game.Ui.Text.Refresh();
        }

        /// <summary>把鼠标移到一个元素的中心,按下再松开左键。</summary>
        private IEnumerator Click(VisualElement element)
        {
            Assert.That(element, Is.Not.Null, "要点的元素不存在。");
            // 刚打开的界面还没排版,元素的位置要等布局算完才有效。
            yield return WaitFrames(2);
            yield return ClickAt(element.worldBound.center);
        }

        private IEnumerator ClickAt(Vector2 panelPosition)
        {
            Set(Mouse.position, PanelToScreen(panelPosition));
            yield return null;
            UiInputPump.Pump();
            Press(Mouse.leftButton);
            yield return null;
            UiInputPump.Pump();
            Release(Mouse.leftButton);
            yield return null;
            UiInputPump.Pump();
            yield return null;
        }

        private Vector2 PanelToScreen(Vector2 panelPosition)
        {
            var panelSize = _game.Ui.PanelSize;
            var scale = Screen.height / panelSize.y;
            return new Vector2(panelPosition.x * scale, Screen.height - panelPosition.y * scale);
        }
    }
}
