using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Weapons;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Player;
using Shards.Game.Settings;
using UnityEngine;

namespace Shards.Game.Weapons
{
    /// <summary>
    /// 武器运行时(任务 8.1):规则核心的武器库存(<see cref="WeaponInventory"/>)在游戏层的那一半。
    /// <list type="bullet">
    /// <item>三个固定的语义动作对应手持武器的三种操作:普攻、专属动作、武器技能(weapons 规格"每把武器三种操作")。
    /// 连击、连射与弹匣、格挡与瞄准、技能冷却都是规则核心的事,这里只把按键交过去。</item>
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
        private bool _primaryToggleHeld;
        private GameSettings _settings;
        private MeleeWeaponPresenter _presenter;
        private WeaponCombatFeedback _feedback;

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

        /// <summary>换到了另一把武器(换武动作走完、拾取或替换):参数是新的手持武器,没有武器时为空。</summary>
        public event Action<WeaponInstance> HeldWeaponChanged;

        /// <summary>近战武器的挥砍动作与刀光轨迹(任务 8.6)。</summary>
        public MeleeWeaponPresenter Presentation => _presenter;

        /// <summary>命中反馈:特效、顿帧、击杀、受击提示与镜头震动(任务 8.7)。</summary>
        public WeaponCombatFeedback Feedback => _feedback;

        /// <summary>
        /// 近战目标辅助的最大偏角(度,design.md D9):一次近战攻击的判定里一个目标都没有、
        /// 而正前方这个角度内有一个敌人时,把这一次的判定方向轻轻转过去。0 表示关闭。
        /// </summary>
        public float MeleeAssistMaxAngle = 20f;

        /// <summary>近战目标辅助的最远距离(米):超过它的敌人不会被辅助瞄准吸过去。</summary>
        public float MeleeAssistMaxDistance = 4f;

        /// <summary>是否正在换武动作中:期间不能攻击,但可以移动和闪避(weapons 规格"手动切换武器")。</summary>
        public bool IsSwapping => Inventory.IsSwapping;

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
            _settings = FindAnyObjectByType<GameBootstrap>()?.Settings;
            Build = world.Build ?? throw new InvalidOperationException("玩家的武器与构筑还没有建立。");
            _subscriptions = new EffectScope(this, world.Bus);
            _subscriptions.Subscribe<AttackStartedEvent>(OnAttackStarted);
            _subscriptions.Subscribe<AttackPhaseChangedEvent>(OnAttackPhaseChanged);
            _subscriptions.Subscribe<AttackEndedEvent>(OnAttackEnded);
            _subscriptions.Subscribe<HeldWeaponChangedEvent>(OnHeldWeaponChanged);
            _subscriptions.Subscribe<DashRequest>(OnDash);

            // 挥砍动作、刀光与命中反馈跟着武器运行时走:它们只看武器和结算事件,不判断视角档位(design.md D6、D9)。
            _presenter = gameObject.AddComponent<MeleeWeaponPresenter>();
            _presenter.Initialize(character, this);
            _feedback = gameObject.AddComponent<WeaponCombatFeedback>();
            _feedback.Initialize(character, world);
            ApplyHeldWeaponModel();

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
            if (_character == null || Time.deltaTime <= 0f || _character.Input.Mode != Input.InputMode.Gameplay)
            {
                return;
            }

            // 三个固定的语义动作(design.md D18):按键不随武器、也不随视角档位改变。
            var input = _character.Input;
            if (input.Reload.WasPressedThisFrame())
            {
                Inventory.TryReload();
            }

            var holdToToggle = _settings != null && _settings.HoldToToggle;
            if (input.PrimaryAttack.WasPressedThisFrame())
            {
                if (holdToToggle && _primaryToggleHeld)
                {
                    _primaryToggleHeld = false;
                }
                else
                {
                    PressPrimary();
                    if (holdToToggle) _primaryToggleHeld = true;
                }
            }

            if (!holdToToggle) _primaryToggleHeld = false;
            SetPrimaryHeld(holdToToggle ? _primaryToggleHeld : input.PrimaryAttack.IsPressed());

            if (input.WeaponAction.WasPressedThisFrame())
            {
                if (holdToToggle && _specialHeld) EndSpecial();
                else BeginSpecial();
            }
            else if (!holdToToggle && _specialHeld && !input.WeaponAction.IsPressed())
            {
                EndSpecial();
            }

            if (input.WeaponSkill.WasPressedThisFrame())
            {
                UseSkill();
            }

            UpdateWeaponSwitching(input);
            UpdateActiveSkills(input);
        }

        /// <summary>
        /// 换武的输入(weapons 规格"手动切换武器"):滚轮按栏位顺序换,数字键按栏位直接选。
        /// 换武动作的时长、期间不能攻击、能移动和闪避都是规则核心的事;这里只把按键交过去。
        /// 没有"自动换武":手里没武器时拿起第一把是拾取,不是替玩家换。
        /// </summary>
        private void UpdateWeaponSwitching(Input.ShardsInput input)
        {
            if (input.NextWeapon.WasPressedThisFrame())
            {
                Inventory.SwitchNext();
            }
            else if (input.PreviousWeapon.WasPressedThisFrame())
            {
                Inventory.SwitchPrevious();
            }

            var slots = input.WeaponSlots;
            for (var i = 0; i < slots.Length; i++)
            {
                if (slots[i].WasPressedThisFrame())
                {
                    Inventory.SwitchTo(i);
                }
            }
        }

        /// <summary>
        /// 主动技能的两个固定按键(任务 8.8):槽位 1、2。"指向遵循当前档位的瞄准"由规则核心的行为决定——
        /// 冲击波以自身为圆心,飞刃沿 <see cref="Views.AimState"/> 掷出,所以这里同样只交按键,不知道档位。
        /// </summary>
        private void UpdateActiveSkills(Input.ShardsInput input)
        {
            if (input.ActiveSkill1.WasPressedThisFrame())
            {
                Build.Skills.TryUse(0);
            }

            if (input.ActiveSkill2.WasPressedThisFrame())
            {
                Build.Skills.TryUse(1);
            }
        }

        private void OnDash(DashRequest request)
        {
            if (!ReferenceEquals(request.Owner, _character.Unit))
            {
                return;
            }

            // 一次走完,由角色马达处理碰撞和活动空间约束,结束后不保留突进速度。
            var direction = AttackPose.FromActor(_character.Combat).PlanarDirection;
            _character.Controller.BeginForcedMove(direction, request.Distance, DashSkillBehavior.BehaviorId).End(true);
        }

        private void OnDisable()
        {
            // 界面打开、角色停用时不留着按住的状态。
            if (Build != null)
            {
                Inventory.TriggerHeld = false;
                _primaryToggleHeld = false;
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
            var shape = weapon.GetHitShape(attack.Def);
            var landed = ResolveMeleeCandidates(attack, weapon, shape, pose);

            // 近战目标辅助(design.md D9):这一次的判定里一个敌人都没有,而瞄准方向附近就有近处的敌人时,
            // 把这一次的判定方向轻轻转过去。只在完全没打到时补一次,不会让"没瞄到"变成"随便乱打"。
            if (landed == 0 && MeleeAssistMaxAngle > 0f)
            {
                var assisted = AssistedPose(pose);
                if (assisted.HasValue)
                {
                    ResolveMeleeCandidates(attack, weapon, shape, assisted.Value);
                }
            }
        }

        /// <summary>按一个摆放做判定查询并结算,返回打中敌人的个数。</summary>
        private int ResolveMeleeCandidates(AttackRunner attack, WeaponInstance weapon, HitShapeDef shape, AttackPose pose)
        {
            var actor = _character.Combat;
            var landed = 0;
            _world.HitQuery.Collect(shape, pose, actor, _candidates);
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
                    landed++;
                    HitLanded?.Invoke(new HitDelivery(result, candidate.Point, direction.normalized, target, actor));
                }

                if (!ReferenceEquals(weapon.ActiveRunner, attack))
                {
                    // 结算的后果(例如自己被反伤打断)让这次攻击结束了:不再继续。
                    break;
                }
            }

            _candidates.Clear();
            return landed;
        }

        /// <summary>
        /// 近处、瞄准方向附近有没有敌人。有就返回一个把判定方向转向它的摆放,没有就返回空。
        /// 转向的角度不超过 <see cref="MeleeAssistMaxAngle"/>,距离不超过 <see cref="MeleeAssistMaxDistance"/>。
        /// </summary>
        private AttackPose? AssistedPose(AttackPose pose)
        {
            CombatActor best = null;
            var bestAngle = float.MaxValue;
            var origin = pose.Origin;
            var actors = _world.Actors;
            for (var i = 0; i < actors.Count; i++)
            {
                var target = actors[i];
                if (target == null || target.IsDead || target.Faction == _character.Combat.Faction)
                {
                    continue;
                }

                var toTarget = target.Center - origin;
                if (toTarget.sqrMagnitude < 1e-6f || toTarget.magnitude > MeleeAssistMaxDistance)
                {
                    continue;
                }

                var angle = Vector3.Angle(pose.Direction, toTarget);
                if (angle > MeleeAssistMaxAngle || angle >= bestAngle)
                {
                    continue;
                }

                best = target;
                bestAngle = angle;
            }

            if (best == null)
            {
                return null;
            }

            var direction = (best.Center - origin).normalized;
            var planar = direction;
            planar.y = 0f;
            if (planar.sqrMagnitude < 1e-6f)
            {
                planar = pose.PlanarDirection;
            }
            else
            {
                planar.Normalize();
            }

            return new AttackPose(pose.BasePosition, origin, direction, planar);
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

        /// <summary>
        /// 换武走完、拾取或替换换了一把手持武器:换上对应的手持模型(任务 8.5)。
        /// 模型是同一个挂架里的东西(design.md D9),挂点在手上还是在视图锚点上由镜头装置决定。
        /// </summary>
        private void OnHeldWeaponChanged(HeldWeaponChangedEvent evt)
        {
            ApplyHeldWeaponModel();
            HeldWeaponChanged?.Invoke(evt.Current);
        }

        /// <summary>按手持武器的类别换手持模型。</summary>
        private void ApplyHeldWeaponModel()
        {
            if (_character == null || _character.Avatar == null)
            {
                return;
            }

            var held = Held;
            if (held == null)
            {
                return;
            }

            _character.Avatar.SetHeldWeapon(held.Type == WeaponType.Gun || held.Type == WeaponType.Staff
                ? Characters.HeldWeaponKind.Gun
                : Characters.HeldWeaponKind.Sword);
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
