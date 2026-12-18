using System.Collections.Generic;
using Shards.Game.Combat;
using UnityEngine;

namespace Shards.Game.Views
{
    /// <summary>
    /// 俯视 3D 的镜头装置(design.md D6):固定角度的高位透视镜头,跟随角色,镜头方向不随鼠标转动。
    /// 挡在镜头与角色之间的墙体和高物会被剖切(暂时不渲染),角色离开遮挡后恢复。
    /// 活动空间仍是完整三维,高低差与跳跃照常生效。
    /// </summary>
    public sealed class TopDown3DRig : ICameraRig
    {
        private const float MaxFieldOfView = 170f;

        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private readonly List<Renderer> _hidden = new List<Renderer>();
        private readonly HashSet<Renderer> _blocking = new HashSet<Renderer>();
        private CameraRigContext _context;
        private TopDown3DConfig _config;

        public SubjectPresentation Presentation => SubjectPresentation.FullBody;

        public Transform ViewAnchor => null;

        public MoveBasis MoveBasis => MoveBasis.FromCamera(_context.Camera.transform);

        public float Yaw => 0f;

        public float Pitch => _config != null ? _config.Pitch : 0f;

        /// <summary>当前被剖切(暂时不渲染)的遮挡物;测试与调试用。</summary>
        public IReadOnlyList<Renderer> CutawayRenderers => _hidden;

        public void Activate(CameraRigContext context, float yawDegrees)
        {
            _context = context;
            _config = context.Config.TopDown3D;
            var camera = context.Camera;
            camera.orthographic = false;
            camera.fieldOfView = _config.FieldOfView;
            camera.nearClipPlane = _config.NearClip;
            camera.farClipPlane = _config.FarClipFor(context.RoomScale);
            PlaceCamera();
            UpdateCutaway();
        }

        public void Deactivate()
        {
            RestoreCutaway();
            _context = null;
        }

        public void ApplyLook(Vector2 pointerDelta)
        {
            // 固定高位镜头不随鼠标转动;鼠标在这里用来指瞄准落点。
        }

        public void SetLook(float yawDegrees, float pitchDegrees)
        {
        }

        public void LateTick(float deltaTime)
        {
            PlaceCamera();
            UpdateCutaway();
        }

        public void SetEntrySettle(float amount)
        {
            var zoom = 1f + Mathf.Clamp01(amount) * _context.Config.Transition.SettleZoom;
            _context.Camera.fieldOfView = Mathf.Min(_config.FieldOfView * zoom, MaxFieldOfView);
            PlaceCamera();
        }

        private Quaternion Rotation => Quaternion.Euler(_config.Pitch, 0f, 0f);

        private void PlaceCamera()
        {
            var rotation = Rotation;
            var focus = _context.Subject.Position + Vector3.up * _config.FocusHeight;
            var position = focus - rotation * Vector3.forward * _config.Distance;
            _context.Camera.transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>把镜头到角色眼睛之间挡住视线的场景物暂时不渲染(剖切),让角色始终可见。</summary>
        private void UpdateCutaway()
        {
            _blocking.Clear();
            var cameraTransform = _context.Camera.transform;
            var from = cameraTransform.position;
            var to = _context.Subject.EyePosition;
            var delta = to - from;
            var distance = delta.magnitude;
            if (distance > 1e-4f)
            {
                var count = Physics.RaycastNonAlloc(from, delta / distance, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
                for (var i = 0; i < count; i++)
                {
                    var collider = _hits[i].collider;
                    if (collider == null || collider.transform.IsChildOf(_context.Subject.Root))
                    {
                        continue;
                    }

                    // 敌我单位不是遮挡物,不参与剖切。
                    if (collider.GetComponentInParent<CombatActor>() != null)
                    {
                        continue;
                    }

                    var renderer = collider.GetComponentInParent<Renderer>();
                    if (renderer != null)
                    {
                        _blocking.Add(renderer);
                    }
                }
            }

            for (var i = _hidden.Count - 1; i >= 0; i--)
            {
                var renderer = _hidden[i];
                if (renderer == null)
                {
                    _hidden.RemoveAt(i);
                    continue;
                }

                if (_blocking.Contains(renderer))
                {
                    continue;
                }

                renderer.enabled = true;
                _hidden.RemoveAt(i);
            }

            foreach (var renderer in _blocking)
            {
                if (renderer == null || _hidden.Contains(renderer))
                {
                    continue;
                }

                renderer.enabled = false;
                _hidden.Add(renderer);
            }
        }

        private void RestoreCutaway()
        {
            for (var i = 0; i < _hidden.Count; i++)
            {
                if (_hidden[i] != null)
                {
                    _hidden[i].enabled = true;
                }
            }

            _hidden.Clear();
            _blocking.Clear();
        }
    }
}
