using System;
using Shards.Game.Combat;
using Shards.Game.Rendering.Readability;
using UnityEngine;

namespace Shards.Game.Enemies.Warnings
{
    /// <summary>贴地预警的形状(任务 9.2):圆、扇形、矩形、线。</summary>
    public enum EnemyWarningShape
    {
        /// <summary>圆:范围攻击、砸地、爆炸。</summary>
        Circle = 0,

        /// <summary>扇形:近战的横扫。</summary>
        Sector = 1,

        /// <summary>矩形:突进。</summary>
        Box = 2,

        /// <summary>线:远程射击的弹道。</summary>
        Line = 3,
    }

    /// <summary>预警对应的攻击方式;屏幕外的方向提示只对远程攻击发出。</summary>
    public enum EnemyWarningDelivery
    {
        Melee = 0,
        Ranged = 1,
        Area = 2,
    }

    /// <summary>一次预警请求。游戏层的敌人按攻击数据填它,测试和截图也可以直接填。</summary>
    public struct EnemyWarningRequest
    {
        public EnemyWarningShape Shape;

        /// <summary>形状的基准点(贴地,世界坐标)。扇形的圆心、圆的圆心、矩形与线的中心。</summary>
        public Vector3 Position;

        /// <summary>形状的朝向(水平方向;用于扇形、矩形与线)。</summary>
        public Vector3 Direction;

        /// <summary>圆与扇形的半径(米)。</summary>
        public float Radius;

        /// <summary>扇形的张角(度)。</summary>
        public float Angle;

        /// <summary>矩形与线的长度(米)。</summary>
        public float Length;

        /// <summary>矩形与线的宽度(米)。</summary>
        public float Width;

        /// <summary>请求的时长(秒);低于系统下限时被抬到下限。</summary>
        public float Duration;

        /// <summary>能否被弹反。为假时预警带固定的不可弹反标识。</summary>
        public bool Parryable;

        public EnemyWarningDelivery Delivery;

        /// <summary>发出这次攻击的敌人;没有时(测试、场景机关)为空。</summary>
        public CombatActor Source;

        /// <summary>不可弹反标识的位置;不填时放在形状上方。</summary>
        public Vector3? MarkerPosition;
    }

    /// <summary>预警开始时发出的音效请求(任务 9.2;播放是任务 13.2)。</summary>
    public readonly struct EnemyWarningAudioCue
    {
        public EnemyWarningAudioCue(string clipId, Vector3 position, bool parryable, CombatActor source)
        {
            ClipId = clipId;
            Position = position;
            Parryable = parryable;
            Source = source;
        }

        /// <summary>音效条目的 id;不可弹反的攻击用另一个条目。</summary>
        public string ClipId { get; }

        public Vector3 Position { get; }

        public bool Parryable { get; }

        public CombatActor Source { get; }
    }

    /// <summary>
    /// 屏幕外的远程攻击:方向提示事件(任务 9.2)。界面层据此在画面边缘画方向箭头(任务 12.4),
    /// 音频层据此播放预警音(任务 13.2)。只在越肩与第一人称这类有"视野外"的档位里发出。
    /// </summary>
    public readonly struct EnemyOffscreenCue
    {
        public EnemyOffscreenCue(CombatActor source, Vector3 position, Vector3 direction, EnemyWarningDelivery delivery)
        {
            Source = source;
            Position = position;
            Direction = direction;
            Delivery = delivery;
        }

        public CombatActor Source { get; }

        /// <summary>攻击从哪里来(世界坐标)。</summary>
        public Vector3 Position { get; }

        /// <summary>从镜头指向攻击来源的水平方向(单位向量),界面层按它摆箭头。</summary>
        public Vector3 Direction { get; }

        public EnemyWarningDelivery Delivery { get; }
    }

    /// <summary>预警用的音效条目 id。</summary>
    public static class EnemyWarningCues
    {
        /// <summary>普通预警。</summary>
        public const string Warning = "sfx.enemy_warning";

        /// <summary>不可弹反的攻击;必须是固定的、与其他音效区分的音色(任务 13.2)。</summary>
        public const string Unparryable = "sfx.enemy_warning_unparryable";
    }

    /// <summary>
    /// 一条正在显示的贴地预警(任务 9.2)。由 <see cref="EnemyWarningSystem.Show"/> 创建;
    /// 时长、进度、是否带不可弹反标识都在这里。贴地网格与标识在结束时被销毁。
    /// </summary>
    public sealed class EnemyWarning
    {
        private GameObject _marker;

        internal EnemyWarning(ReadabilityGroundMark mark, GameObject marker, float duration, bool parryable, EnemyWarningShape shape, Vector3 direction)
        {
            Mark = mark;
            _marker = marker;
            Duration = duration;
            Parryable = parryable;
            Shape = shape;
            Direction = direction;
            if (Mark != null)
            {
                Mark.Progress = 0f;
            }
        }

        public EnemyWarningShape Shape { get; }

        /// <summary>形状的水平朝向(单位向量);圆用不到,但保留下来给表现与测试。</summary>
        public Vector3 Direction { get; }

        /// <summary>实际时长:请求的时长被抬到系统下限之后的值。</summary>
        public float Duration { get; }

        public bool Parryable { get; }

        /// <summary>已经显示了多久(秒)。</summary>
        public float Elapsed { get; private set; }

        /// <summary>推进进度 0..1,贴地网格据此涂满。</summary>
        public float Progress => Duration > 0f ? Mathf.Clamp01(Elapsed / Duration) : 1f;

        public bool IsFinished { get; private set; }

        /// <summary>是否带固定的不可弹反标识。</summary>
        public bool HasUnparryableMarker => _marker != null;

        /// <summary>贴地标记(测试与调试读它);结束时为空。</summary>
        public ReadabilityGroundMark Mark { get; }

        /// <summary>不可弹反标识的物体;没有时为空。</summary>
        public GameObject UnparryableMarker => _marker;

        public Vector3 Position => Mark != null ? Mark.transform.position : Vector3.zero;

        internal void Advance(float deltaTime)
        {
            if (IsFinished)
            {
                return;
            }

            Elapsed += Mathf.Max(0f, deltaTime);
            if (Mark != null)
            {
                Mark.Progress = Progress;
            }

            if (Duration <= 0f || Elapsed >= Duration)
            {
                Finish();
            }
        }

        /// <summary>立刻结束并销毁表现(攻击被打断、清房、死亡)。</summary>
        public void Cancel() => Finish();

        private void Finish()
        {
            if (IsFinished)
            {
                return;
            }

            IsFinished = true;
            if (Mark != null)
            {
                Mark.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(Mark.gameObject);
            }

            if (_marker != null)
            {
                _marker.SetActive(false);
                UnityEngine.Object.Destroy(_marker);
            }

            _marker = null;
        }
    }
}
