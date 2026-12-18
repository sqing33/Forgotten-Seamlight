using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Enemies;
using Shards.Core.Localization;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI
{
    public sealed partial class FieldHud
    {
        private readonly VisualElement _boss, _bossGauge, _bossFill;
        private readonly StatusRow _bossStatus;
        private EnemyActor _bossActor;
        private readonly Dictionary<EnemyActor, Nameplate> _plates = new Dictionary<EnemyActor, Nameplate>();
        private readonly List<EnemyActor> _removed = new List<EnemyActor>();
        private readonly List<Damage> _damage = new List<Damage>();
        private readonly List<Alert> _alerts = new List<Alert>();
        private int _lane;

        private sealed class Nameplate
        {
            public VisualElement Anchor, Bar, Fill;
            public StatusRow Status;
        }

        private sealed class StatusRow
        {
            private readonly UiText _text;
            private readonly VisualElement _row;

            public StatusRow(UiText text, VisualElement row)
            {
                _text = text;
                _row = row;
            }

            public void Refresh(CombatUnit unit)
            {
                var active = unit.Statuses.Active;
                while (_row.childCount > active.Count) _row.RemoveAt(_row.childCount - 1);
                for (var i = 0; i < active.Count; i++)
                {
                    var status = active[i];
                    if (i < _row.childCount && _row[i].name == status.Id && (int)_row[i].userData == status.Stacks) continue;
                    var badge = i < _row.childCount ? _row[i] : Add(_row, "fh-row", "fh-status");
                    badge.Clear();
                    badge.name = status.Id;
                    badge.userData = status.Stacks;
                    var icon = Add(badge, "fh-symbol");
                    switch (status.Id)
                    {
                        case StatusIds.Burn:
                            icon.AddToClassList(UiTheme.TextWarningClass);
                            SetSymbol(icon, FieldSymbol.Fire);
                            break;
                        case StatusIds.Freeze:
                            icon.AddToClassList(UiTheme.TextFriendlyClass);
                            SetSymbol(icon, FieldSymbol.Frost);
                            break;
                        case StatusIds.Shock:
                            icon.AddToClassList(UiTheme.TextFriendlyClass);
                            SetSymbol(icon, FieldSymbol.Shock);
                            break;
                        case StatusIds.Poison:
                            icon.AddToClassList(UiTheme.TextPositiveClass);
                            SetSymbol(icon, FieldSymbol.Poison);
                            break;
                        default:
                            icon.AddToClassList("fh-gold");
                            SetSymbol(icon, FieldSymbol.Stagger);
                            break;
                    }
                    _text.Set(Caption(badge, UiTheme.TextClass, UiTheme.TextSmallClass), "hud.stacks",
                        new LocArgs { ["status"] = _text.Localizer.Get(status.Def.NameKey), ["count"] = status.Stacks });
                }
            }
        }

        private void UpdateEnemies()
        {
            EnemyActor boss = null;
            var enemies = _enemies.Enemies;
            for (var i = 0; i < enemies.Count; i++)
            {
                var enemy = enemies[i];
                if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled) continue;
                if (enemy.IsBoss)
                {
                    boss = enemy;
                    continue;
                }
                if (!_plates.TryGetValue(enemy, out var plate))
                {
                    plate = CreatePlate(enemy);
                    _plates.Add(enemy, plate);
                }
                var bar = enemy.HealthBarVisible || enemy.IsElite || enemy.HealthFraction < 1f;
                var shown = bar || enemy.Unit.Statuses.Active.Count > 0;
                var head = enemy.Center + (enemy.Center - enemy.Position);
                if (!shown || !_ui.TryWorldToPanel(head, out var point))
                {
                    Show(plate.Anchor, false);
                    continue;
                }
                Show(plate.Anchor, true);
                Show(plate.Bar, bar);
                Fill(plate.Fill, enemy.HealthFraction);
                plate.Status.Refresh(enemy.Unit);
                var lift = _mode == Shards.Core.Difficulty.ViewMode.TopDown2D ? 52f : 20f;
                point.y = Mathf.Max(46f, point.y - lift - (enemy.IsElite ? 18f : 0f));
                Place(plate.Anchor, point);
            }

            foreach (var pair in _plates)
            {
                if (pair.Key == null || pair.Key.IsDead || !pair.Key.isActiveAndEnabled)
                {
                    pair.Value.Anchor.RemoveFromHierarchy();
                    _removed.Add(pair.Key);
                }
            }
            foreach (var enemy in _removed) _plates.Remove(enemy);
            _removed.Clear();
            Show(_boss, boss != null);
            if (boss == null)
            {
                _bossActor = null;
                return;
            }
            if (boss != _bossActor)
            {
                _bossActor = boss;
                _ui.Text.Set(_hud.Q<Label>("hud-boss-name"), boss.Def.NameKey);
                while (_bossGauge.childCount > 1) _bossGauge.RemoveAt(_bossGauge.childCount - 1);
                var phases = boss.Def.Boss.Phases;
                for (var i = 1; i < phases.Count; i++)
                    Add(_bossGauge, "fh-phase").style.left = Length.Percent(phases[i].HealthThreshold * 100f);
            }
            Fill(_bossFill, boss.HealthFraction);
            _bossStatus.Refresh(boss.Unit);
        }

        private Nameplate CreatePlate(EnemyActor enemy)
        {
            var anchor = Anchor("hud-enemy-" + enemy.Unit.Id);
            var root = Add(anchor, "fh-nameplate");
            var statuses = new StatusRow(_ui.Text, Add(root, "fh-row"));
            if (enemy.IsElite)
            {
                var badges = Add(root, "fh-row");
                var elite = Add(badges, "fh-row", "fh-status");
                _ui.Text.Set(Caption(elite, UiTheme.TextClass, UiTheme.TextSmallClass, "fh-gold"), "room.function.elite");
                foreach (var id in enemy.Affixes)
                {
                    var def = _boot.Combat.Content.Affixes.Get(id);
                    var badge = Add(badges, "fh-row", "fh-status");
                    badge.name = id;
                    SetSymbol(Add(badge, "fh-symbol", "fh-gold"), def.Behavior switch
                    {
                        ShieldAffix.BehaviorId => FieldSymbol.Shield,
                        SplitAffix.BehaviorId => FieldSymbol.Split,
                        SwiftAffix.BehaviorId => FieldSymbol.Swift,
                        LeechAffix.BehaviorId => FieldSymbol.Leech,
                        ElementalAffix.BehaviorId => FieldSymbol.Elemental,
                        SummonAffix.BehaviorId => FieldSymbol.Summon,
                        _ => FieldSymbol.Blast,
                    });
                    _ui.Text.Set(Caption(badge, UiTheme.TextClass, UiTheme.TextSmallClass), def.NameKey);
                }
            }
            var bar = Add(root, "fh-track");
            bar.EnableInClassList("fh-elite", enemy.IsElite);
            return new Nameplate { Anchor = anchor, Bar = bar, Fill = Add(bar, "fh-enemy-fill"), Status = statuses };
        }

        private sealed class Damage
        {
            public VisualElement Anchor;
            public Vector3 Point;
            public float Start, Offset;
            public bool Player;
        }

        private void OnHit(AfterHitEvent evt)
        {
            if (!_boot.Settings.DamageNumbersEnabled || !evt.Result.DealtDamage) return;
            var target = CombatWorld.ActorOf(evt.Hit.Target);
            if (target == null) return;
            var anchor = Anchor("hud-damage");
            var label = Caption(anchor, UiTheme.HeadingClass, "fh-number");
            var value = Mathf.Max(1, Mathf.RoundToInt(evt.Result.Damage));
            var kind = evt.Result.NumberKind;
            if (kind == DamageNumberKind.Normal)
            {
                label.text = value.ToString();
            }
            else
            {
                var (style, key) = kind switch
                {
                    DamageNumberKind.Crit => ("fh-crit", "hud.crit"),
                    DamageNumberKind.WeakPoint => ("fh-weak", "hud.weak"),
                    _ => ("fh-status-hit", "hud.statusDamage"),
                };
                label.AddToClassList(style);
                _ui.Text.Set(label, key, new LocArgs { ["value"] = value });
            }
            _damage.Add(new Damage
            {
                Anchor = anchor, Point = target.Center, Start = _boot.Combat.Elapsed,
                Offset = ((_lane++ % 4) - 1.5f) * 106f, Player = target == _boot.Combat.Player,
            });
            Show(anchor, false);
        }

        private void UpdateDamage()
        {
            for (var i = _damage.Count - 1; i >= 0; i--)
            {
                var hit = _damage[i];
                var t = (_boot.Combat.Elapsed - hit.Start) / 0.85f;
                if (t >= 1f || !_boot.Settings.DamageNumbersEnabled)
                {
                    hit.Anchor.RemoveFromHierarchy();
                    _damage.RemoveAt(i);
                    continue;
                }
                var visible = _ui.TryWorldToPanel(hit.Point, out var position);
                if (hit.Player && (!visible || _mode == Shards.Core.Difficulty.ViewMode.FirstPerson))
                {
                    position = new Vector2(182f, _ui.PanelSize.y - 156f);
                    visible = true;
                }
                Show(hit.Anchor, visible);
                if (!visible) continue;
                position += new Vector2(hit.Offset * (1f + t * 0.35f), -25f - 90f * t);
                Place(hit.Anchor, position);
                hit.Anchor.style.opacity = Mathf.Clamp01((1f - t) * 3f);
            }
        }

        private sealed class Alert
        {
            public CombatActor Source;
            public EnemyWarning Warning;
            public VisualElement Anchor, Arrow;
        }

        private void OnOffscreen(EnemyOffscreenCue cue)
        {
            // Show 先登记预警再同步派发方向事件，取当前预警可准确跟随取消和暂停。
            var active = _enemies.Warnings.Active;
            if (active.Count != 0) TrackAlert(cue.Source, active[active.Count - 1]);
        }

        private void TrackAlert(CombatActor source, EnemyWarning warning)
        {
            foreach (var active in _alerts) if (active.Warning == warning) return;
            var anchor = Anchor("hud-offscreen");
            var arrow = Add(anchor, "fh-alert");
            SetSymbol(arrow, FieldSymbol.Arrow);
            _alerts.Add(new Alert { Source = source, Warning = warning, Anchor = anchor, Arrow = arrow });
        }

        private void UpdateWarnings(MoveBasis basis)
        {
            var warnings = _enemies.Warnings;
            var planar = _mode == Shards.Core.Difficulty.ViewMode.TopDown2D;
            // 起手时在画面里、后来被玩家转出视野的射手，同样要提示。
            if (!planar)
            {
                var enemies = _enemies.Enemies;
                for (var i = 0; i < enemies.Count; i++)
                {
                    var enemy = enemies[i];
                    if (enemy != null && enemy.CurrentWarning != null && !enemy.CurrentWarning.IsFinished
                        && enemy.CurrentAttack != null && EnemyAttackGeometry.DeliveryOf(enemy.CurrentAttack) == EnemyWarningDelivery.Ranged
                        && warnings.IsOffscreen(enemy.Center)) TrackAlert(enemy.Actor, enemy.CurrentWarning);
                }
            }
            for (var i = _alerts.Count - 1; i >= 0; i--)
            {
                var alert = _alerts[i];
                if (alert.Source == null || alert.Source.IsDead || alert.Warning.IsFinished)
                {
                    alert.Anchor.RemoveFromHierarchy();
                    _alerts.RemoveAt(i);
                    continue;
                }
                Show(alert.Anchor, !planar && warnings.IsOffscreen(alert.Source.Center));
                var direction = Relative(alert.Source.Center - _boot.Combat.Player.Center, basis);
                var center = _ui.PanelSize * 0.5f;
                Place(alert.Anchor, center + direction * (center.y * 0.61f));
                PointArrow(alert.Arrow, direction);
            }
        }

        private void ClearEffects()
        {
            foreach (var hit in _damage) hit.Anchor.RemoveFromHierarchy();
            foreach (var alert in _alerts) alert.Anchor.RemoveFromHierarchy();
            _damage.Clear();
            _alerts.Clear();
        }
    }
}
