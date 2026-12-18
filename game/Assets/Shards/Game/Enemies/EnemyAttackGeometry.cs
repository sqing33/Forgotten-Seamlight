using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Enemies;
using Shards.Game.Combat;
using Shards.Game.Enemies.Warnings;
using UnityEngine;

namespace Shards.Game.Enemies
{
    /// <summary>
    /// 把敌人的攻击数据(时间轴里的判定形状)变成贴地预警,并把起手时长抬到系统的预警下限。
    /// 预警显示的范围就是生效窗口里真正会结算的范围,玩家看到的和挨到的是一致的。
    /// </summary>
    public static class EnemyAttackGeometry
    {
        /// <summary>按一条攻击数据摆出预警请求:形状、位置、朝向、时长。</summary>
        /// <param name="attack">攻击数据。</param>
        /// <param name="source">发出攻击的敌人。</param>
        /// <param name="basePosition">敌人的脚底位置。</param>
        /// <param name="planarDirection">攻击方向在水平面上的单位向量。</param>
        /// <param name="aimHeight">出手位置离脚底的高度(线、圆的基准点用它)。</param>
        /// <param name="duration">实际预警时长(已经抬到下限)。</param>
        public static EnemyWarningRequest BuildWarning(
            EnemyAttackDef attack,
            CombatActor source,
            Vector3 basePosition,
            Vector3 planarDirection,
            float aimHeight,
            float duration,
            Vector3? groundTarget = null)
        {
            var shape = attack.Timeline.Shape;
            var direction = new Vector3(planarDirection.x, 0f, planarDirection.z);
            if (direction.sqrMagnitude < 1e-6f)
            {
                direction = Vector3.forward;
            }

            direction.Normalize();
            var origin = basePosition + Vector3.up * aimHeight;
            var request = new EnemyWarningRequest
            {
                Direction = direction,
                Duration = duration,
                Parryable = attack.Timeline.Parryable,
                Delivery = DeliveryOf(attack),
                Source = source,
                Position = basePosition,
            };

            if (attack.Aim == EnemyAttackAim.Ground && groundTarget.HasValue)
            {
                // 抛射范围攻击:预警落在起手时玩家所在地面点,不是跟着敌人走。
                var point = groundTarget.Value;
                point.y = basePosition.y;
                request.Shape = EnemyWarningShape.Circle;
                request.Position = point;
                request.Radius = shape.Radius;
                request.MarkerPosition = basePosition + Vector3.up * (aimHeight + 0.55f);
                return request;
            }

            switch (shape.Kind)
            {
                case HitShapeKind.Sector:
                    request.Shape = EnemyWarningShape.Sector;
                    request.Position = basePosition + direction * shape.Offset;
                    request.Radius = shape.Radius;
                    request.Angle = shape.Angle;
                    break;

                case HitShapeKind.Box:
                    request.Shape = EnemyWarningShape.Box;
                    request.Length = shape.Length + (attack.Delivery == EnemyAttackDelivery.Charge ? attack.Timeline.Lunge : 0f);
                    request.Position = basePosition + direction * (shape.Offset + request.Length * 0.5f);
                    request.Width = shape.Width;
                    break;

                case HitShapeKind.Line:
                    request.Shape = EnemyWarningShape.Line;
                    request.Position = Ground(origin + direction * (shape.Offset + shape.Length * 0.5f), basePosition.y);
                    request.Length = shape.Length;
                    request.Width = Mathf.Max(shape.Radius * 2f, 0.2f);
                    break;

                default:
                    request.Shape = EnemyWarningShape.Circle;
                    request.Position = Ground(origin + direction * shape.Offset, basePosition.y);
                    request.Radius = shape.Radius;
                    break;
            }

            request.MarkerPosition = basePosition + Vector3.up * (aimHeight + 0.55f);
            return request;
        }

        /// <summary>按统一规则把时间轴的起手时长换成实际预警时长;其余字段保持不变。</summary>
        public static AttackTimelineDef WithWindup(AttackTimelineDef timeline, float windup)
        {
            return new AttackTimelineDef
            {
                Id = timeline.Id,
                Windup = windup,
                Active = timeline.Active,
                Recovery = timeline.Recovery,
                Shape = timeline.Shape,
                DamageScale = timeline.DamageScale,
                Stagger = timeline.Stagger,
                Knockback = timeline.Knockback,
                Parryable = timeline.Parryable,
                DodgeCancel = timeline.DodgeCancel != null ? new List<AttackPhase>(timeline.DodgeCancel) : new List<AttackPhase>(),
                ChainFrom = timeline.ChainFrom,
                MoveSpeedScale = timeline.MoveSpeedScale,
                Lunge = timeline.Lunge,
            };
        }

        /// <summary>攻击数据对应的预警类别:远程的才发屏幕外方向提示。</summary>
        public static EnemyWarningDelivery DeliveryOf(EnemyAttackDef attack)
        {
            switch (attack.Delivery)
            {
                case EnemyAttackDelivery.Projectile:
                    return EnemyWarningDelivery.Ranged;
                case EnemyAttackDelivery.Area:
                    return EnemyWarningDelivery.Area;
                default:
                    return EnemyWarningDelivery.Melee;
            }
        }

        /// <summary>把出手位置压到地面上(y 归零):贴地预警不随攻击的仰角离开地面。</summary>
        private static Vector3 Ground(Vector3 position, float groundY)
        {
            position.y = groundY;
            return position;
        }
    }
}
