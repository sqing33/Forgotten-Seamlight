using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 房间长宽放大配置（面积 = Factor × Factor）。所有房间模板统一按同一比例放大，不再维护白名单；
    /// 需要关闭放大时把 <see cref="Factor"/> 设为 1（或启动参数 -shardsRoomScale 1）。
    /// </summary>
    /// <remarks>
    /// 比例只作用于水平面（x/z 坐标、平面尺寸、草丛半径等）与相应的场地边长校验阈值；
    /// 高度、坡高和角色/敌人尺度保持不变，保证跳跃、镜头与战斗手感不被一起放大。
    /// 坡道在 <see cref="RoomLayoutScale"/> 里做坡度补偿：高端仍锚在放大后的平台上，水平跑长保持原值，坡度回到放大前。
    /// 进入缩放房间时，同一比例也会交给视角档位用于视野、镜头高度、裁剪面与瞄准最远距离。
    /// </remarks>
    public sealed class RoomScaleConfig
    {
        /// <summary>放大后长宽各乘的比例；1 表示不放大。默认 5（面积 ×25）。</summary>
        public float Factor = 5f;

        /// <summary>某个模板应使用的比例；比例无效或为 1 时返回 1。</summary>
        public float FactorFor(string templateId)
        {
            if (!(Factor > 0f) || string.IsNullOrEmpty(templateId))
            {
                return 1f;
            }

            return Mathf.Approximately(Factor, 1f) ? 1f : Factor;
        }
    }
}
