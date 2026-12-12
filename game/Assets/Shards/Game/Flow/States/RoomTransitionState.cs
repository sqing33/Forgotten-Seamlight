namespace Shards.Game.Flow.States
{
    /// <summary>过渡:换视角档位时的裂隙遮罩与镜头落位。(空壳,行为由后续任务填入。)</summary>
    public sealed class RoomTransitionState : FlowState
    {
        public override FlowStateId Id => FlowStateId.RoomTransition;
    }
}
