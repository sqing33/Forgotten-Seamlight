using System.IO;
using Shards.Game.Boot;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Shards.Editor.Generation
{
    /// <summary>
    /// 生成唯一的场景 <c>Main.unity</c>:里面只有一个挂着 <see cref="GameBootstrap"/> 的启动对象(design.md D2)。
    /// 这个文件不手改;要变就改这里再重新生成。
    /// </summary>
    public static class MainSceneGenerator
    {
        public const string ScenePath = "Assets/Generated/Scenes/Main.unity";
        public const string BootstrapObjectName = "Bootstrap";

        public static void Generate()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var bootstrap = new GameObject(BootstrapObjectName);
            bootstrap.AddComponent<GameBootstrap>();

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new IOException($"保存场景失败:{ScenePath}");
            }

            AssetDatabase.Refresh();
            Debug.Log($"[Shards][Generate] 已生成 {ScenePath}");
        }
    }
}
