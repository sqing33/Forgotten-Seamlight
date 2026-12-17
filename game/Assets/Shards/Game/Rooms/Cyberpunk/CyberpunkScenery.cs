using System;
using System.Collections.Generic;
using Shards.Core.Randomness;
using Shards.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 赛博朋克街景:霓虹灯条、竖招牌、全息广告、管线、水洼反光、售货亭与雨幕。
    /// 全部是无碰撞装饰(售货亭除外),挂在房间 PropRoot 下,随世界规则一起销毁。
    /// </summary>
    internal sealed class CyberpunkScenery : IDisposable
    {
        private static readonly Color[] NeonPalette =
        {
            new Color(0.25f, 0.92f, 1f),
            new Color(1f, 0.25f, 0.8f),
            new Color(1f, 0.72f, 0.2f),
            new Color(0.62f, 0.42f, 1f),
            new Color(0.35f, 1f, 0.55f),
        };

        private readonly Room _room;
        private readonly Rng _rng;
        private readonly GameObject _root;
        private readonly List<Object> _owned = new List<Object>();
        private readonly List<Exclusion> _exclusions = new List<Exclusion>();
        private readonly List<Footprint> _footprints = new List<Footprint>();
        private readonly Dictionary<Color, Material> _glow = new Dictionary<Color, Material>();
        private readonly float _halfX;
        private readonly float _halfZ;
        private readonly float _wallHeight;
        private readonly float _scale;
        private Material _metal;
        private Material _panel;
        private Material _rain;
        private bool _disposed;

        public CyberpunkScenery(Room room, RoomLayout layout, ulong seed)
        {
            _room = room;
            _rng = new Rng(seed == 0 ? 20261217UL : seed);
            if (layout != null)
            {
                _halfX = layout.Arena.Size.x * 0.5f;
                _halfZ = layout.Arena.Size.y * 0.5f;
                _wallHeight = layout.Arena.WallHeight;
            }
            else
            {
                _halfX = room.Bounds.extents.x - 0.6f;
                _halfZ = room.Bounds.extents.z - 0.6f;
                _wallHeight = room.Bounds.max.y - room.FloorHeight;
            }

            _scale = room.ScaleFactor > 1f ? room.ScaleFactor : 1f;
            _root = new GameObject("Cyberpunk Scenery");
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Origin;
            _root.transform.rotation = Quaternion.identity;

            // 田园/通用的草丛装饰节点在赛博朋克房间里是异物,藏起来。
            var generic = room.Root.Find(RoomBuilder.SceneryName);
            if (generic != null) generic.gameObject.SetActive(false);

            BuildExclusions(layout);
            BuildWallStrips(layout);
            BuildPerimeterSignage();
            BuildHoloAds();
            BuildPuddles();
            BuildVendingMachines();
            BuildRain();
        }

        private struct Exclusion
        {
            public Vector2 Center;
            public float Radius;
        }

        private struct Footprint
        {
            public Vector2 Center;
            public Vector2 Half;
        }

        private void BuildExclusions(RoomLayout layout)
        {
            foreach (var door in _room.Doors) AddExclusion(ToLocal(door.Position), 3.4f);
            foreach (var spawn in _room.EnemySpawns) AddExclusion(ToLocal(spawn.Position), 1.3f);
            AddExclusion(ToLocal(_room.PlayerSpawn), 2.4f);
            AddExclusion(ToLocal(_room.RewardSpot), 1.8f);
            if (layout == null) return;
            AddFootprints(layout.Walls);
            AddFootprints(layout.Cover);
            AddFootprints(layout.Platforms);
            foreach (var ramp in layout.Ramps) AddBoxFootprint(ramp.Center, ramp.Size, ramp.Yaw);
        }

        private void AddFootprints(List<RoomBox> boxes)
        {
            foreach (var box in boxes) AddBoxFootprint(box.Center, box.Size, box.Yaw);
        }

        private void AddBoxFootprint(Vector2 center, Vector2 size, float yawDegrees)
        {
            var yaw = yawDegrees * Mathf.Deg2Rad;
            var cos = Mathf.Abs(Mathf.Cos(yaw));
            var sin = Mathf.Abs(Mathf.Sin(yaw));
            _footprints.Add(new Footprint
            {
                Center = center,
                Half = new Vector2(
                    cos * size.x * 0.5f + sin * size.y * 0.5f,
                    sin * size.x * 0.5f + cos * size.y * 0.5f),
            });
        }

        private void AddExclusion(Vector3 local, float radius) => _exclusions.Add(new Exclusion { Center = new Vector2(local.x, local.z), Radius = radius });

        private Vector3 ToLocal(Vector3 world) => world - _room.Origin;

        private bool TrySampleOpen(float margin, out Vector3 local)
        {
            for (var attempt = 0; attempt < 60; attempt++)
            {
                var x = _rng.NextFloat(-_halfX + 1.8f, _halfX - 1.8f);
                var z = _rng.NextFloat(-_halfZ + 1.8f, _halfZ - 1.8f);
                var ok = true;
                foreach (var exclusion in _exclusions)
                {
                    var dx = x - exclusion.Center.x;
                    var dz = z - exclusion.Center.y;
                    var radius = exclusion.Radius + margin;
                    if (dx * dx + dz * dz < radius * radius) { ok = false; break; }
                }

                if (ok)
                {
                    foreach (var footprint in _footprints)
                    {
                        if (Mathf.Abs(x - footprint.Center.x) < footprint.Half.x + margin * 0.5f
                            && Mathf.Abs(z - footprint.Center.y) < footprint.Half.y + margin * 0.5f)
                        {
                            ok = false;
                            break;
                        }
                    }
                }

                if (ok)
                {
                    local = new Vector3(x, 0f, z);
                    return true;
                }
            }

            local = Vector3.zero;
            return false;
        }

        private void BuildWallStrips(RoomLayout layout)
        {
            if (layout == null) return;
            foreach (var wall in layout.Walls)
            {
                var rotation = Quaternion.Euler(0f, wall.Yaw, 0f);
                var alongX = wall.Size.x >= wall.Size.y;
                var wallLength = alongX ? wall.Size.x : wall.Size.y;
                var thickness = (alongX ? wall.Size.y : wall.Size.x) * 0.5f + 0.08f;
                // 墙面灯条沿墙长按周长比例分段铺在两面墙上：×5 后随墙长增加段数，不再把整面长条叠在一起。
                var segments = Mathf.Max(1, RoomScaleDensity.PerimeterCount(1 + _rng.NextInt(2), _scale));
                var spacing = wallLength / segments;
                var length = spacing * 0.72f;
                for (var face = 0; face < 2; face++)
                {
                    var side = face == 0 ? 1f : -1f;
                    for (var i = 0; i < segments; i++)
                    {
                        var along = -wallLength * 0.5f + spacing * (i + 0.5f);
                        var offset = alongX
                            ? rotation * new Vector3(along, 0f, thickness * side)
                            : rotation * new Vector3(thickness * side, 0f, along);
                        var height = 1.5f + _rng.NextFloat(0f, Mathf.Max(0.5f, Mathf.Min(wall.Height, 5.5f) - 2.2f));
                        var position = new Vector3(wall.Center.x, height, wall.Center.y) + offset;
                        var scale = alongX
                            ? new Vector3(length, 0.13f, 0.09f)
                            : new Vector3(0.09f, 0.13f, length);
                        Block("Neon Strip", position, rotation, scale, Glow(NeonPalette[_rng.NextInt(NeonPalette.Length)], 0.95f));
                    }
                }
            }
        }

        private void BuildPerimeterSignage()
        {
            var conduitY = Mathf.Max(2.5f, _wallHeight - 1.0f);
            // 管线:四面墙顶下方各一条,带发光接头。
            Block("Conduit N", new Vector3(0f, conduitY, _halfZ - 0.3f), Quaternion.identity, new Vector3(_halfX * 2f, 0.16f, 0.16f), _MetalDark());
            Block("Conduit S", new Vector3(0f, conduitY, -_halfZ + 0.3f), Quaternion.identity, new Vector3(_halfX * 2f, 0.16f, 0.16f), _MetalDark());
            Block("Conduit E", new Vector3(_halfX - 0.3f, conduitY, 0f), Quaternion.identity, new Vector3(0.16f, 0.16f, _halfZ * 2f), _MetalDark());
            Block("Conduit W", new Vector3(-_halfX + 0.3f, conduitY, 0f), Quaternion.identity, new Vector3(0.16f, 0.16f, _halfZ * 2f), _MetalDark());
            var joints = Mathf.Max(2, Mathf.RoundToInt(_halfX / 4f));
            for (var i = 0; i <= joints; i++)
            {
                var x = Mathf.Lerp(-_halfX + 2f, _halfX - 2f, i / (float)joints);
                Block("Joint", new Vector3(x, conduitY, _halfZ - 0.3f), Quaternion.identity, Vector3.one * 0.26f, Glow(NeonPalette[_rng.NextInt(NeonPalette.Length)], 0.7f));
                Block("Joint", new Vector3(x, conduitY, -_halfZ + 0.3f), Quaternion.identity, Vector3.one * 0.26f, Glow(NeonPalette[_rng.NextInt(NeonPalette.Length)], 0.7f));
            }

            // 竖招牌:每面墙按边长比例增加(原尺寸房间 2 块),避开门口。
            for (var side = 0; side < 4; side++)
            {
                var blades = Mathf.Max(2, RoomScaleDensity.PerimeterCount(2, _scale));
                for (var i = 0; i < blades; i++)
                {
                    Vector3 position;
                    Quaternion rotation;
                    if (!TrySamplePerimeter(side, out position, out rotation)) continue;
                    var color = NeonPalette[_rng.NextInt(NeonPalette.Length)];
                    var backing = Block("Sign Backing", position, rotation, new Vector3(0.66f, 3.3f, 0.1f), _MetalDark());
                    backing.transform.localPosition += rotation * Vector3.forward * -0.09f;
                    var blade = Block("Sign Blade", position, rotation, new Vector3(0.5f, 3.0f, 0.14f), Glow(color, 0.9f));
                    blade.transform.localPosition += rotation * Vector3.forward * 0.02f;
                }
            }
        }

        private bool TrySamplePerimeter(int side, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            for (var attempt = 0; attempt < 12; attempt++)
            {
                Vector3 candidate;
                switch (side)
                {
                    case 0: candidate = new Vector3(_rng.NextFloat(-_halfX + 3f, _halfX - 3f), 3.1f + _rng.NextFloat(0f, 1.8f), _halfZ - 0.24f); rotation = Quaternion.identity; break;
                    case 1: candidate = new Vector3(_rng.NextFloat(-_halfX + 3f, _halfX - 3f), 3.1f + _rng.NextFloat(0f, 1.8f), -_halfZ + 0.24f); rotation = Quaternion.Euler(0f, 180f, 0f); break;
                    case 2: candidate = new Vector3(_halfX - 0.24f, 3.1f + _rng.NextFloat(0f, 1.8f), _rng.NextFloat(-_halfZ + 3f, _halfZ - 3f)); rotation = Quaternion.Euler(0f, 270f, 0f); break;
                    default: candidate = new Vector3(-_halfX + 0.24f, 3.1f + _rng.NextFloat(0f, 1.8f), _rng.NextFloat(-_halfZ + 3f, _halfZ - 3f)); rotation = Quaternion.Euler(0f, 90f, 0f); break;
                }

                var local = new Vector2(candidate.x, candidate.z);
                var clear = true;
                foreach (var exclusion in _exclusions)
                {
                    var dx = local.x - exclusion.Center.x;
                    var dz = local.y - exclusion.Center.y;
                    if (dx * dx + dz * dz < exclusion.Radius * exclusion.Radius) { clear = false; break; }
                }

                if (clear)
                {
                    position = candidate;
                    return true;
                }
            }

            return false;
        }

        private void BuildHoloAds()
        {
            // 场地内装饰按面积放大数量，放大后的街面不空旷。
            var count = Mathf.Max(1, RoomScaleDensity.AreaCount(2 + _rng.NextInt(2), _scale));
            for (var i = 0; i < count; i++)
            {
                if (!TrySampleOpen(1.2f, out var local)) continue;
                var color = NeonPalette[_rng.NextInt(NeonPalette.Length)];
                var go = Block("Holo Ad", local + Vector3.up * (3.4f + _rng.NextFloat(0f, 1.4f)),
                    Quaternion.Euler(0f, _rng.NextFloat(0f, 360f), 0f), new Vector3(2.2f, 1.3f, 0.07f), Glow(color, 0.5f));
                var spin = go.AddComponent<HoloSpin>();
                spin.Initialize(6f + _rng.NextFloat(0f, 9f) * (_rng.Chance(0.5f) ? -1f : 1f), 0.12f, _rng.NextFloat(0f, 6.28f));
            }
        }

        private void BuildPuddles()
        {
            var count = Mathf.Max(1, RoomScaleDensity.AreaCount(5 + _rng.NextInt(4), _scale));
            for (var i = 0; i < count; i++)
            {
                if (!TrySampleOpen(0.4f, out var local)) continue;
                var color = NeonPalette[_rng.NextInt(NeonPalette.Length)] * 0.16f;
                Block("Puddle", local + Vector3.up * 0.012f, Quaternion.Euler(0f, _rng.NextFloat(0f, 360f), 0f),
                    new Vector3(1.2f + _rng.NextFloat(0f, 1.5f), 0.02f, 0.8f + _rng.NextFloat(0f, 1.1f)), Glow(color, 1f));
            }
        }

        private void BuildVendingMachines()
        {
            // 售货亭沿墙分布，按周长比例增加。
            var count = Mathf.Max(1, RoomScaleDensity.PerimeterCount(3 + _rng.NextInt(2), _scale));
            for (var i = 0; i < count; i++)
            {
                var side = _rng.NextInt(4);
                if (!TrySamplePerimeterVendor(side, out var position, out var rotation)) continue;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Vending";
                go.transform.SetParent(_root.transform, false);
                go.transform.localPosition = position + rotation * Vector3.forward * 0.42f + Vector3.up * 0.95f;
                go.transform.localRotation = rotation;
                go.transform.localScale = new Vector3(0.95f, 1.9f, 0.72f);
                var bodyCollider = go.GetComponent<Collider>();
                if (bodyCollider != null) Object.Destroy(bodyCollider);
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = _MetalDark();
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                _owned.Add(go);
                var front = GameObject.CreatePrimitive(PrimitiveType.Cube);
                front.name = "Vending Front";
                front.transform.SetParent(go.transform, false);
                front.transform.localPosition = new Vector3(0f, 0.12f, 0.37f);
                front.transform.localScale = new Vector3(0.72f, 1.25f, 0.06f);
                var frontRenderer = front.GetComponent<MeshRenderer>();
                frontRenderer.sharedMaterial = Glow(NeonPalette[_rng.NextInt(NeonPalette.Length)], 0.55f);
                frontRenderer.shadowCastingMode = ShadowCastingMode.Off;
                frontRenderer.receiveShadows = false;
                var frontCollider = front.GetComponent<Collider>();
                if (frontCollider != null) Object.Destroy(frontCollider);
                _owned.Add(front);
            }
        }

        private bool TrySamplePerimeterVendor(int side, out Vector3 position, out Quaternion rotation)
        {
            for (var attempt = 0; attempt < 12; attempt++)
            {
                Vector3 candidate;
                switch (side)
                {
                    case 0: candidate = new Vector3(_rng.NextFloat(-_halfX + 2.5f, _halfX - 2.5f), 0f, _halfZ - 0.9f); rotation = Quaternion.Euler(0f, 180f, 0f); break;
                    case 1: candidate = new Vector3(_rng.NextFloat(-_halfX + 2.5f, _halfX - 2.5f), 0f, -_halfZ + 0.9f); rotation = Quaternion.identity; break;
                    case 2: candidate = new Vector3(_halfX - 0.9f, 0f, _rng.NextFloat(-_halfZ + 2.5f, _halfZ - 2.5f)); rotation = Quaternion.Euler(0f, 270f, 0f); break;
                    default: candidate = new Vector3(-_halfX + 0.9f, 0f, _rng.NextFloat(-_halfZ + 2.5f, _halfZ - 2.5f)); rotation = Quaternion.Euler(0f, 90f, 0f); break;
                }

                var local = new Vector2(candidate.x, candidate.z);
                var clear = true;
                foreach (var exclusion in _exclusions)
                {
                    var dx = local.x - exclusion.Center.x;
                    var dz = local.y - exclusion.Center.y;
                    if (dx * dx + dz * dz < (exclusion.Radius + 0.8f) * (exclusion.Radius + 0.8f)) { clear = false; break; }
                }

                if (clear)
                {
                    position = candidate;
                    return true;
                }
            }

            position = Vector3.zero;
            rotation = Quaternion.identity;
            return false;
        }

        private void BuildRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(_root.transform, false);
            var rain = go.AddComponent<RainLayer>();
            var drops = Mathf.Max(1, RoomScaleDensity.AreaCount(CyberpunkContent.RainDropsAtBase, _scale));
            rain.Initialize(_room, _halfX, _halfZ, _wallHeight, _rng, _RainMaterial(), drops);
        }

        private Material _RainMaterial()
        {
            if (_rain == null)
            {
                _rain = Glow(new Color(0.55f, 0.75f, 0.9f), 0.4f);
                _rain.name = "Cyber Rain";
            }

            return _rain;
        }

        private Material _MetalDark()
        {
            if (_metal == null)
            {
                _metal = Flat("Cyber Metal", new Color(0.13f, 0.14f, 0.17f));
                _metal.name = "Cyber Metal";
            }

            return _metal;
        }

        private Material Glow(Color color, float intensity)
        {
            var key = new Color(color.r * intensity, color.g * intensity, color.b * intensity, 1f);
            if (_glow.TryGetValue(key, out var existing)) return existing;
            var material = new Material(ShardsShaders.Cel) { name = "Cyber Scenery Glow" };
            material.SetColor("_BaseColor", Color.black);
            material.SetColor("_EmissionColor", key);
            material.SetFloat("_OutlineWidth", 0f);
            material.SetFloat("_PaperGrain", 0f);
            _glow[key] = material;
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

        private GameObject Block(string name, Vector3 position, Quaternion rotation, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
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

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_root != null) Object.Destroy(_root);
            foreach (var owned in _owned)
            {
                if (owned != null) Object.Destroy(owned);
            }

            _owned.Clear();
            _glow.Clear();
        }
    }

    /// <summary>全息广告:缓慢自转加上下浮动。</summary>
    internal sealed class HoloSpin : MonoBehaviour
    {
        private float _speed;
        private float _bob;
        private float _phase;
        private float _baseY;

        public void Initialize(float speed, float bob, float phase)
        {
            _speed = speed;
            _bob = bob;
            _phase = phase;
            _baseY = transform.localPosition.y;
        }

        private void Update()
        {
            transform.Rotate(0f, _speed * Time.deltaTime, 0f, Space.Self);
            var position = transform.localPosition;
            position.y = _baseY + Mathf.Sin(Time.time * 1.3f + _phase) * _bob;
            transform.localPosition = position;
        }
    }

    /// <summary>雨幕:房间体积内循环下落的细光条。</summary>
    internal sealed class RainLayer : MonoBehaviour
    {
        private float[] _speeds;
        private float[] _drifts;
        private Transform[] _parts;
        private int _drops;
        private float _halfX;
        private float _halfZ;
        private float _top;
        private float _originY;

        public void Initialize(Room room, float halfX, float halfZ, float wallHeight, Rng rng, Material material, int drops = CyberpunkContent.RainDropsAtBase)
        {
            _drops = Mathf.Max(1, drops);
            _speeds = new float[_drops];
            _drifts = new float[_drops];
            _parts = new Transform[_drops];
            _halfX = Mathf.Max(2f, halfX - 1f);
            _halfZ = Mathf.Max(2f, halfZ - 1f);
            _top = Mathf.Max(3f, wallHeight - 0.5f);
            _originY = room.Origin.y;
            for (var i = 0; i < _drops; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Drop " + i;
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(
                    rng.NextFloat(-_halfX, _halfX),
                    rng.NextFloat(0.2f, _top),
                    rng.NextFloat(-_halfZ, _halfZ));
                go.transform.localScale = new Vector3(0.022f, 0.5f + rng.NextFloat(0f, 0.25f), 0.022f);
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                var collider = go.GetComponent<Collider>();
                if (collider != null) Destroy(collider);
                _parts[i] = go.transform;
                _speeds[i] = 8f + rng.NextFloat(0f, 5f);
                _drifts[i] = 0.5f + rng.NextFloat(0f, 0.9f);
            }
        }

        private void Update()
        {
            var delta = Time.deltaTime;
            if (delta <= 0f) return;
            for (var i = 0; i < _drops; i++)
            {
                var part = _parts[i];
                if (part == null) continue;
                var position = part.localPosition;
                position.y -= _speeds[i] * delta;
                position.x += _drifts[i] * delta;
                if (position.y < 0.1f) position.y = _top;
                if (position.x > _halfX) position.x = -_halfX;
                part.localPosition = position;
            }
        }
    }
}
