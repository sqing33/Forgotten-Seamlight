using System;
using Shards.Core.Combat;
using Shards.Core.Weapons;
using Shards.Game.Characters;
using Shards.Game.Player;
using UnityEngine;

namespace Shards.Game.Weapons
{
    /// <summary>
    /// 近战武器的表现(任务 8.6):由代码驱动的挥砍动作,加上一条看得见的刀光轨迹。
    /// <list type="bullet">
    /// <item>挥砍是"手"的动作:攻击开始时记下武器挂架的原始姿势,起手抬刀、生效窗口横扫、收招回位。
    /// 挂架本身由镜头装置决定挂在手上还是视图锚点上(design.md D9),所以第一人称、越肩、俯视共用同一段动作。</item>
    /// <item>刀光是 <see cref="TrailRenderer"/>:只在生效窗口里发射,取样点挂在武器前端,刀扫过哪里就画出哪里。</item>
    /// <item>轨迹颜色跟着玩家当前的附魔走(火焰橙、冰霜青,见 <see cref="Shards.Core.Combat.Elements"/>);
    /// 没有附魔时用这把武器自己的冷色。</item>
    /// </list>
    /// 这里不判断视角档位:武器挂在哪儿是镜头装置的事,它只负责"刀怎么动"。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MeleeWeaponPresenter : MonoBehaviour
    {
        private const float TrailLifetime = 0.2f;
        private const float TipForward = 0.95f;
        private const float RaisedPitch = -55f;
        private const float RaisedYaw = -50f;
        private const float ThroughPitch = 25f;
        private const float ThroughYaw = 70f;

        private PlayerCharacter _character;
        private PlayerWeapons _weapons;
        private Transform _mount;
        private TrailRenderer _trail;
        private Transform _tip;
        private Material _trailMaterial;
        private Vector3 _basePosition;
        private Quaternion _baseRotation;
        private AttackRunner _attack;
        private WeaponInstance _weapon;
        private int _stage;
        private bool _posing;

        /// <summary>一次近战攻击开始挥砍。</summary>
        public event Action<WeaponInstance, AttackRunner> SwingStarted;

        /// <summary>这段挥砍是不是剑的终结段(动作更大)。</summary>
        public bool IsFinisher { get; private set; }

        /// <summary>是否正在挥砍(动作还没结束)。</summary>
        public bool IsSwinging => _attack != null && _attack.IsRunning;

        /// <summary>刀光轨迹此刻是否可见:正在发射并且已经取到至少两个点。</summary>
        public bool TrailVisible => _trail != null && _trail.emitting && _trail.positionCount >= 2;

        /// <summary>刀光轨迹当前的取样点数;没有轨迹时为零。</summary>
        public int TrailSampleCount => _trail != null ? _trail.positionCount : 0;

        /// <summary>武器挂架此刻的本地旋转。挥砍时它每一帧都在变。</summary>
        public Quaternion WeaponLocalRotation => _mount != null ? _mount.localRotation : Quaternion.identity;

        /// <summary>刀光轨迹的渲染器(测试按它取颜色、数像素)。</summary>
        public TrailRenderer Trail => _trail;

        internal void Initialize(PlayerCharacter character, PlayerWeapons weapons)
        {
            _character = character ? character : throw new ArgumentNullException(nameof(character));
            _weapons = weapons ? weapons : throw new ArgumentNullException(nameof(weapons));
            _weapons.AttackStarted += OnAttackStarted;
            _weapons.AttackPhaseChanged += OnAttackPhaseChanged;
            _weapons.AttackEnded += OnAttackEnded;
            BuildTrail();
        }

        private void OnDestroy()
        {
            if (_weapons != null)
            {
                _weapons.AttackStarted -= OnAttackStarted;
                _weapons.AttackPhaseChanged -= OnAttackPhaseChanged;
                _weapons.AttackEnded -= OnAttackEnded;
            }

            if (_trailMaterial != null)
            {
                Destroy(_trailMaterial);
            }
        }

        private void OnAttackStarted(WeaponInstance weapon, AttackRunner attack)
        {
            _mount = _character.Avatar != null ? _character.Avatar.HeldWeapon : null;
            if (weapon.Category != Shards.Core.Data.WeaponCategory.Melee || _mount == null)
            {
                // 远程武器没有挥砍;技能投射物的表现归投射物系统。
                _attack = null;
                _weapon = null;
                return;
            }

            _attack = attack;
            _weapon = weapon;
            _stage = weapon.Combo != null ? weapon.Combo.CurrentStage : 0;
            IsFinisher = weapon.Combo != null && weapon.Combo.IsFinisher;
            _basePosition = _mount.localPosition;
            _baseRotation = _mount.localRotation;
            _posing = true;
            RecolorTrail();
            SwingStarted?.Invoke(weapon, attack);
        }

        private void OnAttackPhaseChanged(WeaponInstance weapon, AttackRunner attack, AttackPhase phase)
        {
            if (!ReferenceEquals(attack, _attack) || _trail == null)
            {
                return;
            }

            // 只在刀真的在挥的那一段画轨迹;起手和收招不画,轨迹才是一道干净的弧。
            _trail.emitting = phase == AttackPhase.Active;
        }

        private void OnAttackEnded(WeaponInstance weapon, AttackRunner attack, AttackEndReason reason)
        {
            if (!ReferenceEquals(attack, _attack))
            {
                return;
            }

            _posing = false;
            if (_mount != null)
            {
                _mount.localPosition = _basePosition;
                _mount.localRotation = _baseRotation;
            }

            if (_trail != null)
            {
                _trail.emitting = false;
            }

            _attack = null;
            _weapon = null;
        }

        private void LateUpdate()
        {
            if (_mount == null)
            {
                _mount = _character != null && _character.Avatar != null ? _character.Avatar.HeldWeapon : null;
                if (_mount == null)
                {
                    return;
                }

                BuildTrailIfNeeded();
            }

            if (!_posing || _attack == null)
            {
                // 不挥砍时跟着模型走:模型换代(换武、拾取)之后原始姿势会变。
                if (!IsSwinging)
                {
                    _basePosition = _mount.localPosition;
                    _baseRotation = _mount.localRotation;
                }

                return;
            }

            ApplySwingPose(_attack);
        }

        /// <summary>按攻击时间轴的阶段摆出这一帧的挥砍姿势。</summary>
        private void ApplySwingPose(AttackRunner attack)
        {
            var def = attack.Def;
            var direction = _stage % 2 == 0 ? 1f : -1f;
            var scale = IsFinisher ? 1.35f : 1f;
            var raised = Quaternion.Euler(RaisedPitch * scale, RaisedYaw * scale * direction, 0f);
            var through = Quaternion.Euler(ThroughPitch * scale, ThroughYaw * scale * direction, 0f);

            switch (attack.Phase)
            {
                case AttackPhase.Windup:
                {
                    var t = Smooth(def.Windup > 0f ? attack.PhaseTime / def.Windup : 1f);
                    _mount.localRotation = _baseRotation * Quaternion.Slerp(Quaternion.identity, raised, t);
                    break;
                }

                case AttackPhase.Active:
                {
                    var t = Smooth(def.Active > 0f ? attack.PhaseTime / def.Active : 1f);
                    _mount.localRotation = _baseRotation * Quaternion.Slerp(raised, through, t);
                    break;
                }

                case AttackPhase.Recovery:
                {
                    var t = Smooth(def.Recovery > 0f ? attack.PhaseTime / def.Recovery : 1f);
                    _mount.localRotation = _baseRotation * Quaternion.Slerp(through, Quaternion.identity, t);
                    break;
                }
            }
        }

        private static float Smooth(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

        /// <summary>轨迹颜色跟着附魔:火焰橙、冰霜青,没有附魔用冷色。</summary>
        private void RecolorTrail()
        {
            if (_trail == null)
            {
                return;
            }

            var color = CombatVisualKit.TrailColor;
            if (_character != null)
            {
                if (_character.Unit.Enchants.HasElement(Elements.Fire))
                {
                    color = CombatVisualKit.FireColor;
                }
                else if (_character.Unit.Enchants.HasElement(Elements.Frost))
                {
                    color = CombatVisualKit.FrostColor;
                }
            }

            _trail.startColor = color;
            _trail.endColor = new Color(color.r, color.g, color.b, 0f);
            if (_trailMaterial != null)
            {
                CombatVisualKit.SetColor(_trailMaterial, color);
            }
        }

        private void BuildTrail()
        {
            _trailMaterial = CombatVisualKit.CreateTransparentMaterial(CombatVisualKit.TrailColor);

            // 轨迹的取样点必须自己动:它挂在武器前端,挂架一转它就沿弧线移动,TrackRenderer 记下这条弧。
            // 如果把它放在挂架的原点上,挂架只转不平移,轨迹就永远是一个点。
            var trailObject = new GameObject("Weapon Trail");
            trailObject.transform.SetParent(transform, false);
            trailObject.transform.localPosition = Vector3.forward * TipForward;
            _tip = trailObject.transform;

            _trail = trailObject.AddComponent<TrailRenderer>();
            _trail.material = _trailMaterial;
            _trail.time = TrailLifetime;
            _trail.minVertexDistance = 0.02f;
            _trail.startWidth = 0.16f;
            _trail.endWidth = 0.02f;
            _trail.numCapVertices = 2;
            _trail.emitting = false;
            _trail.autodestruct = false;
            _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trail.startColor = CombatVisualKit.TrailColor;
            _trail.endColor = new Color(CombatVisualKit.TrailColor.r, CombatVisualKit.TrailColor.g, CombatVisualKit.TrailColor.b, 0f);
            _trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
        }

        /// <summary>轨迹取样点跟着武器前端:武器挂架换了挂点、换了模型之后重新挂上去。</summary>
        private void BuildTrailIfNeeded()
        {
            if (_trail == null)
            {
                return;
            }

            if (_trail.transform.parent != _mount)
            {
                _trail.transform.SetParent(_mount, false);
                _trail.transform.localPosition = Vector3.forward * TipForward;
                _trail.transform.localRotation = Quaternion.identity;
                _trail.Clear();
            }
        }
    }
}
