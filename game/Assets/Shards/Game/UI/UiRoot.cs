using System;
using System.Collections.Generic;
using Shards.Core.Localization;
using Shards.Game.Input;
using Shards.Game.Timing;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Shards.Game.UI
{
    /// <summary>
    /// 界面服务(design.md D17):持有唯一的 UI Toolkit 面板,把它分成四个图层,管理模态界面栈,
    /// 并提供本地化绑定(<see cref="Text"/>)与世界坐标到面板坐标的换算。挂在启动对象下面。
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>图层从下到上:世界 → HUD → 模态 → 覆盖(<see cref="UiLayer"/>)。图层本身不接收点击。</item>
    /// <item>模态界面是一个栈:只有栈顶可见、可操作;栈非空时输入切到界面动作表(design.md D18),
    /// 栈里有要求暂停的界面时持有一个暂停请求(design.md D19)。栈清空后恢复打开第一个界面之前的输入模式,
    /// 所以要切换流程状态的界面应当先收起自己再切。</item>
    /// <item>面板按 1920×1080 的基准、以屏幕高度缩放:USS 里的像素就是 1080p 下的像素。</item>
    /// </list>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class UiRoot : MonoBehaviour
    {
        private const string PauseReason = "ui-modal";

        private readonly List<UiScreen> _modals = new List<UiScreen>();
        private readonly List<UiScreen> _open = new List<UiScreen>();
        private readonly VisualElement[] _layers = new VisualElement[4];

        private ShardsInput _input;
        private TimeController _time;
        private Camera _camera;
        private PanelSettings _panelSettings;
        private TimeScaleRequest _pause;
        private InputMode _inputModeBeforeModals;
        private bool _capturing;
        private InputAction _cancel;

        /// <summary>模态界面栈变化后触发(打开或收起)。</summary>
        public event Action ModalsChanged;

        public UIDocument Document { get; private set; }

        /// <summary>全部图层的父元素;主题变量在它上面解析。</summary>
        public VisualElement Root { get; private set; }

        /// <summary>本地化绑定。</summary>
        public UiText Text { get; private set; }

        /// <summary>主题的 USS 变量(数值色、关键词色)是否已经解析出来并交给了 <see cref="Text"/>。</summary>
        public bool IsThemeResolved { get; private set; }

        /// <summary>栈顶的模态界面;没有时为空。</summary>
        public UiScreen TopModal => _modals.Count > 0 ? _modals[_modals.Count - 1] : null;

        public IReadOnlyList<UiScreen> Modals => _modals;

        public bool IsModalOpen => _modals.Count > 0;

        /// <summary>面板的尺寸(面板坐标,不是屏幕像素);布局还没算出来时是基准分辨率。</summary>
        public Vector2 PanelSize
        {
            get
            {
                var rect = Root.layout;
                return float.IsNaN(rect.width) || rect.width <= 0f || float.IsNaN(rect.height) || rect.height <= 0f
                    ? new Vector2(UiTheme.ReferenceWidth, UiTheme.ReferenceHeight)
                    : rect.size;
            }
        }

        /// <summary>在 <paramref name="parent"/> 下创建界面服务。</summary>
        public static UiRoot Create(Transform parent, Localizer localizer, ShardsInput input, TimeController time, Camera camera)
        {
            var host = new GameObject("UI");
            host.transform.SetParent(parent, false);
            var ui = host.AddComponent<UiRoot>();
            ui.Initialize(localizer, input, time, camera);
            return ui;
        }

        public VisualElement GetLayer(UiLayer layer) => _layers[(int)layer];

        /// <summary>
        /// 从 Resources 载入一份 UXML,克隆出元素树,并把里面的 <c>loc:键名</c> 换成文本表里的文字。
        /// 返回的元素还没有加入面板。
        /// </summary>
        public VisualElement LoadTree(string resourcePath)
        {
            var asset = Resources.Load<VisualTreeAsset>(resourcePath);
            if (asset == null)
            {
                throw new InvalidOperationException($"找不到界面 UXML:Resources/{resourcePath}.uxml。");
            }

            VisualElement tree = asset.Instantiate();
            tree.name = resourcePath;
            tree.pickingMode = PickingMode.Ignore;
            Text.BindTree(tree);
            return tree;
        }

        /// <summary>
        /// 把一个界面放进图层。放进模态层时压栈:原来的栈顶被遮住,新界面收起后再露出来。
        /// 同一个界面已经打开时什么都不做。
        /// </summary>
        public T Show<T>(T screen, UiLayer layer) where T : UiScreen
        {
            if (screen == null)
            {
                throw new ArgumentNullException(nameof(screen));
            }

            if (screen.IsOpen)
            {
                return screen;
            }

            screen.Open(this, layer);
            _layers[(int)layer].Add(screen.Root);
            _open.Add(screen);
            if (layer == UiLayer.Modal)
            {
                if (_modals.Count == 0)
                {
                    _inputModeBeforeModals = _input.Mode;
                }

                _modals.Add(screen);
                ApplyModalState();
                ModalsChanged?.Invoke();
            }

            return screen;
        }

        /// <summary>打开一个模态界面(压栈)。</summary>
        public T PushModal<T>(T screen) where T : UiScreen => Show(screen, UiLayer.Modal);

        /// <summary>收起一个界面;它不必是栈顶。</summary>
        public void Close(UiScreen screen)
        {
            if (screen == null || !_open.Remove(screen))
            {
                return;
            }

            screen.Root.RemoveFromHierarchy();
            var wasModal = _modals.Remove(screen);
            if (wasModal)
            {
                ApplyModalState();
            }

            screen.NotifyClosed();
            if (wasModal)
            {
                ModalsChanged?.Invoke();
            }
        }

        /// <summary>收起全部模态界面(从栈顶开始)。</summary>
        public void CloseAllModals()
        {
            while (_modals.Count > 0)
            {
                Close(_modals[_modals.Count - 1]);
            }
        }

        /// <summary>
        /// 世界坐标换成面板坐标(左上角为原点)。点在镜头后面时返回 false。
        /// 按视口比例换算,不依赖屏幕像素尺寸,所以在批处理模式和截图里结果一致。
        /// </summary>
        public bool TryWorldToPanel(Vector3 worldPosition, out Vector2 panelPosition)
        {
            var viewport = _camera.WorldToViewportPoint(worldPosition);
            var size = PanelSize;
            panelPosition = new Vector2(viewport.x * size.x, (1f - viewport.y) * size.y);
            return viewport.z > 0f;
        }

        /// <summary>
        /// 在世界图层里建一个锚点元素:它没有尺寸,子元素以它为中心排布。
        /// 每帧用 <see cref="PlaceAtWorld"/> 把它摆到一个世界坐标的投影位置。
        /// </summary>
        public VisualElement CreateWorldAnchor(string name = null)
        {
            var anchor = new VisualElement { name = name, pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            anchor.AddToClassList(UiTheme.WorldAnchorClass);
            _layers[(int)UiLayer.World].Add(anchor);
            return anchor;
        }

        /// <summary>把一个锚点元素摆到世界坐标的投影位置;点在镜头后面时隐藏它。返回是否可见。</summary>
        public bool PlaceAtWorld(VisualElement anchor, Vector3 worldPosition)
        {
            if (anchor == null)
            {
                throw new ArgumentNullException(nameof(anchor));
            }

            var visible = TryWorldToPanel(worldPosition, out var position);
            anchor.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible)
            {
                anchor.style.translate = new Translate(position.x, position.y);
            }

            return visible;
        }

        /// <summary>
        /// 截图用:让面板画到 <paramref name="target"/> 上、叠在镜头已经画好的画面之上(不清屏)。
        /// 面板的尺寸随之变成这张纹理的尺寸。用完调用 <see cref="EndCapture"/>。
        /// </summary>
        public void BeginCapture(RenderTexture target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            _capturing = true;
            _panelSettings.clearColor = false;
            _panelSettings.targetTexture = target;
        }

        public void EndCapture()
        {
            if (!_capturing)
            {
                return;
            }

            _capturing = false;
            _panelSettings.targetTexture = null;
        }

        private void Initialize(Localizer localizer, ShardsInput input, TimeController time, Camera camera)
        {
            _input = input ?? throw new ArgumentNullException(nameof(input));
            // 操作提示里的按键名(鼠标键、空格、方向键)跟着界面用的文本表走。
            _input.Localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
            _time = time ?? throw new ArgumentNullException(nameof(time));
            _camera = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            Text = new UiText(localizer);
            _cancel = input.UiMap.FindAction(InputNames.Ui.Cancel, true);
            _cancel.performed += OnCancelPerformed;

            var source = Resources.Load<PanelSettings>(UiTheme.PanelSettingsResourcePath);
            if (source == null)
            {
                throw new InvalidOperationException(
                    $"找不到面板设置资产 Resources/{UiTheme.PanelSettingsResourcePath}。运行 tools/unity.ps1 generate 重新生成。");
            }

            // 用一份副本:截图时要改目标纹理,不能改到资产对象上(编辑器里进入播放不重载域,资产对象跨多次播放保留)。
            _panelSettings = Instantiate(source);
            _panelSettings.name = source.name + " (Runtime)";

            Document = gameObject.AddComponent<UIDocument>();
            Document.panelSettings = _panelSettings;
            var documentRoot = Document.rootVisualElement;
            documentRoot.pickingMode = PickingMode.Ignore;

            Root = new VisualElement { name = "shards-root", pickingMode = PickingMode.Ignore };
            Root.AddToClassList(UiTheme.RootClass);
            documentRoot.Add(Root);

            foreach (UiLayer layer in Enum.GetValues(typeof(UiLayer)))
            {
                var element = new VisualElement { name = "layer-" + layer.ToString().ToLowerInvariant(), pickingMode = PickingMode.Ignore };
                element.AddToClassList(UiTheme.LayerClass);
                _layers[(int)layer] = element;
                Root.Add(element);
            }

            // 主题变量定义在 :root 上,也就是面板自己的根元素;自定义属性不随层级继承到 customStyle 里
            // (6000.7.0f1 实测:在子元素上读不到),所以要在面板根元素上听样式解析事件。
            if (Root.panel != null)
            {
                WatchTheme(Root.panel);
            }

            Root.RegisterCallback<AttachToPanelEvent>(evt => WatchTheme(evt.destinationPanel));
        }

        private void WatchTheme(IPanel panel)
        {
            panel.visualTree.UnregisterCallback<CustomStyleResolvedEvent>(OnThemeResolved);
            panel.visualTree.RegisterCallback<CustomStyleResolvedEvent>(OnThemeResolved);
        }

        private void OnThemeResolved(CustomStyleResolvedEvent evt)
        {
            if (evt.customStyle.TryGetValue(UiTheme.NumberColorProperty, out var number)
                && evt.customStyle.TryGetValue(UiTheme.KeywordColorProperty, out var keyword))
            {
                Text.SetHighlightColors(number, keyword);
                IsThemeResolved = true;
            }
        }

        /// <summary>栈变化后:只有栈顶可见;按栈的内容决定输入模式与暂停。</summary>
        private void ApplyModalState()
        {
            for (var i = 0; i < _modals.Count; i++)
            {
                _modals[i].Root.style.display = i == _modals.Count - 1 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            var wantsPause = false;
            foreach (var modal in _modals)
            {
                wantsPause |= modal.PausesGame;
            }

            if (wantsPause && _pause == null)
            {
                _pause = _time.RequestPause(PauseReason);
            }
            else if (!wantsPause && _pause != null)
            {
                _pause.Release();
                _pause = null;
            }

            _input.SetMode(_modals.Count > 0 ? InputMode.Ui : _inputModeBeforeModals);
        }

        /// <summary>界面动作表的"取消"(Esc):交给栈顶的模态界面处理。</summary>
        private void OnCancelPerformed(InputAction.CallbackContext context)
        {
            TopModal?.NotifyCancel();
        }

        private void OnDestroy()
        {
            if (_cancel != null)
            {
                _cancel.performed -= OnCancelPerformed;
            }

            _pause?.Release();
            _pause = null;
            if (_panelSettings != null)
            {
                _panelSettings.targetTexture = null;
                Destroy(_panelSettings);
            }
        }
    }
}
