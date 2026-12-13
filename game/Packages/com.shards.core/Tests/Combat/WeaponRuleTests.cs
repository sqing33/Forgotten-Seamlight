using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Tests.Combat
{
    /// <summary>
    /// 任务 2.8 的测试数据:一把剑的连击和一把枪的射击参数,写成和数据表相同的 JSON 形状。
    /// 正式的四把武器由任务 3.6 录入,这里的数值只用于测试。
    /// </summary>
    internal static class WeaponFixtures
    {
        public const float Frame = 1f / 60f;

        public const string SwordComboJson = @"{
            ""resetInterval"": 0.8,
            ""inputBuffer"": 0.3,
            ""stages"": [
                {
                    ""id"": ""sword.slash1"", ""windup"": 0.1, ""active"": 0.1, ""recovery"": 0.3, ""chainFrom"": 0.1,
                    ""damageScale"": 1.0, ""stagger"": 10, ""knockback"": 0.2, ""moveSpeedScale"": 0.5,
                    ""dodgeCancel"": [""recovery""],
                    ""shape"": { ""kind"": ""sector"", ""radius"": 2.2, ""angle"": 100 }
                },
                {
                    ""id"": ""sword.slash2"", ""windup"": 0.1, ""active"": 0.1, ""recovery"": 0.3, ""chainFrom"": 0.1,
                    ""damageScale"": 1.1, ""stagger"": 10, ""knockback"": 0.2, ""moveSpeedScale"": 0.5,
                    ""dodgeCancel"": [""recovery""],
                    ""shape"": { ""kind"": ""sector"", ""radius"": 2.2, ""angle"": 110 }
                },
                {
                    ""id"": ""sword.finisher"", ""windup"": 0.15, ""active"": 0.15, ""recovery"": 0.45,
                    ""damageScale"": 1.6, ""stagger"": 25, ""knockback"": 1.0, ""moveSpeedScale"": 0.3,
                    ""dodgeCancel"": [""recovery""],
                    ""shape"": { ""kind"": ""sector"", ""radius"": 2.8, ""angle"": 160 }
                }
            ]
        }";

        public const string GunShotJson = @"{
            ""id"": ""gun.shot"", ""windup"": 0, ""active"": 0, ""recovery"": 0.125,
            ""damageScale"": 1.0, ""stagger"": 3, ""moveSpeedScale"": 0.8,
            ""dodgeCancel"": [""recovery""],
            ""shape"": { ""kind"": ""line"", ""length"": 30, ""radius"": 0.05 }
        }";

        public const string GunMagazineJson = @"{
            ""capacity"": 17, ""reloadDuration"": 2
        }";

        public static T Parse<T>(string json)
        {
            return JToken.Parse(json).ToObject<T>(ContentJson.CreateSerializer());
        }

        public static ComboDef SwordCombo()
        {
            return Parse<ComboDef>(SwordComboJson);
        }

        public static AttackTimelineDef GunShot()
        {
            return Parse<AttackTimelineDef>(GunShotJson);
        }

        public static MagazineDef GunMagazine()
        {
            return Parse<MagazineDef>(GunMagazineJson);
        }

        public static List<ContentIssue> Validate(System.Action<ContentIssueReporter> validate)
        {
            var issues = new List<ContentIssue>();
            validate(new ContentIssueReporter(issues, "fixture", "weapon.test"));
            return issues;
        }
    }

    /// <summary>任务 2.8:D8 的攻击时间轴数据模型与推进它的状态机。</summary>
    public class AttackTimelineTests
    {
        private const float Frame = WeaponFixtures.Frame;

        private CombatContext _combat;
        private CombatUnit _player;
        private AttackTimelineDef _slash;
        private AttackRunner _runner;

        [SetUp]
        public void SetUp()
        {
            _combat = TestData.NewCombat(808UL);
            _player = _combat.CreatePlayer("player", 100f);
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            _slash = WeaponFixtures.SwordCombo().Stages[0];
            _runner = new AttackRunner(_player);
        }

        private void Advance(float seconds)
        {
            int frames = (int)System.Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                _runner.Tick(Frame);
                _player.Tick(Frame);
            }
        }

        [Test]
        public void 时间轴数据从JSON读入_字段与数据表的写法一致()
        {
            Assert.AreEqual("sword.slash1", _slash.Id);
            Assert.AreEqual(0.1f, _slash.Windup, 1e-6f);
            Assert.AreEqual(0.1f, _slash.Active, 1e-6f);
            Assert.AreEqual(0.3f, _slash.Recovery, 1e-6f);
            Assert.AreEqual(0.5f, _slash.TotalDuration, 1e-6f);
            Assert.AreEqual(HitShapeKind.Sector, _slash.Shape.Kind);
            Assert.AreEqual(2.2f, _slash.Shape.Radius, 1e-6f);
            Assert.AreEqual(100f, _slash.Shape.Angle, 1e-6f);
            Assert.AreEqual(10f, _slash.Stagger, 1e-6f);
            Assert.IsTrue(_slash.Parryable, "不写时默认可弹反");
            CollectionAssert.AreEqual(new[] { AttackPhase.Recovery }, _slash.DodgeCancel);
            Assert.IsTrue(_slash.CanDodgeCancel(AttackPhase.Recovery));
            Assert.IsFalse(_slash.CanDodgeCancel(AttackPhase.Active));
            Assert.AreEqual(0.1f, _slash.ChainFrom.Value, 1e-6f);
            Assert.AreEqual(0, WeaponFixtures.Validate(r => _slash.Validate(r, "attack")).Count);

            AttackTimelineDef shot = WeaponFixtures.GunShot();
            Assert.AreEqual(HitShapeKind.Line, shot.Shape.Kind);
            Assert.AreEqual(30f, shot.Shape.Reach, 1e-5f);
            Assert.IsFalse(shot.ChainFrom.HasValue);
        }

        [Test]
        public void 时间轴按起手_生效窗口_收招依次推进()
        {
            var phases = new List<AttackPhase>();
            var ended = new List<AttackEndedEvent>();
            _combat.Bus.Subscribe<AttackPhaseChangedEvent>(e => phases.Add(e.Current));
            _combat.Bus.Subscribe<AttackEndedEvent>(ended.Add);

            Assert.IsTrue(_runner.Start(_slash));
            Assert.AreEqual(AttackPhase.Windup, _runner.Phase);
            Assert.AreSame(_runner, _player.CurrentAction, "攻击进行期间是持有者的当前动作");
            Assert.IsFalse(_runner.IsActiveWindow);

            Advance(0.05f);
            Assert.AreEqual(AttackPhase.Windup, _runner.Phase);
            Assert.AreEqual(0.5f, _runner.PhaseProgress, 0.05f);

            Advance(0.1f);
            Assert.AreEqual(AttackPhase.Active, _runner.Phase, "0.15 秒:起手 0.1 秒已过,处于生效窗口");
            Assert.IsTrue(_runner.IsActiveWindow);

            Advance(0.1f);
            Assert.AreEqual(AttackPhase.Recovery, _runner.Phase, "0.25 秒:生效窗口 0.1 秒已过,处于收招");
            Assert.IsFalse(_runner.IsActiveWindow);

            Advance(0.3f);
            Assert.IsFalse(_runner.IsRunning, "0.55 秒:整条时间轴走完");
            Assert.IsNull(_player.CurrentAction);
            CollectionAssert.AreEqual(new[] { AttackPhase.Windup, AttackPhase.Active, AttackPhase.Recovery }, phases);
            Assert.AreEqual(1, ended.Count);
            Assert.AreEqual(AttackEndReason.Completed, ended[0].Reason);
        }

        [Test]
        public void 一步跨过多个阶段时每个阶段都会进入_时长为零的阶段也会进入()
        {
            var phases = new List<AttackPhase>();
            _combat.Bus.Subscribe<AttackPhaseChangedEvent>(e => phases.Add(e.Current));

            _runner.Start(_slash);
            _runner.Tick(10f);
            Assert.IsFalse(_runner.IsRunning);
            CollectionAssert.AreEqual(new[] { AttackPhase.Windup, AttackPhase.Active, AttackPhase.Recovery }, phases);

            // 开一枪:起手和生效窗口都是 0,开始的同时就进入并走过了生效窗口。
            phases.Clear();
            _runner.Start(WeaponFixtures.GunShot());
            CollectionAssert.AreEqual(new[] { AttackPhase.Windup, AttackPhase.Active, AttackPhase.Recovery }, phases);
            Assert.AreEqual(AttackPhase.Recovery, _runner.Phase);
        }

        [Test]
        public void 每个目标每次攻击只结算一次_下一次攻击重新计()
        {
            CombatUnit a = _combat.CreateUnit("a", Faction.Enemy, 100f);
            CombatUnit b = _combat.CreateUnit("b", Faction.Enemy, 100f);

            _runner.Start(_slash);
            long firstId = _runner.AttackId;
            Assert.IsTrue(_runner.TryRegisterHit(a));
            Assert.IsFalse(_runner.TryRegisterHit(a), "生效窗口持续多帧,同一个目标只结算一次");
            Assert.IsTrue(_runner.TryRegisterHit(b));

            _runner.Tick(10f);
            _runner.Start(_slash);
            Assert.AreNotEqual(firstId, _runner.AttackId, "每次攻击有自己的编号");
            Assert.IsTrue(_runner.TryRegisterHit(a));
        }

        [Test]
        public void 按时间轴生成的命中参数带着伤害系数_硬直_击退与可弹反标记()
        {
            AttackTimelineDef finisher = WeaponFixtures.SwordCombo().Stages[2];
            CombatUnit enemy = _combat.CreateUnit("enemy", Faction.Enemy, 1000f);
            _runner.Start(finisher);

            HitRequest hit = _runner.CreateHit(enemy, 20f, AttackKind.Melee, AttackAction.Normal);
            Assert.AreEqual(20f * 1.6f, hit.BaseDamage, 1e-4f);
            Assert.AreEqual(25f, hit.Stagger, 1e-6f);
            Assert.AreEqual(1f, hit.Knockback, 1e-6f);
            Assert.IsTrue(hit.Parryable);
            Assert.AreEqual(_runner.AttackId, hit.AttackId);
            Assert.AreEqual(32f, _combat.Hits.Resolve(hit).Damage, 1e-3f);

            // 敌人的不可弹反攻击:时间轴上的标记带到命中参数里。
            AttackTimelineDef slam = WeaponFixtures.Parse<AttackTimelineDef>(@"{
                ""windup"": 0.8, ""active"": 0.1, ""recovery"": 0.6, ""damageScale"": 1, ""parryable"": false,
                ""shape"": { ""kind"": ""sphere"", ""radius"": 4 }
            }");
            var enemyRunner = new AttackRunner(enemy);
            enemyRunner.Start(slam);
            Assert.IsFalse(enemyRunner.CreateHit(_player, 30f, AttackKind.Melee, AttackAction.None).Parryable);
        }

        [Test]
        public void 场景_闪避取消收招_真实时间轴上只有标成可取消的收招段能被闪避取消()
        {
            Assert.IsTrue(_runner.Start(_slash));

            // 起手和生效窗口:没有标成可取消,闪避被拒绝。
            Assert.AreEqual(DodgeResult.ActionNotCancelable, _player.Dodge.TryStart());
            Advance(0.15f);
            Assert.IsTrue(_runner.IsActiveWindow);
            Assert.AreEqual(DodgeResult.ActionNotCancelable, _player.Dodge.TryStart());

            // 普攻命中后的收招阶段按闪避键:角色立即闪避,不必等收招结束。
            Advance(0.12f);
            Assert.AreEqual(AttackPhase.Recovery, _runner.Phase);
            float recoveryLeft = _runner.PhaseDuration - _runner.PhaseTime;
            Assert.IsTrue(recoveryLeft > 0.2f, "收招还剩不少时间");

            Assert.AreEqual(DodgeResult.Started, _player.Dodge.TryStart());
            Assert.IsTrue(_player.Dodge.IsDodging);
            Assert.IsFalse(_runner.IsRunning, "收招被取消");
            Assert.AreEqual(AttackEndReason.Cancelled, _runner.LastEndReason);
            Assert.AreSame(_player.Dodge, _player.CurrentAction, "闪避动作接替了被取消的普攻");
        }

        [Test]
        public void 场景_普通敌人被打断_真实时间轴上正在出招的敌人被重击打断()
        {
            var poise = new PoiseDef { Toughness = 20f, StaggerDuration = 0.5f, StaggerImmunity = 0f, RecoveryDelay = 1f, RecoveryPerSecond = 20f };
            CombatUnit enemy = _combat.CreateUnit("追击者", Faction.Enemy, 200f, poise);
            var enemyAttack = new AttackRunner(enemy);
            Assert.IsTrue(enemyAttack.Start(_slash));
            enemyAttack.Tick(0.05f);
            Assert.AreEqual(AttackPhase.Windup, enemyAttack.Phase, "敌人正在出招(起手中)");

            // 玩家的终结段(重击)命中。
            _runner.Start(WeaponFixtures.SwordCombo().Stages[2]);
            HitResult result = _combat.Hits.Resolve(_runner.CreateHit(enemy, 20f, AttackKind.Melee, AttackAction.Normal));

            Assert.IsTrue(result.Staggered);
            Assert.IsFalse(enemyAttack.IsRunning, "出招被打断");
            Assert.AreEqual(AttackEndReason.Interrupted, enemyAttack.LastEndReason);
            Assert.IsTrue(enemy.IsStaggered);
            Assert.IsFalse(enemyAttack.Start(_slash), "硬直期间不能出招");
        }

        [Test]
        public void 已有动作在进行或不能行动时不能开始新的攻击()
        {
            Assert.IsTrue(_runner.Start(_slash));
            Assert.IsFalse(_runner.Start(_slash));

            var other = new AttackRunner(_player);
            Assert.IsFalse(other.Start(_slash), "同一个单位同一时间只有一个动作");

            _runner.Tick(10f);
            Assert.IsTrue(other.Start(_slash));
        }

        [Test]
        public void 执行攻击时移动减速_结束后恢复_收招倍率缩短收招()
        {
            Assert.AreEqual(1f, _runner.MoveSpeedScale, 1e-6f);
            _runner.Start(_slash);
            Assert.AreEqual(0.5f, _runner.MoveSpeedScale, 1e-6f);
            _runner.Tick(10f);
            Assert.AreEqual(1f, _runner.MoveSpeedScale, 1e-6f);

            // 例如"轻量"模组:收招缩短一半。
            _runner.RecoveryScale = 0.5f;
            _runner.Start(_slash);
            _runner.Tick(0.2f + 0.14f);
            Assert.AreEqual(AttackPhase.Recovery, _runner.Phase);
            _runner.Tick(0.02f);
            Assert.IsFalse(_runner.IsRunning, "0.36 秒:收招只有 0.15 秒");
        }

        [Test]
        public void 时间轴数据的取值规则()
        {
            AttackTimelineDef bad = WeaponFixtures.Parse<AttackTimelineDef>(@"{
                ""windup"": 0.1, ""active"": 0.1, ""recovery"": 0.2, ""damageScale"": 1,
                ""chainFrom"": 0.5, ""moveSpeedScale"": 1.5,
                ""shape"": { ""kind"": ""sector"", ""radius"": 2, ""angle"": 0 }
            }");
            var fields = new List<string>();
            foreach (ContentIssue issue in WeaponFixtures.Validate(r => bad.Validate(r, "attack")))
            {
                fields.Add(issue.Field);
            }

            CollectionAssert.AreEquivalent(new[] { "attack.chainFrom", "attack.moveSpeedScale", "attack.shape.angle" }, fields);

            // 必填字段缺失时解析就失败。
            Assert.Throws<Newtonsoft.Json.JsonSerializationException>(() => WeaponFixtures.Parse<AttackTimelineDef>(@"{ ""windup"": 0.1 }"));
        }
    }

    /// <summary>任务 2.8:剑的连击状态机。场景出自 weapons 规格"剑"。</summary>
    public class SwordComboTests
    {
        private const float Frame = WeaponFixtures.Frame;

        private CombatContext _combat;
        private CombatUnit _player;
        private ComboDef _def;
        private ComboController _combo;
        private List<ComboStageStartedEvent> _stages;
        private List<ComboResetEvent> _resets;

        [SetUp]
        public void SetUp()
        {
            _combat = TestData.NewCombat(809UL);
            _player = _combat.CreatePlayer("player", 100f);
            _def = WeaponFixtures.SwordCombo();
            _combo = new ComboController(_player, _def);
            _stages = new List<ComboStageStartedEvent>();
            _resets = new List<ComboResetEvent>();
            _combat.Bus.Subscribe<ComboStageStartedEvent>(_stages.Add);
            _combat.Bus.Subscribe<ComboResetEvent>(_resets.Add);
        }

        private void Advance(float seconds)
        {
            int frames = (int)System.Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                _combo.Tick(Frame);
                _player.Tick(Frame);
            }
        }

        private List<int> StageNumbers()
        {
            var numbers = new List<int>();
            foreach (ComboStageStartedEvent e in _stages)
            {
                numbers.Add(e.Stage);
            }

            return numbers;
        }

        [Test]
        public void 场景_多段连击_连续按普攻键依次打出各段且最后一段范围和硬直更大()
        {
            // 连续按普攻键:每 0.1 秒按一次,持续到三段打完。
            float time = 0f;
            while (_stages.Count < 3 && time < 5f)
            {
                _combo.Press();
                Advance(0.1f);
                time += 0.1f;
            }

            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, StageNumbers(), "剑依次打出各段挥砍");
            Assert.IsFalse(_stages[0].IsFinisher);
            Assert.IsFalse(_stages[1].IsFinisher);
            Assert.IsTrue(_stages[2].IsFinisher, "第三段是终结段");
            Assert.IsTrue(_combo.IsFinisher);

            // 最后一段的范围和硬直大于前几段。
            AttackTimelineDef finisher = _stages[2].Timeline;
            for (int i = 0; i < 2; i++)
            {
                AttackTimelineDef earlier = _stages[i].Timeline;
                Assert.IsTrue(finisher.Shape.Coverage > earlier.Shape.Coverage, "终结段的范围大于第 " + (i + 1) + " 段");
                Assert.IsTrue(finisher.Shape.Reach > earlier.Shape.Reach);
                Assert.IsTrue(finisher.Stagger > earlier.Stagger, "终结段的硬直大于第 " + (i + 1) + " 段");
            }

            // 终结段打出的命中参数里带着更大的硬直值。
            CombatUnit enemy = _combat.CreateUnit("enemy", Faction.Enemy, 1000f);
            Assert.AreEqual(25f, _combo.Runner.CreateHit(enemy, 20f, AttackKind.Melee, AttackAction.Normal).Stagger, 1e-6f);
        }

        [Test]
        public void 终结段之后再按从第一段重新开始()
        {
            float time = 0f;
            while (_stages.Count < 5 && time < 10f)
            {
                _combo.Press();
                Advance(0.1f);
                time += 0.1f;
            }

            CollectionAssert.AreEqual(new[] { 0, 1, 2, 0, 1 }, StageNumbers());
        }

        [Test]
        public void 场景_连击重置_打出两段后停顿超过连击间隔下一次普攻从第一段开始()
        {
            // 打出两段。
            Assert.IsTrue(_combo.Press());
            Advance(0.3f);
            Assert.IsTrue(_combo.Press(), "第一段的收招已过可接续的时间点,直接接第二段");
            Assert.AreEqual(1, _combo.CurrentStage);
            Assert.AreEqual(2, _combo.NextStage);

            // 等第二段打完,再停顿超过连击间隔。
            Advance(_def.Stages[1].TotalDuration + 0.05f);
            Assert.IsFalse(_combo.IsAttacking);
            Assert.AreEqual(2, _combo.NextStage, "刚打完时连击还保留着");
            Advance(_def.ResetInterval + 0.1f);

            Assert.AreEqual(0, _combo.NextStage);
            Assert.AreEqual(1, _resets.Count);

            // 下一次普攻从第一段重新开始。
            Assert.IsTrue(_combo.Press());
            CollectionAssert.AreEqual(new[] { 0, 1, 0 }, StageNumbers());
            Assert.AreEqual(0, _combo.CurrentStage);
        }

        [Test]
        public void 停顿没有超过连击间隔时接着打下一段()
        {
            _combo.Press();
            Advance(_def.Stages[0].TotalDuration + 0.05f);
            Assert.IsFalse(_combo.IsAttacking);

            Advance(_def.ResetInterval - 0.2f);
            Assert.IsTrue(_combo.Press());

            CollectionAssert.AreEqual(new[] { 0, 1 }, StageNumbers());
            Assert.AreEqual(0, _resets.Count);
        }

        [Test]
        public void 上一段还不能接时按下的普攻被缓冲_到可以接的时间点自动打出()
        {
            _combo.Press();
            Advance(0.05f);

            // 起手中再按:不能立刻出招。
            Assert.IsFalse(_combo.Press());
            Assert.AreEqual(1, _stages.Count);

            // 第一段进入收招并过了可接续的时间点(0.1 + 0.1 + 0.1 = 0.3 秒)时,缓冲的按键生效。
            Advance(0.2f);
            Assert.AreEqual(1, _stages.Count, "还没到可以接的时间点");
            Advance(0.08f);
            CollectionAssert.AreEqual(new[] { 0, 1 }, StageNumbers());
        }

        [Test]
        public void 缓冲的按键超时后作废()
        {
            // 终结段不能被下一段取消,收招 0.45 秒,比缓冲时间 0.3 秒长。
            _combo.Press();
            Advance(0.3f);
            _combo.Press();
            Advance(0.3f);
            _combo.Press();
            Assert.AreEqual(2, _combo.CurrentStage);

            // 终结段刚进入收招时按一次。
            Advance(0.31f);
            Assert.AreEqual(AttackPhase.Recovery, _combo.Runner.Phase);
            Assert.IsFalse(_combo.Press());

            Advance(_def.Stages[2].Recovery + 0.2f);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, StageNumbers(), "缓冲已经过期,没有自动打出新的一段");
        }

        [Test]
        public void 被硬直打断后连击从第一段开始()
        {
            _combo.Press();
            Advance(0.3f);
            _combo.Press();
            Assert.AreEqual(1, _combo.CurrentStage);

            CombatUnit enemy = _combat.CreateUnit("enemy", Faction.Enemy, 100f);
            var heavy = new HitRequest { Attacker = enemy, Target = _player, BaseDamage = 1f, Kind = AttackKind.Melee, Stagger = 1000f };
            Assert.IsTrue(_combat.Hits.Resolve(heavy).Staggered);
            Assert.IsFalse(_combo.IsAttacking);
            Assert.IsFalse(_combo.Press(), "硬直中不能出招");

            Advance(_combat.Config.Player.Poise.StaggerDuration + 0.05f);
            Assert.AreEqual(0, _combo.NextStage);
            Assert.IsTrue(_combo.Press());
            CollectionAssert.AreEqual(new[] { 0, 1, 0 }, StageNumbers());
        }

        [Test]
        public void 连击数据的取值规则_终结段的范围和硬直必须大于前几段()
        {
            Assert.AreEqual(0, WeaponFixtures.Validate(r => _def.Validate(r, "combo")).Count);

            ComboDef weakFinisher = WeaponFixtures.SwordCombo();
            weakFinisher.Stages[2].Stagger = 10f;
            weakFinisher.Stages[2].Shape.Radius = 2f;
            weakFinisher.Stages[2].Shape.Angle = 90f;
            var fields = new List<string>();
            foreach (ContentIssue issue in WeaponFixtures.Validate(r => weakFinisher.Validate(r, "combo")))
            {
                if (!fields.Contains(issue.Field))
                {
                    fields.Add(issue.Field);
                }
            }

            CollectionAssert.AreEquivalent(new[] { "combo.stages[2].shape", "combo.stages[2].stagger" }, fields);

            ComboDef single = WeaponFixtures.SwordCombo();
            single.Stages.RemoveRange(1, 2);
            Assert.AreEqual("combo.stages", WeaponFixtures.Validate(r => single.Validate(r, "combo"))[0].Field);
        }
    }

    public class GunMagazineTests
    {
        private const float Frame = WeaponFixtures.Frame;
        private CombatUnit _player;
        private GunFireController _gun;
        private MagazineState _magazine;
        private List<ShotFiredEvent> _shots;

        [SetUp]
        public void SetUp()
        {
            CombatContext combat = TestData.NewCombat(810UL);
            _player = combat.CreatePlayer("player", 100f);
            _gun = new GunFireController(_player, WeaponFixtures.GunShot(), WeaponFixtures.GunMagazine());
            _magazine = _gun.Magazine;
            _shots = new List<ShotFiredEvent>();
            combat.Bus.Subscribe<ShotFiredEvent>(_shots.Add);
        }

        [Test]
        public void 满匣起步_每枪消耗一发_打空自动换弹_持续按住继续连射()
        {
            int capacity = _magazine.Capacity;
            Assert.AreEqual(capacity, _magazine.Remaining);
            Assert.IsFalse(_magazine.TryReload());
            for (int shot = 1; shot <= capacity; shot++)
            {
                Assert.IsTrue(_gun.Tick(_gun.Shot.TotalDuration, true));
                Assert.AreEqual(capacity - shot, _magazine.Remaining);
                Assert.AreEqual(shot, _shots.Count);
                Assert.AreEqual((float)shot / capacity, _shots[shot - 1].MagazineSpentFraction, 1e-6f);
            }

            Assert.IsTrue(_magazine.IsReloading);
            Assert.AreEqual(_magazine.Def.ReloadDuration, _magazine.ReloadRemaining);
            Assert.IsFalse(_magazine.TryFire());
            Assert.IsFalse(_gun.Tick(_magazine.Def.ReloadDuration - 0.25f, true));
            Assert.AreEqual(capacity, _shots.Count);
            Assert.AreEqual(0, _magazine.Remaining);
            Assert.IsTrue(_gun.Tick(0.25f, true));
            Assert.AreEqual(capacity + 1, _shots.Count);
            Assert.AreEqual(capacity - 1, _magazine.Remaining);
            Assert.AreEqual(1f / capacity, _shots[capacity].MagazineSpentFraction, 1e-6f);
            Assert.IsFalse(_magazine.IsReloading);
        }

        [Test]
        public void 普攻收招和暂停时不扣弹_闲置不补弹_手动换弹不重复计时()
        {
            Assert.IsFalse(_gun.Tick(0f, true));
            Assert.IsTrue(_gun.Tick(Frame, true));
            Assert.IsFalse(_gun.Tick(Frame, true));
            _gun.Tick(10f, false);
            Assert.AreEqual(_magazine.Capacity - 1, _magazine.Remaining);
            Assert.IsTrue(_magazine.TryReload());
            Assert.IsFalse(_gun.Tick(0.5f, true));
            Assert.IsFalse(_magazine.TryReload());
            Assert.IsFalse(_gun.Tick(0f, true));
            Assert.AreEqual(_magazine.Def.ReloadDuration - 0.5f, _magazine.ReloadRemaining);
            Assert.AreEqual(_magazine.Capacity - 1, _magazine.Remaining);
            _gun.Tick(_magazine.ReloadRemaining, false);
            Assert.AreEqual(0f, _magazine.ReloadRemaining);
            Assert.AreEqual(_magazine.Capacity, _magazine.Remaining);
            Assert.AreEqual(1, _shots.Count);
        }

        [TestCase(2f, 100)]
        [TestCase(2.5f, 125)]
        public void 固定步长下换弹到时当帧续射(float duration, int frames)
        {
            var def = new MagazineDef { Capacity = 2, ReloadDuration = duration };
            var gun = new GunFireController(_player, WeaponFixtures.GunShot(), def);
            Assert.IsTrue(gun.Tick(0.02f, true));
            Assert.IsTrue(gun.Magazine.TryReload());
            for (int i = 1; i < frames; i++)
            {
                Assert.IsFalse(gun.Tick(0.02f, true));
            }

            Assert.IsTrue(gun.Tick(0.02f, true));
            Assert.AreEqual(1, gun.Magazine.Remaining);
        }

        [Test]
        public void 冻结中不能射击也不扣弹()
        {
            int maxStacks = _player.Context.Content.Statuses.Get(StatusIds.Freeze).MaxStacks;
            _player.Statuses.Apply(StatusIds.Freeze, maxStacks, null);
            Assert.IsFalse(_gun.Tick(Frame, true));
            Assert.AreEqual(_magazine.Capacity, _magazine.Remaining);
            Assert.AreEqual(0, _shots.Count);
        }

        [Test]
        public void 弹匣容量与换弹时长都必须为正()
        {
            Assert.AreEqual(0, WeaponFixtures.Validate(r => _magazine.Def.Validate(r, "magazine")).Count);
            var bad = new MagazineDef { Capacity = 0, ReloadDuration = -1f };
            var fields = new List<string>();
            foreach (ContentIssue issue in WeaponFixtures.Validate(r => bad.Validate(r, "magazine")))
            {
                fields.Add(issue.Field);
            }

            CollectionAssert.AreEquivalent(new[] { "magazine.capacity", "magazine.reloadDuration" }, fields);
        }
    }
}
