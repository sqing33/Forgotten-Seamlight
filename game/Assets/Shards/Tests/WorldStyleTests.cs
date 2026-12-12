using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Game.Rendering;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 10.3:赛璐璐着色器、水彩感场景着色器、世界风格档案与按档案换肤(design.md D16;规格 shard-worlds"田园世界")。
    /// </summary>
    public sealed class WorldStyleTests
    {
        private static readonly Color32 Backdrop = new Color32(128, 128, 128, 255);

        // ---- 风格档案与换肤(不需要图形设备) ----

        [UnityTest]
        public IEnumerator SwitchingTheProfile_ReskinsBoundRenderers_AndSwitchingBackRestoresThem()
        {
            yield return TestScenes.LoadMain();
            var rendering = TestScenes.FindBootstrap().Rendering;
            var style = rendering.Style;
            Assert.That(style.Active.Id, Is.EqualTo(WorldStyles.PastoralId), "启动时的风格应该是田园。");

            var enemy = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Renderer>();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Renderer>();
            style.Bind(enemy, StyleSlot.EnemyBody);
            style.Bind(ground, StyleSlot.Ground);

            var pastoralEnemy = enemy.sharedMaterial;
            var pastoralGround = ground.sharedMaterial;
            Assert.That(pastoralEnemy, Is.SameAs(style.GetMaterial(StyleSlot.EnemyBody)));
            Assert.That(pastoralEnemy.shader.name, Is.EqualTo(ShardsShaders.CelName));
            Assert.That(pastoralGround.shader.name, Is.EqualTo(ShardsShaders.WatercolorName));

            // 立方体是硬边网格:绑定到带描边的槽时换成了带平滑法线的副本。
            Assert.That(OutlineMeshes.HasSmoothNormals(enemy.GetComponent<MeshFilter>().sharedMesh), Is.True);

            var telegraph = rendering.Readability.Ground(ReadabilityRole.HostileDanger);
            var changes = new List<string>();
            style.Changed += profile => changes.Add(profile.Id);

            var neon = RenderProbe.CreateThrowawayProfile();
            style.SetProfile(neon);

            Assert.That(style.Active, Is.SameAs(neon));
            Assert.That(changes, Is.EqualTo(new[] { "test-neon" }));
            Assert.That(enemy.sharedMaterial, Is.Not.SameAs(pastoralEnemy), "换世界后敌人应该换材质。");
            Assert.That(enemy.sharedMaterial, Is.SameAs(style.GetMaterial(StyleSlot.EnemyBody)));
            Assert.That((Color32)enemy.sharedMaterial.GetColor("_BaseColor"), Is.EqualTo(new Color32(40, 230, 90, 255)));
            Assert.That((Color32)ground.sharedMaterial.GetColor("_BaseColor"), Is.EqualTo(new Color32(150, 70, 190, 255)));

            // 环境设置跟着档案走。
            Assert.That(style.Sun, Is.Not.Null);
            Assert.That(style.Sun.transform.rotation.eulerAngles.y, Is.EqualTo(120f).Within(0.01f));
            Assert.That(RenderSettings.skybox, Is.Not.Null);
            Assert.That(RenderSettings.skybox.shader.name, Is.EqualTo(ShardsShaders.WatercolorSkyName));
            Assert.That(RenderSettings.sun, Is.SameAs(style.Sun));

            // 可读性材质不属于风格档案:换世界前后是同一个对象。
            Assert.That(rendering.Readability.Ground(ReadabilityRole.HostileDanger), Is.SameAs(telegraph));

            var pastoral = WorldStyles.CreatePastoral();
            style.SetProfile(pastoral);
            Assert.That(enemy.sharedMaterial.shader.name, Is.EqualTo(ShardsShaders.CelName));
            Assert.That((Color32)enemy.sharedMaterial.GetColor("_BaseColor"), Is.EqualTo((Color32)pastoralEnemy.GetColor("_BaseColor")));
            Assert.That(changes, Is.EqualTo(new[] { "test-neon", WorldStyles.PastoralId }));

            Object.Destroy(enemy.gameObject);
            Object.Destroy(ground.gameObject);
        }

        [UnityTest]
        public IEnumerator DestroyedRenderers_AreDroppedFromTheBindings()
        {
            yield return TestScenes.LoadMain();
            var style = TestScenes.FindBootstrap().Rendering.Style;

            var kept = GameObject.CreatePrimitive(PrimitiveType.Sphere).GetComponent<Renderer>();
            var gone = GameObject.CreatePrimitive(PrimitiveType.Sphere).GetComponent<Renderer>();
            style.Bind(kept, StyleSlot.EnemyBody);
            style.Bind(gone, StyleSlot.EnemyBody);
            Object.Destroy(gone.gameObject);
            yield return null;

            Assert.DoesNotThrow(() => style.SetProfile(RenderProbe.CreateThrowawayProfile()));
            Assert.That((Color32)kept.sharedMaterial.GetColor("_BaseColor"), Is.EqualTo(new Color32(40, 230, 90, 255)));
            Object.Destroy(kept.gameObject);
        }

        [UnityTest]
        public IEnumerator SlotMissingFromAProfile_FallsBackWithAWarning()
        {
            yield return TestScenes.LoadMain();
            var style = TestScenes.FindBootstrap().Rendering.Style;
            style.SetProfile(RenderProbe.CreateThrowawayProfile(), applyEnvironment: false);

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("没有材质槽 Cloth"));
            var material = style.GetMaterial(StyleSlot.Cloth);
            Assert.That(material, Is.Not.Null);
            Assert.That(material.shader.name, Is.EqualTo(ShardsShaders.WatercolorName));
        }

        // ---- 赛璐璐着色器(需要图形设备) ----

        [UnityTest]
        public IEnumerator Cel_ShowsDiscreteTones_ABlueVioletShadow_ADarkBrownOutline_AndReceivesShadows()
        {
            RenderProbe.RequireGraphics();
            yield return TestScenes.LoadMain();
            var bootstrap = TestScenes.FindBootstrap();
            var style = bootstrap.Rendering.Style;
            var camera = bootstrap.MainCamera;

            // 一个只为测试换了底色的田园档案:三阶、不带纸纹,颜色好统计。
            var body = new CelRecipe { BaseColor = new Color32(230, 170, 120, 255), ToneSteps = 3, StepSoftness = 0.002f, PaperGrain = 0f, VertexColorAmount = 0f };
            var environment = new WorldStyleEnvironment { SunEuler = new Vector3(20f, 65f, 0f), SunColor = Color.white, SunIntensity = 1f };
            style.SetProfile(new WorldStyleProfile("test-cel", new Dictionary<StyleSlot, StyleMaterialRecipe> { [StyleSlot.CharacterBody] = body }, environment));

            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(sphere.GetComponent<Collider>());
            sphere.transform.position = Vector3.zero;
            sphere.transform.localScale = Vector3.one * 3f;
            style.Bind(sphere.GetComponent<Renderer>(), StyleSlot.CharacterBody);
            FrameOrthographic(camera, 2.2f);

            RenderProbe.Frame frame = null;
            yield return RenderProbe.Capture(camera, captured => frame = captured);

            Color32 outline = body.OutlineColor;
            var tones = MajorTones(frame, outline, 0.04f, out var bodyPixels, out var covered);
            Assert.That(bodyPixels, Is.GreaterThan(100000), "球应该占画面的一大块。");
            Assert.That(tones.Count, Is.EqualTo(3), $"三阶色阶应该正好有三种大面积的颜色,实际:{string.Join(", ", tones.ConvertAll(RenderProbe.Describe))}");
            Assert.That(covered, Is.GreaterThan(0.93f), "三种色阶之外的过渡像素应该很少(色阶之间是硬台阶,不是渐变)。");

            tones.Sort((a, b) => RenderProbe.Luminance(a).CompareTo(RenderProbe.Luminance(b)));
            var shadow = tones[0];
            var lit = tones[2];
            Assert.That(RenderProbe.Near(lit, body.BaseColor, 6), Is.True, $"亮部应该是底色,实际 {RenderProbe.Describe(lit)}");
            // 偏蓝紫的阴影:相对亮部,蓝通道保留得最多,绿通道压得最低。
            var red = shadow.r / (float)lit.r;
            var green = shadow.g / (float)lit.g;
            var blue = shadow.b / (float)lit.b;
            Assert.That(blue, Is.GreaterThan(red).And.GreaterThan(green), $"阴影 {RenderProbe.Describe(shadow)} 应该偏蓝");
            Assert.That(red, Is.GreaterThan(green), $"阴影 {RenderProbe.Describe(shadow)} 应该偏紫(红多于绿)");

            // 深棕描边:从左往右扫过球心那一行,背景之后先遇到描边色,再遇到球的颜色。
            Assert.That(outline.r, Is.GreaterThan(outline.g).And.GreaterThan(outline.b), "描边色应该是棕色。");
            Assert.That(RenderProbe.Luminance(outline), Is.LessThan(0.05f), "描边色应该是深色。");
            var row = RenderProbe.Height / 2;
            var outlineRun = 0;
            var x = 0;
            while (x < RenderProbe.Width && RenderProbe.Near(frame.At(x, row), Backdrop, 2))
            {
                x++;
            }

            while (x < RenderProbe.Width && !IsTone(frame.At(x, row), tones))
            {
                if (RenderProbe.Near(frame.At(x, row), outline, 8))
                {
                    outlineRun++;
                }

                x++;
            }

            Assert.That(outlineRun, Is.InRange(1, 6), "轮廓处应该有一条细的深棕描边。");

            // 两阶:换一份档案,同一个球只剩两种颜色。
            var twoStep = new CelRecipe { BaseColor = body.BaseColor, ToneSteps = 2, StepSoftness = 0.002f, PaperGrain = 0f, VertexColorAmount = 0f };
            style.SetProfile(new WorldStyleProfile("test-cel-2", new Dictionary<StyleSlot, StyleMaterialRecipe> { [StyleSlot.CharacterBody] = twoStep }, environment));
            yield return RenderProbe.Capture(camera, captured => frame = captured);
            var twoTones = MajorTones(frame, outline, 0.04f, out _, out _);
            Assert.That(twoTones.Count, Is.EqualTo(2), "两阶色阶应该正好有两种大面积的颜色。");

            // 接收阴影:在主光和球之间放一块只投影的挡板,亮部消失。
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(blocker.GetComponent<Collider>());
            blocker.transform.rotation = style.Sun.transform.rotation;
            blocker.transform.position = -style.Sun.transform.forward * 6f;
            blocker.transform.localScale = new Vector3(8f, 8f, 0.2f);
            blocker.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            yield return RenderProbe.Capture(camera, captured => frame = captured);
            var litPixels = frame.Count(pixel => RenderProbe.Near(pixel, lit, 3));
            Assert.That(litPixels, Is.LessThan(bodyPixels / 100), "被挡住主光之后,球上不应该还有亮部。");

            Object.Destroy(blocker);
            Object.Destroy(sphere);
        }

        [UnityTest]
        public IEnumerator Cel_OutlineFollowsASkinnedHardEdgedMesh()
        {
            RenderProbe.RequireGraphics();
            yield return TestScenes.LoadMain();
            var bootstrap = TestScenes.FindBootstrap();
            var style = bootstrap.Rendering.Style;
            var camera = bootstrap.MainCamera;

            var body = new CelRecipe { BaseColor = new Color32(120, 200, 230, 255), ToneSteps = 2, PaperGrain = 0f, VertexColorAmount = 0f, ReceiveShadows = false };
            var environment = new WorldStyleEnvironment { SunEuler = new Vector3(30f, 20f, 0f), SunColor = Color.white, SunIntensity = 1f };
            style.SetProfile(new WorldStyleProfile("test-skinned", new Dictionary<StyleSlot, StyleMaterialRecipe> { [StyleSlot.CharacterBody] = body }, environment));

            // 一根方柱,两根骨骼:下半段跟根骨骼,上半段跟第二根骨骼;把第二根骨骼掰弯。
            var root = new GameObject("Skinned Column");
            root.transform.position = new Vector3(0f, -1.5f, 0f);
            var lower = new GameObject("Lower").transform;
            lower.SetParent(root.transform, false);
            var upper = new GameObject("Upper").transform;
            upper.SetParent(lower, false);
            upper.localPosition = new Vector3(0f, 1.5f, 0f);

            var mesh = BuildColumn(0.5f, 3f, 1.5f);
            mesh.bindposes = new[]
            {
                lower.worldToLocalMatrix * root.transform.localToWorldMatrix,
                upper.worldToLocalMatrix * root.transform.localToWorldMatrix,
            };
            OutlineMeshes.BakeSmoothNormals(mesh);

            var skinned = root.AddComponent<SkinnedMeshRenderer>();
            skinned.sharedMesh = mesh;
            skinned.bones = new[] { lower, upper };
            skinned.rootBone = lower;
            skinned.localBounds = new Bounds(new Vector3(0f, 1.5f, 0f), new Vector3(6f, 6f, 6f));
            style.Bind(skinned, StyleSlot.CharacterBody);

            upper.localRotation = Quaternion.Euler(0f, 0f, -55f);
            FrameOrthographic(camera, 2.4f);

            RenderProbe.Frame frame = null;
            yield return RenderProbe.Capture(camera, captured => frame = captured);

            Color32 outline = body.OutlineColor;
            var rowsWithBody = 0;
            var rowsOutlinedLeft = 0;
            var rowsOutlinedRight = 0;
            var rightmost = 0;
            for (var y = 0; y < RenderProbe.Height; y += 2)
            {
                var first = -1;
                var last = -1;
                for (var x = 0; x < RenderProbe.Width; x++)
                {
                    if (!RenderProbe.Near(frame.At(x, y), Backdrop, 2))
                    {
                        if (first < 0)
                        {
                            first = x;
                        }

                        last = x;
                    }
                }

                if (first < 0 || last - first < 12)
                {
                    continue;
                }

                rowsWithBody++;
                rightmost = Mathf.Max(rightmost, last);
                if (HasOutlineWithin(frame, first, y, 1, outline))
                {
                    rowsOutlinedLeft++;
                }

                if (HasOutlineWithin(frame, last, y, -1, outline))
                {
                    rowsOutlinedRight++;
                }
            }

            Assert.That(rowsWithBody, Is.GreaterThan(200), "方柱应该在画面里。");
            // 没掰弯时方柱的右缘在画面中线右侧 0.25 米处;掰弯后上半段伸到右边一米多。
            var bentAtLeast = frame.PixelOf(new Vector3(1.05f, 0f, 0f)).x;
            Assert.That(rightmost, Is.GreaterThan(bentAtLeast), "上半段应该跟着骨骼弯过去(蒙皮生效)。");
            Assert.That(rowsOutlinedLeft / (float)rowsWithBody, Is.GreaterThan(0.95f), "弯折之后左侧轮廓仍然应该处处有描边。");
            Assert.That(rowsOutlinedRight / (float)rowsWithBody, Is.GreaterThan(0.95f), "弯折之后右侧轮廓仍然应该处处有描边。");

            Object.Destroy(root);
            Object.Destroy(mesh);
        }

        // ---- 水彩感场景着色器(需要图形设备) ----

        [UnityTest]
        public IEnumerator Watercolor_PaintsAnUnwrappedSurfaceWithWashes_AndABlueTintedShadow()
        {
            RenderProbe.RequireGraphics();
            yield return TestScenes.LoadMain();
            var bootstrap = TestScenes.FindBootstrap();
            var style = bootstrap.Rendering.Style;
            var camera = bootstrap.MainCamera;
            style.SetProfile(WorldStyles.CreatePastoral());

            // 一张没有 UV 的大方片当地面。
            var ground = new GameObject("Ground");
            var mesh = new Mesh();
            mesh.SetVertices(new[] { new Vector3(-30f, 0f, -30f), new Vector3(-30f, 0f, 30f), new Vector3(30f, 0f, 30f), new Vector3(30f, 0f, -30f) });
            mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            ground.AddComponent<MeshFilter>().sharedMesh = mesh;
            style.Bind(ground.AddComponent<MeshRenderer>(), StyleSlot.Ground);

            // 一根柱子在地面上投下影子。
            var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(post.GetComponent<Collider>());
            post.transform.position = new Vector3(0f, 2f, 0f);
            post.transform.localScale = new Vector3(3f, 4f, 3f);
            style.Bind(post.GetComponent<Renderer>(), StyleSlot.Wall);

            camera.orthographic = true;
            camera.orthographicSize = 9f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 100f;
            camera.transform.position = new Vector3(0f, 40f, 0f);
            camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            style.ConfigureCamera(camera);

            RenderProbe.Frame frame = null;
            yield return RenderProbe.Capture(camera, captured => frame = captured);

            // 受光的草地:取远离柱子和影子的一块,按 40 像素见方的小块求平均亮度。
            // 小块之间的亮度有起伏,说明没有 UV 的表面上也画出了大块的颜料浓淡(而不只是逐像素的纸纹)。
            var blockMeans = new List<double>();
            for (var blockY = 60; blockY < 300; blockY += 40)
            {
                for (var blockX = 100; blockX < 700; blockX += 40)
                {
                    double blockSum = 0;
                    for (var y = blockY; y < blockY + 40; y += 2)
                    {
                        for (var x = blockX; x < blockX + 40; x += 2)
                        {
                            blockSum += RenderProbe.Luminance(frame.At(x, y));
                        }
                    }

                    blockMeans.Add(blockSum / 400.0);
                }
            }

            double sum = 0;
            double sumSquares = 0;
            foreach (var blockMean in blockMeans)
            {
                sum += blockMean;
                sumSquares += blockMean * blockMean;
            }

            var mean = sum / blockMeans.Count;
            var deviation = System.Math.Sqrt(sumSquares / blockMeans.Count - mean * mean);
            Assert.That(mean, Is.InRange(0.3, 0.8), "受光的草地应该是明亮的。");
            Assert.That(deviation, Is.GreaterThan(0.008), "没有 UV 的表面上也应该有大块的颜料浓淡起伏。");

            // 影子:主光从 (50°, -40°) 照下来,影子落在柱子的 +X -Z 一侧。影子里的草地更暗、更偏蓝。
            var sunDirection = style.Sun.transform.forward;
            var shadowPoint = new Vector3(0f, 0f, 0f) + new Vector3(sunDirection.x, 0f, sunDirection.z).normalized * 3.2f;
            var litPoint = -new Vector3(sunDirection.x, 0f, sunDirection.z).normalized * 6f;
            var shadowColor = Average(frame, frame.PixelOf(shadowPoint), 6);
            var litColor = Average(frame, frame.PixelOf(litPoint), 6);
            Assert.That(shadowColor.grayscale, Is.LessThan(litColor.grayscale * 0.85f), "柱子应该在地面上投下影子。");
            Assert.That(shadowColor.b / shadowColor.g, Is.GreaterThan(litColor.b / litColor.g * 1.15f), "影子应该比受光处偏蓝。");

            Object.Destroy(ground);
            Object.Destroy(post);
            Object.Destroy(mesh);
        }

        // ---- 工具 ----

        private static void FrameOrthographic(Camera camera, float size)
        {
            camera.orthographic = true;
            camera.orthographicSize = size;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 100f;
            camera.transform.position = new Vector3(0f, 0f, -20f);
            camera.transform.rotation = Quaternion.identity;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Backdrop;
        }

        /// <summary>统计画面里(背景与描边之外)占比超过 <paramref name="minimumShare"/> 的颜色。</summary>
        private static List<Color32> MajorTones(RenderProbe.Frame frame, Color32 outline, float minimumShare, out int bodyPixels, out float covered)
        {
            var histogram = new Dictionary<int, int>();
            bodyPixels = 0;
            foreach (var pixel in frame.Pixels)
            {
                if (RenderProbe.Near(pixel, Backdrop, 2) || RenderProbe.Near(pixel, outline, 8))
                {
                    continue;
                }

                bodyPixels++;
                var key = (pixel.r << 16) | (pixel.g << 8) | pixel.b;
                histogram.TryGetValue(key, out var count);
                histogram[key] = count + 1;
            }

            var tones = new List<Color32>();
            var inTones = 0;
            foreach (var pair in histogram)
            {
                if (pair.Value > bodyPixels * minimumShare)
                {
                    tones.Add(new Color32((byte)(pair.Key >> 16), (byte)((pair.Key >> 8) & 0xFF), (byte)(pair.Key & 0xFF), 255));
                    inTones += pair.Value;
                }
            }

            covered = bodyPixels > 0 ? inTones / (float)bodyPixels : 0f;
            return tones;
        }

        private static bool IsTone(Color32 pixel, List<Color32> tones)
        {
            foreach (var tone in tones)
            {
                if (RenderProbe.Near(pixel, tone, 1))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasOutlineWithin(RenderProbe.Frame frame, int x, int y, int step, Color32 outline)
        {
            for (var i = 0; i < 4; i++)
            {
                if (RenderProbe.Near(frame.At(x + i * step, y), outline, 10))
                {
                    return true;
                }
            }

            return false;
        }

        private static Color Average(RenderProbe.Frame frame, Vector2Int center, int radius)
        {
            var sum = Vector3.zero;
            var count = 0;
            for (var dy = -radius; dy <= radius; dy++)
            {
                for (var dx = -radius; dx <= radius; dx++)
                {
                    var linear = ((Color)frame.At(center.x + dx, center.y + dy)).linear;
                    sum += new Vector3(linear.r, linear.g, linear.b);
                    count++;
                }
            }

            sum /= count;
            return new Color(sum.x, sum.y, sum.z, 1f);
        }

        /// <summary>方柱:底面中心在原点,硬边(每个面有自己的顶点),<paramref name="split"/> 高度以上的顶点跟第二根骨骼。</summary>
        private static Mesh BuildColumn(float width, float height, float split)
        {
            const int segments = 6;
            var half = width * 0.5f;
            var corners = new[] { new Vector3(-half, 0f, -half), new Vector3(half, 0f, -half), new Vector3(half, 0f, half), new Vector3(-half, 0f, half) };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var weights = new List<BoneWeight>();
            var triangles = new List<int>();

            void AddVertex(Vector3 position, Vector3 normal)
            {
                vertices.Add(position);
                normals.Add(normal);
                weights.Add(new BoneWeight { boneIndex0 = position.y > split + 1e-4f ? 1 : 0, weight0 = 1f });
            }

            for (var side = 0; side < 4; side++)
            {
                var a = corners[side];
                var b = corners[(side + 1) % 4];
                var normal = Vector3.Cross(Vector3.up, b - a).normalized;
                for (var segment = 0; segment < segments; segment++)
                {
                    var y0 = height * segment / segments;
                    var y1 = height * (segment + 1) / segments;
                    var start = vertices.Count;
                    AddVertex(a + Vector3.up * y0, normal);
                    AddVertex(b + Vector3.up * y0, normal);
                    AddVertex(b + Vector3.up * y1, normal);
                    AddVertex(a + Vector3.up * y1, normal);
                    triangles.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
                }
            }

            var capStart = vertices.Count;
            foreach (var corner in corners)
            {
                AddVertex(corner + Vector3.up * height, Vector3.up);
            }

            triangles.AddRange(new[] { capStart, capStart + 2, capStart + 1, capStart, capStart + 3, capStart + 2 });
            capStart = vertices.Count;
            foreach (var corner in corners)
            {
                AddVertex(corner, Vector3.down);
            }

            triangles.AddRange(new[] { capStart, capStart + 1, capStart + 2, capStart, capStart + 2, capStart + 3 });

            var mesh = new Mesh { name = "Test Column" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.boneWeights = weights.ToArray();
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
