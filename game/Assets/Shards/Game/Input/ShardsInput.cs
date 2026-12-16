using System;
using System.Collections.Generic;
using Shards.Core.Localization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Shards.Game.Input
{
    /// <summary>当前生效的动作表(design.md D18)。</summary>
    public enum InputMode
    {
        /// <summary>界面动作表:主菜单与任何暂停类界面。鼠标释放。</summary>
        Ui = 0,

        /// <summary>战斗动作表。鼠标是否锁定由当前视角档位决定。</summary>
        Gameplay = 1,
    }

    /// <summary>
    /// 输入动作资产的运行时实例(design.md D18):游戏代码从这里拿语义动作,不关心具体按键。
    /// 同一时刻只有一张动作表生效,由 <see cref="SetMode"/> 切换。
    /// </summary>
    /// <remarks>
    /// 资产从 Resources 读出后先复制一份再使用:启用状态和以后的绑定覆盖都只落在这份实例上,
    /// 不会写回资产对象(编辑器里进入播放不重载域,资产对象会跨多次播放保留)。
    /// </remarks>
    public sealed class ShardsInput : IDisposable
    {
        private readonly InputActionAsset _asset;
        private readonly InputActionMap _gameplay;
        private readonly InputActionMap _ui;
        private bool _disposed;

        private ShardsInput(InputActionAsset asset)
        {
            _asset = asset;
            _gameplay = asset.FindActionMap(InputNames.GameplayMap, true);
            _ui = asset.FindActionMap(InputNames.UiMap, true);

            Move = _gameplay.FindAction(InputNames.Gameplay.Move, true);
            Look = _gameplay.FindAction(InputNames.Gameplay.Look, true);
            Point = _gameplay.FindAction(InputNames.Gameplay.Point, true);
            PrimaryAttack = _gameplay.FindAction(InputNames.Gameplay.PrimaryAttack, true);
            WeaponAction = _gameplay.FindAction(InputNames.Gameplay.WeaponAction, true);
            WeaponSkill = _gameplay.FindAction(InputNames.Gameplay.WeaponSkill, true);
            Reload = _gameplay.FindAction(InputNames.Gameplay.Reload, true);
            ActiveSkill1 = _gameplay.FindAction(InputNames.Gameplay.ActiveSkill1, true);
            ActiveSkill2 = _gameplay.FindAction(InputNames.Gameplay.ActiveSkill2, true);
            Dodge = _gameplay.FindAction(InputNames.Gameplay.Dodge, true);
            Jump = _gameplay.FindAction(InputNames.Gameplay.Jump, true);
            PreviousWeapon = _gameplay.FindAction(InputNames.Gameplay.PreviousWeapon, true);
            NextWeapon = _gameplay.FindAction(InputNames.Gameplay.NextWeapon, true);
            WeaponSlots = new[]
            {
                _gameplay.FindAction(InputNames.Gameplay.WeaponSlot1, true),
                _gameplay.FindAction(InputNames.Gameplay.WeaponSlot2, true),
                _gameplay.FindAction(InputNames.Gameplay.WeaponSlot3, true),
                _gameplay.FindAction(InputNames.Gameplay.WeaponSlot4, true),
            };
            Interact = _gameplay.FindAction(InputNames.Gameplay.Interact, true);
            BuildPanel = _gameplay.FindAction(InputNames.Gameplay.BuildPanel, true);
            Pause = _gameplay.FindAction(InputNames.Gameplay.Pause, true);

            Mode = InputMode.Ui;
            _ui.Enable();
        }

        /// <summary>动作表切换后触发,参数是新的模式。</summary>
        public event Action<InputMode> ModeChanged;

        /// <summary>
        /// 按键名的本地化查表(鼠标键、空格、方向键在提示里显示中文名)。由界面服务接上;
        /// 没有接上或文本表里没有对应文字时,按键名用输入系统给的英文短名。
        /// </summary>
        public Localizer Localizer { get; set; }

        public InputMode Mode { get; private set; }

        public InputActionAsset Asset => _asset;

        public InputActionMap GameplayMap => _gameplay;

        public InputActionMap UiMap => _ui;

        public InputAction Move { get; }

        public InputAction Look { get; }

        public InputAction Point { get; }

        public InputAction PrimaryAttack { get; }

        public InputAction WeaponAction { get; }

        public InputAction WeaponSkill { get; }

        public InputAction Reload { get; }

        public InputAction ActiveSkill1 { get; }

        public InputAction ActiveSkill2 { get; }

        public InputAction Dodge { get; }

        public InputAction Jump { get; }

        public InputAction PreviousWeapon { get; }

        public InputAction NextWeapon { get; }

        /// <summary>武器栏位 1–4,下标从 0 开始。</summary>
        public InputAction[] WeaponSlots { get; }

        public InputAction Interact { get; }

        public InputAction BuildPanel { get; }

        public InputAction Pause { get; }

        /// <summary>从 Resources 读出输入动作资产并建立一份运行时实例;一开始处于界面模式。</summary>
        public static ShardsInput Load()
        {
            var source = Resources.Load<InputActionAsset>(InputNames.AssetResourcePath);
            if (source == null)
            {
                throw new InvalidOperationException($"找不到输入动作资产 Resources/{InputNames.AssetResourcePath}.inputactions。");
            }

            var instance = UnityEngine.Object.Instantiate(source);
            instance.name = source.name;
            return new ShardsInput(instance);
        }

        /// <summary>切换生效的动作表:战斗与界面互斥。</summary>
        public void SetMode(InputMode mode)
        {
            ThrowIfDisposed();
            if (mode == Mode)
            {
                return;
            }

            Mode = mode;
            if (mode == InputMode.Gameplay)
            {
                _ui.Disable();
                _gameplay.Enable();
            }
            else
            {
                _gameplay.Disable();
                _ui.Enable();
            }

            ModeChanged?.Invoke(mode);
        }

        /// <summary>
        /// 一个动作当前绑定的按键名(例如交互键是 "F"),给操作提示用。
        /// 取自当前绑定,所以以后加入重绑定和手柄时提示自动跟随。
        /// </summary>
        public string GetBindingDisplayName(InputAction action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            var bindings = action.bindings;
            if (bindings.Count == 1)
            {
                return GetBindingDisplayName(action, 0);
            }

            if (bindings.Count > 1 && bindings[0].isComposite)
            {
                // 复合绑定(移动):按 上/左/下/右 列出各部件当前的按键,改了任一方向提示跟着变。
                var parts = new List<string>();
                foreach (var part in new[] { "up", "left", "down", "right" })
                {
                    for (var i = 1; i < bindings.Count; i++)
                    {
                        if (bindings[i].isPartOfComposite && string.Equals(bindings[i].name, part, StringComparison.OrdinalIgnoreCase))
                        {
                            parts.Add(GetBindingDisplayName(action, i));
                        }
                    }
                }

                if (parts.Count > 0)
                {
                    return string.Join("/", parts);
                }
            }

            return action.GetBindingDisplayString();
        }

        /// <summary>一个动作的第 <paramref name="bindingIndex"/> 条绑定当前绑定的按键名(复合绑定的部件也按它取)。</summary>
        public string GetBindingDisplayName(InputAction action, int bindingIndex)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            return Localize(action.GetBindingDisplayString(bindingIndex), action.bindings[bindingIndex].effectivePath);
        }

        /// <summary>一条按键路径的显示名(规则与绑定显示名相同);新键还没落到绑定上时用,例如冲突提示里的按键名。</summary>
        public string GetPathDisplayName(string path)
        {
            return Localize(
                InputControlPath.ToHumanReadableString(path,
                    InputControlPath.HumanReadableStringOptions.OmitDevice | InputControlPath.HumanReadableStringOptions.UseShortNames),
                path);
        }

        private string Localize(string fallback, string path)
        {
            if (Localizer != null && InputKeyNames.TryGetLocalizationKey(path, out var key) && Localizer.HasKey(key))
            {
                return Localizer.Get(key);
            }

            return fallback;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _asset.Disable();
            UnityEngine.Object.Destroy(_asset);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(ShardsInput));
            }
        }
    }
}
