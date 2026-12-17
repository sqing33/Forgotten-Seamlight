using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Randomness;
using Shards.Core.Stats;
using Shards.Core.Tests.Combat;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// 任务组 3 的测试数据:三把武器、几个模组、遗物、加成、主动技能和标签,以及它们各自的简单行为类。
    /// 这里的物品只用来验证武器库存与构筑的规则(作用范围、上限、替换流程);
    /// 正式的物品在 3.6、3.7 的测试里用仓库里的数据表单独验证。数值只用于测试。
    /// </summary>
    internal static class BuildFixtures
    {
        public const float Frame = 1f / 60f;

        public const string Sword = "weapon.test_sword";
        public const string Rapier = "weapon.test_rapier";
        public const string Gun = "weapon.test_gun";

        /// <summary>火焰标签的模组:近战时所在武器伤害 +50%,远程时 +20% 并且投射物多穿透 1 个。</summary>
        public const string PowerMod = "mod.test_power";

        /// <summary>冰霜标签的模组:效果同上,用来凑不同的标签。</summary>
        public const string FrostMod = "mod.test_frost";

        /// <summary>疾风标签的模组。</summary>
        public const string WindMod = "mod.test_wind";

        /// <summary>同时带火焰和疾风两个标签的模组。</summary>
        public const string DualMod = "mod.test_dual";

        /// <summary>遗物:击杀后短暂提高移动速度。</summary>
        public const string HasteRelic = "relic.test_haste";

        /// <summary>遗物 relic.test_1 … relic.test_9:生命上限 +10。前两件带火焰标签。</summary>
        public const string PlainRelicPrefix = "relic.test_";

        /// <summary>加成:武器攻击命中时附加燃烧。</summary>
        public const string BurnBoon = "boon.test_burn";

        /// <summary>加成:伤害提高,1 到 3 级分别是 10%、20%、30%。</summary>
        public const string DamageBoon = "boon.test_damage";

        public const string PulseSkill = "skill.test_pulse";
        public const string OtherSkill = "skill.test_other";

        public const string FireTag = "tag.fire";
        public const string FrostTag = "tag.frost";
        public const string WindTag = "tag.wind";

        public const float MeleeBonus = 0.5f;
        public const float RangedBonus = 0.2f;
        public const float HasteBonus = 0.3f;
        public const float HasteDuration = 2f;
        public const float FireResonanceHealth = 25f;
        public const float FireResonanceHealthTier2 = 60f;

        private static ContentLoadResult _content;

        /// <summary>规则核心内置的行为加上测试用的行为。</summary>
        public static BehaviorRegistry Registry()
        {
            BehaviorRegistry registry = CoreBehaviors.CreateRegistry();
            registry.Register<IModBehavior>("test.mod.power", () => new PowerModBehavior());
            registry.Register<IRelicBehavior>("test.relic.haste", () => new HasteRelicBehavior());
            registry.Register<IRelicBehavior>("test.relic.health", () => new HealthRelicBehavior());
            registry.Register<IBoonBehavior>("test.boon.burn", () => new BurnBoonBehavior());
            registry.Register<IBoonBehavior>("test.boon.damage", () => new DamageBoonBehavior());
            registry.Register<ISkillBehavior>("test.skill.pulse", () => new PulseSkillBehavior());
            registry.Register<IResonanceBehavior>("test.resonance.health", () => new HealthResonanceBehavior());
            return registry;
        }

        /// <summary>测试数据的加载结果(已通过校验)。</summary>
        public static ContentLoadResult Content()
        {
            if (_content == null)
            {
                _content = ContentLoader.Load(Source(), Registry()).ThrowIfInvalid();
            }

            return _content;
        }

        public static InMemoryContentSource Source()
        {
            return TestData.EmptySource()
                .Set("tags.json", TagsJson())
                .Set("weapons.json", WeaponsJson())
                .Set("mods.json", ModsJson())
                .Set("relics.json", RelicsJson())
                .Set("boons.json", BoonsJson())
                .Set("skills.json", SkillsJson())
                .Set("localization/zh-Hans.json", TestData.BaseLocalization(LocalizationEntries()));
        }

        /// <summary>把一段 JSON 解析出来、改动之后再写回文本。用来构造"某个字段不对"的数据。</summary>
        public static string Mutate(string json, System.Action<Newtonsoft.Json.Linq.JToken> change)
        {
            Newtonsoft.Json.Linq.JToken root = Newtonsoft.Json.Linq.JToken.Parse(json);
            change(root);
            return root.ToString();
        }

        /// <summary>数组形式的表里 id 为给定值的那一条。</summary>
        public static Newtonsoft.Json.Linq.JObject Entry(Newtonsoft.Json.Linq.JToken table, string id)
        {
            foreach (Newtonsoft.Json.Linq.JToken item in (Newtonsoft.Json.Linq.JArray)table)
            {
                if ((string)item["id"] == id)
                {
                    return (Newtonsoft.Json.Linq.JObject)item;
                }
            }

            throw new KeyNotFoundException(id);
        }

        private static string TagsJson()
        {
            return @"[
                { ""id"": ""tag.fire"", ""nameKey"": ""t.name"", ""behavior"": ""test.resonance.health"",
                  ""resonances"": [
                    { ""count"": 2, ""descKey"": ""t.resonance"", ""values"": { ""health"": 25 } },
                    { ""count"": 4, ""descKey"": ""t.resonance"", ""values"": { ""health"": 60 } }
                  ] },
                { ""id"": ""tag.frost"", ""nameKey"": ""t.name"", ""behavior"": ""test.resonance.health"",
                  ""resonances"": [ { ""count"": 2, ""descKey"": ""t.resonance"", ""values"": { ""health"": 5 } } ] },
                { ""id"": ""tag.wind"", ""nameKey"": ""t.name"", ""behavior"": ""test.resonance.health"",
                  ""resonances"": [ { ""count"": 2, ""descKey"": ""t.resonance"", ""values"": { ""health"": 7 } } ] }
            ]";
        }

        private static string WeaponsJson()
        {
            string swordSkill = @"{ ""cooldown"": 6, ""timeline"": {
                ""windup"": 0.1, ""active"": 0.2, ""recovery"": 0.3, ""damageScale"": 2.0, ""stagger"": 30, ""lunge"": 5,
                ""shape"": { ""kind"": ""box"", ""length"": 5, ""width"": 1.5 } } }";
            string rapierSkill = swordSkill.Replace(@"""cooldown"": 6", @"""cooldown"": 4").Replace(@"""lunge"": 5", @"""lunge"": 7");
            string rapierCombo = WeaponFixtures.SwordComboJson.Replace(@"""windup"": 0.1,", @"""windup"": 0.05,");
            string gunSkill = @"{ ""cooldown"": 8, ""timeline"": {
                ""windup"": 0.3, ""active"": 0, ""recovery"": 0.3, ""damageScale"": 5.0, ""stagger"": 20,
                ""shape"": { ""kind"": ""line"", ""length"": 40, ""radius"": 0.3 } },
                ""projectile"": { ""visual"": ""charged"", ""speed"": 50, ""range"": 40, ""radius"": 0.3, ""pierce"": 3 } }";
            return "["
                + Weapon(Sword, "sword", 20, @"""combo"": " + WeaponFixtures.SwordComboJson + @", ""skill"": " + swordSkill)
                + "," + Weapon(Rapier, "sword", 14, @"""combo"": " + rapierCombo + @", ""skill"": " + rapierSkill)
                + "," + Weapon(Gun, "gun", 6,
                    @"""shot"": " + WeaponFixtures.GunShotJson + @", ""magazine"": " + WeaponFixtures.GunMagazineJson
                    + @", ""projectile"": { ""visual"": ""bullet"", ""speed"": 60, ""range"": 30, ""radius"": 0.05 }"
                    + @", ""spread"": 2, ""aim"": { ""weakPointDamageMultiplier"": 1.5, ""moveSpeedScale"": 0.5, ""spreadScale"": 0.25 }"
                    + @", ""skill"": " + gunSkill)
                + "]";
        }

        private static string Weapon(string id, string type, float damage, string body)
        {
            return @"{ ""id"": """ + id + @""", ""nameKey"": ""t.name"", ""descKey"": ""t.desc"", ""type"": """ + type
                + @""", ""baseDamage"": " + damage.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + @", ""normalDescKey"": ""t.desc"", ""specialDescKey"": ""t.desc"", ""skillDescKey"": ""t.desc"", " + body + " }";
        }

        private static string ModsJson()
        {
            return "[" + Mod(PowerMod, @"""tag.fire""") + "," + Mod(FrostMod, @"""tag.frost""") + "," + Mod(WindMod, @"""tag.wind""")
                + "," + Mod(DualMod, @"""tag.fire"", ""tag.wind""") + "]";
        }

        private static string Mod(string id, string tags)
        {
            return @"{ ""id"": """ + id + @""", ""nameKey"": ""t.name"", ""meleeDescKey"": ""t.mod.melee"", ""rangedDescKey"": ""t.mod.ranged"", ""castingDescKey"": ""t.mod.casting"",
                ""rarity"": ""rare"", ""tags"": [" + tags + @"], ""behavior"": ""test.mod.power"",
                ""values"": { ""meleeBonus"": 0.5, ""rangedBonus"": 0.2, ""pierce"": 1 } }";
        }

        private static string RelicsJson()
        {
            var items = new List<string>();
            items.Add(@"{ ""id"": """ + HasteRelic + @""", ""nameKey"": ""t.name"", ""descKey"": ""t.relic.haste"", ""rarity"": ""common"",
                ""tags"": [""tag.wind""], ""behavior"": ""test.relic.haste"", ""values"": { ""speedBonus"": 0.3, ""duration"": 2 } }");
            for (int i = 1; i <= 9; i++)
            {
                string tag = i <= 2 ? "tag.fire" : "tag.frost";
                string rarity = i == 9 ? "epic" : "common";
                items.Add(@"{ ""id"": """ + PlainRelicPrefix + i + @""", ""nameKey"": ""t.name"", ""descKey"": ""t.relic.health"", ""rarity"": """ + rarity + @""",
                    ""tags"": [""" + tag + @"""], ""behavior"": ""test.relic.health"", ""values"": { ""health"": 10 } }");
            }

            return "[" + string.Join(",", items.ToArray()) + "]";
        }

        private static string BoonsJson()
        {
            return @"[
                { ""id"": """ + BurnBoon + @""", ""nameKey"": ""t.name"", ""descKey"": ""t.boon.burn"", ""rarity"": ""rare"", ""target"": ""normal"",
                  ""behavior"": ""test.boon.burn"", ""levels"": [ { ""chance"": 1 }, { ""chance"": 1 }, { ""chance"": 1 } ] },
                { ""id"": """ + DamageBoon + @""", ""nameKey"": ""t.name"", ""descKey"": ""t.boon.damage"", ""rarity"": ""common"", ""target"": ""general"",
                  ""behavior"": ""test.boon.damage"", ""levels"": [ { ""bonus"": 0.1 }, { ""bonus"": 0.2 }, { ""bonus"": 0.3 } ] }
            ]";
        }

        private static string SkillsJson()
        {
            return @"[
                { ""id"": """ + PulseSkill + @""", ""nameKey"": ""t.name"", ""descKey"": ""t.skill"", ""rarity"": ""rare"", ""cooldown"": 10,
                  ""behavior"": ""test.skill.pulse"", ""values"": { ""damage"": 30, ""radius"": 4 } },
                { ""id"": """ + OtherSkill + @""", ""nameKey"": ""t.name"", ""descKey"": ""t.skill"", ""rarity"": ""rare"", ""cooldown"": 5,
                  ""behavior"": ""test.skill.pulse"", ""values"": { ""damage"": 10, ""radius"": 2 } }
            ]";
        }

        private static string LocalizationEntries()
        {
            return @", ""t.name"": ""测试物品"", ""t.desc"": ""测试说明"""
                + @", ""t.resonance"": ""持有 {count} 件:生命上限 +<num>{health}</num>"""
                + @", ""t.mod.melee"": ""所在武器伤害 +<num>{meleeBonus:0%}</num>"""
                + @", ""t.mod.ranged"": ""所在武器伤害 +<num>{rangedBonus:0%}</num>,投射物多穿透 <num>{pierce}</num> 个敌人"""
                + @", ""t.mod.casting"": ""施法伤害 +<num>{meleeBonus:0%}</num>"""
                + @", ""t.relic.haste"": ""击杀后移动速度 +<num>{speedBonus:0%}</num>,持续 <num>{duration}</num> 秒"""
                + @", ""t.relic.health"": ""生命上限 +<num>{health}</num>"""
                + @", ""t.boon.burn"": ""武器攻击命中时有 <num>{chance:0%}</num> 几率附加<kw>燃烧</kw>"""
                + @", ""t.boon.damage"": ""伤害 +<num>{bonus:0%}</num>(等级 {level}/{maxLevel})"""
                + @", ""t.skill"": ""对半径 <num>{radius}</num> 米内的敌人造成 <num>{damage}</num> 点伤害,冷却 <num>{cooldown}</num> 秒""";
        }

        /// <summary>测试模组:近战和远程给所在武器加不同幅度的伤害,远程另加穿透。</summary>
        private sealed class PowerModBehavior : ModBehavior
        {
            protected override void InstallMelee(ModContext context)
            {
                context.Effects.AddModifier(context.Weapon.Stats, StatIds.DamageDealt, ModifierKind.Multiply, 1f + context.Value("meleeBonus"));
            }

            protected override void InstallRanged(ModContext context)
            {
                context.Effects.AddModifier(context.Weapon.Stats, StatIds.DamageDealt, ModifierKind.Multiply, 1f + context.Value("rangedBonus"));
                context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.ProjectilePierce, ModifierKind.Add, context.Value("pierce"));
            }
        }

        /// <summary>测试遗物:击杀后短暂提高移动速度。</summary>
        private sealed class HasteRelicBehavior : IRelicBehavior
        {
            public void ValidateDef(ContentDef def, ContentIssueReporter issues)
            {
            }

            public void Activate(RelicContext context)
            {
                TimedModifier haste = context.Effects.AddTimedModifier(
                    context.Player.Stats, StatIds.MoveSpeed, ModifierKind.Multiply, 1f + context.Value("speedBonus"));
                float duration = context.Value("duration");
                CombatUnit player = context.Player;
                context.Effects.Subscribe<UnitKilledEvent>(evt =>
                {
                    if (ReferenceEquals(evt.Killer, player))
                    {
                        haste.Start(duration);
                    }
                });
            }
        }

        /// <summary>测试遗物:生命上限提高。</summary>
        private sealed class HealthRelicBehavior : IRelicBehavior
        {
            public void ValidateDef(ContentDef def, ContentIssueReporter issues)
            {
            }

            public void Activate(RelicContext context)
            {
                context.Effects.AddModifier(context.Player.Stats, StatIds.MaxHealth, ModifierKind.Add, context.Value("health"));
            }
        }

        /// <summary>测试加成:武器攻击命中时附加燃烧(加在角色的附魔上,所以对所有武器生效)。</summary>
        private sealed class BurnBoonBehavior : IBoonBehavior
        {
            public void ValidateDef(ContentDef def, ContentIssueReporter issues)
            {
            }

            public void Apply(BoonContext context)
            {
                context.Effects.AddEnchant(context.Player.Enchants, Elements.Fire, StatusIds.Burn, 1, context.Value("chance"));
            }
        }

        /// <summary>测试加成:伤害提高,幅度随等级增加。</summary>
        private sealed class DamageBoonBehavior : IBoonBehavior
        {
            public void ValidateDef(ContentDef def, ContentIssueReporter issues)
            {
            }

            public void Apply(BoonContext context)
            {
                context.Effects.AddModifier(context.Player.Stats, StatIds.DamageDealt, ModifierKind.Multiply, 1f + context.Value("bonus"));
            }
        }

        /// <summary>测试技能:请求一次以自身为中心的范围伤害。</summary>
        private sealed class PulseSkillBehavior : ISkillBehavior
        {
            public void ValidateDef(ContentDef def, ContentIssueReporter issues)
            {
            }

            public void Use(SkillContext context)
            {
                context.Bus.Publish(new AreaEffectRequest(context.Player, context.Value("radius"))
                {
                    BaseDamage = context.Value("damage"),
                    Action = AttackAction.ActiveSkill,
                });
            }
        }

        /// <summary>测试共鸣:生命上限提高。</summary>
        private sealed class HealthResonanceBehavior : IResonanceBehavior
        {
            public void ValidateDef(ContentDef def, ContentIssueReporter issues)
            {
            }

            public void Apply(ResonanceContext context)
            {
                context.Effects.AddModifier(context.Player.Stats, StatIds.MaxHealth, ModifierKind.Add, context.Value("health"));
            }
        }
    }

    /// <summary>一局的测试环境:战斗环境、玩家、构筑,以及推进时间和打出攻击的便捷方法。</summary>
    internal sealed class BuildHarness
    {
        public const float Frame = BuildFixtures.Frame;
        public const float PlayerHealth = 100f;

        private int _enemies;

        /// <summary>用测试数据建一局。</summary>
        public BuildHarness(ulong seed) : this(BuildFixtures.Content().Database, BuildFixtures.Registry(), seed)
        {
        }

        public BuildHarness(ContentDatabase content, BehaviorRegistry behaviors, ulong seed) : this(content, behaviors, new Rng(seed))
        {
        }

        /// <summary>用给定的战斗随机流建一局(例如一局的 RunRandom.Combat)。</summary>
        public BuildHarness(ContentDatabase content, BehaviorRegistry behaviors, Rng combatRng)
        {
            Combat = new CombatContext(content, behaviors, combatRng, null);
            Combat.Damage.CritEnabled = false;
            Player = Combat.CreatePlayer("player", PlayerHealth);
            Build = new PlayerBuild(Combat, Player);
        }

        public CombatContext Combat { get; }

        public CombatUnit Player { get; }

        public PlayerBuild Build { get; }

        public CombatEventBus Bus
        {
            get { return Combat.Bus; }
        }

        public WeaponInventory Weapons
        {
            get { return Build.Weapons; }
        }

        /// <summary>创建并拾取一把武器(要求有空栏位)。</summary>
        public WeaponInstance Give(string weaponDefId, Rarity quality)
        {
            WeaponInstance weapon = Build.Weapons.Create(weaponDefId, quality);
            AcquireResult result = Build.Weapons.PickUp(weapon);
            Assert.AreEqual(AcquireStatus.Acquired, result.Status, "拾取 " + weaponDefId + " 应当直接成功");
            return weapon;
        }

        /// <summary>获得一个模组(要求储备有空位)并把它装进武器的第一个空槽。</summary>
        public ModInstance GiveModOn(string modDefId, WeaponInstance weapon)
        {
            ModInstance mod = GiveMod(modDefId);
            Assert.AreEqual(ModChangeResult.Ok, Build.Mods.Install(mod, weapon, weapon.FirstEmptySlot()));
            return mod;
        }

        /// <summary>获得一个模组(要求储备有空位),留在储备里。</summary>
        public ModInstance GiveMod(string modDefId)
        {
            AcquireResult result = Build.AcquireMod(Build.Content.Mods.Get(modDefId));
            Assert.AreEqual(AcquireStatus.Acquired, result.Status, "获得 " + modDefId + " 应当直接成功");
            return (ModInstance)result.Item;
        }

        public AcquireResult Acquire(string defId)
        {
            return Build.Acquire(Build.Content.Find(defId));
        }

        /// <summary>一个不会被硬直、生命很多的敌人。</summary>
        public CombatUnit Enemy()
        {
            return Enemy(100000f);
        }

        public CombatUnit Enemy(float health)
        {
            _enemies++;
            return Combat.CreateUnit("enemy" + _enemies, Faction.Enemy, health);
        }

        /// <summary>经过一段游戏时间,按帧推进玩家和构筑。</summary>
        public void Advance(float seconds)
        {
            int frames = (int)System.Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                Player.Tick(Frame);
                Build.Tick(Frame);
            }
        }

        /// <summary>等手里的换武动作做完。</summary>
        public void FinishSwap()
        {
            Advance(Build.Weapons.SwapDuration + 2f * Frame);
            Assert.IsFalse(Build.Weapons.IsSwapping);
        }

        /// <summary>切换到某一把携带的武器并等换武动作做完。</summary>
        public void Hold(WeaponInstance weapon)
        {
            if (!ReferenceEquals(Build.Weapons.Held, weapon))
            {
                Assert.IsTrue(Build.Weapons.SwitchTo(weapon.SlotIndex));
                FinishSwap();
            }

            Assert.AreSame(weapon, Build.Weapons.Held);
        }

        /// <summary>
        /// 用手持的剑打出下一段普攻并命中一个目标,返回这次命中的结果。之后等这一段的收招结束。
        /// </summary>
        public HitResult Slash(CombatUnit target)
        {
            WeaponInstance sword = Build.Weapons.Held;
            Assert.IsNotNull(sword.Combo, "手里拿的不是剑");
            Assert.IsTrue(Build.Weapons.PressNormal(), "普攻应当立刻出招");
            int guard = 0;
            while (!sword.Combo.Runner.IsActiveWindow && guard++ < 600)
            {
                Advance(Frame);
            }

            Assert.IsTrue(sword.Combo.Runner.TryRegisterHit(target));
            HitResult result = Combat.Hits.Resolve(sword.CreateHit(target));
            guard = 0;
            while (sword.Combo.Runner.IsRunning && guard++ < 600)
            {
                Advance(Frame);
            }

            return result;
        }

        /// <summary>
        /// 用手持的枪开一枪(按住普攻一帧),让这一发子弹命中一个目标,返回命中结果。之后等这一枪的间隔结束。
        /// </summary>
        public HitResult Shoot(CombatUnit target)
        {
            SpawnProjectileRequest request = FireOnce();
            HitResult result = Combat.Hits.Resolve(request.Projectiles[0].CreateHit(target));
            return result;
        }

        /// <summary>用手持的枪开一枪,返回这一枪发出的"生成投射物"请求。</summary>
        public SpawnProjectileRequest FireOnce()
        {
            WeaponInstance gun = Build.Weapons.Held;
            Assert.IsNotNull(gun.Gun, "手里拿的不是枪");
            var requests = Capture<SpawnProjectileRequest>();
            Build.Weapons.TriggerHeld = true;
            int guard = 0;
            while (requests.Count == 0 && guard++ < 600)
            {
                Advance(Frame);
            }

            Build.Weapons.TriggerHeld = false;
            Assert.AreEqual(1, requests.Count, "应当恰好开出一枪");
            guard = 0;
            while (gun.Gun.Runner.IsRunning && guard++ < 600)
            {
                Advance(Frame);
            }

            return requests[0];
        }

        /// <summary>从现在起收集总线上某种事件。</summary>
        public List<T> Capture<T>() where T : class
        {
            var list = new List<T>();
            Combat.Bus.Subscribe<T>(list.Add);
            return list;
        }
    }
}
