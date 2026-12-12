namespace Shards.Game.Flow.States
{
    /// <summary>开局说明:展示世界观的设定说明,随后进入起始房间。(空壳,行为由后续任务填入。)</summary>
    public sealed class RunIntroState : FlowState
    {
        public override FlowStateId Id => FlowStateId.RunIntro;
    }
}
