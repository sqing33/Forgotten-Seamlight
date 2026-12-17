using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Game.Input;
using Shards.Game.UI;
using Shards.Game.UI.Screens;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.1 的键鼠部分:一局进行中在设置里改键,战斗 HUD 上的交互提示与武器栏位键名跟着换,新键真的能交互。
    /// </summary>
    public sealed class KeyRebindingHudTests : GameplayTestBase
    {
        private RunState _run;
        private FieldHud _hud;
        private VisualElement Root => Bootstrap.Ui.Root;

        protected override IEnumerator OnSceneReady()
        {
            yield return base.OnSceneReady();
            AddRebindLocalization();
            // 站在第一件可交互物正前方一米处,面朝它。
            var item = Arena.Interactables[0];
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder, item.InteractionPoint + Vector3.back * 1f);
            _run = RunState.Start(Combat.Content, 71UL, Player.Build);
            _hud = new FieldHud(Bootstrap);
            Refresh();
            yield return null;
        }

        [TearDown]
        public void CloseHud() => _hud?.Dispose();

        private void Refresh() => _hud.Refresh(_run, Vector3.right, Vector3.back, 0f);

        private Label PromptKey() => Root.Q("hud-prompt").Q<Label>(className: "fh-key");

        private Label SlotKey(int slot) => Root.Q("hud-weapon-" + slot).Q<Label>(className: "fh-key");

        [UnityTest]
        public IEnumerator InteractAndWeaponSlotReboundInSettings_HudPromptAndSlotKeyFollow_AndTheNewKeyInteracts()
        {
            var item = Arena.Interactables[0];
            Assert.That(Player.Interactor.Current, Is.SameAs(item), "前提:可交互物在范围内并且被选中。");
            Assert.That(PromptKey().text, Is.EqualTo("F"), "前提:HUD 交互提示显示默认键 F。");
            Assert.That(Player.Interactor.CurrentPrompt.Value.KeyName, Is.EqualTo("F"));
            Assert.That(SlotKey(0).text, Is.EqualTo("1"), "前提:第一个武器栏位显示默认键 1。");

            // 打开设置(叠在战斗之上,输入切到界面动作表),进键位设置改两个键。
            var settings = Bootstrap.Ui.PushModal(new SettingsScreen(Bootstrap.Settings, Bootstrap.SettingsService));
            yield return Click(settings.Root.Q<Button>("rebind"));
            var screen = Bootstrap.Ui.TopModal as KeyBindingsScreen;
            Assert.That(screen, Is.Not.Null, "键位设置界面没有打开。");
            yield return Click(screen.Root.Q<Button>("rebind-key-Gameplay-Interact"));
            yield return Tap(Keyboard.hKey);
            yield return WaitListeningEnds(screen);
            yield return Click(screen.Root.Q<Button>("rebind-key-Gameplay-WeaponSlot1"));
            yield return Tap(Keyboard.digit5Key);
            yield return WaitListeningEnds(screen);
            Assert.That(screen.Root.Q<Button>("rebind-key-Gameplay-Interact").text, Is.EqualTo("H"));
            Assert.That(screen.Root.Q<Button>("rebind-key-Gameplay-WeaponSlot1").text, Is.EqualTo("5"));
            yield return Click(screen.Root.Q<Button>("back"));
            yield return Click(settings.Root.Q<Button>("back"));
            Assert.That(Bootstrap.Ui.IsModalOpen, Is.False);
            Assert.That(GameInput.Mode, Is.EqualTo(InputMode.Gameplay), "收起后回到战斗输入。");

            // 同一个交互目标、没有重新进入范围:HUD 上的提示与栏位键名已经是新键。
            Assert.That(Player.Interactor.Current, Is.SameAs(item));
            Assert.That(PromptKey().text, Is.EqualTo("H"), "HUD 交互提示换成新键。");
            Assert.That(Player.Interactor.CurrentPrompt.Value.KeyName, Is.EqualTo("H"), "交互提示数据里的按键名换成新键。");
            Assert.That(SlotKey(0).text, Is.EqualTo("5"), "武器栏位的键名换成新键。");

            yield return Tap(Keyboard.fKey);
            Assert.That(item.InteractCount, Is.Zero, "旧键 F 不再交互。");
            yield return Tap(Keyboard.hKey);
            Assert.That(item.InteractCount, Is.EqualTo(1), "新键 H 与当前目标互动。");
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

            Bootstrap.Ui.Text.Localizer.SetLanguage(new LocalizationTable(LocalizationTable.SimplifiedChinese, entries));
            Bootstrap.Ui.Text.Refresh();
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

        private IEnumerator Click(VisualElement element)
        {
            Assert.That(element, Is.Not.Null, "要点的元素不存在。");
            // 刚打开的界面还没排版,元素的位置要等布局算完才有效。
            yield return WaitFrames(2);
            var center = element.worldBound.center * (Screen.height / Bootstrap.Ui.PanelSize.y);
            Set(Mouse.position, new Vector2(center.x, Screen.height - center.y));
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
    }
}
