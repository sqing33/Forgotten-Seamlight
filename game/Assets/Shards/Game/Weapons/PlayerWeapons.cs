using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Weapons;
using Shards.Game.Combat;
using Shards.Game.Player;
using UnityEngine;

namespace Shards.Game.Weapons
{
    /// <summary>
    /// 武器运行时(任务 8.1):规则核心的武器库存(<see cref="WeaponInventory"/>)在游戏层的那一半。
    /// <list type="bullet">
    /// <item>三个固定的语义动作对应手持武器的三种操作:普攻、专属动作、武器技能(weapons 规格"每把武器三种操作")。
    /// 连击、连射与热量、格挡与瞄准、技能冷却都是规则核心的事,这里只把按键交过去。</item>
    /// <item>攻击按规则核心的时间轴推进(design.md D8);近战攻击在生效窗口里,用当前的瞄准结果把时间轴的判定形状摆到世界里
    /// 做重叠查询,碰到的每个目标每次攻击只交给命中结算一次。远程攻击由规则核心发出生成投射物的请求。</item>
    /// <item>攻击期间的移动减速走 <see cref="PlayerController.BeginAttackSlowdown"/>;时间轴带突进距离时在起手与生效窗口里走完。</item>
    /// </list>
    /// 这里不知道当前是哪个视角档位:方向只来自角色的 <see cref="Views.AimState"/>,位移经位移入口(design.md D6)。
    /// 换武的输入与手持模型的更换是任务 8.5。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerWeapons : MonoBehaviour, ICombatTickable
    {
        private readonly List<HitCandidate> _candidates = new List<HitCandidate>();
        private PlayerCharacter _character;
        private CombatWorld _world;
        private EffectScope _subscriptions;
        private AttackRunner _attack;
        private WeaponInstance _attackWeapon;
        private MoveSpeedRequest _slowdown;
        private ForcedMove _lunge;
        private bool _activeEntered;
        private bool _specialHeld;

        /// <summary>手持武器的一次攻击开始(连击的一段、一枪、武器技能)。</summary>
        public event Action<WeaponInstance, AttackRunner> AttackStarted;

        /// <summary>攻击进入一个新阶段。动画和表现按它对齐(design.md D8)。</summary>
        public event Action<WeaponInstance, AttackRunner, AttackPhase> AttackPhaseChanged;

        /// <summary>攻击结束(走完、被取消或被打断)。</summary>
        public event Action<WeaponInstance, AttackRunner, AttackEndReason> AttackEnded;

        /// <summary>近战判定碰到一个目标并完成了结算。</summary>
        public event Action<HitDelivery> HitLanded;

        /// <summary>
        /// 一种操作的按键被按下:参数是哪种操作,以及这次按键是否立刻生效(出了招、举起了格挡、进入了瞄准、放出了技能)。
        /// 没有立刻生效不等于没有效果:连击的下一段会被规则核心缓冲。
        /// </summary>
        public event Action<AttackAction, bool> OperationPressed;

        /// <summary>玩家的武器与构筑(规则核心)。</summary>
        public PlayerBuild Build { get; private set; }

        /// <summary>武器库存(规则核心)。</summary>
        public WeaponInventory Inventory => Build.Weapons;

        /// <summary>手持的武器;没有武器时为空。</summary>
        public WeaponInstance Held => Build.Weapons.Held;

        /// <summary>正在进行的那次武器攻击的状态机;没有时为空。</summary>
        public AttackRunner CurrentAttack => _attack != null && _attack.IsRunning ? _attack : null;

        /// <summary>正在进行的那次攻击所属的武器。</summary>
        public WeaponInstance CurrentAttackWeapon => CurrentAttack != null ? _attackWeapon : null;

        /// <summary>专属动作键是否按着(持剑时是格挡,持枪时是瞄准)。</summary>
        public bool IsSpecialHeld => _specialHeld;

        internal void Initialize(PlayerCharacter character, CombatWorld world)
        {
            _character = character ? character : throw new ArgumentNullException(nameof(character));
            _world = world ? world : throw new ArgumentNullException(nameof(world));
            Build = world.Build ?? throw new InvalidOperationException("玩家的武器与构筑还没有建立。");
            _subscriptions = new EffectScope(this, world.Bus);
            _subscriptions.Subscribe<AttackStartedEvent>(OnAttackStarted);
            _subscriptions.Subscribe<AttackPhaseChangedEvent>(OnAttackPhaseChanged);
            _subscriptions.Subscribe<AttackEndedEvent>(OnAttackEnded);
            world.AddTickable(this);
        }

        /// <summary>
        /// 按定义 id 和品质给玩家一把武器(放进空栏位;手里没有武器时直接拿起)。开局发放初始武器、测试和调试用。
        /// 栏位已满时不会替换,返回空。
        /// </summary>
        public WeaponInstance Give(string weaponDefId, Rarity quality = Rarity.Common)
        {
            return Give(Build.Content.Weapons.Get(weaponDefId), quality);
        }

        /// <summary>按一份武器定义给玩家一把武器。</summary>
        public WeaponInstance Give(WeaponDef def, Rarity quality = Rarity.Common)
        {
            var weapon = Inventory.Create(def, quality);
            return Inventory.PickUp(weapon).Succeeded ? weapon : null;
        }

        /// <summary>按下普攻键:持剑时打出(或缓冲)下一段连击;持枪时由"按住"连射,见 <see cref="SetPrimaryHeld"/>。</summary>
        public bool PressPrimary()
        {
            var performed = Inventory.PressNormal();
            OperationPressed?.Invoke(AttackAction.Normal, performed);
            return performed;
        }

        /// <summary>普攻键是否按着:枪据此连续射击。</summary>
        public void SetPrimaryHeld(bool held) => Inventory.TriggerHeld = held;

        /// <summary>按下专属动作键:持剑时格挡(支持弹反),持枪时进入瞄准。</summary>
        public bool BeginSpecial()
        {
            _specialHeld = true;
            var performed = Inventory.BeginSpecial();
            OperationPressed?.Invoke(AttackAction.Special, performed);
            return performed;
        }

        /// <summary>松开专属动作键。</summary>
        public void EndSpecial()
        {
            if (!_specialHeld)
            {
                return;
            }

            _specialHeld = false;
            Inventory.EndSpecial();
        }

        /// <summary>按下武器技能键:不在冷却中且此刻能出招时释放并进入冷却。</summary>
        public bool UseSkill()
        {
            var performed = Inventory.TryUseSkill();
            OperationPressed?.Invoke(AttackAction.WeaponSkill, performed);
            return performed;
        }

        private void Update()
        {
            if (_character == null || Time.deltaTime <= 0f)
            {
                return;
            }

            // 三个固定的语义动作(design.md D18):按键不随武器、也不随视角档位改变。
            var input = _character.Input;
            if (input.PrimaryAttack.WasPressedThisFrame())
            {
                PressPrimary();
            }

            SetPrimaryHeld(input.PrimaryAttack.IsPressed());

            if (input.WeaponAction.WasPressedThisFrame())
            {
                BeginSpecial();
            }
            else if (_specialHeld && !input.WeaponAction.IsPressed())
            {
                EndSpecial();
            }

            if (input.WeaponSkill.WasPressedThisFrame())
            {
                UseSkill();
            }
        }

        private void OnDisable()
        {
            // 界面打开、角色停用时不留着按住的状态。
            if (Build != null)
            {
                Inventory.TriggerHeld = false;
                EndSpecial();
            }
        }

        private void OnDestroy()
        {
            _subscriptions?.Revoke();
            if (_world != null)
            {
                _world.RemoveTickable(this);
            }

            ReleaseAttackEffects(false);
        }

        /// <summary>规则核心这一帧推进完之后:突进的进度,以及生效窗口里的判定查询。</summary>
        void ICombatTickable.CombatTick(float deltaTime)
        {
            var attack = _attack;
            if (attack == null)
            {
                return;
            }

            UpdateLunge(attack);

            // 生效窗口可能比一帧还短(甚至是 0):只要这一帧里进入过,就至少查询一次。
            if (attack.IsActiveWindow || _activeEntered)
            {
                _activeEntered = false;
                if (_attackWeapon.Category == WeaponCategory.Melee && ReferenceEquals(_attackWeapon.ActiveRunner, attack))
                {
                    QueryMeleeHits(attack, _attackWeapon);
                }
            }

            if (!attack.IsRunning && ReferenceEquals(_attack, attack))
            {
                _attack = null;
                _attackWeapon = null;
            }
        }

        private void QueryMeleeHits(AttackRunner attack, WeaponInstance weapon)
        {
            var actor = _character.Combat;
            var pose = AttackPose.FromActor(actor);
            _world.HitQuery.Collect(weapon.GetHitShape(attack.Def), pose, actor, _candidates);
            for (var i = 0; i < _candidates.Count; i++)
            {
                var candidate = _candidates[i];
                var target = candidate.Actor;
                if (target == null || target.IsDead || !attack.TryRegisterHit(target.Unit))
                {
                    continue;
                }

                // 击退沿"从攻击者指向目标"的方向;两者重合时用瞄准方向。
                var direction = target.Position - actor.Position;
                direction.y = 0f;
                if (direction.sqrMagnitude < 1e-6f)
                {
                    direction = pose.PlanarDirection;
                }

                var result = _world.ResolveHit(weapon.CreateHit(target.Unit), candidate.Point, direction);
                if (result.Outcome != HitOutcome.IgnoredFriendly && result.Outcome != HitOutcome.NoEffect)
                {
                    HitLanded?.Invoke(new HitDelivery(result, candidate.Point, direction.normalized, target, actor));
                }

                if (!ReferenceEquals(weapon.ActiveRunner, attack))
                {
                    // 结算的后果(例如自己被反伤打断)让这次攻击结束了:不再继续。
                    break;
                }
            }

            _candidates.Clear();
        }

        private void OnAttackStarted(AttackStartedEvent evt)
        {
            var runner = evt.Attack;
            if (!ReferenceEquals(runner.Owner, _character.Unit))
            {
                return;
            }

            var weapon = Inventory.FindByRunner(runner);
            if (weapon == null)
            {
                return;
            }

            ReleaseAttackEffects(false);
            _attack = runner;
            _attackWeapon = weapon;
            _activeEntered = false;

            // 执行攻击动作时移动速度降低(player-character 规格"移动"),时间轴可以要求减得更多。
            _slowdown = _character.Controller.BeginAttackSlowdown(runner.Def.MoveSpeedScale);
            if (runner.Def.Lunge > 0f)
            {
                _lunge = _character.Controller.BeginForcedMove(AttackPose.FromActor(_character.Combat).PlanarDirection, runner.Def.Lunge, "lunge");
            }

            AttackStarted?.Invoke(weapon, runner);
        }

        private void OnAttackPhaseChanged(AttackPhaseChangedEvent evt)
        {
            if (!ReferenceEquals(evt.Attack, _attack))
            {
                return;
            }

            if (evt.Current == AttackPhase.Active)
            {
                _activeEntered = true;
            }

            AttackPhaseChanged?.Invoke(_attackWeapon, evt.Attack, evt.Current);
        }

        private void OnAttackEnded(AttackEndedEvent evt)
        {
            if (!ReferenceEquals(evt.Attack, _attack))
            {
                return;
            }

            // 被硬直、冻结、死亡打断时突进就地停下;走完或被取消时把剩下的距离补齐。
            ReleaseAttackEffects(evt.Reason != AttackEndReason.Interrupted && evt.LastPhase != AttackPhase.Windup);
            AttackEnded?.Invoke(_attackWeapon, evt.Attack, evt.Reason);
        }

        /// <summary>突进在起手与生效窗口里走完:进度跟着时间轴走。</summary>
        private void UpdateLunge(AttackRunner attack)
        {
            if (_lunge == null)
            {
                return;
            }

            if (!_lunge.IsActive)
            {
                _lunge = null;
                return;
            }

            var def = attack.Def;
            var span = def.Windup + def.Active;
            switch (attack.Phase)
            {
                case AttackPhase.Windup:
                    _lunge.SetProgress(span > 0f ? attack.PhaseTime / span : 1f);
                    break;
                case AttackPhase.Active:
                    _lunge.SetProgress(span > 0f ? (def.Windup + attack.PhaseTime) / span : 1f);
                    break;
                case AttackPhase.Recovery:
                    _lunge.End(true);
                    _lunge = null;
                    break;
            }
        }

        private void ReleaseAttackEffects(bool finishLunge)
        {
            _slowdown?.Release();
            _slowdown = null;
            if (_lunge != null)
            {
                _lunge.End(finishLunge);
                _lunge = null;
            }
        }
    }
}
