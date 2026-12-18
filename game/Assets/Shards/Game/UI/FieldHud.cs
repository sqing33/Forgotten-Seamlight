using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Difficulty;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Core.Weapons;
using Shards.Game.Boot;
using Shards.Game.Enemies;
using Shards.Game.Interaction;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Shards.Game.UI
{
    /// <summary>一局一个 HUD。只读规则状态；投影、冷却、预告与战斗共享游戏时间。</summary>
    public sealed partial class FieldHud : IDisposable
    {
        private const string ResourcePath = "UI/Screens/FieldHud";
        private readonly GameBootstrap _boot;
        private readonly UiRoot _ui;
        private readonly EnemyCombatDirector _enemies;
        private readonly Shards.Core.Events.CombatEventBus _bus;
        private readonly VisualElement _hud, _world, _crosshair, _cursor, _healthFill, _magazine;
        private readonly VisualElement _wind, _direction, _forecast, _nextDirection, _viewSymbol;
        private readonly Label _healthValue, _magazineCaption, _windCaption, _countdown, _inkCaption;
        private readonly StatusRow _playerStatus;
        private readonly List<WeaponSlot> _weapons = new List<WeaponSlot>();
        private readonly List<SkillSlot> _skills = new List<SkillSlot>();
        private RoomPlan _room;
        private ViewMode _mode;
        private FieldSymbol _viewIcon;
        private Interactor _interactor;
        private (int left, int capacity, int tenths, string key) _shownMagazine;
        private int _hp = -1, _maxHp, _tenths;
        private bool _disposed, _hidCursor;

        public FieldHud(GameBootstrap boot)
        {
            _boot = boot;
            _ui = boot.Ui;
            _enemies = boot.Enemies;
            var sheet = Resources.Load<StyleSheet>(ResourcePath);
            if (sheet == null) throw new InvalidOperationException(ResourcePath + ".uss");
            _hud = _ui.LoadTree(ResourcePath);
            _hud.Query().ForEach(element => element.pickingMode = PickingMode.Ignore);
            _world = new VisualElement { name = "field-world", pickingMode = PickingMode.Ignore };
            Mount(_world, UiLayer.World, sheet);
            Mount(_hud, UiLayer.Hud, sheet);

            _crosshair = _hud.Q("hud-crosshair");
            _cursor = _hud.Q("hud-cursor");
            _healthValue = _hud.Q<Label>("hud-health-value");
            _healthFill = _hud.Q("hud-health-fill");
            _playerStatus = new StatusRow(_ui.Text, _hud.Q("hud-player-status"));
            _magazine = _hud.Q("hud-magazine");
            _magazineCaption = _hud.Q<Label>("hud-magazine-caption");
            _wind = _hud.Q("hud-wind");
            _windCaption = _hud.Q<Label>("hud-wind-caption");
            _direction = _hud.Q("hud-direction");
            _forecast = _hud.Q("hud-forecast");
            _nextDirection = _hud.Q("hud-next-direction");
            _countdown = _hud.Q<Label>("hud-countdown");
            _inkCaption = _hud.Q<Label>("hud-ink");
            _viewSymbol = _hud.Q("hud-view-symbol");
            _viewSymbol.generateVisualContent += ctx => FieldHudSymbols.Draw(ctx, _viewIcon);
            SetSymbol(_hud.Q("hud-world-symbol"), FieldSymbol.Meadow);
            SetSymbol(_hud.Q("hud-heart"), FieldSymbol.Heal);
            SetSymbol(_direction, FieldSymbol.Arrow);
            SetSymbol(_nextDirection, FieldSymbol.Arrow);
            _boss = _hud.Q("hud-boss");
            _bossGauge = _hud.Q("hud-boss-gauge");
            _bossFill = _hud.Q("hud-boss-fill");
            _bossStatus = new StatusRow(_ui.Text, _hud.Q("hud-boss-status"));
            _prompt = Anchor("hud-prompt");
            var prompt = Add(_prompt, "fh-row", "fh-plate", "fh-prompt");
            _promptKey = Caption(prompt, "fh-key");
            _promptAction = Caption(prompt, UiTheme.TextClass);
            Show(_hud, false);
            Show(_world, false);

            // 燃烧等持续伤害直接在 Core 里结算，不经过 CombatWorld.HitResolved。
            _bus = boot.Combat.Bus;
            _bus.Subscribe<AfterHitEvent>(OnHit, this);
            _enemies.Warnings.OffscreenCueRaised += OnOffscreen;
            InputSystem.onActionChange += OnActionChange;
        }

        private void Mount(VisualElement tree, UiLayer layer, StyleSheet sheet)
        {
            tree.AddToClassList(UiTheme.ScreenClass);
            tree.styleSheets.Add(sheet);
            _ui.GetLayer(layer).Add(tree);
        }

        public void Refresh(RunState run, Vector3 wind, Vector3 forecast, float warningSeconds, int inkStacks = 0)
        {
            if (_disposed) return;
            var active = run != null && !run.IsEnded && _boot.Combat.Player != null;
            Show(_hud, active);
            Show(_world, active);
            UpdateAim(active ? _boot.Pointer.Indicator : AimIndicator.None);
            if (!active) return;

            if (_interactor == null) _interactor = _boot.Combat.Player.GetComponent<Interactor>();
            var basis = MoveBasis.FromCamera(_boot.MainCamera.transform);
            UpdateRoom(run.CurrentRoom, basis, wind, forecast, warningSeconds);
            UpdateInk(run.CurrentRoom.WorldId == "world.ink", inkStacks);
            UpdateBuild(run.Build);
            UpdateEnemies();
            UpdateDamage();
            UpdateWarnings(basis);
            UpdateInteractions();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            InputSystem.onActionChange -= OnActionChange;
            _bus.UnsubscribeSource(this);
            _enemies.Warnings.OffscreenCueRaised -= OnOffscreen;
            UpdateAim(AimIndicator.None);
            _world.RemoveFromHierarchy();
            _hud.RemoveFromHierarchy();
        }

        private void UpdateAim(AimIndicator indicator)
        {
            var free = indicator == AimIndicator.AimCursor;
            Show(_crosshair, indicator == AimIndicator.Crosshair);
            Show(_cursor, free);
            if (free)
            {
                var p = _boot.Input.Point.ReadValue<Vector2>();
                var size = _ui.PanelSize;
                Place(_cursor, new Vector2(p.x / Mathf.Max(1, Screen.width) * size.x,
                    (1f - p.y / Mathf.Max(1, Screen.height)) * size.y));
            }

            // CursorController 在俯视档默认露出系统指针。只在自绘光标存在时接替它。
            if (Application.isBatchMode) return;
            if (free && UnityEngine.Cursor.visible)
            {
                UnityEngine.Cursor.visible = false;
                _hidCursor = true;
            }
            else if (!free && _hidCursor)
            {
                UnityEngine.Cursor.visible = _boot.Pointer.SystemCursorVisible;
                _hidCursor = false;
            }
        }

        private void UpdateRoom(RoomPlan room, MoveBasis basis, Vector3 wind, Vector3 forecast, float seconds)
        {
            var mode = _boot.Views.Current?.Id switch
            {
                ViewModeId.FirstPerson => ViewMode.FirstPerson,
                ViewModeId.OverTheShoulder => ViewMode.OverShoulder,
                ViewModeId.TopDown3D => ViewMode.TopDown3D,
                ViewModeId.SideScroll25D => ViewMode.SideScroll25D,
                ViewModeId.SideScroll2D => ViewMode.SideScroll2D,
                ViewModeId.TopDown2D => ViewMode.TopDown2D,
                _ => room.ViewMode,
            };
            if (_room != room || _mode != mode)
            {
                if (_room != null && _room != room) ClearEffects();
                _room = room;
                _mode = mode;
                _ui.Text.Set(_hud.Q<Label>("hud-world"), _boot.Combat.Content.Worlds.Get(room.WorldId).NameKey);
                _ui.Text.Set(_hud.Q<Label>("hud-view"), ViewModes.NameKey(mode));
                _viewIcon = FieldHudSymbols.View(mode);
                _viewSymbol.MarkDirtyRepaint();
            }

            var calm = wind.sqrMagnitude < 0.0001f;
            Bind(_windCaption, calm ? "hud.calm" : "hud.wind");
            Show(_direction, !calm);
            if (!calm) PointArrow(_direction, Relative(wind, basis));
            Show(_forecast, seconds > 0f);
            _wind.EnableInClassList("fh-changing", seconds > 0f);
            if (seconds <= 0f) return;
            PointArrow(_nextDirection, Relative(forecast, basis));
            var tenths = Mathf.CeilToInt(seconds * 10f);
            if (_tenths != tenths)
            {
                _tenths = tenths;
                _ui.Text.Set(_countdown, "hud.turn", new LocArgs { ["seconds"] = tenths / 10f });
            }
        }

        private void UpdateInk(bool visible, int stacks)
        {
            Show(_inkCaption, visible);
            if (visible) _ui.Text.Set(_inkCaption, "crossing.hud", new LocArgs
            {
                ["count"] = Mathf.Clamp(stacks, 0, 4), ["percent"] = Mathf.Clamp(stacks, 0, 4) * 10,
            });
        }

        private void UpdateBuild(PlayerBuild build)
        {
            var player = build.Player;
            var hp = Mathf.CeilToInt(player.Health);
            var max = Mathf.CeilToInt(player.MaxHealth);
            if (hp != _hp || max != _maxHp)
            {
                _hp = hp;
                _maxHp = max;
                _ui.Text.Set(_healthValue, "hud.healthValue", new LocArgs { ["hp"] = hp, ["max"] = max });
            }
            var fraction = player.Health / player.MaxHealth;
            Fill(_healthFill, fraction);
            _healthFill.EnableInClassList("fh-low", fraction < 0.25f);
            _playerStatus.Refresh(player);

            var input = _boot.Input;
            var slots = build.Weapons.Slots;
            for (var i = 0; i < slots.Count; i++)
            {
                if (i == _weapons.Count)
                {
                    var plate = Add(_hud.Q("hud-weapons"), "fh-plate", "fh-row", "fh-weapon");
                    plate.name = "hud-weapon-" + i;
                    var slot = new WeaponSlot { Plate = plate, Key = Caption(plate, "fh-key") };
                    slot.Key.text = input.GetBindingDisplayName(input.WeaponSlots[i]);
                    var symbol = Add(plate, "fh-symbol");
                    symbol.generateVisualContent += ctx => FieldHudSymbols.Draw(ctx, slot.Icon);
                    slot.Name = Caption(plate, UiTheme.TextClass);
                    _weapons.Add(slot);
                }
                var view = _weapons[i];
                var weapon = slots[i];
                Show(view.Plate, weapon != null);
                if (weapon == null) continue;
                if (weapon != view.Weapon)
                {
                    view.Weapon = weapon;
                    view.Icon = weapon.Gun == null ? FieldSymbol.Sword : FieldSymbol.Gun;
                    view.Plate[1].MarkDirtyRepaint();
                    _ui.Text.Set(view.Name, weapon.Def.NameKey);
                }
                view.Plate.EnableInClassList("fh-held", weapon.IsHeld);
                view.Name.EnableInClassList("fh-gold", weapon.IsHeld);
            }

            var held = build.Weapons.Held;
            var magazine = held?.Gun?.Magazine;
            Show(_magazine, magazine != null);
            if (magazine != null)
            {
                var tenths = magazine.IsReloading ? Mathf.Max(1, Mathf.CeilToInt(magazine.ReloadRemaining * 10f)) : 0;
                var key = input.GetBindingDisplayName(input.Reload);
                var current = (magazine.Remaining, magazine.Capacity, tenths, key);
                if (_shownMagazine != current)
                {
                    _shownMagazine = current;
                    _ui.Text.Set(_magazineCaption, magazine.IsReloading ? "hud.reloading" : "hud.magazine", new LocArgs
                    {
                        ["left"] = magazine.Remaining, ["capacity"] = magazine.Capacity,
                        ["seconds"] = tenths / 10f, ["key"] = key,
                    });
                    _magazineCaption.EnableInClassList("fh-gold", magazine.IsReloading);
                }
            }

            Skill(0, "weapon.action.skill", held?.SkillCooldown, held?.Gun == null ? FieldSymbol.Sword : FieldSymbol.Gun);
            for (var i = 0; i < build.Skills.SlotCount; i++)
            {
                var skill = build.Skills.Get(i);
                Skill(i + 1, skill?.Def.NameKey ?? "item.kind.skill", build.Skills.CooldownOf(i),
                    skill?.Def.Id == "skill.flying_blade" ? FieldSymbol.Sword : FieldSymbol.Skill);
            }
        }

        private void Skill(int index, string nameKey, Cooldown cooldown, FieldSymbol symbol)
        {
            if (index == _skills.Count)
            {
                var plate = Add(_hud.Q("hud-skills"), "fh-plate", "fh-skill");
                plate.name = "hud-skill-" + index;
                var row = Add(plate, "fh-row");
                var slot = new SkillSlot
                {
                    Plate = plate, Key = Caption(row, "fh-key"), Name = Caption(row, UiTheme.TextClass),
                    Icon = Add(row, "fh-symbol"), Value = Caption(plate, UiTheme.TextClass, "fh-skill-value"),
                };
                slot.Key.text = SkillBinding(index);
                slot.Icon.generateVisualContent += ctx => FieldHudSymbols.Draw(ctx, slot.Symbol, slot.Progress);
                _skills.Add(slot);
            }

            var view = _skills[index];
            Bind(view.Name, nameKey);
            var progress = cooldown == null ? -1f : Mathf.Round(cooldown.Progress * 100f) / 100f;
            if (view.Symbol != symbol || progress != view.Progress)
            {
                view.Symbol = symbol;
                view.Progress = progress;
                view.Icon.MarkDirtyRepaint();
            }
            var tenths = cooldown == null ? -1 : Mathf.CeilToInt(cooldown.Remaining * 10f);
            if (tenths == view.Tenths) return;
            view.Tenths = tenths;
            view.Plate.EnableInClassList("fh-ready", tenths == 0);
            view.Plate.EnableInClassList("fh-empty", tenths < 0);
            if (tenths > 0) _ui.Text.Set(view.Value, "hud.cooldown", new LocArgs { ["seconds"] = tenths / 10f });
            else Bind(view.Value, tenths == 0 ? "hud.ready" : "hud.empty");
        }

        private string SkillBinding(int index)
        {
            var input = _boot.Input;
            return input.GetBindingDisplayName(index == 0 ? input.WeaponSkill : index == 1 ? input.ActiveSkill1 : input.ActiveSkill2);
        }

        private void OnActionChange(object action, InputActionChange change)
        {
            if (change != InputActionChange.BoundControlsChanged) return;
            var input = _boot.Input;
            for (var i = 0; i < _weapons.Count; i++) _weapons[i].Key.text = input.GetBindingDisplayName(input.WeaponSlots[i]);
            for (var i = 0; i < _skills.Count; i++) _skills[i].Key.text = SkillBinding(i);
            _promptKey.text = input.GetBindingDisplayName(input.Interact);
        }

        private void Bind(Label label, string key)
        {
            if (_ui.Text.GetKey(label) != key) _ui.Text.Set(label, key);
        }

        private static Vector2 Relative(Vector3 v, MoveBasis basis) =>
            new Vector2(Vector3.Dot(v, basis.Right), -Vector3.Dot(v, basis.Forward)).normalized;

        private static void PointArrow(VisualElement element, Vector2 direction) =>
            element.style.rotate = new Rotate(Angle.Degrees(Mathf.Atan2(direction.x, -direction.y) * Mathf.Rad2Deg));

        private static void Show(VisualElement element, bool visible) =>
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        private static void Place(VisualElement element, Vector2 point) => element.style.translate = new Translate(point.x, point.y);
        private static void Fill(VisualElement element, float fraction) => element.style.width = Length.Percent(100f * Mathf.Clamp01(fraction));
        private static void SetSymbol(VisualElement element, FieldSymbol symbol) =>
            element.generateVisualContent += ctx => FieldHudSymbols.Draw(ctx, symbol);

        private VisualElement Anchor(string name)
        {
            var anchor = new VisualElement { name = name, pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            anchor.AddToClassList("fh-floating");
            _world.Add(anchor);
            return anchor;
        }

        private static VisualElement Add(VisualElement parent, params string[] classes) =>
            Attach(parent, new VisualElement(), classes);
        private static Label Caption(VisualElement parent, params string[] classes) => Attach(parent, new Label(), classes);

        private static T Attach<T>(VisualElement parent, T element, string[] classes) where T : VisualElement
        {
            element.pickingMode = PickingMode.Ignore;
            foreach (var cls in classes) element.AddToClassList(cls);
            parent.Add(element);
            return element;
        }

        private sealed class WeaponSlot
        {
            public VisualElement Plate;
            public Label Key, Name;
            public WeaponInstance Weapon;
            public FieldSymbol Icon;
        }

        private sealed class SkillSlot
        {
            public VisualElement Plate, Icon;
            public Label Key, Name, Value;
            public FieldSymbol Symbol;
            public float Progress = -1f;
            public int Tenths = int.MinValue;
        }
    }
}
