using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>巨浪规则的可玩验证:预告先行、开阔处受伤击退、礁石后与高地上安全、离房不残留。</summary>
    public sealed class UkiyoWorldTests : GameplayTestBase
    {
        private const string Reefshore = "ukiyo.ots.combat.reefshore";

        private Room BuildUkiyo(string templateId, float originX)
        {
            var layout = ((LayoutRoomTemplate)UkiyoLayouts.Resolve(templateId)).Layout;
            return RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(
                    Shards.Game.Rendering.Style.StyleSlot.Ground),
            });
        }

        private void ApplyUkiyoEnemies() =>
            UkiyoContent.ApplyTo(Combat.Content, UkiyoContent.Load(GameContent.DefaultDataDirectory));

        private EnemyActor SpawnEnemy(string id, Vector3 position) => Bootstrap.Enemies.Spawn(id, position);

        [UnityTest]
        public IEnumerator WarningAlwaysPrecedesSweep_ByAtLeastTwoSeconds()
        {
            using var room = BuildUkiyo(Reefshore, 100f);
            Bootstrap.Enemies.BindRoom(room);
            using var wave = new UkiyoWave(Bootstrap, room, 7UL);
            Assert.That(wave.Phase, Is.EqualTo(UkiyoWavePhase.Calm));

            var warned = 0;
            var swept = 0;
            wave.Warning += () => warned++;
            wave.SweepStarted += () => swept++;

            wave.BeginWarning();
            Assert.That(wave.Phase, Is.EqualTo(UkiyoWavePhase.Warning));
            Assert.That(wave.WarningSeconds, Is.GreaterThanOrEqualTo(2f), "预告必须不少于 2 秒");
            Assert.That(warned, Is.EqualTo(1));

            // 预告要有真实画面:警示带亮着、摆在浪涌来的那一侧场边;浪头已进场但还没隆起。
            var visual = room.PropRoot.Find("Ukiyo Wave");
            Assert.That(visual, Is.Not.Null, "巨浪视觉应挂在房间下");
            var band = visual.Find("Wave Warning");
            var body = visual.Find("Wave Front/Wave Body");
            Assert.That(band, Is.Not.Null);
            Assert.That(body, Is.Not.Null);
            Assert.That(band.gameObject.activeInHierarchy, Is.True, "预告阶段警示带应可见");
            Assert.That(band.lossyScale.y, Is.GreaterThan(1f), "预警带应是立起来的帘幕,而不是贴地平铺");
            Assert.That(body.lossyScale.y, Is.LessThan(0.5f), "预告开始时浪头应该还矮矮的");
            var toBand = Vector3.Dot(band.position - room.Origin, wave.WaveDirection);
            Assert.That(toBand, Is.LessThan(-5f), "警示带应摆在浪涌来的那一侧场边");

            // 长帧也不能吞掉预告:从看到预告的这一帧起至少再等 2 秒。
            wave.Tick(1.5f);
            Assert.That(wave.Phase, Is.EqualTo(UkiyoWavePhase.Warning));
            Assert.That(body.lossyScale.y, Is.GreaterThan(0.5f), "浪头应在预告里逐渐隆起");
            wave.Tick(1.2f);
            Assert.That(wave.Phase, Is.EqualTo(UkiyoWavePhase.Sweeping), "2.6 秒预告走完才起浪");
            Assert.That(swept, Is.EqualTo(1));
            Assert.That(wave.WarningSeconds, Is.EqualTo(0f));
            Assert.That(band.gameObject.activeInHierarchy, Is.False, "起浪后警示带应收起");

            // 浪头真的在沿波向前进(读 transform,不是数据字段)。
            var front = visual.Find("Wave Front");
            var frontBefore = Vector3.Dot(front.position - room.Origin, wave.WaveDirection);
            wave.Tick(0.5f);
            var frontAfter = Vector3.Dot(front.position - room.Origin, wave.WaveDirection);
            Assert.That(frontAfter, Is.GreaterThan(frontBefore + 8f), "浪头应沿波向前进(18 米/秒 × 0.5 秒)");

            yield return null;
        }

        [UnityTest]
        public IEnumerator OpenUnits_AreHurtedAndKnockedBack_ShieldedUnitsAreNot()
        {
            using var room = BuildUkiyo(Reefshore, 140f);
            ApplyUkiyoEnemies();
            Bootstrap.Enemies.BindRoom(room);

            // 波向 +Z:浪从南边(入口一侧)扫向北边。
            using var wave = new UkiyoWave(Bootstrap, room, 11UL);
            wave.SelectHeading(Vector3.forward);

            var open = SpawnEnemy(UkiyoContent.CrestletId, Local(room, 2f, 0f, -8f));
            var behindReef = SpawnEnemy(UkiyoContent.CrestletId, Local(room, -8f, 0f, 3.6f));
            var onHighGround = SpawnEnemy(UkiyoContent.CrestletId, Local(room, 0f, 1.6f, 11.5f));
            var openStart = open.Actor.Position;
            var behindStart = behindReef.Actor.Position;
            var highStart = onHighGround.Actor.Position;

            // 几何判定:礁石(-8,1 的礁背兽掩体)北侧是浪影,高地在浪高之上。
            Assert.That(wave.IsShielded(Local(room, -8f, 0f, 3.6f)), Is.True, "礁石后应判为安全");
            Assert.That(wave.IsShielded(Local(room, 2f, 0f, -8f)), Is.False, "开阔处不应判为安全");
            Assert.That(wave.IsShielded(Local(room, 0f, 1.6f, 11.5f)), Is.True, "高地上应判为安全");

            wave.BeginSweep();
            for (var i = 0; i < 400 && wave.Phase == UkiyoWavePhase.Sweeping; i++)
            {
                wave.Tick(0.05f);
            }

            Assert.That(wave.Phase, Is.EqualTo(UkiyoWavePhase.Calm), "浪应扫完全场回到平静");
            Assert.That(open.Unit.Health, Is.LessThan(open.Unit.MaxHealth - 11.9f), "开阔处的敌人应被巨浪打伤");
            Assert.That(open.Actor.Position.z, Is.GreaterThan(openStart.z + 0.8f), "开阔处的敌人应被浪击退(沿波向)");
            Assert.That(behindReef.Unit.Health, Is.EqualTo(behindReef.Unit.MaxHealth), "礁石后的敌人不应受伤");
            Assert.That(behindReef.Actor.Position, Is.EqualTo(behindStart), "礁石后的敌人不应被击退");
            Assert.That(onHighGround.Unit.Health, Is.EqualTo(onHighGround.Unit.MaxHealth), "高地上的敌人不应受伤");
            Assert.That(onHighGround.Actor.Position, Is.EqualTo(highStart), "高地上的敌人不应被击退");

            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayerInOpen_IsHurtedByTheWave()
        {
            using var room = BuildUkiyo(Reefshore, 180f);
            ApplyUkiyoEnemies();
            Bootstrap.Enemies.BindRoom(room);
            SpawnPlayer(null, room.PlayerSpawn, room.PlayerSpawnYaw);

            using var wave = new UkiyoWave(Bootstrap, room, 13UL);
            wave.SelectHeading(Vector3.forward);
            var health = Player.Unit.Health;

            // 前提:南滩出生点必须是不挡浪的开阔处,否则用例自我失效;顺手把探测射线打到什么记进日志。
            Assert.That(wave.IsShielded(Player.transform.position), Is.False, "南滩开阔处不应被几何判为安全");
            var probe = Player.transform.position + Vector3.up * UkiyoWave.ReefProbeHeight;
            var rayHits = new RaycastHit[8];
            var hitCount = Physics.RaycastNonAlloc(probe, -wave.WaveDirection, rayHits, 60f);
            Debug.Log($"[UkiyoDiag] player={Player.transform.position} hits=" +
                      string.Join(",", rayHits.Take(hitCount).Select(h => $"{h.collider.name}@{h.distance:F1}")));

            var knockStart = Player.transform.position;
            wave.BeginSweep();
            for (var i = 0; i < 400 && wave.Phase == UkiyoWavePhase.Sweeping; i++)
            {
                wave.Tick(0.05f);
            }

            Assert.That(Player.Unit.Health, Is.LessThan(health - 11.9f), "出生在南滩开阔处的玩家应被巨浪打伤");

            // 玩家的击退由 PlayerController 的受迫位移消费(Shove 只推敌人):多走几帧再读 transform。
            for (var f = 0; f < 30; f++)
            {
                yield return null;
            }
            Assert.That(Player.transform.position.z, Is.GreaterThan(knockStart.z + 0.4f), "玩家应被巨浪沿波向击退");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Dispose_LeavesNoSceneStateBehind()
        {
            using var room = BuildUkiyo(Reefshore, 220f);
            Bootstrap.Enemies.BindRoom(room);
            var baseline = CountChildren(room.PropRoot);

            var wave = new UkiyoWave(Bootstrap, room, 17UL);
            wave.BeginWarning();
            wave.Tick(0.5f);
            Assert.That(CountChildren(room.PropRoot), Is.GreaterThan(baseline), "布景与巨浪视觉应挂在房间下");
            Assert.That(room.PropRoot.Find("Ukiyo Wave"), Is.Not.Null);
            wave.Dispose();

            // 播放中的销毁要到帧末才生效:先过一帧再查残留。
            yield return null;
            Assert.That(CountChildren(room.PropRoot), Is.EqualTo(baseline), "离房后不应残留场景物体");
            Assert.That(room.PropRoot.Find("Ukiyo Wave"), Is.Null);

            // 残留的回调或滤镜会让下一次进入直接炸掉:再开一个巨浪必须能正常走完一个周期。
            using var again = new UkiyoWave(Bootstrap, room, 17UL);
            again.BeginWarning();
            again.Tick(3f);
            Assert.That(again.Phase, Is.EqualTo(UkiyoWavePhase.Sweeping));
            again.Dispose();
            yield return null;
        }

        [UnityTest]
        public IEnumerator EveryMap_Builds_AndPassesNavigationValidation()
        {
            var originX = 260f;
            foreach (var template in UkiyoLayouts.Source.Templates)
            {
                using var room = BuildUkiyo(template.Id, originX);
                originX += 120f;
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, $"模板 {template.Id} 没有通过导航校验:\n" + string.Join("\n", issues));
                if (template.Function == Shards.Game.Rooms.RoomFunction.Combat)
                {
                    Assert.That(room.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8));
                    Assert.That(room.Exits.Count, Is.EqualTo(3));
                }
            }

            yield return null;
        }

        /// <summary>把模板布局坐标换算成房间世界坐标(房间建在 origin 偏移上)。</summary>
        private static Vector3 Local(Room room, float x, float y, float z)
        {
            // 模板坐标按未放大场地书写；房间按比例放大后，水平坐标跟同一比例走，高度保持角色/地形尺度。
            var s = room.ScaleFactor > 0f ? room.ScaleFactor : 1f;
            return room.Origin + new Vector3(x * s, y, z * s);
        }

        private static int CountChildren(Transform root)
        {
            var count = 0;
            foreach (Transform child in root) count++;
            return count;
        }
    }
}
