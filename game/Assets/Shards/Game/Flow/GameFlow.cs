using Shards.Game.Flow.States;

namespace Shards.Game.Flow
{
    /// <summary>
    /// 组装 D13 的流程状态机:注册全部状态并声明允许的转移。
    /// 各状态目前是空壳,由后续任务(房间、波次、奖励、结算、界面)填入行为。
    /// </summary>
    public static class GameFlow
    {
        /// <summary>一局进行中的状态:死亡或放弃本局时可以从其中任何一个直接进入结算。</summary>
        private static readonly FlowStateId[] InRunStates =
        {
            FlowStateId.RunIntro,
            FlowStateId.RoomEnter,
            FlowStateId.RoomTransition,
            FlowStateId.RoomRulePrompt,
            FlowStateId.RoomSealEntrance,
            FlowStateId.RoomWaves,
            FlowStateId.RoomCleared,
            FlowStateId.RoomReward,
            FlowStateId.DoorChoice,
            FlowStateId.Rest,
            FlowStateId.Boss,
        };

        public static FlowStateMachine CreateMachine()
        {
            var machine = new FlowStateMachine();
            machine.Register(new MainMenuState());
            machine.Register(new RunIntroState());
            machine.Register(new RoomEnterState());
            machine.Register(new RoomTransitionState());
            machine.Register(new RoomRulePromptState());
            machine.Register(new RoomSealEntranceState());
            machine.Register(new RoomWavesState());
            machine.Register(new RoomClearedState());
            machine.Register(new RoomRewardState());
            machine.Register(new DoorChoiceState());
            machine.Register(new RestState());
            machine.Register(new BossState());
            machine.Register(new ResultsState());

            // 主线:主菜单 → 开局说明 → 房间循环 → 休整 → Boss → 结算。
            machine.Allow(FlowStateId.MainMenu, FlowStateId.RunIntro);
            machine.Allow(FlowStateId.RunIntro, FlowStateId.RoomEnter);
            machine.Allow(FlowStateId.RoomEnter, FlowStateId.RoomTransition);
            machine.Allow(FlowStateId.RoomTransition, FlowStateId.RoomRulePrompt);
            machine.Allow(FlowStateId.RoomRulePrompt, FlowStateId.RoomSealEntrance);
            machine.Allow(FlowStateId.RoomSealEntrance, FlowStateId.RoomWaves);
            machine.Allow(FlowStateId.RoomSealEntrance, FlowStateId.RoomCleared);
            machine.Allow(FlowStateId.RoomSealEntrance, FlowStateId.DoorChoice);
            machine.Allow(FlowStateId.RoomSealEntrance, FlowStateId.Rest);
            machine.Allow(FlowStateId.RoomSealEntrance, FlowStateId.Boss);
            machine.Allow(FlowStateId.Rest, FlowStateId.RoomEnter);
            machine.Allow(FlowStateId.RoomWaves, FlowStateId.RoomCleared);
            machine.Allow(FlowStateId.RoomCleared, FlowStateId.RoomReward);
            machine.Allow(FlowStateId.RoomReward, FlowStateId.DoorChoice);
            machine.Allow(FlowStateId.DoorChoice, FlowStateId.RoomEnter);
            machine.Allow(FlowStateId.DoorChoice, FlowStateId.Rest);
            machine.Allow(FlowStateId.Rest, FlowStateId.Boss);
            machine.Allow(FlowStateId.Boss, FlowStateId.RoomCleared);
            machine.Allow(FlowStateId.Boss, FlowStateId.Results);

            // 死亡或放弃本局:进行中的任何状态 → 结算;保存并退出则直接回主菜单。
            foreach (var state in InRunStates)
            {
                machine.Allow(state, FlowStateId.Results);
                machine.Allow(state, FlowStateId.MainMenu);
            }

            // 结算之后:再来一局,或回主菜单。
            machine.Allow(FlowStateId.Results, FlowStateId.RunIntro);
            machine.Allow(FlowStateId.Results, FlowStateId.MainMenu);
            return machine;
        }
    }
}
