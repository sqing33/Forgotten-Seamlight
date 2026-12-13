using System;
using UnityEngine;

namespace Shards.Game.Timing
{
    /// <summary>
    /// 全局时间缩放的唯一持有者(design.md D19)。其他代码不直接写 <see cref="Time.timeScale"/>,
    /// 而是向这里发起请求:暂停(缩放 0)压过顿帧(极短的近零缩放)。
    /// 冷却、状态效果、敌人、投射物都走受缩放的游戏时间,所以暂停时全部冻结;界面动画走不受缩放的时间。
    /// </summary>
    public sealed class TimeController : IDisposable
    {
        /// <summary>顿帧默认使用的近零缩放。</summary>
        public const float DefaultHitStopScale = 0.02f;

        private readonly TimeScaleStack _stack = new TimeScaleStack();
        private float _applied;
        private bool _disposed;

        public TimeController()
        {
            _stack.Changed += Apply;
            Apply();
        }

        /// <summary>当前生效的时间缩放。</summary>
        public float CurrentScale => _stack.CurrentScale;

        /// <summary>是否有至少一个暂停请求在生效。</summary>
        public bool IsPaused => _stack.Has(TimeRequestPriority.Pause);

        /// <summary>是否有顿帧请求尚未到期(被暂停压住时也算)。</summary>
        public bool IsHitStopActive => _stack.Has(TimeRequestPriority.HitStop);

        public int ActiveRequestCount => _stack.Count;

        /// <summary>
        /// 发起暂停。可以有多个暂停请求并存(暂停菜单、三选一、构筑面板),全部释放后才恢复。
        /// </summary>
        public TimeScaleRequest RequestPause(string reason)
        {
            ThrowIfDisposed();
            return _stack.Push(TimeRequestPriority.Pause, 0f, float.PositiveInfinity, reason);
        }

        /// <summary>
        /// 发起顿帧:在 <paramref name="unscaledDuration"/> 秒(不受缩放)内把时间压到近零,到时自动结束。
        /// </summary>
        public TimeScaleRequest RequestHitStop(float unscaledDuration, float scale = DefaultHitStopScale, string reason = "hit-stop")
        {
            ThrowIfDisposed();
            return _stack.Push(TimeRequestPriority.HitStop, scale, unscaledDuration, reason);
        }

        /// <summary>每帧调用一次,传入不受缩放的帧间隔。</summary>
        public void Tick(float unscaledDeltaTime)
        {
            if (_disposed)
            {
                return;
            }

            if (!Mathf.Approximately(Time.timeScale, _applied))
            {
                Debug.LogWarning($"[Shards] Time.timeScale 被时间控制器之外的代码改成了 {Time.timeScale},已恢复为 {_applied}。时间缩放只能通过 TimeController 请求。");
            }

            _stack.Tick(unscaledDeltaTime);
            Apply();
        }

        /// <summary>撤销全部请求并把时间缩放恢复为 1。</summary>
        internal void ResetRun() => _stack.Clear();

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _stack.Changed -= Apply;
            _stack.Clear();
            Time.timeScale = 1f;
        }

        private void Apply()
        {
            _applied = _stack.CurrentScale;
            Time.timeScale = _applied;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(TimeController));
            }
        }
    }
}
