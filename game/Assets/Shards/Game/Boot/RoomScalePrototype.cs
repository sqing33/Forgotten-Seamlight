using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Projectiles;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 面积 ×25 原型的独立测量夹具：Shards.exe -shardsRoomScalePrototype 输出目录 [-shardsRoomScale 1|5] [-shardsRoomScaleEnemies 21]。
    /// 只做测量，不创建正式旅程；在同一份构建上用 -shardsRoomScale 分别跑放大前后。
    /// </summary>
    [DefaultExecutionOrder(1100)]
    public sealed class RoomScalePrototype : MonoBehaviour
    {
        public const string Argument = "-shardsRoomScalePrototype";
        private const string Layout = "pastoral.ots.combat.orchard";
        private const int CaptureWidth = 1920;
        private const int CaptureHeight = 1080;
        private const int IdleSampleFrames = 600;
        private const int LoadSampleFrames = 900;
        private const int WarmupFrames = 120;
        private const float StepSeconds = 1f / 60f;

        private readonly List<double> _idleFrameMs = new List<double>();
        private readonly List<double> _loadFrameMs = new List<double>();
        private readonly List<string> _shots = new List<string>();
        private GameBootstrap _boot;
        private string _directory;
        private string _error;
        private Room _room;
        private PlayerCharacter _player;
        private PastoralWind _wind;
        private float _started;
        private int _enemyBudget = 21;
        private double _buildMs;
        private double _viewEnterMs;
        private double _navMeshMs;
        private double _geometryMs;
        private int _objects;
        private int _sceneryVertices;
        private double _pathLength;
        private double _traverseSeconds;
        private string _traverseError;

        public static void Install(GameBootstrap boot)
        {
            var args = Environment.GetCommandLineArgs();
            if (!LaunchOptions.HasFlag(args, Argument)) return;
            var directory = LaunchOptions.GetValue(args, Argument);
            if (string.IsNullOrWhiteSpace(directory) || directory.StartsWith("-", StringComparison.Ordinal)
                || Application.platform != RuntimePlatform.WindowsPlayer || !Environment.Is64BitProcess
                || Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Debug.LogError("[Shards][RoomScale] 需要图形模式 Win64 独立构建和 -shardsRoomScalePrototype 输出目录。");
                AppExit.Quit(1);
                return;
            }

            var probe = boot.gameObject.AddComponent<RoomScalePrototype>();
            probe._boot = boot;
            probe._directory = Path.GetFullPath(directory);
            probe._started = Time.realtimeSinceStartup;
            var enemies = LaunchOptions.GetValue(args, "-shardsRoomScaleEnemies");
            if (!string.IsNullOrEmpty(enemies) && int.TryParse(enemies, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count >= 0)
            {
                probe._enemyBudget = count;
            }

            Application.logMessageReceived += probe.OnLog;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            if (!AtResolution()) Screen.SetResolution(CaptureWidth, CaptureHeight, FullScreenMode.Windowed);
            probe.StartCoroutine(probe.Guard(probe.Run()));
        }

        private static bool AtResolution() => Screen.width == CaptureWidth && Screen.height == CaptureHeight;

        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) _error ??= message;
        }

        private IEnumerator Guard(IEnumerator inner)
        {
            while (true)
            {
                bool moved;
                try
                {
                    moved = inner.MoveNext();
                }
                catch (Exception error)
                {
                    Debug.LogError($"[Shards][RoomScale] {error}");
                    AppExit.Quit(1);
                    yield break;
                }

                if (!moved) yield break;
                yield return inner.Current;
            }
        }

        private IEnumerator Run()
        {
            while (!AtResolution())
            {
                if (Time.realtimeSinceStartup - _started > 12f)
                    throw new InvalidOperationException($"需要 {CaptureWidth}x{CaptureHeight}，实际 {Screen.width}x{Screen.height}");
                yield return null;
            }

            Directory.CreateDirectory(_directory);
            _boot.Ui.CloseAllModals();
            SetupRoom();
            _boot.Input.SetMode(InputMode.Gameplay);

            // 俯视布局实拍：先不进入越肩装置，避免 Cinemachine 接管镜头。
            yield return CaptureOverview("overview-1080p.png");

            var enterStart = Time.realtimeSinceStartupAsDouble;
            _boot.Views.Enter(_room.ViewMode, _room.CreateViewContext(_player));
            _viewEnterMs = (Time.realtimeSinceStartupAsDouble - enterStart) * 1000.0;
            _boot.Views.SetLook(_room.PlayerSpawnYaw, 13f);
            yield return WaitFrames(WarmupFrames);
            yield return CaptureScreen("ots-spawn-1080p.png");

            // 到场地中线偏北的位置回望中央平台，补一张同一相对位置的结构实拍。
            var center = _room.Bounds.center + new Vector3(0f, 0f, _room.Bounds.extents.z * 0.45f);
            _player.Motor.Teleport(center);
            _boot.Views.SetLook(180f, 13f);
            yield return WaitFrames(30);
            yield return CaptureScreen("ots-center-1080p.png");
            _player.Motor.Teleport(_room.PlayerSpawn);
            _boot.Views.SetLook(_room.PlayerSpawnYaw, 13f);
            yield return WaitFrames(30);

            yield return SampleFrames(IdleSampleFrames, _idleFrameMs);
            SpawnLoad(_enemyBudget);
            yield return WaitFrames(60);
            yield return CaptureScreen($"combat-{_enemyBudget}-1080p.png");
            yield return SampleFrames(LoadSampleFrames, _loadFrameMs);
            WriteReport();
            _boot.Enemies.Clear();
            _room?.Dispose();
            _room = null;
            AppExit.Quit(0);
        }

        private void SetupRoom()
        {
            var template = _boot.RoomTemplates.Find(Layout);
            if (template == null) throw new InvalidOperationException("找不到果园模板 " + Layout);
            var style = _boot.Rendering.Style;
            var started = Time.realtimeSinceStartupAsDouble;
            _room = template.Build(new RoomBuildContext
            {
                Config = _boot.Tuning.Rooms,
                Parent = _boot.transform,
                Style = slot => style.GetMaterial(slot switch
                {
                    RoomStyleSlots.Ground => StyleSlot.Ground,
                    RoomStyleSlots.Wall => StyleSlot.Wall,
                    RoomStyleSlots.Cover => StyleSlot.Wood,
                    RoomStyleSlots.Platform => StyleSlot.Platform,
                    _ => StyleSlot.Prop,
                }),
            });
            _buildMs = (Time.realtimeSinceStartupAsDouble - started) * 1000.0;
            _geometryMs = _room.Stats.GeometryMilliseconds;
            _navMeshMs = _room.Stats.NavMeshMilliseconds;
            _objects = _room.Stats.ObjectCount;
            var issues = RoomValidator.Validate(_room, _boot.Tuning.Rooms);
            if (issues.Count != 0) throw new Shards.Core.Data.ContentValidationException(issues);
            var layer = _room.Root.Find(RoomBuilder.SceneryName);
            var mesh = layer != null ? layer.GetComponent<MeshFilter>()?.sharedMesh : null;
            _sceneryVertices = mesh != null ? mesh.vertexCount : 0;
            var camera = _boot.MainCamera;
            style.ApplyEnvironment(camera);
            _wind = new PastoralWind(_boot, _room, 7UL);
            _boot.Enemies.BindRoom(_room);
            _boot.Enemies.WindDirection = () => _wind.Direction;
            _boot.Enemies.GustRequested += _wind.Gust;

            _player = PlayerFactory.Create(new PlayerDependencies
            {
                Config = _boot.Tuning.Player,
                Combat = _boot.Combat,
                Displacement = _boot.Displacement,
                Input = _boot.Input,
                Interactions = _boot.Interactions,
                View = _boot.Views,
            }, _room.PlayerSpawn, _room.PlayerSpawnYaw);
            _player.Unit.Invincibility.Add(Argument);
            _player.Controller.enabled = false;
            _player.Interactor.enabled = false;
            _player.Weapons.Give("weapon.rifle");

            MeasureTraversal();
            _player.Motor.Teleport(_room.PlayerSpawn);
            Debug.Log($"[Shards][RoomScale] setup template={Layout} scale={_room.ScaleFactor} bounds={_room.Bounds.size} " +
                      $"build_ms={_buildMs:0.0} geometry_ms={_geometryMs:0.0} navmesh_ms={_navMeshMs:0.0} objects={_objects} " +
                      $"scenery_vertices={_sceneryVertices} traversal={_traverseSeconds:0.00}s path={_pathLength:0.0}m err={_traverseError ?? "-"}");
        }

        private void MeasureTraversal()
        {
            // 入口站立点到正前方北出口站立点的导航路径：用真实角色控制器按 6 米/秒走完，累加固定步长。
            var start = _room.Entry.StandPosition;
            var exit = _room.Exits.Count > 1 ? _room.Exits[1] : _room.Exits[0];
            var goal = exit.StandPosition;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(start, goal, NavMesh.AllAreas, path) || path.status == NavMeshPathStatus.PathInvalid)
            {
                _traverseError = "no-path";
                return;
            }

            var full = path.corners;
            _pathLength = 0.0;
            for (var i = 1; i < full.Length; i++) _pathLength += Vector3.Distance(full[i - 1], full[i]);
            _player.Motor.Teleport(start);
            var speed = _player.Unit.Stats.Get(Shards.Core.Stats.StatIds.MoveSpeed);
            var steps = 0;
            const int maxSteps = 20000;
            var stalledSteps = 0;
            var detourSide = 1f;
            NavMeshHit hit;
            var target = goal;
            while (steps < maxSteps)
            {
                var position = _player.Position;
                var flat = new Vector3(position.x - goal.x, 0f, position.z - goal.z).magnitude;
                if (flat < 0.45f)
                {
                    _traverseSeconds = steps * StepSeconds;
                    return;
                }

                if (steps % 20 == 0)
                {
                    if (!NavMesh.SamplePosition(position, out hit, 1.5f, NavMesh.AllAreas) ||
                        !NavMesh.CalculatePath(hit.position, goal, NavMesh.AllAreas, path) ||
                        path.corners.Length == 0)
                    {
                        target = goal;
                    }
                    else
                    {
                        var corners = path.corners;
                        var next = corners.Length - 1;
                        for (var i = 1; i < corners.Length; i++)
                        {
                            if (Flat(corners[i] - position).magnitude > 0.22f)
                            {
                                next = i;
                                break;
                            }
                        }

                        target = corners[next];
                    }
                }

                var direction = Flat(target - position);
                if (direction.sqrMagnitude < 1e-4f) direction = Flat(goal - position);
                direction = direction.normalized;
                if (stalledSteps > 0)
                {
                    direction = Quaternion.Euler(0f, detourSide * 70f, 0f) * direction;
                }

                _player.Motor.Simulate(direction * speed, StepSeconds);
                if (steps % 30 == 29)
                {
                    var moved = Vector3.Distance(position, _player.Position);
                    if (moved < 0.08f)
                    {
                        stalledSteps++;
                        if (stalledSteps > 8)
                        {
                            _traverseError = $"stalled at {_player.Position}";
                            _traverseSeconds = steps * StepSeconds;
                            return;
                        }

                        if (stalledSteps % 3 == 0) detourSide = -detourSide;
                    }
                    else
                    {
                        stalledSteps = 0;
                    }
                }

                steps++;
            }

            _traverseSeconds = steps * StepSeconds;
            _traverseError = "timeout";
        }

        private static Vector3 Flat(Vector3 value) => new Vector3(value.x, 0f, value.z);

        private void SpawnLoad(int count)
        {
            if (count <= 0) return;
            var spawns = _room.EnemySpawns;
            var ground = new List<RoomSpawnPoint>();
            foreach (var spawn in spawns)
                if (spawn.HasTag(RoomSpawnTags.Ground)) ground.Add(spawn);
            if (ground.Count == 0) ground.AddRange(spawns);
            var ids = new[] { "enemy.chaser", "enemy.charger", "enemy.shooter", "enemy.fluff" };
            var offsets = new[]
            {
                Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back,
                Vector3.right + Vector3.forward, Vector3.left + Vector3.forward,
                Vector3.right + Vector3.back, Vector3.left + Vector3.back,
            };
            for (var i = 0; i < count; i++)
            {
                var anchor = ground[i % ground.Count];
                var offset = offsets[(i / ground.Count) % offsets.Length];
                var position = anchor.Position + offset * 2.6f;
                if (!_room.Bounds.Contains(position)) position = anchor.Position;
                var enemy = _boot.Enemies.Spawn(ids[i % ids.Length], position);
                if (enemy != null) enemy.Unit.Invincibility.Add(Argument);
            }
        }

        private IEnumerator CaptureOverview(string file)
        {
            var camera = _boot.MainCamera;
            var style = _boot.Rendering.Style;
            var bounds = _room.Bounds;
            var extent = Mathf.Max(bounds.size.x, bounds.size.z);
            var position = bounds.center + new Vector3(0f, extent * 0.85f, -extent * 0.95f);
            var ui = _boot.Ui.Root;
            if (ui != null) ui.style.display = DisplayStyle.None;
            style.ApplyEnvironment(camera);
            camera.orthographic = false;
            camera.fieldOfView = 45f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = extent * 4f + 300f;
            camera.transform.position = position;
            camera.transform.rotation = Quaternion.LookRotation(bounds.center - position, Vector3.up);
            yield return WaitFrames(30);
            // 用离屏渲染拍布局总览，避免界面层叠加影响亮度。
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(CaptureWidth, CaptureHeight, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var previous = RenderTexture.active;
            // 布局总览从很远处俯拍；临时关掉远景洗色，免得大房间被洗成天际色。
            var washId = Shader.PropertyToID("_ShardsDistanceWashColor");
            var wash = Shader.GetGlobalVector(washId);
            Shader.SetGlobalVector(washId, new Vector4(wash.x, wash.y, wash.z, 0f));
            try
            {
                camera.aspect = CaptureWidth / (float)CaptureHeight;
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (!RenderPipeline.SupportsRenderRequest(camera, request))
                    throw new NotSupportedException("当前渲染管线不支持对这台镜头提交渲染请求。");
                for (var i = 0; i < 4; i++)
                {
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    yield return null;
                }

                var image = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGB24, false);
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0, false);
                image.Apply();
                RenderTexture.active = previous;
                var path = Path.Combine(_directory, file);
                File.WriteAllBytes(path, image.EncodeToPNG());
                Destroy(image);
                _shots.Add(file);
            }
            finally
            {
                Shader.SetGlobalVector(washId, wash);
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                camera.ResetAspect();
            }

            if (ui != null) ui.style.display = DisplayStyle.Flex;
        }

        private IEnumerator CaptureScreen(string file)
        {
            yield return new WaitForEndOfFrame();
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            var path = Path.Combine(_directory, file);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Destroy(texture);
            _shots.Add(file);
            yield return null;
        }

        private IEnumerator WaitFrames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        private IEnumerator SampleFrames(int count, List<double> into)
        {
            into.Clear();
            for (var i = 0; i < count; i++)
            {
                yield return null;
                into.Add(Time.unscaledDeltaTime * 1000.0);
            }
        }

        private void Update()
        {
            if (_wind != null) _wind.Tick(Time.deltaTime);
        }

        private void WriteReport()
        {
            var report = new Dictionary<string, object>
            {
                ["template"] = Layout,
                ["scale"] = _room != null ? _room.ScaleFactor : _boot.Tuning.Rooms.Scale.Factor,
                ["factor"] = _boot.Tuning.Rooms.Scale.Factor,
                ["bounds_x"] = _room != null ? _room.Bounds.size.x : 0f,
                ["bounds_z"] = _room != null ? _room.Bounds.size.z : 0f,
                ["build_ms"] = _buildMs,
                ["view_enter_ms"] = _viewEnterMs,
                ["geometry_ms"] = _geometryMs,
                ["navmesh_ms"] = _navMeshMs,
                ["objects"] = _objects,
                ["scenery_vertices"] = _sceneryVertices,
                ["entry_to_exit_seconds"] = _traverseSeconds,
                ["entry_to_exit_path_m"] = _pathLength,
                ["entry_to_exit_error"] = _traverseError,
                ["idle_fps"] = Fps(_idleFrameMs),
                ["idle_frame_ms_p95"] = Percentile(_idleFrameMs, 95),
                ["load_enemies"] = _enemyBudget,
                ["load_fps"] = Fps(_loadFrameMs),
                ["load_frame_ms_p95"] = Percentile(_loadFrameMs, 95),
                ["load_frame_ms_p99"] = Percentile(_loadFrameMs, 99),
                ["resolution"] = $"{Screen.width}x{Screen.height}",
                ["shots"] = _shots,
            };
            var path = Path.Combine(_directory, "metrics.json");
            File.WriteAllText(path, JsonConvert.SerializeObject(report, Formatting.Indented));
            Debug.Log($"[Shards][RoomScale] report={path} scale={report["scale"]} bounds={report["bounds_x"]}x{report["bounds_z"]} " +
                      $"build_ms={_buildMs:0.0} traverse={_traverseSeconds:0.00}s path={_pathLength:0.0}m err={_traverseError ?? "-"} " +
                      $"idle_fps={report["idle_fps"]} load_fps={report["load_fps"]} p95={report["load_frame_ms_p95"]} enemies={_enemyBudget}");
        }

        private static double Fps(List<double> frames)
        {
            if (frames.Count == 0) return 0;
            double sum = 0;
            foreach (var value in frames) sum += value;
            return sum > 0 ? 1000.0 * frames.Count / sum : 0;
        }

        private static double Percentile(List<double> frames, int percent)
        {
            if (frames.Count == 0) return 0;
            var sorted = new List<double>(frames);
            sorted.Sort();
            var index = Mathf.Clamp((sorted.Count * percent + 99) / 100 - 1, 0, sorted.Count - 1);
            return sorted[index];
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            if (_room != null)
            {
                _boot.Enemies.Clear();
                _room.Dispose();
                _room = null;
            }
        }
    }
}
