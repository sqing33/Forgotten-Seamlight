namespace Shards.Game.Flow.States
{
    /// <summary>休整:Boss 前的休整房间。(空壳,行为由后续任务填入。)</summary>
    public sealed class RestState : FlowState
    {
        public override FlowStateId Id => FlowStateId.Rest;
    }
}
