using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Game.Combat;
using Shards.Game.Presentation;
using UnityEngine;

namespace Shards.Game.Weapons
{
    /// <summary>判定调试显示的外观。只是开发用的显示,不是游戏内容。</summary>
    public sealed class AttackDebugConfig
    {
        /// <summary>判定形状轮廓线的粗细(米)。</summary>
        public float LineWidth = 0.06f;

        /// <summary>贴地的轮廓线离地面多高(米),免得和地面重合。</summary>
        public float GroundLift = 0.06f;

        public Color WindupColor = new Color(1f, 0.82f, 0.2f);

        public Color ActiveColor = new Color(1f, 0.25f, 0.2f);

        public Color RecoveryColor = new Color(0.55f, 0.65f, 0.8f);

        /// <summary>阶段条的大小(像素)。</summary>
        public Vector2 BarSize = new Vector2(420f, 16f);

        /// <summary>阶段条离画面底边的距离(像素)。</summary>
        public float BarBottomMargin = 96f;

        public Color BarBackground = new Color(0f, 0f, 0f, 0.6f);

        public Color BarMarkerColor = Color.white;
    }

    /// <summary>阶段条此刻显示的内容:三个阶段各多长、走到了哪里。</summary>
    public readonly struct AttackStageBar
    {
        public AttackStageBar(string label, AttackPhase phase, float windup, float active, float recovery, float elapsed)
        {
            Label = label;
            Phase = phase;
            Windup = windup;
            Active = active;
            Recovery = recovery;
            Elapsed = elapsed;
        }

        /// <summary>时间轴的标识。</summary>
        public string Label { get; }

        public AttackPhase Phase { get; }

        /// <summary>起手、生效窗口、收招各自的时长(秒,收招已计入收招倍率)。</summary>
        public float Windup { get; }

        public float Active { get; }

        public float Recovery { get; }

        /// <summary>这次攻击已经进行了多久(秒)。</summary>
        public float Elapsed { get; }

        public float Total => Windup + Active + Recovery;

        /// <summary>整条时间轴的进度,0 到 1。</summary>
        public float Progress => Total > 0f ? Mathf.Clamp01(Elapsed / Total) : 1f;

        /// <summary>有没有攻击可显示。</summary>
        public bool HasAttack => Phase != AttackPhase.None;
    }

    /// <summary>
    /// 判定调试显示(design.md D8):把正在进行的每一次攻击(玩家的和敌人的)的判定形状画在场景里,颜色随阶段变化,
    /// 并在画面下方画一条阶段条(起手、生效窗口、收招各占多长,现在走到哪里)。用来把动画和判定对齐。
    /// 可以随时开关:<see cref="Visible"/>,或启动参数 <c>-shardsDebugAttacks</c>。
    /// </summary>
    /// <remarks>
    /// 形状用世界里的线条画(任何档位、截图里都看得到),阶段条用即时界面画在屏幕上。
    /// 它只读规则核心的时间轴状态和 <see cref="HitShapeQuery"/> 的摆放,与实际判定用的是同一份数据。
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public sealed class AttackDebugOverlay : MonoBehaviour
    {
        private sealed class Tracked
        {
            public AttackRunner Runner;
            public CombatActor Actor;
        }

        private readonly List<Tracked> _attacks = new List<Tracked>();
        private readonly List<LineRenderer> _lines = new List<LineRenderer>();
        private readonly List<Vector3> _points = new List<Vector3>();
        private readonly Material[] _materials = new Material[3];
        private CombatWorld _world;
        private AttackDebugConfig _config;
        private EffectScope _subscriptions;
        private bool _visible;

        /// <summary>调试显示是否打开。</summary>
        public bool Visible
        {
            get => _visible;
            set
            {
                if (_visible == value)
                {
                    return;
                }

                _visible = value;
                if (!value)
                {
                    HideLines(0);
                    StageBar = default;
                }
            }
        }

        /// <summary>此刻画着多少个判定形状。</summary>
        public int VisibleShapeCount { get; private set; }

        /// <summary>阶段条此刻显示的内容;关着或没有攻击时 <see cref="AttackStageBar.HasAttack"/> 为假。</summary>
        public AttackStageBar StageBar { get; private set; }

        /// <summary>此刻跟踪着多少次正在进行的攻击(不论显示是否打开)。</summary>
        public int TrackedAttackCount => _attacks.Count;

        public void Initialize(CombatWorld world, AttackDebugConfig config)
        {
            _world = world ? world : throw new ArgumentNullException(nameof(world));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _subscriptions = new EffectScope(this, world.Bus);
            _subscriptions.Subscribe<AttackStartedEvent>(OnAttackStarted);
        }

        public void Toggle() => Visible = !Visible;

        /// <summary>第 <paramref name="index"/> 个判定形状的轮廓(世界坐标);给测试核对画的位置用。</summary>
        public Vector3[] GetOutline(int index)
        {
            var line = _lines[index];
            var points = new Vector3[line.positionCount];
            line.GetPositions(points);
            return points;
        }

        private void OnAttackStarted(AttackStartedEvent evt)
        {
            var actor = CombatWorld.ActorOf(evt.Attack.Owner);
            if (actor == null)
            {
                return;
            }

            foreach (var tracked in _attacks)
            {
                if (ReferenceEquals(tracked.Runner, evt.Attack))
                {
                    return;
                }
            }

            _attacks.Add(new Tracked { Runner = evt.Attack, Actor = actor });
        }

        private void LateUpdate()
        {
            // 已经结束的攻击、已经不在场景里的单位不再跟踪。
            for (var i = _attacks.Count - 1; i >= 0; i--)
            {
                if (!_attacks[i].Runner.IsRunning || _attacks[i].Actor == null)
                {
                    _attacks.RemoveAt(i);
                }
            }

            if (!_visible)
            {
                VisibleShapeCount = 0;
                return;
            }

            Tracked focus = null;
            var player = _world.Player;
            for (var i = 0; i < _attacks.Count; i++)
            {
                var tracked = _attacks[i];
                DrawShape(i, tracked);
                if (focus == null || ReferenceEquals(tracked.Actor, player))
                {
                    focus = tracked;
                }
            }

            HideLines(_attacks.Count);
            VisibleShapeCount = _attacks.Count;
            StageBar = focus != null ? DescribeStages(focus.Runner) : default;
        }

        private void DrawShape(int index, Tracked tracked)
        {
            var runner = tracked.Runner;
            var pose = AttackPose.FromActor(tracked.Actor);
            var shape = ResolveShape(runner);
            _world.HitQuery.BuildOutline(shape, pose, _points);

            // 贴地的形状抬高一点,免得和地面重合。
            if (shape.Kind == HitShapeKind.Sector || shape.Kind == HitShapeKind.Box)
            {
                for (var i = 0; i < _points.Count; i++)
                {
                    _points[i] += Vector3.up * _config.GroundLift;
                }
            }

            var line = GetLine(index);
            line.positionCount = _points.Count;
            line.SetPositions(_points.ToArray());
            line.sharedMaterial = MaterialFor(runner.Phase);
            line.gameObject.SetActive(true);
        }

        /// <summary>实际用于判定的形状:玩家武器的近战范围会被属性放大,取放大之后的。</summary>
        private HitShapeDef ResolveShape(AttackRunner runner)
        {
            var weapon = _world.Build != null ? _world.Build.Weapons.FindByRunner(runner) : null;
            return weapon != null ? weapon.GetHitShape(runner.Def) : runner.Def.Shape;
        }

        private static AttackStageBar DescribeStages(AttackRunner runner)
        {
            var def = runner.Def;
            var recovery = def.Recovery * Mathf.Max(0f, runner.RecoveryScale);
            var elapsed = runner.PhaseTime;
            if (runner.Phase == AttackPhase.Active)
            {
                elapsed += def.Windup;
            }
            else if (runner.Phase == AttackPhase.Recovery)
            {
                elapsed += def.Windup + def.Active;
            }

            return new AttackStageBar(def.Id ?? string.Empty, runner.Phase, def.Windup, def.Active, recovery, elapsed);
        }

        private LineRenderer GetLine(int index)
        {
            while (_lines.Count <= index)
            {
                var lineObject = new GameObject($"Hit Shape {_lines.Count + 1}");
                lineObject.transform.SetParent(transform, false);
                var line = lineObject.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.loop = true;
                line.widthMultiplier = _config.LineWidth;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                lineObject.SetActive(false);
                _lines.Add(line);
            }

            return _lines[index];
        }

        private void HideLines(int from)
        {
            for (var i = from; i < _lines.Count; i++)
            {
                _lines[i].gameObject.SetActive(false);
            }

            if (from == 0)
            {
                VisibleShapeCount = 0;
            }
        }

        private Material MaterialFor(AttackPhase phase)
        {
            var slot = phase == AttackPhase.Active ? 1 : phase == AttackPhase.Recovery ? 2 : 0;
            if (_materials[slot] == null)
            {
                _materials[slot] = PrimitiveKit.CreateMaterial(ColorFor(phase));
            }

            return _materials[slot];
        }

        private Color ColorFor(AttackPhase phase)
        {
            switch (phase)
            {
                case AttackPhase.Active: return _config.ActiveColor;
                case AttackPhase.Recovery: return _config.RecoveryColor;
                default: return _config.WindupColor;
            }
        }

        private void OnGUI()
        {
            if (!_visible || !StageBar.HasAttack || Event.current.type != EventType.Repaint)
            {
                return;
            }

            var bar = StageBar;
            var size = _config.BarSize;
            var left = (Screen.width - size.x) * 0.5f;
            var top = Screen.height - _config.BarBottomMargin - size.y;
            var previous = GUI.color;

            GUI.color = _config.BarBackground;
            GUI.DrawTexture(new Rect(left - 2f, top - 2f, size.x + 4f, size.y + 4f), Texture2D.whiteTexture);

            var total = Mathf.Max(bar.Total, 1e-4f);
            var windupWidth = size.x * bar.Windup / total;
            var activeWidth = size.x * bar.Active / total;
            GUI.color = _config.WindupColor;
            GUI.DrawTexture(new Rect(left, top, windupWidth, size.y), Texture2D.whiteTexture);
            GUI.color = _config.ActiveColor;
            GUI.DrawTexture(new Rect(left + windupWidth, top, activeWidth, size.y), Texture2D.whiteTexture);
            GUI.color = _config.RecoveryColor;
            GUI.DrawTexture(new Rect(left + windupWidth + activeWidth, top, size.x - windupWidth - activeWidth, size.y), Texture2D.whiteTexture);

            GUI.color = _config.BarMarkerColor;
            GUI.DrawTexture(new Rect(left + size.x * bar.Progress - 1f, top - 4f, 2f, size.y + 8f), Texture2D.whiteTexture);
            GUI.Label(new Rect(left, top - 24f, size.x, 20f), $"{bar.Label}  {bar.Phase}  {bar.Elapsed:F2}/{bar.Total:F2}s");
            GUI.color = previous;
        }

        private void OnDestroy()
        {
            _subscriptions?.Revoke();
            foreach (var material in _materials)
            {
                if (material != null)
                {
                    Destroy(material);
                }
            }
        }
    }
}
