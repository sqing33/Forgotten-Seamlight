using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Game.Flow;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>任务 5.4:启动场景与 D13 的流程状态机骨架。</summary>
    public sealed class FlowTests
    {
        [UnityTest]
        public IEnumerator LoadingMainScene_StopsInMainMenuState()
        {
            yield return TestScenes.LoadMain();

            var bootstrap = TestScenes.FindBootstrap();
            Assert.That(bootstrap, Is.Not.Null, "Main.unity 里没有启动对象。");
            Assert.That(bootstrap.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));

            // 没有任何输入时流程停在主菜单,不会自己往下走。
            for (var i = 0; i < 30; i++)
            {
                yield return null;
            }

            Assert.That(bootstrap.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));
        }

        [UnityTest]
        public IEnumerator MainScene_AuthorsOnlyTheBootstrapObject_AndCreatesTheCameraInCode()
        {
            yield return TestScenes.LoadMain();

            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            Assert.That(roots, Has.Length.EqualTo(1));
            var bootstrap = TestScenes.FindBootstrap();
            Assert.That(roots[0], Is.SameAs(bootstrap.gameObject));
            Assert.That(bootstrap.MainCamera, Is.Not.Null);
            Assert.That(Camera.main, Is.SameAs(bootstrap.MainCamera));
        }

        [Test]
        public void Machine_RegistersEveryStateOfTheRunLoop()
        {
            var machine = GameFlow.CreateMachine();
            var expected = new List<FlowStateId>((FlowStateId[])Enum.GetValues(typeof(FlowStateId)));
            expected.Remove(FlowStateId.None);

            Assert.That(machine.RegisteredStates, Is.EquivalentTo(expected));
            Assert.That(machine.Current, Is.EqualTo(FlowStateId.None));
        }

        [Test]
        public void Machine_WalksTheWholeRunInDesignOrder()
        {
            var machine = GameFlow.CreateMachine();
            var visited = new List<FlowStateId>();
            machine.StateChanged += (_, current) => visited.Add(current);
            machine.Start(FlowStateId.MainMenu);

            var path = new[]
            {
                FlowStateId.RunIntro,
                FlowStateId.RoomEnter, FlowStateId.RoomTransition, FlowStateId.RoomRulePrompt, FlowStateId.RoomSealEntrance,
                FlowStateId.RoomWaves, FlowStateId.RoomCleared, FlowStateId.RoomReward, FlowStateId.DoorChoice,
                FlowStateId.RoomEnter, FlowStateId.RoomTransition, FlowStateId.RoomRulePrompt, FlowStateId.RoomSealEntrance,
                FlowStateId.RoomWaves, FlowStateId.RoomCleared, FlowStateId.RoomReward, FlowStateId.DoorChoice,
                FlowStateId.Rest, FlowStateId.Boss, FlowStateId.Results, FlowStateId.MainMenu,
            };
            foreach (var next in path)
            {
                machine.TransitionTo(next);
                Assert.That(machine.Current, Is.EqualTo(next));
            }

            var expected = new List<FlowStateId> { FlowStateId.MainMenu };
            expected.AddRange(path);
            Assert.That(visited, Is.EqualTo(expected));
        }

        [Test]
        public void Machine_RejectsTransitionsOutsideTheTable()
        {
            var machine = GameFlow.CreateMachine();
            machine.Start(FlowStateId.MainMenu);

            Assert.That(machine.CanTransition(FlowStateId.Boss), Is.False);
            Assert.Throws<InvalidOperationException>(() => machine.TransitionTo(FlowStateId.Boss));
            Assert.That(machine.Current, Is.EqualTo(FlowStateId.MainMenu));
        }

        [Test]
        public void Machine_AllowsEndingTheRunFromAnyInRunState_ButNotFromTheMainMenu()
        {
            var machine = GameFlow.CreateMachine();
            foreach (var state in machine.RegisteredStates)
            {
                var inRun = state != FlowStateId.MainMenu && state != FlowStateId.Results;
                Assert.That(machine.IsAllowed(state, FlowStateId.Results), Is.EqualTo(inRun), state.ToString());
            }

            Assert.That(machine.IsAllowed(FlowStateId.Results, FlowStateId.RunIntro), Is.True, "结算后可以再来一局。");
        }

        [Test]
        public void Machine_RunsATransitionRequestedDuringEnter_AfterTheCurrentOneCompletes()
        {
            var log = new List<string>();
            var machine = new FlowStateMachine();
            machine.Register(new RecordingState(FlowStateId.MainMenu, log));
            machine.Register(new RecordingState(FlowStateId.RunIntro, log) { ForwardTo = FlowStateId.RoomEnter });
            machine.Register(new RecordingState(FlowStateId.RoomEnter, log));
            machine.Allow(FlowStateId.MainMenu, FlowStateId.RunIntro);
            machine.Allow(FlowStateId.RunIntro, FlowStateId.RoomEnter);
            machine.Start(FlowStateId.MainMenu);

            machine.TransitionTo(FlowStateId.RunIntro);

            Assert.That(machine.Current, Is.EqualTo(FlowStateId.RoomEnter));
            Assert.That(log, Is.EqualTo(new[]
            {
                "enter MainMenu", "exit MainMenu", "enter RunIntro", "exit RunIntro", "enter RoomEnter",
            }));
        }

        private sealed class RecordingState : FlowState
        {
            private readonly List<string> _log;

            public RecordingState(FlowStateId id, List<string> log)
            {
                Id = id;
                _log = log;
            }

            public override FlowStateId Id { get; }

            public FlowStateId ForwardTo { get; set; }

            public override void Enter(FlowStateId previous)
            {
                _log.Add($"enter {Id}");
                if (ForwardTo != FlowStateId.None)
                {
                    Machine.TransitionTo(ForwardTo);
                }
            }

            public override void Exit(FlowStateId next) => _log.Add($"exit {Id}");
        }
    }
}
