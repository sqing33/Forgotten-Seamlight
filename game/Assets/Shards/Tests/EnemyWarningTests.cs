using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Game.Enemies.Warnings;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 9.2:预警系统——贴地的圆、扇形、矩形、线,时长下限由系统强制,不可弹反的固定标识,
    /// 屏幕外远程攻击的方向提示事件与预警音效事件。对应 enemies 规格"敌人行为的基本构成"里的预警部分。
    /// 这里只依赖预警系统本身(登记为战斗世界的可推进对象),不依赖任务 9.5 的敌人。
    /// </summary>
    public sealed class EnemyWarningTests : GameplayTestBase
    {
        private EnemyWarningSystem _warnings;

        private float Floor => Arena.FloorHeight;

        protected override IEnumerator OnSceneReady()
        {
            yield return base.OnSceneReady();
            _warnings = new EnemyWarningSystem(
                Bootstrap.transform,
                Bootstrap.Rendering.Readability,
                Bootstrap.MainCamera,
                Combat.Content.Difficulty.EnemyRules.MinWarning,
                viewMode: () => Bootstrap.Views.IsActive ? Bootstrap.Views.Current.Id : (ViewModeId?)null);
            Combat.AddTickable(_warnings);
        }

        /// <summary>任务 9.2 的验收:请求的预警时长低于下限时被抬到 0.4 秒(下限读自 difficulty.json)。</summary>
        [UnityTest]
        public IEnumerator Warning_RequestedShorterThanTheMinimum_IsExtendedToTheMinimum()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Floor);
            yield return WaitUntilGrounded();

            var minimum = Combat.Content.Difficulty.EnemyRules.MinWarning;
            Assert.That(minimum, Is.EqualTo(0.4f).Within(1e-4f), "数据表里的预警下限是 0.4 秒。");

            var warning = _warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Sector,
                Position = new Vector3(0f, Floor, 2f),
                Direction = Vector3.forward,
                Radius = 2f,
                Angle = 100f,
                Duration = 0.05f,
                Parryable = true,
                Delivery = EnemyWarningDelivery.Melee,
            });

            Assert.That(warning.Duration, Is.EqualTo(minimum).Within(1e-4f), "低于下限的预警被抬到下限。");
            Assert.That(warning.IsFinished, Is.False);
            Assert.That(_warnings.Active, Does.Contain(warning));

            // 0.25 秒时还在(请求的 0.05 秒已经被抬长),到 0.4 秒之后才结束。
            yield return WaitGameSeconds(0.25f);
            Assert.That(warning.IsFinished, Is.False, "0.25 秒时预警还在显示。");
            Assert.That(warning.Mark, Is.Not.Null);
            Assert.That(warning.Progress, Is.GreaterThan(0.4f), "进度按抬长后的时长推进。");

            yield return WaitGameSeconds(0.3f);
            Assert.That(warning.IsFinished, Is.True, "到下限之后预警结束。");
            Assert.That(_warnings.Active, Is.Empty);
        }

        /// <summary>任务 9.2:每次预警都发出预警音效事件;不可弹反的预警带一个固定的标识。</summary>
        [UnityTest]
        public IEnumerator Warning_RaisesTheAudioCue_AndUnparryableAttacksCarryTheFixedMarker()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Floor);
            yield return WaitUntilGrounded();
            var cues = new List<EnemyWarningAudioCue>();
            _warnings.AudioCueRaised += cues.Add;

            var normal = _warnings.Show(Request(parryable: true, position: new Vector3(-2f, Floor, 2f)));
            var unparryable = _warnings.Show(Request(parryable: false, position: new Vector3(2f, Floor, 2f)));

            Assert.That(cues, Has.Count.EqualTo(2), "每条预警都发出一个音效事件。");
            Assert.That(cues[0].ClipId, Is.EqualTo(EnemyWarningCues.Warning));
            Assert.That(cues[1].ClipId, Is.EqualTo(EnemyWarningCues.Unparryable), "不可弹反用另一个固定条目。");
            Assert.That(normal.HasUnparryableMarker, Is.False);
            Assert.That(unparryable.HasUnparryableMarker, Is.True, "不可弹反的攻击带固定的标识。");
            Assert.That(unparryable.UnparryableMarker.GetComponentInChildren<Renderer>(), Is.Not.Null,
                "标识有可见的几何体,颜色来自可读性色表。");
            Assert.That(unparryable.UnparryableMarker.transform.position.y, Is.GreaterThan(Floor), "标识浮在预警上方。");

            _warnings.ClearAll();
            Assert.That(_warnings.Active, Is.Empty);
        }

        /// <summary>任务 9.2:远程攻击来自画面外时发出方向提示事件;画面内的不发。</summary>
        [UnityTest]
        public IEnumerator RangedWarning_FromOutsideTheCameraView_RaisesTheDirectionCue()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Floor);
            yield return WaitUntilGrounded();
            var cues = new List<EnemyOffscreenCue>();
            _warnings.OffscreenCueRaised += cues.Add;

            // 固定镜头在角色的后上方;放到镜头后面的靶子一定在画面外。
            var behind = TestDummy.Create(Combat, new Vector3(0f, Floor, -30f), "behind-camera");
            var warning = _warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Line,
                Position = new Vector3(0f, Floor, -28f),
                Direction = Vector3.forward,
                Length = 6f,
                Width = 0.3f,
                Duration = 1f,
                Parryable = true,
                Delivery = EnemyWarningDelivery.Ranged,
                Source = behind.Actor,
            });

            Assert.That(cues, Has.Count.EqualTo(1), "画面外的远程攻击发出方向提示。");
            Assert.That(cues[0].Source, Is.SameAs(behind.Actor));
            Assert.That(cues[0].Direction.z, Is.LessThan(-0.5f), "方向从镜头指向攻击来源。");
            Assert.That(warning.IsFinished, Is.False);

            // 画面里的来源(玩家自己)不产生提示;近战同样不产生。
            _warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Line,
                Position = new Vector3(0f, Floor, 0f),
                Direction = Vector3.forward,
                Length = 4f,
                Width = 0.3f,
                Duration = 1f,
                Parryable = true,
                Delivery = EnemyWarningDelivery.Ranged,
                Source = Player.Combat,
            });
            _warnings.Show(new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Sector,
                Position = new Vector3(0f, Floor, -28f),
                Direction = Vector3.forward,
                Radius = 2f,
                Angle = 90f,
                Duration = 1f,
                Parryable = true,
                Delivery = EnemyWarningDelivery.Melee,
                Source = behind.Actor,
            });
            Assert.That(cues, Has.Count.EqualTo(1), "画面内的、以及近战的来源不产生方向提示。");
        }

        /// <summary>屏幕外方向提示只在有"视野外"的档位发出:2D 俯视不发,越肩发。</summary>
        [UnityTest]
        public IEnumerator OffscreenCue_IsSuppressedInTopDown2D()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown2D);
            var cues = new List<EnemyOffscreenCue>();
            _warnings.OffscreenCueRaised += cues.Add;
            var far = TestDummy.Create(Combat, new Vector3(0f, Floor, -22f), "far-behind");

            _warnings.Show(RangedLine(far.Actor, new Vector3(0f, Floor, -21f)));
            Assert.That(cues, Is.Empty, "2D 俯视没有视野外的概念,不发方向提示。");

            Views.Enter(ViewModeId.OverTheShoulder, ArenaContext());
            yield return WaitFrames(2);
            _warnings.Show(RangedLine(far.Actor, new Vector3(0f, Floor, -21f)));
            Assert.That(cues, Has.Count.EqualTo(1), "越肩下同样的预警会发出方向提示。");
        }

        [UnityTest]
        public IEnumerator Chevrons_StayInsideTheLockedShape_AndDisappearOnCancelOrClear()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Floor);
            yield return WaitUntilGrounded();
            var direction = new Vector3(-4f, 0f, 3f).normalized;
            Assert.That(Mathf.Abs(direction.x), Is.GreaterThan(0.5f), "前提:方向明显偏离世界 Z");
            foreach (var sector in new[] { false, true })
            {
                var request = RangedLine(null, new Vector3(1f, Floor, 2f));
                request.Direction = direction;
                request.Parryable = false;
                if (sector)
                {
                    request.Shape = EnemyWarningShape.Sector;
                    request.Angle = 100f;
                    request.Radius = 2f;
                }

                var warning = _warnings.Show(request);
                var child = warning.Mark.transform.Find("Warning Chevrons");
                Assert.That(child, Is.Not.Null, "前提:已生成可见箭纹网格");
                Assert.That(child.GetComponent<Renderer>().enabled, Is.True);
                var mesh = child.GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                Assert.That(vertices.Length, Is.GreaterThanOrEqualTo(6));
                for (var i = 0; i < vertices.Length; i += 6)
                {
                    var tail = child.TransformPoint((vertices[i] + vertices[i + 4]) * 0.5f);
                    var tip = child.TransformPoint(vertices[i + 2]);
                    Assert.That(Vector3.Angle(tip - tail, direction), Is.LessThan(0.1f));
                }

                foreach (var vertex in vertices)
                {
                    var offset = Planar(child.TransformPoint(vertex) - request.Position);
                    if (sector)
                    {
                        Assert.That(Vector3.Angle(offset, direction), Is.LessThan(request.Angle / 2f));
                        Assert.That(offset.magnitude, Is.LessThan(request.Radius));
                    }
                    else
                    {
                        Assert.That(Mathf.Abs(Vector3.Dot(offset, direction)), Is.LessThan((request.Length - request.Width) / 2f));
                        Assert.That(Vector3.Cross(offset, direction).magnitude, Is.LessThan(request.Width / 2f));
                    }
                }

                var badge = warning.UnparryableMarker;
                warning.Cancel();
                warning.Cancel();
                Assert.That(child.gameObject.activeInHierarchy || badge.activeInHierarchy, Is.False);
                var next = _warnings.Show(request);
                _warnings.ClearAll();
                Assert.That(next.Mark.gameObject.activeInHierarchy, Is.False);
                yield return null;
                yield return null;
                Assert.That(mesh == null && child == null && next.Mark == null, Is.True);
            }
        }

        private static EnemyWarningRequest RangedLine(Shards.Game.Combat.CombatActor source, Vector3 position)
        {
            return new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Line,
                Position = position,
                Direction = Vector3.forward,
                Length = 6f,
                Width = 0.3f,
                Duration = 1f,
                Parryable = true,
                Delivery = EnemyWarningDelivery.Ranged,
                Source = source,
            };
        }

        private static EnemyWarningRequest Request(bool parryable, Vector3 position)
        {
            return new EnemyWarningRequest
            {
                Shape = EnemyWarningShape.Circle,
                Position = position,
                Direction = Vector3.forward,
                Radius = 1.5f,
                Duration = 1f,
                Parryable = parryable,
                Delivery = EnemyWarningDelivery.Area,
            };
        }
    }
}
