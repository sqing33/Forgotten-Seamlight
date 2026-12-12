namespace Shards.Game.Flow.States
{
    /// <summary>Boss:本层的 Boss 战。(空壳,行为由后续任务填入。)</summary>
    public sealed class BossState : FlowState
    {
        public override FlowStateId Id => FlowStateId.Boss;
    }
}
