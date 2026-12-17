using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Boot;
using Shards.Game.Settings;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 彩色玻璃路线的真实旅程换房:种子 3 的样局开启 -shardsGlassRoute 后,由 JourneyPilot 走真实菜单与操作
    /// 到第 10 房(glass.ots.combat.rose-nave),按 ×5 放大构建、进入,清房后经出口换到下一间房。
    /// 继承 SimulatedInputTestBase,不预建测试场景,也不改 GlassRoomsEnabled 的默认关闭值。
    /// </summary>
    public sealed class StainedGlassJourneyTests : SimulatedInputTestBase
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
            _userData = Path.Combine(Application.temporaryCachePath, "shards-glass-journey-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_userData);
            UnityEngine.Object.Destroy(Bootstrap.gameObject);
            yield return null;
        }

        [TearDown]
        public void Cleanup()
        {
            _game = null;
            try
            {
                if (_userData != null && Directory.Exists(_userData)) Directory.Delete(_userData, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [UnityTest, Timeout(420000)]
        public IEnumerator RealJourney_GlassRoute_RoseNave_ClearsAndSwitchesRoom()
        {
            Directory.CreateDirectory(_userData);
            var host = new GameObject("Bootstrap (glass journey test)");
            host.SetActive(false);
            _game = host.AddComponent<GameBootstrap>();
            _game.UserDataDirectoryOverride = _userData;
            _game.DisplayDriverOverride = new Window();
            host.SetActive(true);
            yield return null;
            Assert.That(_game.StartupFailed, Is.False, _game.StartupError);
            yield return null;

            _game.ConfigureReplay(new[]
            {
                "-shardsSeed", "3", "-shardsPilot", "crossing", "-shardsPilotDir", "unused",
                "-shardsGod", "-shardsGlassRoute", "-shardsDoors", "0,0,0,0,0,0,0,0,0,0,1", "-shardsTimeout", "3600",
            });
            var pilot = _game.GetComponent<JourneyPilot>();
            Assert.That(pilot, Is.Not.Null, "未创建回放驾驶器。");

            var frames = 0;
            while (frames++ < 150000 && !pilot.Finished
                && !(_game.Journey.Run != null && _game.Journey.Run.CurrentRoom.RoomIndex == 10 && _game.Journey.InControl))
            {
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, "Pilot 提前结束: " + pilot.Diagnostic);
            var run = _game.Journey.Run;
            Assert.That(run != null && run.CurrentRoom.RoomIndex == 10 && _game.Journey.InControl, Is.True,
                "未到达玻璃房。 " + pilot.Diagnostic);
            Assert.That(run.CurrentRoom.WorldId, Is.EqualTo("world.stainedglass"));
            Assert.That(run.CurrentRoom.TemplateId, Is.EqualTo("glass.ots.combat.rose-nave"));
            Assert.That(_game.Journey.Room, Is.Not.Null);
            Assert.That(_game.Journey.Room.TemplateId, Is.EqualTo("glass.ots.combat.rose-nave"));
            Assert.That(_game.Journey.Room.ScaleFactor, Is.EqualTo(5f), "真实旅程中的彩窗房应按 ×5 放大");
            Assert.That(_game.Journey.Room.Bounds.size.x, Is.EqualTo(34f * 5f).Within(0.1f));
            Assert.That(_game.Journey.Room.Bounds.size.z, Is.EqualTo(28f * 5f).Within(0.1f));
            Assert.That(_game.Journey.WorldRuleBanner(run.CurrentRoom),
                Is.EqualTo(_game.Localizer.Get("world.stainedglass.rule.name") + "\n" + _game.Localizer.Get("crossing.glass")));
            Assert.That(UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Any(t => t.name == "Stained Glass Scenery"), "玻璃布景未挂载。");

            // 继续让驾驶器清房并经出口换房:等待进入下一间房。
            var cleared = false;
            while (frames++ < 360000 && !pilot.Finished
                && !(run.RoomsReached >= 1 && run.CurrentRoom.RoomIndex > 10 && _game.Journey.InControl))
            {
                if (!cleared && run.Phase == Shards.Core.Run.RunPhase.RoomCleared) cleared = true;
                yield return null;
                UiInputPump.Pump();
            }

            Assert.That(pilot.Finished, Is.False, "清房/换房超时: " + pilot.Diagnostic);
            Assert.That(cleared, Is.True, "清房状态未到达");
            Assert.That(run.CurrentRoom.RoomIndex, Is.GreaterThan(10), "清房后应能通过出口换到下一间房");
            Assert.That(_game.Journey.InControl, Is.True, "换房后应重新取得操控");
            Assert.That(_game.Journey.Room, Is.Not.Null);
            Assert.That(_game.Journey.Room.TemplateId, Is.Not.EqualTo("glass.ots.combat.rose-nave"), "换房后应进入另一张房间模板");
            Assert.That(_game.Journey.Room.ScaleFactor, Is.EqualTo(5f), "换到的下一间房同样按 ×5 放大");
            Debug.Log($"[Shards][Glass] journey switched rose-nave -> {_game.Journey.Room.TemplateId} world={run.CurrentRoom.WorldId} index={run.CurrentRoom.RoomIndex} scale={_game.Journey.Room.ScaleFactor}");
        }
    }

}
