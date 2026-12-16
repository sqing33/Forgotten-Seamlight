using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class BossVisualTests : EnemyTestBase
    {
        [TestCase("RiftHarvester", 14)]
        [TestCase("Inktide", 10)]
        public void ImportRetainsRigidPartsAtlasAndMotion(string id, int count)
        {
            var path = "Bosses/" + id;
            var model = Resources.Load<GameObject>(path);
            Assert.That(model, Is.Not.Null);
            var parts = model.GetComponentsInChildren<MeshFilter>();
            var clips = Resources.LoadAll<AnimationClip>(path);
            var atlas = Resources.Load<Texture2D>(path + "_Pigment");
            Assert.That(parts.Length, Is.EqualTo(count));
            Assert.That(parts.All(p => p.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0)), Is.True);
            Assert.That(clips.Single().length, Is.EqualTo(89f / 30f).Within(0.01f));
            Assert.That(atlas.width, Is.EqualTo(1024));
        }

        [UnityTest]
        public IEnumerator HarvesterFacesOffAxisAndOpensFan() => CheckBoss(false);

        [UnityTest]
        public IEnumerator TideFacesOffAxisAndRaisesBrush() => CheckBoss(true);

        private IEnumerator CheckBoss(bool ink)
        {
            yield return SpawnPlayerInView(ink ? ViewModeId.FirstPerson : ViewModeId.OverTheShoulder, Vector3.zero);
            Combat.RemoveTickable(Enemies);
            DisablePlayerCrits();
            var id = ink ? "enemy.boss.ink_tide" : "enemy.boss.scarecrow";
            if (ink && !Combat.Content.Enemies.Contains(id))
                Combat.Content.Enemies.Add(GameContent.LoadCrossing(GameContent.DefaultDataDirectory).Database.Enemies.Get(id));
            var boss = Enemies.Spawn(id, new Vector3(2.6f, 0f, -1.8f));
            var visual = boss.transform.Find("BossVisual");
            Assert.That(visual.childCount, Is.EqualTo(1));
            var meshes = visual.GetComponentsInChildren<MeshRenderer>();
            MeshRenderer Part(string name) => meshes.Single(m => m.name == name);
            var head = Part(ink ? "Mask" : "Lantern_Head");
            var crest = Part(ink ? "Moon_Crest" : "DawnFan_1");
            var arm = Part(ink ? "Brush_Tip" : "Sheaf_Shoulder").transform;
            var ready = arm.localRotation;
            var folded = crest.transform.localScale.magnitude;
            Assert.That(folded, Is.LessThan(0.5f));
            Assert.That(head.sharedMaterials.Length, Is.EqualTo(2));
            var pigment = head.sharedMaterial;
            var seam = head.sharedMaterials[1];
            Assert.That(pigment.mainTexture, Is.Not.Null);
            Assert.That(seam.GetColor("_EmissionColor").r, Is.GreaterThan(0.8f));
            Assert.That(meshes.All(r => r.enabled && r.sharedMaterial == pigment), Is.True);
            var bounds = meshes[0].bounds;
            foreach (var mesh in meshes) bounds.Encapsulate(mesh.bounds);
            var collider = (CapsuleCollider)boss.GetComponentsInChildren<Collider>().Single();
            Assert.That(collider.bounds.size.y, Is.EqualTo(ink ? 3.1f : 3.2f).Within(0.01f));
            Assert.That(collider.bounds.extents.x, Is.EqualTo(ink ? 0.825f : 0.71f).Within(0.01f));
            Assert.That(Vector3.Distance(collider.bounds.center, boss.Center), Is.LessThan(0.01f));
            Assert.That(bounds.min.y, Is.EqualTo(boss.Position.y).Within(0.1f));
            Assert.That(bounds.size.y, Is.EqualTo(collider.bounds.size.y).Within(0.25f));
            var ring = boss.transform.Find("Body boundary").GetComponent<LineRenderer>();
            Assert.That(Planar(ring.transform.TransformPoint(ring.GetPosition(0)) - boss.Position).magnitude,
                Is.EqualTo(collider.bounds.extents.x).Within(0.005f));

            void Tick(float dt) => ((ICombatTickable)Enemies).CombatTick(dt);
            Tick(1.01f);
            var toPlayer = Planar(Player.Position - boss.Position).normalized;
            Assert.That(Mathf.Abs(toPlayer.z), Is.LessThan(0.86f), "前提：轨迹偏离世界 Z 轴超过 30°");
            var mark = boss.CurrentWarning.Mark.transform;
            Assert.That(Vector3.Angle(mark.forward, toPlayer), Is.LessThan(0.2f));
            // 从发光眼槽的真实子网格读取正面，防止模型轴向颠倒而根物体朝向仍正确。
            var face = head.GetComponent<MeshFilter>().sharedMesh.GetSubMesh(1).bounds.center;
            var normal = Planar(head.transform.TransformPoint(face) - head.bounds.center);
            Assert.That(Vector3.Dot(normal, toPlayer), Is.GreaterThan(0.12f));
            Tick(boss.CurrentWarning.Duration * 0.75f);
            Assert.That(boss.State, Is.EqualTo(EnemyState.Windup));
            Assert.That(Quaternion.Angle(ready, arm.localRotation), Is.GreaterThan(5f));
            var windup = arm.localRotation;
            Tick(boss.CurrentWarning.Duration * 0.25f + 0.005f);
            Assert.That(boss.State, Is.EqualTo(EnemyState.Attacking));
            Assert.That(Quaternion.Angle(windup, arm.localRotation), Is.GreaterThan(5f));
            Assert.That(mark.gameObject.activeSelf, Is.False);
            Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth * 0.5f);
            Assert.That(boss.IsTransitioning, Is.True);
            Assert.That(pigment.GetColor("_EmissionColor"), Is.EqualTo(Color.white));
            yield return WaitGameSeconds(0.3f);
            Assert.That(pigment.GetColor("_EmissionColor"), Is.EqualTo(Color.black));
            Tick(boss.Def.Boss.TransitionDuration);
            Assert.That(crest.transform.localScale.magnitude, Is.GreaterThan(folded * 4f));
            var rim = ring.sharedMaterial;
            Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth);
            Assert.That(boss.IsDead && !collider.enabled && !ring.enabled, Is.True);
            Enemies.Clear();
            yield return null;
            yield return null;
            Assert.That(pigment == null && seam == null && rim == null, Is.True);
        }
    }
}
