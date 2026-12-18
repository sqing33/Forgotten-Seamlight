using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;
using Shards.Game.Audio;
using Shards.Game.TestFixtures;
using Shards.Game.UI;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// WP-07:棍棒与法杖的普攻、专属动作(长按蓄力松开)、武器技能在六个视角档位下行为一致;
    /// 以及蓄力/法阵/冷却在暂停时冻结、后台冷却继续。
    /// </summary>
    public sealed class WeaponExpansionPlayModeTests : WeaponCombatTestBase
    {
        private static readonly ViewModeId[] Modes =
        {
            ViewModeId.OverTheShoulder, ViewModeId.FirstPerson, ViewModeId.TopDown3D,
            ViewModeId.SideScroll25D, ViewModeId.SideScroll2D, ViewModeId.TopDown2D,
        };

        private const int CameraSettle = 45;

        [UnityTest]
        public IEnumerator Club_NormalSpecialHoldReleaseAndSkill_BehaveConsistently_InAllSixViewModes()
        {
            Assert.That(ViewModeCatalog.Available.Select(p => p.Id), Is.EquivalentTo(Modes), "前提:走遍全部可用档位。");
            SpawnPlayer(Views);
            yield return null;
            DisablePlayerCrits();
            var club = Weapons.Give("weapon.oak_club");
            var staff = Weapons.Give("weapon.ember_staff");
            Assert.That(club.Combo, Is.Not.Null);
            Assert.That(Weapons.Held, Is.SameAs(club));

            var normalDamage = new List<float>();
            var specialRadius = new List<float>();
            var specialDamage = new List<float>();
            var skillDamage = new List<float>();
            var knockback = new List<float>();

            foreach (var mode in Modes)
            {
                yield return EnterMode(mode);
                if (!ReferenceEquals(Weapons.Held, club))
                {
                    Assert.That(Weapons.Inventory.SwitchTo(club.SlotIndex), Is.True);
                    yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
                }

                Assert.That(Weapons.Held, Is.SameAs(club), mode + ":手持橡木棒");
                yield return AimWorldPoint(mode, new Vector3(Player.Position.x + 3f, Player.Position.y, Player.Position.z), expectRight: true);

                // —— 普攻:横扫命中面前靶子,击退强于普通剑的 0.2 ——
                var normalTarget = DummyAt(Player.Position + Vector3.right * 1.7f, "club-normal-" + mode);
                yield return Tap(Mouse.leftButton);
                Assert.That(Weapons.CurrentAttack, Is.Not.Null, mode + ":普攻键打出棍棒横扫");
                yield return WaitUntilIdle();
                Assert.That(normalTarget.DamagingHits, Is.EqualTo(1), mode + ":棍棒横扫命中一次");
                normalDamage.Add(normalTarget.DamageTaken);
                knockback.Add(normalTarget.KnockbackReceived);
                Assert.That(normalTarget.KnockbackReceived, Is.GreaterThan(0.2f), mode + ":横扫击退强于剑");
                Object.Destroy(normalTarget.gameObject);
                yield return WaitFrames(2);

                // —— 专属动作:长按蓄力后松开砸地 ——
                var slamTarget = DummyAt(Player.Position + Vector3.right * 2.4f, "club-slam-" + mode);
                var released = new List<WeaponSpecialChargeReleasedEvent>();
                Combat.Bus.Subscribe<WeaponSpecialChargeReleasedEvent>(evt => released.Add(evt), this);
                Press(Mouse.rightButton);
                for (var i = 0; i < 120 && !club.IsChargingSpecial; i++) yield return null;
                Assert.That(club.IsChargingSpecial, Is.True, mode + ":按住专属动作键进入蓄力");
                yield return WaitGameSeconds(0.5f);
                Assert.That(club.ChargeFraction, Is.GreaterThan(0.3f), mode + ":蓄力进度推进");
                Assert.That(Player.Unit.Stats.Get(StatIds.MoveSpeed), Is.Not.Zero, "前提:玩家有移动速度");
                Release(Mouse.rightButton);
                for (var i = 0; i < 60 && released.Count == 0; i++) yield return null;
                Assert.That(released.Count, Is.EqualTo(1), mode + ":松开专属动作键释放蓄力砸地");
                Assert.That(released[0].ChargeFraction, Is.GreaterThan(0.3f), mode + ":长按后松开按蓄力比例释放");
                yield return WaitGameSeconds(0.15f);
                Assert.That(slamTarget.DamagingHits, Is.GreaterThanOrEqualTo(1), mode + ":砸地命中范围内靶子");
                var special = club.Def.Special;
                var expectedRadius = special.MinRadius + (special.MaxRadius - special.MinRadius) * released[0].ChargeFraction;
                var expectedScale = special.MinDamageScale + (special.MaxDamageScale - special.MinDamageScale) * released[0].ChargeFraction;
                Assert.That(released[0].Radius, Is.EqualTo(expectedRadius).Within(1e-3f), mode + ":范围随蓄力比例");
                Assert.That(slamTarget.DamageTaken, Is.EqualTo(club.Damage * expectedScale).Within(1e-2f), mode + ":蓄力伤害随比例");
                specialRadius.Add(released[0].Radius);
                specialDamage.Add(slamTarget.DamageTaken);
                Assert.That(slamTarget.KnockbackReceived, Is.GreaterThan(0.5f), mode + ":砸地击退");
                Object.Destroy(slamTarget.gameObject);
                yield return WaitFrames(2);
                yield return WaitUntilIdle();

                // —— 武器技能:原地旋扫 ——
                club.SkillCooldown.Reset();
                var skillTarget = DummyAt(Player.Position + Vector3.right * 2.0f, "club-skill-" + mode);
                yield return Tap(Keyboard.qKey);
                Assert.That(Weapons.CurrentAttack, Is.Not.Null, mode + ":武器技能键放出旋扫");
                yield return WaitUntilIdle();
                Assert.That(skillTarget.DamagingHits, Is.EqualTo(1), mode + ":旋扫命中一次");
                Assert.That(skillTarget.DamageTaken, Is.EqualTo(club.Damage * club.Def.Skill.Timeline.DamageScale).Within(1e-2f), mode + ":技能伤害一致");
                skillDamage.Add(skillTarget.DamageTaken);
                Assert.That(club.SkillCooldown.IsReady, Is.False, mode + ":技能进入冷却");
                Object.Destroy(skillTarget.gameObject);
                yield return WaitFrames(2);
            }

            Assert.That(normalDamage, Is.All.EqualTo(normalDamage[0]).Within(1e-3f), "棍棒普攻伤害六档一致");
            Assert.That(specialDamage, Is.All.EqualTo(specialDamage[0]).Within(0.25f), "棍棒蓄力砸地伤害六档一致(蓄力时长同条件)");
            Assert.That(specialRadius, Is.All.EqualTo(specialRadius[0]).Within(0.2f), "棍棒蓄力范围六档一致");
            Assert.That(skillDamage, Is.All.EqualTo(skillDamage[0]).Within(1e-3f), "棍棒武器技能伤害六档一致");
            Assert.That(knockback, Is.All.GreaterThan(0.2f), "棍棒横扫击退强于剑");
        }

        [UnityTest]
        public IEnumerator Staff_NormalSpecialHoldReleaseAndRune_BehaveConsistently_InAllSixViewModes()
        {
            Assert.That(ViewModeCatalog.Available.Select(p => p.Id), Is.EquivalentTo(Modes), "前提:走遍全部可用档位。");
            SpawnPlayer(Views);
            yield return null;
            DisablePlayerCrits();
            var club = Weapons.Give("weapon.oak_club");
            var staff = Weapons.Give("weapon.ember_staff");
            Assert.That(Weapons.Held, Is.SameAs(club));

            var normalDamage = new List<float>();
            var specialDamage = new List<float>();
            var runeTickDamage = new List<float>();

            foreach (var mode in Modes)
            {
                yield return EnterMode(mode);
                if (!ReferenceEquals(Weapons.Held, staff))
                {
                    Assert.That(Weapons.Inventory.SwitchTo(staff.SlotIndex), Is.True);
                    yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
                }

                Assert.That(Weapons.Held, Is.SameAs(staff), mode + ":手持余烬法杖");
                staff.Gun.Magazine.Tick(10f);
                if (staff.Gun.Magazine.Remaining < staff.Gun.Magazine.Capacity) staff.Gun.Magazine.Tick(staff.Def.Magazine.ReloadDuration + 1f);

                // —— 普攻:元素弹飞向瞄准点并命中 ——
                var boltTarget = DummyAt(Player.Position + Vector3.right * 3.0f, "staff-bolt-" + mode);
                yield return AimWorldPoint(mode, boltTarget.Actor.Center, expectRight: false);
                Press(Mouse.leftButton);
                for (var i = 0; i < 180 && boltTarget.DamagingHits == 0; i++) yield return null;
                Release(Mouse.leftButton);
                Assert.That(boltTarget.DamagingHits, Is.EqualTo(1), mode + ":法杖元素弹命中一次");
                Assert.That(boltTarget.DamageTaken, Is.EqualTo(staff.Damage * staff.Def.Shot.DamageScale).Within(1e-2f), mode + ":元素弹伤害一致");
                normalDamage.Add(boltTarget.DamageTaken);
                Object.Destroy(boltTarget.gameObject);
                yield return WaitFrames(2);
                yield return WaitGameSeconds(0.2f);

                // —— 专属动作:蓄力减速,松开落在瞄准处 ——
                var burstTarget = DummyAt(Player.Position + Vector3.right * 3.0f, "staff-burst-" + mode);
                yield return AimWorldPoint(mode, burstTarget.Actor.Center, expectRight: false);
                var released = new List<WeaponSpecialChargeReleasedEvent>();
                Combat.Bus.Subscribe<WeaponSpecialChargeReleasedEvent>(evt => released.Add(evt), this);
                Press(Mouse.rightButton);
                for (var i = 0; i < 120 && !staff.IsChargingSpecial; i++) yield return null;
                Assert.That(staff.IsChargingSpecial, Is.True, mode + ":按住专属动作键进入蓄力");
                yield return WaitFrames(2);
                var slowedSpeed = Player.Unit.Stats.Get(StatIds.MoveSpeed);
                yield return WaitGameSeconds(0.5f);
                Assert.That(staff.ChargeFraction, Is.GreaterThan(0.3f), mode + ":蓄力进度推进");
                Release(Mouse.rightButton);
                for (var i = 0; i < 60 && released.Count == 0; i++) yield return null;
                Assert.That(released.Count, Is.EqualTo(1), mode + ":松开专属动作键释放落点法术");
                Assert.That(released[0].ChargeFraction, Is.GreaterThan(0.3f), mode + ":长按后松开按蓄力比例释放");
                yield return WaitGameSeconds(0.15f);
                Assert.That(Player.Unit.Stats.Get(StatIds.MoveSpeed), Is.GreaterThan(slowedSpeed), mode + ":松开后取消蓄力减速");
                Assert.That(burstTarget.DamagingHits, Is.GreaterThanOrEqualTo(1), mode + ":落点法术命中瞄准处的靶子");
                var special = staff.Def.Special;
                var expectedScale = special.MinDamageScale + (special.MaxDamageScale - special.MinDamageScale) * released[0].ChargeFraction;
                Assert.That(burstTarget.DamageTaken, Is.EqualTo(staff.Damage * expectedScale).Within(1e-2f), mode + ":落点法术伤害随蓄力比例");
                specialDamage.Add(burstTarget.DamageTaken);
                Object.Destroy(burstTarget.gameObject);
                yield return WaitFrames(2);

                // —— 武器技能:持续法阵只伤范围内目标 ——
                staff.SkillCooldown.Reset();
                var rune = staff.Def.Skill.Rune;
                var inside = DummyAt(Player.Position + Vector3.right * 2.2f, "staff-rune-in-" + mode);
                var outside = DummyAt(Player.Position + Vector3.right * 5.5f, "staff-rune-out-" + mode);
                yield return AimWorldPoint(mode, inside.Actor.Center, expectRight: false);
                yield return Tap(Keyboard.qKey);
                Assert.That(staff.HasActiveRune || Weapons.CurrentAttack != null, Is.True, mode + ":武器技能键开始施法");
                for (var i = 0; i < 180 && inside.DamagingHits == 0; i++) yield return null;
                Assert.That(inside.DamagingHits, Is.GreaterThanOrEqualTo(1), mode + ":法阵只对范围内目标结算");
                Assert.That(outside.Hits, Is.Empty, mode + ":法阵范围外的目标不受影响");
                Assert.That(inside.DamageTaken / inside.DamagingHits, Is.EqualTo(staff.Damage * rune.DamageScale).Within(1e-2f), mode + ":法阵每跳伤害一致");
                runeTickDamage.Add(inside.DamageTaken / inside.DamagingHits);

                for (var i = 0; i < 420 && staff.HasActiveRune; i++) yield return null;
                Assert.That(staff.HasActiveRune, Is.False, mode + ":法阵到时消失");
                Object.Destroy(inside.gameObject);
                Object.Destroy(outside.gameObject);
                yield return WaitFrames(2);
            }

            Assert.That(normalDamage, Is.All.EqualTo(normalDamage[0]).Within(1e-3f), "法杖普攻伤害六档一致");
            Assert.That(specialDamage, Is.All.EqualTo(specialDamage[0]).Within(0.25f), "法杖蓄力落点法术伤害六档一致(蓄力时长同条件)");
            Assert.That(runeTickDamage, Is.All.EqualTo(runeTickDamage[0]).Within(1e-3f), "法杖法阵每跳伤害六档一致");
        }

        [UnityTest]
        public IEnumerator ChargeRuneAndCooldown_FreezeWhilePaused_AndCooldownContinuesInBackground()
        {
            yield return SpawnArmed("weapon.ember_staff");
            var staff = Weapons.Held;
            var club = Weapons.Give("weapon.oak_club");
            Assert.That(staff, Is.Not.Null);
            Assert.That(club, Is.Not.Null);

            // 蓄力:暂停时进度冻结。
            Press(Mouse.rightButton);
            for (var i = 0; i < 120 && !staff.IsChargingSpecial; i++) yield return null;
            yield return WaitGameSeconds(0.2f);
            var chargeBeforePause = staff.ChargeFraction;
            Assert.That(chargeBeforePause, Is.GreaterThan(0f));
            using (Bootstrap.TimeControl.RequestPause("wp07-test"))
            {
                yield return WaitFrames(30);
                Assert.That(staff.ChargeFraction, Is.EqualTo(chargeBeforePause).Within(1e-4f), "暂停时蓄力冻结");
                yield return WaitFrames(30);
                Assert.That(staff.ChargeFraction, Is.EqualTo(chargeBeforePause).Within(1e-4f), "暂停期间一直冻结");
            }

            yield return WaitGameSeconds(0.2f);
            Assert.That(staff.ChargeFraction, Is.GreaterThan(chargeBeforePause), "恢复后蓄力继续");
            Release(Mouse.rightButton);
            yield return WaitFrames(4);

            // 法阵与冷却:暂停时冻结。
            yield return WaitUntilIdle();
            staff.SkillCooldown.Reset();
            yield return Tap(Keyboard.qKey);
            for (var i = 0; i < 180 && !staff.HasActiveRune; i++) yield return null;
            Assert.That(staff.HasActiveRune, Is.True, "法阵已展开");
            var ticks = new List<AreaFieldTickRequest>();
            Combat.Bus.Subscribe<AreaFieldTickRequest>(evt => ticks.Add(evt), this);
            var ticksBeforePause = ticks.Count;
            var cooldownBefore = staff.SkillCooldown.Remaining;
            using (Bootstrap.TimeControl.RequestPause("wp07-test"))
            {
                yield return WaitFrames(40);
                Assert.That(staff.SkillCooldown.Remaining, Is.EqualTo(cooldownBefore).Within(1e-4f), "暂停时武器技能冷却冻结");
                Assert.That(ticks.Count, Is.EqualTo(ticksBeforePause), "暂停时法阵不结算");
                Assert.That(staff.HasActiveRune, Is.True, "暂停时法阵不消失");
            }

            yield return WaitGameSeconds(0.7f);
            Assert.That(ticks.Count, Is.GreaterThan(ticksBeforePause), "恢复后法阵继续按间隔结算");
            Assert.That(staff.SkillCooldown.Remaining, Is.LessThan(cooldownBefore), "恢复后冷却继续计时");

            // 后台冷却:换到另一把武器后冷却照常推进。
            yield return WaitUntilIdle();
            staff.SkillCooldown.Start(staff.Def.Skill.Cooldown);
            var beforeSwap = staff.SkillCooldown.Remaining;
            Assert.That(Weapons.Inventory.SwitchTo(club.SlotIndex), Is.True);
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + 0.3f);
            Assert.That(Weapons.Held, Is.SameAs(club));
            Assert.That(staff.SkillCooldown.Remaining, Is.LessThan(beforeSwap - 0.3f), "武器收起后冷却仍继续计时");
        }

        [UnityTest]
        public IEnumerator NewWeapons_PlayTheirOwnAudioClips()
        {
            yield return SpawnArmed("weapon.oak_club");
            var club = Weapons.Held;
            var staff = Weapons.Give("weapon.ember_staff");
            Assert.That(staff, Is.Not.Null);
            using var audio = new JourneyAudio(Bootstrap);

            // 棍棒挥砍
            ClearSfx();
            yield return Tap(Mouse.leftButton);
            yield return WaitUntilIdle();
            Assert.That(SfxClips(), Does.Contain(WorldAudioCatalog.ClubSwingClip), "棍棒挥砍有自己的音效");

            // 棍棒蓄力砸地
            ClearSfx();
            Press(Mouse.rightButton);
            for (var i = 0; i < 120 && !club.IsChargingSpecial; i++) yield return null;
            yield return WaitGameSeconds(0.2f);
            Release(Mouse.rightButton);
            yield return WaitFrames(4);
            Assert.That(SfxClips(), Does.Contain(WorldAudioCatalog.ClubSlamClip), "棍棒蓄力砸地有自己的音效");

            // 换到法杖:元素弹施法音
            Assert.That(Weapons.Inventory.SwitchTo(staff.SlotIndex), Is.True);
            yield return WaitGameSeconds(Weapons.Inventory.SwapDuration + FrameSeconds * 3f);
            Assert.That(Weapons.Held, Is.SameAs(staff));
            ClearSfx();
            Press(Mouse.leftButton);
            for (var i = 0; i < 120 && !SfxClips().Contains(WorldAudioCatalog.StaffCastClip); i++) yield return null;
            Release(Mouse.leftButton);
            Assert.That(SfxClips(), Does.Contain(WorldAudioCatalog.StaffCastClip), "法杖普攻有自己的施法音");

            // 法杖蓄力落点爆发音
            yield return WaitGameSeconds(0.3f);
            ClearSfx();
            Press(Mouse.rightButton);
            for (var i = 0; i < 120 && !staff.IsChargingSpecial; i++) yield return null;
            yield return WaitGameSeconds(0.2f);
            Release(Mouse.rightButton);
            yield return WaitFrames(4);
            Assert.That(SfxClips(), Does.Contain(WorldAudioCatalog.StaffBurstClip), "法杖蓄力释放有自己的爆发音");
        }

        [Test]
        public void HudWeaponIcons_DistinguishClubAndStaff()
        {
            var symbols = typeof(FieldHud).Assembly.GetType("Shards.Game.UI.FieldHudSymbols");
            Assert.That(symbols, Is.Not.Null);
            var method = symbols.GetMethod("Weapon");
            Assert.That(method, Is.Not.Null);
            Assert.That(method.Invoke(null, new object[] { WeaponType.Club }).ToString(), Is.EqualTo("Club"));
            Assert.That(method.Invoke(null, new object[] { WeaponType.Staff }).ToString(), Is.EqualTo("Staff"));
            Assert.That(method.Invoke(null, new object[] { WeaponType.Sword }).ToString(), Is.EqualTo("Sword"));
            Assert.That(method.Invoke(null, new object[] { WeaponType.Gun }).ToString(), Is.EqualTo("Gun"));
        }

        private void ClearSfx()
        {
            Bootstrap.Audio.StopAllSfx();
            foreach (var source in Bootstrap.Audio.GetComponentsInChildren<AudioSource>())
            {
                if (source != Bootstrap.Audio.MusicSource) source.clip = null;
            }
        }

        private List<string> SfxClips()
        {
            return Bootstrap.Audio.GetComponentsInChildren<AudioSource>()
                .Where(source => source.name.StartsWith("Sfx ") && source.clip != null)
                .Select(source => source.clip.name)
                .ToList();
        }

        private IEnumerator EnterMode(ViewModeId mode)
        {
            Player.Teleport(new Vector3(0f, Arena.FloorHeight, 0f));
            Player.SnapFacing(Vector3.forward);
            Views.Enter(mode, ArenaContext());
            yield return WaitUntilGrounded();
            yield return WaitFrames(CameraSettle);
        }

        private IEnumerator AimWorldPoint(ViewModeId mode, Vector3 worldPoint, bool expectRight)
        {
            if (Views.PointerMode == AimPointerMode.ScreenCenter)
            {
                // 准星档位:用镜头位置而不是出手位置来算朝向,越肩镜头在肩后偏移较大。
                for (var pass = 0; pass < 3; pass++)
                {
                    var to = worldPoint - Bootstrap.MainCamera.transform.position;
                    var horizontal = new Vector2(to.x, to.z).magnitude;
                    var yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    var pitch = -Mathf.Atan2(to.y, horizontal) * Mathf.Rad2Deg;
                    Views.SetLook(yaw, pitch);
                    yield return WaitFrames(2);
                }
            }
            else
            {
                Set(Mouse.position, (Vector2)Bootstrap.MainCamera.WorldToScreenPoint(worldPoint));
            }

            yield return WaitFrames(CameraSettle);
            Assert.That(Player.Combat.Aim.IsValid, Is.True, mode + ":瞄准有效");
            if (expectRight)
            {
                Assert.That(Vector3.Angle(Player.Combat.Aim.PlanarDirection, Vector3.right), Is.LessThan(10f), mode + ":瞄准方向朝右");
            }
        }

        private TestDummy DummyAt(Vector3 position, string id)
        {
            return TestDummy.Create(Combat, position, id);
        }
    }
}
