using System;
using System.Collections.Generic;
using Shards.Core.Run;
using Shards.Game.Boot;
using UnityEngine;

namespace Shards.Game.Flow
{
    /// <summary>从开局到结算的真实秒数，按上一次采样的状态归属；菜单及脚本启动耗时不入账。</summary>
    public sealed class JourneyTiming
    {
        public sealed class RoomTime
        {
            public RoomPlan Plan { get; internal set; }
            public double Transition, Fight, Choice, Pause, Travel;
            public double Total => Transition + Fight + Choice + Pause + Travel;
        }

        enum Activity { Transition, Fight, Choice, Pause, Travel }
        readonly List<RoomTime> _rooms = new List<RoomTime>();
        public IReadOnlyList<RoomTime> Rooms => _rooms;
        public double WallSeconds => _last - _start;
        readonly double _start;
        double _last;
        Activity _activity;
        RoomTime _room;

        internal JourneyTiming(RunState run, JourneyPilot pilot)
        {
            _start = _last = Time.realtimeSinceStartupAsDouble;
            Debug.Log($"[Shards] Timing version={Application.version} build={Application.buildGUID} seed={run.Seed} " +
                $"input={(pilot ? pilot.Mode : "manual")} god={pilot && pilot.God}");
            Enter(run.CurrentRoom);
        }

        void Accumulate()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            var delta = now - _last;
            _last = now;
            switch (_activity)
            {
                case Activity.Transition: _room.Transition += delta; break;
                case Activity.Fight: _room.Fight += delta; break;
                case Activity.Choice: _room.Choice += delta; break;
                case Activity.Pause: _room.Pause += delta; break;
                case Activity.Travel: _room.Travel += delta; break;
            }
        }

        internal void Sample(RunState run, bool loading, bool choosing, bool paused)
        {
            Accumulate();
            _activity = choosing ? Activity.Choice : paused ? Activity.Pause : loading ? Activity.Transition
                : run.Phase == RunPhase.InRoom ? Activity.Fight : Activity.Travel;
        }

        internal void Enter(RoomPlan plan)
        {
            if (_room != null) CloseRoom();
            _room = new RoomTime { Plan = plan };
            _rooms.Add(_room);
            _activity = Activity.Transition;
        }

        void CloseRoom()
        {
            Accumulate();
            Debug.Log(FormattableString.Invariant($"[Shards] Timing room={_room.Plan.RoomIndex} layout={_room.Plan.TemplateId} fight={_room.Fight:F4} choice={_room.Choice:F4} transition={_room.Transition:F4} pause={_room.Pause:F4} travel={_room.Travel:F4} wall={_room.Total:F4}"));
        }

        internal void Finish(RunState run)
        {
            CloseRoom();
            Debug.Log(FormattableString.Invariant($"[Shards] Timing outcome={run.Outcome} seed={run.Seed} game={run.ElapsedSeconds:F4} wall={WallSeconds:F4} hp={run.Build.Player.Health:F2}"));
        }
    }
}
