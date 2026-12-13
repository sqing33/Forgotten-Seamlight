using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Player;
using Shards.Game.Settings;
using Shards.Game.Timing;
using UnityEngine;

namespace Shards.Game.Weapons
{
    /// <summary>一次命中反馈的种类。测试据此确认"震动关闭时其余反馈照常发出"。</summary>
    public enum FeedbackKind
    {
        /// <summary>命中了敌人。</summary>
        Hit = 0,

        /// <summary>击杀。</summary>
        Kill = 1,

        /// <summary>玩家自己受到伤害。</summary>
        PlayerHurt = 2,

        /// <summary>一次镜头震动开始。</summary>
        Shake = 3,
    }

    /// <summary>
    /// 命中反馈(任务 8.7):命中特效、受击表现、近战顿帧、击杀的加强反馈,以及玩家受击时的屏幕边缘提示与镜头震动。
    /// <list type="bullet">
    /// <item>伤害数字、无敌、友伤都是规则核心算过的;这里只读结算结果 <see cref="HitDelivery"/>,不重复判断任何规则。</item>
    /// <item>顿帧走 <see cref="TimeController.RequestHitStop"/>:短暂把受缩放的游戏时间压到很低,近战命中才触发。</item>
    /// <item>镜头震动的强度读设置里的"镜头震动"(0 到 1)。强度为零时一点都不动——位置不改,只把事件照常发出去;
    /// 测试靠这条区分"关掉震动"和"反馈根本没有发生"。</item>
    /// <item>镜头位置由镜头装置每帧摆放(它的执行顺序更早),这里在自己的 LateUpdate 里叠加偏移,下一帧被装置复位。</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public sealed class WeaponCombatFeedback : MonoBehaviour
    {
        private const float HitStopSeconds = 0.055f;
        private const float KillHitStopSeconds = 0.09f;
        private const float ShakeBaseAmplitude = 0.085f;
        private const float HurtShakeSeconds = 0.28f;
        private const float KillShakeSeconds = 0.18f;
        private const float HurtFlashSeconds = 0.3f;
        private const float EffectSeconds = 0.16f;

        private sealed class Effect
        {
            public Transform Transform;
            public float Elapsed;
            public float EndScale;
        }

        private readonly List<Effect> _effects = new List<Effect>();
        private readonly List<Transform> _hurtBands = new List<Transform>();
        private PlayerCharacter _character;
        private CombatWorld _world;
        private EffectScope _subscriptions;
        private TimeController _time;
        private Camera _camera;
        private Transform _hurtRoot;
        private float _shakeRemaining;
        private float _shakeDuration;
        private float _shakeAmplitude;
        private float _hurtRemaining;
        private Material _hitMaterial;
        private Material _killMaterial;
        private Material _hurtMaterial;

        /// <summary>一次命中反馈发生了。震动关闭时它照样按顺序发出。</summary>
        public event Action<FeedbackKind, Vector3> Raised;

        /// <summary>这一帧叠加到镜头上的震动偏移的大小(米)。没有震动或强度为零时是 0。</summary>
        public float ShakeOffsetMagnitude { get; private set; }

        /// <summary>一共发出过几次镜头震动(强度为零时也会数,但不会真的动镜头)。</summary>
        public int ShakeCount { get; private set; }

        /// <summary>一共触发过几次顿帧。</summary>
        public int HitStopCount { get; private set; }

        /// <summary>当前正在播放的特效个数。</summary>
        public int ActiveEffectCount => _effects.Count;

        /// <summary>屏幕边缘提示此刻是否可见。</summary>
        public bool HurtIndicatorVisible => _hurtRoot != null && _hurtRoot.gameObject.activeSelf;

        /// <summary>玩家受击提示用的渲染器(截图取色用)。</summary>
        public Renderer HurtRenderer { get; private set; }

        /// <summary>顿帧用的时间控制器;不注入时从启动对象取。</summary>
        public TimeController TimeControl
        {
            get
            {
                if (_time == null)
                {
                    var bootstrap = FindAnyObjectByType<GameBootstrap>();
                    _time = bootstrap != null ? bootstrap.TimeControl : null;
                }

                return _time;
            }
            set { _time = value; }
        }

        internal void Initialize(PlayerCharacter character, CombatWorld world)
        {
            _character = character ? character : throw new ArgumentNullException(nameof(character));
            _world = world ? world : throw new ArgumentNullException(nameof(world));
            _camera = Camera.main;
            _subscriptions = new EffectScope(this, world.Bus);
            world.HitResolved += OnHitResolved;
            _character.Combat.Damaged += OnPlayerDamaged;
        }

        private void OnDestroy()
        {
            if (_world != null)
            {
                _world.HitResolved -= OnHitResolved;
            }

            if (_character != null && _character.Combat != null)
            {
                _character.Combat.Damaged -= OnPlayerDamaged;
            }

            _subscriptions?.Revoke();
            ReleaseMaterial(ref _hitMaterial);
            ReleaseMaterial(ref _killMaterial);
            ReleaseMaterial(ref _hurtMaterial);

            for (var i = 0; i < _effects.Count; i++)
            {
                if (_effects[i].Transform != null)
                {
                    Destroy(_effects[i].Transform.gameObject);
                }
            }

            _effects.Clear();
        }

        /// <summary>玩家打出的一次命中:命中特效、近战顿帧;击杀时加强。</summary>
        private void OnHitResolved(HitDelivery delivery)
        {
            if (delivery.Attacker == null || !ReferenceEquals(delivery.Attacker, _character.Combat))
            {
                return;
            }

            var result = delivery.Result;
            var killed = result != null && result.Killed;
            SpawnBurst(delivery.Point, killed ? 7 : 3, killed ? CombatVisualKit.KillColor : CombatVisualKit.HitColor, killed ? 0.42f : 0.3f);
            Raised?.Invoke(killed ? FeedbackKind.Kill : FeedbackKind.Hit, delivery.Point);

            if (result != null && result.Hit != null && result.Hit.Kind == AttackKind.Melee)
            {
                RequestHitStop(killed ? KillHitStopSeconds : HitStopSeconds);
            }

            if (killed)
            {
                StartShake(KillShakeSeconds, 1.35f);
            }
        }

        /// <summary>玩家自己受到伤害:屏幕边缘提示 + 镜头震动(强度读设置)。</summary>
        private void OnPlayerDamaged(HitResult result)
        {
            if (result == null || result.HealthLost <= 0f || _character.IsDead)
            {
                return;
            }

            _hurtRemaining = HurtFlashSeconds;
            var indicator = HurtRoot();
            if (indicator != null)
            {
                indicator.gameObject.SetActive(true);
            }

            Raised?.Invoke(FeedbackKind.PlayerHurt, _character.Center);
            StartShake(HurtShakeSeconds, 1.7f);
        }

        private void RequestHitStop(float seconds)
        {
            var time = TimeControl;
            if (time == null)
            {
                return;
            }

            time.RequestHitStop(seconds);
            HitStopCount++;
        }

        private void StartShake(float seconds, float amplitudeScale)
        {
            _camera = _camera != null ? _camera : Camera.main;
            ShakeCount++;
            Raised?.Invoke(FeedbackKind.Shake, _character != null ? _character.Center : Vector3.zero);

            // 震动强度为零:不动镜头。事件已经发出去了,别的反馈照常。
            if (CurrentShakeStrength <= 0f || _camera == null)
            {
                return;
            }

            _shakeDuration = seconds;
            _shakeRemaining = Mathf.Max(_shakeRemaining, seconds);
            _shakeAmplitude = ShakeBaseAmplitude * amplitudeScale;
        }

        private static float CurrentShakeStrength
        {
            get
            {
                var bootstrap = FindAnyObjectByType<GameBootstrap>();
                GameSettings settings = bootstrap != null ? bootstrap.Settings : null;
                return settings != null ? settings.CameraShakeStrength : 1f;
            }
        }

        private void LateUpdate()
        {
            UpdateShake();
            UpdateHurt();
            UpdateEffects();
        }

        private void UpdateShake()
        {
            ShakeOffsetMagnitude = 0f;
            if (_shakeRemaining <= 0f)
            {
                return;
            }

            _camera = _camera != null ? _camera : Camera.main;
            if (_camera == null)
            {
                _shakeRemaining = 0f;
                return;
            }

            _shakeRemaining -= Time.deltaTime;
            if (_shakeRemaining <= 0f)
            {
                return;
            }

            var strength = CurrentShakeStrength;
            if (strength <= 0f)
            {
                // 震动中途被关掉也是立刻停;镜头交给装置摆。
                _shakeRemaining = 0f;
                return;
            }

            var envelope = _shakeDuration > 0f ? Mathf.Clamp01(_shakeRemaining / _shakeDuration) : 0f;
            var amplitude = _shakeAmplitude * strength * envelope;
            if (amplitude <= 0f)
            {
                return;
            }

            var offset = _camera.transform.right * UnityEngine.Random.Range(-amplitude, amplitude)
                + _camera.transform.up * UnityEngine.Random.Range(-amplitude, amplitude);
            _camera.transform.position += offset;
            ShakeOffsetMagnitude = offset.magnitude;
        }

        private void UpdateHurt()
        {
            if (_hurtRemaining <= 0f)
            {
                return;
            }

            _hurtRemaining -= Time.deltaTime;
            if (_hurtRemaining > 0f)
            {
                LayoutBands();
                return;
            }

            if (_hurtRoot != null)
            {
                _hurtRoot.gameObject.SetActive(false);
            }
        }

        private void UpdateEffects()
        {
            for (var i = _effects.Count - 1; i >= 0; i--)
            {
                var effect = _effects[i];
                effect.Elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(effect.Elapsed / EffectSeconds);
                if (effect.Transform == null || t >= 1f)
                {
                    if (effect.Transform != null)
                    {
                        Destroy(effect.Transform.gameObject);
                    }

                    _effects.RemoveAt(i);
                    continue;
                }

                var scale = Mathf.Lerp(0.12f, effect.EndScale, t);
                effect.Transform.localScale = Vector3.one * scale;
            }
        }

        /// <summary>命中闪光:一小团几何体在命中点快速放大又消失。同一个材质共用,不逐个建。</summary>
        private void SpawnBurst(Vector3 point, int count, Color color, float scale)
        {
            var material = color == CombatVisualKit.KillColor ? KillMaterial() : HitMaterial();
            for (var i = 0; i < count; i++)
            {
                var direction = i == 0 ? Vector3.zero : UnityEngine.Random.onUnitSphere * 0.22f;
                var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                body.name = "Hit Spark";
                DestroyImmediate(body.GetComponent<Collider>());
                body.transform.position = point + direction;
                body.transform.localScale = Vector3.one * 0.12f;
                var renderer = body.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _effects.Add(new Effect { Transform = body.transform, EndScale = scale });
            }
        }

        private Material HitMaterial()
        {
            if (_hitMaterial == null)
            {
                _hitMaterial = CombatVisualKit.CreateMaterial(CombatVisualKit.HitColor);
            }

            return _hitMaterial;
        }

        private Material KillMaterial()
        {
            if (_killMaterial == null)
            {
                _killMaterial = CombatVisualKit.CreateMaterial(CombatVisualKit.KillColor);
            }

            return _killMaterial;
        }

        /// <summary>屏幕边缘提示:四条贴在镜头画面边缘的半透明色带,受击时亮起、片刻后消失。</summary>
        private Transform HurtRoot()
        {
            if (_hurtRoot != null)
            {
                return _hurtRoot;
            }

            _camera = _camera != null ? _camera : Camera.main;
            if (_camera == null)
            {
                return null;
            }

            if (_hurtMaterial == null)
            {
                var color = CombatVisualKit.HurtColor;
                color.a = 0.55f;
                _hurtMaterial = CombatVisualKit.CreateTransparentMaterial(color);
            }

            var root = new GameObject("Hurt Indicator").transform;
            root.SetParent(_camera.transform, false);
            root.localPosition = new Vector3(0f, 0f, 0.6f);
            root.localRotation = Quaternion.identity;

            // 镜头看向 +Z,四边形正面默认朝 -Z,转半圈才对着镜头。
            var facing = Quaternion.Euler(0f, 180f, 0f);
            _hurtBands.Add(AddBand(root, "Top", facing));
            _hurtBands.Add(AddBand(root, "Bottom", facing));
            _hurtBands.Add(AddBand(root, "Left", facing));
            _hurtBands.Add(AddBand(root, "Right", facing));
            LayoutBands();
            _hurtRoot = root;
            _hurtRoot.gameObject.SetActive(false);
            return _hurtRoot;
        }

        private Transform AddBand(Transform parent, string name, Quaternion rotation)
        {
            // 用薄板(立方体)而不是四边形:四边形有背面剔除,朝向不对就整条看不见。
            var band = GameObject.CreatePrimitive(PrimitiveType.Cube);
            band.name = "Hurt Band " + name;
            DestroyImmediate(band.GetComponent<Collider>());
            band.transform.SetParent(parent, false);
            band.transform.localRotation = rotation;
            var renderer = band.GetComponent<Renderer>();
            renderer.sharedMaterial = _hurtMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (HurtRenderer == null)
            {
                HurtRenderer = renderer;
            }

            return band.transform;
        }

        /// <summary>
        /// 四条色带贴着这一帧的画面边缘:位置与大小按镜头投影算——透视镜头用视野,正交镜头用画面高度。
        /// 这样换档、改分辨率之后提示仍然刚好在边缘上。
        /// </summary>
        private void LayoutBands()
        {
            if (_hurtRoot == null || _hurtBands.Count < 4)
            {
                return;
            }

            _camera = _camera != null ? _camera : Camera.main;
            if (_camera == null)
            {
                return;
            }

            const float distance = 0.7f;
            float height;
            float width;
            if (_camera.orthographic)
            {
                height = _camera.orthographicSize * 2f;
                width = height * _camera.aspect;
            }
            else
            {
                height = 2f * distance * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                width = height * _camera.aspect;
            }

            var band = Mathf.Max(0.12f, height * 0.18f);
            var thickness = Mathf.Max(0.06f, width * 0.035f);
            _hurtRoot.localPosition = new Vector3(0f, 0f, distance);

            // 上下两条横贯画面,左右两条贴着两侧:四条合成一圈边框。厚度取得很薄,不会挡住画面中间。
            var depth = 0.01f;
            _hurtBands[0].localPosition = new Vector3(0f, height * 0.5f - band * 0.5f, 0f);
            _hurtBands[0].localScale = new Vector3(width, band, depth);
            _hurtBands[1].localPosition = new Vector3(0f, -height * 0.5f + band * 0.5f, 0f);
            _hurtBands[1].localScale = new Vector3(width, band, depth);
            _hurtBands[2].localPosition = new Vector3(-width * 0.5f + thickness * 0.5f, 0f, 0f);
            _hurtBands[2].localScale = new Vector3(thickness, height, depth);
            _hurtBands[3].localPosition = new Vector3(width * 0.5f - thickness * 0.5f, 0f, 0f);
            _hurtBands[3].localScale = new Vector3(thickness, height, depth);
        }

        private static void ReleaseMaterial(ref Material material)
        {
            if (material != null)
            {
                Destroy(material);
                material = null;
            }
        }
    }
}
