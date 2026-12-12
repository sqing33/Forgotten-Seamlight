using Shards.Game.Rendering.Readability;
using Shards.Game.Rendering.Style;
using UnityEngine;

namespace Shards.Game.Rendering
{
    /// <summary>
    /// 渲染相关的全局服务(design.md D16),挂在启动对象上,由 <c>GameBootstrap</c> 创建:
    /// <see cref="Readability"/> 提供预警、投射物、轨迹、拾取高亮的材质与网格(颜色来自全局色表);
    /// <see cref="Style"/> 是当前世界的风格档案,负责材质槽 → 材质和换肤。
    /// 这里创建的贴图、材质、网格在服务销毁时一并销毁。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RenderingServices : MonoBehaviour
    {
        private Texture2D _paperNoise;
        private ReadabilityKit _readability;
        private WorldStyleService _style;

        public ReadabilityKit Readability
        {
            get
            {
                EnsureCreated();
                return _readability;
            }
        }

        public WorldStyleService Style
        {
            get
            {
                EnsureCreated();
                return _style;
            }
        }

        /// <summary>水彩与纸纹用的噪声贴图(运行时生成)。</summary>
        public Texture2D PaperNoise
        {
            get
            {
                EnsureCreated();
                return _paperNoise;
            }
        }

        private void Awake()
        {
            EnsureCreated();
        }

        private void OnDestroy()
        {
            _readability?.Dispose();
            _readability = null;
            _style?.Dispose();
            _style = null;
            RenderingObjects.Destroy(_paperNoise);
            _paperNoise = null;
        }

        private void EnsureCreated()
        {
            if (_style != null)
            {
                return;
            }

            _paperNoise = PaperTextures.CreateNoise();
            _readability = new ReadabilityKit();
            _style = new WorldStyleService(transform, _paperNoise, WorldStyles.CreatePastoral());
        }
    }

    internal static class RenderingObjects
    {
        /// <summary>销毁运行时创建的材质、网格、贴图;编辑器的非播放状态(EditMode 测试)下立即销毁。</summary>
        public static void Destroy(Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(target);
            }
            else
            {
                Object.DestroyImmediate(target);
            }
        }
    }
}
