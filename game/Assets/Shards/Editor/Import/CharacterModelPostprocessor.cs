using System;
using System.Collections.Generic;
using Shards.Game.Rendering;
using UnityEditor;
using UnityEngine;

namespace Shards.Editor.Import
{
    /// <summary>
    /// 角色模型的导入处理(design.md D2、D16):<c>Assets/Authored/Resources/Characters/</c> 下的模型在导入时
    /// 被整理成赛璐璐着色器直接可用的样子,不产生任何需要手工维护的材质资产。
    /// <list type="bullet">
    /// <item>各子网格的材质颜色烘进顶点色(按 sRGB 存),然后合并成一个子网格:整个角色只用一个材质槽、一次绘制;</item>
    /// <item>描边用的平滑法线写进切线通道(<see cref="OutlineMeshes"/>),蒙皮网格同样适用;</item>
    /// <item>渲染器上不留材质:运行时由世界风格档案绑定(<c>WorldStyleService.BindHierarchy</c>)。</item>
    /// </list>
    /// 改了这里的逻辑要把 <see cref="GetVersion"/> 加一,Unity 才会重新导入已有的模型。
    /// </summary>
    public sealed class CharacterModelPostprocessor : AssetPostprocessor
    {
        public const string CharactersFolder = "Assets/Authored/Resources/Characters/";

        public override uint GetVersion() => 1;

        private bool Applies => assetPath.StartsWith(CharactersFolder, StringComparison.OrdinalIgnoreCase);

        private void OnPreprocessModel()
        {
            if (!Applies)
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            // 只为了读出各部位的颜色;材质本身不会留在渲染器上。
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.importCameras = false;
            importer.importLights = false;
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!Applies)
            {
                return;
            }

            var meshCount = 0;
            var vertexCount = 0;
            var triangleCount = 0;
            var colors = new List<string>();

            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = null;
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    mesh = skinned.sharedMesh;
                }
                else if (renderer.TryGetComponent<MeshFilter>(out var filter))
                {
                    mesh = filter.sharedMesh;
                }

                if (mesh == null)
                {
                    continue;
                }

                BakeMaterialColors(mesh, renderer.sharedMaterials, colors);
                mesh.tangents = OutlineMeshes.ComputeSmoothNormalTangents(mesh.vertices, mesh.normals);
                MergeSubMeshes(mesh);
                renderer.sharedMaterials = new Material[1];

                meshCount++;
                vertexCount += mesh.vertexCount;
                triangleCount += (int)(mesh.GetIndexCount(0) / 3);
            }

            Debug.Log($"[Shards][Import] {assetPath}: meshes={meshCount} vertices={vertexCount} triangles={triangleCount} materialColors=[{string.Join(", ", colors)}]");
        }

        private static void BakeMaterialColors(Mesh mesh, Material[] materials, List<string> report)
        {
            var existing = mesh.colors32;
            var hasExisting = existing != null && existing.Length == mesh.vertexCount;
            var result = new Color32[mesh.vertexCount];
            var painted = new bool[mesh.vertexCount];
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = hasExisting ? existing[i] : new Color32(255, 255, 255, 255);
            }

            for (var subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
            {
                var material = subMesh < materials.Length ? materials[subMesh] : null;
                var color = ReadBaseColor(material);
                report.Add($"{(material != null ? material.name : "(none)")}=#{ColorUtility.ToHtmlStringRGB(color)}");

                foreach (var index in mesh.GetIndices(subMesh))
                {
                    if (painted[index])
                    {
                        continue;
                    }

                    painted[index] = true;
                    Color current = result[index];
                    result[index] = (Color32)new Color(current.r * color.r, current.g * color.g, current.b * color.b, 1f);
                }
            }

            mesh.colors32 = result;
        }

        private static Color ReadBaseColor(Material material)
        {
            if (material == null)
            {
                return Color.white;
            }

            if (material.HasProperty("_BaseColor"))
            {
                return material.GetColor("_BaseColor");
            }

            return material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
        }

        private static void MergeSubMeshes(Mesh mesh)
        {
            if (mesh.subMeshCount <= 1)
            {
                return;
            }

            var triangles = new List<int>();
            for (var subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
            {
                triangles.AddRange(mesh.GetTriangles(subMesh));
            }

            mesh.subMeshCount = 1;
            mesh.SetTriangles(triangles, 0);
        }
    }
}
