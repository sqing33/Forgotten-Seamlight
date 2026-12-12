using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Config;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 游戏层与规则核心之间的桥(design.md D3、D4、D19):启动时读取并校验内容数据、建立战斗环境、
    /// 给玩家一个战斗单位,每帧用受缩放的游戏时间推进规则状态。
    /// </summary>
    public sealed class CombatBridgeTests : GameplayTestBase
    {
        /// <summary>D4:启动时从 StreamingAssets/Data 读出内容数据并通过校验,战斗环境用的就是这份数据。</summary>
        [UnityTest]
        public IEnumerator Startup_LoadsAndValidatesTheContentTablesFromStreamingAssets()
        {
            yield return null;
            Assert.That(Bootstrap.StartupFailed, Is.False);
            Assert.That(GameContent.DefaultDataDirectory, Is.EqualTo(Path.Combine(Application.streamingAssetsPath, "Data")));
            Assert.That(Combat, Is.Not.Null);
            Assert.That(Combat.Context, Is.Not.Null);
            Assert.That(Combat.Context.Content, Is.SameAs(Combat.Content));
            Assert.That(Combat.Config, Is.SameAs(Combat.Content.Combat));

            // 表里的内容确实读进来了:状态效果表、敌人表、文本表。
            Assert.That(Combat.Content.Statuses.Get("status.burn"), Is.Not.Null);
            Assert.That(Combat.Content.Enemies.Count, Is.GreaterThan(0));
            Assert.That(Combat.Localization.Contains("status.burn.name"), Is.True);

            // 与直接读磁盘上的同一个目录得到的数值一致。
            var onDisk = ContentLoader.LoadFromDirectory(GameContent.DefaultDataDirectory).ThrowIfInvalid().Database.Combat;
            Assert.That(Combat.Config.Dodge.Cooldown, Is.EqualTo(onDisk.Dodge.Cooldown));
            Assert.That(Combat.Config.Dodge.InvincibleDuration, Is.EqualTo(onDisk.Dodge.InvincibleDuration));
            Assert.That(Combat.Config.Player.HurtProtection, Is.EqualTo(onDisk.Player.HurtProtection));
        }

        /// <summary>D4:内容数据不合法时启动失败,并把校验给出的问题原样报出来;其余的东西一样都不创建。</summary>
        [UnityTest]
        public IEnumerator Startup_WithInvalidContent_FailsLoudlyWithTheValidatorMessages()
        {
            var directory = Path.Combine(Application.temporaryCachePath, "shards-invalid-data-" + Guid.NewGuid().ToString("N"));
            CopyDirectory(GameContent.DefaultDataDirectory, directory);
            try
            {
                // 把闪避冷却改得比闪避动作还短:校验规则不允许。
                var combatPath = Path.Combine(directory, "combat.json");
                var combatJson = File.ReadAllText(combatPath);
                var brokenCooldown = Regex.Replace(combatJson, "\"cooldown\"\\s*:\\s*[0-9.]+", "\"cooldown\": 0.1");
                Assert.That(brokenCooldown, Is.Not.EqualTo(combatJson), "前提:combat.json 里有闪避冷却这个字段。");
                File.WriteAllText(combatPath, brokenCooldown);

                LogAssert.Expect(LogType.Error, new Regex("启动失败.*没有通过启动校验"));
                var host = new GameObject("Failing Bootstrap (test)");
                host.SetActive(false);
                var failing = host.AddComponent<GameBootstrap>();
                failing.DataDirectoryOverride = directory;
                failing.QuitOnStartupFailure = false;
                host.SetActive(true);
                yield return null;

                Assert.That(failing.StartupFailed, Is.True);
                Assert.That(failing.StartupError, Does.Contain("dodge.cooldown"), "报错里应该有校验指出的字段。");
                Assert.That(failing.StartupError, Does.Contain("InvalidValue"), "报错里应该有校验给出的问题种类。");
                Assert.That(failing.StartupError, Does.Contain(directory), "报错里应该指出是哪个数据目录。");
                Assert.That(failing.Combat, Is.Null);
                Assert.That(failing.Flow, Is.Null);
                Assert.That(failing.MainCamera, Is.Null);
                Assert.That(host.transform.childCount, Is.Zero, "启动失败后不应该创建任何东西。");

                UnityEngine.Object.Destroy(host);
                yield return null;
            }
            finally
            {
                Directory.Delete(directory, true);
            }

            Assert.That(Bootstrap.StartupFailed, Is.False, "场景里原来的启动对象不受影响。");
        }

        /// <summary>D4:装载入口对不合法的数据抛出带着校验消息的异常。</summary>
        [Test]
        public void GameContent_Load_ThrowsTheValidatorIssuesForAMissingDirectory()
        {
            var missing = Path.Combine(Application.temporaryCachePath, "shards-no-such-data-" + Guid.NewGuid().ToString("N"));
            var exception = Assert.Throws<ContentValidationException>(() => GameContent.Load(missing));
            Assert.That(exception.Issues.Count, Is.GreaterThan(0));
            Assert.That(exception.Message, Does.Contain("combat.json"));
        }

        /// <summary>玩家有一个规则核心的战斗单位,它的规则参数就是数据表里的那一份(没有第二个出处)。</summary>
        [UnityTest]
        public IEnumerator Player_HasACombatUnitWhoseRuleValuesComeFromTheContentTables()
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();

            var unit = Player.Unit;
            var config = Combat.Config;
            Assert.That(unit, Is.Not.Null);
            Assert.That(unit.Faction, Is.EqualTo(Faction.Player));
            Assert.That(unit.Context, Is.SameAs(Combat.Context));
            Assert.That(unit.UserData, Is.SameAs(Player.Combat));
            Assert.That(Combat.Player, Is.SameAs(Player.Combat));
            Assert.That(CombatActor.FromCollider(Player.GetComponent<CharacterController>()), Is.SameAs(Player.Combat));

            Assert.That(unit.Dodge.Config, Is.SameAs(config.Dodge));
            Assert.That(unit.Dodge.Cooldown.Duration, Is.EqualTo(config.Dodge.Cooldown));
            Assert.That(unit.Guard.Config, Is.SameAs(config.Guard));
            Assert.That(unit.HurtProtectionDuration, Is.EqualTo(config.Player.HurtProtection));
            Assert.That(unit.MaxControlLoss, Is.EqualTo(config.Player.MaxControlLoss));
            Assert.That(unit.MaxHealth, Is.EqualTo(Bootstrap.Tuning.Player.Vitals.MaxHealth));

            // 游戏层的调节数值里没有这些规则数值的副本。
            var duplicated = new List<string>();
            CollectMemberNames(Bootstrap.Tuning, typeof(GameTuning).Name, duplicated, new HashSet<object>());
            Assert.That(duplicated, Is.Empty, "规则数值只应该出现在数据表里,游戏层的调节数值里不该再有一份:" + string.Join(", ", duplicated));
        }

        /// <summary>D19:规则状态走受缩放的游戏时间——暂停时无敌计时、冷却全部冻结,恢复后继续。</summary>
        [UnityTest]
        public IEnumerator Pause_FreezesCoreStateTickedByTheDriver()
        {
            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            var unit = Player.Unit;
            const string source = "test";

            unit.Invincibility.Add(source, 1f);
            unit.Dodge.Cooldown.Start();
            yield return WaitFrames(6);
            var invincibleLeft = unit.Invincibility.Remaining(source);
            var cooldownLeft = unit.Dodge.Cooldown.Remaining;
            var elapsed = Combat.Elapsed;
            Assert.That(invincibleLeft, Is.EqualTo(1f - 6 * FrameSeconds).Within(FrameSeconds * 1.5f), "未暂停时每帧按游戏时间推进。");

            var pause = Bootstrap.TimeControl.RequestPause("test");
            yield return WaitFrames(30);
            Assert.That(unit.Invincibility.Remaining(source), Is.EqualTo(invincibleLeft), "暂停期间无敌计时不应该前进。");
            Assert.That(unit.Dodge.Cooldown.Remaining, Is.EqualTo(cooldownLeft), "暂停期间冷却不应该前进。");
            Assert.That(Combat.Elapsed, Is.EqualTo(elapsed));

            pause.Release();
            yield return WaitFrames(6);
            Assert.That(unit.Invincibility.Remaining(source), Is.LessThan(invincibleLeft), "恢复后继续计时。");
            Assert.That(unit.Dodge.Cooldown.Remaining, Is.LessThan(cooldownLeft));
        }

        private static readonly string[] RuleValueNames = { "cooldown", "invincib", "hurtprotection", "parry", "crit", "toughness" };

        private static void CollectMemberNames(object value, string path, List<string> found, HashSet<object> visited)
        {
            if (value == null || !visited.Add(value))
            {
                return;
            }

            var type = value.GetType();
            if (type.Namespace == null || !type.Namespace.StartsWith("Shards.Game", StringComparison.Ordinal))
            {
                return;
            }

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
            foreach (var field in type.GetFields(flags))
            {
                Check(field.Name, field.FieldType, field.GetValue(value), path, found, visited);
            }

            foreach (var property in type.GetProperties(flags))
            {
                if (property.GetIndexParameters().Length == 0 && property.CanRead)
                {
                    Check(property.Name, property.PropertyType, property.GetValue(value), path, found, visited);
                }
            }
        }

        private static void Check(string name, Type memberType, object memberValue, string path, List<string> found, HashSet<object> visited)
        {
            var lower = name.ToLowerInvariant();
            foreach (var ruleName in RuleValueNames)
            {
                if (lower.Contains(ruleName))
                {
                    found.Add(path + "." + name);
                }
            }

            if (memberType.IsClass && memberType != typeof(string))
            {
                CollectMemberNames(memberValue, path + "." + name, found, visited);
            }
        }

        private static void CopyDirectory(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
            {
                if (!file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
                }
            }

            foreach (var directory in Directory.GetDirectories(from))
            {
                CopyDirectory(directory, Path.Combine(to, Path.GetFileName(directory)));
            }
        }
    }
}
