using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Interaction;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>赛博朋克机关的公共基类:用来在射线里识别"这是世界的装置"。</summary>
    public abstract class CyberDeviceBase : MonoBehaviour
    {
        public string Zone { get; internal set; } = "default";
    }

    /// <summary>电闸终端:交互后按 zone 联动电动闸门与炮塔的供电。</summary>
    public sealed class CyberBreaker : CyberDeviceBase, IInteractable
    {
        public bool Powered { get; private set; }

        public event Action<CyberBreaker, bool> Toggled;

        internal readonly List<CyberShutter> Shutters = new List<CyberShutter>();
        internal readonly List<CyberTurret> Turrets = new List<CyberTurret>();

        private MeshRenderer _indicator;
        private GameObject _focusRing;

        public Vector3 InteractionPoint => transform.position + Vector3.up * 1.15f;

        public string PromptKey => Powered ? "cyber.zone.power.off" : "cyber.zone.power.on";

        public bool IsAvailable => true;

        public void SetFocused(bool focused)
        {
            if (_focusRing != null) _focusRing.SetActive(focused);
        }

        public void Interact(Interactor interactor) => Toggle();

        public void Toggle() => SetPowered(!Powered);

        public void SetPowered(bool powered)
        {
            if (Powered == powered) return;
            Powered = powered;
            foreach (var shutter in Shutters) shutter.SetOpen(powered);
            foreach (var turret in Turrets) turret.SetOnline(powered);
            if (_indicator != null)
            {
                _indicator.sharedMaterial = powered ? CyberpunkWorld.PoweredIndicator : CyberpunkWorld.UnpoweredIndicator;
            }

            Toggled?.Invoke(this, powered);
        }

        internal void BindVisuals(MeshRenderer indicator, GameObject focusRing)
        {
            _indicator = indicator;
            _focusRing = focusRing;
        }
    }

    /// <summary>电动闸门:断电落下封住巷口,合闸升起让出通路。关闭时碰撞体挡人挡弹。</summary>
    public sealed class CyberShutter : CyberDeviceBase
    {
        public bool IsOpen { get; private set; }

        public bool IsAnimating => !Mathf.Approximately(_progress, IsOpen ? 1f : 0f);

        private Transform _panel;
        private BoxCollider _collider;
        private float _closedY;
        private float _travel;
        private float _progress;

        public Vector3 PanelWorldPosition => _panel != null ? _panel.position : transform.position;

        internal void Bind(Transform panel, BoxCollider collider, float closedY, float travel)
        {
            _panel = panel;
            _collider = collider;
            _closedY = closedY;
            _travel = travel;
            _panel.localPosition = new Vector3(_panel.localPosition.x, _closedY, _panel.localPosition.z);
        }

        public void SetOpen(bool open)
        {
            IsOpen = open;
            // 打开时立刻放行(面板正在升起),关闭时立刻挡住(面板正在落下),不留穿模窗口。
            if (_collider != null) _collider.enabled = !open;
        }

        public void Tick(float deltaTime)
        {
            if (_panel == null || !(deltaTime > 0f)) return;
            var target = IsOpen ? 1f : 0f;
            if (Mathf.Approximately(_progress, target)) return;
            _progress = Mathf.MoveTowards(_progress, target, deltaTime / 0.5f);
            var position = _panel.localPosition;
            position.y = _closedY + _travel * _progress;
            _panel.localPosition = position;
        }
    }

    /// <summary>炮塔的归属阵营。</summary>
    public enum CyberTurretAllegiance
    {
        Enemy = 0,
        Player = 1,
    }

    /// <summary>自动炮塔:骇入改归属,过载掉耐久,耐久耗尽烧毁停火。上线后才开火。</summary>
    public sealed class CyberTurret : CyberDeviceBase, IInteractable
    {
        public const float HackCooldownSeconds = 8f;
        public const float FireIntervalSeconds = 0.9f;
        public const float Range = 16f;
        public const float Damage = 6f;

        public CyberTurretAllegiance Allegiance { get; private set; } = CyberTurretAllegiance.Enemy;

        public bool Online { get; private set; }

        public bool BurnedOut { get; private set; }

        public int Integrity { get; private set; } = 2;

        public float HackCooldown { get; private set; }

        public float FireCooldown { get; private set; }

        public bool CanFire => Online && !BurnedOut && FireCooldown <= 0f;

        private Transform _head;
        private MeshRenderer _ring;
        private GameObject _focusRing;

        public Vector3 MuzzlePosition => _head != null ? _head.position + _head.forward * 0.72f + Vector3.up * 0.02f : transform.position + Vector3.up * 1.4f;

        public Vector3 InteractionPoint => transform.position + Vector3.up * 1.2f;

        public string PromptKey => BurnedOut
            ? "cyber.turret.burned"
            : (Online ? "cyber.turret.hack" : "cyber.turret.offline");

        public bool IsAvailable => !BurnedOut && Online && HackCooldown <= 0f;

        public void SetFocused(bool focused)
        {
            if (_focusRing != null) _focusRing.SetActive(focused);
        }

        public void Interact(Interactor interactor) => Hack();

        /// <summary>玩家骇入:归属翻转,进入冷却。</summary>
        public bool Hack()
        {
            if (!IsAvailable) return false;
            FlipAllegiance();
            HackCooldown = HackCooldownSeconds;
            UpdateVisual();
            return true;
        }

        public void SetOnline(bool online)
        {
            if (Online == online) return;
            Online = online;
            UpdateVisual();
        }

        /// <summary>过载蜂的改写脉冲:归属翻转并掉一层耐久;耐久耗尽烧毁,不再攻击。</summary>
        public bool Overload()
        {
            if (BurnedOut) return false;
            Integrity--;
            if (Integrity <= 0)
            {
                Integrity = 0;
                BurnedOut = true;
            }
            else
            {
                FlipAllegiance();
            }

            UpdateVisual();
            return true;
        }

        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f)) return;
            HackCooldown = Mathf.Max(0f, HackCooldown - deltaTime);
            FireCooldown = Mathf.Max(0f, FireCooldown - deltaTime);
        }

        /// <summary>朝敌对阵营开一枪:命中结算走正式 HitRequest,没有攻击者、阵营显式给出。</summary>
        public bool TryFire(GameBootstrap boot)
        {
            if (!CanFire || boot == null) return false;
            var hostile = Allegiance == CyberTurretAllegiance.Player ? Faction.Enemy : Faction.Player;
            var muzzle = MuzzlePosition;
            CombatActor best = null;
            var bestDistance = Range * Range;
            foreach (var actor in boot.Combat.Actors)
            {
                if (actor == null || actor.IsDead || actor.Unit == null || actor.Unit.Faction != hostile) continue;
                var offset = actor.Center - muzzle;
                offset.y = 0f;
                var squared = offset.sqrMagnitude;
                if (squared > Range * Range || squared >= bestDistance) continue;
                var impact = actor.Center;
                var toTarget = impact - muzzle;
                var distance = toTarget.magnitude;
                if (Physics.Linecast(muzzle, impact, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && hit.collider != null
                    && hit.distance < distance - 0.6f
                    && hit.collider.GetComponentInParent<CyberTurret>() != this)
                {
                    continue;
                }

                best = actor;
                bestDistance = squared;
            }

            if (best == null) return false;

            var aim = best.Center - muzzle;
            if (_head != null && aim.sqrMagnitude > 1e-6f)
            {
                var flat = aim;
                flat.y = 0f;
                if (flat.sqrMagnitude > 1e-6f)
                {
                    _head.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
                }
            }

            boot.Combat.ResolveHit(new HitRequest
            {
                Attacker = null,
                AttackFaction = Allegiance == CyberTurretAllegiance.Player ? Faction.Player : Faction.Enemy,
                Target = best.Unit,
                BaseDamage = Damage,
                Kind = AttackKind.Ranged,
                AttackId = boot.Combat.Context.NextAttackId(),
            }, best.Center, aim.normalized);
            FireCooldown = FireIntervalSeconds;
            return true;
        }

        private void FlipAllegiance()
        {
            Allegiance = Allegiance == CyberTurretAllegiance.Enemy
                ? CyberTurretAllegiance.Player
                : CyberTurretAllegiance.Enemy;
            // 翻转后立即刷新环色与枪口姿态,骇入/过载的效果在画面里可读。
            UpdateVisual();
        }

        internal void SetInitialAllegiance(CyberTurretAllegiance allegiance)
        {
            Allegiance = allegiance;
            UpdateVisual();
        }

        internal void BindVisuals(Transform head, MeshRenderer ring, GameObject focusRing)
        {
            _head = head;
            _ring = ring;
            _focusRing = focusRing;
            UpdateVisual();
        }

        private void UpdateVisual()
        {
            if (_ring != null)
            {
                _ring.sharedMaterial = BurnedOut
                    ? CyberpunkWorld.BurnedRing
                    : !Online
                        ? CyberpunkWorld.OfflineRing
                        : (Allegiance == CyberTurretAllegiance.Player ? CyberpunkWorld.PlayerRing : CyberpunkWorld.EnemyRing);
            }

            if (_head != null)
            {
                // 烧毁的炮塔低垂枪口,一眼能看出失效。
                _head.localRotation = BurnedOut ? Quaternion.Euler(-24f, _head.localRotation.eulerAngles.y, 0f) : Quaternion.Euler(0f, _head.localRotation.eulerAngles.y, 0f);
            }
        }
    }
}
