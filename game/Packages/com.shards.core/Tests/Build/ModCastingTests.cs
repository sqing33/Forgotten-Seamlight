using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// WP-08:模组的三类载体。用真实数据表加一把测试法杖,验证 6 个模组在施法载体上的效果,
    /// 以及同一个穿透模组在近战、远程、施法三类武器间移动时各自采用对应实现、拆装无残留。
    /// </summary>
    public class ModCastingTests
    {
        private const string StaffId = "weapon.test_staff";

        private const string StaffJson = @"{
            ""id"": ""weapon.test_staff"",
            ""nameKey"": ""weapon.rifle.name"",
            ""descKey"": ""weapon.rifle.desc"",
            ""type"": ""staff"",
            ""baseDamage"": 10,
            ""normalDescKey"": ""weapon.gun.normal"",
            ""specialDescKey"": ""weapon.gun.special"",
            ""skillDescKey"": ""weapon.gun.skill"",
            ""shot"": {
                ""id"": ""test_staff.shot"", ""windup"": 0, ""active"": 0, ""recovery"": 0.125,
                ""damageScale"": 1.0, ""stagger"": 3, ""moveSpeedScale"": 0.8,
                ""dodgeCancel"": [""recovery""],
                ""shape"": { ""kind"": ""line"", ""length"": 30, ""radius"": 0.05 }
            },
            ""magazine"": { ""capacity"": 10, ""reloadDuration"": 2 },
            ""projectile"": { ""visual"": ""arcane_bolt"", ""speed"": 30, ""range"": 15, ""radius"": 0.2 },
            ""spread"": 2,
            ""aim"": { ""weakPointDamageMultiplier"": 1.5, ""moveSpeedScale"": 0.5, ""spreadScale"": 0.2 },
            ""skill"": {
                ""cooldown"": 8,
                ""timeline"": {
                    ""id"": ""test_staff.charged"", ""windup"": 0.3, ""active"": 0, ""recovery"": 0.3,
                    ""damageScale"": 2.0, ""stagger"": 20, ""knockback"": 0.5, ""moveSpeedScale"": 0.5,
                    ""shape"": { ""kind"": ""line"", ""length"": 30, ""radius"": 0.2 }
                },
                ""projectile"": { ""visual"": ""arcane_charged"", ""speed"": 30, ""range"": 20, ""radius"": 0.3, ""pierce"": 2 }
            }
        }";

        private static ContentDatabase _content;
        private BuildHarness _h;

        private static ContentDatabase Content()
        {
            if (_content == null)
            {
                DirectoryContentSource real = TestData.RealSource();
                InMemoryContentSource source = TestData.EmptySource();
                var tables = new ContentDatabase();
                for (int i = 0; i < tables.Tables.Count; i++)
                {
                    source.Set(tables.Tables[i].FileName, real.ReadText(tables.Tables[i].FileName));
                }

                string weapons = real.ReadText("weapons.json").TrimEnd();
                weapons = weapons.Substring(0, weapons.Length - 1) + "," + StaffJson + "]";
                source.Set("weapons.json", weapons);
                _content = ContentLoader.Load(source, CoreBehaviors.CreateRegistry()).ThrowIfInvalid().Database;
            }

            return _content;
        }

        [SetUp]
        public void SetUp()
        {
            // 这组测试需要在同一构筑里同时携带剑、枪、法杖,让同一个模组在三类武器间移动。
            Content().Build.Weapons.CarryLimit = 3;
            _h = new BuildHarness(Content(), CoreBehaviors.CreateRegistry(), 811UL);
        }

        private WeaponInstance GiveStaff()
        {
            return _h.Give(StaffId, Rarity.Common);
        }

        /// <summary>连续开枪若干次,返回这段期间总线上发出的全部"生成投射物"请求。</summary>
        private List<SpawnProjectileRequest> FireShots(int shots)
        {
            var requests = new List<SpawnProjectileRequest>();
            _h.Bus.Subscribe<SpawnProjectileRequest>(requests.Add);
            WeaponInstance staff = _h.Build.Weapons.Held;
            Assert.IsNotNull(staff);
            Assert.IsNotNull(staff.Gun, "手持的应当是法杖");
            for (int shot = 0; shot < shots; shot++)
            {
                int before = requests.Count;
                _h.Build.Weapons.TriggerHeld = true;
                int guard = 0;
                while (requests.Count == before && guard++ < 600)
                {
                    _h.Advance(BuildHarness.Frame);
                }

                _h.Build.Weapons.TriggerHeld = false;
                Assert.Greater(requests.Count, before, "应当开出一发");
                guard = 0;
                while (staff.Gun.Runner.IsRunning && guard++ < 600)
                {
                    _h.Advance(BuildHarness.Frame);
                }
            }

            return requests;
        }

        private static bool HasStatus(ProjectileState projectile, string statusId)
        {
            if (projectile.OnHitStatuses == null)
            {
                return false;
            }

            for (int i = 0; i < projectile.OnHitStatuses.Count; i++)
            {
                if (projectile.OnHitStatuses[i].StatusId == statusId)
                {
                    return true;
                }
            }

            return false;
        }

        [Test]
        public void 法杖属于施法类别_测试武器的基础射程为15()
        {
            WeaponInstance staff = GiveStaff();
            Assert.AreEqual(WeaponCategory.Casting, staff.Category);
            Assert.AreEqual(WeaponCategory.Casting, staff.Def.Category);
            _h.Hold(staff);
            SpawnProjectileRequest request = _h.FireOnce();
            Assert.AreEqual(15f, request.Spec.Range, 1e-4f);
        }

        [Test]
        public void 同一穿透模组在近战_远程_施法武器间移动_只生效于所在武器且拆装无重复()
        {
            {
                WeaponInstance sword = _h.Give("weapon.iron_blade", Rarity.Common);
                WeaponInstance gun = _h.Give("weapon.rifle", Rarity.Common);
                WeaponInstance staff = _h.Give(StaffId, Rarity.Common);
                ModInstance mod = _h.GiveMod("mod.pierce");

                Assert.AreEqual(1f, sword.Stats.Get(BuildStatIds.MeleeRange), 1e-6f);
                Assert.AreEqual(0f, gun.Stats.Get(BuildStatIds.ProjectilePierce), 1e-6f);
                Assert.AreEqual(1f, staff.Stats.Get(BuildStatIds.SpellRange), 1e-6f);

                Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Install(mod, sword, 0));
                Assert.AreEqual(1.25f, sword.Stats.Get(BuildStatIds.MeleeRange), 1e-5f);
                Assert.AreEqual(2.75f, sword.GetHitShape(sword.Def.Combo.Stages[0]).Radius, 1e-4f, "2.2 米 × 1.25");
                Assert.AreEqual(0f, gun.Stats.Get(BuildStatIds.ProjectilePierce), 1e-6f);
                Assert.AreEqual(1f, staff.Stats.Get(BuildStatIds.SpellRange), 1e-6f);

                Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Install(mod, gun, 0));
                Assert.AreEqual(1f, sword.Stats.Get(BuildStatIds.MeleeRange), 1e-6f, "离开近战武器后范围恢复");
                Assert.AreEqual(1f, gun.Stats.Get(BuildStatIds.ProjectilePierce), 1e-6f);
                Assert.AreEqual(1f, staff.Stats.Get(BuildStatIds.SpellRange), 1e-6f);

                Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Install(mod, staff, 0));
                Assert.AreEqual(0f, gun.Stats.Get(BuildStatIds.ProjectilePierce), 1e-6f);
                Assert.AreEqual(1.25f, staff.Stats.Get(BuildStatIds.SpellRange), 1e-5f);
                _h.Hold(staff);
                SpawnProjectileRequest shot = _h.FireOnce();
                Assert.AreEqual(18.75f, shot.Spec.Range, 1e-4f, "15 米 × 1.25");

                Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Install(mod, sword, 0));
                Assert.AreEqual(1f, staff.Stats.Get(BuildStatIds.SpellRange), 1e-6f);
                Assert.AreEqual(1.25f, sword.Stats.Get(BuildStatIds.MeleeRange), 1e-5f, "移回来只生效一次");
                Assert.AreEqual(3.5f, sword.GetHitShape(sword.Def.Combo.Stages[sword.Def.Combo.Stages.Count - 1]).Radius, 1e-4f, "终结段 2.8 米 × 1.25");
            }
        }

        [Test]
        public void 分裂模组_施法普攻额外发出两颗小法球且派生不再分裂()
        {
            WeaponInstance staff = GiveStaff();
            _h.Hold(staff);
            ModInstance mod = _h.GiveMod("mod.split");
            Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Install(mod, staff, 0));

            List<SpawnProjectileRequest> requests = FireShots(1);
            Assert.AreEqual(2, requests.Count);
            SpawnProjectileRequest original = requests.Find(r => !r.IsDerived);
            SpawnProjectileRequest shards = requests.Find(r => r.IsDerived);
            Assert.IsNotNull(original);
            Assert.IsNotNull(shards);
            Assert.AreEqual("arcane_bolt", original.Spec.Visual);
            Assert.AreEqual(1, original.Count);
            Assert.AreEqual("arcane_shard", shards.Spec.Visual);
            Assert.AreEqual(2, shards.Count);
            Assert.AreEqual(60f, shards.FanAngle, 1e-4f);
            Assert.AreEqual(8f, shards.Spec.Range, 1e-4f);
            Assert.AreEqual(40f, shards.Spec.Speed, 1e-4f);
            Assert.AreEqual(0.05f, shards.Spec.Radius, 1e-4f);
            Assert.AreEqual(EffectAnchor.Owner, shards.Anchor);
            for (int i = 0; i < shards.Projectiles.Count; i++)
            {
                ProjectileState shard = shards.Projectiles[i];
                Assert.AreEqual(4f, shard.BaseDamage, 1e-3f, "10 点武器伤害 × 0.4");
                Assert.IsTrue(shard.IsDerived);
                Assert.AreEqual(AttackKind.Ranged, shard.Kind);
                Assert.AreSame(staff, shard.Weapon);
            }

            Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Uninstall(mod));
            SpawnProjectileRequest single = _h.FireOnce();
            Assert.AreEqual("arcane_bolt", single.Spec.Visual);
            Assert.AreEqual(15f, single.Spec.Range, 1e-4f);
        }

        [Test]
        public void 灼芯模组_施法每第4发普攻命中附带燃烧()
        {
            WeaponInstance staff = GiveStaff();
            _h.Hold(staff);
            ModInstance mod = _h.GiveMod("mod.ember_core");
            Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Install(mod, staff, 0));

            List<SpawnProjectileRequest> requests = FireShots(4);
            Assert.AreEqual(4, requests.Count);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsFalse(HasStatus(requests[i].Projectiles[0], "status.burn"), "第 " + (i + 1) + " 发不带燃烧");
            }

            Assert.IsTrue(HasStatus(requests[3].Projectiles[0], "status.burn"));
            CombatUnit enemy = _h.Enemy();
            HitResult hit = _h.Combat.Hits.Resolve(requests[3].Projectiles[0].CreateHit(enemy));
            Assert.IsTrue(enemy.Statuses.Has("status.burn"));
            CollectionAssert.Contains(hit.AppliedStatuses, "status.burn");

            Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Uninstall(mod));
            List<SpawnProjectileRequest> after = FireShots(4);
            Assert.AreEqual(4, after.Count);
            for (int i = 0; i < after.Count; i++)
            {
                Assert.IsFalse(HasStatus(after[i].Projectiles[0], "status.burn"), "卸下后不再附带燃烧");
            }
        }

        [Test]
        public void 霜纹模组_施法普攻命中附加冰冻层_卸下后不再附加()
        {
            WeaponInstance staff = GiveStaff();
            _h.Hold(staff);
            ModInstance mod = _h.GiveMod("mod.frost_pattern");
            Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Install(mod, staff, 0));

            SpawnProjectileRequest shot = _h.FireOnce();
            CombatUnit enemy = _h.Enemy();
            _h.Combat.Hits.Resolve(shot.Projectiles[0].CreateHit(enemy));
            Assert.AreEqual(1, enemy.Statuses.GetStacks("status.freeze"));

            Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Uninstall(mod));
            SpawnProjectileRequest after = _h.FireOnce();
            CombatUnit other = _h.Enemy();
            _h.Combat.Hits.Resolve(after.Projectiles[0].CreateHit(other));
            Assert.AreEqual(0, other.Statuses.GetStacks("status.freeze"));
        }

        [Test]
        public void 过载模组_施法伤害提高百分之二十_卸下后恢复()
        {
            WeaponInstance staff = GiveStaff();
            _h.Hold(staff);
            ModInstance mod = _h.GiveMod("mod.overload");
            Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Install(mod, staff, 0));

            SpawnProjectileRequest shot = _h.FireOnce();
            HitResult hit = _h.Combat.Hits.Resolve(shot.Projectiles[0].CreateHit(_h.Enemy()));
            Assert.AreEqual(12f, hit.Damage, 1e-3f, "10 点 × 1.2");

            Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Uninstall(mod));
            SpawnProjectileRequest after = _h.FireOnce();
            HitResult plain = _h.Combat.Hits.Resolve(after.Projectiles[0].CreateHit(_h.Enemy()));
            Assert.AreEqual(10f, plain.Damage, 1e-3f);
        }

        [Test]
        public void 轻量模组_施法收招时间缩短百分之二十_卸下后恢复()
        {
            WeaponInstance staff = GiveStaff();
            ModInstance mod = _h.GiveMod("mod.lightweight");
            Assert.AreEqual(1f, staff.Stats.Get(BuildStatIds.RecoveryTime), 1e-6f);

            Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Install(mod, staff, 0));
            Assert.AreEqual(0.8f, staff.Stats.Get(BuildStatIds.RecoveryTime), 1e-5f);

            Assert.AreEqual(ModChangeResult.Ok, _h.Build.Mods.Uninstall(mod));
            Assert.AreEqual(1f, staff.Stats.Get(BuildStatIds.RecoveryTime), 1e-6f);
        }
    }
}
