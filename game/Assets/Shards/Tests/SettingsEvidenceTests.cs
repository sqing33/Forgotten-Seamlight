using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Localization;
using Shards.Game.Boot;
using Shards.Game.Settings;
using Shards.Game.UI;
using Shards.Game.UI.Screens;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>用真实设置界面与图形设备留存设置、阅读无障碍与显示模式试用证据。</summary>
    public sealed class SettingsEvidenceTests : SimulatedInputTestBase
    {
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
            _userData = Path.Combine(Application.temporaryCachePath, "shards-settings-evidence-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_userData);
            UnityEngine.Object.Destroy(Bootstrap.gameObject);
            yield return null;
        }

        [TearDown]
        public void DeleteUserData()
        {
            if (_userData != null && Directory.Exists(_userData)) Directory.Delete(_userData, true);
        }

        [UnityTest]
        public IEnumerator Settings_ReadingAndDisplayPreview_ProduceReadableScreenshots()
        {
            RenderProbe.RequireGraphics();
            yield return StartGame(new Window());
            var settings = OpenSettings();
            yield return WaitFrames(3);
            AssertNoRawKeys(settings.Root);
            Assert.That(_game.Ui.IsModalOpen, Is.True);
            yield return CaptureTo("settings.png", path =>
            {
                Assert.That(File.ReadAllBytes(path).Length, Is.GreaterThan(20 * 1024));
            });

            yield return Click(settings.Root.Q<Button>("accessibility"));
            yield return WaitFrames(3);
            var reading = _game.Ui.TopModal as ReadingPreferencesScreen;
            Assert.That(reading, Is.Not.Null, "无障碍入口应打开专属阅读界面。");
            yield return Click(reading.Root.Q<Button>("text-scale-115"));
            yield return WaitFrames(2);
            Assert.That(_game.SettingsService.Reading.TextScale, Is.EqualTo(1.15f));
            AssertNoRawKeys(reading.Root);
            yield return CaptureTo("reading-preferences.png", path =>
            {
                Assert.That(File.ReadAllBytes(path).Length, Is.GreaterThan(20 * 1024));
            });
            yield return Click(reading.Root.Q<Button>("back"));
            yield return WaitFrames(2);

            yield return Click(settings.Root.Q<Button>("display-windowed"));
            yield return WaitFrames(3);
            Assert.That(_game.SettingsService.PreviewMode, Is.EqualTo(DisplayMode.Windowed));
            Assert.That(_game.SettingsService.CanConfirm, Is.True);
            Assert.That(settings.Root.Q<Button>("display-windowed").ClassListContains(UiTheme.ButtonSelectedClass), Is.True);
            Assert.That(settings.Root.Q<Label>("display-preview-status").text, Does.Not.Contain("⟦"));
            Assert.That(settings.Root.Q<Button>("display-preview-confirm").enabledSelf, Is.True);
            yield return CaptureTo("display-preview.png", path =>
            {
                Assert.That(File.ReadAllBytes(path).Length, Is.GreaterThan(20 * 1024));
            });

            yield return Click(settings.Root.Q<Button>("display-preview-cancel"));
            yield return WaitFrames(2);
            Assert.That(_game.SettingsService.PreviewMode, Is.Null);
            Assert.That(_game.Settings.DisplayMode, Is.EqualTo(DisplayMode.Borderless), "试用取消不应写入磁盘设置。");
            yield return Click(settings.Root.Q<Button>("back"));
            yield return WaitFrames(2);
            Assert.That(settings.IsOpen, Is.False);
        }

        private static void AssertNoRawKeys(VisualElement root)
        {
            var texts = root.Query<TextElement>().ToList().Where(e => !string.IsNullOrEmpty(e.text)).ToList();
            Assert.That(texts, Is.Not.Empty);
            foreach (var element in texts)
                Assert.That(element.text, Does.Not.Contain("⟦").And.Not.Contain("settings.").And.Not.Contain("ui.common."),
                    $"界面存在未替换的本地化键: {element.name} = {element.text}");
        }

        private void AddSharedLocalization()
        {
            string tablePath = Path.Combine(Application.streamingAssetsPath, "Data", "localization", "zh-Hans.json");
            var entries = new Dictionary<string, string>();
            foreach (var property in JObject.Parse(File.ReadAllText(tablePath)).Properties())
                entries[property.Name] = (string)property.Value;
            var wp21Appendix = Path.Combine(Application.streamingAssetsPath, "Data", "localization", "wp21.zh-Hans.json");
            if (File.Exists(wp21Appendix))
            {
                foreach (var property in JObject.Parse(File.ReadAllText(wp21Appendix)).Properties())
                    entries[property.Name] = (string)property.Value;
            }
            _game.Ui.Text.Localizer.SetLanguage(new LocalizationTable(LocalizationTable.SimplifiedChinese, entries));
            _game.Ui.Text.Refresh();
        }

        private IEnumerator StartGame(IDisplayDriver display = null)
        {
            var host = new GameObject("Bootstrap (settings evidence)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = _userData;
            _game.DisplayDriverOverride = display;
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
            AddSharedLocalization();
        }

        private SettingsScreen OpenSettings() =>
            _game.Ui.PushModal(new SettingsScreen(_game.Settings, _game.SettingsService));

        private IEnumerator Click(VisualElement element)
        {
            Assert.That(element, Is.Not.Null);
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = element;
            element.SendEvent(submit);
            yield return null;
        }

        private IEnumerator CaptureTo(string fileName, Action<string> onSaved = null)
        {
            const int width = 1920;
            const int height = 1080;
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..",
                "20261215-隙光-现行规格实现", "_work", "settings"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, fileName);
            RenderTexture target = RenderTexture.GetTemporary(
                new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            try
            {
                _game.Ui.BeginCapture(target);
                for (int i = 0; i < 5; i++)
                {
                    Camera camera = _game.MainCamera;
                    Assert.That(camera, Is.Not.Null, "主菜单应有可渲染相机。");
                    camera.aspect = width / (float)height;
                    try
                    {
                        var request = new RenderPipeline.StandardRequest { destination = target };
                        Assert.That(RenderPipeline.SupportsRenderRequest(camera, request), Is.True);
                        RenderPipeline.SubmitRenderRequest(camera, request);
                    }
                    finally
                    {
                        camera.ResetAspect();
                    }
                    yield return null;
                }

                RenderTexture previous = RenderTexture.active;
                Texture2D image = null;
                try
                {
                    RenderTexture.active = target;
                    image = new Texture2D(width, height, TextureFormat.RGBA32, false);
                    image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    image.Apply();
                    File.WriteAllBytes(path, image.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.active = previous;
                    if (image != null) UnityEngine.Object.Destroy(image);
                }
            }
            finally
            {
                _game.Ui.EndCapture();
                RenderTexture.ReleaseTemporary(target);
            }
            Assert.That(File.Exists(path), Is.True, path);
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(1024), path);
            onSaved?.Invoke(path);
        }
    }
}
