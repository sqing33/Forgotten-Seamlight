using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Enemies;
using UnityEngine;

namespace Shards.Game.Enemies
{
    public sealed partial class EnemyActor
    {
        private AffixDef _shieldDef;
        private float _shieldTimer;
        private GameObject _shieldVisual;
        private MaterialPropertyBlock _flash;
        private float _transitionRemaining;
        private CombatUnit _protectedPlayer;
        private float _summonTimer;
        private int _nextAttack;
        private float _chargeDistance;
        private readonly HitShapeDef _sweep = new HitShapeDef { Kind = HitShapeKind.Box };
        private EnemyWatchdog _watchdog;
        private AffixDef _swiftDef;
        private AffixDef _leechDef;
        private AffixDef _elementalDef;
        private AffixDef _summonDef;
        private bool _summonCalled;
        private EnemySupportDef _supportDef;
        private float _supportTimer;

        public EnemyStats Stats { get; private set; }
        public bool IsElite => Stats.IsElite;
        public bool IsBoss => Def.IsBoss;
        public int PackId { get; private set; }
        public IReadOnlyList<string> Affixes => Stats.Affixes;
        public float Shield { get; private set; }
        public int PhaseIndex { get; private set; }
        public BossPhaseDef Phase => Def.Boss?.Phases[PhaseIndex];
        public bool IsTransitioning => _transitionRemaining > 0f;
        public bool WasRemoved { get; private set; }
        public EnemyActor Summoner { get; private set; }
        public event Action<EnemyActor, float> ShieldChanged;

        private void InitializeTraits(EnemyStats stats, int packId, EnemyActor summoner)
        {
            Stats = stats;
            PackId = packId;
            Summoner = summoner;
            HealthBarVisible = IsElite || IsBoss;
            _flash = new MaterialPropertyBlock();
            _flash.SetColor("_BaseColor", Color.white);
            _flash.SetColor("_Color", Color.white);
            if (Def.WeakPoint != null) Actor.WeakPointTest = IsWeakPoint;
            _supportDef = Def.Support;
            if (_supportDef != null) _supportTimer = _supportDef.Interval;
            if (Def.Guard != null) _subscriptions.Subscribe<DamageStageEvent>(AbsorbGuard, int.MaxValue);
            foreach (var id in Affixes)
            {
                var affix = _context.World.Content.Affixes.Get(id);
                switch (affix.Behavior)
                {
                    case ShieldAffix.BehaviorId:
                        _shieldDef = affix;
                        _shieldTimer = affix.GetValue(ShieldAffix.FirstDelay);
                        _shieldVisual = EnemySilhouettes.CreateShield(transform);
                        _subscriptions.Subscribe<DamageStageEvent>(AbsorbDamage, int.MaxValue);
                        break;
                    case SwiftAffix.BehaviorId:
                        _swiftDef = affix;
                        if (_navigator != null) _navigator.SpeedScale = affix.GetValue(SwiftAffix.SpeedScale);
                        break;
                    case LeechAffix.BehaviorId:
                        _leechDef = affix;
                        break;
                    case ElementalAffix.BehaviorId:
                        _elementalDef = affix;
                        break;
                    case SummonAffix.BehaviorId:
                        _summonDef = affix;
                        break;
                }
            }
            if (_leechDef != null || _elementalDef != null) _subscriptions.Subscribe<AfterHitEvent>(OnAfterHitAffix);
            if (_context.Director != null && _context.Director.Room != null)
                _watchdog = new EnemyWatchdog(_context, this);
        }

        // Spawned 的订阅者此时已经能挂上生命条并读取全套词缀。
        internal void AnnounceHealth()
        {
            if (HealthBarVisible) HealthChanged?.Invoke(this, HealthFraction);
        }

        private bool IsWeakPoint(Vector3 point, Vector3 incoming)
        {
            incoming.y = 0f;
            return incoming.sqrMagnitude > 1e-6f && Def.WeakPoint.IsHit(Vector3.Angle(Actor.Facing, -incoming));
        }

        private void AbsorbDamage(DamageStageEvent evt)
        {
            var damage = evt.Context;
            if (evt.Stage != DamageStage.World || damage.Target != Unit || Shield <= 0f || damage.Amount <= 0f) return;
            var absorbed = Mathf.Min(Shield, damage.Amount);
            damage.Amount -= absorbed;
            SetShield(Shield - absorbed);
        }

        private void SetShield(float value)
        {
            Shield = value;
            _shieldVisual.SetActive(value > 0f);
            ShieldChanged?.Invoke(this, value);
        }

        /// <summary>盾卫的正面格挡:来自正面夹角内的命中把伤害降为 0,绕到背后才伤得到。</summary>
        private void AbsorbGuard(DamageStageEvent evt)
        {
            var damage = evt.Context;
            if (evt.Stage != DamageStage.World || damage.Target != Unit || damage.Amount <= 0f) return;
            if (Def.Guard == null || !Def.Guard.Covers(damage.Hit.HitAngleFromFacing)) return;
            damage.Amount = 0f;
        }

        /// <summary>吸血与元素:只在敌人自己的直接命中(非状态伤害)结算之后触发。</summary>
        private void OnAfterHitAffix(AfterHitEvent evt)
        {
            if (evt == null || evt.Hit == null || evt.Result == null || !ReferenceEquals(evt.Hit.Attacker, Unit)) return;
            if (evt.Hit.Kind == AttackKind.Status) return;
            if (evt.Result.Outcome != HitOutcome.Damaged || !(evt.Result.HealthLost > 0f)) return;
            if (_leechDef != null) Unit.Heal(LeechAffix.HealAmount(_leechDef, evt.Result.HealthLost));
            if (_elementalDef != null && evt.Hit.Target != null && !evt.Hit.Target.IsDead)
                evt.Hit.Target.Statuses.Apply(ElementalAffix.StatusId, ElementalAffix.Stacks(_elementalDef), Unit);
        }

        /// <summary>支援者:治疗半径内的其他敌人。</summary>
        private void SupportAllies()
        {
            if (_supportDef == null) return;
            var radius = _supportDef.Radius * _supportDef.Radius;
            foreach (var other in _context.Director.Enemies)
            {
                if (other == null || other.IsDead || ReferenceEquals(other, this)) continue;
                if ((other.Position - Position).sqrMagnitude > radius) continue;
                other.Unit.Heal(other.Unit.MaxHealth * _supportDef.HealFraction);
            }
        }

        public float SwiftSpeedScale => _swiftDef != null ? _swiftDef.GetValue(SwiftAffix.SpeedScale) : 1f;
        public float SwiftGapScale => _swiftDef != null ? _swiftDef.GetValue(SwiftAffix.GapScale) : 1f;
        public float SwiftWindupScale => _swiftDef != null ? _swiftDef.GetValue(SwiftAffix.WindupScale) : 1f;
        public bool HasSummonAffix => _summonDef != null;
        public bool SummonCalled => _summonCalled;

        private bool TickTraits(float dt)
        {
            if (_watchdog != null && _watchdog.Tick(dt))
            {
                if (!IsDead)
                {
                    AbandonAttack();
                    State = EnemyState.Gap;
                    _gapRemaining = _context.Config.SpawnProtection;
                }
                return true;
            }
            if (!_context.Displacement.AllowsVerticalMotion)
                transform.position = _context.Displacement.ResolvePosition(Position);

            if (_shieldDef != null && (_shieldTimer -= dt) <= 0f)
            {
                _shieldTimer = _shieldDef.GetValue(ShieldAffix.Interval);
                SetShield(ShieldAffix.ShieldAmount(_shieldDef, Unit.MaxHealth));
            }
            if (_supportDef != null && Unit.CanAct && (_supportTimer -= dt) <= 0f)
            {
                _supportTimer = _supportDef.Interval;
                SupportAllies();
            }
            if (_summonDef != null && !_summonCalled && HealthFraction <= SummonAffix.Threshold(_summonDef))
            {
                _summonCalled = true;
                _context.Director.QueueSummons(this, new BossSummonDef
                {
                    Enemy = Def.Id,
                    Count = SummonAffix.CountOf(_summonDef),
                    Interval = 1f,
                    MaxAlive = SummonAffix.CountOf(_summonDef),
                });
            }
            if (!IsBoss) return false;
            CheckPhase();
            if (IsTransitioning)
            {
                _transitionRemaining = Mathf.Max(0f, _transitionRemaining - dt);
                var progress = 1f - _transitionRemaining / Def.Boss.TransitionDuration;
                transform.localScale = Vector3.one * (Stats.SizeScale + 0.18f * Mathf.Sin(progress * Mathf.PI));
                transform.Rotate(Vector3.up, 360f * dt / Def.Boss.TransitionDuration);
                if (!IsTransitioning)
                {
                    ReleaseProtection();
                    State = EnemyState.Gap;
                    Summon();
                }
                return true;
            }
            if (Phase.Summon != null && (_summonTimer -= dt) <= 0f) Summon();
            return false;
        }

        private void Summon()
        {
            if (Phase.Summon == null) return;
            _summonTimer = Phase.Summon.Interval;
            _context.Director.QueueSummons(this, Phase.Summon);
        }

        private void CheckPhase()
        {
            var next = Def.Boss.PhaseIndexAt(HealthFraction);
            if (next <= PhaseIndex || IsTransitioning) return;
            PhaseIndex = next;
            _nextAttack = Phase.Attacks.Count - 1;
            _transitionRemaining = Def.Boss.TransitionDuration;
            _protectedPlayer = _context.Player?.Unit;
            _protectedPlayer?.Invincibility.Add(InvincibilitySources.PhaseChange);
            Unit.Invincibility.Add(InvincibilitySources.PhaseChange);
            AbandonAttack();
            _navigator.Stop();
            _gapRemaining = 0f;
            State = EnemyState.PhaseChange;
        }

        private void ReleaseProtection()
        {
            _protectedPlayer?.Invincibility.Remove(InvincibilitySources.PhaseChange);
            _protectedPlayer = null;
            Unit?.Invincibility.Remove(InvincibilitySources.PhaseChange);
        }

        private void ReleaseTraits()
        {
            if (IsTransitioning)
            {
                ReleaseProtection();
                _transitionRemaining = 0f;
            }
            _subscriptions?.Revoke();
        }

        internal void RemoveWithoutKill()
        {
            if (IsDead) return;
            WasRemoved = true;
            Unit.SetHealth(0f);
            Die();
        }

        private void TickCharge(float dt)
        {
            // 结算这一帧真正走过的长方形,包括一帧跨过整个生效窗口的情形。
            var timeline = _currentAttack.Timeline;
            var progress = _attack.IsActiveWindow ? _attack.PhaseProgress : 1f;
            var wanted = timeline.Lunge * progress;
            var from = Position;
            _navigator.Charge(_attackPlanarDirection, Mathf.Max(0f, wanted - _chargeDistance), dt);
            _chargeDistance = wanted;
            var shape = timeline.Shape;
            _sweep.Width = shape.Width;
            _sweep.Height = shape.Height;
            _sweep.Offset = shape.Offset;
            _sweep.Length = shape.Length + Vector3.Distance(from, Position);
            QueryMeleeHits(_sweep, from);
        }
    }
}
