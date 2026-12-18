using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>WP-12a 第 1–2 层新首领（牧钟 / 留白）的 PlayMode 定向：两阶段、不可弹反标记、转场无敌、偏轴预警与击杀。</summary>
    public sealed class WP12aBossPlayModeTests : EnemyTestBase
    {
        private const string MuZhong = "enemy.boss.mu_zhong";
        private const string LiuBai = "enemy.boss.liu_bai";

        protected override IEnumerator OnSceneReady()
        {
            yield return base.OnSceneReady();
            var crossing = GameContent.LoadCrossing(GameContent.DefaultDataDirectory).Database;
            foreach (var enemy in crossing.Enemies.Items)
            {
                if (!Combat.Content.Enemies.Contains(enemy.Id)) Combat.Content.Enemies.Add(enemy);
            }
        }

        private void Tick(float dt) => ((ICombatTickable)Enemies).CombatTick(dt);

        [UnityTest]
        public IEnumerator MuZhong_TwoPhase_UnparryableMarker_TransitionProtection_AndDeath() => CheckBoss(MuZhong, ViewModeId.OverTheShoulder);

        [UnityTest]
        public IEnumerator LiuBai_FirstPerson_TwoPhase_UnparryableMarker_TransitionProtection_AndDeath() => CheckBoss(LiuBai, ViewModeId.FirstPerson);

        private IEnumerator CheckBoss(string id, ViewModeId mode)
        {
            yield return SpawnPlayerInView(mode, Vector3.zero);
            Combat.RemoveTickable(Enemies);
            DisablePlayerCrits();
            MakePlayerInvincible();
            var boss = Enemies.Spawn(id, new Vector3(2.6f, 0f, -1.8f));
            Assert.That(boss.IsBoss, Is.True, id);

            var visual = boss.transform.Find("BossVisual");
            Assert.That(visual, Is.Not.Null, id + " 要走 BossVisual 模型管线");
            Assert.That(visual.childCount, Is.EqualTo(1), id);
            Assert.That(visual.GetChild(0).name, Is.EqualTo(id == MuZhong ? "MuZhong" : "LiuBai"), id);
            var collider = boss.GetComponentsInChildren<Collider>().Single();
            Assert.That(collider.bounds.size.y, Is.EqualTo(id == MuZhong ? 3.4f : 3.1f).Within(0.01f), id + " 碰撞体高度");
            Assert.That(collider.bounds.extents.x, Is.EqualTo(0.8f).Within(0.01f), id + " 碰撞体半径");
            var modelRoot = visual.GetChild(0);
            var swingPart = modelRoot.Find(id == MuZhong ? "Bell_Tongue" : "Brush_Tip");
            Assert.That(swingPart, Is.Not.Null, id + " 动作件");
            var restRotation = swingPart.localRotation;
            var crest = modelRoot.Find(id == MuZhong ? "Ring_Near" : "Blank_Crest");
            var folded = crest.localScale.magnitude;
            Assert.That(folded, Is.LessThan(0.5f), id + " 阶段展开件初始收起");

            var toPlayer = Planar(Player.Position - boss.Position).normalized;
            Assert.That(Mathf.Abs(toPlayer.x), Is.GreaterThan(0.5f), "前提：偏轴超过 30°");

            var guard = 0;
            while (boss.CurrentAttack == null && guard++ < 600) Tick(0.02f);
            Assert.That(boss.CurrentAttack, Is.Not.Null, id + " 应在短时间内在起手");
            Assert.That(boss.CurrentWarning, Is.Not.Null, id);
            Assert.That(boss.CurrentWarning.HasUnparryableMarker, Is.EqualTo(!boss.CurrentWarning.Parryable), id + " 不可弹反标记只在不可弹反招上");
            Assert.That(Vector3.Angle(boss.CurrentWarning.Mark.transform.forward, toPlayer), Is.LessThan(0.2f), id + " 预警朝向偏轴玩家");
            Assert.That(boss.CurrentWarning.Duration, Is.GreaterThanOrEqualTo(0.4f), id + " 预警首帧");
            Tick(boss.CurrentWarning.Duration * 0.75f);
            Assert.That(Quaternion.Angle(restRotation, swingPart.localRotation), Is.GreaterThan(5f), id + " 起手动作在动");

            // 等到一个不可弹反的招式：预警上有专门的不可弹反标记。
            var sawUnparryable = false;
            guard = 0;
            while (!sawUnparryable && guard++ < 3000)
            {
                Tick(0.02f);
                if (boss.CurrentAttack != null && boss.CurrentWarning != null && !boss.CurrentWarning.Parryable)
                {
                    Assert.That(boss.CurrentWarning.HasUnparryableMarker, Is.True, id + " 不可弹反标记");
                    Assert.That(boss.CurrentWarning.UnparryableMarker.activeInHierarchy, Is.True, id);
                    sawUnparryable = true;
                }
            }

            Assert.That(sawUnparryable, Is.True, id + " 应出现不可弹反的招式");

            // 压到阶段阈值：转场期间双方无敌，之后阶段变化。
            Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth * 0.5f);
            Assert.That(boss.IsTransitioning, Is.True, id);
            Assert.That(boss.PhaseIndex, Is.EqualTo(1), id);
            Assert.That(Player.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.True, id);
            Assert.That(boss.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.True, id);
            Assert.That(Strike(Player.Unit, boss.Unit, 20f).Outcome, Is.EqualTo(HitOutcome.PassedThrough), id);
            Assert.That(Strike(boss.Unit, Player.Unit, 20f).Outcome, Is.EqualTo(HitOutcome.PassedThrough), id);
            Tick(boss.Def.Boss.TransitionDuration + 0.05f);
            Assert.That(boss.IsTransitioning, Is.False, id);
            Assert.That(Player.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.False, id);
            Assert.That(boss.PhaseIndex, Is.EqualTo(1), id);
            Assert.That(crest.localScale.magnitude, Is.GreaterThan(folded * 4f), id + " 阶段展开件二阶段展开");

            // 二阶段攻击集合与一阶段不同。
            Assert.That(new HashSet<string>(boss.Def.Boss.Phases[1].Attacks).SetEquals(boss.Def.Boss.Phases[0].Attacks), Is.False, id);

            Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth * 2f + 100f);
            Assert.That(boss.IsDead, Is.True, id);
            Assert.That(Enemies.AliveCount, Is.Zero, id);
        }
    }
}
