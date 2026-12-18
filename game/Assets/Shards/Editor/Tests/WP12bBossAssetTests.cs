using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Editor.Tests
{
    /// <summary>WP-12b 六位新首领模型的拆件、图集与动画导入核验（EditMode；-Graphics 画面实拍在 PlayMode）。</summary>
    public sealed class WP12bBossAssetTests
    {
        [TestCase("ZheCheng", 12)]
        [TestCase("JianYing", 10)]
        [TestCase("DieQiao", 11)]
        [TestCase("ZhiYuan", 11)]
        [TestCase("DuanGe", 12)]
        [TestCase("QueZhen", 10)]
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

        private static readonly string[][] Parts =
        {
            new[] { "City_Core", "City_Wall_A", "City_Wall_B", "City_Gate", "City_Roof", "Tower_L", "Tower_R", "Tower_Top", "Banner_L", "Banner_R", "Fold_Crest", "Waist" },
            new[] { "Shade_Body", "Shade_Head", "Shade_Arm_L", "Shade_Arm_R", "Blade_Short", "Blade_Long", "Shade_Wing_L", "Shade_Wing_R", "Shade_Crest", "Waist" },
            new[] { "Bridge_Deck", "Bridge_Arch", "Bridge_Pier_L", "Bridge_Pier_R", "Bridge_Pier_M", "Bridge_Rail", "Bridge_Upper", "Bridge_Lower", "Bridge_Lamp", "Bridge_Crest", "Waist" },
            new[] { "Kite_Body", "Kite_Wing_L", "Kite_Wing_R", "Kite_Tail_A", "Kite_Tail_B", "Kite_String", "Kite_Spool", "Kite_Eye", "Kite_Crest", "Kite_Beak", "Waist" },
            new[] { "Grid_Core", "Grid_Bar_H", "Grid_Bar_V", "Grid_Frame_L", "Grid_Frame_R", "Grid_Break_Top", "Grid_Break_Bottom", "Grid_Eye", "Grid_Crest", "Grid_Nail", "Grid_Shard_A", "Waist" },
            new[] { "Frame_Shell", "Frame_Hole", "Frame_Edge_L", "Frame_Edge_R", "Frame_Edge_Top", "Frame_Edge_Bottom", "Frame_Eye", "Frame_Crest", "Frame_Chunk_A", "Waist" },
        };
        private static readonly string[] Models = { "ZheCheng", "JianYing", "DieQiao", "ZhiYuan", "DuanGe", "QueZhen" };

        [Test]
        public void 六位新首领拆件齐全()
        {
            for (int i = 0; i < Models.Length; i++)
            {
                var names = Resources.Load<GameObject>("Bosses/" + Models[i]).GetComponentsInChildren<MeshFilter>().Select(m => m.name).ToArray();
                CollectionAssert.IsSupersetOf(names, Parts[i]);
            }
        }

        [TestCase("ZheCheng", "City_Core")]
        [TestCase("JianYing", "Shade_Head")]
        [TestCase("DieQiao", "Bridge_Deck")]
        [TestCase("ZhiYuan", "Kite_Eye")]
        [TestCase("DuanGe", "Grid_Eye")]
        [TestCase("QueZhen", "Frame_Eye")]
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
