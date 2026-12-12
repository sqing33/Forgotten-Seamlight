using UnityEngine;

namespace Shards.Game.Rendering.Readability
{
    /// <summary>
    /// 一个贴地标记(敌方预警、己方范围指示、拾取物光圈)。由 <see cref="ReadabilityKit.CreateGroundMark"/> 创建。
    /// 尺寸用物体的缩放表示(米),形状与推进进度按渲染器写入,共享材质不会被改动。
    /// 预警系统(任务 9.2)在此之上管理时长、时长下限和不可弹反标识。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class ReadabilityGroundMark : MonoBehaviour
    {
        private MeshRenderer _renderer;
        private MaterialPropertyBlock _block;
        private ReadabilityShape _shape;
        private float _sectorHalfAngle = 45f;
        private float _progress;
        private float _hatchDuty = -1f;

        public ReadabilityShape Shape => _shape;

        /// <summary>推进进度 0..1:已推进到的区域被涂满(圆与扇形从圆心向外,矩形与线从 -Z 端向 +Z 端)。</summary>
        public float Progress
        {
            get => _progress;
            set
            {
                _progress = Mathf.Clamp01(value);
                Push();
            }
        }

        /// <summary>设成圆。</summary>
        public void SetCircle(float radius)
        {
            _shape = ReadabilityShape.Circle;
            transform.localScale = new Vector3(radius * 2f, 1f, radius * 2f);
            Push();
        }

        /// <summary>设成扇形:圆心在物体原点,朝物体的 +Z 张开,半角以度计。</summary>
        public void SetSector(float radius, float halfAngleDegrees)
        {
            _shape = ReadabilityShape.Sector;
            _sectorHalfAngle = Mathf.Clamp(halfAngleDegrees, 1f, 179f);
            transform.localScale = new Vector3(radius * 2f, 1f, radius * 2f);
            Push();
        }

        /// <summary>设成矩形:中心在物体原点,长边沿物体的 Z。</summary>
        public void SetBox(float width, float length)
        {
            _shape = ReadabilityShape.Box;
            transform.localScale = new Vector3(width, 1f, length);
            Push();
        }

        /// <summary>设成两端为半圆的线:中心在物体原点,沿物体的 Z。</summary>
        public void SetLine(float width, float length)
        {
            _shape = ReadabilityShape.Capsule;
            transform.localScale = new Vector3(width, 1f, length);
            Push();
        }

        /// <summary>内部斜纹的疏密(0 = 没有斜纹,只剩一圈描边);不设时用着色器的默认值。</summary>
        public void SetHatch(float duty)
        {
            _hatchDuty = Mathf.Clamp01(duty);
            Push();
        }

        private void Push()
        {
            if (_renderer == null)
            {
                _renderer = GetComponent<MeshRenderer>();
            }

            _block ??= new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(_block);
            _block.SetFloat(ReadabilityKit.ShapeId, (float)_shape);
            _block.SetFloat(ReadabilityKit.SectorHalfAngleId, _sectorHalfAngle);
            _block.SetFloat(ReadabilityKit.ProgressId, _progress);
            if (_hatchDuty >= 0f)
            {
                _block.SetFloat(ReadabilityKit.HatchDutyId, _hatchDuty);
            }

            _renderer.SetPropertyBlock(_block);
        }
    }
}
