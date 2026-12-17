using System;
using System.Collections.Generic;
using Shards.Core.Randomness;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 浮世绘世界的木版布景:把房间几何按靛蓝、朱红、赭石平涂重新染色(只换这个房间的材质副本),
    /// 场地外摆层叠浪形的远景浪脊、一轮朱红日轮,滩面撒退潮泡沫。
    /// 天空用同一份水彩天空着色器换浮世绘配色;全部材质与网格归它所有,Dispose 时还原并销毁,
    /// 不改动任何共享渲染资源。
    /// </summary>
    internal sealed class UkiyoScenery : IDisposable
    {
        // 木版套色:纸白、赭石沙、靛蓝墙、礁石青、栈木褐、浪三层靛、泡沫白、朱红。
        private static readonly Color Paper = new Color32(240, 233, 210, 255);
        private static readonly Color SandOchre = new Color32(224, 202, 160, 255);
        private static readonly Color SandWash = new Color32(186, 166, 130, 255);
        private static readonly Color IndigoDeep = new Color32(28, 46, 86, 255);
        private static readonly Color IndigoWall = new Color32(43, 66, 112, 255);
        private static readonly Color ReefSlate = new Color32(74, 86, 98, 255);
        private static readonly Color ReefWash = new Color32(46, 56, 68, 255);
        private static readonly Color PierWood = new Color32(172, 114, 76, 255);
        private static readonly Color PierWash = new Color32(126, 80, 52, 255);
        private static readonly Color WaveDeep = new Color32(30, 56, 104, 255);
        private static readonly Color WaveMid = new Color32(58, 94, 146, 255);
        private static readonly Color WavePale = new Color32(126, 158, 196, 255);
        private static readonly Color Foam = new Color32(238, 242, 236, 255);
        private static readonly Color Vermilion = new Color32(206, 74, 52, 255);

        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly Material _oldSky = RenderSettings.skybox;
        private Material _sky;
        private readonly GameObject _root = new GameObject("Ukiyo Landscape");
        private readonly Transform _pastoral;

        public UkiyoScenery(Room room, Texture grain, ulong seed)
        {
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.center - Vector3.up * room.Bounds.extents.y;
            var scenery = room.Root.Find(RoomBuilder.SceneryName);
            if (scenery != null && scenery.gameObject.activeSelf)
            {
                _pastoral = scenery;
                _pastoral.gameObject.SetActive(false);
            }

            try
            {
                Material Wash(string name, Color pigment, Color wash)
                {
                    var recipe = new WatercolorRecipe
                    {
                        BaseColor = pigment, WashColor = wash, PaperColor = Paper, PaperGrain = 0.12f,
                        PaperShow = 0.05f, ShadowTint = new Color(0.72f, 0.76f, 0.82f), DistanceWash = 0f,
                    };
                    var material = recipe.CreateMaterial(grain);
                    material.name = name;
                    _owned.Add(material);
                    return material;
                }

                var sand = Wash("Ukiyo Sand", SandOchre, SandWash);
                var outer = Wash("Ukiyo Outer Wall", IndigoDeep, IndigoDeep);
                var wall = Wash("Ukiyo Wall", IndigoWall, IndigoDeep);
                var reef = Wash("Ukiyo Reef", ReefSlate, ReefWash);
                var pier = Wash("Ukiyo Pier", PierWood, PierWash);
                Replace(room, RoomBuilder.GroundName, sand);
                Replace(room, RoomBuilder.PerimeterName, outer);
                Replace(room, RoomBuilder.WallsName, wall);
                Replace(room, RoomBuilder.CoverName, reef);
                Replace(room, RoomBuilder.PlatformsName, pier);
                Replace(room, RoomBuilder.RampsName, pier);

                var deep = Wash("Ukiyo Wave Deep", WaveDeep, WaveDeep);
                var mid = Wash("Ukiyo Wave Mid", WaveMid, WaveMid);
                var pale = Wash("Ukiyo Wave Pale", WavePale, WavePale);
                var foam = Wash("Ukiyo Foam", Foam, Foam);
                var seal = Wash("Ukiyo Vermilion", Vermilion, Vermilion);
                BuildBackdrop(room, deep, mid, pale, foam, seal, seed);

                var gateExit = Wash("Ukiyo Gate Indigo", IndigoWall, IndigoDeep);
                BuildDoors(room, seal, gateExit, pale);

                _sky = new Material(Shards.Game.Rendering.ShardsShaders.WatercolorSky) { name = "Ukiyo Sky" };
                _owned.Add(_sky);
                _sky.SetTexture("_PaperNoise", grain);
                _sky.SetColor("_ZenithColor", IndigoDeep);
                _sky.SetColor("_HorizonColor", Paper);
                _sky.SetColor("_GroundColor", SandWash);
                _sky.SetColor("_CloudColor", Paper);
                _sky.SetColor("_CloudShadeColor", WavePale);
                RenderSettings.skybox = _sky;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void Replace(Room room, string group, Material material)
        {
            var node = room.Root.Find(group);
            if (node == null) return;
            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>())
            {
                _originals.Add(renderer, renderer.sharedMaterial);
                renderer.sharedMaterial = material;
            }
        }

        /// <summary>场地外的层叠浪脊、朱红日轮与滩面泡沫;坐标相对房间地面中心。</summary>
        private void BuildBackdrop(Room room, Material deep, Material mid, Material pale, Material foam, Material seal, ulong seed)
        {
            var half = room.Bounds.extents;
            var random = new Rng(unchecked(seed + 7919));

            // 北面三道浪脊:近深远淡,顶边随正弦起伏,像套印的浪形。
            AddBand("Ridge North Deep", 2 * half.x + 34f, 4.6f, 0.0f, new Vector3(0f, 0f, half.z + 5.5f), deep);
            AddBand("Ridge North Mid", 2 * half.x + 40f, 7.0f, 0.37f, new Vector3(0f, 0f, half.z + 11f), mid);
            AddBand("Ridge North Pale", 2 * half.x + 46f, 9.6f, 0.71f, new Vector3(0f, 0f, half.z + 17.5f), pale);
            AddCrestFoam("Ridge Foam", 2 * half.x + 34f, 4.6f, 0.0f, new Vector3(0f, 0f, half.z + 5.2f), foam);

            // 东西两面各两道,收住侧方的视线。
            AddBand("Ridge East Mid", 2 * half.z + 30f, 5.2f, 0.21f, new Vector3(half.x + 6f, 0f, 0f), mid, 90f);
            AddBand("Ridge East Pale", 2 * half.z + 36f, 7.8f, 0.63f, new Vector3(half.x + 12f, 0f, 0f), pale, 90f);
            AddBand("Ridge West Mid", 2 * half.z + 30f, 5.2f, 0.44f, new Vector3(-half.x - 6f, 0f, 0f), mid, 90f);
            AddBand("Ridge West Pale", 2 * half.z + 36f, 7.8f, 0.86f, new Vector3(-half.x - 12f, 0f, 0f), pale, 90f);

            // 朱红日轮:西北高空,木版画的标志性色块。
            AddSun("Vermilion Sun", 4.4f, new Vector3(-half.x - 9f, 12.5f, half.z + 15f), seal);

            // 滩面退潮泡沫:沿围墙内侧撒一圈白纸色圆斑,提示浪扫过的痕迹。
            var discs = new List<Vector3>();
            var indices = new List<int>();
            // 退潮泡沫沿周长分布：房间水平放大后按周长比例补足数量，密度不下降。
            var foamCount = Mathf.Max(14, RoomScaleDensity.PerimeterCount(14, room.ScaleFactor));
            for (var i = 0; i < foamCount; i++)
            {
                var edge = random.NextInt(4);
                var along = random.NextFloat() - 0.5f;
                var inset = 0.9f + random.NextFloat() * 1.8f;
                var center = edge switch
                {
                    0 => new Vector3(along * 2 * half.x, 0.02f, half.z - inset),
                    1 => new Vector3(along * 2 * half.x, 0.02f, -half.z + inset),
                    2 => new Vector3(half.x - inset, 0.02f, along * 2 * half.z),
                    _ => new Vector3(-half.x + inset, 0.02f, along * 2 * half.z),
                };
                var radius = 0.35f + random.NextFloat() * 0.5f;
                AddDisc(discs, indices, center, radius);
            }

            AddMesh("Tide Foam", discs, indices, foam);
        }

        private void AddBand(string name, float width, float height, float phase, Vector3 position, Material paint, float yaw = 0f)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var segments = 30;
            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var x = (t - 0.5f) * width;
                var wave = 0.72f + 0.28f * Mathf.Sin(t * Mathf.PI * 6f + phase * Mathf.PI * 2f);
                var top = height * wave;
                // 双面:正面朝场地,背面给侧向镜头。
                vertices.Add(new Vector3(x, 0f, 0f));
                vertices.Add(new Vector3(x, top, 0f));
                vertices.Add(new Vector3(x, 0f, 0.06f));
                vertices.Add(new Vector3(x, top, 0.06f));
            }

            for (var i = 0; i < segments; i++)
            {
                var a = i * 4;
                // 正面两个三角
                indices.Add(a); indices.Add(a + 1); indices.Add(a + 5);
                indices.Add(a); indices.Add(a + 5); indices.Add(a + 4);
                // 背面两个三角
                indices.Add(a + 2); indices.Add(a + 6); indices.Add(a + 7);
                indices.Add(a + 2); indices.Add(a + 7); indices.Add(a + 3);
            }

            var mesh = BuildMesh(name, vertices, indices);
            AddMeshObject(name, mesh, position, yaw, paint);
        }

        private void AddCrestFoam(string name, float width, float height, float phase, Vector3 position, Material paint)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var segments = 30;
            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var x = (t - 0.5f) * width;
                var wave = 0.72f + 0.28f * Mathf.Sin(t * Mathf.PI * 6f + phase * Mathf.PI * 2f);
                var crest = height * wave;
                vertices.Add(new Vector3(x, crest - 0.1f, 0f));
                vertices.Add(new Vector3(x, crest + 0.34f, 0f));
            }

            for (var i = 0; i < segments; i++)
            {
                var a = i * 2;
                indices.Add(a); indices.Add(a + 1); indices.Add(a + 3);
                indices.Add(a); indices.Add(a + 3); indices.Add(a + 2);
            }

            var mesh = BuildMesh(name, vertices, indices);
            AddMeshObject(name, mesh, position, 0f, paint);
        }

        private void AddSun(string name, float radius, Vector3 position, Material paint)
        {
            // 双面:前后各一套顶点(沿法线错开 5 厘米)。共用顶点会让 RecalculateNormals
            // 把两面法线相消归零,日轮在光照下就是一枚黑洞。
            const int segments = 26;
            var vertices = new List<Vector3> { Vector3.zero, new Vector3(0f, 0f, -0.05f) };
            for (var i = 0; i <= segments; i++)
            {
                var angle = i / (float)segments * Mathf.PI * 2f;
                vertices.Add(new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f));
            }
            for (var i = 0; i <= segments; i++)
            {
                var angle = i / (float)segments * Mathf.PI * 2f;
                vertices.Add(new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, -0.05f));
            }
            var front = 2;
            var back = 2 + segments + 1;
            var indices = new List<int>();
            for (var i = 0; i < segments; i++)
            {
                indices.Add(0); indices.Add(front + i); indices.Add(front + i + 1);
                indices.Add(1); indices.Add(back + i + 1); indices.Add(back + i);
            }

            var mesh = BuildMesh(name, vertices, indices);
            AddMeshObject(name, mesh, position, 180f, paint);
        }

        private static void AddDisc(List<Vector3> vertices, List<int> indices, Vector3 center, float radius)
        {
            const int segments = 9;
            var start = vertices.Count;
            vertices.Add(center);
            for (var i = 0; i <= segments; i++)
            {
                var angle = i / (float)segments * Mathf.PI * 2f;
                vertices.Add(center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }

            for (var i = 1; i <= segments; i++)
            {
                indices.Add(start);
                indices.Add(start + i);
                indices.Add(start + i + 1);
            }
        }

        private static Mesh BuildMesh(string name, List<Vector3> vertices, List<int> indices)
        {
            var mesh = new Mesh { name = name, vertices = vertices.ToArray(), triangles = indices.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void AddMeshObject(string name, Mesh mesh, Vector3 position, float yaw, Material paint)
        {
            _owned.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterial = paint;
        }

        private void AddMesh(string name, List<Vector3> vertices, List<int> indices, Material paint)
        {
            var mesh = BuildMesh(name, vertices, indices);
            AddMeshObject(name, mesh, Vector3.zero, 0f, paint);
        }

        /// <summary>门表现:RoomBuilder 只为田园世界摆门布景,浮世绘房间只有门位 socket;
        /// 这里补鸟居式门标——入口朱红、出口靛蓝,地上再压一条门槛,出入口一眼可辨。
        /// 门标不挂碰撞体:不挡走路,也不挡浪的遮挡射线。</summary>
        private void BuildDoors(Room room, Material entryPaint, Material exitPaint, Material thresholdPaint)
        {
            foreach (var door in room.Doors)
            {
                var paint = door.Role == RoomDoorRole.Entry ? entryPaint : exitPaint;
                var inward = door.Inward;
                inward.y = 0f;
                inward.Normalize();
                var across = new Vector3(-inward.z, 0f, inward.x);
                var yaw = Mathf.Atan2(inward.x, inward.z);
                var basePos = door.Position + inward * 0.4f;

                AddBox("Gate Post L", basePos - across * 1.5f + Vector3.up * 1.6f, new Vector3(0.3f, 3.2f, 0.3f), yaw, paint);
                AddBox("Gate Post R", basePos + across * 1.5f + Vector3.up * 1.6f, new Vector3(0.3f, 3.2f, 0.3f), yaw, paint);
                AddBox("Gate Lintel", basePos + Vector3.up * 3.35f, new Vector3(3.8f, 0.34f, 0.42f), yaw, paint);
                AddBox("Gate Beam", basePos + Vector3.up * 2.7f, new Vector3(3.1f, 0.24f, 0.36f), yaw, paint);
                AddBox("Gate Threshold", door.Position + Vector3.up * 0.03f, new Vector3(3f, 0.06f, 0.7f), yaw, thresholdPaint);
            }
        }

        private void AddBox(string name, Vector3 position, Vector3 size, float yaw, Material paint)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(_root.transform, false);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = size;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                RoomObjects.Destroy(collider);
            }
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterial = paint;
        }

        public void Dispose()
        {
            if (RenderSettings.skybox == _sky) RenderSettings.skybox = _oldSky;
            foreach (var pair in _originals)
                if (pair.Key != null) pair.Key.sharedMaterial = pair.Value;
            if (_pastoral != null) _pastoral.gameObject.SetActive(true);
            if (_root != null) _root.SetActive(false);
            RoomObjects.Destroy(_root);
            foreach (var asset in _owned) RoomObjects.Destroy(asset);
            _originals.Clear();
            _owned.Clear();
        }
    }
}
