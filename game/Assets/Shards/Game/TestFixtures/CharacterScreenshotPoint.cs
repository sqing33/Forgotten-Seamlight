using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Game.Characters;
using Shards.Game.Player;
using Shards.Game.Presentation;
using Shards.Game.Screenshots;
using UnityEngine;

namespace Shards.Game.TestFixtures
{
    /// <summary>
    /// 【测试夹具】带动画角色的截图场景点(design.md D21,任务 6.7):
    /// <list type="bullet">
    /// <item><c>character-stand</c>:站立。旁边一根 1.7 米的标尺和一个指向 +Z 的地面箭头,用来读图确认朝向、比例、原点。</item>
    /// <item><c>character-swing</c>:挥砍中。用规则核心的连击状态机发出事件,停在第一段的生效窗口中间。</item>
    /// <item><c>character-gun</c>:持枪开火。停在开枪时间轴的起手末尾(举枪到位)。</item>
    /// <item><c>character-sheet</c>:一个动作的分镜(种子 = <see cref="CharacterMotion"/> 的数值):同一段剪辑等间隔取 8 个时刻排成一排,
    /// 用来对着画面核对"出手"标记和导入结果。</item>
    /// </list>
    /// </summary>
    public sealed class CharacterScreenshotPoint : IScreenshotPoint
    {
        private const int SheetFrames = 8;
        private const float SheetSpacing = 1.5f;

        private static readonly Color Sky = new Color(0.62f, 0.78f, 0.92f);
        private static readonly Color RulerColor = new Color(0.95f, 0.85f, 0.20f);
        private static readonly Color TickColor = new Color(0.15f, 0.15f, 0.18f);
        private static readonly Color ArrowColor = new Color(0.90f, 0.25f, 0.20f);

        private readonly Func<ScreenshotContext, TestArena, IEnumerator> _setup;

        private CharacterScreenshotPoint(string id, string description, Func<ScreenshotContext, TestArena, IEnumerator> setup)
        {
            Id = id;
            Description = description;
            _setup = setup;
        }

        public string Id { get; }

        public string Description { get; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterPoints()
        {
            ScreenshotPoints.Register(new CharacterScreenshotPoint(
                "character-stand",
                "带动画角色:站立,配 1.7 米标尺与指向 +Z 的地面箭头。",
                (context, arena) => Posed(context, arena, null)));

            ScreenshotPoints.Register(new CharacterScreenshotPoint(
                "character-swing",
                "带动画角色:挥砍中(连击第一段,生效窗口中间)。",
                (context, arena) => Posed(context, arena, StartSwing)));

            ScreenshotPoints.Register(new CharacterScreenshotPoint(
                "character-gun",
                "带动画角色:持枪开火(举枪到位的一刻)。",
                (context, arena) => Posed(context, arena, StartShot)));

            ScreenshotPoints.Register(new CharacterScreenshotPoint(
                "character-sheet",
                "带动画角色:一个动作的 8 格分镜(种子 = CharacterMotion 的数值)。",
                Sheet));
        }

        public IEnumerator Setup(ScreenshotContext context)
        {
            var arena = TestArena.Build();
            context.Camera.clearFlags = CameraClearFlags.SolidColor;
            context.Camera.backgroundColor = Sky;
            context.Camera.orthographic = false;
            context.Camera.fieldOfView = 40f;
            return _setup(context, arena);
        }

        private static IEnumerator Posed(ScreenshotContext context, TestArena arena, Action<PlayerCharacter> pose)
        {
            var bootstrap = context.Bootstrap;
            var spawn = arena.PlayerSpawn;
            var player = PlayerFactory.Create(
                new PlayerDependencies
                {
                    Config = bootstrap.Tuning.Player,
                    Input = bootstrap.Input,
                    Displacement = bootstrap.Displacement,
                    Combat = bootstrap.Combat,
                    Interactions = bootstrap.Interactions,
                },
                spawn,
                0f);

            BuildReferences(arena.Root, spawn);

            // 角色面朝 +Z;镜头在它的右前方,所以画面里应该看到脸。
            var eye = spawn + new Vector3(1.9f, 1.45f, 3.4f);
            context.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(spawn + Vector3.up * 0.85f - eye, Vector3.up));

            yield return WaitGameSeconds(0.8f);
            pose?.Invoke(player);
            yield return WaitGameSeconds(0.4f);
        }

        /// <summary>经规则核心的连击状态机打出第一段,并把它推进到生效窗口的中间;之后没有人再推进它,姿势就停在那里。</summary>
        private static void StartSwing(PlayerCharacter player)
        {
            var stage = Timeline("screenshot.swing", 0.2f, 0.2f, 0.4f);
            var combo = new ComboController(player.Unit, new ComboDef
            {
                Stages = new List<AttackTimelineDef> { stage, stage, Timeline("screenshot.finisher", 0.2f, 0.2f, 0.5f) },
                ResetInterval = 1f,
                InputBuffer = 0.2f,
            });
            combo.Press();
            combo.Tick(stage.Windup + stage.Active * 0.5f);
        }

        /// <summary>持枪,开一枪的时间轴停在起手的末尾。</summary>
        private static void StartShot(PlayerCharacter player)
        {
            var driver = player.GetComponent<CharacterAnimationDriver>();
            if (driver != null)
            {
                driver.SetStance(HeldWeaponKind.Gun);
            }

            var shot = Timeline("screenshot.shot", 0.3f, 0f, 0.3f);
            var runner = new AttackRunner(player.Unit);
            runner.Start(shot);
            runner.Tick(shot.Windup * 0.98f);
        }

        private static AttackTimelineDef Timeline(string id, float windup, float active, float recovery)
        {
            return new AttackTimelineDef
            {
                Id = id,
                Windup = windup,
                Active = active,
                Recovery = recovery,
                DamageScale = 1f,
                Shape = new HitShapeDef { Kind = HitShapeKind.Sector, Radius = 2f, Angle = 90f },
            };
        }

        private static IEnumerator Sheet(ScreenshotContext context, TestArena arena)
        {
            var rig = CharacterRigAsset.LoadPlayer();
            var motion = (CharacterMotion)context.Seed;
            var spec = rig != null ? rig.FindMotion(motion) : null;
            if (spec == null)
            {
                Debug.LogError($"[Shards] character-sheet:种子 {context.Seed} 不对应任何有剪辑的动作。");
                yield break;
            }

            Debug.Log($"[Shards] character-sheet:{motion},剪辑 {spec.Clip.name},长 {spec.Length:F3} 秒,出手 {spec.StrikeStart:F3}–{spec.StrikeEnd:F3} 秒。");
            var origin = arena.PlayerSpawn;
            var gun = motion == CharacterMotion.GunHold || motion == CharacterMotion.GunAim || motion == CharacterMotion.GunFire || motion == CharacterMotion.GunChargedShot;
            var models = new List<CharacterModel>();
            for (var i = 0; i < SheetFrames; i++)
            {
                var slot = new GameObject($"Sheet {i}").transform;
                slot.SetParent(arena.Root, false);
                slot.position = origin + Vector3.right * ((i - (SheetFrames - 1) * 0.5f) * SheetSpacing);
                var model = CharacterModel.Create(rig, slot);
                var held = rig.FindProp(gun ? HeldWeaponKind.Gun : HeldWeaponKind.Sword);
                var prop = model.CreateProp(held.Kind, model.HandBone);
                prop.transform.localPosition = held.HandPosition;
                prop.transform.localRotation = held.HandRotation;

                var time = spec.Length * i / (SheetFrames - 1);
                if (spec.Layer == CharacterMotionLayer.Locomotion)
                {
                    model.Graph.SetLocomotionWeight(motion, 1f);
                }
                else
                {
                    model.Graph.SetLocomotionWeight(CharacterMotion.Idle, 1f);
                    model.Graph.SetAction(spec.Layer, motion, 0f);
                }

                model.Graph.SetTime(motion, spec.Loop ? Mathf.Min(time, spec.Length - 1e-3f) : time);
                model.Graph.Evaluate(0f);
                models.Add(model);

                // 每格前面一个小标记:落在出手区间里的那几格标成红色。
                var striking = spec.StrikeEnd > 0f && time >= spec.StrikeStart - 1e-3f && time <= spec.StrikeEnd + 1e-3f;
                PrimitiveKit.Create(PrimitiveType.Cube, "Frame Mark", arena.Root,
                    slot.position + new Vector3(0f, 0.011f, 1.1f), new Vector3(0.5f, 0.02f, 0.12f), striking ? ArrowColor : TickColor, solid: false);
            }

            // 模型面朝 +Z;镜头在右前方斜着看,既能看出前后也能看出左右。
            var center = origin + Vector3.up * 0.8f;
            var eye = center + new Vector3(3.5f, 2.2f, 12.5f);
            context.Camera.fieldOfView = 46f;
            context.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(center - eye, Vector3.up));
            yield return WaitGameSeconds(0.3f);

            // 姿势在上面已经定好;之后没有驱动去改它。
            GC.KeepAlive(models);
        }

        /// <summary>标尺与地面箭头:标尺高 1.7 米,每 0.5 米一道刻度;箭头从角色脚下指向 +Z。</summary>
        private static void BuildReferences(Transform root, Vector3 feet)
        {
            var rulerBase = feet + new Vector3(-0.95f, 0f, 0f);
            PrimitiveKit.Create(PrimitiveType.Cube, "Ruler 1.7m", root, rulerBase + Vector3.up * 0.85f, new Vector3(0.05f, 1.7f, 0.05f), RulerColor, solid: false);
            for (var height = 0.5f; height < 1.7f; height += 0.5f)
            {
                PrimitiveKit.Create(PrimitiveType.Cube, $"Ruler Tick {height:F1}", root, rulerBase + Vector3.up * height, new Vector3(0.22f, 0.03f, 0.07f), TickColor, solid: false);
            }

            PrimitiveKit.Create(PrimitiveType.Cube, "Ruler Top", root, rulerBase + Vector3.up * 1.7f, new Vector3(0.6f, 0.03f, 0.07f), TickColor, solid: false);

            PrimitiveKit.Create(PrimitiveType.Cube, "Forward Arrow Shaft", root, feet + new Vector3(0f, 0.011f, 1.25f), new Vector3(0.1f, 0.02f, 1.3f), ArrowColor, solid: false);
            var head = PrimitiveKit.Create(PrimitiveType.Cube, "Forward Arrow Head", root, feet + new Vector3(0f, 0.011f, 1.9f), new Vector3(0.34f, 0.02f, 0.34f), ArrowColor, solid: false);
            head.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);

            // 原点标记:一个贴地的十字,中心在角色的脚底位置。
            PrimitiveKit.Create(PrimitiveType.Cube, "Origin X", root, feet + new Vector3(0f, 0.012f, 0f), new Vector3(1.2f, 0.02f, 0.04f), TickColor, solid: false);
            PrimitiveKit.Create(PrimitiveType.Cube, "Origin Z", root, feet + new Vector3(0f, 0.012f, 0f), new Vector3(0.04f, 0.02f, 1.2f), TickColor, solid: false);
        }

        private static IEnumerator WaitGameSeconds(float seconds)
        {
            var until = Time.time + seconds;
            while (Time.time < until)
            {
                yield return null;
            }
        }
    }
}
