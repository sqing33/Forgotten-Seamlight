using System.Collections.Generic;
using Shards.Game.Interaction;
using Shards.Game.Presentation;
using UnityEngine;

namespace Shards.Game.TestFixtures
{
    /// <summary>测试场地的尺寸。只是夹具用的数字,不是游戏内容的数值。</summary>
    public sealed class TestArenaLayout
    {
        /// <summary>地面的边长(米),地面中心在原点,上表面在 <see cref="FloorHeight"/>。</summary>
        public float Size = 30f;

        public float FloorHeight;

        public float WallHeight = 4f;

        public float WallThickness = 1f;

        /// <summary>可以跳上去的矮平台:高度低于跳跃高度。</summary>
        public Vector3 PlatformCenter = new Vector3(6f, 0f, 4f);

        public Vector2 PlatformSize = new Vector2(4f, 4f);

        public float PlatformHeight = 1f;

        /// <summary>跳不上去的高块:用作掩体和遮挡物。</summary>
        public Vector3 TallBlockCenter = new Vector3(-6f, 0f, 6f);

        public Vector3 TallBlockSize = new Vector3(2f, 2.6f, 2f);

        public Vector3 PlayerSpawn = new Vector3(0f, 0f, -6f);

        /// <summary>可交互物的位置:前两个离得近(能同时进入交互范围),第三个单独放在远处。</summary>
        public Vector3[] InteractablePositions =
        {
            new Vector3(-5f, 0f, -4f),
            new Vector3(-3.2f, 0f, -4f),
            new Vector3(-9f, 0f, 4f),
        };
    }

    /// <summary>
    /// 【测试夹具,不是游戏内容】用基础几何体搭的一块测试场地:平地、四面围墙、一个能跳上去的矮平台、
    /// 一个高块。用来验证移动、跳跃、镜头避让和交互;真正的房间由任务组 10 的 <c>RoomBuilder</c> 按模板搭建。
    /// </summary>
    public sealed class TestArena
    {
        private static readonly Color GroundColor = new Color(0.50f, 0.62f, 0.42f);
        private static readonly Color WallColor = new Color(0.72f, 0.66f, 0.56f);
        private static readonly Color PlatformColor = new Color(0.80f, 0.60f, 0.36f);
        private static readonly Color BlockColor = new Color(0.56f, 0.50f, 0.62f);

        private TestArena()
        {
        }

        public TestArenaLayout Layout { get; private set; }

        public Transform Root { get; private set; }

        /// <summary>围墙内侧围出的可活动范围。</summary>
        public Bounds Bounds { get; private set; }

        public float FloorHeight => Layout.FloorHeight;

        public Vector3 PlayerSpawn => Layout.PlayerSpawn + Vector3.up * Layout.FloorHeight;

        /// <summary>矮平台上表面的高度(世界坐标)。</summary>
        public float PlatformTop => Layout.FloorHeight + Layout.PlatformHeight;

        /// <summary>矮平台上表面的中心。</summary>
        public Vector3 PlatformTopCenter => new Vector3(Layout.PlatformCenter.x, PlatformTop, Layout.PlatformCenter.z);

        public Collider Platform { get; private set; }

        public Collider TallBlock { get; private set; }

        /// <summary>南侧(-Z)的围墙:让角色背靠它来检查镜头避让。</summary>
        public Collider SouthWall { get; private set; }

        /// <summary>场地里的可交互物,顺序与 <see cref="TestArenaLayout.InteractablePositions"/> 相同;没有传登记表时为空。</summary>
        public IReadOnlyList<TestInteractable> Interactables { get; private set; } = new TestInteractable[0];

        /// <summary>南墙内侧表面的 Z 坐标。</summary>
        public float SouthWallInnerZ => -Layout.Size * 0.5f;

        /// <param name="interactions">传入时在场地里放几个可交互物并登记进去。</param>
        public static TestArena Build(TestArenaLayout layout = null, InteractionRegistry interactions = null)
        {
            layout ??= new TestArenaLayout();
            var arena = new TestArena { Layout = layout };
            var root = new GameObject("Test Arena (fixture)").transform;
            arena.Root = root;

            var half = layout.Size * 0.5f;
            var floor = layout.FloorHeight;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(root, false);
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(52f, -30f, 0f);

            // 地面是一块厚板,上表面在 floor。
            PrimitiveKit.Create(PrimitiveType.Cube, "Ground", root,
                new Vector3(0f, floor - 0.5f, 0f), new Vector3(layout.Size + layout.WallThickness * 2f, 1f, layout.Size + layout.WallThickness * 2f),
                GroundColor, solid: true);

            var wallY = floor + layout.WallHeight * 0.5f;
            var wallOffset = half + layout.WallThickness * 0.5f;
            var wallLength = layout.Size + layout.WallThickness * 2f;
            arena.SouthWall = PrimitiveKit.Create(PrimitiveType.Cube, "Wall South", root,
                new Vector3(0f, wallY, -wallOffset), new Vector3(wallLength, layout.WallHeight, layout.WallThickness), WallColor, solid: true).GetComponent<Collider>();
            PrimitiveKit.Create(PrimitiveType.Cube, "Wall North", root,
                new Vector3(0f, wallY, wallOffset), new Vector3(wallLength, layout.WallHeight, layout.WallThickness), WallColor, solid: true);
            PrimitiveKit.Create(PrimitiveType.Cube, "Wall West", root,
                new Vector3(-wallOffset, wallY, 0f), new Vector3(layout.WallThickness, layout.WallHeight, wallLength), WallColor, solid: true);
            PrimitiveKit.Create(PrimitiveType.Cube, "Wall East", root,
                new Vector3(wallOffset, wallY, 0f), new Vector3(layout.WallThickness, layout.WallHeight, wallLength), WallColor, solid: true);

            arena.Platform = PrimitiveKit.Create(PrimitiveType.Cube, "Platform (jumpable)", root,
                new Vector3(layout.PlatformCenter.x, floor + layout.PlatformHeight * 0.5f, layout.PlatformCenter.z),
                new Vector3(layout.PlatformSize.x, layout.PlatformHeight, layout.PlatformSize.y),
                PlatformColor, solid: true).GetComponent<Collider>();

            arena.TallBlock = PrimitiveKit.Create(PrimitiveType.Cube, "Tall Block", root,
                new Vector3(layout.TallBlockCenter.x, floor + layout.TallBlockSize.y * 0.5f, layout.TallBlockCenter.z),
                layout.TallBlockSize, BlockColor, solid: true).GetComponent<Collider>();

            arena.Bounds = new Bounds(
                new Vector3(0f, floor + layout.WallHeight * 0.5f, 0f),
                new Vector3(layout.Size, layout.WallHeight, layout.Size));

            if (interactions != null)
            {
                var items = new List<TestInteractable>();
                for (var i = 0; i < layout.InteractablePositions.Length; i++)
                {
                    var position = layout.InteractablePositions[i] + Vector3.up * floor;
                    items.Add(TestInteractable.Create(interactions, root, $"Interactable {i + 1}", position));
                }

                arena.Interactables = items;
            }

            // 刚创建的碰撞体要等物理同步后才能被查询到;这里立即同步,搭完就能用。
            Physics.SyncTransforms();
            return arena;
        }
    }
}
