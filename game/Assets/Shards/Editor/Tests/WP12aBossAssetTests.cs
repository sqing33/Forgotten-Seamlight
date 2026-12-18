using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Editor.Tests
{
    /// <summary>WP-12a 两位新首领模型的拆件、图集与动画导入核验（EditMode；-Graphics 画面实拍在 PlayMode）。</summary>
    public sealed class WP12aBossAssetTests
    {
        [TestCase("MuZhong", 12)]
        [TestCase("LiuBai", 9)]
        public void ImportRetainsRigidPartsAtlasAndMotion(string id, int count)
        {
            var path = "Bosses/" + id;
            var model = Resources.Load<GameObject>(path);
            Assert.That(model, Is.Not.Null, id);
            var parts = model.GetComponentsInChildren<MeshFilter>();
            var clips = Resources.LoadAll<AnimationClip>(path);
            var atlas = Resources.Load<Texture2D>(path + "_Pigment");
            Assert.That(parts.Length, Is.EqualTo(count), id + " 刚性分件数");
            Assert.That(parts.All(p => p.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord0)), Is.True, id + " UV");
            Assert.That(clips.Length, Is.EqualTo(1), id + " 单段动作");
            Assert.That(clips[0].length, Is.EqualTo(89f / 30f).Within(0.01f), id + " 动作时长");
            Assert.That(atlas.width, Is.EqualTo(1024), id + " 图集宽");
            Assert.That(model.GetComponentsInChildren<Transform>().Any(t => t.name == "Rig"), Is.True, id + " 骨架根");
        }

        [Test]
        public void 牧钟拆件齐全()
        {
            var names = Resources.Load<GameObject>("Bosses/MuZhong").GetComponentsInChildren<MeshFilter>().Select(m => m.name).ToArray();
            CollectionAssert.IsSupersetOf(names, new[]
            {
                "Bell_Body", "Bell_Crown", "Bell_Eye", "Bell_Rim", "Bell_Tongue",
                "Crook_Hook", "Crook_Post", "Horn_L", "Horn_R", "Ring_Far", "Ring_Near", "Waist",
            });
        }

        [Test]
        public void 留白拆件齐全()
        {
            var names = Resources.Load<GameObject>("Bosses/LiuBai").GetComponentsInChildren<MeshFilter>().Select(m => m.name).ToArray();
            CollectionAssert.IsSupersetOf(names, new[]
            {
                "Blank_Body", "Blank_Crest", "Blank_Eye", "Blank_Mask", "Brush_Grip", "Brush_Tip", "Fold_L", "Fold_R", "Waist",
            });
        }

        [TestCase("MuZhong", "Bell_Eye")]
        [TestCase("LiuBai", "Blank_Eye")]
        public void FacePartHasTwoMaterialSlots_SeamIsSeparate(string id, string partName)
        {
            var model = Resources.Load<GameObject>("Bosses/" + id);
            var part = model.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == partName);
            Assert.That(part.sharedMaterials.Length, Is.EqualTo(2), id);
            Assert.That(part.sharedMaterials.Any(m => m != null && m.name.EndsWith("_Seam")), Is.True, id);
            Assert.That(part.sharedMaterials.Any(m => m != null && m.name.EndsWith("_Pigment")), Is.True, id);
        }
    }
}
