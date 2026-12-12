using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Rendering.Style
{
    /// <summary>
    /// 当前生效的世界风格(design.md D16):渲染器向它要某个材质槽的材质,换世界时由它给所有绑定过的渲染器换肤,
    /// 并应用天空、环境光与主光。由 <see cref="RenderingServices"/> 持有(启动对象上的全局服务)。
    /// </summary>
    /// <remarks>
    /// 用法:
    /// <code>
    /// var style = bootstrap.Rendering.Style;
    /// style.Bind(enemyRenderer, StyleSlot.EnemyBody);   // 现在和以后每次换世界都拿到该槽的材质
    /// style.SetProfile(WorldStyles.CreatePastoral());   // 进房时由房间流程调用
    /// </code>
    /// </remarks>
    public sealed class WorldStyleService : IDisposable
    {
        private static readonly int DistanceWashColorId = Shader.PropertyToID("_ShardsDistanceWashColor");
        private static readonly int DistanceWashRangeId = Shader.PropertyToID("_ShardsDistanceWashRange");
        private static readonly int PaperNoiseId = Shader.PropertyToID("_PaperNoise");

        private readonly Transform _owner;
        private readonly Texture _paperNoise;
        private readonly Dictionary<WorldStyleProfile, Dictionary<StyleSlot, Material>> _materials =
            new Dictionary<WorldStyleProfile, Dictionary<StyleSlot, Material>>();
        private readonly Dictionary<WorldStyleProfile, Material> _skies = new Dictionary<WorldStyleProfile, Material>();
        private readonly Dictionary<Renderer, StyleSlot[]> _bindings = new Dictionary<Renderer, StyleSlot[]>();
        private readonly Dictionary<Mesh, Mesh> _outlineMeshes = new Dictionary<Mesh, Mesh>();
        private readonly HashSet<StyleSlot> _reportedMissing = new HashSet<StyleSlot>();
        private readonly List<Renderer> _scratch = new List<Renderer>();
        private Material _fallback;
        private Light _sun;
        private int _bindingsSinceSweep;

        public WorldStyleService(Transform owner, Texture paperNoise, WorldStyleProfile initial)
        {
            _owner = owner;
            _paperNoise = paperNoise;
            Active = initial ?? throw new ArgumentNullException(nameof(initial));
        }

        /// <summary>当前生效的档案。启动时是田园,但只有调用过 <see cref="SetProfile"/> 或 <see cref="ApplyEnvironment"/> 之后环境设置才被应用。</summary>
        public WorldStyleProfile Active { get; private set; }

        /// <summary>风格档案提供的主光;环境设置应用过之后才有。</summary>
        public Light Sun => _sun;

        /// <summary>档案切换并且所有绑定的渲染器都换肤之后触发。</summary>
        public event Action<WorldStyleProfile> Changed;

        /// <summary>
        /// 切换到另一个世界的风格:所有绑定过的渲染器换成新档案里同一材质槽的材质;
        /// <paramref name="applyEnvironment"/> 为真时同时应用天空、环境光与主光。
        /// </summary>
        public void SetProfile(WorldStyleProfile profile, bool applyEnvironment = true)
        {
            Active = profile ?? throw new ArgumentNullException(nameof(profile));
            _reportedMissing.Clear();

            _scratch.Clear();
            foreach (var pair in _bindings)
            {
                if (pair.Key == null)
                {
                    _scratch.Add(pair.Key);
                }
                else
                {
                    PrepareOutlineMesh(pair.Key, pair.Value);
                    Apply(pair.Key, pair.Value);
                }
            }

            RemoveScratchFromBindings();

            if (applyEnvironment)
            {
                ApplyEnvironment();
            }

            Changed?.Invoke(profile);
        }

        /// <summary>当前档案里某个材质槽的共享材质。档案没有这个槽时返回占位材质并记一条警告。不要修改返回的材质。</summary>
        public Material GetMaterial(StyleSlot slot) => GetMaterial(Active, slot);

        /// <summary>
        /// 把渲染器绑定到一个材质槽:它的所有子网格现在就换成该槽的材质,以后每次换世界都会跟着换。
        /// 槽带描边而网格是代码拼出来的硬边几何体时,顺带换成带平滑法线的副本(见 <see cref="OutlineMeshes"/>)。
        /// 渲染器被销毁后绑定自动失效,不需要手动解绑。
        /// </summary>
        public void Bind(Renderer renderer, StyleSlot slot)
        {
            if (renderer == null)
            {
                throw new ArgumentNullException(nameof(renderer));
            }

            var count = Mathf.Max(1, renderer.sharedMaterials.Length);
            var slots = new StyleSlot[count];
            for (var i = 0; i < count; i++)
            {
                slots[i] = slot;
            }

            BindInternal(renderer, slots);
        }

        /// <summary>按子网格分别绑定材质槽。</summary>
        public void Bind(Renderer renderer, params StyleSlot[] slotPerSubMesh)
        {
            if (renderer == null)
            {
                throw new ArgumentNullException(nameof(renderer));
            }

            if (slotPerSubMesh == null || slotPerSubMesh.Length == 0)
            {
                throw new ArgumentException("至少要给一个材质槽。", nameof(slotPerSubMesh));
            }

            BindInternal(renderer, (StyleSlot[])slotPerSubMesh.Clone());
        }

        /// <summary>把 <paramref name="root"/> 之下(含自身)的所有网格渲染器绑定到同一个材质槽。</summary>
        public void BindHierarchy(GameObject root, StyleSlot slot)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                {
                    Bind(renderer, slot);
                }
            }
        }

        public void Unbind(Renderer renderer)
        {
            if (!ReferenceEquals(renderer, null))
            {
                _bindings.Remove(renderer);
            }
        }

        /// <summary>
        /// 应用当前档案的环境设置:天空盒、环境光、主光、远景洗色;给了镜头就同时设置它的清屏方式。
        /// </summary>
        public void ApplyEnvironment(Camera camera = null)
        {
            var environment = Active.Environment;

            RenderSettings.skybox = GetSky(Active);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = environment.AmbientSky;
            RenderSettings.ambientEquatorColor = environment.AmbientEquator;
            RenderSettings.ambientGroundColor = environment.AmbientGround;
            // 雾会抹平远处的可读性之外的一切,田园用着色器里的远景洗色代替。
            RenderSettings.fog = false;

            if (_sun == null)
            {
                var sunObject = new GameObject("Style Sun");
                sunObject.transform.SetParent(_owner, false);
                _sun = sunObject.AddComponent<Light>();
                _sun.type = LightType.Directional;
                _sun.shadows = LightShadows.Soft;
            }

            _sun.color = environment.SunColor;
            _sun.intensity = environment.SunIntensity;
            _sun.shadowStrength = environment.SunShadowStrength;
            _sun.transform.rotation = Quaternion.Euler(environment.SunEuler);
            RenderSettings.sun = _sun;

            var wash = environment.DistanceWashColor.linear;
            Shader.SetGlobalVector(DistanceWashColorId, new Vector4(wash.r, wash.g, wash.b, environment.DistanceWashAmount));
            var span = Mathf.Max(environment.DistanceWashEnd - environment.DistanceWashStart, 0.01f);
            Shader.SetGlobalVector(DistanceWashRangeId, new Vector4(environment.DistanceWashStart, 1f / span, 0f, 0f));

            if (camera != null)
            {
                ConfigureCamera(camera);
            }
        }

        /// <summary>按当前档案设置镜头的清屏方式:透视镜头画天空盒,正交镜头用档案的背景色。</summary>
        public void ConfigureCamera(Camera camera)
        {
            camera.backgroundColor = Active.Environment.BackgroundColor;
            camera.clearFlags = camera.orthographic ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
        }

        public void Dispose()
        {
            foreach (var perProfile in _materials.Values)
            {
                foreach (var material in perProfile.Values)
                {
                    DestroyObject(material);
                }
            }

            _materials.Clear();

            foreach (var sky in _skies.Values)
            {
                DestroyObject(sky);
            }

            _skies.Clear();

            foreach (var mesh in _outlineMeshes.Values)
            {
                DestroyObject(mesh);
            }

            _outlineMeshes.Clear();
            _bindings.Clear();
            DestroyObject(_fallback);
            _fallback = null;

            if (_sun != null)
            {
                DestroyObject(_sun.gameObject);
                _sun = null;
            }

            Shader.SetGlobalVector(DistanceWashColorId, Vector4.zero);
        }

        private void BindInternal(Renderer renderer, StyleSlot[] slots)
        {
            _bindings[renderer] = slots;
            PrepareOutlineMesh(renderer, slots);
            Apply(renderer, slots);

            // 被销毁的渲染器留在表里只占一个条目;绑定数量翻倍时顺手清一次。
            _bindingsSinceSweep++;
            if (_bindingsSinceSweep > 256 && _bindingsSinceSweep > _bindings.Count / 2)
            {
                SweepDestroyed();
            }
        }

        private void Apply(Renderer renderer, StyleSlot[] slots)
        {
            if (slots.Length == 1)
            {
                renderer.sharedMaterial = GetMaterial(Active, slots[0]);
                return;
            }

            var materials = new Material[slots.Length];
            for (var i = 0; i < slots.Length; i++)
            {
                materials[i] = GetMaterial(Active, slots[i]);
            }

            renderer.sharedMaterials = materials;
        }

        private void PrepareOutlineMesh(Renderer renderer, StyleSlot[] slots)
        {
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null)
            {
                return;
            }

            var needsOutline = false;
            for (var i = 0; i < slots.Length; i++)
            {
                needsOutline |= Active.TryGetRecipe(slots[i], out var recipe) && recipe.HasOutline;
            }

            if (needsOutline)
            {
                filter.sharedMesh = GetOutlineReadyMesh(filter.sharedMesh);
            }
        }

        /// <summary>
        /// 返回切线通道里带平滑法线的网格:已经烘焙过的(导入的角色)和读不了的网格原样返回,
        /// 其余的(引擎自带的基础几何体、代码生成的网格)复制一份再烘焙,每个源网格只做一次。
        /// </summary>
        public Mesh GetOutlineReadyMesh(Mesh source)
        {
            if (source == null || !source.isReadable || OutlineMeshes.HasSmoothNormals(source))
            {
                return source;
            }

            if (_outlineMeshes.TryGetValue(source, out var prepared) && prepared != null)
            {
                return prepared;
            }

            prepared = UnityEngine.Object.Instantiate(source);
            prepared.name = source.name + " (outline)";
            OutlineMeshes.BakeSmoothNormals(prepared);
            _outlineMeshes[source] = prepared;
            return prepared;
        }

        private Material GetMaterial(WorldStyleProfile profile, StyleSlot slot)
        {
            if (!_materials.TryGetValue(profile, out var perProfile))
            {
                perProfile = new Dictionary<StyleSlot, Material>();
                _materials.Add(profile, perProfile);
            }

            if (perProfile.TryGetValue(slot, out var material) && material != null)
            {
                return material;
            }

            if (!profile.TryGetRecipe(slot, out var recipe))
            {
                if (_reportedMissing.Add(slot))
                {
                    Debug.LogWarning($"[Shards][Style] 风格档案 {profile.Id} 没有材质槽 {slot},用占位材质代替。");
                }

                return GetFallback();
            }

            material = recipe.CreateMaterial(_paperNoise);
            material.name = $"{profile.Id} {slot}";
            perProfile[slot] = material;
            return material;
        }

        private Material GetSky(WorldStyleProfile profile)
        {
            if (_skies.TryGetValue(profile, out var sky) && sky != null)
            {
                return sky;
            }

            var environment = profile.Environment;
            sky = new Material(ShardsShaders.WatercolorSky) { name = $"{profile.Id} Sky" };
            sky.SetColor("_ZenithColor", environment.SkyZenith);
            sky.SetColor("_HorizonColor", environment.SkyHorizon);
            sky.SetColor("_GroundColor", environment.SkyBelowHorizon);
            sky.SetColor("_CloudColor", environment.CloudColor);
            sky.SetColor("_CloudShadeColor", environment.CloudShade);
            sky.SetFloat("_CloudCoverage", environment.CloudCoverage);
            sky.SetFloat("_CloudScale", environment.CloudScale);
            sky.SetTexture(PaperNoiseId, _paperNoise);
            _skies[profile] = sky;
            return sky;
        }

        private Material GetFallback()
        {
            if (_fallback == null)
            {
                _fallback = new WatercolorRecipe
                {
                    BaseColor = new Color(0.62f, 0.6f, 0.58f),
                    WashColor = new Color(0.55f, 0.54f, 0.55f),
                }.CreateMaterial(_paperNoise);
                _fallback.name = "Style Fallback";
            }

            return _fallback;
        }

        private void SweepDestroyed()
        {
            _scratch.Clear();
            foreach (var renderer in _bindings.Keys)
            {
                if (renderer == null)
                {
                    _scratch.Add(renderer);
                }
            }

            RemoveScratchFromBindings();
            _bindingsSinceSweep = 0;
        }

        private void RemoveScratchFromBindings()
        {
            for (var i = 0; i < _scratch.Count; i++)
            {
                _bindings.Remove(_scratch[i]);
            }

            _scratch.Clear();
        }

        private static void DestroyObject(UnityEngine.Object target) => RenderingObjects.Destroy(target);
    }
}
