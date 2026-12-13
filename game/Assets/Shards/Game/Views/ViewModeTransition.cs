using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Game.Combat;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>换档过渡的阶段(design.md D7)。</summary>
    public enum ViewTransitionPhase
    {
        None = 0,

        /// <summary>裂隙遮罩合拢,把画面盖住。</summary>
        Cover = 1,

        /// <summary>画面完全盖住:房间与镜头装置已经切换,停一小会儿。</summary>
        Hold = 2,

        /// <summary>画面揭开,镜头在新档位自己的投影方式内推近落位。</summary>
        Settle = 3,
    }

    /// <summary>进入一个房间的档位时的信息,随过渡的各个事件发出。</summary>
    public readonly struct ViewModeEntry
    {
        public ViewModeEntry(ViewModeProfile profile, ViewModeProfile previous, bool firstTimeThisRun)
        {
            Profile = profile;
            Previous = previous;
            FirstTimeThisRun = firstTimeThisRun;
        }

        /// <summary>新房间的档位。</summary>
        public ViewModeProfile Profile { get; }

        /// <summary>上一个房间的档位;这是第一次进入档位时为空。</summary>
        public ViewModeProfile Previous { get; }

        /// <summary>档位是否与上一个房间不同。</summary>
        public bool ModeChanged => Previous == null || Previous.Id != Profile.Id;

        /// <summary>这一局里是否第一次进入这个档位。</summary>
        public bool FirstTimeThisRun { get; }
    }

    /// <summary>盖住画面的遮罩。默认是 <see cref="RiftCoverOverlay"/>;以后的裂隙特效实现同一个接口替换它。</summary>
    public interface ITransitionCover
    {
        /// <summary>盖住画面的程度:0 完全揭开,1 完全盖住。</summary>
        void SetCoverage(float coverage);
    }

    /// <summary>
    /// 换房间时的视角过渡(design.md D7),包在 <see cref="ViewModeController.Enter(ViewModeProfile, ViewModeContext)"/> 外面:
    /// 裂隙遮罩盖住画面 → 切换房间与镜头装置 → 画面揭开,同时镜头在新档位自己的投影方式内推近落位。
    /// 整段不超过 1.5 秒;期间玩家带着"过渡"这个来源的无敌标记,敌人不应开始行动。
    /// </summary>
    /// <remarks>
    /// 过渡走受缩放的游戏时间:暂停时它和无敌标记一起停住。
    /// 房间流程用 <see cref="IsRunning"/> / <see cref="WhenFinished"/> / <see cref="Completed"/> 把敌人的激活压到过渡结束之后。
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-180)]
    public sealed class ViewModeTransition : MonoBehaviour
    {
        private readonly HashSet<ViewModeId> _seenThisRun = new HashSet<ViewModeId>();
        private readonly List<Action> _whenFinished = new List<Action>();
        private readonly List<CombatUnit> _protected = new List<CombatUnit>();
        private ViewModeController _views;
        private CombatWorld _combat;
        private ViewTransitionConfig _config;
        private ITransitionCover _cover;
        private ViewModeProfile _targetProfile;
        private ViewModeContext _targetContext;
        private Action _whileCovered;
        private ViewModeEntry _entry;
        private float _coverSeconds;
        private float _holdSeconds;
        private float _settleSeconds;
        private float _phaseElapsed;

        /// <summary>过渡开始(遮罩开始合拢)时触发;参数是即将进入的档位。</summary>
        public event Action<ViewModeProfile> Started;

        /// <summary>画面盖住、镜头装置已经换好时触发。</summary>
        public event Action<ViewModeEntry> Switched;

        /// <summary>
        /// 需要显示新档位的操作提示时触发(view-modes 规格"换房间时的视角过渡"):进入的档位与上一个房间不同的时候。
        /// <see cref="ViewModeEntry.FirstTimeThisRun"/> 标出"本局首次进入这个档位",界面可以据此给出更完整的提示。
        /// 提示文本的本地化键是 <see cref="ViewModeProfile.HintKey"/>。
        /// </summary>
        public event Action<ViewModeEntry> ControlHintRequested;

        /// <summary>过渡结束(镜头落位、无敌标记撤销)时触发。</summary>
        public event Action<ViewModeEntry> Completed;

        public ViewTransitionPhase Phase { get; private set; }

        /// <summary>过渡是否正在进行。为真时玩家无敌,敌人不应开始行动。</summary>
        public bool IsRunning => Phase != ViewTransitionPhase.None;

        /// <summary>这次过渡已经进行了多久(秒,游戏时间)。</summary>
        public float Elapsed { get; private set; }

        /// <summary>这次过渡的总时长(秒),已经按上限压缩;没有过渡在进行时是上一次的值。</summary>
        public float Duration => _coverSeconds + _holdSeconds + _settleSeconds;

        /// <summary>遮罩盖住画面的程度:0 完全揭开,1 完全盖住。</summary>
        public float Coverage { get; private set; }

        /// <summary>这一局里已经进入过的档位。</summary>
        public IReadOnlyCollection<ViewModeId> ModesSeenThisRun => _seenThisRun;

        /// <summary>盖住画面的遮罩;可以换成别的实现。</summary>
        public ITransitionCover Cover
        {
            get => _cover;
            set
            {
                _cover?.SetCoverage(0f);
                _cover = value;
                _cover?.SetCoverage(Coverage);
            }
        }

        public void Initialize(ViewModeController views, CombatWorld combat, ViewTransitionConfig config)
        {
            _views = views ? views : throw new ArgumentNullException(nameof(views));
            _combat = combat ? combat : throw new ArgumentNullException(nameof(combat));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            var overlay = gameObject.AddComponent<RiftCoverOverlay>();
            overlay.Initialize(config);
            _cover = overlay;
        }

        /// <summary>新的一局开始:忘掉上一局进入过哪些档位,"本局首次"重新算起。</summary>
        public void BeginRun() => _seenThisRun.Clear();

        internal void ResetWorld(CombatWorld combat)
        {
            Abort();
            _combat = combat;
            BeginRun();
        }

        /// <summary>带着过渡进入档位清单里的一个档位。</summary>
        public void Begin(ViewModeId mode, ViewModeContext context, Action whileCovered = null)
        {
            Begin(ViewModeCatalog.Get(mode), context, whileCovered);
        }

        /// <summary>
        /// 带着过渡进入一个档位。<paramref name="whileCovered"/> 在画面完全盖住之后、换上新的镜头装置之前调用,
        /// 房间流程在里面拆旧房间、搭新房间、把角色放到出生点。
        /// </summary>
        public void Begin(ViewModeProfile profile, ViewModeContext context, Action whileCovered = null)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            if (context?.Subject == null)
            {
                throw new ArgumentException("进入档位需要镜头跟随的角色。", nameof(context));
            }

            if (!profile.IsImplemented)
            {
                throw new NotSupportedException($"视角档位 {profile.Id} 只有声明,还没有实现。");
            }

            if (IsRunning)
            {
                throw new InvalidOperationException("上一次换档过渡还没有结束。");
            }

            _targetProfile = profile;
            _targetContext = context;
            _whileCovered = whileCovered;
            _config.GetPhaseDurations(out _coverSeconds, out _holdSeconds, out _settleSeconds);
            Elapsed = 0f;
            _phaseElapsed = 0f;
            Phase = ViewTransitionPhase.Cover;
            Protect();
            SetCoverage(0f);
            Started?.Invoke(profile);
        }

        /// <summary>
        /// 过渡结束后执行 <paramref name="action"/>;没有过渡在进行时立刻执行。
        /// 房间流程用它把敌人的激活压到过渡之后(view-modes 规格:过渡期间敌人不得开始行动)。
        /// </summary>
        public void WhenFinished(Action action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            if (IsRunning)
            {
                _whenFinished.Add(action);
            }
            else
            {
                action();
            }
        }

        private void Update()
        {
            var deltaTime = Time.deltaTime;
            if (!IsRunning || deltaTime <= 0f)
            {
                return;
            }

            Elapsed += deltaTime;
            _phaseElapsed += deltaTime;

            if (Phase == ViewTransitionPhase.Cover)
            {
                if (_phaseElapsed < _coverSeconds)
                {
                    SetCoverage(Smooth(_phaseElapsed / _coverSeconds));
                    return;
                }

                _phaseElapsed -= _coverSeconds;
                SetCoverage(1f);
                Switch();
                if (!IsRunning) return;
            }

            if (Phase == ViewTransitionPhase.Hold)
            {
                if (_phaseElapsed < _holdSeconds)
                {
                    return;
                }

                _phaseElapsed -= _holdSeconds;
                Phase = ViewTransitionPhase.Settle;
            }

            // 宁可早一帧结束,也不让整段过渡超过上限:下一帧就会越过总时长时,这一帧收尾。
            if (Elapsed + deltaTime > Duration || _settleSeconds <= 0f)
            {
                Finish();
                return;
            }

            var progress = Smooth(_phaseElapsed / _settleSeconds);
            SetCoverage(1f - progress);
            _views.SetEntrySettle(1f - progress);
        }

        private void OnDisable() => Abort();

        /// <summary>画面已经盖住:切换房间,换上新档位的镜头装置,从"最远"的落位量开始。</summary>
        private void Switch()
        {
            var previous = _views.Current;
            var whileCovered = _whileCovered;
            _whileCovered = null;
            whileCovered?.Invoke();
            if (!IsRunning) return; // 搭建失败，房间流程已终止本次切换。

            _views.Enter(_targetProfile, _targetContext);
            _views.SetEntrySettle(1f);

            // 切换房间的回调里玩家可能是新建的:确保现在的玩家带着无敌标记。
            Protect();

            _entry = new ViewModeEntry(_targetProfile, previous, _seenThisRun.Add(_targetProfile.Id));
            Phase = ViewTransitionPhase.Hold;
            Switched?.Invoke(_entry);
            if (_entry.ModeChanged)
            {
                ControlHintRequested?.Invoke(_entry);
            }
        }

        private void Finish()
        {
            _views.SetEntrySettle(0f);
            SetCoverage(0f);
            Unprotect();
            Phase = ViewTransitionPhase.None;
            _targetProfile = null;
            _targetContext = null;
            Completed?.Invoke(_entry);

            var pending = _whenFinished.ToArray();
            _whenFinished.Clear();
            foreach (var action in pending)
            {
                action();
            }
        }

        /// <summary>组件被停用或销毁时过渡还没走完:撤掉遮罩和无敌标记,不留半截状态。</summary>
        internal void Abort()
        {
            if (!IsRunning)
            {
                return;
            }

            Phase = ViewTransitionPhase.None;
            _whileCovered = null;
            _whenFinished.Clear();
            Unprotect();
            SetCoverage(0f);
            if (_views != null && _views.IsActive)
            {
                _views.SetEntrySettle(0f);
            }
        }

        private void Protect()
        {
            var player = _combat.Player;
            if (player == null || _protected.Contains(player.Unit))
            {
                return;
            }

            player.Unit.Invincibility.Add(InvincibilitySources.Transition);
            _protected.Add(player.Unit);
        }

        private void Unprotect()
        {
            foreach (var unit in _protected)
            {
                unit.Invincibility.Remove(InvincibilitySources.Transition);
            }

            _protected.Clear();
        }

        private void SetCoverage(float coverage)
        {
            Coverage = Mathf.Clamp01(coverage);
            _cover?.SetCoverage(Coverage);
        }

        private static float Smooth(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
    }
}
