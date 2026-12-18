using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Events;
using Shards.Core.Weapons;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Player;
using Shards.Game.Rendering.Readability;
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
        private const float WeaponSkillShakeSeconds = 0.16f;

        private const int MaxBursts = 8;

        private sealed class Effect
        {
            public MeshRenderer Renderer;
            public CombatUnit Target;
            public CombatActor Actor;
            public Vector3 Point;
            public Bounds? Body;
            public bool Killed;
            public float Elapsed;
        }

        private readonly List<Effect> _effects = new List<Effect>();
        private MaterialPropertyBlock _tint;
        private Mesh _hitMesh;
        private Mesh _killMesh;
        private Mesh _hurtMesh;
        private Shader _pulseShader;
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
            _subscriptions.Subscribe<WeaponSkillUsedEvent>(OnWeaponSkillUsed);
            _subscriptions.Subscribe<WeaponSpecialChargeReleasedEvent>(OnSpecialChargeReleased);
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
            ClearVisuals();
            if (_hurtRoot != null) Destroy(_hurtRoot.gameObject);
            if (_hitMesh != null) Destroy(_hitMesh);
            if (_killMesh != null) Destroy(_killMesh);
            if (_hurtMesh != null) Destroy(_hurtMesh);
            ReleaseMaterial(ref _hitMaterial);
            ReleaseMaterial(ref _killMaterial);
            ReleaseMaterial(ref _hurtMaterial);
        }

        private void OnDisable() => ClearVisuals();

        private void ClearVisuals()
        {
            _hurtRemaining = 0f;
            if (_hurtRoot != null) _hurtRoot.gameObject.SetActive(false);
            for (var i = _effects.Count - 1; i >= 0; i--) RemoveEffect(i);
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
            // 只有实际扣血才画命中确认。穿透无敌、被弹反等结算不冒假火花;
            // 原来的外发事件、近战顿帧和震动仍逐次处理,与视觉合并无关。
            if (isActiveAndEnabled && result != null && result.HealthLost > 0f)
            {
                SpawnBurst(delivery, killed);
            }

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

            if (isActiveAndEnabled)
            {
                _hurtRemaining = HurtFlashSeconds;
                ShowHurt();
            }

            Raised?.Invoke(FeedbackKind.PlayerHurt, _character.Center);
            StartShake(HurtShakeSeconds, 1.7f);
        }

        /// <summary>WP-21:武器技能也带一次镜头震动,和命中、受击的震动一样受镜头震动强度设置约束。</summary>
        private void OnWeaponSkillUsed(WeaponSkillUsedEvent evt)
        {
            if (evt == null || evt.Weapon == null || !ReferenceEquals(evt.Weapon.Build, _world.Build))
            {
                return;
            }

            StartShake(WeaponSkillShakeSeconds, 1.1f);
        }

        /// <summary>WP-21:蓄力型专属动作(棍棒/法杖)松开时同样有镜头震动,蓄力越满越强。</summary>
        private void OnSpecialChargeReleased(WeaponSpecialChargeReleasedEvent evt)
        {
            if (evt == null || evt.Weapon == null || !ReferenceEquals(evt.Weapon.Build, _world.Build))
            {
                return;
            }

            StartShake(WeaponSkillShakeSeconds, 0.8f + 0.5f * evt.ChargeFraction);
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

        private static GameSettings CurrentSettings
        {
            get
            {
                var bootstrap = FindAnyObjectByType<GameBootstrap>();
                return bootstrap != null ? bootstrap.Settings : null;
            }
        }

        private static float CurrentShakeStrength => CurrentSettings != null ? CurrentSettings.CameraShakeStrength : 1f;

        /// <summary>WP-21:闪烁强度(0 到 1)缩放屏幕边缘受击闪光等闪烁表现。</summary>
        private static float CurrentFlashStrength => CurrentSettings != null ? CurrentSettings.FlashStrength : 1f;

        /// <summary>WP-21:画面后处理强度(0 到 1)缩放命中碎芒等屏幕空间表现。</summary>
        private static float CurrentPostProcessStrength => CurrentSettings != null ? CurrentSettings.PostProcessStrength : 1f;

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
            if (_hurtRemaining <= 0f) return;
            _hurtRemaining = Mathf.Max(0f, _hurtRemaining - Time.deltaTime);
            if (_hurtRemaining > 0f && !_character.IsDead)
            {
                ShowHurt();
            }
            else if (_hurtRoot != null)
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
                if (effect.Renderer == null || effect.Elapsed >= EffectSeconds
                    || (!ReferenceEquals(effect.Actor, null) && effect.Actor == null))
                {
                    RemoveEffect(i);
                    continue;
                }

                LayoutBurst(effect);
            }
        }

        private void RemoveEffect(int index)
        {
            var renderer = _effects[index].Renderer;
            if (renderer != null)
            {
                renderer.gameObject.SetActive(false);
                Destroy(renderer.gameObject);
            }
            _effects.RemoveAt(index);
        }

        private void SpawnBurst(HitDelivery delivery, bool killed)
        {
            var target = delivery.Result.Hit.Target;
            // 一个目标只有一枚碎芒。相邻帧重复触发只刷新位置与寿命,不叠加透明层。
            var effect = _effects.Find(e => ReferenceEquals(e.Target, target));
            if (effect == null)
            {
                if (_effects.Count == MaxBursts)
                {
                    // 优先让最早的普通命中让位,不让普通命中挤掉整组击杀。
                    var oldest = _effects.FindIndex(e => !e.Killed);
                    if (oldest < 0 && !killed) return;
                    RemoveEffect(Mathf.Max(0, oldest));
                }

                effect = new Effect { Renderer = CreateRenderer("Hit Spark"), Target = target };
            }
            else
            {
                _effects.Remove(effect);
            }
            _effects.Add(effect);

            effect.Point = delivery.Point;
            effect.Actor = delivery.Target;
            // 只取命中瞬间的身体包围盒。俯视时接触点常在躯干下,只推到目标自身的近表面。
            var body = delivery.Target != null ? delivery.Target.GetComponentInChildren<Renderer>() : null;
            effect.Body = body != null ? body.bounds : (Bounds?)null;
            effect.Killed = killed;
            effect.Elapsed = 0f;
            if (killed)
            {
                _killMesh ??= CombatPulseMeshes.Burst(8);
                _killMaterial ??= PulseMaterial(CombatVisualKit.KillColor);
                effect.Renderer.GetComponent<MeshFilter>().sharedMesh = _killMesh;
                effect.Renderer.sharedMaterial = _killMaterial;
            }
            else
            {
                _hitMesh ??= CombatPulseMeshes.Burst(4);
                _hitMaterial ??= PulseMaterial(CombatVisualKit.HitColor);
                effect.Renderer.GetComponent<MeshFilter>().sharedMesh = _hitMesh;
                effect.Renderer.sharedMaterial = _hitMaterial;
            }

            LayoutBurst(effect);
        }

        private void LayoutBurst(Effect effect)
        {
            _camera = _camera != null ? _camera : Camera.main;
            if (_camera == null)
            {
                effect.Renderer.enabled = false;
                return;
            }
            var t = effect.Elapsed / EffectSeconds;
            var depth = _camera.WorldToViewportPoint(effect.Point).z;
            effect.Renderer.enabled = depth > _camera.nearClipPlane;
            if (!effect.Renderer.enabled) return;

            // 沿视线轻推到接触面前,屏幕落点不变,仍做场景深度测试。不随近距离放大盖住敌人。
            var view = _camera.transform;
            var ray = _camera.orthographic ? view.forward : (effect.Point - view.position).normalized;
            var lift = 0.06f;
            if (effect.Body.HasValue)
            {
                var bounds = effect.Body.Value;
                var extents = bounds.extents;
                var nearSurface = Vector3.Dot(effect.Point - bounds.center, ray)
                    + Vector3.Dot(extents, new Vector3(Mathf.Abs(ray.x), Mathf.Abs(ray.y), Mathf.Abs(ray.z)));
                lift += Mathf.Clamp(nearSurface, 0f, 1.2f);
            }
            lift = Mathf.Min(lift, (depth - _camera.nearClipPlane) * 0.8f);
            var spark = effect.Renderer.transform;
            spark.SetPositionAndRotation(effect.Point - ray * lift, view.rotation);
            var height = ProjectionHeight(depth - lift * Vector3.Dot(ray, view.forward));
            var radius = Mathf.Min(effect.Killed ? 0.48f : 0.35f, height * (effect.Killed ? 0.065f : 0.046f));
            spark.localScale = Vector3.one * (radius * Mathf.Lerp(0.74f, 1f, t * 2f));
            var color = effect.Killed ? CombatVisualKit.KillColor : CombatVisualKit.HitColor;
            color.a = (1f - Mathf.SmoothStep(0f, 1f, (t - 0.45f) / 0.55f)) * CurrentPostProcessStrength;
            Tint(effect.Renderer, color);
        }

        private void ShowHurt()
        {
            _camera = _camera != null ? _camera : Camera.main;
            if (_camera == null) return;
            if (_hurtRoot == null)
            {
                _hurtMesh ??= CombatPulseMeshes.HurtFrame();
                _hurtMaterial ??= PulseMaterial(CombatVisualKit.HurtColor);
                HurtRenderer = CreateRenderer("Hurt Indicator");
                HurtRenderer.GetComponent<MeshFilter>().sharedMesh = _hurtMesh;
                HurtRenderer.sharedMaterial = _hurtMaterial;
                _hurtRoot = HurtRenderer.transform;
                _hurtRoot.SetParent(_camera.transform, false);
            }

            var distance = _camera.nearClipPlane + 0.02f;
            var height = ProjectionHeight(distance);
            _hurtRoot.localPosition = Vector3.forward * distance;
            _hurtRoot.localScale = new Vector3(height * _camera.aspect, height, 1f);
            var color = CombatVisualKit.HurtColor;
            color.a = 0.74f * Mathf.SmoothStep(0f, 1f, _hurtRemaining / HurtFlashSeconds) * CurrentFlashStrength;
            Tint(HurtRenderer, color);
            _hurtRoot.gameObject.SetActive(true);
        }

        private float ProjectionHeight(float distance) => _camera.orthographic
            ? 2f * _camera.orthographicSize
            : 2f * distance * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);

        private static MeshRenderer CreateRenderer(string name)
        {
            var body = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            var renderer = body.GetComponent<MeshRenderer>();
            ReadabilityKit.ConfigureRenderer(renderer);
            return renderer;
        }

        private Material PulseMaterial(Color color)
        {
            _pulseShader ??= Resources.Load<Shader>("ShardsCombatPulse");
            // 缺少局部资源时仍可用原透明材质画轮廓,不要中断同一次命中的顿帧和事件。
            return _pulseShader != null && _pulseShader.isSupported
                ? new Material(_pulseShader) { name = "Combat Pulse", color = color }
                : CombatVisualKit.CreateTransparentMaterial(color);
        }

        private void Tint(Renderer renderer, Color color)
        {
            _tint ??= new MaterialPropertyBlock();
            _tint.SetColor("_Color", color);
            _tint.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(_tint);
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
