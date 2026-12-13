using Shards.Game.Rendering;
using Shards.Game.Rendering.Readability;
using UnityEngine;

namespace Shards.Game.Enemies.Warnings
{
    /// <summary>固定的朝向刻痕,不另起计时或动画。随地标旋转和销毁,不参与碰撞。</summary>
    internal sealed class WarningChevrons : MonoBehaviour
    {
        // 箭纹希望达到的屏幕宽度(像素)。远视角/俯视下地标在屏幕上很小,按相机投影把它放大到看得清。
        private const float TargetPixels = 44f;
        // 线形地标只有 0.3 米宽;箭纹必须留在判定范围里,所以最宽取到地标宽度的 0.95。
        private const float MaxStripWidthShare = 0.95f;

        private Mesh _mesh;

        public static void Attach(ReadabilityGroundMark mark, EnemyWarningRequest request, Camera camera)
        {
            var sector = request.Shape == EnemyWarningShape.Sector;
            if (!sector && request.Shape != EnemyWarningShape.Line) return;

            // 地标的单位方片:扇形沿 +Z 从 0 到 0.5,胶囊从 -0.5 到 +0.5。
            // 留出端盖、外弧与侧边。过短/过窄时宁可只保留判定轮廓。
            var size = mark.transform.localScale;
            if (sector ? size.z < 1f || request.Angle < 50f : size.z < size.x * 3f) return;

            // 地标不是等比缩放:横向跟着地标宽度,纵向跟着地标长度,换算成世界米再放大,
            // 箭纹在世界里的形状才不会被拉扁。
            var sx = Mathf.Max(1e-4f, Mathf.Abs(mark.transform.lossyScale.x));
            var sz = Mathf.Max(1e-4f, Mathf.Abs(mark.transform.lossyScale.z));
            var perPixel = WorldPerPixel(camera, mark.transform.position);
            var halfWidth = 0.41f;
            var wing = 0.022f;
            var band = 0.016f;
            if (sector)
            {
                halfWidth = 0.078f;
                wing = 0.055f;
                band = 0.044f;
            }

            // 横向:放大到目标像素宽,但不超出地标本身;纵向:厚度放大到约三成目标像素,形不压扁。
            var widthFactor = Mathf.Clamp(TargetPixels * perPixel / Mathf.Max(1e-4f, 2f * halfWidth * sx), 1f, 8f);
            widthFactor = sector
                ? Mathf.Min(widthFactor, 0.25f * 0.34f / Mathf.Max(1e-4f, halfWidth))
                : Mathf.Min(widthFactor, MaxStripWidthShare * sx / Mathf.Max(1e-4f, 2f * halfWidth * sx));
            var lengthFactor = Mathf.Clamp(TargetPixels * 0.5f * perPixel / Mathf.Max(1e-4f, band * sz), 1f, 8f);
            var count = sector ? 3 : Mathf.Clamp(Mathf.FloorToInt(size.z / Mathf.Max(1.6f, 3f * size.x)), 1, 12);
            // 箭纹连同两端都不能越过地标:最外一枚的中心到端头只剩 0.5/count,纵向半高不能超过它。
            var maxHalf = sector
                ? (0.5f - 0.34f) * 0.6f
                : Mathf.Max(0f, 0.5f / count - size.x / (2f * size.z)) * 0.95f;
            lengthFactor = Mathf.Min(lengthFactor, maxHalf * 2f / Mathf.Max(1e-4f, wing + band));
            halfWidth *= widthFactor;
            wing *= lengthFactor;
            band *= lengthFactor;

            var vertices = new Vector3[count * 6];
            var uv = new Vector2[count * 6];
            var indices = new int[count * 12];
            var halfAngle = Mathf.Max(1f, request.Angle) * 0.5f;
            for (var i = 0; i < count; i++)
            {
                Vector3 center;
                float yaw;
                if (sector)
                {
                    // 把箭纹摊在扇形里的几个角度上,不再全挤在正对玩家的中线上,减少被玩家身体整片挡住。
                    // 每枚仍然朝向攻击方向(与预警判定方向一致),只是落点分散。
                    var t = count == 1 ? 0f : (i / (float)(count - 1)) * 2f - 1f;
                    var spread = t * halfAngle * 0.4f * Mathf.Deg2Rad;
                    yaw = 0f;
                    center = new Vector3(0.34f * Mathf.Sin(spread), 0.004f, 0.34f * Mathf.Cos(spread));
                }
                else
                {
                    yaw = 0f;
                    center = new Vector3(0f, 0.004f, (i + 0.5f) / count - 0.5f);
                }

                Fill(i, center, yaw, halfWidth, wing, band, vertices, uv, indices);
            }

            var child = new GameObject("Warning Chevrons");
            child.transform.SetParent(mark.transform, false);
            var owner = child.AddComponent<WarningChevrons>();
            owner._mesh = new Mesh { name = "Warning Chevrons", vertices = vertices, uv = uv, triangles = indices };
            child.AddComponent<MeshFilter>().sharedMesh = owner._mesh;
            var renderer = child.AddComponent<MeshRenderer>();

            // 共享轨迹着色器按剩余寿命收窄、色带又窄,在俯视这种每枚只有几十像素的箭纹上会整片压成暗边色。
            // 箭纹改用专用着色器(颜色仍取自全局色表),材质随箭纹一起销毁,不碰共享材质与色表。
            var material = new Material(ShardsShaders.ReadabilityChevrons) { name = "Readability Warning Chevrons" };
            material.SetFloat(ReadabilityKit.RoleId, (float)ReadabilityRole.HostileWarning);
            renderer.sharedMaterial = material;
            child.AddComponent<WarningBadgeMaterial>().Material = material;
        }

        /// <summary>一个像素在给定世界位置上对应多少米;正交按视野高度算,透视按到镜头的距离算。</summary>
        private static float WorldPerPixel(Camera camera, Vector3 world)
        {
            if (camera == null)
            {
                return 0.02f;
            }

            var pixels = Mathf.Max(1, camera.pixelHeight);
            if (camera.orthographic)
            {
                return 2f * camera.orthographicSize / pixels;
            }

            var distance = Mathf.Max(0.1f, Vector3.Dot(world - camera.transform.position, camera.transform.forward));
            return 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / pixels;
        }

        /// <summary>按一枚箭纹的六顶点填进数组:两列翼与中央箭尖,沿局部 +Z 指向攻击方向。</summary>
        private static void Fill(int arrow, Vector3 center, float yaw, float halfWidth, float wing, float band, Vector3[] vertices, Vector2[] uv, int[] indices)
        {
            var v = arrow * 6;
            var rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            for (var column = 0; column < 3; column++)
            {
                var j = v + column * 2;
                var x = (column - 1) * halfWidth;
                var centerZ = (column == 1 ? wing : -wing) * 0.5f;
                vertices[j] = center + rotation * new Vector3(x, 0f, centerZ - band * 0.5f);
                vertices[j + 1] = center + rotation * new Vector3(x, 0f, centerZ + band * 0.5f);
                // uv.y 横跨箭身,着色器据此画亮芯、警示色与深边;两列翼共用同一剖面。
                uv[j] = new Vector2(0f, 0f);
                uv[j + 1] = new Vector2(0f, 1f);
            }

            for (var side = 0; side < 2; side++)
            {
                var t = arrow * 12 + side * 6;
                var a = v + side * 2;
                indices[t] = a;
                indices[t + 1] = indices[t + 3] = a + 1;
                indices[t + 2] = indices[t + 5] = a + 2;
                indices[t + 4] = a + 3;
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}