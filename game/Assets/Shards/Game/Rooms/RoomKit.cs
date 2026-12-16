using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Rooms
{
    /// <summary>每房一份图集材质。只引用导入的静态网格，不复制 FBX 的组件或物理体。</summary>
    internal sealed class RoomKit
    {
        private readonly Transform _root;
        private readonly string _path;
        private readonly Material _paint;
        private readonly Dictionary<string, Mesh> _meshes = new Dictionary<string, Mesh>();

        private RoomKit(Transform parent, List<Object> owned, string set, string atlas)
        {
            _root = new GameObject("Room Kit").transform;
            _root.SetParent(parent, false);
            _path = "RoomScenery/" + set + "/";
            _paint = new Material(Load<Shader>("RoomScenery/RoomAtlas")) { name = set };
            owned.Add(_paint);
            _paint.mainTexture = Load<Texture2D>(_path + atlas);
        }

        public static RoomKit Harvest(Transform parent, List<Object> owned) =>
            new RoomKit(parent, owned, "Harvest", "SL_Harvest_BaseColor");

        public static RoomKit Wash(Transform parent, List<Object> owned) =>
            new RoomKit(parent, owned, "Wash", "SL_Wash");

        private static T Load<T>(string path) where T : Object =>
            Resources.Load<T>(path) ?? throw new System.InvalidOperationException($"Missing room asset: {path}");

        public void Place(string piece, Vector3 at, float yaw = 0, float scale = 1) =>
            Place(piece, at, yaw, Vector3.one * scale);

        public void Place(string piece, Vector3 at, float yaw, Vector3 scale, bool taperShore = false)
        {
            if (!_meshes.TryGetValue(piece, out var mesh))
            {
                mesh = Load<GameObject>(_path + piece).GetComponentInChildren<MeshFilter>().sharedMesh;
                _meshes.Add(piece, mesh);
            }
            var node = new GameObject(piece);
            node.transform.SetParent(_root, false);
            node.transform.localPosition = at;
            node.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            node.transform.localScale = scale;
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var slots = new Material[mesh.subMeshCount];
            System.Array.Fill(slots, _paint);
            renderer.sharedMaterials = slots;
            if (taperShore)
            {
                var edge = new MaterialPropertyBlock();
                edge.SetFloat("_Shore", 1);
                renderer.SetPropertyBlock(edge);
            }
        }
    }
}
