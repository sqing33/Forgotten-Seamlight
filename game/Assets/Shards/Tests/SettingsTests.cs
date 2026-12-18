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
using Shards.Game.Rendering.Readability;
using Shards.Game.Settings;
using Shards.Game.UI;
using Shards.Game.UI.Screens;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 12.10:设置的存取与设置界面(design.md D20)。
    /// 对应 platform-support 规格"设置持久化"的两个场景、"显示设置"的"切换显示模式"场景,
    /// 以及 combat-core"反馈强度可调"里设置项本身的存在与生效。
    /// </summary>
    /// <remarks>
    /// "退出并重新启动游戏"在这里是:销毁启动对象(退出时会把没写盘的改动写盘),再用同一个用户数据目录建一个新的启动对象。
    /// </remarks>
    public sealed class SettingsTests : SimulatedInputTestBase
    {
        private string _userData;
        private GameBootstrap _game;

        protected override IEnumerator OnSceneReady()
        {
            _userData = Path.Combine(Application.temporaryCachePath, "shards-settings-test-" + Guid.NewGuid().ToString("N"));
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

        private string SettingsFile => SettingsStore.PathIn(_userData);

        /// <summary>
        /// platform-support"设置持久化"/场景"设置保留":玩家调整音量和鼠标灵敏度后退出并重新启动游戏,
        /// 两项设置保持为调整后的值。
        /// </summary>
        [UnityTest]
        public IEnumerator VolumeAndMouseSensitivityAdjusted_ThenGameRestarted_BothKeepTheAdjustedValues()
        {
            yield return StartGame();
            Assert.That(_game.SettingsService.LoadStatus, Is.EqualTo(SettingsLoadStatus.Missing), "前提:第一次启动还没有设置文件。");
            Assert.That(_game.Settings.MasterVolume, Is.EqualTo(1f));
            Assert.That(_game.Settings.MouseSensitivity, Is.EqualTo(1f));

            // 像玩家那样在设置界面里拖两个滑杆。
            var screen = OpenSettings();
            screen.Root.Q<Slider>("master-volume").value = 0.35f;
            screen.Root.Q<Slider>("mouse-sensitivity").value = 2.2f;
            Assert.That(_game.Settings.MasterVolume, Is.EqualTo(0.35f).Within(1e-4f), "修改立即生效。");
            Assert.That(_game.Settings.MouseSensitivity, Is.EqualTo(2.2f).Within(1e-4f), "修改立即生效。");

            yield return RestartGame();

            Assert.That(_game.SettingsService.LoadStatus, Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(_game.Settings.MasterVolume, Is.EqualTo(0.35f).Within(1e-4f), "音量在重新启动后保留。");
            Assert.That(_game.Settings.MouseSensitivity, Is.EqualTo(2.2f).Within(1e-4f), "鼠标灵敏度在重新启动后保留。");
            Assert.That(_game.Settings.MusicVolume, Is.EqualTo(_game.Tuning.Settings.MusicVolumeDefault), "没动过的项还是默认值。");
        }

        /// <summary>任务 12.10:九项设置每一项都能存下来并在下次启动时恢复。</summary>
        [UnityTest]
        public IEnumerator EverySetting_SurvivesARestart()
        {
            yield return StartGame();
            var changed = new SettingsData
            {
                MasterVolume = 0.8f,
                MusicVolume = 0.15f,
                SfxVolume = 0.55f,
                CameraShake = 0.25f,
                DamageNumbers = false,
                MouseSensitivity = 0.6f,
                InvertY = true,
                DisplayMode = DisplayMode.Fullscreen,
                VSync = false,
                FlashStrength = 0.35f,
                PostProcessStrength = 0.5f,
                ColorVision = ColorVisionMode.Deuteranopia,
                HoldToToggle = true,
            };
            Assert.That(changed, Is.Not.EqualTo(_game.Settings.Snapshot()), "前提:每一项都与默认值不同。");
            _game.Settings.Apply(changed);

            yield return RestartGame();

            Assert.That(_game.Settings.Snapshot(), Is.EqualTo(changed));
            var json = JObject.Parse(File.ReadAllText(SettingsFile));
            Assert.That(json.Properties().Select(property => property.Name), Is.EquivalentTo(new[]
            {
                "version", "masterVolume", "musicVolume", "sfxVolume", "cameraShake", "damageNumbers",
                "mouseSensitivity", "invertY", "displayMode", "vsync",
                "flashStrength", "postProcessStrength", "colorVision", "holdToToggle",
            }), "设置文件是一个 JSON 对象,包含全部设置项。");
        }

        /// <summary>
        /// platform-support"设置持久化"/场景"设置文件损坏":设置文件内容无法解析时,游戏以默认设置启动,不崩溃。
        /// design.md D20:坏文件被默认设置覆盖。
        /// </summary>
        [UnityTest]
        public IEnumerator SettingsFileUnparsable_GameStartsWithDefaultSettings_AndReplacesTheBadFile()
        {
            File.WriteAllText(SettingsFile, "{ \"masterVolume\": 0.2, 这不是 JSON <<<");
            LogAssert.Expect(LogType.Warning, new Regex("设置文件.*不是合法的 JSON.*改用默认设置"));

            yield return StartGame();

            Assert.That(_game.StartupFailed, Is.False, "游戏正常启动。");
            Assert.That(_game.Flow.Current, Is.EqualTo(Shards.Game.Flow.FlowStateId.MainMenu), "流程照常进入主菜单。");
            Assert.That(_game.SettingsService.LoadStatus, Is.EqualTo(SettingsLoadStatus.Corrupt));
            Assert.That(_game.Settings.Snapshot(), Is.EqualTo(SettingsData.Defaults(_game.Tuning.Settings)), "全部设置是默认值。");

            var replaced = JObject.Parse(File.ReadAllText(SettingsFile));
            Assert.That((float)replaced["masterVolume"], Is.EqualTo(_game.Tuning.Settings.MasterVolumeDefault), "坏文件已被默认设置覆盖。");

            // 覆盖之后再启动一次就是正常读取了。
            yield return RestartGame();
            Assert.That(_game.SettingsService.LoadStatus, Is.EqualTo(SettingsLoadStatus.Loaded));
        }

        /// <summary>设置文件是合法的 JSON 但不是对象(例如一个数组)时,同样按损坏处理。</summary>
        [UnityTest]
        public IEnumerator SettingsFileNotAnObject_GameStartsWithDefaultSettings()
        {
            File.WriteAllText(SettingsFile, "[1, 2, 3]");
            LogAssert.Expect(LogType.Warning, new Regex("设置文件.*不是一个 JSON 对象"));

            yield return StartGame();

            Assert.That(_game.StartupFailed, Is.False);
            Assert.That(_game.SettingsService.LoadStatus, Is.EqualTo(SettingsLoadStatus.Corrupt));
            Assert.That(_game.Settings.Snapshot(), Is.EqualTo(SettingsData.Defaults(_game.Tuning.Settings)));
        }

        /// <summary>
        /// 设置文件能解析但个别项缺失、类型不对或超出范围:这些项用默认值或被收进范围,其余项照常读取,不算损坏。
        /// </summary>
        [UnityTest]
        public IEnumerator SettingsFileWithMissingOrInvalidEntries_UsesDefaultsForThoseEntriesOnly()
        {
            File.WriteAllText(SettingsFile,
                "{ \"masterVolume\": 0.5, \"musicVolume\": \"loud\", \"sfxVolume\": 7, \"mouseSensitivity\": -4, \"displayMode\": \"hologram\", \"invertY\": true }");

            yield return StartGame();

            var settings = _game.Settings;
            var defaults = _game.Tuning.Settings;
            Assert.That(_game.SettingsService.LoadStatus, Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(settings.MasterVolume, Is.EqualTo(0.5f));
            Assert.That(settings.InvertY, Is.True);
            Assert.That(settings.MusicVolume, Is.EqualTo(defaults.MusicVolumeDefault), "类型不对的项用默认值。");
            Assert.That(settings.SfxVolume, Is.EqualTo(1f), "超出范围的音量被收进 0 到 1。");
            Assert.That(settings.MouseSensitivity, Is.EqualTo(defaults.MouseSensitivityMin), "超出范围的灵敏度被收进范围。");
            Assert.That(settings.DisplayMode, Is.EqualTo(defaults.DisplayModeDefault), "认不出的显示模式用默认值。");
            Assert.That(settings.CameraShakeStrength, Is.EqualTo(defaults.CameraShakeDefault), "缺失的项用默认值。");
        }

        /// <summary>
        /// design.md D20:写入用"先写临时文件再替换"。存盘之后目录里只有完整的设置文件,没有留下临时文件;
        /// 上次崩溃留下的半截临时文件不影响读取,也会在下次存盘时被清掉。
        /// </summary>
        [UnityTest]
        public IEnumerator Saving_WritesATempFileThenReplaces_LeavingOnlyACompleteSettingsFile()
        {
            File.WriteAllText(SettingsFile + ".tmp", "{ \"masterVolume\": 0.");
            yield return StartGame();
            Assert.That(_game.SettingsService.LoadStatus, Is.EqualTo(SettingsLoadStatus.Missing), "半截的临时文件不会被当成设置文件。");

            _game.Settings.SfxVolume = 0.42f;
            Assert.That(_game.SettingsService.HasUnsavedChanges, Is.True);
            _game.SettingsService.Flush();

            Assert.That(Directory.GetFiles(_userData).Select(Path.GetFileName), Is.EquivalentTo(new[] { SettingsStore.FileName }));
            Assert.That((float)JObject.Parse(File.ReadAllText(SettingsFile))["sfxVolume"], Is.EqualTo(0.42f).Within(1e-4f));

            // 已有设置文件时再存一次:走"替换"这条路,文件仍然完整。
            _game.Settings.SfxVolume = 0.9f;
            _game.SettingsService.Flush();

            Assert.That(Directory.GetFiles(_userData).Select(Path.GetFileName), Is.EquivalentTo(new[] { SettingsStore.FileName }));
            Assert.That((float)JObject.Parse(File.ReadAllText(SettingsFile))["sfxVolume"], Is.EqualTo(0.9f).Within(1e-4f));
        }

        /// <summary>任务 12.10:改动之后不用等退出,过一小会儿就自己存盘(游戏暂停时也一样)。</summary>
        [UnityTest]
        public IEnumerator ChangedSetting_IsSavedShortlyAfterwards_EvenWhileTheGameIsPaused()
        {
            yield return StartGame();
            var pause = _game.TimeControl.RequestPause("test");

            _game.Settings.MusicVolume = 0.33f;
            Assert.That(File.Exists(SettingsFile), Is.False, "前提:改动的那一刻还没有写盘。");
            // 存盘延迟按真实时间计(不受时间缩放影响)。批处理模式下帧过得很快,所以按真实时间等,而不是按帧数。
            var deadline = Time.realtimeSinceStartup + _game.Tuning.Settings.SaveDelaySeconds + 5f;
            while (_game.SettingsService.HasUnsavedChanges && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(_game.TimeControl.IsPaused, Is.True, "前提:整个过程中游戏一直处于暂停。");
            pause.Release();
            Assert.That(_game.SettingsService.HasUnsavedChanges, Is.False, "暂停中改动也在稍后自动存盘。");
            Assert.That((float)JObject.Parse(File.ReadAllText(SettingsFile))["musicVolume"], Is.EqualTo(0.33f).Within(1e-4f));
        }

        /// <summary>
        /// platform-support"显示设置"/场景"切换显示模式":玩家把显示模式从全屏改为窗口,游戏立即切换为窗口显示,
        /// 下次启动时仍为窗口。
        /// </summary>
        /// <remarks>
        /// 批处理模式没有游戏窗口,窗口本身的变化观察不到;这里用记录调用的显示驱动确认"立即切换"的请求发出去了、
        /// 重新启动后套用的是窗口模式。真正改窗口的实现见下一个测试。
        /// </remarks>
        [UnityTest]
        public IEnumerator DisplayModeChangedFromFullscreenToWindowed_SwitchesImmediately_AndIsStillWindowedAfterRestart()
        {
            File.WriteAllText(SettingsFile, "{ \"displayMode\": \"fullscreen\" }");
            var display = new RecordingDisplayDriver();
            yield return StartGame(display);
            Assert.That(_game.Settings.DisplayMode, Is.EqualTo(DisplayMode.Fullscreen), "前提:当前是全屏。");
            Assert.That(display.Modes, Is.EqualTo(new[] { DisplayMode.Fullscreen }), "启动时套用存下来的显示模式。");

            // 像玩家那样在设置界面里点"窗口"。
            var screen = OpenSettings();
            yield return WaitFrames(2);
            yield return Click(screen.Root.Q<Button>("display-windowed"));

            Assert.That(_game.Settings.DisplayMode, Is.EqualTo(DisplayMode.Fullscreen), "试用期间磁盘设置不变。");
            Assert.That(display.Modes, Is.EqualTo(new[] { DisplayMode.Fullscreen, DisplayMode.Windowed }), "点下去的同时就请求切到窗口试用。");
            yield return WaitFrames(2);
            yield return Click(screen.Root.Q<Button>("display-preview-confirm"));
            Assert.That(_game.Settings.DisplayMode, Is.EqualTo(DisplayMode.Windowed), "确认后才提交窗口模式。");
            Assert.That(screen.Root.Q<Button>("display-windowed").ClassListContains(UiTheme.ButtonSelectedClass), Is.True);
            Assert.That(screen.Root.Q<Button>("display-fullscreen").ClassListContains(UiTheme.ButtonSelectedClass), Is.False);

            var afterRestart = new RecordingDisplayDriver();
            yield return RestartGame(afterRestart);

            Assert.That(_game.Settings.DisplayMode, Is.EqualTo(DisplayMode.Windowed), "下次启动时仍为窗口。");
            Assert.That(afterRestart.Modes, Is.EqualTo(new[] { DisplayMode.Windowed }), "启动时套用的是窗口模式。");
        }

        /// <summary>垂直同步:改动立即交给显示驱动,下次启动时保留。</summary>
        [UnityTest]
        public IEnumerator VSyncToggled_IsAppliedImmediately_AndKeptAfterRestart()
        {
            var display = new RecordingDisplayDriver();
            yield return StartGame(display);
            Assert.That(display.VSync, Is.EqualTo(new[] { true }), "启动时套用默认的垂直同步。");

            _game.Settings.VSync = false;
            Assert.That(display.VSync, Is.EqualTo(new[] { true, false }));
            Assert.That(display.Modes, Has.Count.EqualTo(1), "只改垂直同步不会重新设置显示模式。");

            var afterRestart = new RecordingDisplayDriver();
            yield return RestartGame(afterRestart);
            Assert.That(afterRestart.VSync, Is.EqualTo(new[] { false }));
        }

        /// <summary>
        /// 真正改窗口的显示驱动里批处理模式能观察到的部分:垂直同步确实改到了画质设置上,
        /// 三种显示模式映射到引擎的全屏方式,窗口尺寸在桌面放不下时缩小。
        /// 窗口是否真的切换(<c>Screen.SetResolution</c> 的效果)在没有游戏窗口的批处理模式里观察不到。
        /// </summary>
        [Test]
        public void UnityDisplayDriver_AppliesVSyncToQualitySettings_AndMapsDisplayModes()
        {
            var driver = new UnityDisplayDriver();
            var original = QualitySettings.vSyncCount;
            try
            {
                driver.SetVSync(false);
                Assert.That(QualitySettings.vSyncCount, Is.Zero);
                driver.SetVSync(true);
                Assert.That(QualitySettings.vSyncCount, Is.EqualTo(1));
            }
            finally
            {
                QualitySettings.vSyncCount = original;
            }

            Assert.That(UnityDisplayDriver.ToFullScreenMode(DisplayMode.Fullscreen), Is.EqualTo(FullScreenMode.ExclusiveFullScreen));
            Assert.That(UnityDisplayDriver.ToFullScreenMode(DisplayMode.Borderless), Is.EqualTo(FullScreenMode.FullScreenWindow));
            Assert.That(UnityDisplayDriver.ToFullScreenMode(DisplayMode.Windowed), Is.EqualTo(FullScreenMode.Windowed));

            Assert.That(UnityDisplayDriver.WindowedSize(1600, 900, new Vector2Int(2560, 1440)), Is.EqualTo(new Vector2Int(1600, 900)));
            var shrunk = UnityDisplayDriver.WindowedSize(1600, 900, new Vector2Int(1366, 768));
            Assert.That(shrunk.x, Is.LessThanOrEqualTo(1366 * 0.9f + 1f));
            Assert.That(shrunk.y, Is.LessThanOrEqualTo(768 * 0.9f + 1f));
            Assert.That(shrunk.x / (float)shrunk.y, Is.EqualTo(16f / 9f).Within(0.01f), "缩小时保持宽高比。");
        }

        /// <summary>
        /// 任务 12.10 与 platform-support"键鼠输入"(所有菜单可以用鼠标操作):用鼠标点设置界面上的开关、
        /// 多选一按钮和滑杆,设置立即改变;点"返回"收起界面。
        /// </summary>
        /// <remarks>
        /// 点击经由虚拟鼠标和输入系统送进面板(见 <see cref="ClickAt"/> 与 <see cref="UiInputPump"/>)。
        /// 批处理模式没有窗口,系统光标和窗口焦点观察不到。
        /// </remarks>
        [UnityTest]
        public IEnumerator SettingsScreen_IsOperableWithTheMouse_AndChangesApplyImmediately()
        {
            yield return StartGame();
            var settings = _game.Settings;
            var screen = OpenSettings();
            yield return WaitFrames(2);

            Assert.That(settings.DamageNumbersEnabled, Is.True, "前提:伤害数字默认开启。");
            yield return Click(screen.Root.Q<Toggle>("damage-numbers").Q(className: "unity-toggle__checkmark"));
            Assert.That(settings.DamageNumbersEnabled, Is.False, "点一下开关,伤害数字关闭。");

            yield return Click(screen.Root.Q<Toggle>("invert-y").Q(className: "unity-toggle__checkmark"));
            Assert.That(settings.InvertY, Is.True);

            yield return Click(screen.Root.Q<Button>("display-fullscreen"));
            Assert.That(settings.DisplayMode, Is.EqualTo(DisplayMode.Borderless), "点击全屏只开始试用,不改已确认的无边框模式。");
            yield return WaitFrames(2);
            yield return Click(screen.Root.Q<Button>("display-preview-confirm"));
            Assert.That(settings.DisplayMode, Is.EqualTo(DisplayMode.Fullscreen), "确认后才提交全屏模式。");

            // 点在滑杆轨道靠左四分之一处:镜头震动强度从 1 降到 0 与 0.5 之间。
            var shake = screen.Root.Q<Slider>("camera-shake");
            var track = shake.Q(className: "unity-base-slider__drag-container").worldBound;
            yield return ClickAt(new Vector2(track.xMin + track.width * 0.25f, track.center.y));
            Assert.That(settings.CameraShakeStrength, Is.InRange(0.1f, 0.4f), "点滑杆轨道,镜头震动强度跟着变。");
            Assert.That(screen.Root.Q<Label>("camera-shake-value").text,
                Is.EqualTo(Mathf.RoundToInt(settings.CameraShakeStrength * 100f) + "%"), "滑杆旁边的数值跟着更新。");

            yield return Click(screen.Root.Q<Button>("reset-defaults"));
            Assert.That(settings.Snapshot(), Is.EqualTo(SettingsData.Defaults(_game.Tuning.Settings)), "点恢复默认,全部回到默认值。");
            Assert.That(shake.value, Is.EqualTo(1f), "控件跟着回到默认值。");

            yield return Click(screen.Root.Q<Button>("back"));
            Assert.That(screen.IsOpen, Is.False, "点返回收起界面。");
            Assert.That(_game.Ui.IsModalOpen, Is.False);
        }

        /// <summary>
        /// 任务 12.10:设置界面提供全部九项设置,打开时显示当前值;界面上的文字全部来自文本表。
        /// combat-core"反馈强度可调":设置中提供镜头震动强度和伤害数字显示的开关或滑杆。
        /// </summary>
        [UnityTest]
        public IEnumerator SettingsScreen_OffersAllNineSettings_ShowsCurrentValues_AndAllTextIsLocalized()
        {
            yield return StartGame();
            var settings = _game.Settings;
            settings.MasterVolume = 0.4f;
            settings.MusicVolume = 0f;
            settings.CameraShakeStrength = 0f;
            settings.DamageNumbersEnabled = false;
            settings.MouseSensitivity = 1.5f;
            settings.DisplayMode = DisplayMode.Windowed;

            var screen = OpenSettings();
            yield return WaitFrames(2);
            var root = screen.Root;

            Assert.That(root.Q<Slider>("master-volume").value, Is.EqualTo(0.4f).Within(1e-4f));
            Assert.That(root.Q<Slider>("music-volume").value, Is.Zero);
            Assert.That(root.Q<Slider>("sfx-volume").value, Is.EqualTo(1f));
            Assert.That(root.Q<Slider>("camera-shake").value, Is.Zero);
            Assert.That(root.Q<Toggle>("damage-numbers").value, Is.False);
            Assert.That(root.Q<Slider>("mouse-sensitivity").value, Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(root.Q<Slider>("mouse-sensitivity").lowValue, Is.EqualTo(settings.Config.MouseSensitivityMin));
            Assert.That(root.Q<Slider>("mouse-sensitivity").highValue, Is.EqualTo(settings.Config.MouseSensitivityMax));
            Assert.That(root.Q<Toggle>("invert-y").value, Is.False);
            Assert.That(root.Q<Toggle>("vsync").value, Is.True);
            Assert.That(root.Q<Button>("display-windowed").ClassListContains(UiTheme.ButtonSelectedClass), Is.True);
            Assert.That(root.Q<Label>("master-volume-value").text, Is.EqualTo("40%"));
            Assert.That(root.Q<Label>("mouse-sensitivity-value").text, Is.EqualTo("1.50×"));

            var texts = root.Query<TextElement>().ToList().Where(element => !string.IsNullOrEmpty(element.text)).ToList();
            Assert.That(texts.Count, Is.GreaterThanOrEqualTo(20));
            foreach (var element in texts)
            {
                Assert.That(_game.Ui.Text.GetKey(element), Is.Not.Null, $"\"{element.text}\"({element.name})不是从文本表来的。");
                Assert.That(element.text, Does.Not.StartWith(UiText.KeyPrefix).And.Not.Contain("⟦"), "键都应该在文本表里。");
                Assert.That(element.resolvedStyle.fontSize, Is.GreaterThanOrEqualTo(UiTheme.MinimumFontSize));
            }

            Assert.That(root.Q<Label>("settings-title").text, Is.EqualTo("设置"));

            // 从外面改设置(例如别的界面),打开着的设置界面跟着更新。
            settings.SfxVolume = 0.25f;
            Assert.That(root.Q<Slider>("sfx-volume").value, Is.EqualTo(0.25f).Within(1e-4f));
            Assert.That(root.Q<Label>("sfx-volume-value").text, Is.EqualTo("25%"));
        }

        /// <summary>任务 12.10:设置界面按 Esc(界面动作表的"取消")收起,收起时把改动写盘。</summary>
        [UnityTest]
        public IEnumerator ReadingPreferencesScreen_ChangesScaleAndContrast_AndSavesOnClose()
        {
            yield return StartGame();
            var settings = OpenSettings();
            yield return WaitFrames(2);
            yield return Click(settings.Root.Q<Button>("accessibility"));
            var reading = _game.Ui.TopModal as ReadingPreferencesScreen;
            Assert.That(reading, Is.Not.Null, "可读性入口打开专属界面。");
            var title = reading.Root.Q<Label>("reading-title");
            var baseTitleSize = title.resolvedStyle.fontSize;
            Assert.That(baseTitleSize, Is.GreaterThanOrEqualTo(40f), "前提:界面标题按主题 40 像素渲染。");
            yield return Click(reading.Root.Q<Button>("text-scale-130"));
            yield return WaitFrames(2);
            Assert.That(_game.SettingsService.Reading.TextScale, Is.EqualTo(1.3f));
            Assert.That(title.resolvedStyle.fontSize, Is.EqualTo(baseTitleSize * 1.3f).Within(0.5f), "1.3 倍字号落实到渲染后的标题样式。");
            yield return Click(reading.Root.Q<Toggle>("high-contrast").Q(className: "unity-toggle__checkmark"));
            yield return WaitFrames(2);
            Assert.That(_game.SettingsService.Reading.HighContrast, Is.True);
            Assert.That(title.resolvedStyle.color, Is.EqualTo(Color.white), "高对比度把文字色实际覆盖为纯白。");
            yield return Click(reading.Root.Q<Button>("back"));
            yield return WaitFrames(2);
            Assert.That(reading.IsOpen, Is.False);
            Assert.That(settings.Root.Q<Label>("settings-title").resolvedStyle.fontSize, Is.EqualTo(baseTitleSize * 1.3f).Within(0.5f), "返回主设置页后仍保持放大。");
            yield return RestartGame();
            Assert.That(_game.SettingsService.Reading.TextScale, Is.EqualTo(1.3f));
            Assert.That(_game.SettingsService.Reading.HighContrast, Is.True);
            var reopenedSettings = OpenSettings();
            yield return WaitFrames(2);
            yield return null;
            var restartedTitle = reopenedSettings.Root.Q<Label>("settings-title");
            Assert.That(restartedTitle.resolvedStyle.fontSize, Is.EqualTo(baseTitleSize * 1.3f).Within(0.5f),
                "重启后无需进入无障碍页，设置界面已自动应用放大字号。");
            Assert.That(restartedTitle.resolvedStyle.color, Is.EqualTo(Color.white),
                "重启后无需进入无障碍页，设置界面已自动应用高对比度。");
            yield return Click(reopenedSettings.Root.Q<Button>("accessibility"));
            yield return WaitFrames(2);
            var reopened = _game.Ui.TopModal as ReadingPreferencesScreen;
            Assert.That(reopened, Is.Not.Null);
            Assert.That(reopened.Root.Q<Label>("reading-title").resolvedStyle.color, Is.EqualTo(Color.white), "重启后打开专属界面仍应用高对比度。");
            Assert.That(reopened.Root.Q<Label>("reading-title").resolvedStyle.fontSize, Is.GreaterThan(40f), "重启后打开专属界面仍应用放大字号。");
        }

        [UnityTest]
        public IEnumerator ReadingPreferencesScreen_Wp21AccessibilityOptions_ChangeImmediatelyAndPersist()
        {
            yield return StartGame();
            var settings = OpenSettings();
            yield return WaitFrames(2);
            yield return Click(settings.Root.Q<Button>("accessibility"));
            var reading = _game.Ui.TopModal as ReadingPreferencesScreen;
            Assert.That(reading, Is.Not.Null, "无障碍入口打开阅读与无障碍界面。");

            yield return Click(reading.Root.Q<Button>("color-vision-tritanopia"));
            yield return WaitFrames(2);
            Assert.That(_game.Settings.ColorVision, Is.EqualTo(ColorVisionMode.Tritanopia));
            Assert.That(ReadabilityPalette.ActiveMode, Is.EqualTo(ColorVisionMode.Tritanopia), "色觉方案立刻作用于全局可读性色表。");
            Assert.That(reading.Root.Q<Button>("color-vision-tritanopia").ClassListContains(UiTheme.ButtonSelectedClass), Is.True);

            reading.Root.Q<Slider>("flash-strength").value = 0.3f;
            reading.Root.Q<Slider>("post-process-strength").value = 0.25f;
            yield return WaitFrames(2);
            Assert.That(_game.Settings.FlashStrength, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(_game.Settings.PostProcessStrength, Is.EqualTo(0.25f).Within(1e-4f));
            Assert.That(reading.Root.Q<Label>("flash-strength-value").text, Is.EqualTo("30%"));
            Assert.That(reading.Root.Q<Label>("post-process-strength-value").text, Is.EqualTo("25%"));

            yield return Click(reading.Root.Q<Toggle>("hold-to-toggle").Q(className: "unity-toggle__checkmark"));
            yield return WaitFrames(2);
            Assert.That(_game.Settings.HoldToToggle, Is.True);

            yield return Click(reading.Root.Q<Button>("back"));
            yield return WaitFrames(2);
            yield return RestartGame();

            Assert.That(_game.Settings.ColorVision, Is.EqualTo(ColorVisionMode.Tritanopia), "色觉方案重启后保留。");
            Assert.That(_game.Settings.FlashStrength, Is.EqualTo(0.3f).Within(1e-4f), "闪烁强度重启后保留。");
            Assert.That(_game.Settings.PostProcessStrength, Is.EqualTo(0.25f).Within(1e-4f), "后处理强度重启后保留。");
            Assert.That(_game.Settings.HoldToToggle, Is.True, "按住切换重启后保留。");
            Assert.That(ReadabilityPalette.ActiveMode, Is.EqualTo(ColorVisionMode.Tritanopia), "重启后色觉方案自动生效。");
        }

        [UnityTest]
        public IEnumerator SettingsScreen_ClosesOnEscape_AndSavesOnClose()
        {
            yield return StartGame();
            var screen = OpenSettings();
            yield return null;
            screen.Root.Q<Slider>("music-volume").value = 0.1f;
            Assert.That(_game.SettingsService.HasUnsavedChanges, Is.True);

            yield return Tap(Keyboard.escapeKey);

            Assert.That(screen.IsOpen, Is.False);
            Assert.That(_game.SettingsService.HasUnsavedChanges, Is.False, "收起时立刻写盘。");
            Assert.That((float)JObject.Parse(File.ReadAllText(SettingsFile))["musicVolume"], Is.EqualTo(0.1f).Within(1e-4f));
        }

        /// <summary>键鼠可操作性的键盘部分：方向键/WASD 移动与调整、回车/空格确认，焦点有可见样式。</summary>
        [UnityTest]
        public IEnumerator SettingsScreen_IsOperableWithKeyboard_WithVisibleFocusAndImmediateChanges()
        {
            yield return StartGame();
            var settings = _game.Settings;
            settings.MasterVolume = 0.5f;
            settings.MusicVolume = 0.5f;
            settings.DamageNumbersEnabled = true;
            settings.MouseSensitivity = 1f;
            var screen = OpenSettings();
            yield return WaitFrames(3);

            var master = screen.Root.Q<Slider>("master-volume");
            var music = screen.Root.Q<Slider>("music-volume");
            var damage = screen.Root.Q<Toggle>("damage-numbers");
            var sensitivity = screen.Root.Q<Slider>("mouse-sensitivity");
            AssertFocused(master, "打开后焦点落在第一个控件上，并有可见边框。");
            AssertNotFocused(music, "未聚焦控件不显示焦点高亮。");

            yield return KeyTap(Keyboard.rightArrowKey);
            Assert.That(settings.MasterVolume, Is.EqualTo(0.55f).Within(1e-4f), "方向键右键调大当前滑杆，并立即生效。");
            Assert.That(screen.Root.Q<Label>("master-volume-value").text, Is.EqualTo("55%"));

            yield return KeyTap(Keyboard.downArrowKey);
            AssertFocused(music, "下方向键把焦点移到下一行控件。");
            AssertNotFocused(master, "离开的控件恢复原来的边框样式。");
            Assert.That(master.resolvedStyle.borderTopWidth, Is.LessThan(music.resolvedStyle.borderTopWidth), "焦点边框比原样式更醒目。");

            yield return KeyTap(Keyboard.rightArrowKey);
            Assert.That(settings.MusicVolume, Is.EqualTo(0.55f).Within(1e-4f));
            yield return KeyTap(Keyboard.downArrowKey);
            yield return KeyTap(Keyboard.downArrowKey);
            yield return KeyTap(Keyboard.downArrowKey);
            AssertFocused(damage, "连续向下移到伤害数字开关。");
            Assert.That(settings.DamageNumbersEnabled, Is.True, "前提:伤害数字原本开启。");
            yield return KeyTap(Keyboard.enterKey);
            Assert.That(settings.DamageNumbersEnabled, Is.False, "回车确认把开关切到关闭。");
            yield return KeyTap(Keyboard.spaceKey);
            Assert.That(settings.DamageNumbersEnabled, Is.True, "空格同样可以确认开关。");

            yield return KeyTap(Keyboard.sKey);
            AssertFocused(sensitivity, "WASD 的 S 与方向键一样向下移动。");
            yield return KeyTap(Keyboard.dKey);
            Assert.That(settings.MouseSensitivity, Is.GreaterThan(1f), "WASD 的 D 调大鼠标灵敏度滑杆。");

            yield return KeyTap(Keyboard.escapeKey);
            Assert.That(screen.IsOpen, Is.False, "Esc 仍然收起设置界面。");
        }

        /// <summary>手柄可操作性：摇杆与十字键移动/调整、A 确认、B 逐层返回，并核对焦点在阅读子界面间保持。</summary>
        [UnityTest]
        public IEnumerator SettingsAndReading_AreOperableWithGamepadDpadStickAndButtons()
        {
            yield return StartGame();
            var pad = InputSystem.AddDevice<Gamepad>();
            var settings = _game.Settings;
            settings.MusicVolume = 0.5f;
            var screen = OpenSettings();
            yield return WaitFrames(3);

            var master = screen.Root.Q<Slider>("master-volume");
            var music = screen.Root.Q<Slider>("music-volume");
            AssertFocused(master, "打开后焦点落在第一个控件上。");
            yield return PushStick(pad, new Vector2(0f, -1f));
            AssertFocused(music, "左摇杆向下移动焦点。");
            yield return GamepadTap(pad, GamepadButton.DpadRight);
            Assert.That(settings.MusicVolume, Is.EqualTo(0.55f).Within(1e-4f), "十字键右键调大滑杆。");

            for (var i = 0; i < 6; i++) yield return GamepadTap(pad, GamepadButton.DpadDown);
            var accessibility = screen.Root.Q<Button>("accessibility");
            AssertFocused(accessibility, "焦点移到阅读与无障碍入口。");
            yield return GamepadTap(pad, GamepadButton.South);
            yield return WaitFrames(2);
            var reading = _game.Ui.TopModal as ReadingPreferencesScreen;
            Assert.That(reading, Is.Not.Null, "手柄 A 确认打开阅读与无障碍界面。");

            var scale100 = reading.Root.Q<Button>("text-scale-100");
            var scale115 = reading.Root.Q<Button>("text-scale-115");
            var contrast = reading.Root.Q<Toggle>("high-contrast");
            var title = reading.Root.Q<Label>("reading-title");
            AssertFocused(scale100, "子界面打开后焦点在第一个控件上。");
            Assert.That(title.resolvedStyle.fontSize, Is.EqualTo(40f).Within(0.5f), "前提:界面标题按主题 40 像素渲染。");
            yield return GamepadTap(pad, GamepadButton.DpadRight);
            AssertFocused(scale115, "十字键右键在同一行按钮间移动焦点。");
            yield return GamepadTap(pad, GamepadButton.South);
            yield return WaitFrames(2);
            Assert.That(_game.SettingsService.Reading.TextScale, Is.EqualTo(1.15f), "手柄确认选择 1.15 倍字号。");
            Assert.That(title.resolvedStyle.fontSize, Is.GreaterThan(40f), "字号选择实际作用到渲染后的标题。");

            yield return GamepadTap(pad, GamepadButton.DpadDown);
            AssertFocused(contrast, "向下移到高对比度开关。");
            yield return GamepadTap(pad, GamepadButton.South);
            yield return WaitFrames(2);
            Assert.That(_game.SettingsService.Reading.HighContrast, Is.True, "手柄确认打开高对比度。");
            Assert.That(title.resolvedStyle.color, Is.EqualTo(Color.white), "高对比度把文字实际覆盖为白色。");

            yield return GamepadTap(pad, GamepadButton.East);
            yield return WaitFrames(2);
            Assert.That(reading.IsOpen, Is.False, "手柄 B 关闭当前阅读子界面。");
            Assert.That(screen.IsOpen, Is.True, "只关闭上层界面，设置页仍在。");
            AssertFocused(accessibility, "回到设置页后焦点还原在入口按钮上。");
            var settingsTitle = screen.Root.Q<Label>("settings-title");
            Assert.That(settingsTitle.resolvedStyle.fontSize, Is.GreaterThan(40f), "返回设置页后字号仍保持放大。");
            Assert.That(settingsTitle.resolvedStyle.color, Is.EqualTo(Color.white), "返回设置页后高对比度仍生效。");

            yield return GamepadTap(pad, GamepadButton.East);
            yield return WaitFrames(2);
            Assert.That(screen.IsOpen, Is.False, "手柄 B 在设置页再次按下会返回。");
            Assert.That(_game.Ui.IsModalOpen, Is.False);
            Assert.That(_game.SettingsService.HasUnsavedChanges, Is.False, "关闭时写盘。");
        }

        /// <summary>显示模式试用期间直接离开设置页：未确认的切换被撤回，已确认模式不变，重新打开仍可继续操作。</summary>
        [UnityTest]
        public IEnumerator LeavingSettingsDuringDisplayPreview_CancelsTrial_AndKeepsConfirmedMode()
        {
            yield return StartGame();
            var screen = OpenSettings();
            yield return WaitFrames(2);
            Assert.That(_game.Settings.DisplayMode, Is.EqualTo(DisplayMode.Borderless), "前提:已确认模式是无边框。");
            yield return Click(screen.Root.Q<Button>("display-fullscreen"));
            Assert.That(_game.SettingsService.PreviewMode, Is.EqualTo(DisplayMode.Fullscreen), "点击后进入全屏试用。");
            Assert.That(_game.Settings.DisplayMode, Is.EqualTo(DisplayMode.Borderless), "确认前不改已保存模式。");

            yield return Click(screen.Root.Q<Button>("back"));
            Assert.That(screen.IsOpen, Is.False);
            Assert.That(_game.SettingsService.PreviewMode, Is.Null, "离开设置页撤回未确认的显示模式。");
            Assert.That(_game.Settings.DisplayMode, Is.EqualTo(DisplayMode.Borderless), "已确认的无边框模式保持不变。");
            Assert.That(_game.SettingsService.DisplayFailed, Is.False, "主动撤回不算显示失败。");

            var reopened = OpenSettings();
            yield return WaitFrames(2);
            Assert.That(reopened.Root.Q<Button>("display-borderless").ClassListContains(UiTheme.ButtonSelectedClass), Is.True,
                "重新打开仍选中原来的无边框模式。");
            Assert.That(reopened.Root.Q<Button>("display-preview-confirm").enabledSelf, Is.False, "没有试用时确认按钮不可用。");
            yield return Click(reopened.Root.Q<Button>("back"));
            Assert.That(reopened.IsOpen, Is.False, "界面仍可正常返回。");
        }

        /// <summary>显示驱动拒绝切换时，界面给出回退提示，不进入待确认状态，已确认模式不变。</summary>
        [UnityTest]
        public IEnumerator FailedDisplaySwitch_ShowsFallbackNotice_AndDoesNotEnterPreview()
        {
            var display = new FailingDisplayDriver();
            yield return StartGame(display);
            var screen = OpenSettings();
            yield return WaitFrames(3);
            LogAssert.Expect(LogType.Warning, new Regex("显示模式切换失败"));
            yield return Click(screen.Root.Q<Button>("display-fullscreen"));
            yield return WaitFrames(3);

            Assert.That(screen.Root.Q<Label>("display-preview-status").text, Is.EqualTo("切换未生效，已恢复可用窗口。"),
                "显示切换失败时界面明确提示已回退。");
            Assert.That(_game.SettingsService.PreviewMode, Is.Null, "失败的试用不留在待确认状态。");
            Assert.That(_game.Settings.DisplayMode, Is.EqualTo(DisplayMode.Borderless), "已确认的无边框模式保持不变。");
            Assert.That(screen.Root.Q<Button>("display-preview-confirm").enabledSelf, Is.False);
            yield return Click(screen.Root.Q<Button>("back"));
            Assert.That(screen.IsOpen, Is.False, "界面仍可正常返回。");
        }

        /// <summary>未来版本的旧设置文件只读保留，界面明确警告，改动不会覆盖原件。</summary>
        [UnityTest]
        public IEnumerator FutureVersionSettingsFile_ShowsReadOnlyWarning_AndPreservesTheOriginalFile()
        {
            Directory.CreateDirectory(_userData);
            const string original = "{ \"version\": 99, \"masterVolume\": 0.2 }";
            File.WriteAllText(SettingsFile, original);
            LogAssert.Expect(LogType.Warning, new Regex("版本不兼容"));
            yield return StartGame();
            Assert.That(_game.SettingsService.LoadStatus, Is.EqualTo(SettingsLoadStatus.UnsupportedVersion));

            var screen = OpenSettings();
            yield return WaitFrames(3);
            var status = screen.Root.Q<Label>("settings-status");
            Assert.That(status.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "只读状态在界面上实际显示出来。");
            Assert.That(status.text, Is.EqualTo("设置文件不兼容或不可读，本次改动不会覆盖原件。"));
            yield return Click(screen.Root.Q<Button>("back"));
            Assert.That(screen.IsOpen, Is.False, "界面仍可正常返回。");
            Assert.That(File.ReadAllText(SettingsFile), Is.EqualTo(original), "不兼容的旧原件没有被覆盖。");
        }

        private static void AssertFocused(VisualElement element, string message)
        {
            Assert.That(element.resolvedStyle.borderTopWidth, Is.GreaterThan(0f), message + "（焦点边框实际渲染出来）");
            Assert.That(element.resolvedStyle.borderTopColor, Is.EqualTo(SettingsFocusNavigation.FocusColor), message + "（焦点高亮色实际渲染出来）");
        }

        private static void AssertNotFocused(VisualElement element, string message)
        {
            Assert.That(element.resolvedStyle.borderTopColor, Is.Not.EqualTo(SettingsFocusNavigation.FocusColor), message);
        }

        private IEnumerator GamepadTap(Gamepad pad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState(button));
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            yield return WaitFrames(2);
        }

        private IEnumerator PushStick(Gamepad pad, Vector2 stick)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = stick });
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            yield return WaitFrames(2);
        }

        private IEnumerator KeyTap(UnityEngine.InputSystem.Controls.ButtonControl key)
        {
            yield return Tap(key);
            yield return WaitFrames(2);
        }

        private IEnumerator StartGame(IDisplayDriver display = null)
        {
            var host = new GameObject("Bootstrap (settings test)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = _userData;
            _game.DisplayDriverOverride = display;
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
            AddIndependentSettingsKeys();
        }

        public void AddIndependentSettingsKeys()
        {
            var tablePath = Path.Combine(Application.streamingAssetsPath, "Data", "localization", "zh-Hans.json");
            var additionsPath = Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName, "2026-12-16-隙光-设置与无障碍", "i18n-zh-Hans-additions.json");
            var entries = new Dictionary<string, string>();
            foreach (var p in JObject.Parse(File.ReadAllText(tablePath)).Properties()) entries[p.Name] = (string)p.Value;
            // WP-21 的阅读与无障碍新键写在本工作包的附录里，与运行期 ContentLoader 一样并入。
            var wp21Appendix = Path.Combine(Application.streamingAssetsPath, "Data", "localization", "wp21.zh-Hans.json");
            if (File.Exists(wp21Appendix))
            {
                foreach (var p in JObject.Parse(File.ReadAllText(wp21Appendix)).Properties()) entries[p.Name] = (string)p.Value;
            }
            // 独立键尚未并入共享表时，从任务清单补齐；并入后以共享表为准，测试也不再依赖任务目录。
            if (File.Exists(additionsPath))
            {
                foreach (var p in JObject.Parse(File.ReadAllText(additionsPath)).Properties())
                {
                    if (!entries.ContainsKey(p.Name)) entries[p.Name] = (string)p.Value;
                }
            }
            _game.Ui.Text.Localizer.SetLanguage(new LocalizationTable(LocalizationTable.SimplifiedChinese, entries));
            _game.Ui.Text.Refresh();
        }

        private IEnumerator RestartGame(IDisplayDriver display = null)
        {
            UnityEngine.Object.Destroy(_game.gameObject);
            yield return null;
            yield return StartGame(display);
        }

        private SettingsScreen OpenSettings()
        {
            return _game.Ui.PushModal(new SettingsScreen(_game.Settings, _game.SettingsService));
        }

        /// <summary>把鼠标移到一个元素的中心,按下再松开左键。</summary>
        private IEnumerator Click(VisualElement element)
        {
            Assert.That(element, Is.Not.Null, "要点的元素不存在。");
            yield return ClickAt(element.worldBound.center);
        }

        /// <summary>
        /// 在面板坐标 <paramref name="panelPosition"/> 处点一下鼠标左键:移动、按下、松开,每一帧之后让面板处理输入
        /// (经由虚拟鼠标和输入系统,不是直接调用控件的回调)。
        /// </summary>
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

        /// <summary>面板坐标(左上角为原点)换成屏幕坐标(左下角为原点)。面板按屏幕高度缩放。</summary>
        private Vector2 PanelToScreen(Vector2 panelPosition)
        {
            var panelSize = _game.Ui.PanelSize;
            var scale = Screen.height / panelSize.y;
            return new Vector2(panelPosition.x * scale, Screen.height - panelPosition.y * scale);
        }

        private sealed class FailingDisplayDriver : IDisplayDriver, IDisplayModeStatus
        {
            public DisplayMode CurrentMode { get; private set; } = DisplayMode.Borderless;

            public void SetDisplayMode(DisplayMode mode, SettingsConfig config)
            {
                if (mode == DisplayMode.Fullscreen) throw new InvalidOperationException("driver refused");
                CurrentMode = mode;
            }

            public void SetVSync(bool enabled)
            {
            }
        }

        private sealed class RecordingDisplayDriver : IDisplayDriver
        {
            public List<DisplayMode> Modes { get; } = new List<DisplayMode>();

            public List<bool> VSync { get; } = new List<bool>();

            public void SetDisplayMode(DisplayMode mode, SettingsConfig config) => Modes.Add(mode);

            public void SetVSync(bool enabled) => VSync.Add(enabled);
        }
    }
}
