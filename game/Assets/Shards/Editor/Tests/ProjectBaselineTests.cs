using System.IO;
using System.Linq;
using NUnit.Framework;
using Shards.Editor.Generation;
using Shards.Game.Boot;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Editor.Tests
{
    /// <summary>
    /// 工程基线的 EditMode 检查:编辑器版本固定、渲染管线是 URP、依赖包齐全、
    /// 唯一的场景由生成脚本产出且只含启动对象(design.md D1、D2、D3)。
    /// </summary>
    public sealed class ProjectBaselineTests
    {
        private const string PinnedEditorVersion = "6000.7.0f1";

        [Test]
        public void EditorVersionIsPinned()
        {
            var lines = File.ReadAllLines("ProjectSettings/ProjectVersion.txt");
            Assert.That(lines, Has.Some.EqualTo($"m_EditorVersion: {PinnedEditorVersion}"));
            Assert.That(Application.unityVersion, Is.EqualTo(PinnedEditorVersion));
        }

        [Test]
        public void RenderPipelineIsUrp()
        {
            // URP 模板按画质档位指定管线资产(默认管线留空),所以看当前生效的管线。
            var pipeline = GraphicsSettings.currentRenderPipeline;
            Assert.That(pipeline, Is.Not.Null, "当前画质档位没有指定渲染管线。");
            Assert.That(pipeline.GetType().Name, Is.EqualTo("UniversalRenderPipelineAsset"));
        }

        [TestCase("com.unity.render-pipelines.universal")]
        [TestCase("com.unity.inputsystem")]
        [TestCase("com.unity.cinemachine")]
        [TestCase("com.unity.ai.navigation")]
        [TestCase("com.unity.nuget.newtonsoft-json")]
        [TestCase("com.unity.test-framework")]
        public void ManifestDeclaresPackage(string packageName)
        {
            var manifest = File.ReadAllText("Packages/manifest.json");
            Assert.That(manifest, Does.Contain($"\"{packageName}\""));
        }

        [Test]
        public void BuildSettingsContainOnlyMainScene()
        {
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            Assert.That(scenes, Is.EqualTo(new[] { MainSceneGenerator.ScenePath }));
        }

        [Test]
        public void MainSceneIsTheOnlySceneAsset()
        {
            var scenes = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
            Assert.That(scenes, Is.EqualTo(new[] { MainSceneGenerator.ScenePath }));
        }

        [Test]
        public void MainSceneContainsOnlyTheBootstrapObject()
        {
            var scene = EditorSceneManager.OpenScene(MainSceneGenerator.ScenePath, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                Assert.That(roots, Has.Length.EqualTo(1), "Main.unity 里只能有启动对象。");
                var bootstrap = roots[0];
                Assert.That(bootstrap.name, Is.EqualTo(MainSceneGenerator.BootstrapObjectName));
                Assert.That(bootstrap.transform.childCount, Is.Zero);
                Assert.That(bootstrap.GetComponent<GameBootstrap>(), Is.Not.Null);
                Assert.That(bootstrap.GetComponents<Component>(), Has.Length.EqualTo(2), "启动对象上只应有 Transform 和 GameBootstrap。");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
