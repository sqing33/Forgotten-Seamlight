using Shards.Game.Rendering.Readability;
using UnityEngine;

namespace Shards.Game.Enemies.Warnings
{
    /// <summary>固定的朝向刻痕,不另起计时或动画。随地标旋转和销毁,不参与碰撞。</summary>
    internal sealed class WarningChevrons : MonoBehaviour
    {
        private Mesh _mesh;

        public static void Attach(ReadabilityGroundMark mark, ReadabilityKit kit, EnemyWarningRequest request)
        {
            var sector = request.Shape == EnemyWarningShape.Sector;
            if (!sector && request.Shape != EnemyWarningShape.Line) return;

            // 地标的单位方片:扇形沿 +Z 从 0 到 0.5,胶囊从 -0.5 到 +0.5。
            // 留出端盖、外弧与侧边。过短/过窄时宁可只保留判定轮廓。
            var size = mark.transform.localScale;
            if (sector ? size.z < 1f || request.Angle < 50f : size.z < size.x * 3f) return;
            var spacing = Mathf.Max(1.6f, 3f * size.x);
            var count = sector ? 2 : Mathf.Clamp(Mathf.FloorToInt(size.z / spacing), 1, 12);
            var vertices = new Vector3[count * 6];
            var uv = new Vector2[vertices.Length];
            var indices = new int[count * 12];
            var halfWidth = sector ? 0.078f : 0.41f;
            var depth = sector ? 0.055f : Mathf.Min(0.31f / size.z, 0.28f / count);
            var thickness = sector ? 0.044f : depth * 0.72f;
            for (var i = 0; i < count; i++)
            {
                var z = sector ? 0.235f + i * 0.125f : (i + 0.5f) / count - 0.5f;
                var v = i * 6;
                for (var column = 0; column < 3; column++)
                {
                    var j = v + column * 2;
                    var x = (column - 1) * halfWidth;
                    var center = z + (column == 1 ? depth : -depth) * 0.5f;
                    vertices[j] = new Vector3(x, 0.004f, center - thickness * 0.5f);
                    vertices[j + 1] = new Vector3(x, 0.004f, center + thickness * 0.5f);
                    // 只采共享轨迹的满宽截面,获得同一套深边、警示色与亮芯,不做流动闪烁。
                    uv[j] = new Vector2(0.16f, 0f);
                    uv[j + 1] = new Vector2(0.16f, 1f);
                }

                for (var wing = 0; wing < 2; wing++)
                {
                    var t = i * 12 + wing * 6;
                    var a = v + wing * 2;
                    indices[t] = a;
                    indices[t + 1] = indices[t + 3] = a + 1;
                    indices[t + 2] = indices[t + 5] = a + 2;
                    indices[t + 4] = a + 3;
                }
            }

            var child = new GameObject("Warning Chevrons");
            child.transform.SetParent(mark.transform, false);
            var owner = child.AddComponent<WarningChevrons>();
            owner._mesh = new Mesh { name = "Warning Chevrons", vertices = vertices, uv = uv, triangles = indices };
            child.AddComponent<MeshFilter>().sharedMesh = owner._mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            kit.ApplyTrail(renderer, ReadabilityRole.HostileWarning);
            var properties = new MaterialPropertyBlock();
            properties.SetFloat("_EdgePixels", 0.8f);
            properties.SetFloat("_BandWidth", 0.08f);
            renderer.SetPropertyBlock(properties);
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
