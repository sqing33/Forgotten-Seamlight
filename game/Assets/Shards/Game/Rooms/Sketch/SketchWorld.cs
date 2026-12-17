using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Player;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 铅笔素描世界的专属规则"石墨显影":整个世界是一页未上色的铅笔稿。任何一次实际掉血的命中
    /// (敌我都算)都会在命中者脚下附近的纸上留下一道炭笔擦痕;擦痕只有画面,不挡路也不挡子弹。
    /// 同屏上限 <see cref="MaxSmudges"/> 道,超出时先擦掉最旧的;每道 <see cref="SmudgeLifetime"/> 秒淡出。
    /// 房间创建后由 JourneyController 挂接,离房时释放场景、销毁擦痕并还原相机底色。
    /// </summary>
    public sealed class SketchWorld : IDisposable
    {
        public const string WorldId = "world.sketch";
        public const string SceneryRootName = "Sketch Scenery";
        public const string TraceRootName = "Sketch Traces";

        /// <summary>按面积与周长生成掩体簇的下限(面积下限 4 + 周长下限 4)。</summary>
        public const int MinSceneryClusters = 8;

        public const int MaxSmudges = 36;
        public const float SmudgeLifetime = 7f;
        public const float SmudgeAlpha = 0.78f;

        /// <summary>素描纸底:相机清屏色。</summary>
        public static readonly Color PaperBackdrop = new Color(0.895f, 0.87f, 0.815f, 1f);

        private sealed class Smudge
        {
            public GameObject Root;
            public Material Material;
            public float Age;
        }

        private readonly GameBootstrap _boot;
        private readonly Room _room;
        private readonly RoomLayout _layout;
        private readonly CombatEventBus _bus;
        private readonly SketchScenery _scenery;
        private readonly Camera _camera;
        private readonly CameraClearFlags _oldClearFlags;
        private readonly Color _oldBackground;
        private readonly Transform _traceRoot;
        private readonly Mesh _quad;
        private readonly Texture2D _mask;
        private readonly Shader _traceShader;
        private readonly List<Smudge> _smudges = new List<Smudge>();
        private readonly System.Random _rng = new System.Random(9173);
        private bool _disposed;

        /// <param name="layout">放大后的房间布局(布景按它的面积/周长生成);为 null 时只做材质替换。</param>
        public SketchWorld(GameBootstrap boot, Room room, PlayerCharacter player, RoomLayout layout = null)
        {
            _boot = boot ?? throw new ArgumentNullException(nameof(boot));
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _layout = layout;
            _bus = boot.Combat.Bus;
            _scenery = new SketchScenery(room, layout, boot.Rendering.PaperNoise);
            _traceRoot = new GameObject("Sketch Traces").transform;
            _traceRoot.SetParent(room.PropRoot, false);
            var floor = room.Bounds.center - Vector3.up * room.Bounds.extents.y;
            _traceRoot.position = new Vector3(room.Bounds.center.x, floor.y, room.Bounds.center.z);
            _quad = SketchTextures.Quad(1f, 1f, 0f);
            _mask = SketchTextures.Smudge(11);
            _traceShader = Shader.Find("Shards/SketchTrace");
            _camera = boot.MainCamera;
            if (_camera != null)
            {
                _oldClearFlags = _camera.clearFlags;
                _oldBackground = _camera.backgroundColor;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = PaperBackdrop;
            }

            _bus.Subscribe<AfterHitEvent>(OnAfterHit, this);
        }

        public int SmudgeCount => _smudges.Count;

        public int CoverClusterCount => _scenery.CoverClusterCount;

        /// <summary>复用的核心层中场簇数量(这些簇中心都铺了素描点缀)。</summary>
        public int MidfieldClusterCount => _scenery.MidfieldClusterCount;

        /// <summary>围绕核心层中场簇摆放的装饰物数量(纸团、铅笔头)。</summary>
        public int MidfieldDressingCount => _scenery.MidfieldDressingCount;

        /// <summary>随机散的地面涂鸦数(不含模板固定的门口垫、分道线等)。</summary>
        public int ScribbleCount => _scenery.ScribbleCount;

        public int GroundDecalCount => _scenery.GroundDecalCount;

        public int DecorationCount => _scenery.DecorationCount;

        public int HatchedBoxCount => _scenery.HatchedBoxCount;

        /// <summary>按面积(RoomScaleDensity.FromArea)与周长(RoomScaleDensity.PerimeterCount)算出的掩体簇总数,只有下限、不截断。</summary>
        public static int ExpectedCoverClusters(float arenaWidth, float arenaDepth, float roomScale) =>
            SketchScenery.ExpectedAreaClusters(arenaWidth, arenaDepth) + SketchScenery.ExpectedPerimeterClusters(roomScale);

        public static int ExpectedScribbles(float arenaWidth, float arenaDepth) =>
            SketchScenery.ExpectedScribbles(arenaWidth, arenaDepth);

        public static int ExpectedDecorations(float arenaWidth, float arenaDepth) =>
            SketchScenery.ExpectedDecorations(arenaWidth, arenaDepth);

        /// <summary>离给定世界坐标最近的掩体簇水平距离(米);没有掩体簇时为无穷大。</summary>
        public float NearestCoverDistance(Vector3 worldPosition) => _scenery.NearestCoverDistance(worldPosition);

        public int CoverClustersWithin(Vector3 worldPosition, float radius) => _scenery.CoverClustersWithin(worldPosition, radius);

        /// <summary>离给定世界坐标最近的布景(掩体簇、涂鸦、点缀物)水平距离(米)。</summary>
        public float NearestSceneryDistance(Vector3 worldPosition) => _scenery.NearestSceneryDistance(worldPosition);

        public int SceneryWithin(Vector3 worldPosition, float radius) => _scenery.SceneryWithin(worldPosition, radius);

        /// <summary>每帧推进擦痕的寿命与淡出。</summary>
        public void Tick(float scaledDelta)
        {
            if (_disposed || !(scaledDelta > 0f)) return;
            for (var i = _smudges.Count - 1; i >= 0; i--)
            {
                var smudge = _smudges[i];
                smudge.Age += scaledDelta;
                if (smudge.Age >= SmudgeLifetime)
                {
                    RemoveAt(i);
                    continue;
                }

                if (smudge.Material == null) continue;
                var fade = Mathf.Clamp01((smudge.Age - SmudgeLifetime * 0.55f) / (SmudgeLifetime * 0.45f));
                var color = smudge.Material.GetColor("_Color");
                color.a = SmudgeAlpha * (1f - fade);
                smudge.Material.SetColor("_Color", color);
            }
        }

        private void OnAfterHit(AfterHitEvent evt)
        {
            if (_disposed) return;
            var hit = evt.Hit;
            if (evt.Result.HealthLost <= 0f || hit.Kind == AttackKind.Status || hit.Kind == AttackKind.Environment) return;
            var actor = CombatWorld.ActorOf(hit.Target);
            if (actor == null) return;
            AddSmudge(actor.Center);
        }

        private void AddSmudge(Vector3 worldPoint)
        {
            var local = _traceRoot.InverseTransformPoint(worldPoint);
            if (_layout != null)
            {
                var halfX = _layout.Arena.Size.x * 0.5f - 0.3f;
                var halfZ = _layout.Arena.Size.y * 0.5f - 0.3f;
                local.x = Mathf.Clamp(local.x, -halfX, halfX);
                local.z = Mathf.Clamp(local.z, -halfZ, halfZ);
            }

            var size = 1.15f + (float)_rng.NextDouble() * 0.85f;
            var go = new GameObject("Sketch Smudge");
            go.transform.SetParent(_traceRoot, false);
            go.transform.localPosition = new Vector3(local.x, 0.03f + _smudges.Count % 5 * 0.002f, local.z);
            go.transform.localRotation = Quaternion.Euler(0f, (float)_rng.NextDouble() * 360f, 0f);
            go.transform.localScale = new Vector3(size, 1f, size);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = _quad;
            var renderer = go.AddComponent<MeshRenderer>();
            Material material = null;
            if (_traceShader != null)
            {
                material = new Material(_traceShader) { name = "Sketch Smudge Material" };
                material.SetTexture("_MainTex", _mask);
                material.SetColor("_Color", new Color(0.15f, 0.15f, 0.165f, SmudgeAlpha));
                renderer.sharedMaterial = material;
            }

            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _smudges.Add(new Smudge { Root = go, Material = material, Age = 0f });
            if (_smudges.Count > MaxSmudges) RemoveAt(0);
        }

        private void RemoveAt(int index)
        {
            var smudge = _smudges[index];
            if (smudge.Root != null) Object.Destroy(smudge.Root);
            if (smudge.Material != null) Object.Destroy(smudge.Material);
            _smudges.RemoveAt(index);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _bus.UnsubscribeSource(this);
            for (var i = _smudges.Count - 1; i >= 0; i--) RemoveAt(i);
            if (_camera != null)
            {
                _camera.clearFlags = _oldClearFlags;
                _camera.backgroundColor = _oldBackground;
            }

            if (_traceRoot != null) Object.Destroy(_traceRoot.gameObject);
            if (_quad != null) Object.Destroy(_quad);
            if (_mask != null) Object.Destroy(_mask);
            _scenery.Dispose();
        }
    }
}
