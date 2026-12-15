using System;
using System.Collections.Generic;
using System.Linq;
using Shards.Core.Build;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Core.Weapons;
using Shards.Game.Boot;
using Shards.Game.Interaction;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>每局一份。奖励由当前房间持有,关闭面板不等于放弃；只在实际领完或放弃时通知场景。</summary>
    public sealed class LootPanels : IDisposable
    {
        private readonly GameBootstrap _boot;
        private readonly RunState _run;
        private readonly Interactor _interactor;
        private readonly UiRoot _ui;
        private readonly Func<RewardOffer, bool> _canRedraw;
        private readonly Func<RewardOffer, bool> _redraw;
        private readonly Func<int> _rerolls;
        private WeaponPickup _focused;
        private LootPanel _preview;
        private LootPanel _reward;
        private LootPanel _replace;
        private LootPanel _build;
        private RewardOffer _notified;
        private bool _disposed;

        internal bool ChoosingReward => _reward != null;
        public event Action RewardClosed;

        public LootPanels(GameBootstrap boot, RunState run, Func<RewardOffer, bool> canRedraw = null,
            Func<RewardOffer, bool> redraw = null, Func<int> rerolls = null)
        {
            _boot = boot;
            _run = run;
            _canRedraw = canRedraw;
            _redraw = redraw;
            _rerolls = rerolls;
            _ui = boot.Ui;
            _interactor = boot.Combat.Player.GetComponent<Interactor>();
            _interactor.PromptShown += OnPrompt;
            _interactor.PromptHidden += ClearFocus;
            _run.Build.Context.Bus.Subscribe<WeaponDroppedEvent>(OnDropped, this);
            _run.Build.Context.Bus.Subscribe<HeldWeaponChangedEvent>(OnHeldChanged, this);
            if (_interactor.CurrentPrompt.HasValue)
            {
                OnPrompt(_interactor.CurrentPrompt.Value);
            }
        }

        private bool Active => !_disposed && !_run.IsEnded;

        public void OpenBuild()
        {
            if (!Active || _build != null || _replace != null || _reward != null)
            {
                return;
            }

            var room = _run.CurrentRoom;
            var build = new LootBuild(_run.Build, () => Active && room == _run.CurrentRoom);
            _build = new LootPanel(build.Render);
            _build.Closed += _ => _build = null;
            _ui.PushModal(_build);
        }

        public void OpenReward()
        {
            var offer = _run.Reward;
            if (!Active || offer == null || _ui.IsModalOpen || offer == _notified)
            {
                return;
            }

            if (offer.Category == RewardCategory.Heal && offer.HasUnclaimed)
            {
                offer.ClaimHeal();
            }

            if (offer.IsResolved)
            {
                Finish(offer);
                return;
            }

            _reward = new LootPanel(panel => RenderReward(panel, offer));
            _reward.Closed += _ => _reward = null;
            _ui.PushModal(_reward);
        }

        private void RenderReward(LootPanel panel, RewardOffer offer)
        {
            panel.Title("loot.reward", new LocArgs().With("category", panel.Text.Format(RewardCategories.NameKey(offer.Category))));
            var bonus = HardRewardBonuses.NameKey(offer.Bonus);
            panel.Hint("loot.remaining", new LocArgs().With("bonus", bonus == null ? string.Empty : panel.Text.Format(bonus))
                .With("count", offer.PicksRemaining));
            for (var i = 0; i < offer.Candidates.Count; i++)
            {
                var index = i;
                var candidate = offer.Candidates[i];
                if (candidate.IsTaken)
                {
                    continue;
                }

                var list = panel.Column(out var column);
                panel.Card(candidate.CreateCard(_run.Build), list);
                panel.ActionButton(column, "loot-pick-" + index, "loot.pick", () => Pick(offer, index))
                    .AddToClassList(UiTheme.ButtonPrimaryClass);
            }

            if (panel.Footer.Q<Button>("loot-skip") == null)
            {
                panel.ActionButton(panel.Footer, "loot-skip", "loot.skip", () =>
                {
                    if (Active && offer == _run.Reward && offer.HasUnclaimed)
                    {
                        offer.Skip();
                        Finish(offer);
                    }
                });
            }

            if (_canRedraw?.Invoke(offer) == true && panel.Footer.Q<Button>("loot-redraw") == null)
            {
                panel.ActionButton(panel.Footer, "loot-redraw", "loot.redraw", () =>
                {
                    if (!Active || offer != _run.Reward || offer.IsResolved || offer.Pending != null) return;
                    if (_redraw == null || !_redraw(offer)) return;
                    var next = _run.Reward;
                    if (next == null || next == offer) return;
                    // 旧组已封存，新组已装入 Run.Reward；收起旧面板后按当前奖励重开，避免继续操作旧 offer。
                    _reward?.Close();
                    OpenReward();
                }, new LocArgs().With("count", _rerolls?.Invoke() ?? 0));
            }
        }

        private void Pick(RewardOffer offer, int index)
        {
            if (!Active || offer != _run.Reward || offer.IsResolved || offer.Pending != null || offer.Candidates[index].IsTaken)
            {
                return;
            }

            var result = offer.Take(index);
            if (result.Succeeded)
            {
                Finish(offer);
                return;
            }

            var pending = result.Pending;
            if (pending == null)
            {
                _reward.Hint("loot.unavailable");
                return;
            }

            ShowReplace(offer.Candidates[index].CreateCard(_run.Build), pending.Candidates, pending.EmptySlots, (target, discards) =>
            {
                if (offer != _run.Reward || offer.Pending != pending)
                {
                    return false;
                }

                var resolved = target is ModSlotRef slot
                    ? offer.ResolvePlaceInSlot(slot.Weapon, slot.Slot)
                    : offer.ResolveReplace(target, discards);
                return resolved.Succeeded;
            });
            _replace.Closed += _ =>
            {
                if (offer.Pending == pending)
                {
                    offer.CancelPending();
                }
                else if (Active && offer == _run.Reward && offer.Candidates[index].IsTaken)
                {
                    Finish(offer);
                }
            };
        }

        private void Finish(RewardOffer offer)
        {
            if (!Active || offer != _run.Reward || _notified == offer)
            {
                return;
            }

            if (offer.HasUnclaimed)
            {
                _reward.Refresh();
                return;
            }

            _notified = offer;
            _reward?.Close();
            RewardClosed?.Invoke();
        }

        private void ShowReplace(ItemCard incoming, IReadOnlyList<object> choices, IReadOnlyList<ModSlotRef> slots, Func<object, IReadOnlyList<ModInstance>, bool> commit)
        {
            var room = _run.CurrentRoom;
            WeaponInstance outgoing = null;
            var discards = new List<ModInstance>();
            _replace = new LootPanel(panel =>
            {
                panel.Title("loot.replace");
                panel.Hint(incoming.Weapon != null ? "loot.dropHint" : "loot.replaceHint");
                var left = panel.Column(out _);
                panel.Section(left, "loot.incoming");
                panel.Card(incoming, left);
                var right = panel.Column(out _);
                void Confirm(object target)
                {
                    if (outgoing == null && target is WeaponInstance weapon && _run.Build.Mods.RequiredDiscards(weapon) > 0)
                    {
                        outgoing = weapon;
                        panel.Refresh();
                        return;
                    }
                    if (Active && room == _run.CurrentRoom && commit(target, discards))
                    {
                        panel.Close();
                    }
                    else
                    {
                        panel.Hint("loot.unavailable");
                    }
                }

                if (outgoing != null)
                {
                    var mods = _run.Build.Mods;
                    int required = mods.RequiredDiscards(outgoing);
                    panel.Hint("loot.reserveChoice", new LocArgs { { "count", required } });
                    panel.Section(left, "loot.returningMods");
                    for (int i = 0; i < outgoing.ModSlotCount; i++)
                        if (outgoing.GetMod(i) is ModInstance mod) panel.Card(OwnedCard(mod), left);
                    panel.Section(right, "loot.reserve");
                    panel.ActionButton(right, "loot-discard-confirm", "loot.commitDiscard", () => Confirm(outgoing))
                        .SetEnabled(discards.Count == required);
                    for (int i = 0; i < mods.Reserve.Count; i++)
                    {
                        var entry = mods.Reserve[i];
                        var card = panel.Card(OwnedCard(entry), right);
                        bool selected = discards.Contains(entry);
                        panel.ActionButton(card, "loot-discard-" + i, selected ? "loot.keepMod" : "loot.markDiscard", () =>
                        {
                            if (selected) discards.Remove(entry);
                            else discards.Add(entry);
                            panel.Refresh();
                        }).SetEnabled(selected || discards.Count < required);
                    }
                    return;
                }

                for (var i = 0; i < slots.Count; i++)
                {
                    var slot = slots[i];
                    panel.ActionButton(right, "loot-place-" + i, "loot.place", () => Confirm(slot),
                        LootBuild.SlotArgs(panel, slot.Weapon, slot.Slot));
                }

                panel.Section(right, "loot.existing");
                for (var i = 0; i < choices.Count; i++)
                {
                    var choice = choices[i];
                    var card = panel.Card(OwnedCard(choice), right);
                    if (choice is ModInstance mod)
                    {
                        if (mod.IsInstalled)
                        {
                            panel.Line(card, "loot.slot", LootBuild.SlotArgs(panel, mod.InstalledOn, mod.SlotIndex));
                        }
                        else
                        {
                            panel.Line(card, "loot.reserve");
                        }
                    }

                    panel.ActionButton(card, "loot-replace-" + i, "loot.confirm", () => Confirm(choice));
                }
            });
            _replace.Closed += _ => _replace = null;
            _ui.PushModal(_replace);
        }

        private ItemCard OwnedCard(object item) => item switch
        {
            WeaponInstance weapon => ItemCards.ForWeapon(weapon),
            ModInstance mod => ItemCards.ForOwned(mod.Def, _run.Build),
            RelicInstance relic => ItemCards.ForOwned(relic.Def, _run.Build),
            SkillInstance skill => ItemCards.ForOwned(skill.Def, _run.Build),
            _ => throw new ArgumentException(nameof(item)),
        };

        private void OnPrompt(InteractionPrompt prompt)
        {
            ClearFocus();
            if (!Active || !(prompt.Target is WeaponPickup pickup) || pickup.Weapon.Build != _run.Build)
            {
                return;
            }

            _focused = pickup;
            pickup.ReplaceRequested += OnReplaceRequested;
            _preview = _ui.Show(new LootPanel(panel => panel.Card(ItemCards.ForWeapon(pickup.Weapon)), preview: true), UiLayer.Hud);
        }

        private void OnHeldChanged(HeldWeaponChangedEvent evt)
        {
            if (_focused != null && _focused.IsAvailable)
            {
                _preview?.Refresh();
            }
        }

        private void ClearFocus()
        {
            if (!ReferenceEquals(_focused, null))
            {
                _focused.ReplaceRequested -= OnReplaceRequested;
                _focused = null;
            }

            _preview?.Close();
            _preview = null;
        }

        private void OnReplaceRequested(WeaponPickup pickup, WeaponInstance weapon)
        {
            if (!Active || _ui.IsModalOpen || pickup != _focused || !pickup.IsAvailable)
            {
                return;
            }

            ShowReplace(ItemCards.ForWeapon(weapon), _run.Build.Weapons.GetCarried(), Array.Empty<ModSlotRef>(), (target, discards) =>
            {
                if (pickup == null || pickup != _focused || pickup.ReplaceExisting((WeaponInstance)target, discards) == null)
                {
                    return false;
                }

                ClearFocus();
                return true;
            });
        }

        private void OnDropped(WeaponDroppedEvent evt)
        {
            if (!Active || evt.Dropped.Build != _run.Build || evt.Dropped.IsCarried || !evt.ReplacedBy.IsCarried
                || !_run.Build.Weapons.DroppedInRoom.Contains(evt.Dropped))
            {
                return;
            }

            // 地面换回时沿用原位置。多取奖励时第二件向奖励点一侧错开，避免两件共用交互点。
            var point = _interactor.transform.position;
            bool exchanging = false, occupied = false;
            foreach (var target in _boot.Interactions.Items)
            {
                if (target is WeaponPickup pickup && pickup != null)
                {
                    if (pickup.Weapon == evt.Dropped)
                    {
                        return;
                    }

                    if (pickup.Weapon == evt.ReplacedBy)
                    {
                        point = pickup.transform.position;
                        exchanging = true;
                    }
                    else if ((pickup.transform.position - point).sqrMagnitude < 0.64f)
                    {
                        occupied = true;
                    }
                }
            }

            if (!exchanging && occupied)
            {
                var towardSpot = (_boot.Journey?.Room?.RewardSpot ?? point) - point;
                towardSpot.y = 0f;
                point += towardSpot.sqrMagnitude > 0.25f ? towardSpot.normalized : Vector3.right;
            }
            WeaponPickup.Drop(_boot.Interactions, evt.Dropped, point, _boot.transform);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _interactor.PromptShown -= OnPrompt;
            _interactor.PromptHidden -= ClearFocus;
            _run.Build.Context.Bus.UnsubscribeSource(this);
            ClearFocus();
            _replace?.Close();
            _reward?.Close();
            _build?.Close();
            RewardClosed = null;
        }
    }
}
