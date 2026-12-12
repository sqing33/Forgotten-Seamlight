namespace Shards.Game.Flow.States
{
    /// <summary>选门:玩家选择下一扇裂隙门。(空壳,行为由后续任务填入。)</summary>
    public sealed class DoorChoiceState : FlowState
    {
        public override FlowStateId Id => FlowStateId.DoorChoice;
    }
}
