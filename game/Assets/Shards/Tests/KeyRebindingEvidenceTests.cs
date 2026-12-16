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
    /// <summary>用真实键位设置界面与图形设备留存证据:默认列表、等待按键、冲突提示、替换之后。</summary>
    public sealed class KeyRebindingEvidenceTests : SimulatedInputTestBase
    {
        private string _userData;
        private GameBootstrap _game;

        protected override IEnumerator OnSceneReady()
        {
            _userData = Path.Combine(Application.temporaryCachePath, "shards-rebind-evidence-" + Guid.NewGuid().ToString("N"));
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
        public IEnumerator KeyBindingScreen_DefaultListeningConflictAndReplaced_ProduceReadableScreenshots()
        {
            RenderProbe.RequireGraphics();
            yield return StartGame();
            var settings = _game.Ui.PushModal(new SettingsScreen(_game.Settings, _game.SettingsService));
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = _game.Ui.TopModal as KeyBindingsScreen;
            Assert.That(screen, Is.Not.Null, "键位设置界面没有打开。");
            yield return WaitFrames(3);
            AssertNoRawKeys(screen.Root);
            AssertPanelFits(screen);
            Assert.That(screen.Root.Q<Button>("rebind-key-Gameplay-Reload").text, Is.EqualTo("T"));
            yield return CaptureTo("rebind-default.png");

            yield return Click(screen.Root.Q<Button>("rebind-key-Gameplay-Reload"));
            yield return WaitFrames(2);
            Assert.That(screen.Listening, Is.Not.Null);
            Assert.That(screen.Root.Q<Label>("rebind-status").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            yield return CaptureTo("rebind-listening.png");

            yield return Tap(Keyboard.leftShiftKey);
            yield return WaitListeningEnds(screen);
            yield return WaitFrames(2);
            Assert.That(screen.PendingConflict, Is.Not.Null);
            Assert.That(screen.Root.Q<VisualElement>("rebind-conflict").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            AssertNoRawKeys(screen.Root);
            AssertPanelFits(screen);
            yield return CaptureTo("rebind-conflict.png");

            yield return Click(screen.Root.Q<Button>("rebind-conflict-replace"));
            yield return WaitFrames(2);
            Assert.That(screen.Root.Q<Button>("rebind-key-Gameplay-Reload").text, Is.EqualTo("左 Shift"), "按的是左 Shift,换弹就只认左 Shift。");
            Assert.That(screen.Root.Q<Button>("rebind-key-Gameplay-Dodge").text, Is.EqualTo("T"));
            Assert.That(screen.Root.Q<VisualElement>("rebind-conflict").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            yield return CaptureTo("rebind-replaced.png");

            // 最大字号(1.3 倍)下界面仍然完整显示在画面内。
            _game.SettingsService.Reading.TextScale = 1.3f;
            ReadingPresentation.Install(_game.Ui, _game.SettingsService.Reading);
            yield return WaitFrames(3);
            AssertPanelFits(screen);
            AssertNoRawKeys(screen.Root);
            yield return CaptureTo("rebind-text-scale-130.png");
        }

        /// <summary>交互式改键匹配到按键后还会按真实时间再等一小会儿,等它结束。</summary>
        private static IEnumerator WaitListeningEnds(KeyBindingsScreen screen)
        {
            var deadline = Time.realtimeSinceStartup + 5f;
            while (screen.Listening != null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(screen.Listening, Is.Null, "按下按键后改键没有结束。");
        }

        private void AssertPanelFits(KeyBindingsScreen screen)
        {
            var panel = screen.Root.Q<VisualElement>("rebind-panel").worldBound;
            var size = _game.Ui.PanelSize;
            Assert.That(panel.yMin, Is.GreaterThanOrEqualTo(0f), "面板没有超出画面上沿。");
            Assert.That(panel.yMax, Is.LessThanOrEqualTo(size.y), "面板没有超出画面下沿。");
            Assert.That(panel.xMin, Is.GreaterThanOrEqualTo(0f), "面板没有超出画面左沿。");
            Assert.That(panel.xMax, Is.LessThanOrEqualTo(size.x), "面板没有超出画面右沿。");
        }

        private static void AssertNoRawKeys(VisualElement root)
        {
            var texts = root.Query<TextElement>().ToList().Where(e => !string.IsNullOrEmpty(e.text)).ToList();
            Assert.That(texts, Is.Not.Empty);
            foreach (var element in texts)
                Assert.That(element.text, Does.Not.Contain("⟦").And.Not.Contain("settings.rebind.").And.Not.Contain("input.key."),
                    $"界面存在未替换的本地化键: {element.name} = {element.text}");
        }

        private IEnumerator StartGame()
        {
            var host = new GameObject("Bootstrap (rebind evidence)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = _userData;
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);

            // 键位界面的新键尚未并入共享文本表时,从任务目录补齐;并入后以共享表为准。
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
                "2026-12-17-隙光-键鼠重绑", "evidence"));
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
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(20 * 1024), path);
            onSaved?.Invoke(path);
        }
    }
}
