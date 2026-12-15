using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shards.Game.Settings;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Shards.Tests
{
    public sealed class DisplayPreviewTests
    {
        private sealed class Window : IDisplayDriver, IDisplayModeStatus
        {
            public DisplayMode CurrentMode { get; set; } = DisplayMode.Borderless;
            public bool Refuse;
            public DisplayMode? Throws;
            public void SetVSync(bool enabled) { }
            public void SetDisplayMode(DisplayMode mode, SettingsConfig config)
            {
                if (Throws == mode) throw new InvalidOperationException("unavailable");
                if (!Refuse) CurrentMode = mode;
            }
        }

        private string _directory;
        private Window _window;
        private SettingsService _service;
        private GameSettings _settings;

        [SetUp]
        public void Start()
        {
            _directory = Path.Combine(Application.temporaryCachePath, "shards-display-preview-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _window = new Window();
            Create();
        }

        private void Create()
        {
            _settings = new GameSettings(new SettingsConfig());
            _service = SettingsService.Create(null, _settings, _directory, _window, true);
        }

        [UnityTearDown]
        public IEnumerator End()
        {
            Object.Destroy(_service.gameObject);
            yield return null;
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [UnityTest]
        public IEnumerator TrialNeverLeaksToDisk_ConfirmedChoiceAndReadingSurviveServiceRestart()
        {
            Assert.That(_window.CurrentMode, Is.EqualTo(DisplayMode.Borderless));
            _service.PreviewDisplayMode(DisplayMode.Windowed);
            Assert.That(_window.CurrentMode, Is.EqualTo(DisplayMode.Windowed));
            _settings.MasterVolume = 0.2f;
            _service.Reading.TextScale = 1.3f;
            _service.Flush();
            var disk = new GameSettings(new SettingsConfig());
            Assert.That(_service.Store.Load(disk), Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(disk.MasterVolume, Is.EqualTo(0.2f));
            Assert.That(disk.DisplayMode, Is.EqualTo(DisplayMode.Borderless));
            Assert.That(_service.ConfirmPreview(), Is.True);
            Object.Destroy(_service.gameObject);
            yield return null;
            _window = new Window();
            Create();
            Assert.That(_window.CurrentMode, Is.EqualTo(DisplayMode.Windowed));
            Assert.That(_service.Reading.TextScale, Is.EqualTo(1.3f));
            _service.PreviewDisplayMode(DisplayMode.Fullscreen);
            Object.Destroy(_service.gameObject);
            yield return null;
            Assert.That(_window.CurrentMode, Is.EqualTo(DisplayMode.Windowed));
            Create();
            Assert.That(_settings.DisplayMode, Is.EqualTo(DisplayMode.Windowed));
        }

        [UnityTest]
        public IEnumerator TimeoutUsesWallClock_EvenWhenPaused()
        {
            var scale = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                _service.PreviewDisplayMode(DisplayMode.Fullscreen);
                Assert.That(_window.CurrentMode, Is.EqualTo(DisplayMode.Fullscreen));
                Assert.That(_service.RemainingSeconds, Is.GreaterThan(0));
                yield return new WaitForSecondsRealtime(SettingsService.PreviewSeconds + 0.25f);
                Assert.That(_service.PreviewMode, Is.Null);
                Assert.That(_window.CurrentMode, Is.EqualTo(DisplayMode.Borderless));
                Assert.That(_service.ConfirmPreview(), Is.False);
            }
            finally { Time.timeScale = scale; }
        }

        [UnityTest]
        public IEnumerator UnappliedModeCannotBeConfirmed_AndFailedRollbackUsesSafeWindow()
        {
            _window.Refuse = true;
            _service.PreviewDisplayMode(DisplayMode.Fullscreen);
            Assert.That(_service.PreviewMode, Is.Not.Null);
            Assert.That(_service.ConfirmPreview(), Is.False);
            yield return new WaitForSecondsRealtime(3.25f);
            Assert.That(_service.PreviewMode, Is.Null);
            Assert.That(_service.DisplayFailed, Is.True);
            _window.Refuse = false;
            _window.Throws = DisplayMode.Fullscreen;
            LogAssert.Expect(LogType.Warning, new Regex("显示模式切换失败"));
            _service.PreviewDisplayMode(DisplayMode.Fullscreen);
            Assert.That(_service.PreviewMode, Is.Null);
            Assert.That(_window.CurrentMode, Is.EqualTo(DisplayMode.Borderless));
            _window.Throws = null;
            _service.PreviewDisplayMode(DisplayMode.Fullscreen);
            Assert.That(_window.CurrentMode, Is.EqualTo(DisplayMode.Fullscreen));
            _window.Throws = DisplayMode.Borderless;
            LogAssert.Expect(LogType.Warning, new Regex("显示模式切换失败"));
            _service.SendMessage("OnApplicationFocus", false);
            Assert.That(_window.CurrentMode, Is.EqualTo(DisplayMode.Windowed));
            Assert.That(_service.PreviewMode, Is.Null);
        }

        [UnityTest]
        public IEnumerator WriteFailureIsReported_AndTheNextChangeCanRetry()
        {
            _settings.MasterVolume = 0.4f;
            _service.Flush();
            using (File.Open(_service.Store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                _settings.MasterVolume = 0.2f;
                LogAssert.Expect(LogType.Warning, new Regex("写入失败"));
                _service.Flush();
                Assert.That(_service.SaveFailed, Is.True);
            }
            _service.Flush();
            Assert.That(_service.SaveFailed, Is.False);
            Object.Destroy(_service.gameObject);
            yield return null;
            Create();
            Assert.That(_settings.MasterVolume, Is.EqualTo(0.2f));
        }
    }
}
