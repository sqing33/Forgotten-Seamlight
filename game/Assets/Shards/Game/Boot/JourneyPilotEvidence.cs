using System;
using System.Collections;
using System.IO;
using System.Linq;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Run;
using Shards.Core.Weapons;
using Shards.Game.Enemies;
using UnityEngine;

namespace Shards.Game.Boot
{
    public sealed partial class JourneyPilot
    {
        private TextWriter _progress, _replay;
        private string _error, _picture, _clickDetail;
        private bool _done, _success, _moved, _dodged, _swapped, _skill, _hurt, _dealt;
        private int _shots, _pictures, _room = -1, _wave = -1, _doorsRecorded = -1, _picks;
        private int _bossPhase = -1;
        private float _nextReport;
        private Vector3 _entry;
        private double Elapsed => Time.realtimeSinceStartupAsDouble - _start;

        private void StartRecording()
        {
            if (_fixture)
            {
                _progress = _replay = TextWriter.Null;
                return;
            }
            _progress = new StreamWriter(Path.Combine(_options.Directory, "progress.log"), false) { AutoFlush = true };
            _replay = new StreamWriter(Path.Combine(_options.Directory, "replay.txt"), false) { AutoFlush = true };
            Application.logMessageReceived += OnLog;
            Log($"version={Application.version} build={Application.buildGUID} unity={Application.unityVersion} " +
                $"mode={_options.Mode} fixedStep={_options.FixedStep} seed={_boot.Options.Seed} god={_options.God} timeout={_options.Timeout} " +
                $"resolution={Screen.width}x{Screen.height}");
        }

        private void OnLog(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                _error ??= message + "\n" + trace;
        }

        private void Log(string message) => _progress.WriteLine($"{Elapsed:F3} room={Step} {message}");

        private string Status() => $"flow={_boot.Flow.Current} focus={Application.isFocused} input={_boot.Input.Mode} " +
            $"click={_clickName} wave={Journey.Waves?.WaveIndex} alive={_boot.Enemies.AliveCount} " +
            $"pos={Player?.Position} hp={Player?.Health} shots={_shots} enemy={_target?.Def.Id}";

        private void AssertFreshLoadout(string label)
        {
            var build = _run.Build;
            if (build.Mods.GetAll().Count() > 0 || build.Relics.Items.Count > 0 || build.Boons.Items.Count > 0 || build.Skills.GetEquipped().Count() > 0)
                throw new InvalidOperationException($"{label} inherited a previous build: mods={build.Mods.GetAll().Count()} " +
                    $"relics={build.Relics.Items.Count} boons={build.Boons.Items.Count} skills={build.Skills.GetEquipped().Count()}");
            if (_run.Reward != null && _run.Reward.PicksTaken > 0)
                throw new InvalidOperationException($"{label} inherited reward picks: {_run.Reward.PicksTaken}");
        }

        private string Loadout()
        {
            var build = _run.Build;
            return $"power={_run.PowerScore:R} held={build.Weapons.HeldIndex} weapons=" +
                string.Join(",", build.Weapons.GetCarried().Select(w => w.InstanceId + ":" + w.Def.Id + ":" + w.Quality)) +
                " mods=" + string.Join(",", build.Mods.GetAll().Select(m => m.Def.Id)) +
                " relics=" + string.Join(",", build.Relics.Items.Select(i => i.Def.Id)) +
                " boons=" + string.Join(",", build.Boons.Items.Select(i => i.Def.Id + ":" + i.Level)) +
                " skills=" + string.Join(",", build.Skills.GetEquipped().Select(i => i.Def.Id));
        }

        private string ChoiceDetail(string name)
        {
            var pending = _run?.Reward?.Pending;
            if (pending == null) return name;
            if (pending.EmptySlots.Count > 0)
            {
                var slot = pending.EmptySlots[0];
                return $"{name} {slot.Weapon.InstanceId}:{slot.Slot}";
            }
            return name + " " + (pending.Candidates[0] switch
            {
                WeaponInstance w => w.InstanceId + ":" + w.Def.Id,
                ModInstance m => m.Def.Id,
                RelicInstance r => r.Def.Id,
                SkillInstance s => s.Def.Id,
                _ => throw new InvalidOperationException("Unknown replacement target"),
            });
        }

        private void Observe()
        {
            if (Elapsed >= _nextReport)
            {
                _nextReport = (float)Elapsed + 3f;
                Log(Status());
            }
            if (_restarting && Journey.Run != null && Journey.Run != _run)
            {
                if (Journey.Run.Build == _run.Build || Journey.Run.Build.Context == _run.Build.Context || Journey.Run.IsEnded)
                    throw new InvalidOperationException("Restart reused the previous run");
                Log($"restart previous={_run.Seed} next={Journey.Run.Seed}");
                _restarted = true;
                _restarting = _cancelled = false;
                _room = _wave = _doorsRecorded = _bossPhase = -1;
                _run = null;
            }
            if (_run == null && Journey.Run != null)
            {
                _run = Journey.Run;
                if (!_restarted && _run.Seed != unchecked((ulong)_boot.Options.Seed.Value)) throw new InvalidOperationException("Seed mismatch");
                _replay.WriteLine($"seed={_run.Seed} mode={_options.Mode} god={_options.God}");
                if (_options.Mode == "resume")
                {
                    if (!_run.IsCrossing) throw new InvalidOperationException("Resume loaded a non-crossing run");
                    int marked = _run.Reward == null ? 0 : _run.Reward.Candidates.Count(c => c.IsTaken);
                    if (marked != (_run.Reward?.PicksTaken ?? 0))
                        throw new InvalidOperationException($"Resumed reward selection is inconsistent: taken={marked} picks={_run.Reward.PicksTaken}");
                    Log($"resume room={_run.CurrentRoom.RoomIndex} phase={_run.Phase} picks={_run.Reward?.PicksTaken ?? -1} " +
                        $"taken={string.Join(",", _run.Reward?.Candidates.Select((c, i) => c.IsTaken ? i : -1).Where(i => i >= 0) ?? Array.Empty<int>())} {Loadout()}");
                }
                if (_options.Mode == "first-reenter")
                {
                    if (!_run.IsCrossing || _run.CurrentRoom.Layer != 1 || _run.CurrentRoom.RoomIndex != 0)
                        throw new InvalidOperationException($"First reentry did not start at layer 1: crossing={_run.IsCrossing} layer={_run.CurrentRoom.Layer} room={_run.CurrentRoom.RoomIndex}");
                    AssertFreshLoadout("first-reenter");
                    Log($"first-reenter new run seed={_run.Seed} room={_run.CurrentRoom.RoomIndex} layer={_run.CurrentRoom.Layer} {Loadout()}");
                }
                if (_options.Mode == "crossing-death")
                {
                    if (!_run.IsCrossing || _run.CurrentRoom.Layer != 1 || _run.CurrentRoom.RoomIndex != 0)
                        throw new InvalidOperationException($"Crossing death run did not start at layer 1: crossing={_run.IsCrossing} layer={_run.CurrentRoom.Layer} room={_run.CurrentRoom.RoomIndex}");
                    if (_restarted)
                    {
                        AssertFreshLoadout("crossing-death restart");
                        Log($"crossing-death new run seed={_run.Seed} room={_run.CurrentRoom.RoomIndex} layer={_run.CurrentRoom.Layer} {Loadout()}");
                    }
                }
                if (_options.God && !(_options.Mode == "crossing-death" && _restarted)) _run.Build.Player.Invincibility.Add(GodSource);
                _boot.Enemies.Spawned += Spawned;
                var bus = _run.Build.Context.Bus;
                bus.Subscribe<AfterHitEvent>(Hit, this);
                bus.Subscribe<DodgeStartedEvent>(e => { if (e.Unit == _run.Build.Player) { _dodged = true; Log($"dodge game={_run.ElapsedSeconds:F3} hp={_run.Build.Player.Health} phase={_bossPhase + 1}"); } }, this);
                bus.Subscribe<WeaponSwapCompletedEvent>(e => { _swapped = true; Log("swapped " + e.Held.Def.Id); }, this);
                bus.Subscribe<ShotFiredEvent>(e => { if (e.Gun.Owner == _run.Build.Player && ++_shots == 1) Log("first shot"); }, this);
                bus.Subscribe<WeaponSkillUsedEvent>(e => { _skill = true; Log("skill " + e.Weapon.Def.Id); }, this);
                bus.Subscribe<ActiveSkillUsedEvent>(e => Log("active " + e.Skill.Def.Id), this);
            }
            if (_run == null || _run.IsEnded || Journey.Room == null || _boot.Transitions.IsRunning || !Player.Controller.enabled) return;
            if (_options.Mode == "crossing-death" && _options.God && !_godReleased && _run.CurrentRoom.Layer >= 2)
            {
                _godReleased = true;
                _run.Build.Player.Invincibility.Remove(GodSource);
                Log($"god released layer={_run.CurrentRoom.Layer} room={_run.CurrentRoom.RoomIndex} hp={_run.Build.Player.Health}");
            }
            if (_room != Step)
            {
                _room = Step;
                _wave = -1;
                _picks = _shots = 0;
                _clickDetail = null;
                _dealt = _hurt = _moved = _dodged = _swapped = _skill = false;
                _target = null;
                _entry = _anchor = Player.Position;
                _stalledSince = Time.time;
                var room = $"enter {_run.CurrentRoom} layout={Journey.Room.TemplateId} view={Journey.Room.ViewMode}";
                _replay.WriteLine(room);
                Log($"{room} hp={Player.Health} {Loadout()}");
                Picture("entry");
            }
            foreach (var actor in _boot.Enemies.Enemies)
            {
                if (!actor || !actor.IsBoss || _bossPhase == actor.PhaseIndex) continue;
                _bossPhase = actor.PhaseIndex;
                Log($"bossPhase={_bossPhase + 1} game={_run.ElapsedSeconds:F3} bossHp={actor.Unit.Health} hp={Player.Health}");
            }
            if (!_moved && Player.Controller.MoveInput.sqrMagnitude > 0f && Flat(Player.Position - _entry).magnitude > 0.25f)
            {
                _moved = true;
                Log($"moved {_entry} -> {Player.Position}");
            }
            if (Journey.Waves != null && _wave != Journey.Waves.WaveIndex)
            {
                _wave = Journey.Waves.WaveIndex;
                Log($"preview wave={_wave}");
                Picture("preview-" + _wave);
            }
            if (_run.Phase != RunPhase.RoomCleared) return;
            var reward = _run.Reward;
            if (_doorsRecorded != Step)
            {
                _doorsRecorded = Step;
                foreach (var door in _run.Doors) _replay.WriteLine("door " + door);
                if (reward != null)
                {
                    _replay.WriteLine($"reward={reward.Category} picks={reward.PicksAllowed} " +
                        string.Join(",", reward.Candidates.Select(c => c.Def.Id + ":" + c.Rarity)));
                    Log($"clear hp={Player.Health} shots={_shots} {Loadout()}");
                    Picture("clear");
                }
            }
            if (reward == null) return;
            var taken = reward.IsSkipped || reward.IsHealClaimed ? -1 : reward.PicksTaken;
            if (_picks != taken)
            {
                _picks = taken;
                var selection = $"taken={string.Join(",", reward.Candidates.Select((c, i) => c.IsTaken ? i : -1).Where(i => i >= 0))} " +
                    $"skip={reward.IsSkipped} heal={reward.IsHealClaimed} {_clickDetail} {Loadout()}";
                _replay.WriteLine(selection);
                Log(selection);
            }
            if (_options.Mode == "crossing-stop" && _stopCountdown < 0 && _run.Phase == RunPhase.RoomCleared
                && _run.CurrentRoom.RoomIndex == 8 && _run.Reward != null && _run.Reward.PicksAllowed == 2
                && _run.Reward.PicksTaken == 1 && _run.Reward.Candidates.Count(c => c.IsTaken) == 1)
            {
                _stopCountdown = 3;
                Log($"stop-after-first-pick room={_run.CurrentRoom.RoomIndex} picks={_run.Reward.PicksTaken}/{_run.Reward.PicksAllowed} {Loadout()}");
            }
        }

        private void Spawned(EnemyActor enemy)
        {
            var wave = Journey.Waves?.WaveIndex;
            Log($"spawn wave={wave} id={enemy.Def.Id} pack={enemy.PackId} elite={enemy.IsElite} " +
                $"affixes={string.Join(",", enemy.Affixes)} hp={enemy.Unit.MaxHealth:R} damageScale={enemy.Stats.DamageMultiplier:R} at={enemy.Position}");
            Picture("spawn-" + wave);
        }

        private void Hit(AfterHitEvent evt)
        {
            if (evt.Result.HealthLost <= 0f) return;
            if (evt.Hit.Target == _run.Build.Player)
            {
                if (!_hurt) Picture("hurt");
                _hurt = true;
                Log($"hurt={evt.Result.HealthLost} remaining={evt.Hit.Target.Health} game={_run.ElapsedSeconds:F3} phase={_bossPhase + 1} action={evt.Hit.Action}");
            }
            else if (evt.Hit.Attacker == _run.Build.Player && evt.Hit.Target.Faction == Faction.Enemy)
            {
                _lastHit = Time.time;
                if (!_dealt) Picture("hit");
                _dealt = true;
                Log($"dealt={evt.Result.HealthLost} action={evt.Hit.Action} target={evt.Hit.Target.Id} remaining={evt.Hit.Target.Health}");
            }
        }

        private void CheckFirstRoom()
        {
            if (!_moved || !_dodged || !_swapped || !_skill || _shots == 0 || !_dealt || !_pausedOnce
                || _run.Reward?.Candidates.Count != 3 || _run.Reward.PicksTaken < 1)
                throw new InvalidOperationException($"S11 first room incomplete: moved={_moved} dodge={_dodged} swap={_swapped} " +
                    $"skill={_skill} shots={_shots} dealt={_dealt} pause={_pausedOnce} candidates={_run.Reward?.Candidates.Count} taken={_picks}");
        }

        private void Picture(string point) => _picture = point;

        private void Complete(bool success, string detail)
        {
#if UNITY_EDITOR
            Diagnostic = detail;
#endif
            _done = true;
            _success = success;
            Picture(success ? "finished" : "failed");
            Log($"{(success ? "PASS" : "FAIL")} {detail}");
        }

        private IEnumerator CaptureFrames()
        {
            var wait = new WaitForEndOfFrame();
            while (true)
            {
                yield return wait;
                if (_picture == null) continue;
                Texture2D frame = null;
                try
                {
                    var file = $"{++_pictures:D3}-room{Step}-{_picture}.png";
                    frame = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(_options.Directory, file), frame.EncodeToPNG());
                    Log("image=" + file);
                    _picture = null;
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    _done = true;
                    _success = false;
                }
                finally
                {
                    if (frame) Destroy(frame);
                }
                if (!_done) continue;
                AppExit.Quit(_success && _error == null ? 0 : 5);
                yield break;
            }
        }

        private void DetachRun()
        {
            if (_boot != null && _boot.Enemies != null) _boot.Enemies.Spawned -= Spawned;
            _run?.Build.Context.Bus.UnsubscribeSource(this);
            if (_options.God) _run?.Build.Player.Invincibility.Remove(GodSource);
        }

        private void StopRecording()
        {
            Application.logMessageReceived -= OnLog;
            DetachRun();
            _progress?.Dispose();
            _replay?.Dispose();
        }
    }
}
