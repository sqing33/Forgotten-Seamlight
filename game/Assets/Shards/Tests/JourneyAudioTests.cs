using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Game.Audio;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Rooms;
using Shards.Game.UI.Screens;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>任务 13.2:检查实际音源收到的资源,不依赖批处理机器是否有音频设备。</summary>
    public sealed class JourneyAudioTests : WeaponCombatTestBase
    {
        [UnityTest]
        public IEnumerator DamageAndSkills_OnlySuccessfulActionsRequestSounds()
        {
            yield return SpawnArmed("weapon.iron_blade");
            using var audio = new JourneyAudio(Bootstrap);
            var enemy = CreateEnemyUnit();
            Assert.That(Strike(Player.Unit, enemy, 10f).Outcome, Is.EqualTo(HitOutcome.Damaged));
            AssertRequests("Sfx", "chop");
            Assert.That(Strike(enemy, Player.Unit, 10f).Outcome, Is.EqualTo(HitOutcome.Damaged));
            AssertRequests("Sfx", "chop", "impactMetal_004");
            Assert.That(Strike(enemy, Player.Unit, 10f).Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            AssertRequests("Sfx", "chop", "impactMetal_004");

            Assert.That(Combat.Content.Skills.TryGet("skill.shockwave", out var shockwave), Is.True);
            Assert.That(Player.Build.Acquire(shockwave).Status, Is.EqualTo(AcquireStatus.Acquired));
            Assert.That(Player.Build.Skills.TryUse(0), Is.True);
            Assert.That(Player.Build.Skills.TryUse(0), Is.False, "冷却中的技能不发声。");
            AssertRequests("Sfx", "chop", "impactMetal_004", "knifeSlice2");
            Assert.That(Player.Build.Weapons.TryUseSkill(), Is.True);
            AssertRequests("Sfx", "chop", "impactMetal_004", "knifeSlice2", "knifeSlice2");
        }

        [Test]
        public void Journey_MusicClearWindAndEnemyCues_UseSeparateClipsAndPools()
        {
            using var audio = new JourneyAudio(Bootstrap);
            var music = Bootstrap.Audio.MusicSource;
            Assert.That(music.clip.name, Is.EqualTo("determined_pursuit_loop"));
            Assert.That(music.clip.length, Is.EqualTo(108f).Within(0.1f));
            Assert.That(music.loop, Is.True);

            Combat.Bus.Publish(new RoomClearedEvent());
            AssertRequests("Sfx", "confirmation_002");
            using var room = Bootstrap.RoomTemplates.Find(RoomTestSupport.SampleTemplateId)
                .Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
            using var wind = new PastoralWind(Bootstrap, room, 127169UL);
            wind.Warning += audio.WindWarning;
            wind.Tick(7f);
            AssertRequests("Sfx", "confirmation_002");
            wind.Tick(0.6f);
            Assert.That(wind.WarningSeconds, Is.GreaterThanOrEqualTo(2f));
            AssertRequests("Sfx", "confirmation_002", "cloth1");
            ShowWarning(true);
            AssertRequests("Warning", "error_002");
            ShowWarning(false);
            AssertRequests("Warning", "error_002", "error_003");
            AssertRequests("Sfx", "confirmation_002", "cloth1");
            for (var i = 0; i < Bootstrap.Audio.SfxVoiceCount; i++) audio.WindWarning();
            AssertRequests("Warning", "error_002", "error_003");
        }

        [UnityTest]
        public IEnumerator MenusAndDisposal_UiOperationsPlayOnceAndOldBindingsAreRemoved()
        {
            // 隔离正式菜单的局外监听，以下只验证局内订阅和销毁。
            Bootstrap.Journey.Dispose();
            using var audio = new JourneyAudio(Bootstrap);
            var ui = Bootstrap.Ui;
            var screen = ui.PushModal(new SettingsScreen(Bootstrap.Settings, Bootstrap.SettingsService));
            AssertRequests("Sfx", "click_004");
            yield return null;
            ResetRequests();
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                var back = screen.Root.Q<Button>("back");
                submit.target = back;
                back.SendEvent(submit);
            }
            // 按钮提交与模态栈出栈是一次界面操作。
            Assert.That(screen.IsOpen, Is.False);
            AssertRequests("Sfx", "click_004");
            audio.Dispose();
            ResetRequests();
            yield return null;
            Combat.Bus.Publish(new RoomClearedEvent());
            ShowWarning(true);
            audio.WindWarning();
            ui.PushModal(new SettingsScreen(Bootstrap.Settings, Bootstrap.SettingsService));
            AssertRequests("Sfx");
            AssertRequests("Warning");
            Assert.That(Bootstrap.Audio.IsMusicPlaying, Is.False);
        }

        private void ShowWarning(bool parryable) => Bootstrap.Enemies.Warnings.Show(new EnemyWarningRequest
        {
            Shape = EnemyWarningShape.Circle,
            Radius = 1f,
            Duration = 0.4f,
            Parryable = parryable,
        });

        // 点击音短于一帧,下一帧可能复用同一音源。先清掉上次的记录,再查本次请求。
        private void ResetRequests()
        {
            Bootstrap.Audio.StopAllSfx();
            foreach (var source in Bootstrap.Audio.GetComponentsInChildren<AudioSource>())
            {
                if (source != Bootstrap.Audio.MusicSource) source.clip = null;
            }
        }

        private void AssertRequests(string pool, params string[] expected)
        {
            // 同步发事件,池里的每次非循环播放会占用一个新音源,即使没有音频设备。
            var clips = Bootstrap.Audio.GetComponentsInChildren<AudioSource>()
                .Where(source => source.name.StartsWith(pool + " ") && source.clip != null)
                .Select(source => source.clip.name);
            Assert.That(clips, Is.EquivalentTo(expected), pool);
        }
    }
}
