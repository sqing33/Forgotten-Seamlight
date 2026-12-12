namespace Shards.Game.Flow.States
{
    /// <summary>结算:通关或死亡后的结算。(空壳,行为由后续任务填入。)</summary>
    public sealed class ResultsState : FlowState
    {
        public override FlowStateId Id => FlowStateId.Results;
    }
}
