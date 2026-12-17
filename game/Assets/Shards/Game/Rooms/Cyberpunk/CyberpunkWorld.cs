using System;
using System.Collections.Generic;
using Shards.Core.Data;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Movement;
using Shards.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 赛博朋克世界的专属规则"骇入"(W14):电闸分区供电,闸门控制巷口通行,
    /// 炮塔可被玩家骇入改归属、被过载蜂的脉冲改写或烧毁。规则只改装置状态,
    /// 不改通用动作;离房时全部装置、特效与登记随房间回收。
    /// </summary>
    public sealed class CyberpunkWorld : IWorldRule, ICombatTickable
    {
        /// <summary>过载蜂脉冲半径(米),与 enemies.json 的判定形状一致。</summary>
        public const float OverloadRadius = 6.5f;

        /// <summary>当前房间的世界规则实例;过载蜂靠它找到场上机关。</summary>
        public static CyberpunkWorld Current { get; private set; }

        // 装置指示灯与状态环的材质(本世界独占,构造时创建、销毁时释放)。
        internal static Material PoweredIndicator;
        internal static Material UnpoweredIndicator;
        internal static Material PlayerRing;
        internal static Material EnemyRing;
        internal static Material OfflineRing;
        internal static Material BurnedRing;

        private static readonly Color NeonCyan = new Color(0.25f, 0.92f, 1f);
        private static readonly Color NeonAmber = new Color(1f, 0.72f, 0.2f);
        private static readonly Color HostileRed = new Color(1f, 0.32f, 0.16f);

        private readonly GameBootstrap _boot;
        private readonly Room _room;
        private readonly CyberpunkScenery _scenery;
        private readonly List<CyberBreaker> _breakers = new List<CyberBreaker>();
        private readonly List<CyberShutter> _shutters = new List<CyberShutter>();
        private readonly List<CyberTurret> _turrets = new List<CyberTurret>();
        private readonly List<Effect> _effects = new List<Effect>();
        private readonly Dictionary<Color, Material> _glowCache = new Dictionary<Color, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private GameObject _deviceRoot;
        private GameObject _effectRoot;
        private bool _disposed;

        public IReadOnlyList<CyberBreaker> Breakers => _breakers;
        public IReadOnlyList<CyberShutter> Shutters => _shutters;
        public IReadOnlyList<CyberTurret> Turrets => _turrets;
        public Room Room => _room;

        public CyberpunkWorld(GameBootstrap boot, Room room, RoomLayout layout = null, ulong seed = 0)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            if (room == null) throw new ArgumentNullException(nameof(room));
            _boot = boot;
            _room = room;
            Current = this;
            EnsureSharedMaterials();
            _scenery = new CyberpunkScenery(room, layout, seed);
            _deviceRoot = CreateRoot("Cyberpunk Devices", room.PropRoot, room.Origin);
            _effectRoot = new GameObject("Cyberpunk Effects");
            BuildDevices(layout);
            _boot.Combat.AddTickable(this);
            _boot.Enemies.Spawned += OnEnemySpawned;
        }

        public void CombatTick(float deltaTime) => Tick(deltaTime);

        /// <summary>骇入规则不改位移:原样放行。</summary>
        public Vector3 Filter(in DisplacementRequest request, Vector3 displacement) => displacement;

        public void Tick(float scaledDelta)
        {
            if (_disposed || !(scaledDelta > 0f)) return;
            foreach (var shutter in _shutters) shutter.Tick(scaledDelta);
            foreach (var turret in _turrets)
            {
                turret.Tick(scaledDelta);
                if (turret.CanFire && turret.TryFire(_boot))
                {
                    var muzzle = turret.MuzzlePosition;
                    var color = turret.Allegiance == CyberTurretAllegiance.Player ? NeonCyan : HostileRed;
                    ShowFlash(muzzle, color, 0.07f, 0.34f);
                }
            }

            TickEffects(scaledDelta);
        }

        /// <summary>过载脉冲:改写半径内炮塔的归属;返回被改写的数量。</summary>
        public int OverloadAt(Vector3 center, float radius)
        {
            if (_disposed) return 0;
            var count = 0;
            foreach (var turret in _turrets)
            {
                if (turret == null || turret.BurnedOut) continue;
                var offset = turret.transform.position - center;
                offset.y = 0f;
                if (offset.sqrMagnitude > radius * radius) continue;
                if (turret.Overload()) count++;
            }

            return count;
        }

        public void ShowTracer(Vector3 from, Vector3 to, Color color)
        {
            var offset = to - from;
            var length = offset.magnitude;
            if (length < 0.05f) return;
            var go = Block("Tracer", _effectRoot.transform, from + offset * 0.5f,
                Quaternion.LookRotation(offset / length, Vector3.up), new Vector3(0.05f, 0.05f, length), Glow(color));
            _effects.Add(new Effect { Target = go, Life = 0.09f, MaxLife = 0.09f });
        }

        public void ShowRing(Vector3 center, float maxRadius, Color color)
        {
            var go = Block("Overload Ring", _effectRoot.transform, center + Vector3.up * 0.25f,
                Quaternion.identity, new Vector3(0.6f, 0.05f, 0.6f), Glow(color));
            _effects.Add(new Effect { Target = go, Life = 0.45f, MaxLife = 0.45f, GrowTo = maxRadius * 2f });
        }

        public void ShowFlash(Vector3 position, Color color, float life, float size)
        {
            var go = Sphere("Flash", _effectRoot.transform, position, Quaternion.identity, Vector3.one * size, Glow(color));
            _effects.Add(new Effect { Target = go, Life = life, MaxLife = life, Shrink = true });
        }

        private void TickEffects(float deltaTime)
        {
            for (var i = _effects.Count - 1; i >= 0; i--)
            {
                var effect = _effects[i];
                if (effect.Target == null)
                {
                    _effects.RemoveAt(i);
                    continue;
                }

                effect.Life -= deltaTime;
                if (effect.Life <= 0f)
                {
                    Object.Destroy(effect.Target);
                    _effects.RemoveAt(i);
                    continue;
                }

                if (effect.GrowTo > 0f)
                {
                    var t = 1f - effect.Life / effect.MaxLife;
                    var scale = Mathf.Lerp(0.6f, effect.GrowTo, t);
                    effect.Target.transform.localScale = new Vector3(scale, 0.05f, scale);
                }
                else if (effect.Shrink)
                {
                    var t = effect.Life / effect.MaxLife;
                    effect.Target.transform.localScale = Vector3.one * (0.1f + 0.3f * t);
                }
            }
        }

        private struct Effect
        {
            public GameObject Target;
            public float Life;
            public float MaxLife;
            public float GrowTo;
            public bool Shrink;
        }

        private void OnEnemySpawned(EnemyActor enemy)
        {
            if (_disposed || enemy == null || enemy.Def == null || enemy.Def.Id != CyberpunkContent.WaspId) return;
            if (enemy.GetComponent<OverloadWasp>() != null) return;
            var wasp = enemy.gameObject.AddComponent<OverloadWasp>();
            wasp.Initialize(this);
        }

        private void BuildDevices(RoomLayout layout)
        {
            List<CyberpunkContent.CyberDeviceSpec> specs = CyberpunkContent.LoadDeviceSpecs(_room.TemplateId);
            var roomScale = layout != null ? layout.ScaleFactor : _room.ScaleFactor;
            if (specs.Count == 0) specs = DefaultDevices(layout);
            else specs = CyberpunkContent.ScaleDeviceSpecs(specs, roomScale > 0f ? roomScale : 1f);
            foreach (var spec in specs)
            {
                switch (spec.Kind)
                {
                    case "breaker": CreateBreaker(spec); break;
                    case "shutter": CreateShutter(spec); break;
                    case "turret": CreateTurret(spec); break;
                }
            }

            // 按 zone 把电闸和它控制的闸门、炮塔连起来。
            foreach (var breaker in _breakers)
            {
                foreach (var shutter in _shutters)
                {
                    if (shutter.Zone == breaker.Zone) breaker.Shutters.Add(shutter);
                }

                foreach (var turret in _turrets)
                {
                    if (turret.Zone == breaker.Zone) breaker.Turrets.Add(turret);
                }
            }
        }

        private static List<CyberpunkContent.CyberDeviceSpec> DefaultDevices(RoomLayout layout)
        {
            // 没有布置文件时的保守兜底:一个电闸、两座炮塔,不封路。
            var specs = new List<CyberpunkContent.CyberDeviceSpec>();
            if (layout != null)
            {
                var halfX = layout.Arena.Size.x * 0.5f - 2.5f;
                var halfZ = layout.Arena.Size.y * 0.5f - 2.5f;
                specs.Add(new CyberpunkContent.CyberDeviceSpec { Kind = "breaker", Position = new Vector3(halfX, 0f, halfZ), Yaw = 225f });
                specs.Add(new CyberpunkContent.CyberDeviceSpec { Kind = "turret", Position = new Vector3(-halfX, 0f, halfZ), Yaw = 45f });
                specs.Add(new CyberpunkContent.CyberDeviceSpec { Kind = "turret", Position = new Vector3(halfX, 0f, -halfZ), Yaw = 135f });
            }

            return specs;
        }

        private void CreateBreaker(CyberpunkContent.CyberDeviceSpec spec)
        {
            var go = new GameObject("Breaker " + _breakers.Count);
            go.transform.SetParent(_deviceRoot.transform, false);
            go.transform.SetPositionAndRotation(_room.Origin + spec.Position, Quaternion.Euler(0f, spec.Yaw, 0f));
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(go.transform, false);
            body.transform.localPosition = new Vector3(0f, 1.05f, 0f);
            body.transform.localScale = new Vector3(0.7f, 0.9f, 0.22f);
            var bodyRenderer = body.GetComponent<MeshRenderer>();
            bodyRenderer.sharedMaterial = DeviceMetal;
            bodyRenderer.shadowCastingMode = ShadowCastingMode.Off;
            bodyRenderer.receiveShadows = false;
            _owned.Add(body);
            var indicator = Block("Indicator", go.transform, Vector3.zero, Quaternion.identity, new Vector3(0.34f, 0.14f, 0.08f), UnpoweredIndicator);
            indicator.transform.localPosition = new Vector3(0f, 1.28f, 0.14f);
            var strip = Block("Strip", go.transform, Vector3.zero, Quaternion.identity, new Vector3(0.5f, 0.06f, 0.06f), Glow(NeonAmber, 0.6f));
            strip.transform.localPosition = new Vector3(0f, 0.72f, 0.13f);
            var focus = Ring("Focus", go.transform, 1.1f, Glow(NeonCyan, 0.5f));
            focus.transform.localPosition = new Vector3(0f, 0.03f, 0.35f);
            focus.SetActive(false);
            var breaker = go.AddComponent<CyberBreaker>();
            breaker.Zone = spec.Zone;
            breaker.BindVisuals(indicator.GetComponent<MeshRenderer>(), focus);
            _breakers.Add(breaker);
            _boot.Interactions.Register(breaker);
        }

        private void CreateShutter(CyberpunkContent.CyberDeviceSpec spec)
        {
            var go = new GameObject("Shutter " + _shutters.Count);
            go.transform.SetParent(_deviceRoot.transform, false);
            go.transform.SetPositionAndRotation(_room.Origin + spec.Position, Quaternion.Euler(0f, spec.Yaw, 0f));
            var sizeX = Mathf.Max(0.2f, spec.Size.x);
            var sizeZ = Mathf.Max(0.2f, spec.Size.y);
            var height = Mathf.Max(1f, spec.Height);
            var header = Block("Header", go.transform, Vector3.zero, Quaternion.identity, new Vector3(sizeX + 0.3f, 0.4f, sizeZ + 0.3f), DeviceMetal);
            header.transform.localPosition = new Vector3(0f, height + 0.2f, 0f);
            var panelGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panelGo.name = "Panel";
            panelGo.transform.SetParent(go.transform, false);
            panelGo.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            panelGo.transform.localScale = new Vector3(sizeX, height, sizeZ);
            var panelRenderer = panelGo.GetComponent<MeshRenderer>();
            panelRenderer.sharedMaterial = ShutterMetal;
            panelRenderer.shadowCastingMode = ShadowCastingMode.On;
            panelRenderer.receiveShadows = true;
            var stripe = Block("Stripe", panelGo.transform, Vector3.zero, Quaternion.identity, new Vector3(0.92f, 0.1f / height, 0.92f), Glow(NeonCyan, 0.8f));
            stripe.transform.localPosition = new Vector3(0f, 0.32f, 0f);
            var collider = panelGo.GetComponent<BoxCollider>();
            var shutter = go.AddComponent<CyberShutter>();
            shutter.Zone = spec.Zone;
            shutter.Bind(panelGo.transform, collider, height * 0.5f, height * 1.02f);
            shutter.SetOpen(false);
            _shutters.Add(shutter);
        }

        private void CreateTurret(CyberpunkContent.CyberDeviceSpec spec)
        {
            var go = new GameObject("Turret " + _turrets.Count);
            go.transform.SetParent(_deviceRoot.transform, false);
            go.transform.SetPositionAndRotation(_room.Origin + spec.Position, Quaternion.Euler(0f, spec.Yaw, 0f));
            var baseGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            baseGo.name = "Base";
            baseGo.transform.SetParent(go.transform, false);
            baseGo.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            baseGo.transform.localScale = new Vector3(0.72f, 0.5f, 0.72f);
            var baseRenderer = baseGo.GetComponent<MeshRenderer>();
            baseRenderer.sharedMaterial = DeviceMetal;
            baseRenderer.shadowCastingMode = ShadowCastingMode.On;
            baseRenderer.receiveShadows = true;
            var post = Block("Post", go.transform, Vector3.zero, Quaternion.identity, new Vector3(0.24f, 0.75f, 0.24f), DeviceMetal);
            post.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            var headGo = new GameObject("Head");
            headGo.transform.SetParent(go.transform, false);
            headGo.transform.localPosition = new Vector3(0f, 1.32f, 0f);
            var head = Block("Housing", headGo.transform, Vector3.zero, Quaternion.identity, new Vector3(0.46f, 0.32f, 0.46f), TurretMetal);
            head.transform.localPosition = Vector3.zero;
            var barrel = Block("Barrel", headGo.transform, Vector3.zero, Quaternion.identity, new Vector3(0.1f, 0.1f, 0.68f), DeviceMetal);
            barrel.transform.localPosition = new Vector3(0f, 0f, 0.42f);
            var tip = Block("Tip", headGo.transform, Vector3.zero, Quaternion.identity, new Vector3(0.14f, 0.14f, 0.06f), Glow(NeonAmber, 0.9f));
            tip.transform.localPosition = new Vector3(0f, 0f, 0.76f);
            var ring = Ring("Status", go.transform, 1.0f, OfflineRingMaterial());
            ring.transform.localPosition = new Vector3(0f, 0.53f, 0f);
            var focus = Ring("Focus", go.transform, 1.3f, Glow(NeonCyan, 0.5f));
            focus.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            focus.SetActive(false);
            var turret = go.AddComponent<CyberTurret>();
            turret.Zone = spec.Zone;
            turret.SetInitialAllegiance(string.Equals(spec.Faction, "player", StringComparison.OrdinalIgnoreCase)
                ? CyberTurretAllegiance.Player
                : CyberTurretAllegiance.Enemy);
            turret.BindVisuals(headGo.transform, ring.GetComponent<MeshRenderer>(), focus);
            _turrets.Add(turret);
            _boot.Interactions.Register(turret);
        }

        private Material OfflineRingMaterial() => CyberpunkWorld.OfflineRing;

        // —— 几何工具:全部装饰无碰撞体,装置自带碰撞。——

        private Material DeviceMetal => glowDeviceMetal ?? (glowDeviceMetal = Flat("Device Metal", new Color(0.16f, 0.17f, 0.2f)));
        private Material ShutterMetal => glowShutterMetal ?? (glowShutterMetal = Flat("Shutter Metal", new Color(0.2f, 0.21f, 0.26f)));
        private Material TurretMetal => glowTurretMetal ?? (glowTurretMetal = Flat("Turret Metal", new Color(0.24f, 0.25f, 0.3f)));
        private Material glowDeviceMetal;
        private Material glowShutterMetal;
        private Material glowTurretMetal;

        private GameObject CreateRoot(string name, Transform parent, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.identity;
            _owned.Add(go);
            return go;
        }

        private GameObject Block(string name, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            _owned.Add(go);
            return go;
        }

        private GameObject Sphere(string name, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            _owned.Add(go);
            return go;
        }

        private GameObject Ring(string name, Transform parent, float diameter, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(diameter, 0.03f, diameter);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            _owned.Add(go);
            return go;
        }

        private Material Glow(Color color, float intensity = 1f)
        {
            var key = color * intensity;
            if (_glowCache.TryGetValue(key, out var existing)) return existing;
            var material = new Material(ShardsShaders.Cel) { name = "Cyber Glow " + key };
            material.SetColor("_BaseColor", Color.black);
            material.SetColor("_EmissionColor", key);
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_PaperGrain", 0f);
            _glowCache[key] = material;
            _owned.Add(material);
            return material;
        }

        private Material Flat(string name, Color color)
        {
            var material = new Material(ShardsShaders.Cel) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", Color.black);
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_PaperGrain", 0f);
            _owned.Add(material);
            return material;
        }

        private static void EnsureSharedMaterials()
        {
            if (PoweredIndicator != null) return;
            PoweredIndicator = Emissive("Powered", new Color(0.3f, 1f, 0.55f));
            UnpoweredIndicator = Emissive("Unpowered", new Color(1f, 0.45f, 0.15f));
            PlayerRing = Emissive("Turret Player", new Color(0.25f, 0.9f, 1f));
            EnemyRing = Emissive("Turret Enemy", new Color(1f, 0.3f, 0.14f));
            OfflineRing = Emissive("Turret Offline", new Color(0.16f, 0.17f, 0.2f));
            BurnedRing = Emissive("Turret Burned", new Color(0.22f, 0.06f, 0.05f));
        }

        private static Material Emissive(string name, Color color)
        {
            var material = new Material(ShardsShaders.Cel) { name = "Cyber " + name };
            material.SetColor("_BaseColor", Color.black);
            material.SetColor("_EmissionColor", color);
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_PaperGrain", 0f);
            return material;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (Current == this) Current = null;
            _boot.Combat.RemoveTickable(this);
            _boot.Enemies.Spawned -= OnEnemySpawned;
            foreach (var breaker in _breakers) _boot.Interactions.Unregister(breaker);
            foreach (var turret in _turrets) _boot.Interactions.Unregister(turret);
            _breakers.Clear();
            _shutters.Clear();
            _turrets.Clear();
            foreach (var effect in _effects)
            {
                if (effect.Target != null) Object.Destroy(effect.Target);
            }

            _effects.Clear();
            if (_effectRoot != null) Object.Destroy(_effectRoot);
            _scenery.Dispose();
            foreach (var owned in _owned)
            {
                if (owned != null) Object.Destroy(owned);
            }

            _owned.Clear();
            _glowCache.Clear();
        }
    }
}
