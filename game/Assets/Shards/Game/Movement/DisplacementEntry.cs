using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Movement
{
    /// <summary>经过位移入口的是哪一类物体。世界规则(例如风场)可以按类别用不同的系数。</summary>
    public enum DisplacementKind
    {
        Unit = 0,
        Projectile = 1,
    }

    /// <summary>一次位移请求:谁、在哪、这一步想移动多少。</summary>
    public readonly struct DisplacementRequest
    {
        public DisplacementRequest(DisplacementKind kind, Vector3 position, Vector3 displacement, float deltaTime, UnityEngine.Object source = null)
        {
            Kind = kind;
            Position = position;
            Displacement = displacement;
            DeltaTime = deltaTime;
            Source = source;
        }

        public DisplacementKind Kind { get; }

        public Vector3 Position { get; }

        /// <summary>这一步想要的位移(世界坐标)。</summary>
        public Vector3 Displacement { get; }

        public float DeltaTime { get; }

        /// <summary>发起位移的物体;可以为空。</summary>
        public UnityEngine.Object Source { get; }
    }

    /// <summary>
    /// 位移入口上的一道修正:在活动空间约束之前改写位移。
    /// 世界规则(design.md D15,例如风场按"移动方向与风向的点积"改速度)以后挂在这里。
    /// </summary>
    public interface IDisplacementFilter
    {
        Vector3 Filter(in DisplacementRequest request, Vector3 displacement);
    }

    /// <summary>
    /// 统一的位移入口(design.md D6):角色、敌人、投射物每一步的位移都从这里过,
    /// 先经过各道修正,最后由当前档位的活动空间约束收口。
    /// 调用方不知道当前是哪个档位,也不自己判断"能不能离开平面"。
    /// </summary>
    public sealed class DisplacementEntry
    {
        private readonly List<IDisplacementFilter> _filters = new List<IDisplacementFilter>();
        private IMovementSpace _space = FreeMovementSpace.Instance;

        /// <summary>活动空间换了之后触发。</summary>
        public event Action SpaceChanged;

        /// <summary>当前的活动空间约束;由视角档位在进入房间时设置。不会为空。</summary>
        public IMovementSpace Space
        {
            get => _space;
            set
            {
                var next = value ?? FreeMovementSpace.Instance;
                if (ReferenceEquals(next, _space))
                {
                    return;
                }

                _space = next;
                SpaceChanged?.Invoke();
            }
        }

        /// <summary>活动空间是否包含高度;跳跃、重力是否可用由它决定。</summary>
        public bool AllowsVerticalMotion => _space.AllowsVerticalMotion;

        public void AddFilter(IDisplacementFilter filter)
        {
            if (filter == null)
            {
                throw new ArgumentNullException(nameof(filter));
            }

            if (!_filters.Contains(filter))
            {
                _filters.Add(filter);
            }
        }

        public void RemoveFilter(IDisplacementFilter filter) => _filters.Remove(filter);

        /// <summary>返回这次请求实际允许的位移。</summary>
        public Vector3 Resolve(in DisplacementRequest request)
        {
            var displacement = request.Displacement;
            for (var i = 0; i < _filters.Count; i++)
            {
                displacement = _filters[i].Filter(request, displacement);
            }

            return _space.ConstrainDisplacement(request.Position, displacement);
        }

        /// <summary>把一个位置拉回活动空间(进入有活动平面的房间时,或物体被挤出平面时)。</summary>
        public Vector3 ResolvePosition(Vector3 position, float heightAbovePlane = 0f)
        {
            return _space.ConstrainPosition(position, heightAbovePlane);
        }
    }
}
