using Shards.Game.Interaction;
using Shards.Game.Presentation;
using UnityEngine;

namespace Shards.Game.TestFixtures
{
    /// <summary>
    /// 【测试夹具,不是游戏内容】一个最简单的可交互物:底座上的一个球。
    /// 被选为交互目标时变色并在上方亮出一个标记;记录被互动的次数。
    /// 真正的奖励、裂隙门、恢复点由任务组 8、10 实现同一个接口。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TestInteractable : MonoBehaviour, IInteractable
    {
        /// <summary>提示文字的本地化键(夹具用的占位键)。</summary>
        public const string TestPromptKey = "interact.test";

        private static readonly Color IdleColor = new Color(0.85f, 0.75f, 0.25f);
        private static readonly Color FocusedColor = new Color(1f, 0.95f, 0.55f);
        private static readonly Color PedestalColor = new Color(0.35f, 0.35f, 0.40f);
        private static readonly Color MarkerColor = new Color(0.20f, 0.90f, 0.95f);

        private InteractionRegistry _registry;
        private Renderer _orb;
        private GameObject _marker;
        private Material _idleMaterial;
        private Material _focusedMaterial;

        public Vector3 InteractionPoint => transform.position;

        public string PromptKey => TestPromptKey;

        public bool IsAvailable { get; set; } = true;

        /// <summary>为真时互动一次之后就不能再互动(模拟只能用一次的恢复点)。</summary>
        public bool SingleUse { get; set; }

        public bool IsFocused { get; private set; }

        public int InteractCount { get; private set; }

        public static TestInteractable Create(InteractionRegistry registry, Transform parent, string name, Vector3 position)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            var item = root.AddComponent<TestInteractable>();
            PrimitiveKit.Create(PrimitiveType.Cylinder, "Pedestal", root.transform, new Vector3(0f, 0.2f, 0f), new Vector3(0.7f, 0.2f, 0.7f), PedestalColor, solid: false);
            item._orb = PrimitiveKit.Create(PrimitiveType.Sphere, "Orb", root.transform, new Vector3(0f, 0.75f, 0f), Vector3.one * 0.5f, IdleColor, solid: false).GetComponent<Renderer>();
            item._idleMaterial = item._orb.sharedMaterial;
            item._focusedMaterial = new Material(item._idleMaterial) { name = "Placeholder Focused", color = FocusedColor };
            item._marker = PrimitiveKit.Create(PrimitiveType.Cube, "Focus Marker", root.transform, new Vector3(0f, 1.45f, 0f), new Vector3(0.22f, 0.22f, 0.22f), MarkerColor, solid: false);
            item._marker.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            item._marker.SetActive(false);

            item._registry = registry;
            registry.Register(item);
            return item;
        }

        public void SetFocused(bool focused)
        {
            IsFocused = focused;
            _marker.SetActive(focused);
            _orb.sharedMaterial = focused ? _focusedMaterial : _idleMaterial;
        }

        public void Interact(Interactor interactor)
        {
            InteractCount++;
            if (SingleUse)
            {
                IsAvailable = false;
            }
        }

        private void OnDestroy() => _registry?.Unregister(this);
    }
}
