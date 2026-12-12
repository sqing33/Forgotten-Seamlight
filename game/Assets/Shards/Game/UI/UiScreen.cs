using System;
using UnityEngine.UIElements;

namespace Shards.Game.UI
{
    /// <summary>界面图层,从下到上(design.md D17)。</summary>
    public enum UiLayer
    {
        /// <summary>跟随世界物体的元素:敌人生命条、伤害数字、门上的标识、交互提示。</summary>
        World = 0,

        /// <summary>战斗 HUD:生命、武器、冷却、房间信息、瞄准指示。</summary>
        Hud = 1,

        /// <summary>模态界面:主菜单、暂停、设置、三选一、构筑面板、结算。同一时刻只有栈顶的一个可见、可操作。</summary>
        Modal = 2,

        /// <summary>盖在一切之上的东西:操作提示、过场说明、调试信息。</summary>
        Overlay = 3,
    }

    /// <summary>
    /// 一个界面:一份 UXML 加上操作它的代码。由 <see cref="UiRoot.Show"/> 放进某个图层,<see cref="Close"/> 收起。
    /// </summary>
    /// <remarks>
    /// 写一个新界面:继承这个类,<see cref="TreePath"/> 指向 <c>Resources</c> 下的 UXML(不带扩展名),
    /// 在 <see cref="OnCreate"/> 里用 <see cref="Require{T}"/> 找到元素并挂事件。UXML 里的 <c>loc:键名</c>
    /// 在载入时已经换成文字;带参数的文字用 <c>Ui.Text.Set(...)</c>。
    /// </remarks>
    public abstract class UiScreen
    {
        /// <summary>UXML 在 Resources 下的路径,不带扩展名,例如 <c>UI/Screens/Settings</c>。</summary>
        public abstract string TreePath { get; }

        /// <summary>
        /// 作为模态界面打开期间是否暂停游戏(design.md D19)。三选一、构筑面板、暂停菜单返回 true;
        /// 主菜单、结算以及叠在别的模态界面之上的子界面(设置)不需要自己再暂停。
        /// </summary>
        public virtual bool PausesGame => false;

        /// <summary>所属的界面服务;还没有显示过时为空。</summary>
        public UiRoot Ui { get; private set; }

        /// <summary>这个界面的根元素;第一次显示时创建,之后重复使用。</summary>
        public VisualElement Root { get; private set; }

        public bool IsOpen { get; private set; }

        /// <summary>打开时所在的图层。</summary>
        public UiLayer Layer { get; private set; }

        /// <summary>界面收起后触发。</summary>
        public event Action<UiScreen> Closed;

        /// <summary>收起这个界面;没有打开时什么都不做。</summary>
        public void Close()
        {
            if (IsOpen)
            {
                Ui.Close(this);
            }
        }

        /// <summary>根元素刚创建好(只发生一次):在这里找元素、挂事件。</summary>
        protected virtual void OnCreate()
        {
        }

        /// <summary>每次显示之后:把界面内容刷新成当前状态。</summary>
        protected virtual void OnOpen()
        {
        }

        /// <summary>每次收起之后。</summary>
        protected virtual void OnClose()
        {
        }

        /// <summary>
        /// 作为栈顶的模态界面时玩家按了"取消"(Esc)。缺省什么都不做;可以直接返回的界面在这里收起自己。
        /// </summary>
        protected virtual void OnCancel()
        {
        }

        /// <summary>按名字找一个元素;找不到就抛异常(UXML 与代码对不上时尽早暴露)。</summary>
        protected T Require<T>(string name) where T : VisualElement
        {
            var element = Root.Q<T>(name);
            if (element == null)
            {
                throw new InvalidOperationException($"界面 {TreePath} 里没有名为 {name} 的 {typeof(T).Name}。");
            }

            return element;
        }

        internal void Open(UiRoot ui, UiLayer layer)
        {
            if (Root == null)
            {
                Ui = ui;
                Root = ui.LoadTree(TreePath);
                Root.AddToClassList(UiTheme.ScreenClass);
                OnCreate();
            }

            Layer = layer;
            IsOpen = true;
            OnOpen();
        }

        internal void NotifyCancel() => OnCancel();

        internal void NotifyClosed()
        {
            IsOpen = false;
            OnClose();
            Closed?.Invoke(this);
        }
    }
}
