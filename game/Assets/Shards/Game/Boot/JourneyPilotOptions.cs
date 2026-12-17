using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Shards.Core.Difficulty;
using Shards.Core.Run;

namespace Shards.Game.Boot
{
    /// <summary>独立版: -shardsPilot [full|defend|two|death|abandon|again|high|low|exit|crossing|crossing-stop|resume|crossing-death|first-reenter|journey] -shardsSeed 42 -shardsPilotDir PATH
    /// [-shardsGod] [-shardsTimeout 600] [-shardsDoors 0,1,0] [-shardsReroute] [-shardsPilotFocusProbe 秒]。门按战斗房编号,从首战清房后开始,下标从 0 起。
    /// 回放专用焦点探测：到时调用产品自身的 OnApplicationFocus(false) 触发失焦暂停，用于截取暂停页并验证驱动点继续。
    /// crossing-death 在首层保留无敌、进入第二层后解除无敌并阵亡,验证死亡结算与再来一局回到首层;first-reenter 从主菜单新开样局重进首层并清房领奖。</summary>
    public sealed class JourneyPilotOptions
    {
        public string Mode { get; private set; }
        public bool FixedStep { get; private set; }
        public string Directory { get; private set; }
        public int Timeout { get; private set; }
        public bool God { get; private set; }
        /// <summary>full 模式是否启用贴掩体绕回场地中心；默认关闭以保留原版不绕行对照臂。</summary>
        public bool Reroute { get; private set; }
        public float FocusProbeAt { get; private set; } = -1f;
        public bool IsCrossingMode => Mode == "crossing" || Mode == "crossing-stop" || Mode == "resume"
            || Mode == "crossing-death" || Mode == "first-reenter";

        /// <summary>五层完整旅程回放:走主内容库的五层数据驱动路线与断点。</summary>
        public bool IsJourneyMode => Mode == "journey";
        private readonly List<int> _doors = new List<int>();

        public static JourneyPilotOptions Parse(IReadOnlyList<string> args)
        {
            if (!LaunchOptions.HasFlag(args, "-shardsPilot")) return null;
            var launch = LaunchOptions.Parse(args);
            var mode = LaunchOptions.GetValue(args, "-shardsPilot");
            if (mode == null || mode.StartsWith("-", StringComparison.Ordinal)) mode = "full";
            var god = LaunchOptions.HasFlag(args, "-shardsGod");
            switch (mode)
            {
                case "again": case "defend": case "exit": case "two": case "death": case "abandon": case "first-reenter":
                    if (god) throw new ArgumentException("-shardsGod conflicts with " + mode);
                    break;
                case "full": case "high": case "low": case "crossing": case "crossing-stop": case "resume": case "crossing-death": case "journey": break;
#if UNITY_EDITOR
                case "leave": break;
#endif
                default: throw new ArgumentException("Unknown -shardsPilot mode: " + mode);
            }

            var path = LaunchOptions.GetValue(args, "-shardsPilotDir") ?? launch.ScreenshotDirectory;
            if (string.IsNullOrWhiteSpace(path) || path.StartsWith("-", StringComparison.Ordinal)
                || !launch.Seed.HasValue || launch.IsScreenshotRun)
                throw new ArgumentException("Pilot requires -shardsSeed and -shardsPilotDir, without -shardsScreenshot");
            var timeout = LaunchOptions.HasFlag(args, "-shardsTimeout") ? LaunchOptions.GetValue(args, "-shardsTimeout") : "600";
            if (!int.TryParse(timeout, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds < 1)
                throw new ArgumentException("Invalid -shardsTimeout (seconds)");
            float focusProbe = -1f;
            if (LaunchOptions.HasFlag(args, "-shardsPilotFocusProbe"))
            {
                var probeText = LaunchOptions.GetValue(args, "-shardsPilotFocusProbe");
                if (!float.TryParse(probeText, NumberStyles.Float, CultureInfo.InvariantCulture, out focusProbe) || focusProbe <= 0f)
                    throw new ArgumentException("Invalid -shardsPilotFocusProbe (seconds)");
            }
            var options = new JourneyPilotOptions { FixedStep = LaunchOptions.HasFlag(args, "-shardsFixedStep"), Mode = mode, Directory = Path.GetFullPath(path), God = god, Reroute = LaunchOptions.HasFlag(args, "-shardsReroute"), Timeout = seconds, FocusProbeAt = focusProbe };
            if (LaunchOptions.HasFlag(args, "-shardsDoors"))
            {
                foreach (var token in (LaunchOptions.GetValue(args, "-shardsDoors") ?? "").Split(','))
                {
                    if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var door) || door > 2)
                        throw new ArgumentException("Invalid -shardsDoors index: " + token);
                    options._doors.Add(door);
                }
            }
            return options;
        }

        public int Door(RunState run)
        {
            var index = run.RoomsReached - 1;
            if (index >= 0 && index < _doors.Count) return _doors[index];
            // 两组走同一种普通门策略,差异只来自真实领奖或跳过。
            var normal = 0;
            for (var i = 0; i < run.Doors.Count; i++)
            {
                if (run.Doors[i].Function != RoomFunction.Combat) continue;
                normal = i;
                if (run.Doors[i].Reward != RewardCategory.Heal) return i;
            }
            return normal;
        }

        public int Pick(RunState run)
        {
            var best = -1;
            var value = float.NegativeInfinity;
            for (var i = 0; i < run.Reward.Candidates.Count; i++)
            {
                var candidate = run.Reward.Candidates[i];
                if (candidate.IsTaken) continue;
                if (Mode != "high") return i;
                var score = candidate.Weapon != null ? PowerScore.ScoreOfWeapon(run.Content, candidate.Rarity)
                    : PowerScore.ScoreOfItem(run.Content, candidate.Def);
                if (score <= value) continue;
                value = score;
                best = i;
            }
            return best;
        }
    }
}
