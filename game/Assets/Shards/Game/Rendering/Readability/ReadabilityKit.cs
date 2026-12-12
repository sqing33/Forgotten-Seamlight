using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Rendering.Readability
{
    /// <summary>贴地标记的形状(ReadabilityGround.shader 的 _Shape)。</summary>
    public enum ReadabilityShape
    {
        /// <summary>圆:缩放 = (直径, 1, 直径)。</summary>
        Circle = 0,

        /// <summary>扇形:缩放 = (直径, 1, 直径),圆心在物体原点,朝物体的 +Z 张开。</summary>
        Sector = 1,

        /// <summary>矩形:缩放 = (宽, 1, 长),长边沿物体的 Z。</summary>
        Box = 2,

        /// <summary>两端为半圆的线:缩放 = (宽, 1, 长)。</summary>
        Capsule = 3,
    }

    /// <summary>
    /// 可读性元素的材质与网格(design.md D16):敌方预警、敌我投射物、攻击轨迹、拾取物高亮都从这里取。
    /// 每个角色、每种着色器各有一份共享材质;材质上只有角色下标和形状参数,颜色来自 <see cref="ReadabilityPalette"/>。
    /// 这些材质不属于任何世界风格档案,切换画风不会碰到它们。由 <see cref="RenderingServices"/> 持有。
    /// </summary>
    public sealed class ReadabilityKit : IDisposable
    {
        public static readonly int RoleId = Shader.PropertyToID("_Role");
        public static readonly int ShapeId = Shader.PropertyToID("_Shape");
        public static readonly int SectorHalfAngleId = Shader.PropertyToID("_SectorHalfAngle");
        public static readonly int ProgressId = Shader.PropertyToID("_Progress");
        public static readonly int HatchDutyId = Shader.PropertyToID("_HatchDuty");
        public static readonly int LifeId = Shader.PropertyToID("_Life");

        /// <summary>贴地标记离地面的默认高度(米);再配合着色器里的深度偏移避免闪烁。</summary>
        public const float GroundLift = 0.03f;

        private readonly Dictionary<ReadabilityRole, Material> _ground = new Dictionary<ReadabilityRole, Material>();
        private readonly Dictionary<ReadabilityRole, Material> _solid = new Dictionary<ReadabilityRole, Material>();
        private readonly Dictionary<ReadabilityRole, Material> _trail = new Dictionary<ReadabilityRole, Material>();
        private Mesh _groundQuad;

        public ReadabilityKit()
        {
            ReadabilityPalette.ApplyGlobals();
        }

        /// <summary>贴地标记用的方片:物体空间 XZ 平面、边长 1、法线朝上。</summary>
        public Mesh GroundQuad => _groundQuad != null ? _groundQuad : _groundQuad = ReadabilityMeshes.CreateGroundQuad();

        /// <summary>贴地标记的共享材质。形状与推进进度按渲染器设置(见 <see cref="ReadabilityGroundMark"/>)。</summary>
        public Material Ground(ReadabilityRole role) => Get(_ground, role, ShardsShaders.ReadabilityGround, "Ground");

        /// <summary>小型立体网格(投射物、拾取物发光体)的共享材质。</summary>
        public Material Solid(ReadabilityRole role) => Get(_solid, role, ShardsShaders.ReadabilitySolid, "Solid");

        /// <summary>带状轨迹(刀光、拖尾)的共享材质。消散进度用 <see cref="LifeId"/> 按渲染器设置。</summary>
        public Material Trail(ReadabilityRole role) => Get(_trail, role, ShardsShaders.ReadabilityTrail, "Trail");

        /// <summary>新建一个贴地标记物体(方片 + 共享材质 + <see cref="ReadabilityGroundMark"/>)。</summary>
        public ReadabilityGroundMark CreateGroundMark(string name, ReadabilityRole role, Transform parent = null)
        {
            var markObject = new GameObject(name);
            markObject.transform.SetParent(parent, false);
            markObject.AddComponent<MeshFilter>().sharedMesh = GroundQuad;
            var renderer = markObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Ground(role);
            ConfigureRenderer(renderer);
            return markObject.AddComponent<ReadabilityGroundMark>();
        }

        /// <summary>把一个已有的渲染器(例如基础几何体)变成可读性立体元素:换材质,关掉投影与受影。</summary>
        public void ApplySolid(Renderer renderer, ReadabilityRole role)
        {
            renderer.sharedMaterial = Solid(role);
            ConfigureRenderer(renderer);
        }

        /// <summary>把一个带状网格的渲染器变成可读性轨迹。</summary>
        public void ApplyTrail(Renderer renderer, ReadabilityRole role)
        {
            renderer.sharedMaterial = Trail(role);
            ConfigureRenderer(renderer);
        }

        public void Dispose()
        {
            DestroyAll(_ground);
            DestroyAll(_solid);
            DestroyAll(_trail);
            RenderingObjects.Destroy(_groundQuad);
            _groundQuad = null;
        }

        /// <summary>可读性元素不投影、不受光照探针与反射探针影响。</summary>
        public static void ConfigureRenderer(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static Material Get(Dictionary<ReadabilityRole, Material> cache, ReadabilityRole role, Shader shader, string kind)
        {
            if (cache.TryGetValue(role, out var material) && material != null)
            {
                return material;
            }

            material = new Material(shader) { name = $"Readability {kind} {role}" };
            material.SetFloat(RoleId, (float)role);
            cache[role] = material;
            return material;
        }

        private static void DestroyAll(Dictionary<ReadabilityRole, Material> cache)
        {
            foreach (var material in cache.Values)
            {
                RenderingObjects.Destroy(material);
            }

            cache.Clear();
        }
    }
}
