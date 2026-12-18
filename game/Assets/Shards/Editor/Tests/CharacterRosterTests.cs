using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Characters;
using Shards.Game.Progress;
using Shards.Game.Save;
using UnityEngine;

namespace Shards.Editor.Tests
{
    /// <summary>WP-13 角色数据表与解锁对齐的 EditMode 验证。</summary>
    public sealed class CharacterRosterTests
    {
        private static ContentLoadResult LoadContent() =>
            ContentLoader.LoadFromDirectory(Path.Combine(Application.streamingAssetsPath, "Data"));

        [Test]
        public void Characters_ThreeFormalCharacters_WithDistinctStatsPassiveAndStartingSkill()
        {
            var result = LoadContent();
            Assert.That(result.Ok, Is.True, "正式内容数据应通过校验。");
            var content = result.Database;

            Assert.That(content.Characters.Count, Is.EqualTo(3), "正式角色应达到三名。");
            Assert.That(content.Characters.Items.Select(c => c.Id),
                Is.EqualTo(new[] { PlayableCharacters.KnightId, PlayableCharacters.CloakWomanId, PlayableCharacters.LampkeeperId }));
            Assert.That(PlayableCharacters.All.Select(c => c.Id), Is.EqualTo(content.Characters.Items.Select(c => c.Id)),
                "运行时角色表与 characters.json 对齐。");
            Assert.That(PlayableCharacters.DefaultId, Is.EqualTo(PlayableCharacters.KnightId), "默认仍是骑士。");

            foreach (var def in content.Characters.Items)
            {
                Assert.That(def.BaseHealth, Is.GreaterThan(0f), def.Id + " 的基础生命");
                Assert.That(def.MoveSpeed, Is.GreaterThan(0f), def.Id + " 的移速");
                Assert.That(def.PassiveId, Does.StartWith("character.passive."), def.Id + " 的专属被动");
                Assert.That(def.PassiveNameKey, Is.Not.Empty);
                Assert.That(def.PassiveDescKey, Is.Not.Empty);
                Assert.That(content.Skills.Contains(def.StartingSkill), Is.True, def.Id + " 的起始主动技能要在 skills 表里");
                Assert.That(result.Localization.Contains(def.NameKey), Is.True);
                Assert.That(result.Localization.Contains(def.PassiveNameKey), Is.True);
                Assert.That(result.Localization.Contains(def.PassiveDescKey), Is.True);
            }

            Assert.That(content.Characters.Items.Select(c => c.BaseHealth).Distinct().Count(), Is.EqualTo(3), "三名角色基础生命各不相同");
            Assert.That(content.Characters.Items.Select(c => c.MoveSpeed).Distinct().Count(), Is.EqualTo(3), "三名角色移速各不相同");
            Assert.That(content.Characters.Items.Select(c => c.PassiveId).Distinct().Count(), Is.EqualTo(3), "三名角色专属被动各不相同");
            Assert.That(content.Characters.Items.Select(c => c.StartingSkill).Distinct().Count(), Is.EqualTo(3), "三名角色起始主动技能各不相同");
            Assert.That(typeof(CharacterDef).GetProperties().Any(p => p.Name.IndexOf("Weapon", System.StringComparison.Ordinal) >= 0), Is.False,
                "角色数据表不设武器类型限制:全部武器类型都能用,披风女子不绑定法杖。");
        }

        [Test]
        public void CharacterUnlockIds_AlignWithMetaUnlockCatalogAndCodex()
        {
            var content = LoadContent().Database;
            var profile = new ProgressProfile();

            foreach (string characterId in new[] { PlayableCharacters.CloakWomanId, PlayableCharacters.LampkeeperId })
            {
                string unlockId = MetaRules.UnlockIdForCharacter(characterId);
                Assert.That(unlockId, Is.EqualTo("unlock.character." + characterId));
                Assert.That(MetaRules.IsUnlocked(profile, unlockId), Is.False, characterId + " 新档未解锁。");
                var entry = MetaRules.FindUnlock(content, unlockId);
                Assert.That(entry, Is.Not.Null, "解锁目录里应有 " + unlockId);
                Assert.That(entry.Kind, Is.EqualTo(UnlockKind.Character));
                Assert.That(entry.TargetId, Is.EqualTo(characterId));
                Assert.That(entry.Cost, Is.GreaterThan(0));
            }

            Assert.That(MetaRules.FindUnlock(content, MetaRules.UnlockIdForCharacter(PlayableCharacters.KnightId)), Is.Null,
                "骑士是默认角色,不应列为可解锁条目。");

            profile.GrowthCoins = 500;
            Assert.That(MetaRules.TryUnlock(profile, MetaRules.UnlockIdForCharacter(PlayableCharacters.LampkeeperId), out int paid),
                Is.EqualTo(UnlockPurchase.Bought));
            Assert.That(paid, Is.EqualTo(MetaRules.UnlockCost(MetaRules.UnlockIdForCharacter(PlayableCharacters.LampkeeperId))));
            Assert.That(MetaRules.IsUnlocked(profile, MetaRules.UnlockIdForCharacter(PlayableCharacters.LampkeeperId)), Is.True);

            var codex = MetaRules.BuildCodex(content, profile);
            var characters = codex.Categories.Single(c => c.Key == "characters");
            Assert.That(characters.Entries.Select(e => e.Id),
                Is.EquivalentTo(new[] { "character.knight", "character.cloak-woman", "character.lampkeeper" }),
                "图鉴的角色分类与三名正式角色对齐。");
        }

        [Test]
        public void Wp13_LocalizationKeys_LiveInOwnAppendix_NotMainTable()
        {
            string data = Path.Combine(Application.streamingAssetsPath, "Data");
            string main = File.ReadAllText(Path.Combine(data, "localization", "zh-Hans.json"));
            string appendix = File.ReadAllText(Path.Combine(data, "localization", "wp13.zh-Hans.json"));

            foreach (string key in new[]
                     {
                         "character.knight.desc", "character.cloak-woman.desc", "character.lampkeeper.desc",
                         "character.knight.passive.name", "character.knight.passive.desc",
                         "character.cloak-woman.passive.name", "character.cloak-woman.passive.desc",
                         "character.lampkeeper.name", "character.lampkeeper.passive.name", "character.lampkeeper.passive.desc",
                     })
            {
                Assert.That(appendix, Does.Contain('"' + key + '"'), "WP-13 的键在 wp13 附录里:" + key);
                Assert.That(main, Does.Not.Contain('"' + key + '"'), "共享主表不改:" + key);
            }

            var result = LoadContent();
            Assert.That(result.Localization.Contains("character.lampkeeper.name"), Is.True, "加载时附录并入主表。");
        }
    }
}
