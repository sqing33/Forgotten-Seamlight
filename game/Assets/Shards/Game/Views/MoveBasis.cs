using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 把语义上的移动输入变成世界方向的一组基(design.md D6):
    /// "前进"永远是远离镜头的方向,由当前档位的镜头装置提供。玩家移动只认这组基,不知道镜头怎么摆。
    /// </summary>
    public readonly struct MoveBasis
    {
        public MoveBasis(Vector3 forward, Vector3 right)
        {
            Forward = forward;
            Right = right;
        }

        /// <summary>"前进"对应的世界方向:远离镜头。</summary>
        public Vector3 Forward { get; }

        /// <summary>"向右"对应的世界方向:画面右侧。</summary>
        public Vector3 Right { get; }

        public bool IsValid => Forward.sqrMagnitude > 0.5f && Right.sqrMagnitude > 0.5f;

        /// <summary>移动输入(x 向右,y 向前)对应的世界方向;长度与输入相同。</summary>
        public Vector3 ToWorld(Vector2 input) => Right * input.x + Forward * input.y;

        /// <summary>绕竖直轴转过 <paramref name="yawDegrees"/> 度的水平基。</summary>
        public static MoveBasis FromYaw(float yawDegrees)
        {
            var rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            return new MoveBasis(rotation * Vector3.forward, rotation * Vector3.right);
        }

        /// <summary>
        /// 从镜头的朝向取水平基:前进是镜头朝向在水平面上的投影;
        /// 镜头正对地面(俯视)时没有这个投影,改用画面上方在水平面上的投影,于是"前进"就是屏幕上方。
        /// </summary>
        public static MoveBasis FromCamera(Transform camera)
        {
            var forward = Vector3.ProjectOnPlane(camera.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f)
            {
                forward = Vector3.ProjectOnPlane(camera.up, Vector3.up);
            }

            forward.Normalize();
            var right = Vector3.Cross(Vector3.up, forward);
            return new MoveBasis(forward, right);
        }
    }
}
