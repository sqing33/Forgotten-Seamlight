using System.IO;
using NUnit.Framework;
using Shards.Core.Localization;
using Shards.Game.Progress;
using Shards.Game.Save;
using UnityEngine;

namespace Shards.Editor.Tests
{
    /// <summary>WP-05 复活天赋与本地化附录的 EditMode 定向检查。</summary>
    public sealed class WP05MetaTests
    {
        [Test]
        public void ReviveTalent_GrantsOneReviveCharge_Once()
        {
            var profile = new ProgressProfile { GrowthCoins = 100 };
            Assert.That(MetaRules.TryUpgradeTalent(profile, "talent.revive", out int paid), Is.EqualTo(TalentPurchase.Bought));
            Assert.That(paid, Is.EqualTo(40));
            Assert.That(MetaRules.TalentEffectsFor(profile).ReviveCharges, Is.EqualTo(1), "回光 1 级给 1 次复活。");
            Assert.That(MetaRules.TryUpgradeTalent(profile, "talent.revive", out _), Is.EqualTo(TalentPurchase.Maxed), "满级不再升级。");
            Assert.That(MetaRules.TalentEffectsFor(new ProgressProfile()).ReviveCharges, Is.Zero);
        }

        [Test]
        public void Wp05LocalizationKeys_LiveInOwnAppendix_MainTableUntouched()
        {
            string root = Path.Combine(Application.streamingAssetsPath, "Data");
            var main = LocalizationTable.Parse(LocalizationTable.SimplifiedChinese,
                File.ReadAllText(Path.Combine(root, LocalizationTable.FilePath(LocalizationTable.SimplifiedChinese))));
            var appendix = LocalizationTable.Parse(LocalizationTable.SimplifiedChinese,
                File.ReadAllText(Path.Combine(root, "localization", "wp05.zh-Hans.json")));
            foreach (string key in new[] { "journey.revive.banner", "meta.talent.revive.name", "meta.talent.revive.desc" })
            {
                Assert.That(appendix.Contains(key), Is.True, "wp05 附录应有键: " + key);
                Assert.That(main.Contains(key), Is.False, "共享主表不应被改: " + key);
            }
        }
    }
}
