using System;
using System.Collections.Generic;

namespace Shards.Game.Flow
{
    /// <summary>
    /// 局流程状态机:持有全部状态和允许的转移,保证同一时刻只有一个状态处于活动状态。
    /// 状态在自己的 Enter / Exit 里发起的转移会排队,等当前转移完成后再执行。
    /// </summary>
    public sealed class FlowStateMachine
    {
        private readonly Dictionary<FlowStateId, FlowState> _states = new Dictionary<FlowStateId, FlowState>();
        private readonly HashSet<(FlowStateId From, FlowStateId To)> _transitions = new HashSet<(FlowStateId, FlowStateId)>();
        private readonly Queue<FlowStateId> _pending = new Queue<FlowStateId>();
        private FlowState _current;
        private bool _transitioning;

        /// <summary>状态变化后触发,参数是(上一个状态,当前状态)。</summary>
        public event Action<FlowStateId, FlowStateId> StateChanged;

        public FlowStateId Current => _current?.Id ?? FlowStateId.None;

        public bool IsStarted => _current != null;

        public IReadOnlyCollection<FlowStateId> RegisteredStates => _states.Keys;

        public void Register(FlowState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            if (state.Id == FlowStateId.None)
            {
                throw new ArgumentException("None 不是可注册的状态。", nameof(state));
            }

            if (_states.ContainsKey(state.Id))
            {
                throw new InvalidOperationException($"状态 {state.Id} 已注册。");
            }

            state.Attach(this);
            _states.Add(state.Id, state);
        }

        public void Allow(FlowStateId from, FlowStateId to)
        {
            RequireRegistered(from);
            RequireRegistered(to);
            _transitions.Add((from, to));
        }

        public bool IsAllowed(FlowStateId from, FlowStateId to) => _transitions.Contains((from, to));

        public bool CanTransition(FlowStateId to) => IsStarted && IsAllowed(Current, to);

        public void Start(FlowStateId initial)
        {
            if (IsStarted)
            {
                throw new InvalidOperationException("流程状态机已经启动。");
            }

            RequireRegistered(initial);
            Switch(initial);
            DrainPending();
        }

        /// <summary>转移到 <paramref name="to"/>;不在允许的转移表里时抛出异常,状态保持不变。</summary>
        public void TransitionTo(FlowStateId to)
        {
            if (!IsStarted)
            {
                throw new InvalidOperationException("流程状态机尚未启动。");
            }

            if (_transitioning)
            {
                _pending.Enqueue(to);
                return;
            }

            Validate(Current, to);
            Switch(to);
            DrainPending();
        }

        public void Tick(float deltaTime) => _current?.Tick(deltaTime);

        /// <summary>退出当前状态并回到未启动;用于启动对象销毁时收尾。</summary>
        public void Stop()
        {
            if (!IsStarted)
            {
                return;
            }

            var previous = _current;
            _pending.Clear();
            _current = null;
            previous.Exit(FlowStateId.None);
            StateChanged?.Invoke(previous.Id, FlowStateId.None);
        }

        private void DrainPending()
        {
            while (_pending.Count > 0)
            {
                var next = _pending.Dequeue();
                Validate(Current, next);
                Switch(next);
            }
        }

        private void Switch(FlowStateId to)
        {
            var previous = _current;
            var previousId = previous?.Id ?? FlowStateId.None;
            var next = _states[to];
            _transitioning = true;
            try
            {
                previous?.Exit(to);
                _current = next;
                next.Enter(previousId);
            }
            finally
            {
                _transitioning = false;
            }

            StateChanged?.Invoke(previousId, to);
        }

        private void Validate(FlowStateId from, FlowStateId to)
        {
            RequireRegistered(to);
            if (!IsAllowed(from, to))
            {
                _pending.Clear();
                throw new InvalidOperationException($"不允许的流程转移:{from} → {to}。");
            }
        }

        private void RequireRegistered(FlowStateId id)
        {
            if (!_states.ContainsKey(id))
            {
                throw new InvalidOperationException($"状态 {id} 未注册。");
            }
        }
    }
}
