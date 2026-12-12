namespace Shards.Game.Flow
{
    /// <summary>
    /// 流程状态的基类。状态只在 <see cref="Enter"/> 与 <see cref="Exit"/> 之间处于活动状态;
    /// 要去往别的状态时调用 <c>Machine.TransitionTo</c>。
    /// </summary>
    public abstract class FlowState
    {
        public abstract FlowStateId Id { get; }

        protected FlowStateMachine Machine { get; private set; }

        internal void Attach(FlowStateMachine machine) => Machine = machine;

        /// <param name="previous">上一个状态;状态机刚启动时是 <see cref="FlowStateId.None"/>。</param>
        public virtual void Enter(FlowStateId previous)
        {
        }

        public virtual void Tick(float deltaTime)
        {
        }

        public virtual void Exit(FlowStateId next)
        {
        }
    }
}
