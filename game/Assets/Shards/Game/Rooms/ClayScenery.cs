using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 黏土世界第二段:把房间几何体接管成橡皮泥质感(暖土色 + 盘泥层纹 + 指纹抹痕),
    /// 换上黏土天空,并驱动"形变改变场景空间":单位层数变化时,离它最近的泥团被拍扁或回弹,
    /// 单位自身也被捏小一点。泥团的网格与 MeshCollider 同一个 Transform,缩放即形变,
    /// 视觉与可通行边界永远一致;压到最扁的泥团低于常规弹道高度,射界随之打开。
    /// 只接管房间几何与天空,战斗提示、门和角色本体不参与染色,红橙警示色保持可辨。
    /// </summary>
    internal sealed class ClayScenery : IDisposable
    {
        // 橡皮泥palette:暖土色系,饱和度压低,给红橙预警与白蓝己方色留出分离度。
        private static readonly Color Earth = Rgb(199, 166, 122);      // 夯土地面
        private static readonly Color EarthWall = Rgb(184, 150, 108);  // 围墙外沿
        private static readonly Color CoilWall = Rgb(178, 112, 78);    // 盘泥围墙
        private static readonly Color CoverClay = Rgb(156, 94, 66);    // 烧结掩体
        private static readonly Color PlatformClay = Rgb(214, 190, 150); // 晒白泥台
        private static readonly Color MoundClay = Rgb(188, 124, 88);   // 泥团本体
        private static readonly Color Zenith = Rgb(226, 208, 182);
        private static readonly Color Horizon = Rgb(214, 178, 138);
        private static readonly Color GroundSky = Rgb(172, 134, 98);
        private static readonly Color Cloud = Rgb(238, 226, 206);
        private static readonly Color CloudShade = Rgb(212, 192, 166);

        private const int Limit = ClayWorld.Limit;

        /// <summary>形变动画速度(层/秒):快到接近定格动画的"啪嗒",又留一点回弹过程。</summary>
        private const float AnimateSpeed = 6f;

        /// <summary>单位本体的捏塑幅度:每层压低 2.2% 高度、挤出 1.6% 半径,五层约一成。</summary>
        private const float UnitHeightPerLevel = 0.022f;
        private const float UnitRadiusPerLevel = 0.016f;

        private static readonly Color LumpClay = Rgb(176, 110, 76);   // 泥团敌人本体:湿泥偏红

        // 黏土世界的环境光:午后斜阳 + 暖土色三向环境光。不应用环境设置时场景只有 ambient,
        // 整套配色会暗掉一半以上并去饱和(截图与试玩都走这条路),所以 ClayScenery 自己接管。
        private static readonly Color ClaySun = Rgb(255, 242, 214);
        private const float ClaySunIntensity = 1.15f;
        private static readonly Vector3 ClaySunEuler = new Vector3(46f, -38f, 0f);
        private static readonly Color ClayAmbientSky = Rgb(216, 202, 180);
        private static readonly Color ClayAmbientEquator = Rgb(196, 172, 142);
        private static readonly Color ClayAmbientGround = Rgb(152, 124, 96);

        /// <summary>透视镜头画天空盒;这条清屏色只在没有天空盒的镜头(正交)上才看得见。</summary>
        public static readonly Color Background = Rgb(203, 175, 138);

        private readonly ClayWorld _owner;
        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly List<ClayMound> _mounds = new List<ClayMound>();
        private readonly Dictionary<CombatUnit, UnitSquash> _squash = new Dictionary<CombatUnit, UnitSquash>();
        private readonly List<CombatUnit> _squashBuffer = new List<CombatUnit>();
        private readonly Material _oldSky;
        private readonly Material _sky;
        private GameObject _sunObject;
        private Light _oldSun;
        private AmbientMode _oldAmbientMode;
        private bool _oldFog;
        private Color _oldAmbientSky;
        private Color _oldAmbientEquator;
        private Color _oldAmbientGround;
        private Material _groundTemplate;
        private readonly Material _lumpMaterial;
        private readonly ClayDressing _dressing;
        private readonly GameObject _root;
        private bool _disposed;

        private struct UnitSquash
        {
            public Transform Transform;
            public Vector3 Base;
            public float Level;
            public float Target;
        }

        public ClayScenery(Room room, ClayWorld owner, RoomLayout layout = null, ulong layoutSeed = 0UL)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            _root = new GameObject("Clay Dressing");
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;

            var textureSeed = StableSeed(room.TemplateId);
            var coil = ClayTextures.Coil(textureSeed);
            _owned.Add(coil);
            var speckle = ClayTextures.Speckle(textureSeed + 1);
            _owned.Add(speckle);

            var groundNode = room.Root.Find(RoomBuilder.GroundName);
            if (groundNode != null)
            {
                var groundRenderer = groundNode.GetComponent<MeshRenderer>();
                if (groundRenderer != null) _groundTemplate = groundRenderer.sharedMaterial;
            }
            // 地面与围墙的贴图按世界尺寸平铺：房间水平放大后贴图密度跟着放大，避免整块地面被拉粗拉糊。
            var tiling = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            var earth = Clay("Clay Earth", Earth, speckle, RoomScaleDensity.TextureTiles(7f, tiling));
            Replace(room, RoomBuilder.GroundName, earth);
            Replace(room, RoomBuilder.PerimeterName, Clay("Clay Perimeter", EarthWall, speckle, RoomScaleDensity.TextureTiles(7f, tiling)));
            Replace(room, RoomBuilder.WallsName, Clay("Clay Coil Wall", CoilWall, coil, RoomScaleDensity.TextureTiles(2.5f, tiling)));
            Replace(room, RoomBuilder.CoverName, Clay("Clay Cover", CoverClay, coil, RoomScaleDensity.TextureTiles(2f, tiling)));
            Replace(room, RoomBuilder.PlatformsName, Clay("Clay Platform", PlatformClay, coil, RoomScaleDensity.TextureTiles(3f, tiling)));
            Replace(room, RoomBuilder.RampsName, Clay("Clay Ramp", PlatformClay * 0.94f, coil, RoomScaleDensity.TextureTiles(3f, tiling)));

            // 泥团:第一段已带网格与 Collider 就位,这里染成同一窑的泥色并接管动画。
            var moundMaterial = Clay("Clay Mound", MoundClay, coil, 2f);
            _lumpMaterial = Clay("Clay Lump", LumpClay, speckle, 1.5f);
            var field = room.Root.Find(ClayMoundField.FieldName);
            if (field != null)
            {
                foreach (var mound in field.GetComponentsInChildren<ClayMound>(true))
                {
                    _mounds.Add(mound);
                    var renderer = mound.GetComponent<MeshRenderer>();
                    if (renderer != null) renderer.sharedMaterial = moundMaterial;
                    mound.ApplyTransform();
                }
            }

            // 泥陶布景:按面积/周长生成、复用核心层中场簇;件数与单件尺度随房间比例走。
            var unit = Mathf.Sqrt(Mathf.Max(1f, tiling));
            _dressing = new ClayDressing(room, layout, layoutSeed, unit, coil, speckle,
                (name, color, texture, tiles) => Clay(name, color, texture, tiles), _owned, _root.transform);
            Debug.Log($"[Shards][Clay] scenery {room.TemplateId} scale={room.ScaleFactor} unit={unit:0.00} " +
                $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} mounds={_mounds.Count} props={_dressing.DecorationCount} " +
                $"clusters={(layout != null ? layout.MidfieldClusters.Count : 0)} used={_dressing.MidfieldClustersUsed} " +
                $"clusterProps={_dressing.MidfieldPropCount} batches={_dressing.BatchCount}");

            _owner.DeformationChanged += OnDeformationChanged;

            _sky = new Material(ShardsShaders.WatercolorSky) { name = "Clay Sky" };
            _owned.Add(_sky);
            _sky.SetTexture("_PaperNoise", speckle);
            _sky.SetColor("_ZenithColor", Zenith);
            _sky.SetColor("_HorizonColor", Horizon);
            _sky.SetColor("_GroundColor", GroundSky);
            _sky.SetColor("_CloudColor", Cloud);
            _sky.SetColor("_CloudShadeColor", CloudShade);
            _oldSky = RenderSettings.skybox;
            RenderSettings.skybox = _sky;

            // 环境设置:主光、三向环境光与雾开关;离房时逐项还原。
            _oldSun = RenderSettings.sun;
            _oldAmbientMode = RenderSettings.ambientMode;
            _oldAmbientSky = RenderSettings.ambientSkyColor;
            _oldAmbientEquator = RenderSettings.ambientEquatorColor;
            _oldAmbientGround = RenderSettings.ambientGroundColor;
            _oldFog = RenderSettings.fog;
            _sunObject = new GameObject("Clay Sun");
            var sun = _sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.color = ClaySun;
            sun.intensity = ClaySunIntensity;
            _sunObject.transform.rotation = Quaternion.Euler(ClaySunEuler);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ClayAmbientSky;
            RenderSettings.ambientEquatorColor = ClayAmbientEquator;
            RenderSettings.ambientGroundColor = ClayAmbientGround;
            RenderSettings.fog = false;
        }

        /// <summary>本房间按面积/周长生成的泥陶布景件数(不含泥团场)。</summary>
        public int DecorationCount => _dressing != null ? _dressing.DecorationCount : 0;

        /// <summary>每件泥陶布景的世界落点。</summary>
        public IReadOnlyList<Vector3> Decorations => _dressing != null ? _dressing.Decorations : Array.Empty<Vector3>();

        /// <summary>泥陶布景合并后的渲染批次数。</summary>
        public int BatchCount => _dressing != null ? _dressing.BatchCount : 0;

        /// <summary>复用的核心层中场掩体簇数量。</summary>
        public int MidfieldClustersUsed => _dressing != null ? _dressing.MidfieldClustersUsed : 0;

        /// <summary>摆在中场掩体簇旁的装饰件数。</summary>
        public int MidfieldPropCount => _dressing != null ? _dressing.MidfieldPropCount : 0;

        /// <summary>泥团场里实际长出的泥团数量。</summary>
        public int MoundCount => _mounds.Count;

        /// <summary>黏土镜头的清屏方式:透视画天空盒,背景色兜底。</summary>
        public static void ConfigureCamera(Camera camera)
        {
            if (camera == null) return;
            camera.clearFlags = camera.orthographic ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
            camera.backgroundColor = Background;
        }

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

        private static int StableSeed(string id)
        {
            unchecked
            {
                var hash = 2166136261;
                foreach (var c in id ?? string.Empty)
                {
                    hash = (hash ^ c) * 16777619;
                }
                return (int)(hash & 0x7fffffff);
            }
        }

        /// <summary>橡皮泥材质:URP Lit 哑光 + 程序化层纹/砂粒贴图;找不到 Lit 时退回模板材质。</summary>
        private Material Clay(string name, Color color, Texture texture, float tiles)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Material material;
            if (shader != null)
            {
                material = new Material(shader);
            }
            else
            {
                var fallback = _groundTemplate;
                if (fallback == null)
                {
                    throw new InvalidOperationException("黏土布景无法创建材质:找不到 URP Lit 着色器,房间也没有模板材质。");
                }
                material = new Material(fallback);
            }
            material.name = name;
            material.color = color;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (texture != null)
            {
                if (material.HasProperty("_BaseMap"))
                {
                    material.EnableKeyword("_BASEMAP");
                    material.SetTexture("_BaseMap", texture);
                }
                else
                {
                    material.mainTexture = texture;
                }
                material.mainTextureScale = new Vector2(tiles, tiles);
            }
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 0f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.22f);
            _owned.Add(material);
            return material;
        }

        private void Replace(Room room, string group, Material material)
        {
            var node = room.Root.Find(group);
            if (node == null) return;
            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                if (_groundTemplate == null) _groundTemplate = renderer.sharedMaterial;
                _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = material;
            }
        }

        private void OnDeformationChanged(CombatUnit unit, int stacks)
        {
            if (_disposed || unit == null) return;
            var actor = CombatWorld.ActorOf(unit);
            if (actor == null) return;

            // 单位本体:记下基准缩放,朝目标层数捏。UnitSquash 是结构体:改完必须写回字典。
            if (!_squash.TryGetValue(unit, out var state))
            {
                state = new UnitSquash { Transform = actor.transform, Base = actor.transform.localScale };
            }
            state.Transform = actor.transform;
            state.Target = stacks;
            _squash[unit] = state;

            // 泥团:优先延续已绑定的,否则绑最近的空闲泥团,拍到现在层数。
            ClayMound best = null;
            var bestDistance = float.MaxValue;
            foreach (var mound in _mounds)
            {
                if (mound == null) continue;
                if (mound.Bound == unit)
                {
                    best = mound;
                    break;
                }
                if (mound.Bound != null) continue;
                var distance = (mound.transform.position - actor.Center).sqrMagnitude;
                if (distance < bestDistance)
                {
                    best = mound;
                    bestDistance = distance;
                }
            }
            if (best == null) return;
            if (stacks > best.TargetLevel) best.Pulse = 1f;
            best.Bound = unit;
            best.TargetLevel = Mathf.Min(Limit, stacks);
        }

        /// <summary>
        /// 截图/演示摆位:把离指定点最近、且没被单位绑定的泥团直接压到目标层数,
        /// 与旁边未受扰的泥团形成形变前后的同框对照。返回是否摆到。
        /// </summary>
        /// <summary>离指定点最近的泥团位置(摆位与预警定位用)。</summary>
        internal bool TryNearestMound(Vector3 worldPosition, out Vector3 position)
        {
            position = default;
            if (_disposed) return false;
            ClayMound best = null;
            var bestDistance = float.MaxValue;
            foreach (var mound in _mounds)
            {
                if (mound == null) continue;
                var distance = (mound.transform.position - worldPosition).sqrMagnitude;
                if (distance < bestDistance)
                {
                    best = mound;
                    bestDistance = distance;
                }
            }
            if (best == null) return false;
            position = best.transform.position;
            return true;
        }

        internal bool StageSquash(Vector3 worldPosition, int level)
        {
            if (_disposed) return false;
            ClayMound best = null;
            var bestDistance = float.MaxValue;
            foreach (var mound in _mounds)
            {
                if (mound == null) continue;
                var distance = (mound.transform.position - worldPosition).sqrMagnitude;
                if (distance < bestDistance)
                {
                    best = mound;
                    bestDistance = distance;
                }
            }
            if (best == null) return false;
            best.TargetLevel = level;
            best.Level = level;
            best.ApplyTransform();
            return true;
        }

        /// <summary>敌人本体染成窑泥色:泥团敌人不穿别界的占位皮。</summary>
        internal void StyleEnemy(Shards.Game.Enemies.EnemyActor enemy)
        {
            if (_disposed || enemy == null) return;
            var renderer = enemy.GetComponentInChildren<Renderer>();
            if (renderer != null) renderer.sharedMaterial = _lumpMaterial;
        }

        /// <summary>由 ClayWorld.Tick 驱动:泥团等级追目标、过冲衰减、单位本体捏塑收敛。</summary>
        public void Animate(float dt)
        {
            if (_disposed || !(dt > 0f)) return;

            foreach (var mound in _mounds)
            {
                if (mound == null) continue;
                var moving = Mathf.Abs(mound.Level - mound.TargetLevel) > 1e-4f;
                if (moving)
                {
                    mound.Level = Mathf.MoveTowards(mound.Level, mound.TargetLevel, AnimateSpeed * dt);
                }
                if (mound.Pulse > 0f)
                {
                    mound.Pulse = Mathf.Max(0f, mound.Pulse - dt * 4f);
                }
                if (moving || mound.Pulse > 0f || mound.Level != 0f || mound.TargetLevel != 0f)
                {
                    mound.ApplyTransform();
                }
                // 回弹归零且绑定单位不再有形变:释放泥团给下一个单位。
                if (mound.Level <= 0f && mound.TargetLevel <= 0f && mound.Bound != null)
                {
                    if (mound.Bound.IsDead || _owner.StacksOf(mound.Bound) <= 0)
                    {
                        mound.Bound = null;
                    }
                }
            }

            _squashBuffer.Clear();
            foreach (var pair in _squash) _squashBuffer.Add(pair.Key);
            foreach (var unit in _squashBuffer)
            {
                var state = _squash[unit];
                if (unit.IsDead || state.Transform == null)
                {
                    if (state.Transform != null) state.Transform.localScale = state.Base;
                    _squash.Remove(unit);
                    continue;
                }
                if (Mathf.Abs(state.Level - state.Target) <= 1e-4f) continue;
                state.Level = Mathf.MoveTowards(state.Level, state.Target, AnimateSpeed * dt);
                // UnitSquash 是结构体副本:等级要写回字典,动画才能逐帧收敛。
                _squash[unit] = state;
                var height = 1f - UnitHeightPerLevel * state.Level;
                var radius = 1f + UnitRadiusPerLevel * state.Level;
                state.Transform.localScale = new Vector3(state.Base.x * radius, state.Base.y * height, state.Base.z * radius);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _owner.DeformationChanged -= OnDeformationChanged;
            if (RenderSettings.skybox == _sky) RenderSettings.skybox = _oldSky;
            if (RenderSettings.sun != null && _sunObject != null && RenderSettings.sun == _sunObject.GetComponent<Light>())
            {
                RenderSettings.sun = _oldSun;
            }
            if (_sunObject != null)
            {
                RoomObjects.Destroy(_sunObject);
                _sunObject = null;
            }
            RenderSettings.ambientMode = _oldAmbientMode;
            RenderSettings.ambientSkyColor = _oldAmbientSky;
            RenderSettings.ambientEquatorColor = _oldAmbientEquator;
            RenderSettings.ambientGroundColor = _oldAmbientGround;
            RenderSettings.fog = _oldFog;
            foreach (var pair in _originals)
            {
                if (pair.Key != null) pair.Key.sharedMaterial = pair.Value;
            }
            foreach (var pair in _squash)
            {
                if (pair.Value.Transform != null) pair.Value.Transform.localScale = pair.Value.Base;
            }
            _squash.Clear();
            foreach (var mound in _mounds)
            {
                if (mound != null) mound.Bound = null;
            }
            if (_root != null)
            {
                _root.SetActive(false);
                RoomObjects.Destroy(_root);
            }
            foreach (var asset in _owned)
            {
                RoomObjects.Destroy(asset);
            }
            _owned.Clear();
            _originals.Clear();
            _mounds.Clear();
        }
    }
}
