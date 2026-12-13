using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Game.Enemies;
using Shards.Game.Player;
using Shards.Game.Projectiles;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 14.2 独立构建夹具:Shards.exe -shardsStress 输出目录 -shardsSeed 1。不是一局游戏。
    /// 默认清空才出下一波。非 Boss 预算最多 86×1.6=137.6;絮团 0/3..5/6..8 只(至多两群),
    /// 其余每只至少 10,每只分裂精英另加至少 14+8。按 EncounterBuilder 的大群优先、最空波优先
    /// 分配,即使给每波尽量多的分裂(一换二且不递归),也至多 7 只。二阶段 Boss + 8 召唤为峰值。
    /// </summary>
    [DefaultExecutionOrder(1100)]
    public sealed class PastoralStress : MonoBehaviour
    {
        private const string Argument = "-shardsStress";
        private const string Layout = "pastoral.ots.boss.threshing-floor";
        private const int WarmupFrames = 180;
        private const int SampleFrames = 900;
        private const double BudgetMs = 1000.0 / 60;
        private readonly double[] _frameMs = new double[SampleFrames];
        private readonly int[] _shots = new int[SampleFrames];
        private GameBootstrap _boot;
        private string _output;
        private Room _room;
        private PastoralWind _wind;
        private PlayerCharacter _player;
        private EnemyActor _boss;
        private Slot[] _slots;
        private int _hostileSlots;
        private int _enemyTarget;
        private int _frames;
        private int _launches;
        private double _started;
        private double _setupMs;
        private double _sampling;
        private string _error;

        // 池中同一物体可能已经被另一发复用,不能只看 IsFlying。
        private struct Slot
        {
            public ProjectileSpec Spec;
            public Projectile Shot;
            public long AttackId;
        }

        public static void Install(GameBootstrap boot)
        {
            var args = Environment.GetCommandLineArgs();
            if (!LaunchOptions.HasFlag(args, Argument)) return;
            var directory = LaunchOptions.GetValue(args, Argument);
            if (string.IsNullOrWhiteSpace(directory) || directory.StartsWith("-", StringComparison.Ordinal)
                || Application.platform != RuntimePlatform.WindowsPlayer || !Environment.Is64BitProcess
                || Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Debug.LogError("[Shards][Stress] 需要图形模式 Win64 独立构建和 -shardsStress 输出目录。");
                AppExit.Quit(1);
                return;
            }

            var probe = boot.gameObject.AddComponent<PastoralStress>();
            probe._started = Time.realtimeSinceStartupAsDouble;
            probe._boot = boot;
            probe._output = directory;
            Application.logMessageReceived += probe.OnLog;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            if (!AtResolution()) Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        }

        private static bool AtResolution() => Screen.width == 1920 && Screen.height == 1080;

        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) _error ??= message;
        }

        private void Setup()
        {
            _output = Path.Combine(Directory.CreateDirectory(_output).FullName, "stress.json");
            _boot.Ui.CloseAllModals();
            var start = Time.realtimeSinceStartupAsDouble;
            var camera = _boot.MainCamera;
            var style = _boot.Rendering.Style;
            camera.orthographic = true;
            style.ApplyEnvironment(camera);
            _room = _boot.RoomTemplates.Find(Layout).Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms, Parent = _boot.transform,
                Style = slot => style.GetMaterial(slot switch
                {
                    RoomStyleSlots.Ground => StyleSlot.Ground,
                    RoomStyleSlots.Wall => StyleSlot.Wall,
                    RoomStyleSlots.Cover => StyleSlot.Wood,
                    RoomStyleSlots.Platform => StyleSlot.Platform,
                    _ => StyleSlot.Prop,
                }),
            });
            // 固定全场镜头,不假称正式越肩镜头。只在此进程使用,不写显示设置。
            camera.orthographicSize = 25f;
            camera.transform.rotation = Quaternion.Euler(75f, 0f, 0f);
            camera.transform.position = _room.Bounds.center - camera.transform.forward * 45f;
            _wind = new PastoralWind(_boot, _room, unchecked((ulong)(_boot.Options.Seed ?? 1)));
            _boot.Enemies.BindRoom(_room);
            _boot.Enemies.WindDirection = () => _wind.Direction;
            _boot.Enemies.GustRequested += _wind.Gust;
            _boot.Enemies.Spawned += Protect;
            _player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = _boot.Tuning.Player, Combat = _boot.Combat, Displacement = _boot.Displacement,
                Input = _boot.Input, Interactions = _boot.Interactions,
            }, _room.RewardSpot, 0f);
            _player.Unit.Invincibility.Add(Argument);
            _player.Controller.enabled = false;
            _player.Weapons.Give("weapon.rifle");
            _player.Weapons.SetPrimaryHeld(true);
            _boss = _boot.Enemies.Spawn("enemy.boss.scarecrow", _room.EnemySpawns[0].Position);
            _boss.Unit.SetHealth(_boss.Unit.MaxHealth * 0.4f);
            _enemyTarget = 1 + _boss.Def.Boss.Phases[1].Summon.MaxAlive;
            _slots = CreateSlots();
            _setupMs = (Time.realtimeSinceStartupAsDouble - start) * 1000;
            Debug.Log($"[Shards][Stress] fixture={Layout} enemies={_enemyTarget} syntheticShots={_slots.Length} output={_output}");
        }

        private static void Protect(EnemyActor enemy) => enemy.Unit.Invincibility.Add(Argument);

        // ProjectileSystem 没有在飞数量硬上限。以下把不同时间/构筑的负荷叠加作保守压力值,
        // 不代表自然同时可达。每一发仍执行正式池化、风场、扫掠和回收;AI 自然发射的另计。
        private Slot[] CreateSlots()
        {
            var slots = new List<Slot>();
            void Add(int count, ProjectileSpec spec)
            {
                for (var i = 0; i < count; i++) slots.Add(new Slot { Spec = spec });
            }

            // 弹反重置射程,按两程 8s / 二阶段名义周期 3.14s 上取整,忽略轮招、令牌与撞墙。
            var attack = _boss.Def.FindAttack("seedBarrage");
            var seed = attack.Projectile;
            var phase = _boss.Def.Boss.Phases[1];
            var cycle = attack.Timeline.Windup * phase.WindupScale + attack.Timeline.Active
                + attack.Timeline.Recovery + attack.Gap * phase.GapScale;
            _hostileSlots = Mathf.CeilToInt(2 * seed.Lifetime / cycle) * seed.Count;
            Add(_hostileSlots, new ProjectileSpec { Speed = seed.Speed, Range = seed.Speed * seed.Lifetime, Radius = seed.Radius });

            // 步枪 0.5s / 0.125s = 4 发;近 0.5+0.2s 内最多按 6 发母弹计,
            // 每发穿透一次、两次命中各派生 2 枚碎片。碎片不递归,蓄能弹不触发分裂。
            var db = _boot.Combat.Content;
            var rifle = db.Weapons.Get("weapon.rifle");
            var pierce = (int)db.Mods.Get("mod.pierce").GetValue("pierceBonus");
            var split = db.Mods.Get("mod.split");
            var shot = ProjectileSpec.From(rifle.Projectile, pierce);
            var lifetime = shot.Range / shot.Speed;
            Add(Mathf.CeilToInt(lifetime / rifle.Shot.Recovery), shot);
            var shard = new ProjectileSpec { Visual = EffectVisuals.Shard, Speed = split.GetValue("shardSpeed"),
                Range = split.GetValue("shardRange"), Radius = split.GetValue("shardRadius"), Pierce = pierce };
            var sources = Mathf.CeilToInt((lifetime + shard.Range / shard.Speed) / rifle.Shot.Recovery);
            Add(sources * (1 + shot.Pierce) * (int)split.GetValue("shardCount"), shard);
            Add(1, ProjectileSpec.From(rifle.Skill.Projectile, pierce));
            Add(1, ProjectileSpec.From(db.Weapons.Get("weapon.hand_cannon").Skill.Projectile, pierce));
            // 另叠两段快速连击的小斩击、终结剑气和折返飞刃。
            Add(2 * (int)split.GetValue("slashCount"), new ProjectileSpec { Visual = EffectVisuals.SmallSlash,
                Speed = split.GetValue("slashSpeed"), Range = split.GetValue("slashRange"), Radius = split.GetValue("slashRadius") });
            var wave = db.Boons.Get("boon.sword_wave");
            Add(1, new ProjectileSpec { Visual = EffectVisuals.SwordWave, Speed = wave.GetValue("waveSpeed"),
                Range = wave.GetValue("waveRange"), Radius = wave.GetValue("waveRadius"), Pierce = ProjectileSpec.PierceAll });
            var blade = db.Skills.Get("skill.flying_blade");
            Add(1, new ProjectileSpec { Visual = EffectVisuals.FlyingBlade, Speed = blade.GetValue("bladeSpeed"),
                Range = blade.GetValue("range"), Radius = blade.GetValue("bladeRadius"),
                Pierce = ProjectileSpec.PierceAll, Motion = ProjectileMotion.Returning });
            return slots.ToArray();
        }

        private void MaintainLoad()
        {
            for (var i = 0; i < _slots.Length; i++)
            {
                ref var slot = ref _slots[i];
                if (slot.Shot && slot.Shot.IsFlying && slot.Shot.State.AttackId == slot.AttackId) continue;
                var hostile = i < _hostileSlots;
                var origin = hostile ? _boss.AimOrigin : _player.AimOrigin;
                var direction = Quaternion.Euler(0f, (++_launches * 137.5f) % 360f, 0f) * Vector3.forward;
                slot.AttackId = _boot.Combat.Context.NextAttackId();
                var state = new ProjectileState(hostile ? _boss.Unit : _player.Unit, slot.AttackId) { BaseDamage = 1f };
                slot.Shot = _boot.Projectiles.Launch(state, slot.Spec, origin, direction);
            }
        }

        private void LateUpdate()
        {
            try
            {
                var now = Time.realtimeSinceStartupAsDouble;
                if (_error != null) throw new InvalidOperationException(_error);
                if (now - _started > 90) throw new TimeoutException("90s 内未完成压力采样。");
                if (!AtResolution())
                {
                    if (_room == null && now - _started < 10) return;
                    throw new InvalidOperationException($"需要 1920x1080,实际 {Screen.width}x{Screen.height}");
                }
                if (_room == null) Setup();
                _wind.Tick(Time.deltaTime);
                var angle = _boot.Combat.Elapsed * 0.75f;
                var goal = new Vector3(Mathf.Sin(angle), 0f, -Mathf.Cos(angle)) * 6f;
                _player.Motor.Simulate(Vector3.ClampMagnitude((goal - _player.Position) * 5f, 6f), Time.deltaTime);
                _player.SnapFacing(_boss.Position - _player.Position);
                MaintainLoad();

                // 不加速 Boss 召唤。等两批絮团真的在场,再以满载预热和连续采样。
                if (_frames == 0 && _boot.Enemies.AliveCount < _enemyTarget) return;
                if (_boot.Enemies.AliveCount != _enemyTarget || _boot.TimeControl.IsPaused)
                    throw new InvalidOperationException("采样时敌人数量不足或战斗暂停。");
                foreach (var enemy in _boot.Enemies.Enemies)
                    if (enemy && !enemy.IsDead) CheckInFrame(enemy.Center);
                CheckInFrame(_player.Center);
                var active = _boot.Projectiles.Active;
                if (active.Count < _slots.Length) throw new InvalidOperationException("投射物不足。");
                for (var i = 0; i < active.Count; i++) CheckInFrame(active[i].Position);

                // 本帧 unscaledDeltaTime 对应上一幅满载画面。末帧的 IO 与排序不计入样本。
                var index = _frames++ - WarmupFrames;
                if (index < 0) return;
                if (index == 0) _sampling = now;
                else _frameMs[index - 1] = Time.unscaledDeltaTime * 1000.0;
                if (index < SampleFrames) _shots[index] = active.Count;
                else
                {
                    WriteReport(now);
                    enabled = false;
                    AppExit.Quit(0);
                }
            }
            catch (Exception error)
            {
                enabled = false;
                Debug.LogError($"[Shards][Stress] {error}");
                AppExit.Quit(1);
            }
        }

        private void CheckInFrame(Vector3 position)
        {
            var p = _boot.MainCamera.WorldToViewportPoint(position);
            if (p.z <= 0 || p.x < 0 || p.x > 1 || p.y < 0 || p.y > 1)
                throw new InvalidOperationException($"压力对象中心离开视口: {position}");
        }

        private void WriteReport(double now)
        {
            var sorted = (double[])_frameMs.Clone();
            Array.Sort(sorted);
            double sum = 0;
            int slow = 0, minShots = int.MaxValue, maxShots = 0;
            for (var i = 0; i < SampleFrames; i++)
            {
                sum += sorted[i];
                if (sorted[i] > BudgetMs) slow++;
                minShots = Math.Min(minShots, _shots[i]);
                maxShots = Math.Max(maxShots, _shots[i]);
            }
            var fps = 1000 * SampleFrames / sum;
            double Percentile(int percent) => sorted[(SampleFrames * percent + 99) / 100 - 1];
            var report = new
            {
                fixture = Layout, synthetic = true, normalGameplay = false, doorTransitionMeasured = false,
                conditions = "Full-room orthographic camera; invincible actors; phase 2 forced; natural summons; injected projectiles plus AI and held rifle fire; no Journey/HUD. Counts check viewport centers, not occlusion.",
                load = "No global projectile cap. Conservative superposition: reflected barrage lifetime / nominal cycle, rifle + piercing splits, both charged shots, two slashes per strike x2, wave and returning blade. Not a reachable maximum claim.",
                unity = Application.unityVersion, build = Application.buildGUID, development = Debug.isDebugBuild,
                os = SystemInfo.operatingSystem, cpu = SystemInfo.processorType, ramMB = SystemInfo.systemMemorySize,
                gpu = SystemInfo.graphicsDeviceName, vramMB = SystemInfo.graphicsMemorySize, api = SystemInfo.graphicsDeviceType.ToString(),
                width = Screen.width, height = Screen.height, vSync = QualitySettings.vSyncCount, targetFps = Application.targetFrameRate,
                windSeed = _boot.Options.Seed ?? 1, combatSeed = _boot.Options.Seed,
                aliveEnemies = _enemyTarget, injectedHostile = _hostileSlots, injectedPlayer = _slots.Length - _hostileSlots,
                minShots, maxShots, setupMs = _setupMs, geometryMs = _room.Stats.GeometryMilliseconds, navMeshMs = _room.Stats.NavMeshMilliseconds,
                warmupFrames = WarmupFrames, beforeSamplingSeconds = _sampling - _started, sampleSeconds = now - _sampling,
                frames = SampleFrames, clock = "Time.unscaledDeltaTime (ms)", avgFps = fps, avgMs = sum / SampleFrames,
                medianMs = (sorted[(SampleFrames - 1) / 2] + sorted[SampleFrames / 2]) / 2,
                p95Ms = Percentile(95), p99Ms = Percentile(99), maxMs = sorted[SampleFrames - 1],
                worstFrameFps = 1000 / sorted[SampleFrames - 1], frameBudgetMs = BudgetMs,
                framesOver60HzBudget = slow, allFramesWithin60HzBudget = slow == 0, frameMs = _frameMs, projectiles = _shots,
            };
            File.WriteAllText(_output, JsonConvert.SerializeObject(report, Formatting.Indented));
            Debug.Log(FormattableString.Invariant($"[Shards][Stress] fixture only: avgFps={fps:F2} slowFrames={slow}/{SampleFrames} shots={minShots}..{maxShots} saved={_output}"));
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            if (_boot && _boot.Enemies && _wind != null)
            {
                _boot.Enemies.Spawned -= Protect;
                _boot.Enemies.GustRequested -= _wind.Gust;
                _boot.Enemies.WindDirection = null;
            }
            _wind?.Dispose();
            _room?.Dispose();
        }
    }
}
