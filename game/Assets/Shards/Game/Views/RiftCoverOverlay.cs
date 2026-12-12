using System;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 占位的裂隙遮罩:两扇深色的幕从画面两侧合拢,合缝处是一道亮边。用即时界面画在所有画面之上,不需要任何资产。
    /// 正式的裂隙特效以后实现 <see cref="ITransitionCover"/> 替换它。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RiftCoverOverlay : MonoBehaviour, ITransitionCover
    {
        /// <summary>画在其他即时界面之上。</summary>
        private const int GuiDepth = -1000;

        private ViewTransitionConfig _config;
        private float _coverage;

        public float Coverage => _coverage;

        public void Initialize(ViewTransitionConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            enabled = false;
        }

        public void SetCoverage(float coverage)
        {
            _coverage = Mathf.Clamp01(coverage);

            // 没有盖住任何东西时连绘制回调都不要。
            enabled = _coverage > 0f;
        }

        private void OnGUI()
        {
            if (_config == null || _coverage <= 0f || Event.current.type != EventType.Repaint)
            {
                return;
            }

            var width = (float)Screen.width;
            var height = (float)Screen.height;
            var half = width * 0.5f * _coverage;
            var edge = Mathf.Max(1f, width * _config.CoverEdgeWidth);
            var previousColor = GUI.color;
            var previousDepth = GUI.depth;
            GUI.depth = GuiDepth;

            GUI.color = _config.CoverColor;
            GUI.DrawTexture(new Rect(0f, 0f, half, height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(width - half, 0f, half, height), Texture2D.whiteTexture);

            GUI.color = _config.CoverEdgeColor;
            GUI.DrawTexture(new Rect(half - edge, 0f, edge, height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(width - half, 0f, edge, height), Texture2D.whiteTexture);

            GUI.color = previousColor;
            GUI.depth = previousDepth;
        }
    }
}
