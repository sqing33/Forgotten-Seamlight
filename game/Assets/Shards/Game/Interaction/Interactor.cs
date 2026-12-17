using System;
using Shards.Game.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Shards.Game.Interaction
{
    /// <summary>交互的调节数值。</summary>
    public sealed class InteractionConfig
    {
        /// <summary>交互范围:角色与可交互物的水平距离上限(米)。</summary>
        public float Range = 2.2f;

        /// <summary>高度差超过这个值的不算在范围内(米)。</summary>
        public float VerticalReach = 2f;

        /// <summary>"面对"的判定:可交互物与角色正面的夹角不超过这个值(度)。</summary>
        public float FacingHalfAngle = 40f;

        /// <summary>换目标的迟滞(米):别的目标要比当前目标近这么多才换,避免两个目标距离相近时来回跳。</summary>
        public float SwitchHysteresis = 0.15f;
    }

    /// <summary>
    /// 玩家身上的交互器(player-character 规格"交互"):
    /// 每帧在范围内选出一个交互目标——角色面对的优先,否则取最近的——并让它标示自己;
    /// 目标变化时发出提示事件(界面据此显示或隐藏交互提示);按下交互键时只与当前目标互动。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Interactor : MonoBehaviour
    {
        private PlayerCharacter _character;
        private InteractionRegistry _registry;
        private InteractionConfig _config;

        /// <summary>选中了新的交互目标:界面显示提示。</summary>
        public event Action<InteractionPrompt> PromptShown;

        /// <summary>范围内不再有交互目标:界面隐藏提示。</summary>
        public event Action PromptHidden;

        /// <summary>玩家与某个目标完成了一次互动。</summary>
        public event Action<IInteractable> Interacted;

        /// <summary>当前的交互目标;没有时为空。同一时刻至多一个。</summary>
        public IInteractable Current { get; private set; }

        /// <summary>当前应该显示的提示;没有交互目标时为空。</summary>
        public InteractionPrompt? CurrentPrompt { get; private set; }

        public PlayerCharacter Character => _character;

        internal void Initialize(PlayerCharacter character, InteractionRegistry registry, InteractionConfig config)
        {
            _character = character;
            _registry = registry;
            _config = config;
            InputSystem.onActionChange += OnBindingsChanged;
        }

        private void OnDestroy() => InputSystem.onActionChange -= OnBindingsChanged;

        /// <summary>交互键被重绑后,当前提示里的按键名跟着换成新键(目标没变,不重新发出提示事件)。</summary>
        private void OnBindingsChanged(object action, InputActionChange change)
        {
            if (change != InputActionChange.BoundControlsChanged || Current == null || _character == null)
            {
                return;
            }

            CurrentPrompt = new InteractionPrompt(Current, Current.PromptKey, _character.Input.GetBindingDisplayName(_character.Input.Interact));
        }

        private void Update()
        {
            if (_character == null)
            {
                return;
            }

            SetCurrent(Select());

            if (Current != null && _character.Input.Mode == Input.InputMode.Gameplay && _character.Input.Interact.WasPressedThisFrame())
            {
                var target = Current;
                target.Interact(this);
                Interacted?.Invoke(target);
                // 互动之后目标可能已经不可用(拾取、一次性的恢复点),立刻重新选择。
                SetCurrent(Select());
            }
        }

        private void OnDisable() => SetCurrent(null);

        private IInteractable Select()
        {
            var origin = _character.Position;
            var facing = _character.Facing;
            IInteractable best = null;
            var bestFaced = false;
            var bestDistance = float.PositiveInfinity;

            var items = _registry.Items;
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (!IsAlive(item) || !item.IsAvailable)
                {
                    continue;
                }

                var offset = item.InteractionPoint - origin;
                if (Mathf.Abs(offset.y) > _config.VerticalReach)
                {
                    continue;
                }

                offset.y = 0f;
                var distance = offset.magnitude;
                if (distance > _config.Range)
                {
                    continue;
                }

                // 站在可交互物正上方时没有方向可言,算作面对。
                var faced = distance < 1e-3f || Vector3.Angle(facing, offset) <= _config.FacingHalfAngle;
                // 当前目标占一点便宜,别的目标要明显更近才换。
                var score = ReferenceEquals(item, Current) ? distance - _config.SwitchHysteresis : distance;
                if (best == null || (faced && !bestFaced) || (faced == bestFaced && score < bestDistance))
                {
                    best = item;
                    bestFaced = faced;
                    bestDistance = score;
                }
            }

            return best;
        }

        private void SetCurrent(IInteractable next)
        {
            if (ReferenceEquals(next, Current))
            {
                return;
            }

            var previous = Current;
            Current = next;
            if (IsAlive(previous))
            {
                previous.SetFocused(false);
            }

            if (next == null)
            {
                CurrentPrompt = null;
                PromptHidden?.Invoke();
                return;
            }

            next.SetFocused(true);
            var prompt = new InteractionPrompt(next, next.PromptKey, _character.Input.GetBindingDisplayName(_character.Input.Interact));
            CurrentPrompt = prompt;
            PromptShown?.Invoke(prompt);
        }

        private static bool IsAlive(IInteractable item)
        {
            if (item == null)
            {
                return false;
            }

            // 已经被销毁的场景物体。
            return !(item is UnityEngine.Object unityObject) || unityObject != null;
        }
    }
}
