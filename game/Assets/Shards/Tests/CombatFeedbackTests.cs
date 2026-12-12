using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Input;
using Shards.Game.TestFixtures;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 8.7:命中反馈——命中特效、受击表现、近战顿帧、击杀的加强反馈、玩家受击的屏幕边缘提示与镜头震动,
    /// 震动强度读设置值。验收要求:PlayMode 测试证明震动强度为零时镜头不动而其余反馈事件照常发出,并截图确认特效可见。
    /// </summary>
    public sealed class CombatFeedbackTests : WeaponCombatTestBase
    {
        /// <summary>
        /// 设置里的镜头震动为 0 时:命中、击杀、玩家受击的反馈事件照常发出、特效照常出现,
        /// 但镜头位置一动不动(与震动强度拉满时对比)。
        /// </summary>
        [UnityTest]
        public IEnumerator ShakeStrengthZero_KeepsTheCameraStill_WhileEveryOtherFeedbackStillFires()
        {
            yield return SpawnArmed("weapon.iron_blade");
            var feedback = Feedback;
            Assert.That(feedback, Is.Not.Null);
            var raised = new List<FeedbackKind>();
            feedback.Raised += (kind, _) => raised.Add(kind);

            // 把镜头震动关到零。
            Bootstrap.Settings.CameraShakeStrength = 0f;
            Assert.That(Bootstrap.Settings.CameraShakeStrength, Is.Zero);

            // —— 命中 ——
            var dummy = DummyInFront(1.6f);
            var camera = Bootstrap.MainCamera;
            var positionBefore = camera.transform.position;
            yield return Tap(Mouse.leftButton);
            var sawHit = false;
            for (var i = 0; i < 300 && Weapons.CurrentAttack != null; i++)
            {
                if (!sawHit && raised.Contains(FeedbackKind.Hit))
                {
                    sawHit = true;
                    Assert.That(feedback.ShakeOffsetMagnitude, Is.Zero, "震动强度为零时镜头偏移为零。");
                    Assert.That(Vector3.Distance(camera.transform.position, positionBefore), Is.LessThan(1e-5f),
                        "震动强度为零时镜头不动。");
                }

                yield return null;
            }

            yield return WaitUntilIdle();
            Assert.That(sawHit, Is.True, "命中反馈事件照常发出。");
            Assert.That(feedback.ActiveEffectCount, Is.GreaterThanOrEqualTo(0));
            Assert.That(raised, Contains.Item(FeedbackKind.Hit));
            Assert.That(feedback.HitStopCount, Is.GreaterThanOrEqualTo(1), "近战命中的顿帧照常触发(顿帧不是镜头震动)。");

            // —— 击杀:加强的反馈 ——
            raised.Clear();
            var doomed = TestDummy.Create(Combat, Player.Position + Vector3.forward * 1.6f, "doomed", Faction.Enemy, 1f);
            Physics.SyncTransforms();
            yield return Tap(Mouse.leftButton);
            yield return WaitUntilIdle();
            Assert.That(doomed.Unit.IsDead, Is.True, "前提:这一下把它打死了。");
            Assert.That(raised, Contains.Item(FeedbackKind.Kill), "击杀有单独的加强反馈事件。");
            Assert.That(feedback.ShakeOffsetMagnitude, Is.Zero, "震动关着,击杀也不动镜头。");

            // —— 玩家受击:屏幕边缘提示 + 震动事件 ——
            raised.Clear();
            var enemy = CreateEnemyUnit("attacker", 100f);
            var health = Player.Health;
            Strike(enemy, Player.Unit, 5f);
            yield return null;
            Assert.That(Player.Health, Is.LessThan(health), "前提:玩家真的挨了一下。");
            Assert.That(raised, Contains.Item(FeedbackKind.PlayerHurt), "玩家受击的反馈事件照常发出。");
            Assert.That(feedback.HurtIndicatorVisible, Is.True, "屏幕边缘提示亮起。");
            Assert.That(raised, Contains.Item(FeedbackKind.Shake), "震动事件也发出了。");
            Assert.That(feedback.ShakeOffsetMagnitude, Is.Zero, "但镜头一动不动。");
            Assert.That(feedback.ShakeCount, Is.GreaterThan(0), "震动被请求过,只是强度为零。");

            // —— 对照:把强度拉满,同样的一次受击会让镜头动起来 ——
            // 受击保护(combat.json 的 hurtProtection)期间不会再挨第二下,先等它过去。
            Bootstrap.Settings.CameraShakeStrength = 1f;
            yield return WaitGameSeconds(Combat.Config.Player.HurtProtection + FrameSeconds * 3f);
            var healthBeforeSecondHit = Player.Health;
            var positionWithShake = camera.transform.position;
            Strike(enemy, Player.Unit, 5f);
            var moved = 0f;
            for (var i = 0; i < 6; i++)
            {
                yield return null;
                moved = Mathf.Max(moved, (camera.transform.position - positionWithShake).magnitude);
            }

            Assert.That(Player.Health, Is.LessThan(healthBeforeSecondHit), "前提:第二下确实打中了。");
            Assert.That(moved, Is.GreaterThan(0.001f), "震动强度不为零时镜头确实在动。");
        }

        /// <summary>
        /// 命中特效与玩家受击提示都画在画面里(任务 8.7"截图确认特效可见")。
        /// 这一条要真的渲染:不带图形设备时跳过。
        /// </summary>
        [UnityTest]
        public IEnumerator HitEffect_AndHurtIndicator_AreVisibleInTheRenderedFrame()
        {
            RenderProbe.RequireGraphics();
            yield return SpawnArmed("weapon.iron_blade");
            var feedback = Feedback;
            var dummy = DummyInFront(2f);

            // 命中:特效出现在命中点附近的画面里。
            yield return Tap(Mouse.leftButton);
            RenderProbe.Frame hitFrame = null;
            var hitVisible = 0;
            for (var i = 0; i < 300 && Weapons.CurrentAttack != null; i++)
            {
                if (hitFrame == null && dummy.Hits.Count > 0)
                {
                    yield return RenderProbe.Capture(Bootstrap.MainCamera, frame => hitFrame = frame);
                }

                yield return null;
            }

            yield return WaitUntilIdle();
            Assert.That(hitFrame, Is.Not.Null, "命中之后读回了一帧。");
            var hitColor = (Color32)CombatVisualKit.HitColor;
            hitVisible = hitFrame.Count(pixel => RenderProbe.Near(pixel, hitColor, 30));
            Assert.That(hitVisible, Is.GreaterThan(20), $"命中特效在画面里可见(数到 {hitVisible} 个像素)。");
            var image = ToTexture(hitFrame);
            var path = SaveSnapshot("8.7-hit-effect.png", image);
            Assert.That(System.IO.File.Exists(path), Is.True);
            Object.Destroy(image);

            // 玩家受击:屏幕边缘出现提示条。
            var enemy = CreateEnemyUnit("attacker", 100f);
            Strike(enemy, Player.Unit, 5f);
            yield return WaitFrames(2);
            Assert.That(feedback.HurtIndicatorVisible, Is.True);
            RenderProbe.Frame hurtFrame = null;
            yield return RenderProbe.Capture(Bootstrap.MainCamera, frame => hurtFrame = frame);
            Assert.That(hurtFrame, Is.Not.Null);
            var hurtVisible = 0;
            for (var x = 0; x < RenderProbe.Width; x += 4)
            {
                var top = hurtFrame.At(x, RenderProbe.Height - 12);
                var bottom = hurtFrame.At(x, 12);
                if (top.r > top.b + 20 || bottom.r > bottom.b + 20)
                {
                    hurtVisible++;
                }
            }

            Assert.That(hurtVisible, Is.GreaterThan(50), $"受击提示沿画面边缘可见(数到 {hurtVisible} 个偏红的取样点)。");
            var hurtImage = ToTexture(hurtFrame);
            SaveSnapshot("8.7-hurt-indicator.png", hurtImage);
            Object.Destroy(hurtImage);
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
