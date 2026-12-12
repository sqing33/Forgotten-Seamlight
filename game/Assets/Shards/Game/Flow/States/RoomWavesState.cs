namespace Shards.Game.Flow.States
{
    /// <summary>波次:按房间计划的编组出怪,直到全部波次清空。(空壳,行为由后续任务填入。)</summary>
    public sealed class RoomWavesState : FlowState
    {
        public override FlowStateId Id => FlowStateId.RoomWaves;
    }
}
