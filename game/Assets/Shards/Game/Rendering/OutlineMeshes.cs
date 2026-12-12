using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Rendering
{
    /// <summary>
    /// 反向外壳描边需要的"平滑法线"(design.md D16)。
    /// 硬边网格的法线在棱上是断开的,外壳沿它外推会裂开;这里把同一位置上各面法线的平均值写进切线通道,
    /// 并把切线的 w 写成 <see cref="BakedTangentW"/> 作为标记,着色器看到这个标记就改用切线里的方向(ShardsOutline.hlsl)。
    /// 赛璐璐模型不用法线贴图,切线通道是空着的;切线随蒙皮变换,所以蒙皮网格同样适用。
    /// 导入的角色模型在导入时烘焙(编辑器的 CharacterModelPostprocessor),代码拼出来的几何体在运行时烘焙。
    /// </summary>
    public static class OutlineMeshes
    {
        public const float BakedTangentW = 2f;

        private const float PositionQuantum = 1e-4f;

        /// <summary>网格的切线通道里是否已经是烘焙过的平滑法线。读不了的网格返回 false。</summary>
        public static bool HasSmoothNormals(Mesh mesh)
        {
            if (mesh == null || !mesh.isReadable || !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent))
            {
                return false;
            }

            var tangents = mesh.tangents;
            return tangents.Length > 0 && Mathf.Abs(tangents[0].w) > 1.5f;
        }

        /// <summary>就地把平滑法线写进 <paramref name="mesh"/> 的切线通道。网格必须可读且有法线。</summary>
        public static void BakeSmoothNormals(Mesh mesh)
        {
            mesh.tangents = ComputeSmoothNormalTangents(mesh.vertices, mesh.normals);
        }

        /// <summary>
        /// 算出每个顶点的平滑法线(xyz)和标记(w)。同一位置上方向相同的法线只计一次,
        /// 这样 UV 接缝处重复的顶点不会把平均值拉偏。
        /// </summary>
        public static Vector4[] ComputeSmoothNormalTangents(Vector3[] vertices, Vector3[] normals)
        {
            var groups = new Dictionary<Vector3Int, List<Vector3>>(vertices.Length);
            var keys = new Vector3Int[vertices.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var position = vertices[i];
                var key = new Vector3Int(
                    Mathf.RoundToInt(position.x / PositionQuantum),
                    Mathf.RoundToInt(position.y / PositionQuantum),
                    Mathf.RoundToInt(position.z / PositionQuantum));
                keys[i] = key;

                if (!groups.TryGetValue(key, out var distinct))
                {
                    distinct = new List<Vector3>(4);
                    groups.Add(key, distinct);
                }

                var normal = i < normals.Length ? normals[i] : Vector3.up;
                var known = false;
                for (var j = 0; j < distinct.Count; j++)
                {
                    if (Vector3.Dot(distinct[j], normal) > 0.999f)
                    {
                        known = true;
                        break;
                    }
                }

                if (!known)
                {
                    distinct.Add(normal);
                }
            }

            var tangents = new Vector4[vertices.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var distinct = groups[keys[i]];
                var sum = Vector3.zero;
                for (var j = 0; j < distinct.Count; j++)
                {
                    sum += distinct[j];
                }

                var smooth = sum.sqrMagnitude > 1e-10f
                    ? sum.normalized
                    : (i < normals.Length ? normals[i] : Vector3.up);
                tangents[i] = new Vector4(smooth.x, smooth.y, smooth.z, BakedTangentW);
            }

            return tangents;
        }
    }
}
