using System;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 把读入的房间布局按 <see cref="RoomScaleConfig"/> 放大一次。调用点固定在
    /// <see cref="RoomLayoutReader"/> 读入之后、<see cref="RoomLayoutValidator"/> 校验与 <see cref="RoomBuilder"/> 搭建之前。
    /// </summary>
    public static class RoomLayoutScale
    {
        /// <summary>按配置对布局做水平缩放，返回实际应用的比例；未列入的模板返回 1 且不改任何字段。</summary>
        public static float Apply(RoomLayout layout, RoomBuildConfig config)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var factor = config.Scale != null ? config.Scale.FactorFor(layout.Id) : 1f;
            if (!(factor > 0f) || Mathf.Approximately(factor, 1f))
            {
                layout.ScaleFactor = 1f;
                return 1f;
            }

            layout.Arena.Size *= factor;
            foreach (var box in layout.Walls)
            {
                box.Center *= factor;
                box.Size *= factor;
            }

            foreach (var box in layout.Cover)
            {
                box.Center *= factor;
                box.Size *= factor;
            }

            foreach (var box in layout.Platforms)
            {
                box.Center *= factor;
                box.Size *= factor;
            }

            foreach (var ramp in layout.Ramps)
            {
                ramp.Center *= factor;
                ramp.Size *= factor;
            }

            layout.PlayerSpawn.Position = ScaleXZ(layout.PlayerSpawn.Position, factor);
            foreach (var spawn in layout.EnemySpawns)
            {
                spawn.Position = ScaleXZ(spawn.Position, factor);
            }

            foreach (var door in layout.Doors)
            {
                door.Position *= factor;
            }

            for (var i = 0; i < layout.Props.WindFlags.Count; i++)
            {
                layout.Props.WindFlags[i] = ScaleXZ(layout.Props.WindFlags[i], factor);
            }

            foreach (var patch in layout.Props.GrassPatches)
            {
                patch.Position = ScaleXZ(patch.Position, factor);
                patch.Radius *= factor;
            }

            layout.RewardSpot = ScaleXZ(layout.RewardSpot, factor);
            layout.ScaleFactor = factor;
            return factor;
        }

        private static Vector3 ScaleXZ(Vector3 value, float factor) =>
            new Vector3(value.x * factor, value.y, value.z * factor);
    }
}
