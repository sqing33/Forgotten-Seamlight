using System;
using System.Collections.Generic;
using Shards.Game.Rendering;
using Shards.Game.Rooms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Shards.Game.Comic
{
    /// <summary>
    /// 美漫世界的场景美术:接管房间几何体的材质(新闻纸地面、墨蓝墙、红掩体、黄台),
    /// 加上漫画版式专属的装饰——场地内圈的粗黑分格线、四角网点柱、场外的大画格背景板、
    /// 地面印渍,再把天空换成印刷纸白与平涂青。只接管房间几何,战斗提示、门和角色不参与染色。
    /// 所有材质与天空归它所有,Dispose 时还原并销毁,离房不留痕迹。
    /// </summary>
    internal sealed class ComicScenery : IDisposable
    {
        private readonly Dictionary<MeshRenderer, Material> _originals = new Dictionary<MeshRenderer, Material>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly Material _oldSky = RenderSettings.skybox;
        private readonly Material _sky;
        private readonly GameObject _root = new GameObject("Comic Landscape");
        private readonly Camera _camera;
        private readonly CameraClearFlags _oldClearFlags;
        private readonly Color _oldBackground;

        public ComicScenery(Room room, Texture paperNoise, Camera camera = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            _root.transform.SetParent(room.PropRoot, false);
            _root.transform.position = room.Bounds.min;

            try
            {
                // 房间搭建器默认挂田园布景;美漫房间把它藏掉。
                var scenery = room.Root.Find(RoomBuilder.SceneryName);
                if (scenery != null && scenery.gameObject.activeSelf)
                {
                    scenery.gameObject.SetActive(false);
                }

                var ground = ComicStyles.CreateScene("Comic Ground", ComicStyles.Paper, Rgb(196, 190, 178), 0.3f, 0.9f, 0.1f);
                var wall = ComicStyles.CreateScene("Comic Wall", ComicStyles.Blue, Rgb(22, 40, 96), 0.62f, 0.5f, 0.16f);
                var cover = ComicStyles.CreateScene("Comic Cover", ComicStyles.Red, Rgb(122, 30, 24), 0.55f, 0.45f, 0.2f);
                var platform = ComicStyles.CreateScene("Comic Platform", ComicStyles.Yellow, Rgb(178, 138, 34), 0.45f, 0.5f, 0.24f);
                var ink = ComicStyles.CreateScene("Comic Ink", ComicStyles.Ink, Rgb(10, 10, 14), 0f, 0.5f, 0f);
                _owned.Add(ground);
                _owned.Add(wall);
                _owned.Add(cover);
                _owned.Add(platform);
                _owned.Add(ink);

                Replace(room, RoomBuilder.GroundName, ground);
                Replace(room, RoomBuilder.PerimeterName, wall);
                Replace(room, RoomBuilder.WallsName, wall);
                Replace(room, RoomBuilder.CoverName, cover);
                Replace(room, RoomBuilder.PlatformsName, platform);
                Replace(room, RoomBuilder.RampsName, platform);

                Dress(room, ink, platform, wall, ground);

                _sky = new Material(ShardsShaders.WatercolorSky) { name = "Comic Sky" };
                _owned.Add(_sky);
                if (paperNoise != null)
                {
                    _sky.SetTexture("_PaperNoise", paperNoise);
                }

                _sky.SetColor("_ZenithColor", ComicStyles.Paper);
                _sky.SetColor("_HorizonColor", Rgb(236, 238, 232));
                _sky.SetColor("_GroundColor", Rgb(150, 196, 214));
                _sky.SetColor("_CloudColor", Rgb(252, 250, 244));
                _sky.SetColor("_CloudShadeColor", Rgb(214, 208, 194));
                RenderSettings.skybox = _sky;

                // 主相机默认用墨黑纯色清屏,RenderSettings.skybox 根本不会被读到:
                // 本房间存活期间改天穹清屏,离房还原(见 Dispose)。
                if (camera != null)
                {
                    _camera = camera;
                    _oldClearFlags = camera.clearFlags;
                    _oldBackground = camera.backgroundColor;
                    camera.clearFlags = CameraClearFlags.Skybox;
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>分格线、角柱、背景画格与地面印渍。</summary>
        private void Dress(Room room, Material ink, Material platform, Material wall, Material ground)
        {
            var bounds = room.Bounds;
            var size = new Vector2(bounds.extents.x * 2f, bounds.extents.z * 2f);
            var floor = bounds.min.y;

            // 场地内圈一圈粗黑分格线:漫画页边距的"线稿感",从任何档位都读得出场地边界。
            // 分格线与角柱的偏移是房间局部坐标,落位必须加房间中心,否则原点非零时装饰全丢在场外。
            var cx = bounds.center.x;
            var cz = bounds.center.z;
            var trim = 0.55f;
            Strip("Trim South", new Vector3(cx, floor + 0.07f, cz - size.y * 0.5f + trim * 0.5f), new Vector3(size.x - trim, 0.14f, trim), ink);
            Strip("Trim North", new Vector3(cx, floor + 0.07f, cz + size.y * 0.5f - trim * 0.5f), new Vector3(size.x - trim, 0.14f, trim), ink);
            Strip("Trim West", new Vector3(cx - size.x * 0.5f + trim * 0.5f, floor + 0.07f, cz), new Vector3(trim, 0.14f, size.y - trim * 2f), ink);
            Strip("Trim East", new Vector3(cx + size.x * 0.5f - trim * 0.5f, floor + 0.07f, cz), new Vector3(trim, 0.14f, size.y - trim * 2f), ink);

            // 四角网点柱:黄柱黑帽,立在分格线内角。
            var postX = size.x * 0.5f - 1.1f;
            var postZ = size.y * 0.5f - 1.1f;
            foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
            {
                var at = new Vector3(cx + postX * sx, floor, cz + postZ * sz);
                Block("Post", at + Vector3.up * 1.7f, new Vector3(0.85f, 3.4f, 0.85f), platform);
                Block("Post Cap", at + Vector3.up * 3.55f, new Vector3(1.1f, 0.35f, 1.1f), ink);
            }

            var scale = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;

            // 场外大画格背景板:按周长生成（每侧基准 1 块 ×scale，无数量上限），红黄蓝青轮流，
            // 给每个机位一个"印刷世界"的天际线；放大后每块尺寸不变，块数随周长增加以保持密度。
            var panelColors = new[] { ComicStyles.Red, ComicStyles.Yellow, Rgb(240, 120, 190), ComicStyles.Cyan };
            var panelPaints = new Material[panelColors.Length];
            for (var i = 0; i < panelColors.Length; i++)
            {
                panelPaints[i] = ComicStyles.Flat($"Comic Panel {i}", panelColors[i]);
                _owned.Add(panelPaints[i]);
            }

            var sides = new[]
            {
                new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, 1f), new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f),
            };
            var panelsPerSide = Mathf.Max(1, RoomScaleDensity.PerimeterCount(1, scale));
            for (var i = 0; i < sides.Length; i++)
            {
                var outward = sides[i];
                var along = Mathf.Abs(outward.x) > 0.5f ? size.y : size.x;
                var tangent = Mathf.Abs(outward.x) > 0.5f ? new Vector3(0f, 0f, 1f) : new Vector3(1f, 0f, 0f);
                var yaw = Mathf.Atan2(outward.x, outward.z) * Mathf.Rad2Deg + 180f;
                var width = Mathf.Min(along / panelsPerSide * 0.8f, 16f);
                for (var k = 0; k < panelsPerSide; k++)
                {
                    var t = panelsPerSide == 1 ? 0f : (k + 0.5f) / panelsPerSide - 0.5f;
                    var center = bounds.center
                        + new Vector3(outward.x * (size.x * 0.5f + 4.5f), 0f, outward.z * (size.y * 0.5f + 4.5f))
                        + tangent * (t * along);
                    center.y = floor + 4.2f;
                    Panel($"Panel {i}-{k}", center, width, 8f, yaw, panelPaints[(i + k) % panelPaints.Length], ink);
                }
            }

            // 地面印渍:按面积生成（基准 2 块 ×scale²，无数量上限），像印刷错位留下的网点团。
            var blotch = ComicStyles.CreateScene("Comic Blotch", ComicStyles.Paper, Rgb(150, 140, 170), 0.85f, 0.32f, 0f);
            _owned.Add(blotch);
            blotch.SetFloat("_DistanceWash", 0f);
            var blotchCount = Mathf.Max(2, RoomScaleDensity.AreaCount(2, scale));
            var blotchRandom = new System.Random(SeedOf(room.TemplateId));
            for (var m = 0; m < blotchCount; m++)
            {
                Vector3 center;
                if (m == 0)
                {
                    center = bounds.center + new Vector3(-size.x * 0.28f, floor + 0.02f, size.y * 0.24f);
                }
                else if (m == 1)
                {
                    center = bounds.center + new Vector3(size.x * 0.28f, floor + 0.02f, -size.y * 0.24f);
                }
                else
                {
                    var x = Mathf.Lerp(-0.46f, 0.46f, (float)blotchRandom.NextDouble()) * size.x;
                    var z = Mathf.Lerp(-0.46f, 0.46f, (float)blotchRandom.NextDouble()) * size.y;
                    center = bounds.center + new Vector3(x, floor + 0.02f, z);
                }

                Block($"Blotch {m}", center, new Vector3(5.5f, 0.02f, 4.5f), blotch);
            }
        }

        private static int SeedOf(string text)
        {
            unchecked
            {
                var hash = 2166136261;
                if (text != null)
                {
                    for (var i = 0; i < text.Length; i++) hash = (hash ^ text[i]) * 16777619;
                }

                return unchecked((int)hash);
            }
        }

        private void Replace(Room room, string nodeName, Material material)
        {
            var node = room.Root.Find(nodeName);
            if (node == null)
            {
                return;
            }

            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!_originals.ContainsKey(renderer))
                {
                    _originals[renderer] = renderer.sharedMaterial;
                }

                renderer.sharedMaterial = material;
            }
        }

        private GameObject Block(string name, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(_root.transform, false);
            go.transform.position = position;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        private GameObject Strip(string name, Vector3 position, Vector3 scale, Material material) => Block(name, position, scale, material);

        private GameObject Panel(string name, Vector3 center, float width, float height, float yaw, Material face, Material frame)
        {
            var go = Block(name + " Frame", center, new Vector3(width + 0.5f, height + 0.5f, 0.3f), frame);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var faceGo = Block(name, center, new Vector3(width, height, 0.34f), face);
            faceGo.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            return go;
        }

        private static Color Rgb(int r, int g, int b) => new Color32((byte)r, (byte)g, (byte)b, 255);

        public void Dispose()
        {
            foreach (var pair in _originals)
            {
                if (pair.Key != null)
                {
                    pair.Key.sharedMaterial = pair.Value;
                }
            }

            _originals.Clear();
            RenderSettings.skybox = _oldSky;
            if (_camera != null)
            {
                _camera.clearFlags = _oldClearFlags;
                _camera.backgroundColor = _oldBackground;
            }
            foreach (var owned in _owned)
            {
                RoomObjects.Destroy(owned);
            }

            _owned.Clear();
            RoomObjects.Destroy(_root);
        }
    }
}
