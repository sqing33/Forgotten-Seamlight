using System;
using System.Collections.Generic;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Shards.Game.Settings
{
    /// <summary>
    /// 设置与阅读界面的独立焦点导航。只在设置模块内部登记当前界面，
    /// 不修改共享 UiRoot 与输入动作资产：方向键/WASD、手柄十字键与左摇杆移动或调整，回车/空格/手柄 A 确认，手柄 B 返回。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SettingsFocusNavigation : MonoBehaviour
    {
        public static readonly Color FocusColor = new Color(1f, 0.86f, 0.42f, 1f);
        private static readonly Color FocusBackground = new Color(1f, 0.86f, 0.42f, 0.22f);
        private const float FocusBorderWidth = 3f;
        private const float RepeatDelay = 0.4f;
        private const float RepeatInterval = 0.12f;

        private sealed class Target
        {
            public VisualElement Root;
            public Action OnCancel;
            public VisualElement Focused;
        }

        private struct BaseStyle
        {
            public StyleFloat TopWidth;
            public StyleFloat RightWidth;
            public StyleFloat BottomWidth;
            public StyleFloat LeftWidth;
            public StyleColor TopColor;
            public StyleColor RightColor;
            public StyleColor BottomColor;
            public StyleColor LeftColor;
            public StyleColor Background;
        }

        private readonly List<Target> _targets = new List<Target>();
        private readonly Dictionary<VisualElement, bool> _originalFocusable = new Dictionary<VisualElement, bool>();
        private readonly Dictionary<VisualElement, BaseStyle> _originalStyles = new Dictionary<VisualElement, BaseStyle>();
        private Target _active;
        private VisualElement _suspendedFocus;
        private Vector2Int _lastDirection;
        private float _nextRepeatTime;
        private bool _highContrast;

        public VisualElement FocusedElement => _active != null ? _active.Focused : null;

        /// <summary>为真时不响应方向键、确认与返回(键位设置等待玩家按键期间用)。</summary>
        public bool Suspended { get; set; }

        public static SettingsFocusNavigation For(UiRoot ui)
        {
            if (ui == null) throw new ArgumentNullException(nameof(ui));
            var navigation = ui.gameObject.GetComponent<SettingsFocusNavigation>();
            return navigation != null ? navigation : ui.gameObject.AddComponent<SettingsFocusNavigation>();
        }

        /// <summary>登记一个打开中的设置/阅读界面；后登记的界面在上层，优先接收焦点输入。</summary>
        public void Track(VisualElement root, Action onCancel)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            for (var i = 0; i < _targets.Count; i++)
            {
                if (_targets[i].Root != root) continue;
                _targets[i].OnCancel = onCancel;
                return;
            }

            _targets.Add(new Target { Root = root, OnCancel = onCancel });
            root.Query<VisualElement>().ForEach(element =>
            {
                if (!IsControl(element)) return;
                if (!_originalFocusable.ContainsKey(element)) _originalFocusable[element] = element.focusable;
                // 只记录一次未聚焦前的原始样式；高对比度只改变按钮边框色，失焦时在原始样式上重放。
                if (!_originalStyles.ContainsKey(element)) _originalStyles[element] = Capture(element);
                // 交给本组件管理焦点，避免焦点元素同时被引擎的默认提交/方向导航再次触发。
                element.focusable = false;
            });
            _lastDirection = Vector2Int.zero;
        }

        public void Untrack(VisualElement root)
        {
            if (root == null) return;
            for (var i = _targets.Count - 1; i >= 0; i--)
            {
                if (_targets[i].Root != root) continue;
                var target = _targets[i];
                SetFocusVisual(target.Focused, false);
                _targets.RemoveAt(i);
                RestoreControlState(root);
                if (_active == target)
                {
                    _active = null;
                    _lastDirection = Vector2Int.zero;
                }
            }
        }

        /// <summary>阅读呈现重新覆盖了控件样式后，记录对比度并保住当前焦点的可见样式与原始底色。</summary>
        public void RefreshActiveVisual(bool highContrast)
        {
            _highContrast = highContrast;
            if (_active == null || _active.Focused == null) return;
            SetFocusVisual(_active.Focused, true);
        }

        public static void RefreshVisuals(UiRoot ui, bool highContrast)
        {
            if (ui == null) return;
            var navigation = ui.gameObject.GetComponent<SettingsFocusNavigation>();
            if (navigation != null) navigation.RefreshActiveVisual(highContrast);
        }

        private void RestoreControlState(VisualElement root)
        {
            var stale = new List<VisualElement>();
            root.Query<VisualElement>().ForEach(element =>
            {
                if (_originalFocusable.TryGetValue(element, out var original))
                {
                    if (element.panel != null) element.focusable = original;
                    stale.Add(element);
                }
                if (_originalStyles.ContainsKey(element)) _originalStyles.Remove(element);
            });
            foreach (var element in stale) _originalFocusable.Remove(element);
        }

        private static bool IsControl(VisualElement element) => element is Button || element is Toggle || element is Slider;

        private void Update()
        {
            if (Suspended)
            {
                // 等待按键期间先收起焦点框,免得看起来像是在另一项上改键;恢复后框回到原来那一项。
                if (_active != null && _active.Focused != null)
                {
                    SetFocusVisual(_active.Focused, false);
                    _suspendedFocus = _active.Focused;
                }

                return;
            }

            if (_suspendedFocus != null)
            {
                if (_active != null && _active.Focused == _suspendedFocus)
                {
                    SetFocusVisual(_suspendedFocus, true);
                }

                _suspendedFocus = null;
            }

            var active = ResolveActive();
            if (active != _active)
            {
                if (_active != null) SetFocusVisual(_active.Focused, false);
                _active = active;
                _lastDirection = Vector2Int.zero;
            }

            if (_active == null) return;

            var controls = CollectControls(_active.Root);
            if (controls.Count == 0)
            {
                SetFocusVisual(_active.Focused, false);
                _active.Focused = null;
                return;
            }

            if (_active.Focused == null || !controls.Contains(_active.Focused))
            {
                SetFocusVisual(_active.Focused, false);
                _active.Focused = controls[0];
                SetFocusVisual(_active.Focused, true);
            }

            var direction = ReadDirection(out var submit, out var cancel);
            if (cancel)
            {
                _active.OnCancel?.Invoke();
                return;
            }

            if (direction != _lastDirection)
            {
                _lastDirection = direction;
                _nextRepeatTime = Time.unscaledTime + RepeatDelay;
                if (direction != Vector2Int.zero) HandleDirection(_active, controls, direction);
            }
            else if (direction != Vector2Int.zero && Time.unscaledTime >= _nextRepeatTime)
            {
                _nextRepeatTime = Time.unscaledTime + RepeatInterval;
                HandleDirection(_active, controls, direction);
            }

            if (submit && _active != null && _targets.Contains(_active) && _active.Focused != null)
            {
                Activate(_active.Focused);
            }
        }

        private Target ResolveActive()
        {
            for (var i = _targets.Count - 1; i >= 0; i--)
            {
                var target = _targets[i];
                if (target.Root == null || target.Root.panel == null) continue;
                if (target.Root.resolvedStyle.display == DisplayStyle.None) continue;
                return target;
            }
            return null;
        }

        private static List<VisualElement> CollectControls(VisualElement root)
        {
            var list = new List<VisualElement>();
            root.Query<VisualElement>().ForEach(element =>
            {
                if (!IsControl(element) || !element.enabledSelf) return;
                var style = element.resolvedStyle;
                if (style.display == DisplayStyle.None || style.visibility == Visibility.Hidden) return;
                var bound = element.worldBound;
                if (bound.width <= 0f || bound.height <= 0f) return;
                list.Add(element);
            });
            return list;
        }

        private static Vector2Int ReadDirection(out bool submit, out bool cancel)
        {
            submit = false;
            cancel = false;
            var horizontal = 0f;
            var vertical = 0f;

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed) vertical += 1f;
                if (keyboard.downArrowKey.isPressed || keyboard.sKey.isPressed) vertical -= 1f;
                if (keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed) horizontal -= 1f;
                if (keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed) horizontal += 1f;
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame) submit = true;
            }

            var gamepad = Gamepad.current;
            if (gamepad != null)
            {
                if (gamepad.dpad.up.isPressed) vertical += 1f;
                if (gamepad.dpad.down.isPressed) vertical -= 1f;
                if (gamepad.dpad.left.isPressed) horizontal -= 1f;
                if (gamepad.dpad.right.isPressed) horizontal += 1f;
                var stick = gamepad.leftStick.ReadValue();
                if (stick.sqrMagnitude > 0.25f)
                {
                    if (Mathf.Abs(stick.x) >= Mathf.Abs(stick.y)) horizontal += Mathf.Sign(stick.x);
                    else vertical += Mathf.Sign(stick.y);
                }
                if (gamepad.buttonSouth.wasPressedThisFrame) submit = true;
                if (gamepad.buttonEast.wasPressedThisFrame) cancel = true;
            }

            // 屏幕坐标里 y 向下增大：按“上”得到 y = -1，按“下”得到 y = +1，与 worldBound 的方向一致。
            if (vertical != 0f) return new Vector2Int(0, vertical > 0f ? -1 : 1);
            if (horizontal != 0f) return new Vector2Int(horizontal > 0f ? 1 : -1, 0);
            return Vector2Int.zero;
        }

        private void HandleDirection(Target target, List<VisualElement> controls, Vector2Int direction)
        {
            var current = target.Focused;
            if (current is Slider slider && direction.x != 0)
            {
                var step = Mathf.Max((slider.highValue - slider.lowValue) * 0.05f, 0.01f);
                slider.value = Mathf.Clamp(slider.value + direction.x * step, slider.lowValue, slider.highValue);
                return;
            }
            if (current is Toggle toggle && direction.x != 0)
            {
                toggle.value = direction.x > 0;
                return;
            }

            var next = FindCandidate(controls, current, direction);
            if (next == null || next == current) return;
            SetFocusVisual(current, false);
            target.Focused = next;
            SetFocusVisual(next, true);
        }

        private static VisualElement FindCandidate(List<VisualElement> controls, VisualElement current, Vector2Int direction)
        {
            var origin = current.worldBound.center;
            VisualElement best = null;
            var bestScore = float.MaxValue;
            foreach (var control in controls)
            {
                if (control == current) continue;
                var point = control.worldBound.center;
                var dx = point.x - origin.x;
                var dy = point.y - origin.y;
                float along;
                float across;
                if (direction.y != 0)
                {
                    along = dy * direction.y;
                    across = Mathf.Abs(dx);
                }
                else
                {
                    along = dx * direction.x;
                    across = Mathf.Abs(dy);
                }
                if (along <= 1f) continue;
                var score = along + across * 0.1f;
                if (score >= bestScore) continue;
                bestScore = score;
                best = control;
            }
            return best;
        }

        private static void Activate(VisualElement element)
        {
            if (element is Button button)
            {
                using (var evt = new NavigationSubmitEvent())
                {
                    evt.target = button;
                    button.SendEvent(evt);
                }
                return;
            }
            if (element is Toggle toggle)
            {
                toggle.value = !toggle.value;
            }
        }

        private void SetFocusVisual(VisualElement element, bool focused)
        {
            if (element == null) return;
            if (focused)
            {
                element.style.borderTopWidth = FocusBorderWidth;
                element.style.borderRightWidth = FocusBorderWidth;
                element.style.borderBottomWidth = FocusBorderWidth;
                element.style.borderLeftWidth = FocusBorderWidth;
                element.style.borderTopColor = FocusColor;
                element.style.borderRightColor = FocusColor;
                element.style.borderBottomColor = FocusColor;
                element.style.borderLeftColor = FocusColor;
                if (!(element is Button)) element.style.backgroundColor = FocusBackground;
                return;
            }

            if (!_originalStyles.TryGetValue(element, out var baseStyle)) return;
            Restore(element, baseStyle);
            if (_highContrast && element is Button)
            {
                // 失焦后重新套上高对比度的白边，不把焦点色误记为原始底色。
                element.style.borderTopColor = Color.white;
                element.style.borderRightColor = Color.white;
                element.style.borderBottomColor = Color.white;
                element.style.borderLeftColor = Color.white;
            }
        }

        private static BaseStyle Capture(VisualElement element)
        {
            var style = element.style;
            return new BaseStyle
            {
                TopWidth = style.borderTopWidth,
                RightWidth = style.borderRightWidth,
                BottomWidth = style.borderBottomWidth,
                LeftWidth = style.borderLeftWidth,
                TopColor = style.borderTopColor,
                RightColor = style.borderRightColor,
                BottomColor = style.borderBottomColor,
                LeftColor = style.borderLeftColor,
                Background = style.backgroundColor,
            };
        }

        private static void Restore(VisualElement element, BaseStyle baseStyle)
        {
            var style = element.style;
            style.borderTopWidth = baseStyle.TopWidth;
            style.borderRightWidth = baseStyle.RightWidth;
            style.borderBottomWidth = baseStyle.BottomWidth;
            style.borderLeftWidth = baseStyle.LeftWidth;
            style.borderTopColor = baseStyle.TopColor;
            style.borderRightColor = baseStyle.RightColor;
            style.borderBottomColor = baseStyle.BottomColor;
            style.borderLeftColor = baseStyle.LeftColor;
            style.backgroundColor = baseStyle.Background;
        }
    }
}
