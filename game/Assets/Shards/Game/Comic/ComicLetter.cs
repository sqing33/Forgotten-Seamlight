using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Game.Combat;
using UnityEngine;

namespace Shards.Game.Comic
{
    /// <summary>一个拟声实字的状态:立着挡弹、被击飞、正在淡出。</summary>
    public enum ComicLetterState
    {
        /// <summary>立在场地上:有碰撞体,挡子弹,也挡路。</summary>
        Idle = 0,

        /// <summary>被击飞:沿路径撞伤所有碰到的战斗单位。</summary>
        Flying = 1,

        /// <summary>缩没中:不再挡任何东西,马上回收。</summary>
        Fading = 2,
    }

    /// <summary>
    /// 一个"实字":美漫世界的规则物体(规格 W06 拟声字)。
    /// 暴击或重击砸出实字,实字挡弹;再被击中就沿来向飞出去,沿途撞谁谁挨打。
    /// 视觉是朝向镜头的粗体拟声字加黑描边;碰撞盒是独立算好的固定盒,不依赖网格生成。
    /// 生命周期由 <see cref="ComicWorld"/> 统一驱动(尊重游戏的暂停与时间控制)。
    /// </summary>
    public sealed class ComicLetter
    {
        /// <summary>字的中心离地高度(米)。</summary>
        public const float CenterY = 1.15f;

        /// <summary>碰撞盒高度(米)。</summary>
        public const float BoxHeight = 1.3f;

        /// <summary>碰撞盒厚度(米):挡弹方向上不需要更厚。</summary>
        public const float BoxDepth = 0.45f;

        /// <summary>击飞初速(米/秒)。</summary>
        public const float FlightSpeed = 15f;

        /// <summary>飞行减速度(米/秒²)。</summary>
        public const float FlightDrag = 11f;

        /// <summary>最长飞行时间(秒)。</summary>
        public const float FlightMaxTime = 1.2f;

        /// <summary>飞行中撞伤判定半径(米)。</summary>
        public const float ImpactRadius = 1.05f;

        /// <summary>淡出时长(秒)。</summary>
        public const float FadeTime = 0.32f;

        public GameObject Root { get; private set; }

        public BoxCollider Collider { get; private set; }

        public ComicLetterState State { get; private set; } = ComicLetterState.Idle;

        public Vector3 Velocity { get; private set; }

        /// <summary>存在总时长(秒),从落地起算。</summary>
        public float Age { get; private set; }

        /// <summary>落地后多久淡出(秒);到点进 Fading。</summary>
        public float Lifetime = 9f;

        /// <summary>把它击飞的一方(结算伤害时记名);没有时为 null。</summary>
        public CombatUnit SourceAttacker { get; private set; }

        public string Word { get; private set; }

        /// <summary>字宽(米),碰撞盒与命中判定都用它。</summary>
        public float Width { get; private set; }

        private readonly ComicWorld _world;
        private GameObject _wordRoot;
        private GameObject _outlineRoot;
        private readonly HashSet<CombatUnit> _struck = new HashSet<CombatUnit>();
        private float _flyAge;
        private float _fade;
        private float _spin;

        private ComicLetter(ComicWorld world)
        {
            _world = world;
        }

        /// <summary>在 position(地面点)立起一个字。材质由世界提供并负责销毁。</summary>
        public static ComicLetter Create(ComicWorld world, string word, Color color, Vector3 position, float characterSize, Material colorMaterial, Material outlineMaterial)
        {
            var letter = new ComicLetter(world) { Word = word };
            letter.Width = ComicGlyphs.WidthOf(word, characterSize);

            letter.Root = new GameObject($"Comic Letter {word}");
            letter.Root.transform.SetParent(world.PropParent, false);
            letter.Root.transform.position = position;

            letter.Collider = letter.Root.AddComponent<BoxCollider>();
            letter.Collider.center = new Vector3(0f, CenterY, 0f);
            letter.Collider.size = new Vector3(letter.Width, BoxHeight, BoxDepth);

            // 黑描边垫在彩字后面、略大略厚:粗线半调的"粗线"。朝向只作用于这两个字根,
            // Root 与碰撞盒保持竖直,挡弹/击飞判定不受档位朝向影响。
            letter._outlineRoot = ComicGlyphs.CreateWord("Outline", word, outlineMaterial, characterSize * 1.12f, letter.Root.transform);
            letter._outlineRoot.transform.localPosition = new Vector3(0f, CenterY - 0.03f, -0.1f);

            letter._wordRoot = ComicGlyphs.CreateWord("Glyph", word, colorMaterial, characterSize, letter.Root.transform);
            letter._wordRoot.transform.localPosition = new Vector3(0f, CenterY, 0f);

            return letter;
        }

        /// <summary>字的视觉中心(世界坐标),命中与飞行判定用它。</summary>
        public Vector3 Center => Root.transform.position + Vector3.up * CenterY;

        /// <summary>被击飞:direction 取水平来向,source 记名。只在 Idle 生效。</summary>
        public void Knock(Vector3 direction, CombatUnit source)
        {
            if (State != ComicLetterState.Idle)
            {
                return;
            }

            var planar = new Vector3(direction.x, 0f, direction.z);
            if (planar.sqrMagnitude < 1e-4f)
            {
                planar = Vector3.forward;
            }

            Velocity = planar.normalized * FlightSpeed;
            SourceAttacker = source;
            State = ComicLetterState.Flying;
            _flyAge = 0f;
            _struck.Clear();
        }

        /// <summary>推进一个时间步;返回假表示该回收了。</summary>
        public bool Tick(float dt, Camera camera)
        {
            if (!(dt > 0f))
            {
                return true;
            }

            Age += dt;
            switch (State)
            {
                case ComicLetterState.Idle:
                    FaceCamera(camera);
                    if (Age >= Lifetime)
                    {
                        BeginFade();
                    }
                    else if (Age >= Lifetime - 1.2f)
                    {
                        // 最后 1.2 秒脉动:字在"擦除"前抖给你看。
                        Root.transform.localScale = Vector3.one * (1f + 0.09f * Mathf.Sin(Age * 14f));
                    }

                    break;

                case ComicLetterState.Flying:
                    FaceCamera(camera);
                    Fly(dt);
                    break;

                case ComicLetterState.Fading:
                    _fade += dt;
                    var k = Mathf.Clamp01(1f - _fade / FadeTime);
                    Root.transform.localScale = Vector3.one * k;
                    if (k <= 0f)
                    {
                        return false;
                    }

                    break;
            }

            return true;
        }

        /// <summary>外部强制淡出(超出存字上限时挤掉最老的)。</summary>
        public void BeginFade()
        {
            if (State == ComicLetterState.Fading)
            {
                return;
            }

            State = ComicLetterState.Fading;
            _fade = 0f;
            Velocity = Vector3.zero;
        }

        private void Fly(float dt)
        {
            _flyAge += dt;

            // 沿途撞伤:飞过的每个战斗单位各挨一次。
            var center = Center;
            var touched = Physics.OverlapSphereNonAlloc(center, ImpactRadius, _overlap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < touched; i++)
            {
                var actor = CombatActor.FromCollider(_overlap[i]);
                _overlap[i] = null;
                if (actor == null || actor.IsDead || !_struck.Add(actor.Unit))
                {
                    continue;
                }

                _world.ResolveImpact(this, actor, actor.Center, Velocity);
            }

            // 前进 + 减速;撞墙就立刻收尾。
            var speed = Velocity.magnitude;
            if (speed > 1e-4f)
            {
                var step = Velocity * dt;
                // 只有房间几何(墙/掩体/台)才拦停实字;穿过敌人身体继续飞,撞伤靠重叠判定。
                var blocked = Physics.Raycast(center, Velocity.normalized, out var rayHit, step.magnitude + 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (!blocked || !_world.IsRoomGeometry(rayHit.collider))
                {
                    Root.transform.position += step;
                }

                Velocity = Vector3.MoveTowards(Velocity, Vector3.zero, FlightDrag * dt);
            }

            if (_wordRoot != null)
            {
                _spin += 640f * dt;
                _wordRoot.transform.localRotation = Quaternion.Euler(0f, 0f, _spin);
            }

            if (Velocity.sqrMagnitude < 9f || _flyAge >= FlightMaxTime)
            {
                BeginFade();
            }
        }

        private void FaceCamera(Camera camera)
        {
            if (camera == null)
            {
                return;
            }

            Quaternion rot;
            if (camera.orthographic)
            {
                // 正交俯视:字根直接抄相机朝向——字面平躺正对天顶,词序与屏幕左到右一致,不镜像,
                // 也不会像 LookRotation(up, forward) 那样把本地 (0,1.15,0) 的子物体平移出房间。
                rot = camera.transform.rotation;
            }
            else
            {
                var toCamera = camera.transform.position - Root.transform.position;
                toCamera.y = 0f;
                rot = toCamera.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(toCamera) : Quaternion.identity;
            }

            _wordRoot.transform.rotation = rot;
            if (_outlineRoot != null)
            {
                _outlineRoot.transform.rotation = rot;
                // 描边永远垫在观者背面:正交档相机在天上,背面是世界向下=本地 +Z;透视档背面=本地 -Z。
                _outlineRoot.transform.localPosition = camera.orthographic
                    ? new Vector3(0f, CenterY - 0.03f, 0.1f)
                    : new Vector3(0f, CenterY - 0.03f, -0.1f);
            }
        }

        private readonly Collider[] _overlap = new Collider[12];
    }
}
