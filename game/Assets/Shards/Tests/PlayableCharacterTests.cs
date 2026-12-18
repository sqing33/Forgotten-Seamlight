using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Weapons;
using Shards.Game.Characters;
using Shards.Game.TestFixtures;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 可选角色(披风女子)的 PlayMode 验证:选中角色后走真实的玩家流程——按方向键移动、按普攻键近战——
    /// 断言角色 transform 的位移、模型朝向、假人受伤与右手挂点的运动,并在关键时刻截图到任务目录的 evidence 下。
    /// 披风女子的绑定数据还没生成时她的用例被跳过并说明原因;骑士的对照用例始终运行。
    /// </summary>
    public sealed class PlayableCharacterTests : WeaponCombatTestBase
    {
        private const string EvidenceFolder = "2026-12-17-隙光-披风女子";

        /// <summary>镜头与角色出生朝向的夹角:角色要自己转过来,朝向断言才不是摆设。</summary>
        private const float CameraYaw = 35f;

        private const float DummyDistance = 1.6f;

        /// <summary>出手过程中右手挂点至少要离开待机位置这么远(米)。</summary>
        private const float MinimumHandTravel = 0.15f;

        [TearDown]
        public void RestoreDefaultCharacter() => PlayableCharacters.Select(PlayableCharacters.DefaultId);

        // ------------------------------------------------------------ 真实流程:移动与近战

        [UnityTest]
        public IEnumerator CloakWoman_MovesAndStrikes_InRealGameplay() => PlayThrough(PlayableCharacters.CloakWomanId);

        [UnityTest]
        public IEnumerator Knight_MovesAndStrikes_InRealGameplay() => PlayThrough(PlayableCharacters.KnightId);

        private IEnumerator PlayThrough(string id)
        {
            var rig = RequireRig(id);
            PlayableCharacters.Select(id);
            var graphics = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            if (graphics)
            {
                RenderProbe.RequireGraphics();
            }

            // 出生点选在场地里空旷的一角(避开矮平台和高块,近景镜头不会被挡)。角色出生时面朝 +Z,镜头朝 35° 方向:
            // 按前进键后角色要自己转过来,朝向断言才不是摆设。
            var spawn = Arena.PlayerSpawn + new Vector3(-4f, 0f, 4f);
            var heading = Quaternion.Euler(0f, CameraYaw, 0f);
            var view = new FixedCameraView(
                Bootstrap.MainCamera,
                spawn + heading * new Vector3(1.5f, 1.9f, -3.2f),
                spawn + heading * new Vector3(0f, 0.9f, 1.6f),
                () => Player.AimOrigin);
            SpawnPlayer(view, spawn, 0f);
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            DisablePlayerCrits();
            Assert.That(Weapons.Give("weapon.iron_blade"), Is.Not.Null, "应该能拿到铁刃。");

            var avatar = Player.Avatar;
            var model = avatar.Model;
            Assert.That(model, Is.Not.Null, "玩家用的是带动画的模型,而不是占位外观。");
            Assert.That(model.Rig, Is.SameAs(rig), $"玩家用的是选中的角色 {id}。");
            Assert.That(avatar.HeldKind, Is.EqualTo(HeldWeaponKind.Sword));
            Assert.That(avatar.HandAnchor.parent, Is.SameAs(model.HandBone), "右手挂点挂在角色的手部骨骼上。");
            var prop = rig.FindProp(HeldWeaponKind.Sword);
            Assert.That(
                avatar.WeaponRenderers.Select(renderer => renderer.GetComponent<MeshFilter>()?.sharedMesh),
                Is.EquivalentTo(prop.Model.GetComponentsInChildren<MeshFilter>(true).Select(filter => filter.sharedMesh)),
                "手里拿的是这套角色自己的武器模型。");

            // ---- 移动:先让角色背对移动方向,再按前进键。
            var forward = Planar(view.Camera.transform.forward).normalized;
            Player.SnapFacing(Vector3.right);
            var start = Player.Position;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.3f);
            if (graphics)
            {
                yield return Capture($"{id}-running.png");
            }

            yield return WaitGameSeconds(0.3f);
            var moved = Planar(Player.Position - start);
            var toeAngle = Vector3.Angle(ToeDirection(), moved);
            var faceAngle = Vector3.Angle(Planar(avatar.FacingMarker.position - model.HeadBone.position), moved);
            Release(Keyboard.wKey);
            Debug.Log($"[Shards][Test] {id}:0.6 秒移动 {moved.magnitude:F2} 米;位移与镜头前方夹角 {Vector3.Angle(moved, forward):F1} 度,朝向标记与位移夹角 {faceAngle:F1} 度,脚尖与位移夹角 {toeAngle:F1} 度。");
            Assert.That(moved.magnitude, Is.GreaterThan(Player.Config.Movement.MoveSpeed * 0.4f), "角色的 transform 真的发生了位移。");
            Assert.That(Vector3.Angle(moved, forward), Is.LessThan(5f), "位移沿镜头前方。");
            Assert.That(faceAngle, Is.LessThan(5f), "朝向标记在移动方向上:模型朝向与移动方向一致。");
            Assert.That(toeAngle, Is.LessThan(15f), "模型的脚尖朝着移动方向。");
            yield return WaitFrames(30);

            // ---- 站定:固定瞄准方向后把镜头挪到角色右前方近处。
            view.AimDirection = forward;
            Player.SnapFacing(forward);
            var right = Vector3.Cross(Vector3.up, forward);
            var eye = Player.Position + right * 2.3f + forward * 2.6f + Vector3.up * 1.45f;
            var lookAt = Player.Position + forward * 0.7f + Vector3.up * 0.95f;
            var camera = Bootstrap.MainCamera;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye, Vector3.up));
            yield return WaitFrames(5);

            // 朝向标记在脸的高度:绑定数据给了就用它,否则按原来的公式(脖子往上身高的三成)。
            var head = model.HeadBone.position.y - Player.Position.y;
            var bindHead = CharacterModel.FindDeep(rig.Model.transform, rig.HeadBone).position.y - rig.Model.transform.position.y;
            var expectedFace = rig.FaceHeight > 0f ? rig.FaceHeight + head - bindHead : head + rig.Height * 0.3f;
            Assert.That(avatar.FacingMarker.position.y - Player.Position.y, Is.EqualTo(expectedFace).Within(1e-3f), "朝向标记在脸的高度。");

            // 站正、脚踩地:按当前姿势烘焙身体网格量最低与最高点(渲染器自带的包围盒是保守的,量不准脚底)。
            var (lowest, highest) = BodyRange();
            var feet = Player.Position.y;
            Debug.Log($"[Shards][Test] {id}:站立时身体最低点 {lowest.y - feet:F3} 米,最高点 {highest.y - feet:F3} 米(绑定数据记的身高 {rig.Height:F3} 米)。");
            Assert.That(lowest.y - feet, Is.InRange(-0.05f, 0.05f), "脚踩在地面上。");
            Assert.That(highest.y - feet, Is.InRange(rig.Height - 0.15f, rig.Height + 0.05f), "站直:头顶高度与身高一致。");

            if (graphics)
            {
                // 同一机位先拍一张去掉角色的画面,再拍有角色的:躯干位置的像素确实不同,说明画面里画着角色。
                RenderProbe.Frame without = null;
                SetBodyVisible(false);
                yield return RenderProbe.Capture(camera, frame => without = frame);
                SetBodyVisible(true);
                RenderProbe.Frame standing = null;
                yield return RenderProbe.Capture(camera, frame => standing = frame);
                Save(standing, $"{id}-standing.png");
                var torso = Player.Position + Vector3.up * (rig.Height * 0.55f);
                var difference = RenderProbe.MaxChannelDifference(standing.AtWorld(torso), without.AtWorld(torso));
                Debug.Log($"[Shards][Test] {id}:躯干处的像素与去掉角色时的差值 {difference}。");
                Assert.That(difference, Is.GreaterThanOrEqualTo(16), "画面里躯干的位置确实画着角色。");
            }

            // ---- 近战:第一次出手逐帧记右手挂点离待机位置最远走了多远。
            var dummy = TestDummy.Create(Combat, Player.Position + forward * DummyDistance, "dummy");
            var healthBefore = dummy.Unit.Health;
            var handAtRest = avatar.HandAnchor.position;
            yield return Tap(Mouse.leftButton);
            var travel = 0f;
            for (var i = 0; i < 600 && Weapons.CurrentAttack != null; i++)
            {
                travel = Mathf.Max(travel, Vector3.Distance(avatar.HandAnchor.position, handAtRest));
                yield return null;
            }

            yield return WaitUntilIdle();
            Debug.Log($"[Shards][Test] {id}:近战命中 {dummy.DamagingHits} 次,假人失去 {dummy.DamageTaken:F1} 点生命,右手挂点最远离开待机位置 {travel:F2} 米。");
            Assert.That(dummy.DamagingHits, Is.GreaterThanOrEqualTo(1), "近战命中了面前的假人。");
            Assert.That(dummy.Unit.Health, Is.LessThan(healthBefore), "假人受伤了。");
            Assert.That(travel, Is.GreaterThan(MinimumHandTravel), "出手过程中右手挂点真的移动过。");

            // ---- 第二次出手:镜头挪到角色右侧,进入生效窗口时截图(侧面能同时看到角色、武器和假人)。
            if (graphics)
            {
                eye = Player.Position + right * 3.4f + forward * 0.9f + Vector3.up * 1.35f;
                lookAt = Player.Position + forward * 0.8f + Vector3.up * 0.9f;
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye, Vector3.up));
                yield return WaitFrames(3);

                var phase = AttackPhase.None;
                Action<WeaponInstance, AttackRunner, AttackPhase> onPhase = (weapon, attack, current) => phase = current;
                Weapons.AttackPhaseChanged += onPhase;
                yield return Tap(Mouse.leftButton);
                for (var i = 0; i < 600 && phase != AttackPhase.Active && Weapons.CurrentAttack != null; i++)
                {
                    yield return null;
                }

                Weapons.AttackPhaseChanged -= onPhase;
                Assert.That(phase, Is.EqualTo(AttackPhase.Active), "第二次出手进入了生效窗口。");
                yield return Capture($"{id}-attack.png");
                yield return WaitUntilIdle();
            }
        }

        // ------------------------------------------------------------ 角色专有展示

        [UnityTest]
        public IEnumerator Showcase_PosesTheKnight_AndSpins() => Showcase(PlayableCharacters.KnightId);

        [UnityTest]
        public IEnumerator Showcase_PosesTheCloakWoman_AndSpins() => Showcase(PlayableCharacters.CloakWomanId);

        private IEnumerator Showcase(string id)
        {
            var rig = RequireRig(id);
            var graphics = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            if (graphics)
            {
                RenderProbe.RequireGraphics();
            }

            var spawn = Arena.PlayerSpawn;
            var host = new GameObject("Showcase");
            host.transform.position = spawn;
            var showcase = host.AddComponent<CharacterShowcase>();
            showcase.CharacterId = id;
            showcase.SpinDegreesPerSecond = 90f;
            yield return WaitFrames(60);

            Assert.That(showcase.Model, Is.Not.Null, "展示台摆出了角色模型。");
            Assert.That(showcase.Model.Rig, Is.SameAs(rig));
            Assert.That(showcase.NameKey, Is.EqualTo(PlayableCharacters.Find(id).NameKey), "角色名字走本地化键。");
            Assert.That(showcase.Model.Graph.WeightOf(CharacterMotion.Idle), Is.EqualTo(1f), "摆的是待机动作。");
            Assert.That(showcase.Model.Graph.TimeOf(CharacterMotion.Idle), Is.GreaterThan(0.5f), "待机动作在播。");
            Assert.That(showcase.Model.Renderers, Is.Not.Empty);
            Assert.That(showcase.Model.Renderers.All(renderer => renderer.enabled), Is.True);

            // 绕竖直轴自转:一秒转 90 度。
            var turned = Quaternion.Angle(Quaternion.identity, host.transform.rotation);
            Debug.Log($"[Shards][Test] 展示台 {id}:一秒转了 {turned:F1} 度,待机动作播到 {showcase.Model.Graph.TimeOf(CharacterMotion.Idle):F2} 秒。");
            Assert.That(turned, Is.EqualTo(90f).Within(6f));

            // 待机姿势:右手垂在身体一侧,低于头部(绑定姿势是抬着手臂的)。
            var hand = showcase.Model.HandBone.position.y;
            var head = showcase.Model.HeadBone.position.y;
            Assert.That(hand, Is.LessThan(head), "待机时手低于头。");

            if (graphics)
            {
                var camera = Bootstrap.MainCamera;
                var eye = spawn + new Vector3(1.9f, 1.45f, 3.4f);
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(spawn + Vector3.up * 0.85f - eye, Vector3.up));
                yield return WaitFrames(3);
                yield return Capture($"{id}-showcase.png");
            }
        }

        // ------------------------------------------------------------ 选择

        [UnityTest]
        public IEnumerator SelectingCloakWoman_LoadsHerRig_OrFallsBackToKnightWithAWarning()
        {
            var knight = CharacterRigAsset.LoadPlayer();
            Assert.That(knight, Is.Not.Null, "前提:骑士的绑定数据已经生成。");
            var her = CharacterRigAsset.Load(CharacterRigAsset.CloakWomanResourcePath);
            var usable = her != null && her.Model != null;

            PlayableCharacters.Select(PlayableCharacters.CloakWomanId);
            if (!usable)
            {
                LogAssert.Expect(LogType.Warning, new Regex("角色 cloak-woman .*回退到 knight"));
            }

            var selected = PlayableCharacters.LoadSelected();
            Assert.That(selected, Is.SameAs(usable ? her : knight));

            SpawnPlayerWithFixedCamera();
            yield return WaitUntilGrounded();
            Assert.That(Player.Avatar.Model, Is.Not.Null);
            Assert.That(Player.Avatar.Model.Rig, Is.SameAs(usable ? her : knight), "玩家按选中的角色搭出来。");
        }

        [Test]
        public void CommandLine_ReadsTheCharacterArgument()
        {
            Assert.That(PlayableCharacters.FromCommandLine(new[] { "Shards.exe", "-shardsCharacter", "cloak-woman" }), Is.EqualTo(PlayableCharacters.CloakWomanId));
            Assert.That(PlayableCharacters.FromCommandLine(new[] { "Shards.exe", "-shardsCharacter" }), Is.Null);
            Assert.That(PlayableCharacters.FromCommandLine(new[] { "Shards.exe", "-shardsSeed", "7" }), Is.Null);
            Assert.That(PlayableCharacters.All.Select(character => character.Id), Is.EqualTo(new[] { PlayableCharacters.KnightId, PlayableCharacters.CloakWomanId, PlayableCharacters.LampkeeperId }));
            Assert.That(PlayableCharacters.All[0].Id, Is.EqualTo(PlayableCharacters.DefaultId), "默认角色是骑士。");
        }

        [Test]
        public void SelectingAnUnknownCharacter_KeepsTheDefaultWithAWarning()
        {
            LogAssert.Expect(LogType.Warning, new Regex("没有名为 nobody 的可选角色"));
            PlayableCharacters.Select("nobody");
            Assert.That(PlayableCharacters.SelectedId, Is.EqualTo(PlayableCharacters.DefaultId));
            Assert.That(PlayableCharacters.LoadSelected(), Is.SameAs(CharacterRigAsset.LoadPlayer()));
        }

        // ------------------------------------------------------------ 辅助

        /// <summary>读出角色的绑定数据;还没生成时跳过这个用例并说明原因。</summary>
        private static CharacterRigAsset RequireRig(string id)
        {
            var entry = PlayableCharacters.Find(id);
            Assert.That(entry, Is.Not.Null, $"角色表里没有 {id}。");
            var rig = CharacterRigAsset.Load(entry.ResourcePath);
            if (rig == null || rig.Model == null)
            {
                Assert.Ignore($"还没有生成 Resources/{entry.ResourcePath}:放入资产后运行 pwsh tools/unity.ps1 generate。");
            }

            return rig;
        }

        /// <summary>模型脚尖的方向(世界坐标,水平面):脚踝骨骼指向脚趾骨骼。</summary>
        private Vector3 ToeDirection()
        {
            var model = Player.Avatar.Model.transform;
            var foot = CharacterModel.FindDeep(model, "foot.l");
            var toes = CharacterModel.FindDeep(model, "toes.l");
            return Planar(toes.position - foot.position).normalized;
        }

        /// <summary>身体此刻的真实范围(世界坐标的最小点与最大点):蒙皮网格按当前姿势烘焙出顶点再求范围。</summary>
        private (Vector3 Min, Vector3 Max) BodyRange()
        {
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            var baked = new Mesh();
            foreach (var renderer in Player.Avatar.BodyRenderers)
            {
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    skinned.BakeMesh(baked, true);
                    foreach (var vertex in baked.vertices)
                    {
                        var world = skinned.transform.TransformPoint(vertex);
                        min = Vector3.Min(min, world);
                        max = Vector3.Max(max, world);
                    }
                }
                else
                {
                    min = Vector3.Min(min, renderer.bounds.min);
                    max = Vector3.Max(max, renderer.bounds.max);
                }
            }

            UnityEngine.Object.DestroyImmediate(baked);
            return (min, max);
        }

        private void SetBodyVisible(bool visible)
        {
            foreach (var renderer in Player.Avatar.BodyRenderers)
            {
                renderer.enabled = visible;
            }

            foreach (var renderer in Player.Avatar.WeaponRenderers)
            {
                renderer.enabled = visible;
            }
        }

        private IEnumerator Capture(string fileName)
        {
            RenderProbe.Frame captured = null;
            yield return RenderProbe.Capture(Bootstrap.MainCamera, frame => captured = frame);
            Save(captured, fileName);
        }

        /// <summary>把读回的一帧写成 PNG,放到任务目录的 evidence 下,返回绝对路径。</summary>
        private static string Save(RenderProbe.Frame frame, string fileName)
        {
            var directory = Path.Combine(RepositoryRoot, EvidenceFolder, "evidence");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, fileName);
            var image = new Texture2D(RenderProbe.Width, RenderProbe.Height, TextureFormat.RGBA32, false);
            image.SetPixels32(frame.Pixels);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            Debug.Log($"[Shards][Test] 截图:{path}");
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(1024), "截图文件应该写出来了。");
            return path;
        }
    }
}
