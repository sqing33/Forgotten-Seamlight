using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 8.6:第一人称下代码驱动的挥砍动作、可见的刀光轨迹和 D9 的近战目标辅助。
    /// 对应 view-modes"第一人称下完整连击""第一人称近战辅助",并按任务要求截图确认挥砍轨迹可见。
    /// </summary>
    public sealed class FirstPersonMeleeTests : WeaponCombatTestBase
    {
        /// <summary>
        /// view-modes"近战在所有档位完整可用"/场景"第一人称下完整连击":第一人称房间里连续按普攻键,
        /// 剑打出与其他档位段数相同的完整连击,而且挥砍动作与刀光轨迹在画面里看得见。
        /// </summary>
        [UnityTest]
        public IEnumerator FirstPerson_FullSwordCombo_HasTheSameStagesAsEveryOtherMode_AndTheSwingIsVisible()
        {
            RenderProbe.RequireGraphics();
            var stagesInMode = new Dictionary<ViewModeId, List<string>>();
            var bladeStages = new List<string>();
            var trailSamples = 0;
            var trailVisibleFrames = 0;
            var swingingFrames = 0;
            var maxPoseDelta = 0f;

            // 同一个角色、同一把剑,先后进入两个档位:段数与判定都不应因为换档而变。
            SpawnPlayer(Views);
            yield return null;
            DisablePlayerCrits();
            var blade = Weapons.Give("weapon.iron_blade");
            yield return WaitUntilGrounded();

            foreach (var mode in new[] { ViewModeId.OverTheShoulder, ViewModeId.FirstPerson })
            {
                Player.Teleport(Vector3.up * Arena.FloorHeight);
                Player.SnapFacing(Vector3.forward);
                Views.Enter(mode, ArenaContext());
                yield return WaitUntilGrounded();
                yield return AimNorth();
                var dummy = DummyInFront(1.6f);
                var stageIds = new List<string>();
                yield return PlayFullCombo(stageIds, blade.Def.Combo.Stages.Count);

                Assert.That(stageIds, Is.EqualTo(blade.Def.Combo.Stages.ConvertAll(stage => stage.Id)), $"{mode}:依次打出全部三段。");
                Assert.That(dummy.DamagingHits, Is.EqualTo(blade.Def.Combo.Stages.Count), $"{mode}:每一段都命中。");
                stagesInMode[mode] = stageIds;
                bladeStages = blade.Def.Combo.Stages.ConvertAll(stage => stage.Id);

                if (mode != ViewModeId.FirstPerson)
                {
                    Object.Destroy(dummy.gameObject);
                    continue;
                }

                // —— 第一人称:再打一次,这次盯住挥砍动作与刀光轨迹 ——
                var presenter = Presentation;
                Assert.That(presenter, Is.Not.Null);
                var snapshotSaved = false;
                var restPose = presenter.WeaponLocalRotation;
                var trail = presenter.Trail;
                Assert.That(trail, Is.Not.Null, "近战武器有刀光轨迹的渲染器。");

                yield return Tap(Mouse.leftButton);
                var attack = Weapons.CurrentAttack;
                Assert.That(attack, Is.Not.Null);
                for (var i = 0; i < 300 && Weapons.CurrentAttack != null; i++)
                {
                    if (Quaternion.Angle(presenter.WeaponLocalRotation, restPose) > 5f)
                    {
                        swingingFrames++;
                        maxPoseDelta = Mathf.Max(maxPoseDelta, Quaternion.Angle(presenter.WeaponLocalRotation, restPose));
                    }

                    if (presenter.TrailVisible)
                    {
                        trailVisibleFrames++;
                        trailSamples = Mathf.Max(trailSamples, presenter.TrailSampleCount);
                    }

                    // 生效窗口里渲一帧存下来,人工确认刀光是看得见的(任务 8.6 要求截图确认)。
                    if (!snapshotSaved && attack.IsActiveWindow && trail != null && trail.positionCount > 2)
                    {
                        snapshotSaved = true;
                        RenderProbe.Frame frame = null;
                        yield return RenderProbe.Capture(Bootstrap.MainCamera, captured => frame = captured);
                        if (frame != null)
                        {
                            var image = ToTexture(frame);
                            var path = SaveSnapshot("8.6-first-person-swing.png", image);
                            Assert.That(System.IO.File.Exists(path), Is.True, "截图写到了 _work 下。");
                            Object.Destroy(image);
                        }
                    }

                    yield return null;
                }

                yield return WaitUntilIdle();
                Assert.That(swingingFrames, Is.GreaterThan(3), "挥砍动作由代码驱动:武器挂架的旋转每一帧都在变。");
                Assert.That(maxPoseDelta, Is.GreaterThan(40f), $"挥砍幅度明显,实际最大偏转 {maxPoseDelta:F1} 度。");
                Assert.That(trailVisibleFrames, Is.GreaterThan(1), "生效窗口里刀光轨迹可见。");
                Assert.That(trailSamples, Is.GreaterThan(2), "刀光取到了多个取样点,是一道轨迹而不是一个点。");
            }

            Assert.That(stagesInMode[ViewModeId.FirstPerson], Is.EqualTo(bladeStages));
            Assert.That(stagesInMode[ViewModeId.OverTheShoulder], Is.EqualTo(stagesInMode[ViewModeId.FirstPerson]), "两个档位的连击段数相同。");
        }

        /// <summary>
        /// view-modes"近战在所有档位完整可用"/场景"第一人称近战辅助":第一人称下面对近处的敌人普攻,准星略微偏离敌人,
        /// 攻击仍然命中;而偏得太远(超出辅助的偏角上限)的敌人不会被硬吸过来——辅助是"轻度"的。
        /// </summary>
        [UnityTest]
        public IEnumerator FirstPerson_MeleeAssist_LandsOnAnEnemyTheCrosshairBarelyMisses()
        {
            SpawnPlayer(Views);
            yield return null;
            DisablePlayerCrits();
            Weapons.Give("weapon.iron_blade");
            Player.Teleport(Vector3.up * Arena.FloorHeight);
            Player.SnapFacing(Vector3.forward);
            Views.Enter(ViewModeId.FirstPerson, ArenaContext());
            yield return WaitUntilGrounded();
            yield return AimNorth();

            Assert.That(Weapons.MeleeAssistMaxAngle, Is.GreaterThan(0f), "前提:近战辅助是开着的。");

            // 铁刃第一段的扇形是半径 2.2、张角 100 度(半角 50 度)。把靶子放在瞄准方向偏 52 度的位置:
            // 判定形状本来够不着它,而它在辅助的偏角上限之内。
            var origin = Player.Position;
            var slight = DummyAt(origin, 52f, 1.6f, "slightly-off");
            var far = DummyAt(origin, 85f, 1.6f, "way-off");

            var shape = Weapons.Held.GetHitShape(Weapons.Held.Def.Combo.Stages[0]);
            Assert.That(shape.Angle * 0.5f, Is.LessThan(52f), "前提:52 度在扇形之外。");

            yield return Tap(Mouse.leftButton);
            yield return WaitUntilIdle();

            Assert.That(slight.DamagingHits, Is.EqualTo(1), "准星略微偏离时,近战辅助让这一下仍然命中。");
            Assert.That(far.Hits, Is.Empty, "偏得太远的敌人不会被吸过来:辅助只补一点点角度。");
        }

        /// <summary>把读回的一帧转成一张正的图片(像素行是从下往上的,贴图是从上往下的)。</summary>
        private static Texture2D ToTexture(RenderProbe.Frame frame)
        {
            var image = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            var pixels = new Color32[frame.Pixels.Length];
            for (var y = 0; y < RenderProbe.Height; y++)
            {
                var source = (RenderProbe.Height - 1 - y) * RenderProbe.Width;
                var target = y * RenderProbe.Width;
                System.Array.Copy(frame.Pixels, source, pixels, target, RenderProbe.Width);
            }

            image.SetPixels32(pixels);
            image.Apply();
            return image;
        }
    }
}
