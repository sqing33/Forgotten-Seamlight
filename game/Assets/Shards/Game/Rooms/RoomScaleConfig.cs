using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 房间长宽放大原型（面积 = Factor × Factor）。只有列在 <see cref="Templates"/> 里的模板应用这个比例；
    /// 没列出的模板恒为 1，行为与放大前完全一致。
    /// </summary>
    /// <remarks>
    /// 比例只作用于水平面（x/z 坐标、平面尺寸、草丛半径等）与相应的场地边长校验阈值；
    /// 高度、坡高和角色/敌人尺度保持不变，保证跳跃、镜头与战斗手感不被一起放大。
    /// 进入缩放房间时，同一比例也会交给视角档位用于视野、镜头高度、裁剪面与瞄准最远距离。
    /// </remarks>
    public sealed class RoomScaleConfig
    {
        /// <summary>放大后长宽各乘的比例；1 表示不放大。默认 5（面积 ×25）。</summary>
        public float Factor = 5f;

        /// <summary>
        /// 本轮只放大果园战斗房;铅笔素描世界三张战斗房在本分支列入做 ×5 验证
        /// (合入时若核心已改成全模板生效,这条白名单由合入阶段处理掉)。
        /// </summary>
        public List<string> Templates = new List<string>
        {
            "pastoral.ots.combat.orchard",
            "sketch.ots.combat.classroom",
            "sketch.ots.combat.rooftop",
            "sketch.ots.combat.bleachers",
        };

        /// <summary>某个模板应使用的比例；未列入或比例无效时返回 1。</summary>
        public float FactorFor(string templateId)
        {
            if (!(Factor > 0f) || string.IsNullOrEmpty(templateId))
            {
                return 1f;
            }

            for (var i = 0; i < Templates.Count; i++)
            {
                if (string.Equals(Templates[i], templateId, StringComparison.Ordinal))
                {
                    return Mathf.Approximately(Factor, 1f) ? 1f : Factor;
                }
            }

            return 1f;
        }
    }
}
