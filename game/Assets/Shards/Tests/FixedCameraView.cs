using System;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.2 用的"临时固定镜头":一台摆在固定位置、不跟随也不转动的镜头。
    /// 它只提供战斗代码需要的两样东西——"前进 = 远离镜头"的移动基,和一个固定方向的瞄准结果——
    /// 用来在没有任何视角档位的情况下单独验证移动、跳跃和交互。真正的镜头装置见 <c>Shards.Game.Views</c>。
    /// </summary>
    public sealed class FixedCameraView : IGameplayView
    {
        private const float AimDistance = 50f;

        private readonly Camera _camera;
        private readonly Func<Vector3> _aimOrigin;

        public FixedCameraView(Camera camera, Vector3 position, Vector3 lookAt, Func<Vector3> aimOrigin)
        {
            _camera = camera;
            _aimOrigin = aimOrigin;
            camera.orthographic = false;
            camera.transform.position = position;
            camera.transform.rotation = Quaternion.LookRotation(lookAt - position, Vector3.up);
        }

        public Camera Camera => _camera;

        /// <summary>测试指定的瞄准方向;不指定时沿"前进"方向。</summary>
        public Vector3? AimDirection { get; set; }

        public MoveBasis MoveBasis => MoveBasis.FromCamera(_camera.transform);

        public AimState Aim
        {
            get
            {
                var origin = _aimOrigin();
                var direction = (AimDirection ?? MoveBasis.Forward).normalized;
                return new AimState(origin, direction, origin + direction * AimDistance);
            }
        }
    }
}
