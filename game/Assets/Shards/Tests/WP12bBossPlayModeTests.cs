using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>WP-12b 第 3–5 层六位新首领的 PlayMode 定向：BossVisual 模型、两阶段、不可弹反标记、转场无敌与击杀。</summary>
    public sealed class WP12bBossPlayModeTests : EnemyTestBase
    {
        private struct BossSpec
        {
            public string Id;
            public string Model;
            public ViewModeId Mode;
            public string Swing;
            public string Crest;
            public float HalfHeight;
            public float Radius;
        }

        private static readonly BossSpec[] Specs =
        {
            new BossSpec { Id = "enemy.boss.zhe_cheng", Model = "ZheCheng", Mode = ViewModeId.TopDown3D, Swing = "City_Gate", Crest = "Fold_Crest", HalfHeight = 1.75f, Radius = 0.85f },
            new BossSpec { Id = "enemy.boss.jian_ying", Model = "JianYing", Mode = ViewModeId.TopDown3D, Swing = "Blade_Long", Crest = "Shade_Crest", HalfHeight = 1.65f, Radius = 0.75f },
            new BossSpec { Id = "enemy.boss.die_qiao", Model = "DieQiao", Mode = ViewModeId.SideScroll25D, Swing = "Bridge_Rail", Crest = "Bridge_Crest", HalfHeight = 1.8f, Radius = 0.9f },
            new BossSpec { Id = "enemy.boss.zhi_yuan", Model = "ZhiYuan", Mode = ViewModeId.SideScroll25D, Swing = "Kite_Tail_A", Crest = "Kite_Crest", HalfHeight = 1.6f, Radius = 0.72f },
            new BossSpec { Id = "enemy.boss.duan_ge", Model = "DuanGe", Mode = ViewModeId.SideScroll2D, Swing = "Grid_Bar_H", Crest = "Grid_Crest", HalfHeight = 1.85f, Radius = 0.88f },
            new BossSpec { Id = "enemy.boss.que_zhen", Model = "QueZhen", Mode = ViewModeId.SideScroll2D, Swing = "Frame_Chunk_A", Crest = "Frame_Crest", HalfHeight = 1.7f, Radius = 0.8f },
        };

        private void Tick(float dt) => ((ICombatTickable)Enemies).CombatTick(dt);

        [UnityTest] public IEnumerator ZheCheng_TwoPhase_UnparryableMarker_TransitionProtection_AndDeath() => CheckBoss(Specs[0]);
        [UnityTest] public IEnumerator JianYing_TwoPhase_UnparryableMarker_TransitionProtection_AndDeath() => CheckBoss(Specs[1]);
        [UnityTest] public IEnumerator DieQiao_TwoPhase_UnparryableMarker_TransitionProtection_AndDeath() => CheckBoss(Specs[2]);
        [UnityTest] public IEnumerator ZhiYuan_TwoPhase_UnparryableMarker_TransitionProtection_AndDeath() => CheckBoss(Specs[3]);
        [UnityTest] public IEnumerator DuanGe_TwoPhase_UnparryableMarker_TransitionProtection_AndDeath() => CheckBoss(Specs[4]);
        [UnityTest] public IEnumerator QueZhen_TwoPhase_UnparryableMarker_TransitionProtection_AndDeath() => CheckBoss(Specs[5]);

        private IEnumerator CheckBoss(BossSpec spec)
        {
            yield return SpawnPlayerInView(spec.Mode, Vector3.zero);
            Combat.RemoveTickable(Enemies);
            DisablePlayerCrits();
            MakePlayerInvincible();
            // 偏轴 >30°：横向错开 2.6 米。2D 横版的竖直平面只有 x 轴，点就放在这条平面上。
            var offset = spec.Mode == ViewModeId.SideScroll2D ? new Vector3(2.6f, 0f, 0f) : new Vector3(2.6f, 0f, -1.8f);
            var boss = Enemies.Spawn(spec.Id, offset);
            Assert.That(boss.IsBoss, Is.True, spec.Id);

            var visual = boss.transform.Find("BossVisual");
            Assert.That(visual, Is.Not.Null, spec.Id + " 要走 BossVisual 模型管线");
            Assert.That(visual.childCount, Is.EqualTo(1), spec.Id);
            Assert.That(visual.GetChild(0).name, Is.EqualTo(spec.Model), spec.Id);
            var col = boss.GetComponentsInChildren<Collider>();
            Assert.That(col.Length, Is.EqualTo(1), spec.Id);
            Assert.That(col[0].bounds.size.y, Is.EqualTo(spec.HalfHeight * 2f).Within(0.01f), spec.Id + " 碰撞体高度");
            Assert.That(col[0].bounds.extents.x, Is.EqualTo(spec.Radius).Within(0.01f), spec.Id + " 碰撞体半径");
            var modelRoot = visual.GetChild(0);
            var swingPart = modelRoot.Find(spec.Swing);
            Assert.That(swingPart, Is.Not.Null, spec.Id + " 动作件");
            var restRotation = swingPart.localRotation;
            var crest = modelRoot.Find(spec.Crest);
            Assert.That(crest, Is.Not.Null, spec.Id + " 阶段展开件");
            var folded = crest.localScale.magnitude;
            Assert.That(folded, Is.LessThan(0.5f), spec.Id + " 阶段展开件初始收起");

            // 横版档位的预警铺在竖直平面，偏轴看屏面内投影（x/y）；其他档位看水平面（x/z）。
            var delta = Player.Position - boss.Position;
            var toPlayer = (spec.Mode == ViewModeId.SideScroll25D || spec.Mode == ViewModeId.SideScroll2D)
                ? new Vector3(delta.x, delta.y, 0f).normalized
                : Planar(delta).normalized;
            Assert.That(Mathf.Abs(toPlayer.x), Is.GreaterThan(0.5f), "前提：偏轴超过 30°");

            var guard = 0;
            while (boss.CurrentAttack == null && guard++ < 600) Tick(0.02f);
            Assert.That(boss.CurrentAttack, Is.Not.Null, spec.Id + " 应在短时间内在起手");
            Assert.That(boss.CurrentWarning, Is.Not.Null, spec.Id);
            Assert.That(boss.CurrentWarning.HasUnparryableMarker, Is.EqualTo(!boss.CurrentWarning.Parryable), spec.Id + " 不可弹反标记只在不可弹反招上");
            Assert.That(Vector3.Angle(boss.CurrentWarning.Mark.transform.forward, toPlayer), Is.LessThan(0.2f), spec.Id + " 预警朝向偏轴玩家");
            Assert.That(boss.CurrentWarning.Duration, Is.GreaterThanOrEqualTo(0.4f), spec.Id + " 预警首帧");
            Tick(boss.CurrentWarning.Duration * 0.75f);
            Assert.That(Quaternion.Angle(restRotation, swingPart.localRotation), Is.GreaterThan(5f), spec.Id + " 起手动作在动");

            var sawUnparryable = false;
            guard = 0;
            while (!sawUnparryable && guard++ < 3000)
            {
                Tick(0.02f);
                if (boss.CurrentAttack != null && boss.CurrentWarning != null && !boss.CurrentWarning.Parryable)
                {
                    Assert.That(boss.CurrentWarning.HasUnparryableMarker, Is.True, spec.Id + " 不可弹反标记");
                    Assert.That(boss.CurrentWarning.UnparryableMarker.activeInHierarchy, Is.True, spec.Id);
                    sawUnparryable = true;
                }
            }

            Assert.That(sawUnparryable, Is.True, spec.Id + " 应出现不可弹反的招式");

            Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth * 0.5f);
            Assert.That(boss.IsTransitioning, Is.True, spec.Id);
            Assert.That(boss.PhaseIndex, Is.EqualTo(1), spec.Id);
            Assert.That(Player.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.True, spec.Id);
            Assert.That(boss.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.True, spec.Id);
            Assert.That(Strike(Player.Unit, boss.Unit, 20f).Outcome, Is.EqualTo(HitOutcome.PassedThrough), spec.Id);
            Assert.That(Strike(boss.Unit, Player.Unit, 20f).Outcome, Is.EqualTo(HitOutcome.PassedThrough), spec.Id);
            Tick(boss.Def.Boss.TransitionDuration + 0.05f);
            Assert.That(boss.IsTransitioning, Is.False, spec.Id);
            Assert.That(Player.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.False, spec.Id);
            Assert.That(boss.PhaseIndex, Is.EqualTo(1), spec.Id);
            Assert.That(crest.localScale.magnitude, Is.GreaterThan(folded * 4f), spec.Id + " 阶段展开件二阶段展开");

            Assert.That(new HashSet<string>(boss.Def.Boss.Phases[1].Attacks).SetEquals(boss.Def.Boss.Phases[0].Attacks), Is.False, spec.Id);

            Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth * 2f + 100f);
            Assert.That(boss.IsDead, Is.True, spec.Id);
            Assert.That(Enemies.AliveCount, Is.Zero, spec.Id);
        }
    }
}
