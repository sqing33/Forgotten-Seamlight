using System.Collections.Generic;
using System.Linq;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Game.Progress;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>只读结束时的快照。固定区展示种子和统计，长构筑在独立区域滚动。</summary>
    internal static class JourneyResults
    {
        public static void Populate(VisualElement root, UiText text, RunResult result, bool crossing = false,
            SettlementBreakdown settlement = null, int balance = 0)
        {
            var title = result.IsVictory ? (crossing ? "crossing.victory" : "journey.results.victory")
                : result.Outcome == RunOutcome.Abandoned ? "journey.results.abandoned" : "journey.results.death";
            text.Set(root.Q<Label>("results-title"), title);
            // 旧“裂源终于合拢”文案不适用于单层原型或两层样局；收束由本局真实触发的叙事台词承担。
            var ending = root.Q<Label>("results-ending");
            ending.text = string.Empty;
            ending.style.display = DisplayStyle.None;
            root.Q<Label>("results-layer").text = result.Layer.ToString();
            root.Q<Label>("results-rooms").text = result.RoomsReached.ToString();
            root.Q<Label>("results-kills").text = result.Kills.ToString();
            var seconds = (int)result.ElapsedSeconds;
            root.Q<Label>("results-time").text = $"{seconds / 60:00}:{seconds % 60:00}";
            text.Set(root.Q<Label>("results-seed"), "journey.results.seed", new LocArgs { { "seed", result.SeedText } });

            var loc = text.Localizer;
            var growth = root.Q<Label>("results-growth");
            var sources = root.Q<Label>("results-sources");
            if (growth != null)
            {
                if (settlement != null)
                {
                    growth.SetEnabled(true);
                    growth.style.display = DisplayStyle.Flex;
                    text.Set(growth, "journey.results.growth", new LocArgs { { "total", settlement.Total }, { "balance", balance } });
                }
                else growth.style.display = DisplayStyle.None;
            }
            if (sources != null)
            {
                if (settlement == null) sources.style.display = DisplayStyle.None;
                else if (settlement.Abandoned)
                {
                    sources.style.display = DisplayStyle.Flex;
                    sources.text = loc.Get("journey.results.abandonedPolicy");
                }
                else
                {
                    sources.style.display = DisplayStyle.Flex;
                    sources.text = string.Join("\n", new[]
                    {
                        loc.Get("journey.results.source.layer", new LocArgs { { "count", settlement.Layer }, { "coins", settlement.LayerCoins } }),
                        loc.Get("journey.results.source.room", new LocArgs { { "count", settlement.RoomsReached }, { "coins", settlement.RoomCoins } }),
                        loc.Get("journey.results.source.elite", new LocArgs { { "count", settlement.ElitesCleared }, { "coins", settlement.EliteCoins } }),
                        loc.Get("journey.results.source.boss", new LocArgs { { "count", settlement.BossesCleared }, { "coins", settlement.BossCoins } }),
                        loc.Get("journey.results.source.hard", new LocArgs { { "count", settlement.HardRoomsEntered }, { "coins", settlement.HardCoins } }),
                    });
                }
            }

            var list = root.Q<ScrollView>("results-build");
            var separator = loc.Get("journey.separator");
            string Names(IEnumerable<ContentDef> items) => string.Join(separator, items.Select(item => loc.Get(item.NameKey)));

            void Row(string key, string value, string colorClass = null)
            {
                var row = new VisualElement();
                row.AddToClassList("journey-item");
                var label = new Label(loc.Get(key));
                label.AddToClassList(UiTheme.TextClass);
                label.AddToClassList(UiTheme.TextDimClass);
                var detail = new Label(string.IsNullOrEmpty(value) ? loc.Get("journey.results.empty") : value);
                detail.AddToClassList(UiTheme.TextClass);
                detail.AddToClassList("journey-item-value");
                if (colorClass != null) detail.AddToClassList(colorClass);
                row.Add(label);
                row.Add(detail);
                list.Add(row);
            }

            foreach (var weapon in result.Weapons)
            {
                Row(weapon.IsHeld ? "journey.results.held" : "journey.results.spare",
                    loc.Get("journey.results.weapon", new LocArgs
                    {
                        { "weapon", loc.Get(weapon.Def.NameKey) },
                        { "quality", loc.Get(Rarities.NameKey(weapon.Quality)) },
                    }), UiTheme.RarityClass(weapon.Quality.ToString()));
                Row("journey.results.mods", Names(weapon.Mods));
            }

            Row("journey.results.reserve", Names(result.ReserveMods));
            Row("item.kind.relic", Names(result.Relics));
            Row("item.kind.boon", string.Join(separator, result.Boons.Select(boon => loc.Get("journey.results.level",
                new LocArgs { { "name", loc.Get(boon.Def.NameKey) }, { "level", boon.Level } }))));
            Row("item.kind.skill", Names(result.Skills));
            Row("journey.results.resonance", string.Join(separator, result.Resonances.Select(resonance => loc.Get("journey.results.tier",
                new LocArgs { { "name", loc.Get(resonance.Tag.NameKey) }, { "tier", resonance.Tier }, { "count", resonance.Count } }))));
        }
    }
}
