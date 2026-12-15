using System.Collections.Generic;
using Shards.Core.Difficulty;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Game.Input;
using Shards.Game.Interaction;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI
{
    public sealed partial class FieldHud
    {
        private readonly List<Door> _doors = new List<Door>();
        private readonly VisualElement _prompt;
        private readonly Label _promptKey, _promptAction;
        private IInteractable _focus;

        private sealed class Door
        {
            public Vector3 Position;
            public VisualElement Anchor, Detail, Direction;
        }

        public void TrackDoor(Vector3 position, RoomPlan plan)
        {
            var anchor = Anchor("hud-door-" + plan.DoorIndex);
            var body = Add(anchor, "fh-plate", "fh-door");
            var hard = plan.Tier == DifficultyTier.Hard;
            body.EnableInClassList("fh-hard", hard);
            var row = Add(body, "fh-row");
            var direction = Add(row, "fh-symbol", "fh-gold");
            SetSymbol(direction, FieldSymbol.Arrow);
            SetSymbol(Add(row, "fh-symbol", "fh-gold"), FieldHudSymbols.Reward(plan));
            var title = Caption(row, UiTheme.HeadingClass, "fh-door-title");
            var key = plan.Reward != RewardCategory.None ? RewardCategories.NameKey(plan.Reward)
                : plan.Function == RoomFunction.Shop ? "trade.market"
                : plan.Function == RoomFunction.Event ? "trade.stall"
                : plan.Function == RoomFunction.Combat ? "room.function.coin"
                : RoomFunctions.NameKey(plan.Function);
            if (plan.Function == RoomFunction.Elite)
                _ui.Text.Set(title, "hud.eliteDoor", new LocArgs { ["reward"] = _boot.Localizer.Get(key) });
            else _ui.Text.Set(title, key);
            Add(row, "fh-divider");
            SetSymbol(Add(row, "fh-symbol", "fh-jade"), FieldSymbol.Meadow);
            SetSymbol(Add(row, "fh-symbol", UiTheme.TextFriendlyClass), FieldHudSymbols.View(plan.ViewMode));
            SetSymbol(Add(row, "fh-symbol", "fh-tier"), hard ? FieldSymbol.Hard : FieldSymbol.Normal);
            var detail = Caption(body, UiTheme.TextClass, "fh-door-detail");
            _ui.Text.Set(detail, "hud.doorDetail", new LocArgs
            {
                ["world"] = _boot.Localizer.Get(_boot.Combat.Content.Worlds.Get(plan.WorldId).NameKey),
                ["view"] = _boot.Localizer.Get(ViewModes.NameKey(plan.ViewMode)),
                ["tier"] = _boot.Localizer.Get(DifficultyTiers.NameKey(plan.Tier)),
            });
            if (plan.Bonus != HardRewardBonus.None)
                _ui.Text.Set(Caption(body, UiTheme.TextClass, "fh-bonus"), HardRewardBonuses.NameKey(plan.Bonus));
            _doors.Add(new Door { Position = position, Anchor = anchor, Detail = detail, Direction = direction });
            Show(anchor, false);
        }

        public void ClearDoors()
        {
            foreach (var door in _doors) door.Anchor.RemoveFromHierarchy();
            _doors.Clear();
            _focus = null;
            Show(_prompt, false);
        }

        private void UpdateInteractions()
        {
            var size = _ui.PanelSize;
            var target = _interactor != null && _boot.Input.Mode == InputMode.Gameplay ? _interactor.Current : null;
            if ((target is UnityEngine.Object obj && obj == null) || (target != null && !target.IsAvailable)) target = null;
            Show(_prompt, target != null);
            if (target != null)
            {
                if (_focus != target) _promptKey.text = _boot.Input.GetBindingDisplayName(_boot.Input.Interact);
                Bind(_promptAction, target.PromptKey);
                var visible = _ui.TryWorldToPanel(target.InteractionPoint, out var at);
                if (!visible || at.x < 0f || at.x > size.x || at.y < 0f || at.y > size.y)
                    at = new Vector2(size.x * 0.5f, size.y * 0.68f);
                Place(_prompt, new Vector2(Mathf.Clamp(at.x, 150f, size.x - 150f), Mathf.Clamp(at.y + 62f, 280f, size.y - 188f)));
            }
            _focus = target;

            var reach = _boot.Tuning.Player.Interaction.Range + 1f;
            var basis = MoveBasis.FromCamera(_boot.MainCamera.transform);
            int left = 0, right = 0;
            foreach (var door in _doors)
            {
                var offset = door.Position - _boot.Combat.Player.Position;
                offset.y = 0f;
                var near = offset.sqrMagnitude <= reach * reach;
                var visible = _ui.TryWorldToPanel(door.Position, out var point)
                    && point.x >= 0 && point.x <= size.x && point.y >= 0 && point.y <= size.y;
                Show(door.Anchor, true);
                Show(door.Detail, near);
                Show(door.Direction, !visible);
                var inset = Mathf.Max(184f, door.Anchor[0].layout.width * 0.5f + 12f);
                if (float.IsNaN(inset)) inset = 184f;
                // 场地侧墙的裂隙可能在视锥外。门牌贴边分行并指向真实方位，不镜像背后的投影。
                if (!visible)
                {
                    var direction = Relative(offset, basis);
                    PointArrow(door.Direction, direction);
                    var onLeft = direction.x < 0f;
                    var line = onLeft ? left++ : right++;
                    point = new Vector2(onLeft ? inset : size.x - inset, size.y * 0.35f + line * 154f);
                }
                else
                {
                    point.x = Mathf.Clamp(point.x, inset, size.x - inset);
                    point.y = Mathf.Clamp(point.y - 94f, 164f, size.y - 254f);
                }
                Place(door.Anchor, point);
            }
        }
    }
}
