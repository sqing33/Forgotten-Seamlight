using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Localization;
using Shards.Core.Randomness;
using Shards.Game.Weapons;
using UnityEngine;

namespace Shards.Game.Combat
{
    /// <summary>每帧跟着规则核心一起推进的东西(武器运行时、投射物等)。</summary>
    public interface ICombatTickable
    {
        /// <summary>经过 <paramref name="deltaTime"/> 秒受缩放的游戏时间;暂停时不会被调用。</summary>
        void CombatTick(float deltaTime);
    }

    /// <summary>一次命中在场景里的样子:结算结果,加上命中点与攻击方向。命中反馈(特效、顿帧、击退)据此表现。</summary>
    public readonly struct HitDelivery
    {
        public HitDelivery(HitResult result, Vector3 point, Vector3 direction, CombatActor target, CombatActor attacker)
        {
            Result = result;
            Point = point;
            Direction = direction;
            Target = target;
            Attacker = attacker;
        }

        public HitResult Result { get; }

        /// <summary>命中点(世界坐标)。</summary>
        public Vector3 Point { get; }

        /// <summary>攻击方向(世界坐标,单位向量)。</summary>
        public Vector3 Direction { get; }

        public CombatActor Target { get; }

        /// <summary>攻击者在场景里的物体;没有攻击者或它已经不在场景里时为空。</summary>
        public CombatActor Attacker { get; }
    }

    /// <summary>
    /// 游戏层与规则核心之间的桥(design.md D3):持有通过启动校验的内容数据和战斗环境 <see cref="CombatContext"/>,
    /// 登记场景里的战斗单位,并且是唯一推进规则状态的地方——每帧用受缩放的游戏时间(design.md D19),
    /// 所以暂停时无敌、冷却、状态效果、攻击时间轴全部冻结。
    /// </summary>
    /// <remarks>
    /// 执行顺序排在视角档位(-200)之后、其余游戏逻辑(0)之前:这一帧的瞄准结果已经算好,
    /// 角色和武器读到的规则状态也已经是这一帧的。
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-150)]
    public sealed class CombatWorld : MonoBehaviour
    {
        private readonly List<CombatActor> _actors = new List<CombatActor>();
        private readonly List<CombatActor> _actorBuffer = new List<CombatActor>();
        private readonly List<ICombatTickable> _tickables = new List<ICombatTickable>();
        private readonly List<ICombatTickable> _tickableBuffer = new List<ICombatTickable>();
        private EventSubscription _afterHit;
        private EventSubscription _killed;

        /// <summary>一个战斗单位死亡后触发。</summary>
        public event Action<CombatActor> ActorDied;

        /// <summary>玩家角色死亡后触发;流程据此结束这一局(player-character 规格"生命与死亡")。</summary>
        public event Action<CombatActor> PlayerDied;

        /// <summary>一次带着空间信息的命中结算完成后触发(友伤规则不允许、目标已死亡的不发)。</summary>
        public event Action<HitDelivery> HitResolved;

        /// <summary>通过启动校验的内容数据。</summary>
        public ContentDatabase Content { get; private set; }

        /// <summary>简体中文文本表(校验本地化键时读到的那一份)。</summary>
        public LocalizationTable Localization { get; private set; }

        /// <summary>规则核心的战斗环境。</summary>
        public CombatContext Context { get; private set; }

        /// <summary>战斗调优参数(combat.json)。闪避、受击保护、弹反等数值只有这一个出处。</summary>
        public CombatConfig Config => Context.Config;

        public CombatEventBus Bus => Context.Bus;

        /// <summary>玩家角色;还没有创建或已经销毁时为空。</summary>
        public CombatActor Player { get; private set; }

        /// <summary>
        /// 玩家的武器与构筑(规则核心的 <see cref="PlayerBuild"/>):武器库存、模组、遗物、加成、主动技能、共鸣。
        /// 随玩家的战斗单位一起建立,每帧紧跟在玩家的战斗单位之后推进;没有玩家时为空。
        /// </summary>
        public PlayerBuild Build { get; private set; }

        /// <summary>判定形状的重叠查询(design.md D8):玩家的武器和敌人的攻击都用它。</summary>
        public HitShapeQuery HitQuery { get; private set; }

        /// <summary>场景里登记着的战斗单位。</summary>
        public IReadOnlyList<CombatActor> Actors => _actors;

        /// <summary>规则状态累计推进了多少秒游戏时间。</summary>
        public float Elapsed { get; private set; }

        public void Initialize(ContentLoadResult content, ulong combatSeed, CombatQueryConfig queryConfig)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            if (queryConfig == null)
            {
                throw new ArgumentNullException(nameof(queryConfig));
            }

            if (Context != null)
            {
                throw new InvalidOperationException("战斗环境已经建立。");
            }

            Content = content.Database;
            Localization = content.Localization;
            HitQuery = new HitShapeQuery(queryConfig);
            Context = new CombatContext(content.Database, CoreBehaviors.CreateRegistry(), new RunRandom(combatSeed).Combat, null);
            _afterHit = Context.Bus.Subscribe<AfterHitEvent>(OnAfterHit, this);
            _killed = Context.Bus.Subscribe<UnitKilledEvent>(OnUnitKilled, this);
        }

        /// <summary>
        /// 把一个规则核心的战斗单位挂到场景物体上并登记:之后它每帧被推进,物理查询碰到这个物体就是碰到了它。
        /// </summary>
        /// <param name="localCenter">身体中心在 <paramref name="root"/> 本地坐标里的位置。</param>
        public CombatActor Attach(GameObject root, CombatUnit unit, Vector3 localCenter)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            if (unit == null)
            {
                throw new ArgumentNullException(nameof(unit));
            }

            if (!ReferenceEquals(unit.Context, Context))
            {
                throw new ArgumentException("这个战斗单位不是从当前战斗环境创建的。", nameof(unit));
            }

            var actor = root.AddComponent<CombatActor>();
            actor.Bind(this, unit, localCenter);
            _actors.Add(actor);
            return actor;
        }

        /// <summary>创建玩家角色的战斗单位(玩家专有的参数取自 combat.json)并挂到场景物体上。</summary>
        public CombatActor AttachPlayer(GameObject root, string unitId, float maxHealth, Vector3 localCenter)
        {
            var actor = Attach(root, Context.CreatePlayer(unitId, maxHealth), localCenter);
            Player = actor;
            Build = new PlayerBuild(Context, actor.Unit);
            return actor;
        }

        internal void Detach(CombatActor actor)
        {
            _actors.Remove(actor);
            if (ReferenceEquals(Player, actor))
            {
                Player = null;
                Build = null;
            }
        }

        public void AddTickable(ICombatTickable tickable)
        {
            if (tickable == null)
            {
                throw new ArgumentNullException(nameof(tickable));
            }

            if (!_tickables.Contains(tickable))
            {
                _tickables.Add(tickable);
            }
        }

        public void RemoveTickable(ICombatTickable tickable) => _tickables.Remove(tickable);

        /// <summary>
        /// 结算一次已经在场景里确认碰到目标的命中。"是否来自正面""是否打中弱点"这两个空间判断由这里按
        /// <paramref name="direction"/> 和 <paramref name="point"/> 填进命中参数,然后交给规则核心的命中结算。
        /// </summary>
        /// <param name="point">命中点(世界坐标)。</param>
        /// <param name="direction">攻击方向(世界坐标)。</param>
        public HitResult ResolveHit(HitRequest request, Vector3 point, Vector3 direction)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
            var target = ActorOf(request.Target);
            if (target != null)
            {
                request.FromFront = target.IsFromFront(direction);
                request.HitAngleFromFacing = target.AngleFromFacing(direction);
                if (target.WeakPointTest != null)
                {
                    request.HitWeakPoint = target.WeakPointTest(point, direction);
                }
            }

            var result = Context.Hits.Resolve(request);
            Deliver(result, point, direction);
            return result;
        }

        /// <summary>
        /// 把一次已经由规则核心结算过的命中落到场景里:按攻击方向击退目标,并发出带空间信息的 <see cref="HitResolved"/>。
        /// 规则核心自己结算的命中(例如范围效果请求的 <c>ApplyTo</c>)用它补上空间这一半;
        /// 友伤规则不允许、目标已死亡或被取消的不做任何事。
        /// </summary>
        public void Deliver(HitResult result, Vector3 point, Vector3 direction)
        {
            if (result == null || result.Outcome == HitOutcome.IgnoredFriendly || result.Outcome == HitOutcome.NoEffect)
            {
                return;
            }

            direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
            var target = ActorOf(result.Hit.Target);
            if (target != null && result.Knockback > 0f)
            {
                var push = new Vector3(direction.x, 0f, direction.z);
                if (push.sqrMagnitude > 1e-6f)
                {
                    target.NotifyKnockback(push.normalized, result.Knockback);
                }
            }

            HitResolved?.Invoke(new HitDelivery(result, point, direction, target, ActorOf(result.Hit.Attacker)));
        }

        /// <summary>规则核心的战斗单位对应的场景物体;没有或已经销毁时为空。</summary>
        public static CombatActor ActorOf(CombatUnit unit)
        {
            var actor = unit?.UserData as CombatActor;
            return actor != null ? actor : null;
        }

        private void Update()
        {
            var deltaTime = Time.deltaTime;
            if (Context == null || deltaTime <= 0f)
            {
                return;
            }

            Elapsed += deltaTime;

            // 推进过程中可能有单位死亡、被销毁或新登记,所以遍历的是这一帧开始时的快照。
            _actorBuffer.Clear();
            _actorBuffer.AddRange(_actors);
            for (var i = 0; i < _actorBuffer.Count; i++)
            {
                var actor = _actorBuffer[i];
                if (actor != null)
                {
                    actor.Unit.Tick(deltaTime);
                    if (ReferenceEquals(actor, Player) && Build != null)
                    {
                        // 武器、冷却、有时限的物品效果紧跟在玩家的战斗单位之后推进。
                        Build.Tick(deltaTime);
                    }
                }
            }

            _tickableBuffer.Clear();
            _tickableBuffer.AddRange(_tickables);
            for (var i = 0; i < _tickableBuffer.Count; i++)
            {
                var tickable = _tickableBuffer[i];
                if (_tickables.Contains(tickable))
                {
                    tickable.CombatTick(deltaTime);
                }
            }

            _actorBuffer.Clear();
            _tickableBuffer.Clear();
        }

        private void OnDestroy()
        {
            if (Context != null)
            {
                Context.Bus.Unsubscribe(_afterHit);
                Context.Bus.Unsubscribe(_killed);
            }
        }

        private void OnAfterHit(AfterHitEvent evt)
        {
            var actor = ActorOf(evt.Hit.Target);
            if (actor != null)
            {
                actor.NotifyHit(evt.Result);
            }
        }

        private void OnUnitKilled(UnitKilledEvent evt)
        {
            var actor = ActorOf(evt.Unit);
            if (actor == null)
            {
                return;
            }

            actor.NotifyDied();
            ActorDied?.Invoke(actor);
            if (ReferenceEquals(actor, Player))
            {
                PlayerDied?.Invoke(actor);
            }
        }
    }
}
