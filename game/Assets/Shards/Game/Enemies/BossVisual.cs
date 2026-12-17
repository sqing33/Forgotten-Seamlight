using Shards.Game.Rendering;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Enemies
{
    /// <summary>只采样刚性分件。移动、转向、阶段保护、命中与死亡始终由敌人根物体驱动。</summary>
    internal sealed class BossVisual : MonoBehaviour
    {
        private GameObject _model;
        private AnimationClip _clip;
        private Material _pigment;
        private Material _seam;
        private Material _rim;
        private LineRenderer _ring;
        private float _frame;

        internal static EnemySilhouette Build(Transform root, string id, float halfHeight, float radius, float scale)
        {
            // 沿用原 Body 胶囊的中心和非均匀缩放，不给手臂、笔、浪或阶段装饰加碰撞。
            var body = new GameObject("Body").transform;
            body.SetParent(root, false);
            body.localPosition = Vector3.up * halfHeight;
            body.localScale = new Vector3(radius * 2f, halfHeight, radius * 2f);
            var collider = body.gameObject.AddComponent<CapsuleCollider>();
            collider.radius = 0.5f;
            collider.height = 2f;
            var view = new GameObject("BossVisual").AddComponent<BossVisual>();
            view.transform.SetParent(root, false);
            var services = root.GetComponentInParent<RenderingServices>();
            if (services == null) services = root.gameObject.AddComponent<RenderingServices>();
            var renderer = view.Bind(id, scale, services.Style.GetMaterial(StyleSlot.BossBody));
            view.DrawFootprint(radius);
            return new EnemySilhouette(collider, renderer, Color.white, body.localPosition);
        }

        private Renderer Bind(string id, float scale, Material source)
        {
            var path = "Bosses/" + id;
            _model = Instantiate(Resources.Load<GameObject>(path), transform, false);
            _model.name = id;
            transform.localScale = Vector3.one * scale;
            // SampleAnimation 在 Player 构建中要求模型对象持有启用的 Animator。
            // FBX 预制体可能没有导入 Animator，运行时补齐且不接管动作控制器。
            var animator = _model.GetComponent<Animator>();
            if (animator == null) animator = _model.AddComponent<Animator>();
            animator.enabled = true;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _clip = Resources.LoadAll<AnimationClip>(path)[0];
            _pigment = new Material(source) { name = id + " Pigment", color = Color.white,
                mainTexture = Resources.Load<Texture2D>(path + "_Pigment") };
            _pigment.SetFloat("_OutlineWidth", 0.85f);
            _pigment.SetFloat("_OutlineMaxWorld", 0.012f);
            _pigment.SetColor("_EmissionColor", Color.black);
            _seam = new Material(source) { name = id + " Seam", color = new Color(1f, 0.4f, 0.12f) };
            _seam.SetColor("_EmissionColor", new Color(1f, 0.51f, 0.12f));
            _seam.SetFloat("_OutlineWidth", 0f);
            var parts = _model.GetComponentsInChildren<MeshRenderer>();
            foreach (var part in parts)
            {
                var slots = part.sharedMaterials;
                for (var i = 0; i < slots.Length; i++)
                    slots[i] = slots[i].name.EndsWith("_Seam", System.StringComparison.Ordinal) ? _seam : _pigment;
                part.sharedMaterials = slots;
            }
            Sample(1f);
            return System.Array.Find(parts, p => p.name == "Waist" || p.name == "Undertow");
        }

        // 素色细环只标注实体半径，避开红橙预警色。独立于随姿态伸展的轮廓。
        private void DrawFootprint(float radius)
        {
            var ring = _ring = new GameObject("Body boundary").AddComponent<LineRenderer>();
            ring.transform.SetParent(transform.parent, false);
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.widthMultiplier = 0.045f;
            ring.positionCount = 48;
            ring.shadowCastingMode = ShadowCastingMode.Off;
            ring.generateLightingData = true;
            _rim = new Material(_seam) { name = "Body boundary", color = Color.black };
            _rim.SetColor("_EmissionColor", new Color(0.94f, 0.96f, 0.88f));
            ring.sharedMaterial = _rim;
            for (var i = 0; i < ring.positionCount; i++)
                ring.SetPosition(i, Quaternion.Euler(0f, 360f * i / ring.positionCount, 0f) * Vector3.forward * radius
                    + Vector3.up * 0.055f);
        }

        internal void HideBoundary() => _ring.enabled = false;

        internal void SetFlash(bool on) => _pigment.SetColor("_EmissionColor", on ? Color.white : Color.black);

        internal void Pose(EnemyActor enemy, float transitionRemaining)
        {
            // 源动作 1–90 帧。按实际起手/生效/收招进度取样，停顿和追划不用另一个时钟。
            var second = enemy.PhaseIndex > 0;
            var progress = enemy.Attack.PhaseProgress;
            switch (enemy.State)
            {
                case EnemyState.PhaseChange:
                    Sample(Mathf.Lerp(42f, 55f, 1f - transitionRemaining / enemy.Def.Boss.TransitionDuration));
                    break;
                case EnemyState.Windup:
                    // 最后四分之一起手从蓄力过渡到释放，峰值落在规则生效的第一帧。
                    var windup = second ? 64f : 19f;
                    Sample(progress < 0.75f
                        ? Mathf.Lerp(second ? 55f : 1f, windup, progress / 0.75f)
                        : Mathf.Lerp(windup, second ? 74f : 26f, (progress - 0.75f) * 4f));
                    break;
                case EnemyState.Attacking:
                    Sample(second ? Mathf.Lerp(74f, 76f, progress) : Mathf.Lerp(26f, 28f, progress));
                    break;
                case EnemyState.Recovery:
                    Sample(second ? Mathf.Lerp(76f, 90f, progress) : Mathf.Lerp(28f, 42f, progress));
                    break;
                default:
                    Sample(second ? 90f : 1f);
                    break;
            }
        }

        private void Sample(float frame)
        {
            if (_frame == frame) return;
            _frame = frame;
            _clip.SampleAnimation(_model, (frame - 1f) / _clip.frameRate);
        }

        private void OnDestroy()
        {
            Destroy(_pigment);
            Destroy(_seam);
            Destroy(_rim);
        }
    }
}
