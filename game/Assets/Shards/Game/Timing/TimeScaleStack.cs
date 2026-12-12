using System;
using System.Collections.Generic;

namespace Shards.Game.Timing
{
    /// <summary>
    /// 时间缩放请求的优先级。数值大的压过数值小的:暂停高于顿帧(design.md D19)。
    /// </summary>
    public enum TimeRequestPriority
    {
        HitStop = 0,
        Pause = 100,
    }

    /// <summary>
    /// 一次时间缩放请求的句柄。暂停类请求由发起方调用 <see cref="Release"/> 结束;
    /// 顿帧类请求到时自动结束,也可以提前释放。重复释放无害。
    /// </summary>
    public sealed class TimeScaleRequest : IDisposable
    {
        private TimeScaleStack _owner;

        internal TimeScaleRequest(TimeScaleStack owner, TimeRequestPriority priority, float scale, float remaining, string reason)
        {
            _owner = owner;
            Priority = priority;
            Scale = scale;
            Remaining = remaining;
            Reason = reason;
        }

        public TimeRequestPriority Priority { get; }

        public float Scale { get; }

        /// <summary>发起原因,只用于调试输出。</summary>
        public string Reason { get; }

        /// <summary>剩余的不受缩放的秒数;不限时的请求是正无穷。</summary>
        public float Remaining { get; internal set; }

        public bool IsActive => _owner != null;

        public void Release()
        {
            var owner = _owner;
            if (owner == null)
            {
                return;
            }

            _owner = null;
            owner.Remove(this);
        }

        void IDisposable.Dispose() => Release();

        internal void MarkExpired() => _owner = null;
    }

    /// <summary>
    /// 带优先级的时间缩放请求栈(纯逻辑,不碰引擎的全局状态)。
    /// 生效的缩放取最高优先级的请求;同一优先级里取缩放最小的那个;没有请求时是 1。
    /// 限时请求按不受缩放的时间流逝,所以暂停期间顿帧照样会到期,到期也不会影响暂停。
    /// </summary>
    public sealed class TimeScaleStack
    {
        private readonly List<TimeScaleRequest> _requests = new List<TimeScaleRequest>();

        /// <summary>生效的缩放发生变化时触发(请求加入、释放或到期之后)。</summary>
        public event Action Changed;

        public int Count => _requests.Count;

        public float CurrentScale
        {
            get
            {
                TimeScaleRequest winner = null;
                foreach (var request in _requests)
                {
                    if (winner == null
                        || request.Priority > winner.Priority
                        || (request.Priority == winner.Priority && request.Scale < winner.Scale))
                    {
                        winner = request;
                    }
                }

                return winner?.Scale ?? 1f;
            }
        }

        public bool Has(TimeRequestPriority priority)
        {
            foreach (var request in _requests)
            {
                if (request.Priority == priority)
                {
                    return true;
                }
            }

            return false;
        }

        /// <param name="scale">请求的时间缩放,不小于 0。</param>
        /// <param name="unscaledDuration">持续的不受缩放的秒数;正无穷表示直到被释放。</param>
        public TimeScaleRequest Push(TimeRequestPriority priority, float scale, float unscaledDuration, string reason)
        {
            if (float.IsNaN(scale) || scale < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(scale), scale, "时间缩放不能为负。");
            }

            if (float.IsNaN(unscaledDuration) || unscaledDuration <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(unscaledDuration), unscaledDuration, "持续时间必须为正。");
            }

            var request = new TimeScaleRequest(this, priority, scale, unscaledDuration, reason);
            _requests.Add(request);
            Changed?.Invoke();
            return request;
        }

        /// <summary>推进限时请求的计时,移除到期的请求。</summary>
        public void Tick(float unscaledDeltaTime)
        {
            if (unscaledDeltaTime <= 0f)
            {
                return;
            }

            var expired = false;
            for (var i = _requests.Count - 1; i >= 0; i--)
            {
                var request = _requests[i];
                if (float.IsPositiveInfinity(request.Remaining))
                {
                    continue;
                }

                request.Remaining -= unscaledDeltaTime;
                if (request.Remaining <= 0f)
                {
                    request.MarkExpired();
                    _requests.RemoveAt(i);
                    expired = true;
                }
            }

            if (expired)
            {
                Changed?.Invoke();
            }
        }

        public void Clear()
        {
            foreach (var request in _requests)
            {
                request.MarkExpired();
            }

            _requests.Clear();
            Changed?.Invoke();
        }

        internal void Remove(TimeScaleRequest request)
        {
            if (_requests.Remove(request))
            {
                Changed?.Invoke();
            }
        }
    }
}
