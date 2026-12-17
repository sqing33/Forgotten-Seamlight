using System;
using Shards.Core.Build;
using Shards.Core.Localization;
using Shards.Core.Weapons;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>先选一件模组,再选空槽、已占用的槽(交换)或卸回储备。选择本身不改变库存。</summary>
    internal sealed class LootBuild
    {
        private readonly PlayerBuild _build;
        private readonly Func<bool> _current;
        private ModInstance _selected;

        public LootBuild(PlayerBuild build, Func<bool> current)
        {
            _build = build;
            _current = current;
        }

        public static LocArgs SlotArgs(LootPanel panel, WeaponInstance weapon, int slot) =>
            new LocArgs().With("weapon", panel.Text.Format(weapon.Def.NameKey)).With("slot", slot + 1);

        public void Render(LootPanel panel)
        {
            panel.Title("loot.build");
            var mods = _build.Mods;
            if (!mods.CanEdit)
            {
                _selected = null;
                panel.Hint("loot.locked");
            }
            else if (_selected == null)
            {
                panel.Hint("loot.editHint");
            }
            else
            {
                panel.Hint("loot.moveHint", new LocArgs().With("name", panel.Text.Format(_selected.Def.NameKey)));
            }

            var slots = panel.Column(out _);
            var details = panel.Column(out _);
            var items = panel.Column(out _);
            panel.Section(slots, "item.kind.weapon");
            panel.Section(details, "loot.details");
            foreach (var weapon in _build.Weapons.GetCarried())
            {
                panel.Line(slots, weapon.Def.NameKey, style: UiTheme.HeadingClass);
                if (weapon.IsHeld)
                {
                    panel.Line(slots, "loot.held", style: UiTheme.TextFriendlyClass);
                }

                panel.Card(ItemCards.ForWeapon(weapon), details);
                for (var i = 0; i < weapon.ModSlotCount; i++)
                {
                    var index = i;
                    var mod = weapon.GetMod(i);
                    var args = new LocArgs().With("slot", i + 1).With("name", panel.Text.Format(mod?.Def.NameKey ?? "loot.empty"));
                    var button = panel.ActionButton(slots, $"loot-slot-{weapon.SlotIndex}-{i}", "loot.slotItem",
                        () => SelectSlot(panel, weapon, index), args);
                    button.SetEnabled(mods.CanEdit && (mod != null || _selected != null));
                    button.EnableInClassList(UiTheme.ButtonSelectedClass, mod != null && mod == _selected);
                }
            }

            panel.Section(slots, "loot.reserveCount", new LocArgs().With("count", mods.Reserve.Count).With("limit", mods.ReserveLimit));
            for (var i = 0; i < mods.Reserve.Count; i++)
            {
                var mod = mods.Reserve[i];
                var button = panel.ActionButton(slots, "loot-reserve-" + i, mod.Def.NameKey, () => Select(panel, mod));
                button.SetEnabled(mods.CanEdit);
                button.EnableInClassList(UiTheme.ButtonSelectedClass, mod == _selected);
            }

            if (_selected != null)
            {
                if (_selected.IsInstalled)
                {
                    panel.ActionButton(slots, "loot-uninstall", mods.IsReserveFull ? "loot.full" : "loot.uninstall", () =>
                    {
                        if (_current() && mods.CanEdit && mods.Uninstall(_selected) == ModChangeResult.Ok)
                        {
                            Select(panel, null);
                        }
                    }).SetEnabled(!mods.IsReserveFull);
                }

                panel.ActionButton(slots, "loot-deselect", "loot.deselect", () => Select(panel, null));
            }

            panel.Section(slots, "loot.resonance");
            foreach (var status in _build.Resonances.Statuses)
            {
                var args = new LocArgs().With("tag", panel.Text.Format(status.Tag.NameKey)).With("count", status.Count)
                    .With("tier", status.Tier).With("missing", status.MissingForNext);
                panel.Line(slots, "loot.tier", args, status.IsActive ? UiTheme.TextPositiveClass : UiTheme.TextDimClass);
                if (status.IsActive)
                {
                    panel.Line(slots, status.ActiveTier.DescKey, status.ActiveTier.CreateLocArgs());
                }

                if (status.NextTier != null)
                {
                    panel.Line(slots, status.NextTier.DescKey, status.NextTier.CreateLocArgs(), UiTheme.TextDimClass);
                }

                panel.Line(slots, status.MissingForNext.HasValue ? "loot.gap" : "loot.max", args);
            }

            panel.Section(slots, "loot.combinations");
            var combinations = _build.Combinations;
            var comboShown = false;
            foreach (var status in combinations.Statuses)
            {
                if (!status.IsActive && !combinations.IsRegistered(status.Def.Id))
                {
                    continue;
                }

                comboShown = true;
                if (status.IsActive)
                {
                    panel.Line(slots, "loot.comboActive", new LocArgs().With("combo", panel.Text.Format(status.Def.NameKey)), UiTheme.TextPositiveClass);
                    panel.Line(slots, status.Def.DescKey, status.Def.CreateLocArgs());
                }
                else
                {
                    panel.Line(slots, "loot.comboProgress", new LocArgs().With("combo", panel.Text.Format(status.Def.NameKey))
                        .With("missing", status.Missing.Count), UiTheme.TextDimClass);
                }
            }

            if (!comboShown)
            {
                panel.Line(slots, "loot.comboNone", style: UiTheme.TextDimClass);
            }

            panel.Section(details, "item.kind.mod");
            foreach (var mod in mods.GetAll())
            {
                panel.Card(ItemCards.ForOwned(mod.Def, _build), details);
            }

            panel.Section(items, "item.kind.skill");
            foreach (var skill in _build.Skills.Slots)
            {
                if (skill == null)
                {
                    panel.Line(items, "loot.empty");
                }
                else
                {
                    panel.Card(ItemCards.ForOwned(skill.Def, _build), items);
                }
            }

            panel.Section(items, "item.kind.relic");
            foreach (var relic in _build.Relics.Items)
            {
                panel.Card(ItemCards.ForOwned(relic.Def, _build), items);
            }

            panel.Section(items, "item.kind.boon");
            foreach (var boon in _build.Boons.Items)
            {
                panel.Card(ItemCards.ForOwned(boon, _build), items);
            }
        }

        private void Select(LootPanel panel, ModInstance mod)
        {
            if (_current() && _build.Mods.CanEdit)
            {
                _selected = _selected == mod ? null : mod;
                panel.Refresh();
            }
        }

        private void SelectSlot(LootPanel panel, WeaponInstance weapon, int slot)
        {
            if (!_current() || !_build.Mods.CanEdit)
            {
                return;
            }

            var occupant = weapon.GetMod(slot);
            if (_selected == null || _selected == occupant)
            {
                Select(panel, occupant);
            }
            else if (_build.Mods.Swap(_selected, weapon, slot) == ModChangeResult.Ok)
            {
                Select(panel, null);
            }
            else
            {
                panel.Hint("loot.duplicate");
            }
        }
    }
}
