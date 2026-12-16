using System;
using System.Collections.Generic;
using Shards.Core.Localization;
using Shards.Game.Input;
using Shards.Game.Settings;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;

namespace Shards.Game.UI.Screens
{
    /// <summary>
    /// 键位设置界面(任务 6.1 的键鼠部分):列出战斗动作表里每一个可改键的绑定,选中一项后按下的下一个按键就是新键。
    /// 等待按键期间 Esc 取消、界面不接受其他操作;新键已被别的动作占用时先问玩家替换还是取消,取消不改任何按键。
    /// </summary>
    /// <remarks>
    /// 每一项由代码按 <see cref="KeyBindings.Entries"/> 生成,文字全部按本地化键填入(键名本身来自当前绑定)。
    /// 收起时把没写盘的改动立刻写盘。
    /// </remarks>
    public sealed class KeyBindingsScreen : UiScreen
    {
        public const string Path = "UI/Screens/KeyBindings";

        private const string ListeningKey = "settings.rebind.listening";
        private const string CancelledKey = "settings.rebind.cancelled";

        private readonly KeyBindings _bindings;
        private readonly SettingsService _service;
        private readonly Dictionary<string, Button> _rows = new Dictionary<string, Button>(StringComparer.Ordinal);
        private readonly VisualElement _blocker;

        private Label _status;
        private VisualElement _conflictRow;
        private Label _conflictText;
        private Button _replace;
        private Button _cancel;
        private SettingsFocusNavigation _focus;
        private InputActionRebindingExtensions.RebindingOperation _operation;
        private KeyBindings.Entry _listening;
        private KeyBindings.Entry _pending;
        private string _pendingPath;
        private string _candidate;
        private bool _resumeAction;
        private string _noticeKey;

        public KeyBindingsScreen(KeyBindings bindings, SettingsService service)
        {
            _bindings = bindings ?? throw new ArgumentNullException(nameof(bindings));
            _service = service;
            _blocker = CreateBlocker();
        }

        public override string TreePath => Path;

        /// <summary>正在等待玩家按键的那一项;没有时为空。</summary>
        public KeyBindings.Entry Listening => _listening;

        /// <summary>新键与别的动作冲突、正在等玩家决定替换还是取消的那一项;没有时为空。</summary>
        public KeyBindings.Entry PendingConflict => _pending;

        protected override void OnCreate()
        {
            _status = Require<Label>("rebind-status");
            _conflictRow = Require<VisualElement>("rebind-conflict");
            _conflictText = Require<Label>("rebind-conflict-text");
            _replace = Require<Button>("rebind-conflict-replace");
            _cancel = Require<Button>("rebind-conflict-cancel");

            Ui.Text.Set(Require<Label>("rebind-title"), "settings.rebind.title");
            Ui.Text.Set(Require<Label>("rebind-hint"), "settings.rebind.hint");
            Ui.Text.Set(_replace, "settings.rebind.conflict.replace");
            Ui.Text.Set(_cancel, "ui.common.cancel");
            _replace.clicked += ReplaceConflict;
            _cancel.clicked += CancelConflict;
            Require<Button>("reset-defaults").clicked += ResetDefaults;
            Require<Button>("back").clicked += Close;

            BuildRows();
        }

        protected override void OnOpen()
        {
            _bindings.Changed += Refresh;
            if (_service != null)
            {
                _service.StatusChanged += UpdateStatus;
            }

            Refresh();
            _focus = SettingsFocusNavigation.For(Ui);
            _focus.Track(Root, Close);
        }

        protected override void OnClose()
        {
            AbortListening();
            ClearConflict();
            _noticeKey = null;
            _bindings.Changed -= Refresh;
            if (_service != null)
            {
                _service.StatusChanged -= UpdateStatus;
            }

            _focus?.Untrack(Root);
            _service?.Flush();
        }

        protected override void OnCancel()
        {
            if (_listening != null)
            {
                AbortListening();
                _noticeKey = CancelledKey;
                UpdateStatus();
                return;
            }

            if (_pending != null)
            {
                CancelConflict();
                return;
            }

            Close();
        }

        private void BuildRows()
        {
            var list = Require<VisualElement>("rebind-list");
            var left = Column(list, "rebind-column-left");
            var right = Column(list, "rebind-column-right");
            var entries = _bindings.Entries;
            var half = (entries.Count + 1) / 2;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var row = new VisualElement { name = "rebind-row-" + RowId(entry) };
                row.AddToClassList(UiTheme.RowClass);
                row.style.minHeight = 44f;

                var label = new Label();
                label.AddToClassList(UiTheme.RowLabelClass);
                label.style.width = StyleKeyword.Auto;
                label.style.flexGrow = 1f;
                Ui.Text.Set(label, entry.NameKey);

                var button = new Button { name = "rebind-key-" + RowId(entry) };
                button.AddToClassList(UiTheme.ButtonClass);
                button.style.minWidth = 150f;
                button.clicked += () => BeginListening(entry);

                row.Add(label);
                row.Add(button);
                (i < half ? left : right).Add(row);
                _rows[entry.Id] = button;
            }
        }

        private static VisualElement Column(VisualElement list, string name)
        {
            var column = new VisualElement { name = name };
            column.style.flexGrow = 1f;
            column.style.flexBasis = 0f;
            column.style.paddingLeft = 6f;
            column.style.paddingRight = 6f;
            list.Add(column);
            return column;
        }

        private static string RowId(KeyBindings.Entry entry) => entry.Id.Replace('/', '-');

        /// <summary>把每一项的按键名刷新成当前绑定。</summary>
        private void Refresh()
        {
            foreach (var entry in _bindings.Entries)
            {
                _rows[entry.Id].text = _bindings.DisplayName(entry);
            }

            UpdateStatus();
        }

        private void UpdateStatus()
        {
            var key = _noticeKey;
            if (key == null && _service != null)
            {
                if (_bindings.IsReadOnly) key = "settings.status.readOnly";
                else if (_service.SaveFailed) key = "settings.status.saveFailed";
            }

            if (key == null)
            {
                _status.text = string.Empty;
                _status.style.display = DisplayStyle.None;
                return;
            }

            _status.style.display = DisplayStyle.Flex;
            Ui.Text.Set(_status, key);
        }

        private void BeginListening(KeyBindings.Entry entry)
        {
            if (_listening != null || _pending != null)
            {
                return;
            }

            var action = entry.Action;
            // 交互式改键要求动作处于停用状态;设置界面打开时战斗动作表本来就停用,这里只防其他情况。
            _resumeAction = action.enabled;
            if (_resumeAction)
            {
                action.Disable();
            }

            _listening = entry;
            _candidate = null;
            _operation = action.PerformInteractiveRebinding(entry.BindingIndex)
                // 不按控件类型过滤:滚轮上/下在输入系统里是轴而不是按钮,按"按钮"过滤会选不到。
                .WithExpectedControlType((string)null)
                .WithExpectedControlType((Type)null)
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithControlsExcluding("<Gamepad>")
                .WithControlsExcluding("<Joystick>")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithControlsExcluding("<Keyboard>/shift")
                .WithControlsExcluding("<Keyboard>/ctrl")
                .WithControlsExcluding("<Keyboard>/alt")
                .WithControlsExcluding("<Keyboard>/meta")
                .WithCancelingThrough("<Keyboard>/escape")
                .WithMatchingEventsBeingSuppressed()
                .OnPotentialMatch(AcceptCandidate)
                .OnApplyBinding((operation, path) => _candidate = path)
                .OnComplete(_ => FinishListening(true))
                .OnCancel(_ => FinishListening(false));
            _operation.Start();

            if (_focus != null)
            {
                _focus.Suspended = true;
            }

            Root.Add(_blocker);
            _noticeKey = ListeningKey;
            UpdateStatus();
        }

        /// <summary>
        /// 候选里只接受按键:键盘键、鼠标键、滚轮上/下。其余(滚轮整体、滚轮横滚轴等)移出候选,继续等玩家按键。
        /// </summary>
        private static void AcceptCandidate(InputActionRebindingExtensions.RebindingOperation operation)
        {
            while (operation.selectedControl != null)
            {
                var control = operation.selectedControl;
                if (IsAcceptable(control))
                {
                    operation.Complete();
                    return;
                }

                operation.RemoveCandidate(control);
            }
        }

        private static bool IsAcceptable(InputControl control)
        {
            if (control is ButtonControl)
            {
                return true;
            }

            // 滚轮上/下是滚动轴上的合成轴控件,单独放行;滚轮的左右横滚不放行。
            return control.device is Mouse && control.parent != null && control.parent.name == "scroll"
                && (control.name == "up" || control.name == "down");
        }

        private void AbortListening()
        {
            if (_operation == null)
            {
                return;
            }

            // Cancel 会触发 OnCancel 回调,由 FinishListening 收尾。
            _operation.Cancel();
        }

        private void FinishListening(bool completed)
        {
            var entry = _listening;
            var path = _candidate;
            var operation = _operation;
            _operation = null;
            _listening = null;
            _candidate = null;
            operation?.Dispose();
            if (_resumeAction && entry != null)
            {
                entry.Action.Enable();
            }

            _resumeAction = false;
            if (_focus != null)
            {
                _focus.Suspended = false;
            }

            _blocker.RemoveFromHierarchy();

            if (!completed || entry == null || string.IsNullOrEmpty(path))
            {
                _noticeKey = CancelledKey;
                UpdateStatus();
                return;
            }

            var conflicts = _bindings.FindConflicts(entry, path);
            if (conflicts.Count == 0)
            {
                _bindings.TryRebind(entry, path, swap: false);
                _noticeKey = null;
                UpdateStatus();
                return;
            }

            _pending = entry;
            _pendingPath = path;
            var names = new List<string>();
            foreach (var conflict in conflicts)
            {
                names.Add(Ui.Text.Localizer.Get(conflict.NameKey));
            }

            Ui.Text.Set(_conflictText, "settings.rebind.conflict", new LocArgs
            {
                { "key", _bindings.DisplayName(path) },
                { "actions", string.Join("、", names) },
                { "old", _bindings.DisplayName(entry) },
            });
            _conflictRow.style.display = DisplayStyle.Flex;
            _noticeKey = null;
            UpdateStatus();
        }

        private void ReplaceConflict()
        {
            if (_pending == null)
            {
                return;
            }

            var entry = _pending;
            var path = _pendingPath;
            ClearConflict();
            _bindings.TryRebind(entry, path, swap: true);
            _noticeKey = null;
            UpdateStatus();
        }

        private void CancelConflict()
        {
            if (_pending == null)
            {
                return;
            }

            ClearConflict();
            _noticeKey = CancelledKey;
            UpdateStatus();
        }

        private void ClearConflict()
        {
            _pending = null;
            _pendingPath = null;
            if (_conflictRow != null)
            {
                _conflictRow.style.display = DisplayStyle.None;
            }
        }

        private void ResetDefaults()
        {
            AbortListening();
            ClearConflict();
            _bindings.ResetToDefaults();
            _noticeKey = null;
            Refresh();
        }

        /// <summary>等待按键期间盖在界面上的透明层:这一段时间里界面不接受点击,免得点到的按钮同时被当成新按键。</summary>
        private static VisualElement CreateBlocker()
        {
            var blocker = new VisualElement { name = "rebind-blocker", pickingMode = PickingMode.Position };
            blocker.style.position = Position.Absolute;
            blocker.style.left = 0f;
            blocker.style.top = 0f;
            blocker.style.right = 0f;
            blocker.style.bottom = 0f;
            blocker.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            blocker.RegisterCallback<PointerUpEvent>(evt => evt.StopPropagation());
            blocker.RegisterCallback<PointerMoveEvent>(evt => evt.StopPropagation());
            blocker.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());
            return blocker;
        }
    }
}
