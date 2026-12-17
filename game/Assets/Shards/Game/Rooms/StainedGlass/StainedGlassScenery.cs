using System;
using System.Collections.Generic;
using Shards.Core.Randomness;
using Shards.Game.Enemies;
using Shards.Game.Interaction;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 彩色玻璃世界的全部视觉:铅条彩窗与玫瑰窗、空中光带与地面光池、可转动的棱镜、门拱,
    /// 以及把房间几何体换成暗色石面。所有物体、网格与材质都归它所有,Dispose 时销毁并还原被替换的材质。
    /// 挂在 room.PropRoot 下,坐标直接用布局/夹具的房间局部坐标。
    /// </summary>
    public sealed class StainedGlassScenery : IDisposable
    {
        public const string MirrorPromptKey = "world.stainedglass.mirror.prompt";

        private const float BeamWidth = 0.5f;
        private const float PoolWidth = 2.0f;
        private const float TweenSpeed = 260f;
        private const float FlashSeconds = 0.35f;

        private readonly Room _room;
        private readonly InteractionRegistry _interactions;
        private readonly StainedGlassFixture _fixture;
        private readonly Texture _grain;
        private readonly Action<int, float> _turnMirror;
        private readonly GameObject _root;
        private readonly GameObject _beams;
        private readonly List<Object> _owned = new List<Object>();
        private readonly List<Material> _beamMeshMaterials = new List<Material>();
        private readonly List<Mesh> _beamMeshes = new List<Mesh>();
        private readonly List<GameObject> _mirrorViews = new List<GameObject>();
        private readonly Dictionary<Renderer, Material> _originals = new Dictionary<Renderer, Material>();
        private readonly Dictionary<Color, Material> _glowMaterials = new Dictionary<Color, Material>();
        private readonly Dictionary<Color, Material> _paneMaterials = new Dictionary<Color, Material>();
        private readonly List<MirrorView> _mirrors = new List<MirrorView>();
        private readonly Rng _rng;
        private readonly Mesh _cube;
        private readonly Shader _paneShader;
        private readonly Shader _glowShader;
        private readonly Material _stone;
        private readonly Material _wall;
        private readonly Material _cover;
        private readonly Material _platform;
        private readonly Material _lead;
        private readonly Material _dressSilver;
        private bool _disposed;

        public StainedGlassScenery(Room room, InteractionRegistry interactions, StainedGlassFixture fixture, Texture grain, Action<int, float> turnMirror)
        {
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _interactions = interactions;
            _fixture = fixture ?? throw new ArgumentNullException(nameof(fixture));
            _grain = grain;
            _turnMirror = turnMirror ?? throw new ArgumentNullException(nameof(turnMirror));
            _rng = new Rng(unchecked((ulong)(fixture.Layout?.GetHashCode() ?? 17)));

            _paneShader = Resources.Load<Shader>("StainedGlass/StainedGlassPane");
            _glowShader = Resources.Load<Shader>("StainedGlass/StainedGlassGlow");
            if (_paneShader == null || _glowShader == null)
            {
                throw new InvalidOperationException("找不到彩色玻璃着色器 Shards/StainedGlassPane 或 Shards/StainedGlassGlow。");
            }

            _root = new GameObject("Stained Glass Scenery");
            _root.transform.SetParent(room.PropRoot, false);
            _beams = new GameObject("Beams");
            _beams.transform.SetParent(_root.transform, false);
            _cube = BuildCubeMesh();
            _owned.Add(_cube);

            _stone = Watercolor("Cathedral Slate", new WatercolorRecipe
            {
                BaseColor = StainedGlassPalette.Slate, WashColor = StainedGlassPalette.SlateDark,
                ShadowTint = StainedGlassPalette.StoneShadow, PaperColor = StainedGlassPalette.PaperDark,
                PaperShow = 0.08f, WashScale = 7f, PatchColor = StainedGlassPalette.Patch, PatchCoverage = 0.12f,
                DistanceWash = 0.5f,
            });
            _wall = Watercolor("Night Stone", new WatercolorRecipe
            {
                BaseColor = StainedGlassPalette.Wall, WashColor = StainedGlassPalette.WallDark,
                TopColor = StainedGlassPalette.WallTop, TopBlend = 0.35f,
                ShadowTint = StainedGlassPalette.StoneShadow, PaperColor = StainedGlassPalette.PaperDark,
                PaperShow = 0.06f, WashScale = 4.5f, PatchColor = StainedGlassPalette.Patch, PatchCoverage = 0.1f,
                DistanceWash = 0.5f,
            });
            _cover = Watercolor("Lead-Traced Stone", new WatercolorRecipe
            {
                BaseColor = StainedGlassPalette.Cover, WashColor = StainedGlassPalette.CoverDark,
                ShadowTint = StainedGlassPalette.StoneShadow, PaperColor = StainedGlassPalette.PaperDark,
                PaperShow = 0.06f, DistanceWash = 0.5f,
            });
            _platform = Watercolor("Worn Stone", new WatercolorRecipe
            {
                BaseColor = StainedGlassPalette.Platform, WashColor = StainedGlassPalette.PlatformDark,
                ShadowTint = StainedGlassPalette.StoneShadow, PaperColor = StainedGlassPalette.PaperDark,
                PaperShow = 0.08f, PatchColor = StainedGlassPalette.Patch, PatchCoverage = 0.14f,
                DistanceWash = 0.5f,
            });
            _lead = Watercolor("Lead Came", new WatercolorRecipe
            {
                BaseColor = StainedGlassPalette.Lead, WashColor = StainedGlassPalette.LeadDark,
                ShadowTint = new Color(0.16f, 0.15f, 0.24f), PaperColor = StainedGlassPalette.PaperDark,
                PaperShow = 0.04f, DistanceWash = 0.4f,
            });
            _dressSilver = Cel("Prism Silver", new CelRecipe
            {
                BaseColor = new Color(0.85f, 0.88f, 0.94f), Emission = new Color(0.09f, 0.1f, 0.14f),
                ShadowTint = new Color(0.6f, 0.63f, 0.78f), OutlineColor = new Color(0.08f, 0.07f, 0.12f),
                ToneSteps = 2, OutlineWidth = 0f, ReceiveShadows = false,
            });

            try
            {
                ReplaceGeometry();
                BuildWindows();
                BuildDoors();
                BuildMirrors();
                BuildLanternTowers();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public int MirrorCount => _mirrors.Count;

        public void ShowBeams(IReadOnlyList<StainedGlassBeamSegment> segments, float beamHeight)
        {
            if (_disposed)
            {
                return;
            }

            ClearBeams();
            if (segments == null)
            {
                return;
            }

            for (var i = 0; i < segments.Count; i++)
            {
                var segment = segments[i];
                var length = Vector2.Distance(segment.From, segment.To);
                if (length < 0.05f)
                {
                    continue;
                }

                var width = segment.EmitterIndex >= 0 && segment.EmitterIndex < _fixture.Emitters.Count
                    ? Mathf.Clamp(_fixture.Emitters[segment.EmitterIndex].Width, 0.2f, 1.5f)
                    : BeamWidth;
                var glow = GlowMaterial(segment.Color);
                AddMeshObject("Light Ribbon", BuildRibbon(segment.From, segment.To, beamHeight + 0.85f, width, 0.9f, 0.7f), glow);
                AddMeshObject("Light Pool", BuildPool(segment.From, segment.To, PoolWidth), glow);
            }
        }

        /// <summary>棱镜转动的补间与闪光;由世界规则的 Tick 驱动。</summary>
        public void UpdateMirrors(float dt)
        {
            if (_disposed)
            {
                return;
            }

            foreach (var mirror in _mirrors)
            {
                if (Mathf.Approximately(mirror.VisualYaw, mirror.TargetVisualYaw))
                {
                    continue;
                }

                mirror.VisualYaw = Mathf.MoveTowards(mirror.VisualYaw, mirror.TargetVisualYaw, dt * TweenSpeed);
                mirror.SlabRoot.transform.localRotation = Quaternion.Euler(0f, mirror.VisualYaw + 90f, 0f);
            }
        }

        public void FlashMirror(int index)
        {
            if (_disposed || index < 0 || index >= _mirrors.Count)
            {
                return;
            }

            _mirrors[index].Flash = FlashSeconds;
            _mirrors[index].ApplyLook();
        }

        /// <summary>棱镜被转动:视觉目标角随逻辑角一起走,并闪一次光。</summary>
        public void PlayMirrorTurn(int index, float deltaDegrees)
        {
            if (_disposed || index < 0 || index >= _mirrors.Count)
            {
                return;
            }

            _mirrors[index].TargetVisualYaw += deltaDegrees;
            _mirrors[index].Flash = FlashSeconds;
            _mirrors[index].ApplyLook();
        }

        /// <summary>给棱镜哨兵戴上的专属轮廓:紫晶棱体、暖光芯与两面银镜。无碰撞体,随敌人根物体销毁。</summary>
        public void DressPrismSentinel(EnemyActor enemy)
        {
            if (_disposed || enemy == null || enemy.transform == null)
            {
                return;
            }

            var anchor = new GameObject("Prism Dress");
            anchor.transform.SetParent(enemy.transform, false);
            _owned.Add(anchor);
            Box("Crystal", anchor.transform, new Vector3(0.8f, 1.2f, 0.8f), new Vector3(0f, 1.05f, 0f), Quaternion.Euler(45f, 45f, 0f), PaneMaterial(StainedGlassPalette.Violet, 0.5f));
            Box("Core", anchor.transform, new Vector3(0.3f, 0.3f, 0.3f), new Vector3(0f, 1.05f, 0f), Quaternion.Euler(0f, 45f, 0f), GlowMaterial(StainedGlassPalette.AmberBright));
            Box("Facet L", anchor.transform, new Vector3(0.62f, 0.86f, 0.05f), new Vector3(-0.44f, 1f, 0.1f), Quaternion.Euler(0f, -35f, 0f), _dressSilver);
            Box("Facet R", anchor.transform, new Vector3(0.62f, 0.86f, 0.05f), new Vector3(0.44f, 1f, 0.1f), Quaternion.Euler(0f, 35f, 0f), _dressSilver);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (var mirror in _mirrors)
            {
                _interactions?.Unregister(mirror);
            }

            _mirrors.Clear();
            foreach (var pair in _originals)
            {
                if (pair.Key != null)
                {
                    pair.Key.sharedMaterial = pair.Value;
                }
            }

            _originals.Clear();
            foreach (var owned in _owned)
            {
                if (owned != null)
                {
                    Object.Destroy(owned);
                }
            }

            _owned.Clear();
            _beamMeshes.Clear();
            _beamMeshMaterials.Clear();
            _glowMaterials.Clear();
            _paneMaterials.Clear();
        }

        // ---------- 构建 ----------

        private void ReplaceGeometry()
        {
            Replace(RoomBuilder.GroundName, _stone);
            Replace(RoomBuilder.PerimeterName, _wall);
            Replace(RoomBuilder.WallsName, _wall);
            Replace(RoomBuilder.CoverName, _cover);
            Replace(RoomBuilder.PlatformsName, _platform);
            Replace(RoomBuilder.RampsName, _platform);
        }

        private void Replace(string nodeName, Material material)
        {
            var node = _room.Root.Find(nodeName);
            if (node == null)
            {
                return;
            }

            foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!_originals.ContainsKey(renderer))
                {
                    _originals.Add(renderer, renderer.sharedMaterial);
                }

                renderer.sharedMaterial = material;
            }
        }

        private void BuildWindows()
        {
            foreach (var emitter in _fixture.Emitters)
            {
                var yaw = Mathf.Atan2(emitter.Direction.x, emitter.Direction.y) * Mathf.Rad2Deg;
                var window = new GameObject("Stained Window");
                window.transform.SetParent(_root.transform, false);
                window.transform.localPosition = new Vector3(emitter.From.x, 0f, emitter.From.y);
                window.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                _owned.Add(window);

                var centerY = Mathf.Max(_fixture.BeamHeight, 1.35f);
                if (emitter.Rose)
                {
                    BuildRose(window.transform, centerY, emitter.Color);
                }
                else
                {
                    BuildLancet(window.transform, centerY, emitter.Color);
                }

                // 出射点的亮核,让光带看起来从窗里流出来。
                Box("Emitter Glow", window.transform, new Vector3(0.34f, 0.34f, 0.34f),
                    new Vector3(0f, _fixture.BeamHeight, 0.3f), Quaternion.Euler(0f, 45f, 0f), GlowMaterial(emitter.Color));
            }
        }

        private void BuildLancet(Transform parent, float centerY, Color color)
        {
            const float width = 1.9f;
            const float height = 2.7f;
            Box("Post L", parent, new Vector3(0.16f, height, 0.16f), new Vector3(-(width / 2f + 0.08f), centerY, 0f), Quaternion.identity, _lead);
            Box("Post R", parent, new Vector3(0.16f, height, 0.16f), new Vector3(width / 2f + 0.08f, centerY, 0f), Quaternion.identity, _lead);
            Box("Lintel", parent, new Vector3(width + 0.32f, 0.18f, 0.18f), new Vector3(0f, centerY + height / 2f + 0.09f, 0f), Quaternion.identity, _lead);
            Box("Sill", parent, new Vector3(width + 0.32f, 0.2f, 0.24f), new Vector3(0f, centerY - height / 2f - 0.1f, 0.03f), Quaternion.identity, _lead);

            const int cols = 3;
            const int rows = 4;
            var innerWidth = width - 0.06f;
            var innerHeight = height - 0.06f;
            var cellWidth = innerWidth / cols;
            var cellHeight = innerHeight / rows;
            for (var row = 0; row < rows; row++)
            {
                for (var col = 0; col < cols; col++)
                {
                    var x = -innerWidth / 2f + cellWidth * (col + 0.5f);
                    var y = centerY - innerHeight / 2f + cellHeight * (row + 0.5f);
                    var tint = PaneVariant(color);
                    Box($"Pane {row}-{col}", parent, new Vector3(cellWidth - 0.08f, cellHeight - 0.08f, 0.05f),
                        new Vector3(x, y, 0.01f), Quaternion.identity, PaneMaterial(tint, 0.58f));
                }
            }

            for (var strip = 1; strip < cols; strip++)
            {
                Box($"Mullion {strip}", parent, new Vector3(0.06f, innerHeight, 0.09f),
                    new Vector3(-innerWidth / 2f + cellWidth * strip, centerY, 0.02f), Quaternion.identity, _lead);
            }

            for (var strip = 1; strip < rows; strip++)
            {
                Box($"Transom {strip}", parent, new Vector3(innerWidth, 0.06f, 0.09f),
                    new Vector3(0f, centerY - innerHeight / 2f + cellHeight * strip, 0.02f), Quaternion.identity, _lead);
            }
        }

        private void BuildRose(Transform parent, float centerY, Color color)
        {
            Box("Rose Frame", parent, new Vector3(2.2f, 2.2f, 0.14f), new Vector3(0f, centerY, 0f), Quaternion.identity, _lead);
            const int petals = 10;
            for (var i = 0; i < petals; i++)
            {
                var angle = 360f / petals * i;
                var radians = angle * Mathf.Deg2Rad;
                var tint = PaneVariant(color);
                Box($"Petal {i}", parent, new Vector3(0.34f, 0.44f, 0.06f),
                    new Vector3(Mathf.Sin(radians) * 0.66f, centerY + Mathf.Cos(radians) * 0.66f, 0.05f),
                    Quaternion.Euler(0f, 0f, -angle), PaneMaterial(tint, 0.6f));
                Box($"Rose Rim {i}", parent, new Vector3(0.34f, 0.16f, 0.1f),
                    new Vector3(Mathf.Sin(radians) * 0.98f, centerY + Mathf.Cos(radians) * 0.98f, 0.06f),
                    Quaternion.Euler(0f, 0f, -angle), _lead);
            }

            Box("Rose Heart", parent, new Vector3(0.52f, 0.52f, 0.07f), new Vector3(0f, centerY, 0.07f), Quaternion.Euler(0f, 0f, 45f), PaneMaterial(PaneVariant(color), 0.66f));
        }

        private void BuildDoors()
        {
            foreach (var door in _room.Doors)
            {
                var local = door.Position - _room.Origin;
                var inward = door.Inward;
                inward.y = 0f;
                if (inward.sqrMagnitude < 1e-6f)
                {
                    continue;
                }

                inward.Normalize();
                var yaw = Mathf.Atan2(inward.x, inward.z) * Mathf.Rad2Deg;
                var arch = new GameObject($"Door Arch {door.Role} {door.Index}");
                arch.transform.SetParent(_root.transform, false);
                arch.transform.localPosition = new Vector3(local.x, 0f, local.z);
                arch.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                _owned.Add(arch);

                Box("Post L", arch.transform, new Vector3(0.3f, 3.1f, 0.34f), new Vector3(-1.15f, 1.55f, 0.16f), Quaternion.identity, _lead);
                Box("Post R", arch.transform, new Vector3(0.3f, 3.1f, 0.34f), new Vector3(1.15f, 1.55f, 0.16f), Quaternion.identity, _lead);
                Box("Lintel", arch.transform, new Vector3(2.9f, 0.36f, 0.34f), new Vector3(0f, 3.24f, 0.16f), Quaternion.identity, _lead);
                var paneColor = door.Role == RoomDoorRole.Entry ? StainedGlassPalette.Violet : StainedGlassPalette.GoldBright;
                Box("Door Light", arch.transform, new Vector3(1.95f, 2.8f, 0.06f), new Vector3(0f, 1.55f, 0.12f), Quaternion.identity, PaneMaterial(paneColor, door.Role == RoomDoorRole.Entry ? 0.42f : 0.55f));
            }
        }

        private void BuildMirrors()
        {
            for (var index = 0; index < _fixture.Mirrors.Count; index++)
            {
                var def = _fixture.Mirrors[index];
                var mirrorRoot = new GameObject($"Prism Mirror {index}");
                mirrorRoot.transform.SetParent(_root.transform, false);
                mirrorRoot.transform.localPosition = new Vector3(def.Position.x, 0f, def.Position.y);
                _owned.Add(mirrorRoot);

                Box("Pedestal", mirrorRoot.transform, new Vector3(0.5f, 0.85f, 0.5f), new Vector3(0f, 0.425f, 0f), Quaternion.identity, _cover);
                Box("Collar", mirrorRoot.transform, new Vector3(0.62f, 0.09f, 0.62f), new Vector3(0f, 0.9f, 0f), Quaternion.identity, _lead);

                var slabRoot = new GameObject("Slab");
                slabRoot.transform.SetParent(mirrorRoot.transform, false);
                slabRoot.transform.localPosition = new Vector3(0f, 1.42f, 0f);
                slabRoot.transform.localRotation = Quaternion.Euler(0f, def.YawDegrees + 90f, 0f);
                _owned.Add(slabRoot);

                var silver = Cel($"Mirror Silver {index}", new CelRecipe
                {
                    BaseColor = new Color(0.87f, 0.9f, 0.96f), Emission = new Color(0.09f, 0.1f, 0.15f),
                    ShadowTint = new Color(0.62f, 0.65f, 0.8f), OutlineColor = new Color(0.08f, 0.07f, 0.12f),
                    ToneSteps = 2, OutlineWidth = 0f, ReceiveShadows = false,
                });
                var slab = Box("Slab", slabRoot.transform, new Vector3(0.92f, 1.06f, 0.09f), Vector3.zero, Quaternion.identity, silver);
                var diamond = Box("Diamond", slabRoot.transform, new Vector3(0.2f, 0.2f, 0.03f), new Vector3(0f, 0f, 0.07f), Quaternion.Euler(0f, 0f, 45f), GlowMaterial(StainedGlassPalette.MirrorGlow));
                diamond.name = $"Prism Diamond {index}";

                var view = new MirrorView(index, mirrorRoot, slabRoot, slab, silver, _turnMirror) { VisualYaw = def.YawDegrees, TargetVisualYaw = def.YawDegrees };
                _mirrors.Add(view);
                _mirrorViews.Add(mirrorRoot);
                _interactions?.Register(view);
            }
        }

        // ---------- 光带与光池 ----------

        private void ClearBeams()
        {
            foreach (Transform child in _beams.transform)
            {
                Object.Destroy(child.gameObject);
            }

            foreach (var mesh in _beamMeshes)
            {
                Object.Destroy(mesh);
            }

            _beamMeshes.Clear();
        }

        /// <summary>灯楼布局在臂端加自发光灯柱与中央光环、臂端地面光斑，抬第一人称档的基准亮度。</summary>
        private void BuildLanternTowers()
        {
            if (_room.TemplateId == "glass.fp.combat.lantern")
            {
            var warm = new Color(1f, 0.62f, 0.25f);
            var cool = new Color(0.42f, 0.58f, 0.85f);
            var floor = new Color(0.62f, 0.76f, 0.95f);
            var washA = new Color(0.95f, 0.6f, 0.3f);
            var washB = new Color(0.5f, 0.7f, 1f);
            foreach (var screen in new[]
                     {
                         new Vector3(-2.5f, 0f, -10.5f), new Vector3(0f, 0f, 10.5f),
                         new Vector3(-10.5f, 0f, 0f), new Vector3(10.5f, 0f, 0f),
                     })
            {
                Vector3 along = Math.Abs(screen.x) > 0.1f ? new Vector3(0f, 0f, 1f) : new Vector3(1f, 0f, 0f);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 pos = screen + along * (1.6f * side);
                    Box("Lantern Post", _root.transform, new Vector3(0.16f, 2.6f, 0.16f), pos + new Vector3(0f, 1.3f, 0f), Quaternion.identity, _lead);
                    Box("Lantern Flame", _root.transform, new Vector3(0.8f, 0.9f, 0.8f), pos + new Vector3(0f, 2.4f, 0f), Quaternion.identity, GlowMaterial(warm));
                }
                Box("Arm Glow", _root.transform, new Vector3(4f, 0.04f, 4f), screen * 0.82f + new Vector3(0f, 0.03f, 0f), Quaternion.identity, GlowMaterial(floor));
            }
            // 臂端窗洗光:四条臂各一面大自发光窗面,抬第一人称视野里的亮部占比。
            Box("Window Wash N", _root.transform, new Vector3(6f, 3f, 0.15f), new Vector3(0f, 1.9f, 13.4f), Quaternion.identity, GlowMaterial(washB));
            Box("Window Wash S", _root.transform, new Vector3(6f, 3f, 0.15f), new Vector3(0f, 1.9f, -13.4f), Quaternion.identity, GlowMaterial(washA));
            Box("Window Wash E", _root.transform, new Vector3(0.15f, 3f, 6f), new Vector3(13.4f, 1.9f, 0f), Quaternion.identity, GlowMaterial(washA));
            Box("Window Wash W", _root.transform, new Vector3(0.15f, 3f, 6f), new Vector3(-13.4f, 1.9f, 0f), Quaternion.identity, GlowMaterial(washB));
            foreach (var diag in new[] { new Vector3(5f, 0.03f, 5f), new Vector3(-5f, 0.03f, 5f), new Vector3(5f, 0.03f, -5f), new Vector3(-5f, 0.03f, -5f) })
            {
                Box("Diag Glow", _root.transform, new Vector3(3f, 0.04f, 3f), diag, Quaternion.identity, GlowMaterial(floor));
            }
            // 南臂前景光斑:出生点视线范围内的地面提亮。
            Box("Fore Glow S", _root.transform, new Vector3(7f, 0.04f, 5f), new Vector3(0f, 0.03f, -11.4f), Quaternion.identity, GlowMaterial(floor));
            Box("Fore Glow M", _root.transform, new Vector3(6f, 0.04f, 4f), new Vector3(0f, 0.03f, -4.6f), Quaternion.identity, GlowMaterial(floor));
            foreach (var rim in new[]
                     {
                         new Vector3(3.1f, 1.12f, 0f), new Vector3(-3.1f, 1.12f, 0f),
                         new Vector3(0f, 1.12f, 3.1f), new Vector3(0f, 1.12f, -3.1f),
                     })
            {
                Box("Font Light Ring", _root.transform, new Vector3(0.6f, 0.24f, 0.6f), rim, Quaternion.identity, GlowMaterial(cool));
            }
            }
            // 唱诗席:玫瑰大窗 + 侧墙高窗 + 地面大面积光斑 + 左右/后墙洗光,让暮色里的彩窗、地面与墙面都可辨。
            if (_room.TemplateId == "glass.fp.combat.choir")
            {
                BuildChoirLight();
            }
        }

        private void BuildChoirLight()
        {
            var floor = new Color(0.55f, 0.68f, 0.88f);
            var aisle = new Color(0.72f, 0.6f, 0.44f);
            var wallRuby = new Color(0.4f, 0.16f, 0.2f);
            var wallAzure = new Color(0.16f, 0.28f, 0.48f);
            var wallViolet = new Color(0.3f, 0.2f, 0.46f);

            // 地面光斑:中殿三段 + 两侧廊,铺满第一人称视野里的地面。
            Box("Nave Glow", _root.transform, new Vector3(6f, 0.04f, 12f), new Vector3(0f, 0.03f, -1f), Quaternion.identity, GlowMaterial(floor));
            Box("Nave Glow W", _root.transform, new Vector3(6f, 0.04f, 12f), new Vector3(-8f, 0.03f, -1f), Quaternion.identity, GlowMaterial(floor));
            Box("Nave Glow E", _root.transform, new Vector3(6f, 0.04f, 12f), new Vector3(8f, 0.03f, -1f), Quaternion.identity, GlowMaterial(floor));
            Box("Choir Fore Glow", _root.transform, new Vector3(11f, 0.04f, 4f), new Vector3(0f, 0.03f, -10.2f), Quaternion.identity, GlowMaterial(floor));
            Box("Choir Aisle W", _root.transform, new Vector3(2.4f, 0.04f, 18f), new Vector3(-11.2f, 0.03f, 0f), Quaternion.identity, GlowMaterial(aisle));
            Box("Choir Aisle E", _root.transform, new Vector3(2.4f, 0.04f, 18f), new Vector3(11.2f, 0.03f, 0f), Quaternion.identity, GlowMaterial(floor));

            // 墙面洗光:左右墙红/蓝、祭坛内墙紫、后墙高处补一盏,压掉大片近黑墙面与天空。
            Box("Wash West", _root.transform, new Vector3(0.12f, 13.5f, 24f), new Vector3(-12.92f, 6.75f, 0f), Quaternion.identity, GlowMaterial(wallRuby));
            Box("Wash East", _root.transform, new Vector3(0.12f, 13.5f, 24f), new Vector3(12.92f, 6.75f, 0f), Quaternion.identity, GlowMaterial(wallAzure));
            Box("Wash Chancel", _root.transform, new Vector3(12f, 5f, 0.12f), new Vector3(0f, 2.5f, 10.2f), Quaternion.identity, GlowMaterial(wallViolet));
            Box("Wash North", _root.transform, new Vector3(24f, 13.5f, 0.12f), new Vector3(0f, 6.75f, 12.9f), Quaternion.identity, GlowMaterial(wallViolet));
            // 出生点前两块掩体的迎脸补一点暖灰洗光,避免画面下缘整块近黑。
            var coverWash = new Color(0.26f, 0.22f, 0.33f);
            Box("Cover Wash W", _root.transform, new Vector3(2.3f, 1.05f, 0.05f), new Vector3(-2.5f, 0.6f, -10.28f), Quaternion.identity, GlowMaterial(coverWash));
            Box("Cover Wash E", _root.transform, new Vector3(2.3f, 1.05f, 0.05f), new Vector3(2.5f, 0.6f, -10.28f), Quaternion.identity, GlowMaterial(coverWash));

            // 彩窗:后墙玫瑰大窗 + 两侧高窗,分格自发光,确保画面里能辨认出彩色玻璃。
            BuildChoirRose(new Vector3(0f, 3.15f, 10.12f), 1.25f);
            BuildChoirLancet(new Vector3(-3.9f, 2.9f, 10.12f), 180f, new[] { "ruby", "amber" });
            BuildChoirLancet(new Vector3(3.9f, 2.9f, 10.12f), 180f, new[] { "azure", "violet" });
            BuildChoirLancet(new Vector3(-12.86f, 3.1f, -5.5f), 90f, new[] { "ruby", "violet" });
            BuildChoirLancet(new Vector3(-12.86f, 3.1f, 3.5f), 90f, new[] { "amber", "emerald" });
            BuildChoirLancet(new Vector3(12.86f, 3.1f, -5f), -90f, new[] { "azure", "emerald" });
            BuildChoirLancet(new Vector3(12.86f, 3.1f, 3f), -90f, new[] { "azure", "gold" });
        }

        /// <summary>唱诗席后墙的大玫瑰窗:外框铅条 + 十二瓣多色玻璃 + 金色心。</summary>
        private void BuildChoirRose(Vector3 position, float radius)
        {
            var root = new GameObject("Choir Rose Window");
            root.transform.SetParent(_root.transform, false);
            root.transform.localPosition = position;
            root.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            _owned.Add(root);

            var frame = radius * 2f + 0.24f;
            Box("Frame Top", root.transform, new Vector3(frame, 0.14f, 0.12f), new Vector3(0f, radius + 0.05f, 0.04f), Quaternion.identity, _lead);
            Box("Frame Bottom", root.transform, new Vector3(frame, 0.14f, 0.12f), new Vector3(0f, -(radius + 0.05f), 0.04f), Quaternion.identity, _lead);
            Box("Frame Left", root.transform, new Vector3(0.14f, frame, 0.12f), new Vector3(-(radius + 0.05f), 0f, 0.04f), Quaternion.identity, _lead);
            Box("Frame Right", root.transform, new Vector3(0.14f, frame, 0.12f), new Vector3(radius + 0.05f, 0f, 0.04f), Quaternion.identity, _lead);

            var colors = new[] { "violet", "ruby", "amber", "azure", "emerald" };
            const int petals = 12;
            for (var i = 0; i < petals; i++)
            {
                var angle = 360f / petals * i;
                var radians = angle * Mathf.Deg2Rad;
                var x = Mathf.Sin(radians) * radius * 0.62f;
                var y = Mathf.Cos(radians) * radius * 0.62f;
                var color = StainedGlassLayouts.ColorOf(colors[i % colors.Length]);
                Box($"Petal {i}", root.transform, new Vector3(radius * 0.44f, radius * 0.54f, 0.06f),
                    new Vector3(x, y, 0.06f), Quaternion.Euler(0f, 0f, -angle), PaneMaterial(Tint(color, 0.88f), 0.84f));
                Box($"Rim {i}", root.transform, new Vector3(radius * 0.22f, radius * 0.16f, 0.1f),
                    new Vector3(Mathf.Sin(radians) * radius * 0.94f, Mathf.Cos(radians) * radius * 0.94f, 0.07f),
                    Quaternion.Euler(0f, 0f, -angle), _lead);
            }

            Box("Rose Heart", root.transform, new Vector3(radius * 0.48f, radius * 0.48f, 0.08f),
                new Vector3(0f, 0f, 0.08f), Quaternion.Euler(0f, 0f, 45f), PaneMaterial(StainedGlassLayouts.ColorOf("gold"), 0.92f));
        }

        /// <summary>唱诗席侧墙高窗:铅条框 + 两种颜色交替分格的自发光彩绘玻璃。</summary>
        private void BuildChoirLancet(Vector3 position, float yaw, string[] palette)
        {
            const float width = 1.6f;
            const float height = 2.7f;
            const int cols = 2;
            const int rows = 3;
            var root = new GameObject("Choir Lancet Window");
            root.transform.SetParent(_root.transform, false);
            root.transform.localPosition = position;
            root.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            _owned.Add(root);

            Box("Post L", root.transform, new Vector3(0.14f, height + 0.3f, 0.14f), new Vector3(-(width / 2f + 0.07f), 0f, 0.04f), Quaternion.identity, _lead);
            Box("Post R", root.transform, new Vector3(0.14f, height + 0.3f, 0.14f), new Vector3(width / 2f + 0.07f, 0f, 0.04f), Quaternion.identity, _lead);
            Box("Lintel", root.transform, new Vector3(width + 0.4f, 0.16f, 0.16f), new Vector3(0f, height / 2f + 0.08f, 0.04f), Quaternion.identity, _lead);
            Box("Sill", root.transform, new Vector3(width + 0.4f, 0.18f, 0.2f), new Vector3(0f, -(height / 2f + 0.09f), 0.04f), Quaternion.identity, _lead);

            var innerWidth = width - 0.06f;
            var innerHeight = height - 0.06f;
            var cellWidth = innerWidth / cols;
            var cellHeight = innerHeight / rows;
            for (var row = 0; row < rows; row++)
            {
                for (var col = 0; col < cols; col++)
                {
                    var x = -innerWidth / 2f + cellWidth * (col + 0.5f);
                    var y = -innerHeight / 2f + cellHeight * (row + 0.5f);
                    var color = StainedGlassLayouts.ColorOf(palette[(row + col) % palette.Length]);
                    Box($"Pane {row}-{col}", root.transform, new Vector3(cellWidth - 0.08f, cellHeight - 0.08f, 0.05f),
                        new Vector3(x, y, 0.06f), Quaternion.identity, PaneMaterial(Tint(color, 0.9f), 0.8f));
                }
            }

            for (var strip = 1; strip < cols; strip++)
            {
                Box($"Mullion {strip}", root.transform, new Vector3(0.06f, innerHeight, 0.1f),
                    new Vector3(-innerWidth / 2f + cellWidth * strip, 0f, 0.07f), Quaternion.identity, _lead);
            }

            for (var strip = 1; strip < rows; strip++)
            {
                Box($"Transom {strip}", root.transform, new Vector3(innerWidth, 0.06f, 0.1f),
                    new Vector3(0f, -innerHeight / 2f + cellHeight * strip, 0.07f), Quaternion.identity, _lead);
            }
        }

        private void AddMeshObject(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_beams.transform, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _owned.Add(go);
            _beamMeshes.Add(mesh);
        }

        private Mesh BuildRibbon(Vector2 from, Vector2 to, float height, float width, float alphaFrom, float alphaTo)
        {
            var axis = (to - from).normalized;
            var normal = new Vector2(-axis.y, axis.x) * width * 0.5f;
            var mesh = new Mesh { name = "Stained Glass Ribbon" };
            mesh.vertices = new[]
            {
                new Vector3(from.x + normal.x, height, from.y + normal.y),
                new Vector3(from.x - normal.x, height, from.y - normal.y),
                new Vector3(to.x - normal.x, height, to.y - normal.y),
                new Vector3(to.x + normal.x, height, to.y + normal.y),
            };
            mesh.colors = new[]
            {
                new Color(1f, 1f, 1f, alphaFrom), new Color(1f, 1f, 1f, alphaFrom),
                new Color(1f, 1f, 1f, alphaTo), new Color(1f, 1f, 1f, alphaTo),
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            return mesh;
        }

        private Mesh BuildPool(Vector2 from, Vector2 to, float width)
        {
            var axis = (to - from).normalized;
            var normal = new Vector2(-axis.y, axis.x) * width * 0.5f;
            const float y = 0.03f;
            var mesh = new Mesh { name = "Stained Glass Pool" };
            mesh.vertices = new[]
            {
                Local(from, normal, -1f, y), Local(from, normal, 0f, y), Local(from, normal, 1f, y),
                Local(to, normal, -1f, y), Local(to, normal, 0f, y), Local(to, normal, 1f, y),
            };
            mesh.colors = new[]
            {
                new Color(1f, 1f, 1f, 0.04f), new Color(1f, 1f, 1f, 0.5f), new Color(1f, 1f, 1f, 0.04f),
                new Color(1f, 1f, 1f, 0.04f), new Color(1f, 1f, 1f, 0.5f), new Color(1f, 1f, 1f, 0.04f),
            };
            mesh.triangles = new[] { 0, 1, 4, 0, 4, 3, 1, 2, 5, 1, 5, 4 };
            return mesh;
        }

        private static Vector3 Local(Vector2 along, Vector2 normal, float side, float y)
            => new Vector3(along.x + normal.x * side, y, along.y + normal.y * side);

        // ---------- 材质 ----------

        private Material Watercolor(string name, WatercolorRecipe recipe)
        {
            var material = recipe.CreateMaterial(_grain);
            material.name = name;
            _owned.Add(material);
            return material;
        }

        private Material Cel(string name, CelRecipe recipe)
        {
            var material = recipe.CreateMaterial(_grain);
            material.name = name;
            _owned.Add(material);
            return material;
        }

        private Material GlowMaterial(Color color)
        {
            if (_glowMaterials.TryGetValue(color, out var existing))
            {
                return existing;
            }

            var material = new Material(_glowShader) { name = "Stained Glass Glow" };
            material.SetColor("_Color", color);
            material.SetFloat("_Intensity", 0.95f);
            _glowMaterials.Add(color, material);
            _owned.Add(material);
            return material;
        }

        private Material PaneMaterial(Color color, float alpha)
        {
            var key = new Color(color.r, color.g, color.b, alpha);
            if (_paneMaterials.TryGetValue(key, out var existing))
            {
                return existing;
            }

            var material = new Material(_paneShader) { name = "Stained Glass Pane" };
            material.SetColor("_Color", key);
            material.SetFloat("_Alpha", alpha);
            material.SetFloat("_Emission", 1.15f);
            _paneMaterials.Add(key, material);
            _owned.Add(material);
            return material;
        }

        private Color PaneVariant(Color color)
        {
            var variants = new[]
            {
                color,
                Tint(color, 1.35f),
                Tint(color, 0.62f),
                Color.Lerp(color, Color.white, 0.4f),
                Color.Lerp(color, StainedGlassPalette.Lead, 0.45f),
            };
            return variants[_rng.NextInt(variants.Length)];
        }

        private static Color Tint(Color color, float factor)
            => new Color(Mathf.Clamp01(color.r * factor), Mathf.Clamp01(color.g * factor), Mathf.Clamp01(color.b * factor), color.a);

        // ---------- 几何体 ----------

        private GameObject Box(string name, Transform parent, Vector3 size, Vector3 localPosition, Quaternion localRotation, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = size;
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = _cube;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _owned.Add(go);
            return go;
        }

        private static Mesh BuildCubeMesh()
        {
            var mesh = new Mesh { name = "Stained Glass Unit Cube" };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            void Face(Vector3 normal, Vector3 right, Vector3 up)
            {
                var start = vertices.Count;
                var center = normal * 0.5f;
                vertices.Add(center - right * 0.5f - up * 0.5f);
                vertices.Add(center + right * 0.5f - up * 0.5f);
                vertices.Add(center + right * 0.5f + up * 0.5f);
                vertices.Add(center - right * 0.5f + up * 0.5f);
                for (var i = 0; i < 4; i++) normals.Add(normal);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(0f, 1f));
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
            }

            Face(Vector3.back, Vector3.right, Vector3.up);
            Face(Vector3.forward, Vector3.left, Vector3.up);
            Face(Vector3.right, Vector3.forward, Vector3.up);
            Face(Vector3.left, Vector3.back, Vector3.up);
            Face(Vector3.up, Vector3.right, Vector3.back);
            Face(Vector3.down, Vector3.right, Vector3.forward);
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        /// <summary>一面可交互的棱镜。</summary>
        private sealed class MirrorView : IInteractable
        {
            private readonly Action<int, float> _turn;
            private readonly Color _baseEmission;

            public MirrorView(int index, GameObject root, GameObject slabRoot, GameObject slab, Material silver, Action<int, float> turn)
            {
                Index = index;
                Root = root;
                SlabRoot = slabRoot;
                Slab = slab;
                Silver = silver;
                _turn = turn;
                _baseEmission = silver.HasProperty("_EmissionColor") ? silver.GetColor("_EmissionColor") : Color.black;
            }

            public int Index { get; }
            public GameObject Root { get; }
            public GameObject SlabRoot { get; }
            public GameObject Slab { get; }
            public Material Silver { get; }
            public float VisualYaw;
            public float TargetVisualYaw;
            public float Flash;
            public bool Focused;

            public Vector3 InteractionPoint => Root != null ? Root.transform.position + Vector3.up * 1.35f : Vector3.zero;

            public string PromptKey => MirrorPromptKey;

            public bool IsAvailable => Root != null;

            public void SetFocused(bool focused)
            {
                Focused = focused;
                if (SlabRoot != null)
                {
                    SlabRoot.transform.localScale = focused ? Vector3.one * 1.12f : Vector3.one;
                }

                ApplyLook();
            }

            public void Interact(Interactor interactor) => _turn?.Invoke(Index, 45f);

            public void ApplyLook()
            {
                if (Silver == null)
                {
                    return;
                }

                var flash = Mathf.Clamp01(Flash / FlashSeconds);
                var emission = _baseEmission * (Focused ? 2.2f : 1f) + StainedGlassPalette.MirrorFlash * flash;
                Silver.SetColor("_EmissionColor", emission);
            }
        }
    }

    /// <summary>本世界视觉共用的一组色(石面、铅条、玻璃与光)。</summary>
    internal static class StainedGlassPalette
    {
        public static readonly Color Slate = Rgb(52, 50, 64);
        public static readonly Color SlateDark = Rgb(40, 38, 52);
        public static readonly Color Wall = Rgb(46, 48, 68);
        public static readonly Color WallDark = Rgb(36, 38, 56);
        public static readonly Color WallTop = Rgb(60, 62, 86);
        public static readonly Color Cover = Rgb(56, 50, 66);
        public static readonly Color CoverDark = Rgb(44, 40, 54);
        public static readonly Color Platform = Rgb(66, 60, 80);
        public static readonly Color PlatformDark = Rgb(52, 48, 66);
        public static readonly Color Patch = Rgb(62, 58, 80);
        public static readonly Color PaperDark = Rgb(30, 28, 40);
        public static readonly Color StoneShadow = Rgb(46, 44, 76);
        public static readonly Color Lead = Rgb(28, 26, 34);
        public static readonly Color LeadDark = Rgb(22, 20, 28);
        public static readonly Color Violet = Rgb(128, 64, 208);
        public static readonly Color AmberBright = Rgb(255, 196, 84);
        public static readonly Color GoldBright = Rgb(240, 202, 92);
        public static readonly Color MirrorGlow = Rgb(170, 220, 255);
        public static readonly Color MirrorFlash = Rgb(90, 130, 170);

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);
    }
}
