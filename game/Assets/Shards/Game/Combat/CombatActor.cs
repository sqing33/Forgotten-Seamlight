using System;
using Shards.Core.Combat;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Combat
{
    /// <summary>
    /// 战斗单位在场景里的那一半:把规则核心的 <see cref="CombatUnit"/> 挂到一个场景物体上。
    /// 物理查询碰到这个物体(或它的子物体)上的碰撞体,就是"碰到了这个单位";
    /// 规则状态每帧由 <see cref="CombatWorld"/> 用受缩放的游戏时间推进。
    /// 玩家、敌人、靶子都用它,通过 <see cref="CombatWorld.Attach"/> 创建。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatActor : MonoBehaviour
    {
        private Vector3 _localCenter;

        /// <summary>受到一次命中结算之后触发(造成伤害、被弹反、因无敌穿过都算);状态的持续伤害也会触发。</summary>
        public event Action<HitResult> HitTaken;

        /// <summary>生命因一次命中而减少之后触发。</summary>
        public event Action<HitResult> Damaged;

        /// <summary>死亡时触发一次。</summary>
        public event Action<CombatActor> Died;

        /// <summary>被击退时触发:世界坐标下的方向(单位向量)与距离(米)。怎么位移由各自的移动部件决定。</summary>
        public event Action<Vector3, float> KnockedBack;

        public CombatWorld World { get; private set; }

        /// <summary>规则核心里的战斗单位。</summary>
        public CombatUnit Unit { get; private set; }

        public Faction Faction => Unit.Faction;

        public bool IsDead => Unit.IsDead;

        /// <summary>身体中心(世界坐标):瞄准它、量距离都用这个点。</summary>
        public Vector3 Center => transform.TransformPoint(_localCenter);

        /// <summary>脚底位置。</summary>
        public Vector3 Position => transform.position;

        /// <summary>身体正面的水平方向;用来判断攻击是否来自正面。</summary>
        public Vector3 Facing
        {
            get
            {
                var forward = transform.forward;
                forward.y = 0f;
                return forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            }
        }

        /// <summary>
        /// 这个单位当前的瞄准结果的来源;没有设置时按身体中心与正面给出。
        /// 玩家的来自当前视角(design.md D6),敌人的由它自己的行为给出。
        /// </summary>
        public Func<AimState> AimSource { get; set; }

        /// <summary>
        /// 弱点判定:给出命中点和攻击方向(世界坐标),返回是否打中了弱点。没有弱点的单位留空。
        /// </summary>
        public Func<Vector3, Vector3, bool> WeakPointTest { get; set; }

        /// <summary>当前的瞄准结果。</summary>
        public AimState Aim
        {
            get
            {
                if (AimSource != null)
                {
                    var aim = AimSource();
                    if (aim.IsValid)
                    {
                        return aim;
                    }
                }

                var facing = Facing;
                var center = Center;
                return new AimState(center, facing, center + facing);
            }
        }

        /// <summary>找出一个碰撞体属于哪个战斗单位;不属于任何单位时返回空。</summary>
        public static CombatActor FromCollider(Collider collider)
        {
            return collider != null ? collider.GetComponentInParent<CombatActor>() : null;
        }

        /// <summary>攻击沿 <paramref name="attackDirection"/> 打来时,与这个单位正面朝向的夹角(度)。</summary>
        public float AngleFromFacing(Vector3 attackDirection)
        {
            attackDirection.y = 0f;
            if (attackDirection.sqrMagnitude < 1e-6f)
            {
                return 0f;
            }

            return Vector3.Angle(Facing, -attackDirection.normalized);
        }

        /// <summary>攻击沿 <paramref name="attackDirection"/> 打来时,是否来自这个单位的正面。</summary>
        public bool IsFromFront(Vector3 attackDirection)
        {
            attackDirection.y = 0f;
            if (attackDirection.sqrMagnitude < 1e-6f)
            {
                return true;
            }

            return Vector3.Dot(Facing, -attackDirection.normalized) >= 0f;
        }

        internal void Bind(CombatWorld world, CombatUnit unit, Vector3 localCenter)
        {
            World = world;
            Unit = unit;
            _localCenter = localCenter;
            unit.UserData = this;
        }

        internal void NotifyHit(HitResult result)
        {
            HitTaken?.Invoke(result);
            if (result.HealthLost > 0f)
            {
                Damaged?.Invoke(result);
            }
        }

        internal void NotifyDied() => Died?.Invoke(this);

        internal void NotifyKnockback(Vector3 direction, float distance) => KnockedBack?.Invoke(direction, distance);

        private void OnDestroy()
        {
            if (World != null)
            {
                World.Detach(this);
            }
        }
    }
}
