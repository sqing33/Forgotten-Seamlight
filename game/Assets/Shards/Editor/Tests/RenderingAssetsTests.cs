using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Editor.Import;
using Shards.Game.Rendering;
using Shards.Game.Rendering.Capture;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Editor.Tests
{
    /// <summary>
    /// 渲染基础的 EditMode 检查(任务 9.1、10.3;design.md D16):着色器资源、全局色表、田园风格档案的数据、
    /// 描边用的平滑法线,以及导入的测试角色模型。真正渲染出来的效果由 PlayMode 的渲染测试检查。
    /// </summary>
    public sealed class RenderingAssetsTests
    {
        // ---- 着色器 ----

        [Test]
        public void AllShadersLoadFromResources()
        {
            var names = ShardsShaders.All.Select(shader => shader.name).ToArray();
            Assert.That(names, Is.EquivalentTo(new[]
            {
                ShardsShaders.CelName, ShardsShaders.WatercolorName, ShardsShaders.WatercolorSkyName,
                ShardsShaders.ReadabilityGroundName, ShardsShaders.ReadabilitySolidName, ShardsShaders.ReadabilityTrailName,
                ShardsShaders.ReadabilityChevronsName,
            }));
        }

        [Test]
        public void ReadabilityShadersHaveNoColourOrTextureProperties()
        {
            foreach (var shader in new[] { ShardsShaders.ReadabilityGround, ShardsShaders.ReadabilitySolid, ShardsShaders.ReadabilityTrail })
            {
                Assert.That(shader.name, Does.StartWith(ShardsShaders.ReadabilityPrefix));
                Assert.That(shader.FindPropertyIndex("_Role"), Is.GreaterThanOrEqualTo(0), $"{shader.name} 应该按角色下标取色。");
                for (var i = 0; i < shader.GetPropertyCount(); i++)
                {
                    var type = shader.GetPropertyType(i);
                    Assert.That(type, Is.Not.EqualTo(ShaderPropertyType.Color).And.Not.EqualTo(ShaderPropertyType.Texture).And.Not.EqualTo(ShaderPropertyType.Vector),
                        $"{shader.name} 的属性 {shader.GetPropertyName(i)} 能改写颜色;可读性元素的颜色只能来自全局色表。");
                }
            }
        }

        [Test]
        public void LitShadersHaveShadowAndDepthPasses()
        {
            foreach (var shader in new[] { ShardsShaders.Cel, ShardsShaders.Watercolor })
            {
                var material = new Material(shader);
                try
                {
                    Assert.That(material.FindPass("SHADOWCASTER"), Is.GreaterThanOrEqualTo(0), $"{shader.name} 缺少投影遍。");
                    Assert.That(material.FindPass("DEPTHONLY"), Is.GreaterThanOrEqualTo(0), $"{shader.name} 缺少深度遍。");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(material);
                }
            }

            var cel = new Material(ShardsShaders.Cel);
            try
            {
                Assert.That(cel.FindPass("CELOUTLINE"), Is.GreaterThanOrEqualTo(0), "赛璐璐着色器缺少反向外壳描边遍。");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cel);
            }
        }

        // ---- 全局色表 ----

        [Test]
        public void PaletteCoversEveryRoleWithinTheShaderArrayCapacity()
        {
            var values = ReadabilityPalette.Roles.Select(role => (int)role).OrderBy(value => value).ToArray();
            Assert.That(values, Is.EqualTo(Enumerable.Range(0, values.Length).ToArray()), "角色的数值就是着色器数组的下标,必须从 0 连续排列。");
            Assert.That(values.Length, Is.LessThanOrEqualTo(ReadabilityPalette.Capacity));
            foreach (var role in ReadabilityPalette.Roles)
            {
                Assert.DoesNotThrow(() => ReadabilityPalette.Get(role));
            }
        }

        [TestCase(ReadabilityRole.HostileDanger)]
        [TestCase(ReadabilityRole.HostileWarning)]
        [TestCase(ReadabilityRole.HostileProjectile)]
        public void HostileColoursAreRedOrOrange(ReadabilityRole role)
        {
            Color.RGBToHSV(ReadabilityPalette.Get(role).Fill, out var hue, out var saturation, out var value);
            var degrees = hue * 360f;
            Assert.That(degrees <= 35f || degrees >= 345f, Is.True, $"{role} 的主色色相是 {degrees:F0} 度,不在红、橙色系里。");
            Assert.That(saturation, Is.GreaterThan(0.7f));
            Assert.That(value, Is.GreaterThan(0.8f));
        }

        [TestCase(ReadabilityRole.FriendlyAttack)]
        [TestCase(ReadabilityRole.FriendlyProjectile)]
        public void FriendlyColoursAreBlueWithAWhiteCore(ReadabilityRole role)
        {
            var colors = ReadabilityPalette.Get(role);
            Color.RGBToHSV(colors.Fill, out var hue, out _, out _);
            Assert.That(hue * 360f, Is.InRange(185f, 235f), $"{role} 的主色不在蓝色系里。");
            Assert.That((Color32)colors.Core, Is.EqualTo(new Color32(255, 255, 255, 255)), $"{role} 的高亮芯应该是白色。");
        }

        [Test]
        public void EveryRoleHasAContrastingEdge()
        {
            foreach (var role in ReadabilityPalette.Roles)
            {
                var colors = ReadabilityPalette.Get(role);
                Assert.That(ReadabilityPalette.ContrastRatio(colors.Fill, colors.Edge), Is.GreaterThanOrEqualTo(3f),
                    $"{role}:主色与描边的对比度不够,在与主色相近的背景上会失去轮廓。");
                Assert.That(ReadabilityPalette.RelativeLuminance(colors.Core), Is.GreaterThan(ReadabilityPalette.RelativeLuminance(colors.Fill)),
                    $"{role}:高亮芯应该比主色亮。");
            }
        }

        [Test]
        public void HostileAndFriendlyColoursAreFarApart()
        {
            foreach (var hostile in new[] { ReadabilityRole.HostileDanger, ReadabilityRole.HostileWarning, ReadabilityRole.HostileProjectile })
            {
                foreach (var other in new[] { ReadabilityRole.FriendlyAttack, ReadabilityRole.FriendlyProjectile, ReadabilityRole.Pickup })
                {
                    Color.RGBToHSV(ReadabilityPalette.Get(hostile).Fill, out var hostileHue, out _, out _);
                    Color.RGBToHSV(ReadabilityPalette.Get(other).Fill, out var otherHue, out _, out _);
                    var distance = Mathf.Abs(Mathf.DeltaAngle(hostileHue * 360f, otherHue * 360f));
                    Assert.That(distance, Is.GreaterThanOrEqualTo(18f), $"{hostile} 与 {other} 的色相只差 {distance:F0} 度,容易混淆。");
                }
            }
        }

        // ---- 风格档案 ----

        [Test]
        public void PastoralProfileDefinesEverySlot()
        {
            var pastoral = WorldStyles.CreatePastoral();
            Assert.That(pastoral.Id, Is.EqualTo(WorldStyles.PastoralId));
            foreach (StyleSlot slot in Enum.GetValues(typeof(StyleSlot)))
            {
                Assert.That(pastoral.TryGetRecipe(slot, out var recipe), Is.True, $"田园档案缺少材质槽 {slot}。");
                Assert.That(recipe, Is.Not.Null);
            }
        }

        [TestCase(StyleSlot.CharacterBody)]
        [TestCase(StyleSlot.EnemyBody)]
        [TestCase(StyleSlot.BossBody)]
        public void PastoralCharactersAreCelShadedAsTheSpecDescribes(StyleSlot slot)
        {
            WorldStyles.CreatePastoral().TryGetRecipe(slot, out var recipe);
            Assert.That(recipe, Is.InstanceOf<CelRecipe>(), "角色与敌人用赛璐璐着色器。");
            var cel = (CelRecipe)recipe;

            Assert.That(cel.ToneSteps, Is.InRange(2, 3), "两到三阶色阶。");
            // 偏蓝紫的阴影:蓝最多,红次之,绿最少。
            Assert.That(cel.ShadowTint.b, Is.GreaterThan(cel.ShadowTint.r), "阴影色应该偏蓝。");
            Assert.That(cel.ShadowTint.r, Is.GreaterThan(cel.ShadowTint.g), "阴影色应该偏紫。");
            // 深棕色细描边。
            Assert.That(cel.OutlineColor.r, Is.GreaterThan(cel.OutlineColor.g));
            Assert.That(cel.OutlineColor.g, Is.GreaterThan(cel.OutlineColor.b));
            Assert.That(ReadabilityPalette.RelativeLuminance(cel.OutlineColor), Is.LessThan(0.05f), "描边应该是深色。");
            Assert.That(cel.OutlineWidth, Is.InRange(1f, 4f), "描边应该是细的。");
        }

        [TestCase(StyleSlot.Ground)]
        [TestCase(StyleSlot.Wall)]
        [TestCase(StyleSlot.Prop)]
        [TestCase(StyleSlot.Foliage)]
        public void PastoralSceneryIsWatercolour(StyleSlot slot)
        {
            WorldStyles.CreatePastoral().TryGetRecipe(slot, out var recipe);
            Assert.That(recipe, Is.InstanceOf<WatercolorRecipe>());
            var watercolor = (WatercolorRecipe)recipe;
            Assert.That(watercolor.ShadowTint.b, Is.GreaterThan(watercolor.ShadowTint.r).And.GreaterThan(watercolor.ShadowTint.g), "场景的阴影色也应该偏蓝。");
            Assert.That(watercolor.PaperGrain, Is.GreaterThan(0f), "应该带纸纹。");
        }

        [Test]
        public void StyleProfilesHaveNoWayToReachReadabilityColours()
        {
            // 材质做法只有这三种(赛璐璐、水彩、木刻),而且外部程序集不能再派生新的(创建材质的方法是 internal abstract)。
            var recipeTypes = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(assembly =>
                {
                    try
                    {
                        return assembly.GetTypes();
                    }
                    catch (System.Reflection.ReflectionTypeLoadException exception)
                    {
                        return exception.Types.Where(type => type != null);
                    }
                })
                .Where(type => !type.IsAbstract && typeof(StyleMaterialRecipe).IsAssignableFrom(type))
                .ToArray();
            Assert.That(recipeTypes, Is.EquivalentTo(new[] { typeof(CelRecipe), typeof(WatercolorRecipe), typeof(WoodcutRecipe) }));

            // 每个槽做出来的材质都不是可读性着色器。
            var paperNoise = PaperTextures.CreateNoise();
            var created = new List<UnityEngine.Object> { paperNoise };
            try
            {
                var pastoral = WorldStyles.CreatePastoral();
                foreach (var slot in pastoral.Slots)
                {
                    pastoral.TryGetRecipe(slot, out var recipe);
                    var material = CreateMaterial(recipe, paperNoise);
                    created.Add(material);
                    Assert.That(material.shader.name, Does.Not.StartWith(ShardsShaders.ReadabilityPrefix), $"材质槽 {slot} 不应该用可读性着色器。");
                }
            }
            finally
            {
                foreach (var target in created)
                {
                    UnityEngine.Object.DestroyImmediate(target);
                }
            }

            // 材质槽里没有任何一项是给预警、投射物、轨迹、拾取高亮用的。
            var slotNames = Enum.GetNames(typeof(StyleSlot));
            foreach (var forbidden in new[] { "Telegraph", "Projectile", "Trail", "Pickup", "Warning", "Readability" })
            {
                Assert.That(slotNames.Any(name => name.Contains(forbidden)), Is.False, $"材质槽里不应该有 {forbidden} 一类的项。");
            }
        }

        // ---- 噪声贴图 ----

        [Test]
        public void PaperNoiseIsDeterministicAndCentred()
        {
            var a = PaperTextures.GenerateNoisePixels();
            var b = PaperTextures.GenerateNoisePixels();
            Assert.That(a.Length, Is.EqualTo(PaperTextures.Size * PaperTextures.Size));
            Assert.That(a.SequenceEqual(b), Is.True, "同一个种子生成的噪声应该逐像素相同。");
            Assert.That(a.SequenceEqual(PaperTextures.GenerateNoisePixels(PaperTextures.DefaultSeed + 1)), Is.False, "换一个种子应该得到不同的噪声。");

            // 各通道的平均值在中灰附近:着色器里的效果都是相对 0.5 的偏移。
            double r = 0, g = 0, bl = 0, al = 0;
            foreach (var pixel in a)
            {
                r += pixel.r;
                g += pixel.g;
                bl += pixel.b;
                al += pixel.a;
            }

            foreach (var channel in new[] { r, g, bl, al })
            {
                Assert.That(channel / a.Length / 255.0, Is.EqualTo(0.5).Within(0.03));
            }

            var texture = PaperTextures.CreateNoise();
            try
            {
                Assert.That(texture.width, Is.EqualTo(PaperTextures.Size));
                Assert.That(texture.wrapMode, Is.EqualTo(TextureWrapMode.Repeat));
                Assert.That(texture.mipmapCount, Is.GreaterThan(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        // ---- 描边用的平滑法线 ----

        [Test]
        public void SmoothNormalsAverageTheFacesMeetingAtACorner()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var source = cube.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(OutlineMeshes.HasSmoothNormals(source), Is.False, "引擎自带的立方体本来没有烘焙过。");

                var mesh = UnityEngine.Object.Instantiate(source);
                try
                {
                    OutlineMeshes.BakeSmoothNormals(mesh);
                    Assert.That(OutlineMeshes.HasSmoothNormals(mesh), Is.True);

                    var vertices = mesh.vertices;
                    var tangents = mesh.tangents;
                    Assert.That(tangents.Length, Is.EqualTo(vertices.Length));
                    for (var i = 0; i < vertices.Length; i++)
                    {
                        // 立方体每个角上三个面的法线平均之后指向对角线方向。
                        var expected = vertices[i].normalized;
                        var smooth = new Vector3(tangents[i].x, tangents[i].y, tangents[i].z);
                        Assert.That(Vector3.Dot(smooth, expected), Is.GreaterThan(0.999f));
                        Assert.That(tangents[i].w, Is.EqualTo(OutlineMeshes.BakedTangentW));
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cube);
            }
        }

        // ---- 导入的测试角色 ----

        [Test]
        public void ImportedCharacterIsReadyForTheCelShader()
        {
            var prefab = Resources.Load<GameObject>(StyleShowcase.CharacterResource);
            Assert.That(prefab, Is.Not.Null, $"找不到 Resources/{StyleShowcase.CharacterResource}。");
            Assert.That(UnityEditor.AssetDatabase.GetAssetPath(prefab), Does.StartWith(CharacterModelPostprocessor.CharactersFolder));

            var renderers = prefab.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Is.Not.Empty);
            var triangles = 0L;
            foreach (var renderer in renderers)
            {
                var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh, Is.Not.Null);
                Assert.That(mesh.subMeshCount, Is.EqualTo(1), $"{mesh.name}:各部位应该合并成一个子网格。");
                Assert.That(mesh.HasVertexAttribute(VertexAttribute.Color), Is.True, $"{mesh.name}:各部位的颜色应该烘进顶点色。");
                Assert.That(mesh.HasVertexAttribute(VertexAttribute.Tangent), Is.True, $"{mesh.name}:切线通道里应该有描边用的平滑法线。");
                Assert.That(renderer.sharedMaterials, Has.All.Null, $"{renderer.name}:渲染器上不留材质,运行时由风格档案绑定。");
                triangles += mesh.GetIndexCount(0) / 3;
            }

            Assert.That(triangles, Is.InRange(10000L, 40000L), "测试角色大约两万多个三角面。");
        }

        private static Material CreateMaterial(StyleMaterialRecipe recipe, Texture paperNoise)
        {
            // CreateMaterial 是 internal 的(外部程序集不能派生新的做法),测试里用反射调用。
            var method = typeof(StyleMaterialRecipe).GetMethod("CreateMaterial", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            Assert.That(method.IsAssembly, Is.True, "CreateMaterial 必须保持 internal。");
            return (Material)method.Invoke(recipe, new object[] { paperNoise });
        }
    }
}
